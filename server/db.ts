// Storage on Node's built-in SQLite: one file, no separate database server to run.
import { prayerOn } from './prayer';
import { DatabaseSync } from 'node:sqlite';
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import type { PrizeRow, CoinRow, LeaderRow, PublicUser } from '../shared/protocol';
import type { GameId } from '../shared/engine';
import { achievementsOf } from '../shared/achievements';
import { LEAGUES, LP, leagueOf, leagueView } from '../shared/leagues';
import { GOV_WEEK, GOV_LOCK_DAYS, govAt } from '../shared/govs';
import { countryOfPhone, type RankPeriod, type RankScope } from '../shared/ranks';
import { ECONOMY, WEEKLY_PRIZES, WHEEL, wheelCost, cairoDay, levelOf, nextCairoDay, streakBonus, weekKey } from '../shared/gifts';
import { Equipped, adsForSkin, isFree, skinById } from '../shared/skins';
import { activeEvent } from '../shared/events';
import { CHEST, MISSION_SP, counts, missionById, missionsFor, type MissionEvent } from '../shared/missions';
import { ITEM_PACKS, VIP, type ItemPack } from '../shared/shop';
import { BOOSTS, type BoostKind, SEASON_PASS, SEASON_TIERS, SP, SP_PER_TIER, TIERS, passEndsAt, passSeasonOf, seasonOf, tierOf } from '../shared/season';
import type { GameId as Game } from '../shared/engine';
import { maskPhone } from './login';
import { publicId } from '../shared/table';

export interface UserRow {
  id: string; name: string; ch: number; email: string | null; pw: string | null;
  rating: number; games: number; wins: number; created: number; seen: number;
  coins: number; gifts: number; bonus_day: string | null; ad_free_until: number; equip: string | null;
  photo?: string | null;
  phone: string | null; google_sub: string | null; google_email: string | null; apple_sub?: string | null; apple_email?: string | null; fb_sub?: string | null;
  pg_id: string | null; friend_code: string | null; streak?: number; xp?: number;
  ref_by?: string | null; ref_paid?: number; muted_until?: number; pid?: string | null; banned?: number; ban_reason?: string | null; title?: string | null;
  tutorial?: number; nudged?: number; prayer_push?: number; gov?: string; ludo_color?: number; country?: string; gov_at?: number; wheel_day?: string; wheel_spins?: number; wheel_ads?: number;
}

export class Store {
  private db: DatabaseSync;

  constructor(file: string) {
    if (file !== ':memory:') fs.mkdirSync(path.dirname(file), { recursive: true });
    this.db = new DatabaseSync(file);
    this.db.exec(`
      PRAGMA journal_mode = WAL;
      PRAGMA busy_timeout = 3000;
      CREATE TABLE IF NOT EXISTS meta (k TEXT PRIMARY KEY, v TEXT NOT NULL);
      CREATE TABLE IF NOT EXISTS users (
        id TEXT PRIMARY KEY, name TEXT NOT NULL, ch INTEGER NOT NULL DEFAULT 0,
        email TEXT UNIQUE, pw TEXT, rating INTEGER NOT NULL DEFAULT 1000,
        games INTEGER NOT NULL DEFAULT 0, wins INTEGER NOT NULL DEFAULT 0,
        created INTEGER NOT NULL, seen INTEGER NOT NULL
      );
      CREATE INDEX IF NOT EXISTS users_rating ON users(rating DESC) WHERE games >= 3;
      CREATE TABLE IF NOT EXISTS matches (
        id TEXT PRIMARY KEY, mode TEXT NOT NULL, private INTEGER NOT NULL, ended INTEGER NOT NULL,
        players TEXT NOT NULL, scores TEXT NOT NULL, winner_team INTEGER NOT NULL
      );
      CREATE TABLE IF NOT EXISTS gifts (
        id INTEGER PRIMARY KEY AUTOINCREMENT, from_id TEXT NOT NULL, to_id TEXT NOT NULL,
        kind TEXT NOT NULL, price INTEGER NOT NULL, ts INTEGER NOT NULL
      );
      CREATE TABLE IF NOT EXISTS ratings (
        user_id TEXT NOT NULL, game TEXT NOT NULL, rating INTEGER NOT NULL DEFAULT 1000,
        games INTEGER NOT NULL DEFAULT 0, wins INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (user_id, game)
      );
      CREATE INDEX IF NOT EXISTS ratings_board ON ratings(game, rating DESC);
      CREATE TABLE IF NOT EXISTS coin_log (
        id INTEGER PRIMARY KEY AUTOINCREMENT, user_id TEXT NOT NULL, ts INTEGER NOT NULL, kind TEXT NOT NULL,
        delta INTEGER NOT NULL, fee INTEGER NOT NULL DEFAULT 0, stake INTEGER NOT NULL DEFAULT 0, mode TEXT, balance INTEGER NOT NULL
      );
      CREATE INDEX IF NOT EXISTS coin_log_user ON coin_log(user_id, id DESC);
      CREATE TABLE IF NOT EXISTS reports (
        id INTEGER PRIMARY KEY AUTOINCREMENT, from_id TEXT NOT NULL, about_id TEXT NOT NULL,
        reason TEXT NOT NULL, table_id TEXT NOT NULL, ts INTEGER NOT NULL
      );
    `);
    // columns added after the first release
    const cols = new Set((this.db.prepare('PRAGMA table_info(users)').all() as { name: string }[]).map(c => c.name));
    if (!cols.has('coins')) this.db.exec(`ALTER TABLE users ADD COLUMN coins INTEGER NOT NULL DEFAULT ${ECONOMY.startCoins}`);
    if (!cols.has('gifts')) this.db.exec('ALTER TABLE users ADD COLUMN gifts INTEGER NOT NULL DEFAULT 0');
    if (!cols.has('bonus_day')) this.db.exec('ALTER TABLE users ADD COLUMN bonus_day TEXT');
    if (!cols.has('phone')) this.db.exec('ALTER TABLE users ADD COLUMN phone TEXT');
    if (!cols.has('google_sub')) this.db.exec('ALTER TABLE users ADD COLUMN google_sub TEXT; ALTER TABLE users ADD COLUMN google_email TEXT');
    if (!cols.has('ad_free_until')) this.db.exec('ALTER TABLE users ADD COLUMN ad_free_until INTEGER NOT NULL DEFAULT 0');
    if (!cols.has('equip')) this.db.exec('ALTER TABLE users ADD COLUMN equip TEXT');
    if (!cols.has('pg_id')) this.db.exec('ALTER TABLE users ADD COLUMN pg_id TEXT');
    if (!cols.has('friend_code')) this.db.exec('ALTER TABLE users ADD COLUMN friend_code TEXT');
    if (!cols.has('streak')) this.db.exec('ALTER TABLE users ADD COLUMN streak INTEGER NOT NULL DEFAULT 0');
    if (!cols.has('xp')) this.db.exec('ALTER TABLE users ADD COLUMN xp INTEGER NOT NULL DEFAULT 0');
    if (!cols.has('ref_by')) this.db.exec('ALTER TABLE users ADD COLUMN ref_by TEXT; ALTER TABLE users ADD COLUMN ref_paid INTEGER NOT NULL DEFAULT 0');
    if (!cols.has('apple_sub')) this.db.exec('ALTER TABLE users ADD COLUMN apple_sub TEXT; ALTER TABLE users ADD COLUMN apple_email TEXT');
    this.db.exec('CREATE UNIQUE INDEX IF NOT EXISTS users_apple ON users(apple_sub) WHERE apple_sub IS NOT NULL');
    // Facebook login (server/facebook.ts): the app-scoped Facebook id
    if (!cols.has('fb_sub')) this.db.exec('ALTER TABLE users ADD COLUMN fb_sub TEXT');
    this.db.exec('CREATE UNIQUE INDEX IF NOT EXISTS users_fb ON users(fb_sub) WHERE fb_sub IS NOT NULL');
    if (!cols.has('photo')) this.db.exec('ALTER TABLE users ADD COLUMN photo TEXT');
    // a picture the player chose from their phone (kept here, served at /photo/<id>.jpg): it wins over the Google one
    if (!cols.has('photo_own')) this.db.exec('ALTER TABLE users ADD COLUMN photo_own INTEGER NOT NULL DEFAULT 0');
    this.db.exec('CREATE TABLE IF NOT EXISTS photos (id TEXT PRIMARY KEY, user_id TEXT NOT NULL, data BLOB NOT NULL, ts INTEGER NOT NULL)');
    if (!cols.has('muted_until')) this.db.exec('ALTER TABLE users ADD COLUMN muted_until INTEGER NOT NULL DEFAULT 0');
    // the public id other players see (player cards, friends): filled in for everyone once
    if (!cols.has('pid')) {
      this.db.exec('ALTER TABLE users ADD COLUMN pid TEXT');
      const all = this.db.prepare('SELECT id FROM users').all() as { id: string }[];
      const set = this.db.prepare('UPDATE users SET pid = ? WHERE id = ?');
      for (const u of all) set.run(publicId(u.id), u.id);
    }
    this.db.exec('CREATE UNIQUE INDEX IF NOT EXISTS users_pid ON users(pid) WHERE pid IS NOT NULL');
    // the dashboard: banned players, and a log of what the team did
    if (!cols.has('banned')) this.db.exec('ALTER TABLE users ADD COLUMN banned INTEGER NOT NULL DEFAULT 0; ALTER TABLE users ADD COLUMN ban_reason TEXT');
    // titles: the ones a player has (some until a date), the one they wear, and each game's monthly standings
    if (!cols.has('title')) this.db.exec('ALTER TABLE users ADD COLUMN title TEXT');
    // the first-game guide done (its reward paid once), and when a player who stayed away was last nudged
    if (!cols.has('tutorial')) this.db.exec('ALTER TABLE users ADD COLUMN tutorial INTEGER NOT NULL DEFAULT 0; ALTER TABLE users ADD COLUMN nudged INTEGER NOT NULL DEFAULT 0');
    // the governorate a player plays for, and the weekly prize for the governorate of the week (paid once)
    if (!cols.has('gov')) this.db.exec("ALTER TABLE users ADD COLUMN gov TEXT NOT NULL DEFAULT ''");
    // the ludo colour a player likes to play (-1: any)
    // the country a player plays for (ISO code: from the phone, the phone number, or picked in Settings)
    if (!cols.has('country')) {
      this.db.exec("ALTER TABLE users ADD COLUMN country TEXT NOT NULL DEFAULT ''");
      this.db.exec("UPDATE users SET country = 'EG' WHERE gov != ''");
      for (const r of this.db.prepare("SELECT id, phone FROM users WHERE country = '' AND phone IS NOT NULL").all() as { id: string; phone: string }[]) {
        const c = countryOfPhone(r.phone); if (c) this.db.prepare('UPDATE users SET country = ? WHERE id = ?').run(c, r.id);
      }
    }
    // when the governorate was last set from the player's location (it stays 60 days)
    if (!cols.has('gov_at')) this.db.exec('ALTER TABLE users ADD COLUMN gov_at INTEGER NOT NULL DEFAULT 0');
    if (!cols.has('ludo_color')) this.db.exec('ALTER TABLE users ADD COLUMN ludo_color INTEGER NOT NULL DEFAULT -1');
    this.db.exec('CREATE TABLE IF NOT EXISTS gov_paid (week TEXT NOT NULL, user_id TEXT NOT NULL, PRIMARY KEY (week, user_id))');
    // leagues: points per player, game and season (a month), the highest reached, and whether its reward was paid
    this.db.exec('CREATE TABLE IF NOT EXISTS league (user_id TEXT NOT NULL, season TEXT NOT NULL, game TEXT NOT NULL, lp INTEGER NOT NULL DEFAULT 0, peak INTEGER NOT NULL DEFAULT 0, paid INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (user_id, season, game))');
    // win streaks per game: the current run of wins and the best ever
    const rcols = new Set((this.db.prepare('PRAGMA table_info(ratings)').all() as { name: string }[]).map(c => c.name));
    if (!rcols.has('streak')) this.db.exec('ALTER TABLE ratings ADD COLUMN streak INTEGER NOT NULL DEFAULT 0');
    if (!rcols.has('best')) this.db.exec('ALTER TABLE ratings ADD COLUMN best INTEGER NOT NULL DEFAULT 0');
    // the lucky wheel: the Cairo day, spins used that day, ads watched towards the next spin
    if (!cols.has('wheel_day')) this.db.exec("ALTER TABLE users ADD COLUMN wheel_day TEXT NOT NULL DEFAULT ''");
    if (!cols.has('wheel_spins')) this.db.exec('ALTER TABLE users ADD COLUMN wheel_spins INTEGER NOT NULL DEFAULT 0');
    if (!cols.has('wheel_ads')) this.db.exec('ALTER TABLE users ADD COLUMN wheel_ads INTEGER NOT NULL DEFAULT 0');
    // prayer-time notifications: on unless the player turns them off
    if (!cols.has('prayer_push')) this.db.exec('ALTER TABLE users ADD COLUMN prayer_push INTEGER NOT NULL DEFAULT 1');
    // friends' café groups ("قهوة الشلة")
    this.db.exec(`CREATE TABLE IF NOT EXISTS groups (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, code TEXT NOT NULL UNIQUE, owner TEXT NOT NULL, created INTEGER NOT NULL);
      CREATE TABLE IF NOT EXISTS group_members (group_id INTEGER NOT NULL, user_id TEXT NOT NULL, joined INTEGER NOT NULL, PRIMARY KEY (group_id, user_id));
      CREATE INDEX IF NOT EXISTS group_members_user ON group_members(user_id)`);
    // analytics: the days each player came, and what new players did (for retention and where they drop off)
    this.db.exec(`CREATE TABLE IF NOT EXISTS user_days (user_id TEXT NOT NULL, day TEXT NOT NULL, PRIMARY KEY (user_id, day));
      CREATE INDEX IF NOT EXISTS user_days_day ON user_days(day);
      CREATE TABLE IF NOT EXISTS track (user_id TEXT NOT NULL, name TEXT NOT NULL, ts INTEGER NOT NULL, game TEXT, PRIMARY KEY (user_id, name, ts));
      CREATE INDEX IF NOT EXISTS track_name ON track(name, ts)`);
    this.db.exec('CREATE TABLE IF NOT EXISTS event_games (event TEXT NOT NULL, user_id TEXT NOT NULL, games INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (event, user_id))');
    this.db.exec('CREATE TABLE IF NOT EXISTS chest (week TEXT NOT NULL, user_id TEXT NOT NULL, done INTEGER NOT NULL DEFAULT 0, opened TEXT NOT NULL DEFAULT \'[]\', PRIMARY KEY (week, user_id))');
    this.db.exec(`CREATE TABLE IF NOT EXISTS user_titles (user_id TEXT NOT NULL, title TEXT NOT NULL, ts INTEGER NOT NULL, until INTEGER NOT NULL DEFAULT 0,
        note TEXT, PRIMARY KEY (user_id, title));
      CREATE INDEX IF NOT EXISTS user_titles_title ON user_titles(title);
      CREATE TABLE IF NOT EXISTS monthly (month TEXT NOT NULL, game TEXT NOT NULL, user_id TEXT NOT NULL, points INTEGER NOT NULL DEFAULT 0,
        games INTEGER NOT NULL DEFAULT 0, wins INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (month, game, user_id));
      CREATE INDEX IF NOT EXISTS monthly_rank ON monthly(month, game, points DESC)`);
    this.db.exec(`CREATE TABLE IF NOT EXISTS admin_log (id INTEGER PRIMARY KEY AUTOINCREMENT, ts INTEGER NOT NULL, who TEXT NOT NULL, action TEXT NOT NULL, target TEXT, detail TEXT);
      CREATE INDEX IF NOT EXISTS users_seen ON users(seen); CREATE INDEX IF NOT EXISTS users_created ON users(created);
      CREATE INDEX IF NOT EXISTS coin_log_kind ON coin_log(kind, ts)`);
    // daily missions (progress per player per Cairo day), the season pass, the weekly tournament's sign-ups
    this.db.exec(`CREATE TABLE IF NOT EXISTS missions (user_id TEXT NOT NULL, day TEXT NOT NULL, id TEXT NOT NULL, have INTEGER NOT NULL DEFAULT 0,
        claimed INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (user_id, day, id));
      CREATE TABLE IF NOT EXISTS season (user_id TEXT NOT NULL, season TEXT NOT NULL, sp INTEGER NOT NULL DEFAULT 0, premium INTEGER NOT NULL DEFAULT 0,
        free TEXT NOT NULL DEFAULT '[]', prem TEXT NOT NULL DEFAULT '[]', PRIMARY KEY (user_id, season));
      CREATE TABLE IF NOT EXISTS tourney_reg (event TEXT NOT NULL, user_id TEXT NOT NULL, ts INTEGER NOT NULL, PRIMARY KEY (event, user_id));
      CREATE INDEX IF NOT EXISTS reports_about ON reports(about_id, ts)`);
    // the week's points for the weekly leaderboard
    this.db.exec(`CREATE TABLE IF NOT EXISTS weekly (week TEXT NOT NULL, user_id TEXT NOT NULL, points INTEGER NOT NULL DEFAULT 0,
      games INTEGER NOT NULL DEFAULT 0, wins INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (week, user_id));
      CREATE INDEX IF NOT EXISTS weekly_rank ON weekly(week, points DESC)`);
    this.db.exec('CREATE UNIQUE INDEX IF NOT EXISTS users_pg ON users(pg_id) WHERE pg_id IS NOT NULL; CREATE UNIQUE INDEX IF NOT EXISTS users_fcode ON users(friend_code) WHERE friend_code IS NOT NULL');
    // friends: a row a→b is a request from a to b until b accepts it
    this.db.exec(`CREATE TABLE IF NOT EXISTS friends (a TEXT NOT NULL, b TEXT NOT NULL, status TEXT NOT NULL, ts INTEGER NOT NULL, PRIMARY KEY (a, b));
      CREATE INDEX IF NOT EXISTS friends_b ON friends(b)`);
    this.db.exec('CREATE TABLE IF NOT EXISTS user_skins (user_id TEXT NOT NULL, skin TEXT NOT NULL, ts INTEGER NOT NULL, PRIMARY KEY (user_id, skin))');
    // VIP: when the weekly boost was last given
    this.db.exec('CREATE TABLE IF NOT EXISTS vip_gifts (user_id TEXT PRIMARY KEY, at INTEGER NOT NULL DEFAULT 0)');
    // boosts in the inventory: how many are kept, and how many matches the one switched on still covers
    this.db.exec('CREATE TABLE IF NOT EXISTS boosts (user_id TEXT NOT NULL, kind TEXT NOT NULL, owned INTEGER NOT NULL DEFAULT 0, left INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (user_id, kind))');
    // every store purchase, so the same purchase can never be credited twice
    this.db.exec(`CREATE TABLE IF NOT EXISTS purchases (
      token TEXT PRIMARY KEY, user_id TEXT NOT NULL, product TEXT NOT NULL, order_id TEXT, ts INTEGER NOT NULL, coins INTEGER NOT NULL DEFAULT 0, until INTEGER NOT NULL DEFAULT 0)`);
    // skins earned by watching ads: how many ads each player has watched towards each skin, and how many today
    this.db.exec(`CREATE TABLE IF NOT EXISTS skin_ads (user_id TEXT NOT NULL, skin TEXT NOT NULL, n INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (user_id, skin));
      CREATE TABLE IF NOT EXISTS skin_ads_day (user_id TEXT NOT NULL, day TEXT NOT NULL, n INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (user_id, day))`);
    // phones for push reminders (Firebase Cloud Messaging); monthly prizes paid by hand (cashouts: the old coin cash-out, no longer used)
    this.db.exec(`CREATE TABLE IF NOT EXISTS push_tokens (token TEXT PRIMARY KEY, user_id TEXT NOT NULL, lang TEXT NOT NULL DEFAULT 'ar', platform TEXT NOT NULL DEFAULT 'android', ts INTEGER NOT NULL);
      CREATE INDEX IF NOT EXISTS push_user ON push_tokens(user_id);
      CREATE TABLE IF NOT EXISTS cashouts (id INTEGER PRIMARY KEY AUTOINCREMENT, user_id TEXT NOT NULL, coins INTEGER NOT NULL, egp INTEGER NOT NULL,
        phone TEXT NOT NULL, status TEXT NOT NULL DEFAULT 'pending', ts INTEGER NOT NULL, done_ts INTEGER, note TEXT);
      CREATE INDEX IF NOT EXISTS cashouts_user ON cashouts(user_id, id DESC);
      CREATE INDEX IF NOT EXISTS cashouts_status ON cashouts(status, id);
      CREATE TABLE IF NOT EXISTS prizes (id INTEGER PRIMARY KEY AUTOINCREMENT, user_id TEXT NOT NULL, month TEXT NOT NULL, game TEXT NOT NULL,
        egp INTEGER NOT NULL, status TEXT NOT NULL DEFAULT 'unclaimed', phone TEXT, ts INTEGER NOT NULL, claim_ts INTEGER, done_ts INTEGER, note TEXT,
        UNIQUE (month, game));
      CREATE INDEX IF NOT EXISTS prizes_user ON prizes(user_id, id DESC);
      CREATE INDEX IF NOT EXISTS prizes_status ON prizes(status, id);
      CREATE TABLE IF NOT EXISTS prize_race (month TEXT NOT NULL, user_id TEXT NOT NULL, points INTEGER NOT NULL DEFAULT 0,
        games INTEGER NOT NULL DEFAULT 0, wins INTEGER NOT NULL DEFAULT 0, ts INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (month, user_id));
      CREATE INDEX IF NOT EXISTS prize_race_rank ON prize_race(month, points DESC);
      CREATE TABLE IF NOT EXISTS support (id INTEGER PRIMARY KEY AUTOINCREMENT, user_id TEXT, name TEXT, contact TEXT, text TEXT NOT NULL,
        app TEXT, ts INTEGER NOT NULL, mailed INTEGER NOT NULL DEFAULT 0)`);
    // how a monthly prize is paid (Vodafone Cash or InstaPay), added later
    if (!(this.db.prepare("SELECT name FROM pragma_table_info('prizes') WHERE name = 'method'").get())) this.db.exec("ALTER TABLE prizes ADD COLUMN method TEXT");
    this.db.exec('CREATE UNIQUE INDEX IF NOT EXISTS users_phone ON users(phone) WHERE phone IS NOT NULL; CREATE UNIQUE INDEX IF NOT EXISTS users_google ON users(google_sub) WHERE google_sub IS NOT NULL');
    // coins moved to stakes from 5K to 1M: older balances are scaled up once
    if (!this.db.prepare("SELECT v FROM meta WHERE k = 'coins_v2'").get()) {
      this.db.exec("UPDATE users SET coins = coins * 100; INSERT INTO meta (k, v) VALUES ('coins_v2', '1')");
    }
  }

  secret(fromEnv: string): string {
    if (fromEnv) return fromEnv;
    const row = this.db.prepare('SELECT v FROM meta WHERE k = ?').get('secret') as { v: string } | undefined;
    if (row) return row.v;
    const s = crypto.randomBytes(32).toString('hex');
    this.db.prepare('INSERT INTO meta (k, v) VALUES (?, ?)').run('secret', s);
    return s;
  }

  createGuest(name: string, ch: number): UserRow {
    const id = 'u' + crypto.randomBytes(9).toString('base64url');
    const now = Date.now();
    this.db.prepare('INSERT INTO users (id, name, ch, coins, created, seen, pid) VALUES (?, ?, ?, ?, ?, ?, ?)').run(id, name, ch, ECONOMY.startCoins, now, now, publicId(id));
    this.logCoins(id, 'welcome', ECONOMY.startCoins);
    return this.get(id)!;
  }

  get(id: string): UserRow | undefined {
    return this.db.prepare('SELECT * FROM users WHERE id = ?').get(id) as UserRow | undefined;
  }

  byEmail(email: string): UserRow | undefined {
    return this.db.prepare('SELECT * FROM users WHERE email = ?').get(email) as UserRow | undefined;
  }

  /** A player by the public id on their card. */
  byPid(pid: string): UserRow | undefined { return this.db.prepare('SELECT * FROM users WHERE pid = ?').get(String(pid)) as UserRow | undefined; }

  /** What a player's card shows: matches, wins and losses (overall and per game), coins won and lost at the
   *  tables, the biggest win, the tournament's results and the level. */
  playerStats(id: string) {
    const u = this.get(id); if (!u) return null;
    const ratings = this.ratingsOf(id);
    const money = this.db.prepare(`SELECT
        COALESCE(SUM(CASE WHEN kind = 'win' THEN delta ELSE 0 END), 0) AS won,
        COALESCE(SUM(CASE WHEN kind IN ('loss', 'left') THEN -delta ELSE 0 END), 0) AS lost,
        COALESCE(MAX(CASE WHEN kind = 'win' THEN delta END), 0) AS best,
        COALESCE(SUM(CASE WHEN kind = 'tourney' THEN delta ELSE 0 END), 0) AS tourney,
        COALESCE(SUM(CASE WHEN kind = 'weekly' THEN delta ELSE 0 END), 0) AS weekly
      FROM coin_log WHERE user_id = ?`).get(id) as { won: number; lost: number; best: number; tourney: number; weekly: number };
    const games = u.games ?? 0, wins = u.wins ?? 0;
    const perGame: Record<string, { rating: number; games: number; wins: number; losses: number; streak: number; best: number }> = {};
    const runs = this.db.prepare('SELECT game, streak, best FROM ratings WHERE user_id = ?').all(id) as { game: string; streak: number; best: number }[];
    for (const [g, r] of Object.entries(ratings)) if (r) { const x = runs.find(q => q.game === g); perGame[g] = { rating: r.rating, games: r.games, wins: r.wins, losses: r.games - r.wins, streak: x?.streak ?? 0, best: x?.best ?? 0 }; }
    // the numbers the badges are worked out from
    const nums: Record<string, number> = { wins, games, streak: u.streak ?? 0, coinsWon: money.won, gamesWon: Object.values(perGame).filter(p => p.wins > 0).length,
      friends: this.friendLinks(id).filter(l => l.status === 'friend').length };
    for (const [g, p] of Object.entries(perGame)) { nums[g + '.wins'] = p.wins; nums[g + '.best'] = p.best; }
    return {
      games, wins, losses: Math.max(0, games - wins), winRate: games ? Math.round(wins / games * 100) : 0,
      coinsWon: money.won, coinsLost: money.lost, net: money.won - money.lost, bestWin: money.best,
      tourneyCoins: money.tourney, weeklyCoins: money.weekly, perGame, achievements: achievementsOf(nums), leagues: this.leaguesOf(id),
      level: levelOf(u.xp ?? 0), xp: u.xp ?? 0, streak: u.streak ?? 0, gifts: u.gifts ?? 0, since: u.created,
    };
  }

  byPhone(phone: string): UserRow | undefined { return this.db.prepare('SELECT * FROM users WHERE phone = ?').get(phone) as UserRow | undefined; }
  byGoogle(sub: string): UserRow | undefined { return this.db.prepare('SELECT * FROM users WHERE google_sub = ?').get(sub) as UserRow | undefined; }
  setPhone(id: string, phone: string) { this.db.prepare('UPDATE users SET phone = ? WHERE id = ?').run(phone, id); }
  byApple(sub: string): UserRow | undefined { return this.db.prepare('SELECT * FROM users WHERE apple_sub = ?').get(sub) as UserRow | undefined; }
  setApple(id: string, sub: string, email: string | null) { this.db.prepare('UPDATE users SET apple_sub = ?, apple_email = ? WHERE id = ?').run(sub, email, id); }
  byFacebook(sub: string): UserRow | undefined { return this.db.prepare('SELECT * FROM users WHERE fb_sub = ?').get(sub) as UserRow | undefined; }
  setFacebook(id: string, sub: string) { this.db.prepare('UPDATE users SET fb_sub = ? WHERE id = ?').run(sub, id); }
  /** The player's picture from Google (Apple gives none): https only. */
  /** The Google picture (sign-in): only when the player hasn't put up their own. */
  setPhoto(id: string, url: string | null) {
    if (this.hasOwnPhoto(id)) return;
    this.db.prepare('DELETE FROM photos WHERE user_id = ?').run(id);   // (a Facebook picture kept here before)
    this.db.prepare('UPDATE users SET photo = ? WHERE id = ? AND photo_own = 0').run(url && /^https:\/\//.test(url) ? url.slice(0, 500) : null, id);
  }
  /** The Facebook picture (sign-in): kept here like an own picture, but an own picture still wins over it. */
  setSignInPhoto(userId: string, jpeg: Buffer, base: string) {
    if (this.hasOwnPhoto(userId)) return;
    const pid = crypto.randomBytes(10).toString('hex');
    this.db.prepare('DELETE FROM photos WHERE user_id = ?').run(userId);
    this.db.prepare('INSERT INTO photos (id, user_id, data, ts) VALUES (?, ?, ?, ?)').run(pid, userId, jpeg, Date.now());
    this.db.prepare('UPDATE users SET photo = ? WHERE id = ? AND photo_own = 0').run(base.replace(/\/$/, '') + '/photo/' + pid + '.jpg', userId);
  }
  /** The player's own picture (a small JPEG): stored, and their photo points at it. The old one goes. */
  setOwnPhoto(userId: string, jpeg: Buffer, base: string) {
    const pid = crypto.randomBytes(10).toString('hex');
    this.db.prepare('DELETE FROM photos WHERE user_id = ?').run(userId);
    this.db.prepare('INSERT INTO photos (id, user_id, data, ts) VALUES (?, ?, ?, ?)').run(pid, userId, jpeg, Date.now());
    this.db.prepare('UPDATE users SET photo = ?, photo_own = 1 WHERE id = ?').run(base.replace(/\/$/, '') + '/photo/' + pid + '.jpg', userId);
  }
  /** Takes the player's own picture down (they or the team did): back to their character's face. */
  removeOwnPhoto(userId: string) {
    this.db.prepare('DELETE FROM photos WHERE user_id = ?').run(userId);
    // their own picture, or the Facebook one kept here (a Google picture's link stays)
    this.db.prepare("UPDATE users SET photo = NULL, photo_own = 0 WHERE id = ? AND (photo_own = 1 OR photo LIKE '%/photo/%')").run(userId);
  }
  hasOwnPhoto(userId: string) { return !!(this.db.prepare('SELECT photo_own FROM users WHERE id = ?').get(userId) as { photo_own?: number } | undefined)?.photo_own; }
  photoData(id: string): Buffer | null { const r = this.db.prepare('SELECT data FROM photos WHERE id = ?').get(id) as { data: Buffer } | undefined; return r?.data ?? null; }
  setGoogle(id: string, sub: string, email: string | null) { this.db.prepare('UPDATE users SET google_sub = ?, google_email = ? WHERE id = ?').run(sub, email, id); }
  byPlayGames(pid: string): UserRow | undefined { return this.db.prepare('SELECT * FROM users WHERE pg_id = ?').get(pid) as UserRow | undefined; }
  setPlayGames(id: string, pid: string) { this.db.prepare('UPDATE users SET pg_id = ? WHERE id = ?').run(pid, id); }

  /* ---------- friends ---------- */

  /** The short code a player gives to friends (made the first time it is asked for). */
  friendCode(id: string): string {
    const u = this.get(id); if (!u) return '';
    if (u.friend_code) return u.friend_code;
    const ABC = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
    for (;;) {
      const code = Array.from({ length: 6 }, () => ABC[crypto.randomInt(ABC.length)]).join('');
      if (this.db.prepare('SELECT 1 FROM users WHERE friend_code = ?').get(code)) continue;
      this.db.prepare('UPDATE users SET friend_code = ? WHERE id = ?').run(code, id);
      return code;
    }
  }
  byFriendCode(code: string): UserRow | undefined { return this.db.prepare('SELECT * FROM users WHERE friend_code = ?').get(code.toUpperCase()) as UserRow | undefined; }
  /** Everyone in this player's list: friends, requests they sent, requests waiting for them. */
  friendLinks(id: string): { other: string; status: 'friend' | 'outgoing' | 'incoming' }[] {
    const rows = this.db.prepare('SELECT a, b, status FROM friends WHERE a = ? OR b = ?').all(id, id) as { a: string; b: string; status: string }[];
    return rows.map(r => ({ other: r.a === id ? r.b : r.a, status: r.status === 'accepted' ? 'friend' as const : r.a === id ? 'outgoing' as const : 'incoming' as const }));
  }
  friendStatus(a: string, b: string): 'friend' | 'outgoing' | 'incoming' | null {
    return this.friendLinks(a).find(l => l.other === b)?.status ?? null;
  }
  friendCount(id: string): number { return (this.db.prepare('SELECT COUNT(*) AS n FROM friends WHERE a = ? OR b = ?').get(id, id) as { n: number }).n; }
  /** a asks b; if b had already asked a, they become friends. */
  friendRequest(a: string, b: string): 'sent' | 'friends' | 'already' {
    const st = this.friendStatus(a, b);
    if (st === 'friend' || st === 'outgoing') return 'already';
    if (st === 'incoming') { this.db.prepare("UPDATE friends SET status = 'accepted', ts = ? WHERE a = ? AND b = ?").run(Date.now(), b, a); return 'friends'; }
    this.db.prepare("INSERT INTO friends (a, b, status, ts) VALUES (?, ?, 'pending', ?)").run(a, b, Date.now());
    return 'sent';
  }
  friendAccept(me: string, from: string): boolean {
    return Number(this.db.prepare("UPDATE friends SET status = 'accepted', ts = ? WHERE a = ? AND b = ? AND status = 'pending'").run(Date.now(), from, me).changes) > 0;
  }
  friendRemove(a: string, b: string) { this.db.prepare('DELETE FROM friends WHERE (a = ? AND b = ?) OR (a = ? AND b = ?)').run(a, b, b, a); }

  touch(id: string) {
    const now = Date.now();
    this.db.prepare('UPDATE users SET seen = ? WHERE id = ?').run(now, id);
    this.db.prepare('INSERT OR IGNORE INTO user_days (user_id, day) VALUES (?, ?)').run(id, cairoDay(now));   // for retention
  }
  /** Something a player did, for the dashboard's analytics. */
  track(uid: string, name: string, game: string | null = null, now = Date.now()) {
    this.db.prepare('INSERT OR IGNORE INTO track (user_id, name, ts, game) VALUES (?, ?, ?, ?)').run(uid, name, now, game);
  }
  setProfile(id: string, name: string, ch: number) { this.db.prepare('UPDATE users SET name = ?, ch = ? WHERE id = ?').run(name, ch, id); }
  setCredentials(id: string, email: string, pw: string) { this.db.prepare('UPDATE users SET email = ?, pw = ? WHERE id = ?').run(email, pw, id); }

  /** Removes a player for good (App Store / GDPR account deletion). Past match rows only keep the opaque id. */
  deleteUser(id: string) {
    this.db.prepare('DELETE FROM users WHERE id = ?').run(id);
    this.db.prepare('DELETE FROM gifts WHERE from_id = ? OR to_id = ?').run(id, id);
    this.db.prepare('DELETE FROM reports WHERE from_id = ?').run(id);
    this.db.prepare('DELETE FROM ratings WHERE user_id = ?').run(id);
    this.db.prepare('DELETE FROM coin_log WHERE user_id = ?').run(id);
    this.db.prepare('DELETE FROM friends WHERE a = ? OR b = ?').run(id, id);
    this.db.prepare('DELETE FROM push_tokens WHERE user_id = ?').run(id);
    this.db.prepare('DELETE FROM missions WHERE user_id = ?').run(id);
    this.db.prepare('DELETE FROM season WHERE user_id = ?').run(id);
    this.db.prepare('DELETE FROM tourney_reg WHERE user_id = ?').run(id);
    this.db.prepare('DELETE FROM user_skins WHERE user_id = ?').run(id);
    this.db.prepare('DELETE FROM skin_ads WHERE user_id = ?').run(id);
    this.db.prepare('DELETE FROM skin_ads_day WHERE user_id = ?').run(id);
    this.db.prepare('DELETE FROM photos WHERE user_id = ?').run(id);
  }

  /** The daily bonus, once per (UTC) day; it grows for each day in a row (STREAK). Returns the coins and the day. */
  claimDaily(id: string): { coins: number; streak: number } {
    const now = Date.now();
    const day = cairoDay(now), yesterday = cairoDay(now - 86_400_000);
    const u = this.get(id);
    if (!u || u.bonus_day === day) return { coins: 0, streak: u?.streak ?? 0 };
    const streak = u.bonus_day === yesterday ? (u.streak ?? 0) + 1 : 1;
    const coins = streakBonus(streak);
    const r = this.db.prepare('UPDATE users SET coins = coins + ?, bonus_day = ?, streak = ? WHERE id = ? AND (bonus_day IS NULL OR bonus_day <> ?)')
      .run(coins, day, streak, id, day);
    if (!Number(r.changes)) return { coins: 0, streak: u.streak ?? 0 };
    this.logCoins(id, 'daily', coins);
    this.addSeasonSp(id, SP.daily, now);
    return { coins, streak };
  }

  /** Where the player is on the daily reward track: the day today's reward is (or was) for, whether it can be
   *  collected now, and when the next one can. */
  dailyState(u: UserRow, now = Date.now()): { day: number; ready: boolean; nextAt: number; coins: number } {
    const today = cairoDay(now), yesterday = cairoDay(now - 86_400_000);
    if (u.bonus_day === today) { const day = Math.max(1, u.streak ?? 1); return { day, ready: false, nextAt: nextCairoDay(now), coins: streakBonus(day) }; }
    const day = u.bonus_day === yesterday ? (u.streak ?? 0) + 1 : 1;
    return { day, ready: true, nextAt: now, coins: streakBonus(day) };
  }

  /** Experience for a finished game. Returns what was gained and whether a new level was reached. */
  addXp(id: string, gained: number): { gained: number; xp: number; level: number; levelUp: boolean } {
    const before = (this.db.prepare('SELECT xp FROM users WHERE id = ?').get(id) as { xp: number } | undefined)?.xp ?? 0;
    const xp = before + gained;
    this.db.prepare('UPDATE users SET xp = ? WHERE id = ?').run(xp, id);
    return { gained, xp, level: levelOf(xp), levelUp: levelOf(xp) > levelOf(before) };
  }

  /** A finished online game counts for this week's leaderboard: 3 points a win, 1 for playing. */
  addWeekly(id: string, won: boolean, week = weekKey()) {
    this.db.prepare(`INSERT INTO weekly (week, user_id, points, games, wins) VALUES (?, ?, ?, 1, ?)
      ON CONFLICT(week, user_id) DO UPDATE SET points = points + excluded.points, games = games + 1, wins = wins + excluded.wins`)
      .run(week, id, won ? 3 : 1, won ? 1 : 0);
  }

  weeklyBoard(meId: string | null, week = weekKey(), limit = 50): { rows: LeaderRow[]; me: LeaderRow | null } {
    const rows = this.db.prepare(`SELECT u.id, u.pid, u.name, u.ch, u.photo, u.xp, w.points, w.games, w.wins FROM weekly w JOIN users u ON u.id = w.user_id
      WHERE w.week = ? ORDER BY w.points DESC, w.wins DESC, w.games ASC LIMIT ?`).all(week, limit) as { id: string; pid: string; name: string; ch: number; photo: string | null; xp: number; points: number; games: number; wins: number }[];
    const out = rows.map((r, i) => ({ rank: i + 1, name: r.name, ch: r.ch, photo: r.photo ?? null, rating: r.points, games: r.games, wins: r.wins, me: r.id === meId, level: levelOf(r.xp), pid: r.pid, title: this.wornTitle(r.id) }));
    let me: LeaderRow | null = null;
    const mine = meId ? this.db.prepare('SELECT points, games, wins FROM weekly WHERE week = ? AND user_id = ?').get(week, meId) as { points: number; games: number; wins: number } | undefined : undefined;
    const u = meId ? this.get(meId) : undefined;
    if (u && mine) {
      const above = this.db.prepare('SELECT COUNT(*) AS c FROM weekly WHERE week = ? AND points > ?').get(week, mine.points) as { c: number };
      me = { rank: Number(above.c) + 1, name: u.name, ch: u.ch, rating: mine.points, games: mine.games, wins: mine.wins, me: true, level: levelOf(u.xp ?? 0) };
    }
    return { rows: out, me };
  }

  /** The whole game's richest winners: coins won in games (every game together), all time or since a moment
   *  (this month). `rating` carries the coins, `wins` the games won. Worked out at most once a minute. */
  coinsBoard(meId: string | null, since = 0, limit = 50, until = Number.MAX_SAFE_INTEGER): { rows: LeaderRow[]; me: LeaderRow | null } {
    const key = since + '-' + until;
    let c = this.coinsCache.get(key);
    if (!c || Date.now() - c.at > 60_000) {
      const top = this.db.prepare(`SELECT c.user_id AS id, SUM(c.delta) AS coins, COUNT(*) AS wins FROM coin_log c JOIN users u ON u.id = c.user_id
        WHERE c.kind = 'win' AND c.ts >= ? AND c.ts < ? AND u.banned = 0 GROUP BY c.user_id ORDER BY coins DESC, MIN(c.ts) ASC LIMIT ?`).all(since, until, limit) as { id: string; coins: number; wins: number }[];
      c = { at: Date.now(), top };
      this.coinsCache.set(key, c);
    }
    const rows: LeaderRow[] = [];
    c.top.forEach((r, i) => {
      const u = this.get(r.id); if (!u) return;
      rows.push({ rank: i + 1, name: u.name, ch: u.ch, photo: u.photo ?? null, rating: Number(r.coins), games: 0, wins: Number(r.wins), me: r.id === meId, level: levelOf(u.xp ?? 0), pid: u.pid, title: this.wornTitle(r.id) });
    });
    let me: LeaderRow | null = null;
    const u = meId ? this.get(meId) : undefined;
    if (u) {
      const mine = this.db.prepare("SELECT COALESCE(SUM(delta), 0) AS coins, COUNT(*) AS wins FROM coin_log WHERE user_id = ? AND kind = 'win' AND ts >= ? AND ts < ?").get(u.id, since, until) as { coins: number; wins: number };
      if (Number(mine.coins) > 0) {
        const above = this.db.prepare(`SELECT COUNT(*) AS c FROM (SELECT user_id, SUM(delta) AS s FROM coin_log WHERE kind = 'win' AND ts >= ? AND ts < ? GROUP BY user_id) WHERE s > ?`).get(since, until, mine.coins) as { c: number };
        me = { rank: Number(above.c) + 1, name: u.name, ch: u.ch, photo: u.photo ?? null, rating: Number(mine.coins), games: 0, wins: Number(mine.wins), me: true, level: levelOf(u.xp ?? 0) };
      }
    }
    return { rows, me };
  }
  private coinsCache = new Map<string, { at: number; top: { id: string; coins: number; wins: number }[] }>();

  /** Pays last week's top ten once (WEEKLY_PRIZES). Returns who got what. */
  payWeekly(week: string): { uid: string; rank: number; coins: number }[] {
    if (this.db.prepare("SELECT v FROM meta WHERE k = 'weekly_paid_' || ?").get(week)) return [];
    const top = this.db.prepare('SELECT user_id FROM weekly WHERE week = ? ORDER BY points DESC, wins DESC, games ASC LIMIT ?').all(week, WEEKLY_PRIZES.length) as { user_id: string }[];
    this.db.prepare("INSERT INTO meta (k, v) VALUES ('weekly_paid_' || ?, ?)").run(week, String(Date.now()));
    return top.map((r, i) => {
      this.addCoins(r.user_id, WEEKLY_PRIZES[i]); this.logCoins(r.user_id, 'weekly', WEEKLY_PRIZES[i]);
      return { uid: r.user_id, rank: i + 1, coins: WEEKLY_PRIZES[i] };
    });
  }

  coinsOf(id: string) { return (this.db.prepare('SELECT coins FROM users WHERE id = ?').get(id) as { coins: number } | undefined)?.coins ?? 0; }

  /** Adds (or with a negative n, takes) coins. */
  addCoins(id: string, n: number) { if (n) this.db.prepare('UPDATE users SET coins = coins + ? WHERE id = ?').run(n, id); }

  /** Writes a line in the player's coin history. */
  /** The coin prizes paid (weekly 1st, monthly top earners, governorate of the week, tournaments), newest first. */
  prizeHistory(limit = 60) {
    return this.db.prepare(`SELECT c.ts, c.kind, c.delta AS coins, c.user_id AS id, u.name FROM coin_log c LEFT JOIN users u ON u.id = c.user_id
      WHERE c.kind IN ('weekly', 'monthly', 'gov', 'tourney') ORDER BY c.ts DESC LIMIT ?`).all(Math.min(500, limit)) as { ts: number; kind: string; coins: number; id: string; name: string | null }[];
  }
  logCoins(id: string, kind: string, delta: number, extra: { fee?: number; stake?: number; mode?: string } = {}) {
    this.db.prepare('INSERT INTO coin_log (user_id, ts, kind, delta, fee, stake, mode, balance) VALUES (?, ?, ?, ?, ?, ?, ?, ?)')
      .run(id, Date.now(), kind, delta, extra.fee ?? 0, extra.stake ?? 0, extra.mode ?? null, this.coinsOf(id));
  }

  /** Takes the stake from every player at once, or from nobody if one of them can't cover it. */
  takeStakes(ids: string[], stake: number): boolean {
    this.db.exec('BEGIN');
    try {
      for (const id of ids) {
        const r = this.db.prepare('UPDATE users SET coins = coins - ? WHERE id = ? AND coins >= ?').run(stake, id, stake);
        if (!Number(r.changes)) { this.db.exec('ROLLBACK'); return false; }
      }
      this.db.exec('COMMIT');
      return true;
    } catch (e) { this.db.exec('ROLLBACK'); throw e; }
  }

  /** Rewarded ads watched today (UTC). */
  adsToday(id: string): number {
    const day = new Date(); day.setUTCHours(0, 0, 0, 0);
    return Number((this.db.prepare("SELECT COUNT(*) AS c FROM coin_log WHERE user_id = ? AND kind = 'ad' AND ts >= ?").get(id, day.getTime()) as { c: number }).c);
  }

  coinHistory(id: string, limit = 60): CoinRow[] {
    return (this.db.prepare('SELECT ts, kind, delta, fee, stake, mode, balance FROM coin_log WHERE user_id = ? ORDER BY id DESC LIMIT ?').all(id, limit) as unknown as CoinRow[])
      .map(r => ({ ...r, mode: r.mode ?? null }));
  }

  /** Moves coins for a gift in one transaction. Returns false if the sender can't afford it. */
  /** A drink ordered at the table: takes its price (false: not enough coins). */
  buyDrink(id: string, price: number): boolean {
    const r = this.db.prepare('UPDATE users SET coins = coins - ? WHERE id = ? AND coins >= ?').run(price, id, price);
    if (!Number(r.changes)) return false;
    this.logCoins(id, 'drink', -price);
    return true;
  }
  sendGift(from: string, to: string, kind: string, price: number): boolean {
    this.db.exec('BEGIN');
    try {
      const r = this.db.prepare('UPDATE users SET coins = coins - ? WHERE id = ? AND coins >= ?').run(price, from, price);
      if (!Number(r.changes)) { this.db.exec('ROLLBACK'); return false; }
      this.db.prepare('UPDATE users SET gifts = gifts + 1 WHERE id = ?').run(to);
      this.db.prepare('INSERT INTO gifts (from_id, to_id, kind, price, ts) VALUES (?, ?, ?, ?, ?)').run(from, to, kind, price, Date.now());
      this.logCoins(from, 'gift', -price);
      this.db.exec('COMMIT');
      return true;
    } catch (e) { this.db.exec('ROLLBACK'); throw e; }
  }

  report(from: string, about: string, reason: string, tableId: string) {
    this.db.prepare('INSERT INTO reports (from_id, about_id, reason, table_id, ts) VALUES (?, ?, ?, ?, ?)').run(from, about, reason, tableId, Date.now());
  }

  /** Different players who reported this one since `since` (three in a day mute their chat for a day). */
  reporters(about: string, since: number): number {
    return Number((this.db.prepare('SELECT COUNT(DISTINCT from_id) AS n FROM reports WHERE about_id = ? AND ts >= ?').get(about, since) as { n: number }).n);
  }
  mute(id: string, until: number) { this.db.prepare('UPDATE users SET muted_until = MAX(muted_until, ?) WHERE id = ?').run(until, id); }
  mutedUntil(id: string): number { return (this.db.prepare('SELECT muted_until FROM users WHERE id = ?').get(id) as { muted_until: number } | undefined)?.muted_until ?? 0; }

  reports(limit = 100) { return this.db.prepare('SELECT * FROM reports ORDER BY ts DESC LIMIT ?').all(limit); }

  /** A player's rating in one game (1000 until they have played it). */
  ratingOf(id: string, game: GameId): number {
    const r = this.db.prepare('SELECT rating FROM ratings WHERE user_id = ? AND game = ?').get(id, game) as { rating: number } | undefined;
    return r?.rating ?? 1000;
  }

  ratingsOf(id: string): PublicUser['ratings'] {
    const rows = this.db.prepare('SELECT game, rating, games, wins FROM ratings WHERE user_id = ?').all(id) as { game: GameId; rating: number; games: number; wins: number }[];
    const out: PublicUser['ratings'] = {};
    for (const r of rows) out[r.game] = { rating: r.rating, games: r.games, wins: r.wins };
    return out;
  }

  /** Records a finished match: the per-game rating and counts, plus the player's overall totals. */
  recordResult(id: string, delta: number | null, won: boolean, game: GameId = 'domino', weekly = true) {
    this.db.prepare(`INSERT INTO ratings (user_id, game, rating, games, wins) VALUES (?, ?, MAX(100, 1000 + ?), 1, ?)
      ON CONFLICT(user_id, game) DO UPDATE SET rating = MAX(100, rating + excluded.rating - 1000), games = games + 1, wins = wins + excluded.wins`)
      .run(id, game, delta ?? 0, won ? 1 : 0);
    // the run of wins in a row (a loss or a draw ends it) and the best one
    this.db.prepare('UPDATE ratings SET streak = CASE WHEN ? THEN streak + 1 ELSE 0 END WHERE user_id = ? AND game = ?').run(won ? 1 : 0, id, game);
    this.db.prepare('UPDATE ratings SET best = MAX(best, streak) WHERE user_id = ? AND game = ?').run(id, game);
    this.db.prepare('UPDATE users SET games = games + 1, wins = wins + ? WHERE id = ?').run(won ? 1 : 0, id);
    if (game === 'domino') this.db.prepare('UPDATE users SET rating = MAX(100, rating + ?) WHERE id = ?').run(delta ?? 0, id);
    if (weekly) this.addWeekly(id, won);
  }

  setLudoColor(id: string, c: number) { this.db.prepare('UPDATE users SET ludo_color = ? WHERE id = ?').run(c, id); }
  /** A governorate is in Egypt: picking one makes the player's country Egypt. */
  setGov(id: string, gov: string) { this.db.prepare("UPDATE users SET gov = ?, country = 'EG' WHERE id = ?").run(gov, id); }
  /** The governorate from where the player is (the place itself is not kept). It stays GOV_LOCK_DAYS days; after
   *  that the next place can change it. Outside Egypt: no governorate (once the 60 days are over). */
  placeFrom(id: string, lat: number, lon: number, now = Date.now()): 'set' | 'same' | 'locked' | 'outside' | null {
    const u = this.get(id); if (!u) return null;
    const gov = govAt(lat, lon);
    if (u.gov && now - (u.gov_at ?? 0) < GOV_LOCK_DAYS * 86_400_000) return gov === u.gov ? 'same' : 'locked';
    if (!gov) { if (u.gov) this.db.prepare("UPDATE users SET gov = '', gov_at = ? WHERE id = ?").run(now, id); return 'outside'; }
    this.db.prepare("UPDATE users SET gov = ?, country = 'EG', gov_at = ? WHERE id = ?").run(gov, now, id);
    return gov === u.gov ? 'same' : 'set';
  }
  /** The player's country; outside Egypt there is no governorate. */
  setCountry(id: string, c: string) { this.db.prepare("UPDATE users SET country = ?, gov = CASE WHEN ? = 'EG' THEN gov ELSE '' END WHERE id = ?").run(c, c, id); }

  /** The ranking: points from online games (every game together), all time or one month, over everyone, one
   *  country or one governorate. `rating` carries the points. The top is worked out at most once a minute. */
  rankBoard(meId: string | null, period: RankPeriod, scope: RankScope, where: string, month: string, limit = 50): { rows: LeaderRow[]; me: LeaderRow | null } {
    if (scope !== 'all' && !where) return { rows: [], me: null };
    const conds = ['u.banned = 0'], args: (string | number)[] = [];
    if (period === 'month') { conds.push('m.month = ?'); args.push(month); }
    if (scope === 'country') { conds.push('u.country = ?'); args.push(where); }
    if (scope === 'gov') { conds.push('u.gov = ?'); args.push(where); }
    const sql = `SELECT m.user_id AS id, SUM(m.points) AS points, SUM(m.games) AS games, SUM(m.wins) AS wins FROM monthly m JOIN users u ON u.id = m.user_id
      WHERE ${conds.join(' AND ')} GROUP BY m.user_id`;
    const key = [period, scope, where, month, limit].join('|');
    let c = this.rankCache.get(key);
    if (!c || Date.now() - c.at > 60_000) {
      c = { at: Date.now(), top: this.db.prepare(sql + ' ORDER BY points DESC, wins DESC, games ASC LIMIT ?').all(...args, limit) as { id: string; points: number; games: number; wins: number }[] };
      this.rankCache.set(key, c);
      if (this.rankCache.size > 500) this.rankCache.clear();
    }
    const rows: LeaderRow[] = [];
    c.top.forEach((r, i) => {
      const u = this.get(r.id); if (!u) return;
      rows.push({ rank: i + 1, name: u.name, ch: u.ch, photo: u.photo ?? null, rating: Number(r.points), games: Number(r.games), wins: Number(r.wins), me: r.id === meId, level: levelOf(u.xp ?? 0), pid: u.pid, title: this.wornTitle(r.id) });
    });
    let me: LeaderRow | null = null;
    const u = meId ? this.get(meId) : undefined;
    if (u) {
      const mine = this.db.prepare(`SELECT * FROM (${sql}) WHERE id = ?`).get(...args, u.id) as { points: number; games: number; wins: number } | undefined;
      if (mine) {
        const above = this.db.prepare(`SELECT COUNT(*) AS c FROM (${sql}) WHERE points > ?`).get(...args, mine.points) as { c: number };
        me = { rank: Number(above.c) + 1, name: u.name, ch: u.ch, photo: u.photo ?? null, rating: Number(mine.points), games: Number(mine.games), wins: Number(mine.wins), me: true, level: levelOf(u.xp ?? 0), pid: u.pid };
      }
    }
    return { rows, me };
  }
  private rankCache = new Map<string, { at: number; top: { id: string; points: number; games: number; wins: number }[] }>();
  /** A month's whole ranking with each player's country and governorate (for that month's titles and prizes). */
  monthRanking(month: string, minGames = 0) {
    return this.db.prepare(`SELECT m.user_id AS id, u.name, u.country, u.gov, SUM(m.points) AS points, SUM(m.games) AS games, SUM(m.wins) AS wins
      FROM monthly m JOIN users u ON u.id = m.user_id WHERE m.month = ? AND u.banned = 0 GROUP BY m.user_id HAVING SUM(m.games) >= ?
      ORDER BY points DESC, wins DESC, games ASC`).all(month, minGames) as { id: string; name: string; country: string; gov: string; points: number; games: number; wins: number }[];
  }
  /** The governorates this week: each one's score (its best players' points), players, and its best players. */
  govBoard(week = weekKey()): { gov: string; points: number; players: number }[] {
    const rows = this.db.prepare(`SELECT u.gov AS gov, w.points AS points FROM weekly w JOIN users u ON u.id = w.user_id
      WHERE w.week = ? AND u.gov != '' AND u.banned = 0 ORDER BY w.points DESC`).all(week) as { gov: string; points: number }[];
    const by = new Map<string, { gov: string; points: number; players: number }>();
    for (const r of rows) {
      const g = by.get(r.gov) ?? { gov: r.gov, points: 0, players: 0 };
      if (g.players < GOV_WEEK.top) g.points += r.points;
      g.players++;
      by.set(r.gov, g);
    }
    return [...by.values()].sort((a, b) => b.points - a.points || b.players - a.players);
  }
  /** A governorate's best players this week. */
  govPlayers(gov: string, meId: string | null, week = weekKey(), limit = 30) {
    const rows = this.db.prepare(`SELECT u.id, u.pid, u.name, u.ch, u.photo, w.points, w.games, w.wins FROM weekly w JOIN users u ON u.id = w.user_id
      WHERE w.week = ? AND u.gov = ? AND u.banned = 0 ORDER BY w.points DESC, w.wins DESC LIMIT ?`).all(week, gov, limit) as { id: string; pid: string; name: string; ch: number; photo: string | null; points: number; games: number; wins: number }[];
    return rows.map((r, i) => ({ rank: i + 1, pid: r.pid, name: r.name, ch: r.ch, photo: r.photo, points: r.points, games: r.games, wins: r.wins, me: r.id === meId }));
  }
  /** Last week's governorate of the week: its players who played enough get the prize, once. */
  govPrize(id: string, now = Date.now()): { week: string; gov: string; coins: number } | null {
    const u = this.get(id); if (!u?.gov) return null;
    const last = weekKey(now - 7 * 86_400_000);
    const top = this.govBoard(last)[0];
    if (!top || top.gov !== u.gov) return null;
    const mine = this.db.prepare('SELECT games FROM weekly WHERE week = ? AND user_id = ?').get(last, id) as { games: number } | undefined;
    if (!mine || mine.games < GOV_WEEK.minGames) return null;
    const ins = this.db.prepare('INSERT OR IGNORE INTO gov_paid (week, user_id) VALUES (?, ?)').run(last, id);
    if (!Number(ins.changes)) return null;
    this.addCoins(id, GOV_WEEK.prize); this.logCoins(id, 'gov', GOV_WEEK.prize);
    return { week: last, gov: u.gov, coins: GOV_WEEK.prize };
  }

  /** League points for a rated online game (this season). */
  addLeague(id: string, game: string, won: boolean, now = Date.now()) {
    const season = seasonOf(now), d = won ? LP.win : LP.loss;
    this.db.prepare(`INSERT INTO league (user_id, season, game, lp, peak) VALUES (?, ?, ?, MAX(0, ?), MAX(0, ?))
      ON CONFLICT(user_id, season, game) DO UPDATE SET lp = MAX(0, lp + ?), peak = MAX(peak, MAX(0, lp + ?))`).run(id, season, game, d, d, d, d);
  }
  /** This season's league in each game the player has played. */
  leaguesOf(id: string, now = Date.now()): Record<string, ReturnType<typeof leagueView>> {
    const rows = this.db.prepare('SELECT game, lp, peak FROM league WHERE user_id = ? AND season = ?').all(id, seasonOf(now)) as { game: string; lp: number; peak: number }[];
    const out: Record<string, ReturnType<typeof leagueView>> = {};
    for (const r of rows) out[r.game] = leagueView(r.lp, r.peak);
    return out;
  }
  /** Seasons that ended: pays the reward for the highest league reached in each game, once. */
  leagueRewards(id: string, now = Date.now()): { season: string; game: string; league: string; coins: number }[] {
    const rows = this.db.prepare('SELECT season, game, peak FROM league WHERE user_id = ? AND season < ? AND paid = 0').all(id, seasonOf(now)) as { season: string; game: string; peak: number }[];
    const out: { season: string; game: string; league: string; coins: number }[] = [];
    for (const r of rows) {
      const L = LEAGUES[leagueOf(r.peak)];
      const changed = this.db.prepare('UPDATE league SET paid = 1 WHERE user_id = ? AND season = ? AND game = ? AND paid = 0').run(id, r.season, r.game);
      if (!Number(changed.changes)) continue;
      this.addCoins(id, L.reward); this.logCoins(id, 'league', L.reward);
      out.push({ season: r.season, game: r.game, league: L.id, coins: L.reward });
    }
    return out;
  }

  /** Head to head: matches two people played against each other (not as partners) and who won how many. */
  headToHead(a: string, b: string): { games: number; wins: number; losses: number } {
    const rows = this.db.prepare("SELECT mode, players, winner_team FROM matches WHERE players LIKE ? AND players LIKE ? ORDER BY ended DESC LIMIT 2000")
      .all(`%"${a}"%`, `%"${b}"%`) as { mode: string; players: string; winner_team: number }[];
    let games = 0, wins = 0, losses = 0;
    for (const r of rows) {
      let ps: ({ uid: string | null } | null)[]; try { ps = JSON.parse(r.players); } catch { continue; }
      const ia = ps.findIndex(p => p?.uid === a), ib = ps.findIndex(p => p?.uid === b);
      if (ia < 0 || ib < 0) continue;
      const team = (i: number) => (r.mode === 'team' || r.mode === 'basra4' || r.mode === 'tarneeb' || r.mode === 'konkanT' ? i % 2 : i);
      if (team(ia) === team(ib)) continue;   // partners
      games++;
      if (r.winner_team === team(ia)) wins++; else if (r.winner_team === team(ib)) losses++;
    }
    return { games, wins, losses };
  }

  saveMatch(m: { id: string; mode: string; private: boolean; players: unknown; scores: number[]; team: number }) {
    this.db.prepare('INSERT OR REPLACE INTO matches (id, mode, private, ended, players, scores, winner_team) VALUES (?, ?, ?, ?, ?, ?, ?)')
      .run(m.id, m.mode, m.private ? 1 : 0, Date.now(), JSON.stringify(m.players), JSON.stringify(m.scores), m.team);
  }

  leaderboard(meId: string | null, game: GameId = 'domino', limit = 50): { rows: LeaderRow[]; me: LeaderRow | null } {
    const rows = this.db.prepare(`SELECT u.id, u.pid, u.xp, u.name, u.ch, u.photo, r.rating, r.games, r.wins FROM ratings r JOIN users u ON u.id = r.user_id
      WHERE r.game = ? AND r.games >= 3 ORDER BY r.rating DESC, r.wins DESC LIMIT ?`)
      .all(game, limit) as unknown as (Pick<UserRow, 'id' | 'name' | 'ch' | 'rating' | 'games' | 'wins' | 'xp' | 'photo'> & { pid: string })[];
    const out = rows.map((r, i) => ({ rank: i + 1, name: r.name, ch: r.ch, photo: r.photo ?? null, rating: r.rating, games: r.games, wins: r.wins, me: r.id === meId, level: levelOf(r.xp ?? 0), pid: r.pid, title: this.wornTitle(r.id) }));
    let me: LeaderRow | null = null;
    const u = meId ? this.get(meId) : undefined;
    const mine = meId ? this.db.prepare('SELECT rating, games, wins FROM ratings WHERE user_id = ? AND game = ?').get(meId, game) as { rating: number; games: number; wins: number } | undefined : undefined;
    if (u && mine && mine.games >= 3) {
      const above = this.db.prepare('SELECT COUNT(*) AS c FROM ratings WHERE game = ? AND games >= 3 AND rating > ?').get(game, mine.rating) as { c: number };
      me = { rank: Number(above.c) + 1, name: u.name, ch: u.ch, photo: u.photo ?? null, rating: mine.rating, games: mine.games, wins: mine.wins, me: true };
    }
    return { rows: out, me };
  }

  publicUser(u: UserRow): PublicUser {
    const now = Date.now(), season = this.seasonState(u.id);
    // no full-screen ads: with the season pass, until the season ends
    const adFreeUntil = u.ad_free_until ?? 0;   // only the no-ads plan (199 EGP a month) removes ads; the season pass doesn't
    return { ...toPublic(u), adFreeUntil, titles: this.titlesOf(u.id, now), title: this.wornTitle(u.id, now), chest: this.chestState(u.id, now), tutorial: !!u.tutorial, ...(prayerOn() ? { prayerPush: u.prayer_push !== 0 } : {}),   // left out: the app hides the switch
       gov: u.gov || null, govNext: u.gov ? (u.gov_at ?? 0) + GOV_LOCK_DAYS * 86_400_000 : 0, country: u.country || null, ludoColor: u.ludo_color ?? -1, leagues: this.leaguesOf(u.id, now), wheel: this.wheelState(u, now), xp: u.xp ?? 0, level: levelOf(u.xp ?? 0), streak: u.streak ?? 0, daily: this.dailyState(u), code: this.friendCode(u.id), ratings: this.ratingsOf(u.id),
      adsLeft: Math.max(0, ECONOMY.adsPerDay - this.adsToday(u.id)), skins: this.skinsOf(u.id),
      skinAds: this.skinAdsOf(u.id), skinAdsLeft: Math.max(0, ECONOMY.skinAdsPerDay - this.skinAdsToday(u.id)),
      missions: this.missions(u.id), missionsAt: nextCairoDay(now), season, boosts: this.boostsOf(u.id), packs: this.packsOf(u.id), vipUntil: this.vipUntil(u.id),
      canRefer: !u.ref_by && now - u.created < REFER_DAYS * 86_400_000, referred: !!u.ref_by, muted: (u.muted_until ?? 0) > now ? u.muted_until : 0 };
  }

  /* ---------- daily missions ---------- */

  /** Today's three missions with how far along they are. */
  missions(uid: string, now = Date.now()) {
    const day = cairoDay(now);
    const rows = this.db.prepare('SELECT id, have, claimed FROM missions WHERE user_id = ? AND day = ?').all(uid, day) as { id: string; have: number; claimed: number }[];
    return missionsFor(uid, day).map(m => {
      const r = rows.find(x => x.id === m.id);
      return { id: m.id, game: m.game, kind: m.kind, need: m.need, have: Math.min(m.need, r?.have ?? 0), coins: m.coins, xp: m.xp, online: !!m.online, claimed: !!r?.claimed };
    });
  }
  /** A finished game moves today's missions on. Returns the missions it just completed. */
  missionProgress(uid: string, ev: MissionEvent, now = Date.now()): string[] {
    const day = cairoDay(now), done: string[] = [];
    for (const m of missionsFor(uid, day)) {
      if (!counts(m, ev)) continue;
      const r = this.db.prepare('SELECT have FROM missions WHERE user_id = ? AND day = ? AND id = ?').get(uid, day, m.id) as { have: number } | undefined;
      const before = r?.have ?? 0;
      if (before >= m.need) continue;
      this.db.prepare('INSERT INTO missions (user_id, day, id, have) VALUES (?, ?, ?, 1) ON CONFLICT(user_id, day, id) DO UPDATE SET have = have + 1').run(uid, day, m.id);
      if (before + 1 >= m.need) done.push(m.id);
    }
    return done;
  }
  /** Collect a finished mission's reward (once). */
  missionClaim(uid: string, id: string, now = Date.now()): { coins: number; xp: number } | string {
    const day = cairoDay(now);
    const m = missionsFor(uid, day).find(x => x.id === id);
    if (!m) return 'bad_mission';
    const r = this.db.prepare('SELECT have, claimed FROM missions WHERE user_id = ? AND day = ? AND id = ?').get(uid, day, id) as { have: number; claimed: number } | undefined;
    if (!r || r.have < m.need) return 'mission_not_done';
    if (r.claimed) return 'already_claimed';
    const ch = this.db.prepare('UPDATE missions SET claimed = 1 WHERE user_id = ? AND day = ? AND id = ? AND claimed = 0').run(uid, day, id);
    if (!Number(ch.changes)) return 'already_claimed';
    const ev = activeEvent(now), coins = ev && ev.missionMult > 1 ? Math.round(m.coins * ev.missionMult) : m.coins;   // an event: more coins
    this.addCoins(uid, coins); this.logCoins(uid, 'mission', coins);
    this.addSeasonSp(uid, MISSION_SP, now);
    // one more for the weekly chest
    this.db.prepare('INSERT INTO chest (week, user_id, done) VALUES (?, ?, 1) ON CONFLICT(week, user_id) DO UPDATE SET done = done + 1').run(weekKey(now), uid);
    return { coins, xp: m.xp };
  }

  /** The weekly chest: how many missions were collected this week, and which steps were opened. */
  chestState(uid: string, now = Date.now()) {
    const week = weekKey(now);
    const r = this.db.prepare('SELECT done, opened FROM chest WHERE week = ? AND user_id = ?').get(week, uid) as { done: number; opened: string } | undefined;
    let opened: number[] = []; try { opened = JSON.parse(r?.opened || '[]'); } catch { /* none */ }
    return { week, done: r?.done ?? 0, opened, steps: CHEST.steps, coins: CHEST.coins };
  }
  /** Opens one step of the chest (0, 1, 2). */
  chestOpen(uid: string, step: number, now = Date.now()): { coins: number; xp: number } | string {
    const st = this.chestState(uid, now);
    if (!Number.isInteger(step) || step < 0 || step >= CHEST.steps.length) return 'bad_step';
    if (st.done < CHEST.steps[step]) return 'chest_locked';
    if (st.opened.includes(step)) return 'already_claimed';
    this.db.prepare('UPDATE chest SET opened = ? WHERE week = ? AND user_id = ?').run(JSON.stringify([...st.opened, step]), st.week, uid);
    this.addCoins(uid, CHEST.coins[step]); this.logCoins(uid, 'chest', CHEST.coins[step]);
    return { coins: CHEST.coins[step], xp: CHEST.xp[step] };
  }

  /* ---------- the season pass ---------- */

  private seasonRow(uid: string, season: string) {
    return this.db.prepare('SELECT sp, premium, free, prem FROM season WHERE user_id = ? AND season = ?').get(uid, season) as { sp: number; premium: number; free: string; prem: string } | undefined;
  }
  seasonState(uid: string, now = Date.now()) {
    const id = passSeasonOf(now), r = this.seasonRow(uid, id);
    const list = (j: string | undefined) => { try { return (JSON.parse(j || '[]') as number[]).filter(n => Number.isInteger(n)); } catch { return []; } };
    const sp = r?.sp ?? 0;
    return { id, endsAt: passEndsAt(now), sp, tier: tierOf(sp), premium: !!r?.premium, free: list(r?.free), prem: list(r?.prem), price: SEASON_PASS.coins, egp: SEASON_PASS.egp, spPerTier: SP_PER_TIER, tiers: TIERS };
  }
  /** Season points; returns the tier before and after. */
  addSeasonSp(uid: string, n: number, now = Date.now()): { from: number; to: number } {
    const id = passSeasonOf(now), before = this.seasonRow(uid, id)?.sp ?? 0;
    const ev = activeEvent(now); if (ev && ev.spMult > 1) n = Math.round(n * ev.spMult);   // an event: more season points
    if (!SEASON_PASS.enabled) return { from: tierOf(before), to: tierOf(before) };   // the season is switched off
    this.db.prepare('INSERT INTO season (user_id, season, sp) VALUES (?, ?, ?) ON CONFLICT(user_id, season) DO UPDATE SET sp = sp + excluded.sp').run(uid, id, n);
    return { from: tierOf(before), to: tierOf(before + n) };
  }
  /** Open the premium track for this season: a Google Play purchase only (`paid`); coins can't open it any more. */
  seasonPremium(uid: string, paid: boolean, now = Date.now()): string | null {
    if (!paid) return 'premium_store_only';
    const id = passSeasonOf(now);
    if (this.seasonRow(uid, id)?.premium) return 'already_premium';
    this.db.prepare('INSERT INTO season (user_id, season, premium) VALUES (?, ?, 1) ON CONFLICT(user_id, season) DO UPDATE SET premium = 1').run(uid, id);
    return null;
  }
  /* ---------- boosts (the inventory) ---------- */

  /** Every boost kind: how many are kept, and how many matches the active one still covers. */
  boostsOf(uid: string): Record<BoostKind, { owned: number; left: number }> {
    const out = {} as Record<BoostKind, { owned: number; left: number }>;
    for (const k of Object.keys(BOOSTS) as BoostKind[]) out[k] = { owned: 0, left: 0 };
    for (const r of this.db.prepare('SELECT kind, owned, left FROM boosts WHERE user_id = ?').all(uid) as { kind: string; owned: number; left: number }[])
      if (r.kind in out) out[r.kind as BoostKind] = { owned: r.owned, left: r.left };
    return out;
  }
  addBoost(uid: string, kind: BoostKind, n = 1) {
    this.db.prepare('INSERT INTO boosts (user_id, kind, owned) VALUES (?, ?, ?) ON CONFLICT(user_id, kind) DO UPDATE SET owned = owned + excluded.owned').run(uid, kind, n);
  }
  /** Switch a kept boost on: it covers the next matches (added to any still running). */
  useBoost(uid: string, kind: BoostKind): string | null {
    const r = this.db.prepare('UPDATE boosts SET owned = owned - 1, left = left + ? WHERE user_id = ? AND kind = ? AND owned > 0').run(BOOSTS[kind].matches, uid, kind);
    return Number(r.changes) ? null : 'no_boost';
  }
  /** A match for coins finished: uses up one match of the active boost; true when one was on for it. */
  boostMatch(uid: string, kind: BoostKind): boolean {
    return !!Number(this.db.prepare('UPDATE boosts SET left = left - 1 WHERE user_id = ? AND kind = ? AND left > 0').run(uid, kind).changes);
  }

  /** Collect a tier's reward on one track. */
  seasonClaim(uid: string, tier: number, track: 'free' | 'prem', now = Date.now()): { coins?: number; skin?: string; boost?: BoostKind } | string {
    if (!SEASON_PASS.enabled) return 'season_off';
    const st = this.seasonState(uid, now);
    if (!Number.isInteger(tier) || tier < 1 || tier > SEASON_TIERS) return 'bad_tier';
    if (tier > st.tier) return 'tier_locked';
    if (track === 'prem' && !st.premium) return 'not_premium';
    const got = track === 'free' ? st.free : st.prem;
    if (got.includes(tier)) return 'already_claimed';
    const reward = TIERS[tier - 1][track];
    this.db.exec('BEGIN');
    try {
      this.db.prepare(`INSERT INTO season (user_id, season, ${track}) VALUES (?, ?, ?) ON CONFLICT(user_id, season) DO UPDATE SET ${track} = excluded.${track}`)
        .run(uid, st.id, JSON.stringify([...got, tier]));
      if ('coins' in reward) this.addCoins(uid, reward.coins);
      else if ('boost' in reward) this.addBoost(uid, reward.boost);
      else this.db.prepare('INSERT OR IGNORE INTO user_skins (user_id, skin, ts) VALUES (?, ?, ?)').run(uid, reward.skin, now);
      this.db.exec('COMMIT');
    } catch (e) { this.db.exec('ROLLBACK'); throw e; }
    if ('coins' in reward) { this.logCoins(uid, 'season', reward.coins); return { coins: reward.coins }; }
    if ('boost' in reward) return { boost: reward.boost };
    return { skin: reward.skin };
  }

  /* ---------- referrals: both get 50K when the invited friend finishes a first game ---------- */

  /** A new player says who invited them (their friend code). */
  setReferrer(uid: string, code: string): string | null {
    const u = this.get(uid); if (!u) return 'bad_code';
    if (u.ref_by) return 'already_referred';
    if (Date.now() - u.created > REFER_DAYS * 86_400_000) return 'too_late';
    const by = this.byFriendCode(code.trim().replace(/[^a-z0-9]/gi, ''));
    if (!by) return 'bad_code';
    if (by.id === uid) return 'friend_self';
    if (by.ref_by === uid) return 'bad_code';   // two accounts can't refer each other
    this.db.prepare('UPDATE users SET ref_by = ? WHERE id = ? AND ref_by IS NULL').run(by.id, uid);
    return null;
  }
  /** After the invited player's first finished game: both get the bonus (once; at most REFER_MAX per inviter). */
  referralFirstGame(uid: string): { referrer: string; coins: number; name: string } | null {
    const u = this.get(uid);
    if (!u?.ref_by || u.ref_paid) return null;
    const r = this.db.prepare('UPDATE users SET ref_paid = 1 WHERE id = ? AND ref_paid = 0').run(uid);
    if (!Number(r.changes)) return null;
    const paidBefore = Number((this.db.prepare('SELECT COUNT(*) AS n FROM users WHERE ref_by = ? AND ref_paid = 1').get(u.ref_by) as { n: number }).n) - 1;
    const REFER_BONUS = referBonus();
    this.addCoins(uid, REFER_BONUS); this.logCoins(uid, 'referral', REFER_BONUS);
    if (paidBefore < REFER_MAX && this.get(u.ref_by)) { this.addCoins(u.ref_by, REFER_BONUS); this.logCoins(u.ref_by, 'referral', REFER_BONUS); }
    return { referrer: u.ref_by, coins: REFER_BONUS, name: u.name };
  }

  /* ---------- the weekly tournament's sign-ups ---------- */

  tourneyJoin(event: string, uid: string) { this.db.prepare('INSERT OR IGNORE INTO tourney_reg (event, user_id, ts) VALUES (?, ?, ?)').run(event, uid, Date.now()); }
  tourneyLeave(event: string, uid: string) { this.db.prepare('DELETE FROM tourney_reg WHERE event = ? AND user_id = ?').run(event, uid); }
  tourneyRegs(event: string): string[] { return (this.db.prepare('SELECT user_id FROM tourney_reg WHERE event = ? ORDER BY ts').all(event) as { user_id: string }[]).map(r => r.user_id); }
  tourneyIn(event: string, uid: string): boolean { return !!this.db.prepare('SELECT 1 FROM tourney_reg WHERE event = ? AND user_id = ?').get(event, uid); }

  /** Skins this player bought in the shop. */
  skinsOf(id: string): string[] { return (this.db.prepare('SELECT skin FROM user_skins WHERE user_id = ? ORDER BY ts').all(id) as { skin: string }[]).map(r => r.skin); }
  /** Buy a skin with coins. Returns an error code, or null when bought. */
  buySkin(id: string, skin: string): string | null {
    const s = skinById(skin);
    if (!s || s.price === 0 || s.pass) return 'bad_skin';
    if (this.skinsOf(id).includes(skin)) return null;
    if (s.event && activeEvent()?.kind !== s.event) return 'not_on_sale';   // a limited skin: only during its event
    if (this.coinsOf(id) < s.price) return 'not_enough_coins';
    this.db.exec('BEGIN');
    try {
      this.db.prepare('INSERT INTO user_skins (user_id, skin, ts) VALUES (?, ?, ?)').run(id, skin, Date.now());
      this.addCoins(id, -s.price); this.logCoins(id, 'skin', -s.price);
      this.db.exec('COMMIT');
    } catch (e) { this.db.exec('ROLLBACK'); throw e; }
    this.equipSkin(id, skin);   // wear it straight away
    return null;
  }
  /** Ads watched towards skins not won yet: { skin id: ads watched }. */
  skinAdsOf(id: string): Record<string, number> {
    const owned = new Set(this.skinsOf(id)), out: Record<string, number> = {};
    for (const r of this.db.prepare('SELECT skin, n FROM skin_ads WHERE user_id = ? AND n > 0').all(id) as { skin: string; n: number }[]) if (!owned.has(r.skin)) out[r.skin] = r.n;
    return out;
  }
  /** Ads watched towards skins today (Cairo day). */
  skinAdsToday(id: string, now = Date.now()): number {
    return (this.db.prepare('SELECT n FROM skin_ads_day WHERE user_id = ? AND day = ?').get(id, cairoDay(now)) as { n: number } | undefined)?.n ?? 0;
  }
  /** Can this skin be earned by ads right now? An error code, or null. */
  skinAdCheck(id: string, skin: string): string | null {
    const s = skinById(skin), need = adsForSkin(s);
    if (!s || !need) return 'bad_skin';
    if (this.skinsOf(id).includes(skin)) return 'owned';
    if (s.event && activeEvent()?.kind !== s.event) return 'not_on_sale';
    if (this.skinAdsToday(id) >= ECONOMY.skinAdsPerDay) return 'skin_ad_limit';
    return null;
  }
  /** One ad watched towards a skin: counts it, and gives (and wears) the skin when enough are watched. */
  addSkinAd(id: string, skin: string, now = Date.now()): { n: number; need: number; won: boolean } | null {
    if (this.skinAdCheck(id, skin)) return null;
    const need = adsForSkin(skinById(skin));
    this.db.exec('BEGIN');
    let n = 0;
    try {
      this.db.prepare('INSERT INTO skin_ads_day (user_id, day, n) VALUES (?, ?, 1) ON CONFLICT(user_id, day) DO UPDATE SET n = n + 1').run(id, cairoDay(now));
      this.db.prepare('INSERT INTO skin_ads (user_id, skin, n) VALUES (?, ?, 1) ON CONFLICT(user_id, skin) DO UPDATE SET n = n + 1').run(id, skin);
      n = (this.db.prepare('SELECT n FROM skin_ads WHERE user_id = ? AND skin = ?').get(id, skin) as { n: number }).n;
      if (n >= need) {
        this.db.prepare('INSERT INTO user_skins (user_id, skin, ts) VALUES (?, ?, ?)').run(id, skin, now);
        this.db.prepare('DELETE FROM skin_ads WHERE user_id = ? AND skin = ?').run(id, skin);
      }
      this.db.exec('COMMIT');
    } catch (e) { this.db.exec('ROLLBACK'); throw e; }
    if (n >= need) this.equipSkin(id, skin);
    return { n: Math.min(n, need), need, won: n >= need };
  }
  /** Signed-in players with a phone for push who haven't collected today's daily reward, and their streak day. */
  dailyPushTargets(quietMs: number, now = Date.now()): { token: string; user_id: string; lang: string; day: number }[] {
    const today = cairoDay(now), yesterday = cairoDay(now - 86_400_000);
    const rows = this.db.prepare(`SELECT p.token, p.user_id, p.lang, u.bonus_day, u.streak FROM push_tokens p JOIN users u ON u.id = p.user_id
      WHERE u.seen < ? AND u.banned = 0 AND (u.bonus_day IS NULL OR u.bonus_day <> ?)
      AND (u.google_sub IS NOT NULL OR u.apple_sub IS NOT NULL OR u.fb_sub IS NOT NULL OR u.phone IS NOT NULL OR u.pg_id IS NOT NULL OR u.email IS NOT NULL)`)
      .all(now - quietMs, today) as { token: string; user_id: string; lang: string; bonus_day: string | null; streak: number | null }[];
    return rows.map(r => ({ token: r.token, user_id: r.user_id, lang: r.lang, day: r.bonus_day === yesterday ? (r.streak ?? 0) + 1 : 1 }));
  }
  /** Wear a skin the player owns (or a free one). */
  equipSkin(id: string, skin: string): string | null {
    const s = skinById(skin);
    if (!s) return 'bad_skin';
    if (!isFree(s) && !this.skinsOf(id).includes(skin)) return 'not_owned';
    const u = this.get(id); if (!u) return 'bad_skin';
    const equip = { ...parseEquip(u.equip), [s.cat]: skin };
    this.db.prepare('UPDATE users SET equip = ? WHERE id = ?').run(JSON.stringify(equip), id);
    return null;
  }

  /** A store purchase seen before (same purchase token), or undefined. */
  purchase(token: string) { return this.db.prepare('SELECT * FROM purchases WHERE token = ?').get(token) as { user_id: string; product: string; coins: number; until: number } | undefined; }
  /** Credit a coin pack once per purchase token. Returns false if that token was already used. */
  creditPack(uid: string, token: string, product: string, orderId: string | null, coins: number): boolean {
    if (this.purchase(token)) return false;
    this.db.prepare('INSERT INTO purchases (token, user_id, product, order_id, ts, coins) VALUES (?, ?, ?, ?, ?, ?)').run(token, uid, product, orderId, Date.now(), coins);
    this.addCoins(uid, coins); this.logCoins(uid, 'buy', coins);
    return true;
  }
  /** The ad-free plan: paid until `until` (a renewal keeps the same token and moves the date on). */
  setAdFree(uid: string, token: string, product: string, orderId: string | null, until: number) {
    this.db.prepare(`INSERT INTO purchases (token, user_id, product, order_id, ts, until) VALUES (?, ?, ?, ?, ?, ?)
      ON CONFLICT(token) DO UPDATE SET until = excluded.until, order_id = excluded.order_id`).run(token, uid, product, orderId, Date.now(), until);
    this.db.prepare('UPDATE users SET ad_free_until = MAX(COALESCE(ad_free_until, 0), ?) WHERE id = ?').run(until, uid);   // no-ads and VIP: the later one counts
  }

  /* ---------- packs and VIP (shared/shop.ts) ---------- */

  /** The one-time packs a player has bought. */
  packsOf(uid: string): string[] {
    const ids = ITEM_PACKS.map(p => p.id);
    return (this.db.prepare(`SELECT DISTINCT product FROM purchases WHERE user_id = ? AND product IN (${ids.map(() => '?').join(',')})`).all(uid, ...ids) as { product: string }[]).map(r => r.product);
  }
  /** What a bought pack gives: its skins and boosts (its stickers come with owning the pack). */
  grantPack(uid: string, p: ItemPack, now = Date.now()) {
    for (const s of p.skins ?? []) this.db.prepare('INSERT OR IGNORE INTO user_skins (user_id, skin, ts) VALUES (?, ?, ?)').run(uid, s, now);
    if (p.boosts) this.addBoost(uid, 'win2x', p.boosts);
  }
  /** VIP paid until (0: never). */
  vipUntil(uid: string): number {
    return Number((this.db.prepare('SELECT MAX(until) AS u FROM purchases WHERE user_id = ? AND product = ?').get(uid, VIP.id) as { u: number | null } | undefined)?.u ?? 0);
  }
  /** VIP's weekly double-win boost: given when a week has passed since the last one. True when one was given. */
  vipWeekly(uid: string, now = Date.now()): boolean {
    if (this.vipUntil(uid) <= now) return false;
    const at = Number((this.db.prepare('SELECT at FROM vip_gifts WHERE user_id = ?').get(uid) as { at: number } | undefined)?.at ?? 0);
    if (now - at < VIP.weekDays * 86_400_000) return false;
    this.db.prepare('INSERT INTO vip_gifts (user_id, at) VALUES (?, ?) ON CONFLICT(user_id) DO UPDATE SET at = excluded.at').run(uid, now);
    this.addBoost(uid, 'win2x');
    return true;
  }

  /** Rows changed since the database was opened (to skip backups when nothing happened). */
  /* ---------- push reminders ---------- */

  savePushToken(uid: string, token: string, lang: string, platform: string) {
    this.db.prepare('INSERT INTO push_tokens (token, user_id, lang, platform, ts) VALUES (?, ?, ?, ?, ?) ON CONFLICT(token) DO UPDATE SET user_id = excluded.user_id, lang = excluded.lang, ts = excluded.ts')
      .run(token, uid, lang, platform, Date.now());
  }
  /** The lucky wheel today: spins used, ads watched towards the next one, what the next one costs. */
  wheelState(u: UserRow, now = Date.now()): { spins: number; ads: number; cost: number; ready: boolean; max: number } {
    const today = u.wheel_day === cairoDay(now);
    const spins = today ? u.wheel_spins ?? 0 : 0, ads = today ? u.wheel_ads ?? 0 : 0;
    const cost = wheelCost(spins + 1);
    return { spins, ads, cost, ready: spins < WHEEL.maxSpins && ads >= cost, max: WHEEL.maxSpins };
  }
  /** One ad watched towards the next spin. */
  wheelAd(id: string, now = Date.now()): boolean {
    const u = this.get(id); if (!u) return false;
    const st = this.wheelState(u, now);
    if (st.spins >= WHEEL.maxSpins || st.ads >= st.cost) return false;
    this.db.prepare('UPDATE users SET wheel_day = ?, wheel_spins = ?, wheel_ads = ? WHERE id = ?').run(cairoDay(now), st.spins, st.ads + 1, id);
    return true;
  }
  /** A spin: picks the prize (by the segments' weights), pays it, and starts counting ads for the next one. */
  wheelSpin(id: string, now = Date.now(), rnd = Math.random): { index: number; coins: number } | null {
    const u = this.get(id); if (!u) return null;
    const st = this.wheelState(u, now);
    if (!st.ready) return null;
    const total = WHEEL.segments.reduce((a, s) => a + s.w, 0);
    let r = rnd() * total, index = 0;
    for (; index < WHEEL.segments.length - 1; index++) { r -= WHEEL.segments[index].w; if (r < 0) break; }
    const coins = WHEEL.segments[index].coins;
    this.db.prepare('UPDATE users SET wheel_day = ?, wheel_spins = ?, wheel_ads = 0, coins = coins + ? WHERE id = ?').run(cairoDay(now), st.spins + 1, coins, id);
    this.logCoins(id, 'wheel', coins);
    return { index, coins };
  }

  /** Phones to remind at prayer times: everyone with notifications on who hasn't turned these off. */
  prayerPushTargets(): { token: string; lang: string }[] {
    return this.db.prepare('SELECT p.token, p.lang FROM push_tokens p JOIN users u ON u.id = p.user_id WHERE u.banned = 0 AND u.prayer_push != 0').all() as { token: string; lang: string }[];
  }
  setPrayerPush(uid: string, on: boolean) { this.db.prepare('UPDATE users SET prayer_push = ? WHERE id = ?').run(on ? 1 : 0, uid); }
  dropPushToken(token: string) { this.db.prepare('DELETE FROM push_tokens WHERE token = ?').run(token); }
  /** Every phone to remind, skipping players who were in the game in the last `quietMs`. */
  pushTargets(quietMs: number): { token: string; user_id: string; lang: string; name: string; coins: number }[] {
    return this.db.prepare(`SELECT p.token, p.user_id, p.lang, u.name, u.coins FROM push_tokens p JOIN users u ON u.id = p.user_id WHERE u.seen < ?`)
      .all(Date.now() - quietMs) as { token: string; user_id: string; lang: string; name: string; coins: number }[];
  }
  pushTokensOf(uid: string): { token: string; lang: string }[] { return this.db.prepare('SELECT token, lang FROM push_tokens WHERE user_id = ?').all(uid) as { token: string; lang: string }[]; }
  metaGet(k: string): string | null { return (this.db.prepare('SELECT v FROM meta WHERE k = ?').get(k) as { v: string } | undefined)?.v ?? null; }
  /** Meta rows whose key starts with `prefix`, newest key first. */
  metaLike(prefix: string) { return this.db.prepare("SELECT k, v FROM meta WHERE k LIKE ? || '%' ORDER BY k DESC").all(prefix) as { k: string; v: string }[]; }
  metaSet(k: string, v: string) { this.db.prepare('INSERT INTO meta (k, v) VALUES (?, ?) ON CONFLICT(k) DO UPDATE SET v = excluded.v').run(k, v); }

  /* ---------- the monthly money prize: the first of the month's prize race wins EGP, paid by hand ---------- */

  /** A finished matchmade online game counts in the month's prize race: 3 points a win, 1 for playing. Rooms with
   *  friends never count (no playing against yourself or a friend for the prize), and nothing bought changes it. */
  addPrizeRace(uid: string, won: boolean, month: string, now = Date.now()) {
    this.db.prepare(`INSERT INTO prize_race (month, user_id, points, games, wins, ts) VALUES (?, ?, ?, 1, ?, ?)
      ON CONFLICT(month, user_id) DO UPDATE SET points = points + excluded.points, games = games + 1, wins = wins + excluded.wins, ts = excluded.ts`)
      .run(month, uid, won ? 3 : 1, won ? 1 : 0, now);
  }
  /** The month's prize race: players with at least `minGames` games, best first (ties: more wins, then who got there first). */
  prizeRace(month: string, minGames = 0, limit = 10) {
    return this.db.prepare(`SELECT r.user_id AS id, u.pid, u.name, u.ch, u.photo, r.points, r.games, r.wins FROM prize_race r JOIN users u ON u.id = r.user_id
      WHERE r.month = ? AND r.games >= ? AND u.banned = 0 ORDER BY r.points DESC, r.wins DESC, r.ts ASC LIMIT ?`)
      .all(month, minGames, limit) as { id: string; pid: string; name: string; ch: number; photo: string | null; points: number; games: number; wins: number }[];
  }
  /** A player's place in the month's prize race (rank among those with enough games; 0 while short of them). */
  prizeRaceOf(uid: string, month: string, minGames = 0): { rank: number; points: number; games: number; wins: number } {
    const r = this.db.prepare('SELECT points, games, wins, ts FROM prize_race WHERE month = ? AND user_id = ?').get(month, uid) as { points: number; games: number; wins: number; ts: number } | undefined;
    if (!r) return { rank: 0, points: 0, games: 0, wins: 0 };
    if (r.games < minGames) return { rank: 0, points: r.points, games: r.games, wins: r.wins };
    const above = this.db.prepare(`SELECT COUNT(*) AS c FROM prize_race p JOIN users u ON u.id = p.user_id WHERE p.month = ? AND p.games >= ? AND u.banned = 0
      AND (p.points > ? OR (p.points = ? AND (p.wins > ? OR (p.wins = ? AND p.ts < ?))))`).get(month, minGames, r.points, r.points, r.wins, r.wins, r.ts) as { c: number };
    return { rank: Number(above.c) + 1, points: r.points, games: r.games, wins: r.wins };
  }


  /** The prize for a game's month (once): waiting for the winner's Vodafone Cash number. */
  createPrize(uid: string, month: string, game: string, egp: number, now = Date.now()): number | null {
    const r = this.db.prepare("INSERT OR IGNORE INTO prizes (user_id, month, game, egp, status, ts) VALUES (?, ?, ?, ?, 'unclaimed', ?)").run(uid, month, game, egp, now);
    return Number(r.changes) ? Number(r.lastInsertRowid) : null;
  }
  /** A player's prizes, newest first. */
  prizesOf(uid: string, limit = 12): PrizeRow[] {
    return (this.db.prepare('SELECT * FROM prizes WHERE user_id = ? ORDER BY id DESC LIMIT ?').all(uid, limit) as PrizeDb[]).map(toPrize);
  }
  /** The winner gives the number to pay to. Returns an error code, or null. */
  claimPrize(uid: string, id: number, phone: string, now = Date.now(), method: 'vf' | 'instapay' = 'vf'): string | null {
    const p = this.db.prepare('SELECT * FROM prizes WHERE id = ?').get(id) as PrizeDb | undefined;
    if (!p || p.user_id !== uid) return 'prize_gone';
    if (p.status !== 'unclaimed') return p.status === 'pending' ? 'prize_waiting' : 'prize_gone';
    this.db.prepare("UPDATE prizes SET status = 'pending', phone = ?, method = ?, claim_ts = ?, note = NULL WHERE id = ?").run(phone, method, now, id);
    return null;
  }
  prizesAll(status: string | null, limit = 300): (PrizeDb & { name: string; pid: string })[] {
    const where = status ? 'WHERE p.status = ?' : '';
    const args: (string | number)[] = status ? [status, limit] : [limit];
    return this.db.prepare(`SELECT p.*, u.name, u.pid FROM prizes p LEFT JOIN users u ON u.id = p.user_id ${where} ORDER BY p.id DESC LIMIT ?`).all(...args) as (PrizeDb & { name: string; pid: string })[];
  }
  /** The team paid it, turned it down for good, or asks the winner for the number again. Returns the prize, or null. */
  settlePrize(id: number, action: 'paid' | 'reject' | 'again', note: string, now = Date.now()): PrizeDb | null {
    const p = this.db.prepare('SELECT * FROM prizes WHERE id = ?').get(id) as PrizeDb | undefined;
    if (!p || (action === 'paid' && p.status !== 'pending') || (action === 'again' && p.status !== 'pending') || (action === 'reject' && !['pending', 'unclaimed'].includes(p.status))) return null;
    const status = action === 'paid' ? 'paid' : action === 'reject' ? 'rejected' : 'unclaimed';
    this.db.prepare('UPDATE prizes SET status = ?, done_ts = ?, note = ? WHERE id = ?').run(status, action === 'again' ? null : now, note.slice(0, 200) || null, id);
    return { ...p, status };
  }
  /** Prizes nobody claimed in time. Returns how many. */
  expirePrizes(days: number, now = Date.now()): number {
    return Number(this.db.prepare("UPDATE prizes SET status = 'expired', done_ts = ? WHERE status = 'unclaimed' AND ts < ?").run(now, now - days * 86_400_000).changes);
  }
  prizeGet(id: number) { return this.db.prepare('SELECT * FROM prizes WHERE id = ?').get(id) as PrizeDb | undefined; }

  /* ---------- analytics (the dashboard) ---------- */

  /** New players day by day, and how many of them came back 1, 3 and 7 days later. */
  retention(days = 21, now = Date.now()) {
    const out: { day: string; joined: number; d1: number; d3: number; d7: number; d1Ready: boolean; d3Ready: boolean; d7Ready: boolean }[] = [];
    const today = cairoDay(now);
    const plus = (day: string, n: number) => cairoDay(Date.parse(day + 'T12:00:00Z') + n * 86_400_000);
    for (let i = days; i >= 1; i--) {
      const end = nextCairoDay(now - i * 86_400_000), start = end - 86_400_000, day = cairoDay(start + 3_600_000);
      const joined = this.n('SELECT COUNT(*) AS n FROM users WHERE created >= ? AND created < ?', start, end);
      const back = (k: number) => this.n(`SELECT COUNT(*) AS n FROM users u JOIN user_days d ON d.user_id = u.id AND d.day = ? WHERE u.created >= ? AND u.created < ?`, plus(day, k), start, end);
      out.push({ day, joined, d1: back(1), d3: back(3), d7: back(7), d1Ready: plus(day, 1) < today, d3Ready: plus(day, 3) < today, d7Ready: plus(day, 7) < today });
    }
    return out;
  }
  /** What new players (joined in the last `days` days) went on to do: where they drop off. */
  funnel(days = 30, now = Date.now()) {
    const since = now - days * 86_400_000;
    const did = (name: string) => this.n('SELECT COUNT(DISTINCT t.user_id) AS n FROM track t JOIN users u ON u.id = t.user_id WHERE u.created >= ? AND t.name = ?', since, name);
    return [
      { step: 'Opened the game', n: this.n('SELECT COUNT(*) AS n FROM users WHERE created >= ?', since) },
      { step: 'Started the first-game guide', n: did('guide_start') },
      { step: 'Finished a game against the computer', n: did('practice') },
      { step: 'Played an online game', n: did('online') },
      { step: 'Came back another day', n: this.n('SELECT COUNT(*) AS n FROM users u WHERE u.created >= ? AND (SELECT COUNT(*) FROM user_days d WHERE d.user_id = u.id) >= 2', since) },
      { step: 'Signed in (Google, Apple, Facebook or phone)', n: this.n('SELECT COUNT(*) AS n FROM users WHERE created >= ? AND (google_sub IS NOT NULL OR apple_sub IS NOT NULL OR fb_sub IS NOT NULL OR phone IS NOT NULL OR email IS NOT NULL)', since) },
      { step: 'Played 10+ online games', n: this.n('SELECT COUNT(*) AS n FROM users WHERE created >= ? AND games >= 10', since) },
    ];
  }
  /** Games per game in the last `days` days: online (finished matches) and against the computer. */
  gamesByGame(days = 7, now = Date.now()) {
    const since = now - days * 86_400_000;
    const online = this.db.prepare('SELECT mode, COUNT(*) AS n FROM matches WHERE ended >= ? GROUP BY mode').all(since) as { mode: string; n: number }[];
    const practice = this.db.prepare("SELECT game, COUNT(*) AS n FROM track WHERE name = 'practice' AND ts >= ? GROUP BY game").all(since) as { game: string; n: number }[];
    return { online, practice };
  }
  /** When people play: online games by hour of the day (Cairo), last `days` days. */
  byHour(days = 14, now = Date.now()) {
    const rows = this.db.prepare('SELECT ended FROM matches WHERE ended >= ?').all(now - days * 86_400_000) as { ended: number }[];
    const hours = Array.from({ length: 24 }, () => 0);
    for (const r of rows) hours[new Date(r.ended + 3 * 3_600_000).getUTCHours()]++;
    return hours;
  }

  /* ---------- the dashboard (/admin) ---------- */

  private one<T>(sql: string, ...a: (string | number | null)[]): T { return this.db.prepare(sql).get(...a) as T; }
  private n(sql: string, ...a: (string | number | null)[]): number { return Number((this.db.prepare(sql).get(...a) as { n: number | null }).n ?? 0); }

  /** The numbers on the dashboard's front page. */
  adminOverview(now = Date.now()) {
    const day = nextCairoDay(now) - 86_400_000, week = now - 7 * 86_400_000;
    const season = passSeasonOf(now);
    return {
      players: this.n('SELECT COUNT(*) AS n FROM users'),
      signedIn: this.n('SELECT COUNT(*) AS n FROM users WHERE google_sub IS NOT NULL OR apple_sub IS NOT NULL OR fb_sub IS NOT NULL OR phone IS NOT NULL OR email IS NOT NULL'),
      newToday: this.n('SELECT COUNT(*) AS n FROM users WHERE created >= ?', day),
      activeToday: this.n('SELECT COUNT(*) AS n FROM users WHERE seen >= ?', day),
      activeWeek: this.n('SELECT COUNT(*) AS n FROM users WHERE seen >= ?', week),
      gamesToday: this.n('SELECT COUNT(*) AS n FROM matches WHERE ended >= ?', day),
      coinsHeld: this.n('SELECT SUM(coins) AS n FROM users'),
      houseFeesToday: this.n("SELECT SUM(fee) AS n FROM coin_log WHERE ts >= ?", day),
      purchasesToday: this.n('SELECT COUNT(*) AS n FROM purchases WHERE ts >= ?', day),
      purchasesWeek: this.n('SELECT COUNT(*) AS n FROM purchases WHERE ts >= ?', week),
      seasonPremium: this.n('SELECT COUNT(*) AS n FROM season WHERE season = ? AND premium = 1', season),
      prizePending: this.n("SELECT COUNT(*) AS n FROM prizes WHERE status = 'pending'"),
      prizePendingEgp: this.n("SELECT SUM(egp) AS n FROM prizes WHERE status = 'pending'"),
      prizeUnclaimed: this.n("SELECT COUNT(*) AS n FROM prizes WHERE status = 'unclaimed'"),
      prizePaidEgp: this.n("SELECT SUM(egp) AS n FROM prizes WHERE status = 'paid'"),
      reportsWeek: this.n('SELECT COUNT(*) AS n FROM reports WHERE ts >= ?', week),
      support: this.n('SELECT COUNT(*) AS n FROM support WHERE ts >= ?', week),
      banned: this.n('SELECT COUNT(*) AS n FROM users WHERE banned = 1'),
    };
  }

  /** Day by day for the last `days` Cairo days: new players, active players, games, purchases, cash-outs. */
  adminDaily(days = 14, now = Date.now()) {
    const out: { day: string; newPlayers: number; active: number; games: number; purchases: number; prizeEgp: number }[] = [];
    let end = nextCairoDay(now);
    for (let i = 0; i < days; i++) {
      const start = end - 86_400_000;
      out.unshift({
        day: cairoDay(start + 3_600_000),
        newPlayers: this.n('SELECT COUNT(*) AS n FROM users WHERE created >= ? AND created < ?', start, end),
        active: this.n("SELECT COUNT(DISTINCT user_id) AS n FROM coin_log WHERE ts >= ? AND ts < ?", start, end),
        games: this.n('SELECT COUNT(*) AS n FROM matches WHERE ended >= ? AND ended < ?', start, end),
        purchases: this.n('SELECT COUNT(*) AS n FROM purchases WHERE ts >= ? AND ts < ?', start, end),
        prizeEgp: this.n("SELECT SUM(egp) AS n FROM prizes WHERE done_ts >= ? AND done_ts < ? AND status = 'paid'", start, end),
      });
      end = start;
    }
    return out;
  }

  /** Players by id, public id, friend code, name, e-mail or phone. */
  adminSearch(q: string, limit = 50, offset = 0): UserRow[] {
    q = q.trim();
    if (!q) return this.db.prepare('SELECT * FROM users ORDER BY seen DESC LIMIT ? OFFSET ?').all(limit, offset) as unknown as UserRow[];
    const like = '%' + q.replace(/[%_]/g, '') + '%', digits = q.replace(/\D/g, '');
    return this.db.prepare(`SELECT * FROM users WHERE id = ? OR pid = ? OR friend_code = ? OR name LIKE ? OR email LIKE ? OR google_email LIKE ? OR apple_email LIKE ?
      OR (? != '' AND phone LIKE ?) ORDER BY seen DESC LIMIT ? OFFSET ?`)
      .all(q, q, q.toUpperCase(), like, like, like, like, digits, '%' + digits.slice(-9) + '%', limit, offset) as unknown as UserRow[];
  }

  /** Everything about one player, for the dashboard. */
  adminPlayer(id: string) {
    const u = this.get(id); if (!u) return null;
    return {
      user: u, pub: this.publicUser(u), stats: this.playerStats(id), skins: this.skinsOf(id), coins: this.coinHistory(id, 80),
      purchases: this.db.prepare('SELECT product, order_id, ts, coins, until FROM purchases WHERE user_id = ? ORDER BY ts DESC LIMIT 50').all(id),
      prizes: this.db.prepare('SELECT * FROM prizes WHERE user_id = ? ORDER BY id DESC LIMIT 50').all(id),
      reportsAbout: this.db.prepare('SELECT r.*, u.name AS from_name FROM reports r LEFT JOIN users u ON u.id = r.from_id WHERE about_id = ? ORDER BY ts DESC LIMIT 50').all(id),
      reportsBy: this.n('SELECT COUNT(*) AS n FROM reports WHERE from_id = ?', id),
      season: this.seasonState(id), boosts: this.boostsOf(id), friends: this.friendCount(id), referredBy: u.ref_by ?? null,
      titles: this.titlesOf(id), title: this.wornTitle(id),
    };
  }

  /** Coins added (or taken, when negative) by the team. */
  adminCoins(id: string, delta: number, kind = 'admin'): number | null {
    const u = this.get(id); if (!u) return null;
    const d = Math.max(-u.coins, Math.round(delta));
    this.addCoins(id, d); this.logCoins(id, kind, d);
    return u.coins + d;
  }
  adminGiveSkin(id: string, skin: string, give: boolean): boolean {
    if (!skinById(skin) || !this.get(id)) return false;
    if (give) this.db.prepare('INSERT OR IGNORE INTO user_skins (user_id, skin, ts) VALUES (?, ?, ?)').run(id, skin, Date.now());
    else this.db.prepare('DELETE FROM user_skins WHERE user_id = ? AND skin = ?').run(id, skin);
    return true;
  }
  adminBan(id: string, on: boolean, reason: string) { this.db.prepare('UPDATE users SET banned = ?, ban_reason = ? WHERE id = ?').run(on ? 1 : 0, on ? reason.slice(0, 200) : null, id); }
  adminRename(id: string, name: string) { this.db.prepare('UPDATE users SET name = ? WHERE id = ?').run(name.slice(0, 24), id); }
  adminUnmute(id: string) { this.db.prepare('UPDATE users SET muted_until = 0 WHERE id = ?').run(id); }
  adminSeasonPremium(id: string, on: boolean, now = Date.now()) {
    const sid = passSeasonOf(now);
    this.db.prepare('INSERT INTO season (user_id, season, premium) VALUES (?, ?, ?) ON CONFLICT(user_id, season) DO UPDATE SET premium = excluded.premium').run(id, sid, on ? 1 : 0);
  }
  adminSeasonSp(id: string, sp: number, now = Date.now()) {
    const sid = passSeasonOf(now);
    this.db.prepare('INSERT INTO season (user_id, season, sp) VALUES (?, ?, ?) ON CONFLICT(user_id, season) DO UPDATE SET sp = excluded.sp').run(id, sid, Math.max(0, Math.round(sp)));
  }

  /** Coins for every player (or those seen in the last `activeDays` days). Returns how many got them. */
  adminCoinsToAll(coins: number, activeDays: number, kind = 'gift_all', now = Date.now()): number {
    const since = activeDays > 0 ? now - activeDays * 86_400_000 : 0;
    this.db.exec('BEGIN');
    try {
      this.db.prepare('UPDATE users SET coins = coins + ? WHERE seen >= ? AND banned = 0').run(coins, since);
      const r = this.db.prepare('INSERT INTO coin_log (user_id, ts, kind, delta, balance) SELECT id, ?, ?, ?, coins FROM users WHERE seen >= ? AND banned = 0').run(now, kind, coins, since);
      this.db.exec('COMMIT');
      return Number(r.changes);
    } catch (e) { this.db.exec('ROLLBACK'); throw e; }
  }
  /** Players who can get a push (they have a phone registered), by who: everyone, seen in the last `days`, or signed in. */
  pushAudience(who: 'all' | 'signed' | number): string[] {
    const signed = '(u.google_sub IS NOT NULL OR u.apple_sub IS NOT NULL OR u.fb_sub IS NOT NULL OR u.phone IS NOT NULL OR u.pg_id IS NOT NULL OR u.email IS NOT NULL)';
    const where = who === 'signed' ? signed : typeof who === 'number' && who > 0 ? 'u.seen >= ' + (Date.now() - who * 86_400_000) : '1';
    return (this.db.prepare(`SELECT DISTINCT p.user_id AS id FROM push_tokens p JOIN users u ON u.id = p.user_id WHERE u.banned = 0 AND ${where}`).all() as { id: string }[]).map(r => r.id);
  }
  /** How many phones and players can get a push. */
  pushStats(): { phones: number; players: number; week: number; month: number; signed: number } {
    return { phones: this.n('SELECT COUNT(*) AS n FROM push_tokens'), players: this.pushAudience('all').length, week: this.pushAudience(7).length,
      month: this.pushAudience(30).length, signed: this.pushAudience('signed').length };
  }
  adminIdsSeenSince(since: number): string[] { return (this.db.prepare('SELECT id FROM users WHERE seen >= ? AND banned = 0').all(since) as { id: string }[]).map(r => r.id); }

  /** The season pass this season: how many bought it, and how far players have got. */
  adminSeason(now = Date.now()) {
    const sid = passSeasonOf(now);
    const rows = this.db.prepare('SELECT sp, premium FROM season WHERE season = ?').all(sid) as { sp: number; premium: number }[];
    const tiers = Array.from({ length: SEASON_TIERS + 1 }, () => 0);
    for (const r of rows) tiers[tierOf(r.sp)]++;
    return { season: sid, endsAt: passEndsAt(now), players: rows.length, premium: rows.filter(r => r.premium).length,
      paidPlay: this.n("SELECT COUNT(*) AS n FROM purchases WHERE product = 'season_pass' AND ts >= ?", now - 40 * 86_400_000), tiers };
  }

  purchasesAll(limit = 200) {
    return this.db.prepare('SELECT p.*, u.name FROM purchases p LEFT JOIN users u ON u.id = p.user_id ORDER BY p.ts DESC LIMIT ?').all(limit);
  }
  reportsFull(limit = 200) {
    return this.db.prepare(`SELECT r.*, a.name AS from_name, b.name AS about_name, b.muted_until, b.banned FROM reports r
      LEFT JOIN users a ON a.id = r.from_id LEFT JOIN users b ON b.id = r.about_id ORDER BY r.ts DESC LIMIT ?`).all(limit);
  }
  tourneyHistory(limit = 20) {
    return (this.db.prepare("SELECT k, v FROM meta WHERE k LIKE 'tourney_results_%' ORDER BY k DESC LIMIT ?").all(limit) as { k: string; v: string }[])
      .map(r => { try { return { event: r.k.slice('tourney_results_'.length), ...JSON.parse(r.v) }; } catch { return null; } }).filter(Boolean);
  }
  adminLog(who: string, action: string, target: string | null, detail: unknown) {
    this.db.prepare('INSERT INTO admin_log (ts, who, action, target, detail) VALUES (?, ?, ?, ?, ?)').run(Date.now(), who, action, target, detail === undefined ? null : JSON.stringify(detail).slice(0, 2000));
  }
  adminLogAll(limit = 300) { return this.db.prepare('SELECT * FROM admin_log ORDER BY id DESC LIMIT ?').all(limit); }

  /* ---------- the first-game guide, coming back ---------- */

  /** The first-game guide was finished: its reward, once. Returns the coins (0 if already paid). */
  tutorialDone(uid: string, coins: number): number {
    const r = this.db.prepare('UPDATE users SET tutorial = 1 WHERE id = ? AND tutorial = 0').run(uid);
    if (!Number(r.changes) || coins <= 0) return 0;
    this.addCoins(uid, coins); this.logCoins(uid, 'tutorial', coins);
    return coins;
  }
  /** A gift for a player back after `days` days or more away (called before `touch`). Returns the coins, or 0. */
  comebackGift(u: UserRow, days: number, coins: number, now = Date.now()): number {
    if (days <= 0 || coins <= 0 || !u.seen || now - u.seen < days * 86_400_000 || now - u.created < days * 86_400_000) return 0;
    this.addCoins(u.id, coins); this.logCoins(u.id, 'comeback', coins);
    return coins;
  }
  /** Players away for `days` days (not more than a day longer), with a phone to remind, not reminded since. */
  awayToNudge(days: number, now = Date.now(), limit = 500): string[] {
    const to = now - days * 86_400_000, from = to - 86_400_000;
    const ids = (this.db.prepare(`SELECT DISTINCT u.id FROM users u JOIN push_tokens p ON p.user_id = u.id
      WHERE u.seen >= ? AND u.seen < ? AND u.nudged < u.seen AND u.banned = 0 LIMIT ?`).all(from, to, limit) as { id: string }[]).map(r => r.id);
    const mark = this.db.prepare('UPDATE users SET nudged = ? WHERE id = ?');
    for (const id of ids) mark.run(now, id);
    return ids;
  }

  /* ---------- events ---------- */

  /** One more online game during an event; returns the count. */
  eventGame(event: string, uid: string): number {
    this.db.prepare('INSERT INTO event_games (event, user_id, games) VALUES (?, ?, 1) ON CONFLICT(event, user_id) DO UPDATE SET games = games + 1').run(event, uid);
    return this.eventGames(event, uid);
  }
  eventGames(event: string, uid: string): number { return (this.db.prepare('SELECT games FROM event_games WHERE event = ? AND user_id = ?').get(event, uid) as { games: number } | undefined)?.games ?? 0; }
  eventStats(event: string) {
    return this.db.prepare('SELECT COUNT(*) AS players, COALESCE(SUM(games), 0) AS games FROM event_games WHERE event = ?').get(event) as { players: number; games: number };
  }

  /* ---------- friends' café groups ---------- */

  static readonly GROUP_MAX = 30;      // members in a group
  static readonly GROUPS_EACH = 5;     // groups a player can be in

  groupsOf(uid: string) {
    return this.db.prepare(`SELECT g.id, g.name, g.code, g.owner, (SELECT COUNT(*) FROM group_members x WHERE x.group_id = g.id) AS members
      FROM groups g JOIN group_members m ON m.group_id = g.id WHERE m.user_id = ? ORDER BY m.joined`).all(uid) as { id: number; name: string; code: string; owner: string; members: number }[];
  }
  /** Are two players in a group together? */
  shareGroup(a: string, b: string): boolean { return !!this.db.prepare('SELECT 1 FROM group_members x JOIN group_members y ON y.group_id = x.group_id WHERE x.user_id = ? AND y.user_id = ?').get(a, b); }
  groupGet(id: number) { return this.db.prepare('SELECT * FROM groups WHERE id = ?').get(id) as { id: number; name: string; code: string; owner: string; created: number } | undefined; }
  groupMembers(id: number): string[] { return (this.db.prepare('SELECT user_id FROM group_members WHERE group_id = ? ORDER BY joined').all(id) as { user_id: string }[]).map(r => r.user_id); }
  /** A new group (you're in it). Returns its id, or an error code. */
  groupCreate(uid: string, name: string, now = Date.now()): number | string {
    name = name.trim().replace(/\s+/g, ' ').slice(0, 24);
    if (name.length < 2) return 'bad_name';
    if (this.groupsOf(uid).length >= Store.GROUPS_EACH) return 'too_many_groups';
    const ALPHA = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
    let code = '';
    do { code = 'G' + Array.from({ length: 5 }, () => ALPHA[Math.floor(Math.random() * ALPHA.length)]).join(''); } while (this.db.prepare('SELECT 1 FROM groups WHERE code = ?').get(code));
    const r = this.db.prepare('INSERT INTO groups (name, code, owner, created) VALUES (?, ?, ?, ?)').run(name, code, uid, now);
    const id = Number(r.lastInsertRowid);
    this.db.prepare('INSERT INTO group_members (group_id, user_id, joined) VALUES (?, ?, ?)').run(id, uid, now);
    return id;
  }
  /** Join by the group's code. Returns its id, or an error code. */
  groupJoin(uid: string, code: string, now = Date.now()): number | string {
    const g = this.db.prepare('SELECT * FROM groups WHERE code = ?').get(code.trim().toUpperCase().replace(/[^A-Z0-9]/g, '')) as { id: number } | undefined;
    if (!g) return 'group_not_found';
    const members = this.groupMembers(g.id);
    if (members.includes(uid)) return g.id;
    if (members.length >= Store.GROUP_MAX) return 'group_full';
    if (this.groupsOf(uid).length >= Store.GROUPS_EACH) return 'too_many_groups';
    this.db.prepare('INSERT INTO group_members (group_id, user_id, joined) VALUES (?, ?, ?)').run(g.id, uid, now);
    return g.id;
  }
  /** Leave a group (the last one out closes it; the owner leaving hands it to the longest member). */
  groupLeave(uid: string, id: number) {
    this.db.prepare('DELETE FROM group_members WHERE group_id = ? AND user_id = ?').run(id, uid);
    const left = this.groupMembers(id);
    if (!left.length) this.db.prepare('DELETE FROM groups WHERE id = ?').run(id);
    else if (this.groupGet(id)?.owner === uid) this.db.prepare('UPDATE groups SET owner = ? WHERE id = ?').run(left[0], id);
  }
  /** The group's members with their points this week (the global weekly points: 3 a win, 1 a game). */
  groupWeekly(id: number, week = weekKey()) {
    return this.db.prepare(`SELECT u.id, u.pid, u.name, u.ch, u.photo, COALESCE(w.points, 0) AS points, COALESCE(w.games, 0) AS games, COALESCE(w.wins, 0) AS wins
      FROM group_members m JOIN users u ON u.id = m.user_id LEFT JOIN weekly w ON w.user_id = m.user_id AND w.week = ?
      WHERE m.group_id = ? ORDER BY points DESC, wins DESC, u.name`).all(week, id) as { id: string; pid: string; name: string; ch: number; photo: string | null; points: number; games: number; wins: number }[];
  }

  /* ---------- titles ---------- */

  /** The titles a player has now (expired ones left out). */
  titlesOf(uid: string, now = Date.now()): { id: string; until: number; note: string | null }[] {
    return (this.db.prepare('SELECT title AS id, until, note FROM user_titles WHERE user_id = ? AND (until = 0 OR until > ?) ORDER BY ts DESC').all(uid, now) as { id: string; until: number; note: string | null }[]);
  }
  /** The title a player wears (null if none, or it ran out). */
  wornTitle(uid: string, now = Date.now()): string | null {
    const r = this.db.prepare('SELECT u.title FROM users u JOIN user_titles t ON t.user_id = u.id AND t.title = u.title WHERE u.id = ? AND (t.until = 0 OR t.until > ?)').get(uid, now) as { title: string } | undefined;
    return r?.title ?? null;
  }
  /** Wear one of your titles (null: none). */
  wearTitle(uid: string, id: string | null): boolean {
    if (id && !this.titlesOf(uid).some(t => t.id === id)) return false;
    this.db.prepare('UPDATE users SET title = ? WHERE id = ?').run(id, uid);
    return true;
  }
  /** Gives a title (until a date, or 0 for good); a new one is worn at once. */
  grantTitle(uid: string, id: string, until = 0, note: string | null = null, wear = true) {
    this.db.prepare(`INSERT INTO user_titles (user_id, title, ts, until, note) VALUES (?, ?, ?, ?, ?)
      ON CONFLICT(user_id, title) DO UPDATE SET ts = excluded.ts, until = excluded.until, note = excluded.note`).run(uid, id, Date.now(), until, note);
    if (wear) this.db.prepare('UPDATE users SET title = ? WHERE id = ?').run(id, uid);
  }
  revokeTitle(uid: string, id: string) {
    this.db.prepare('DELETE FROM user_titles WHERE user_id = ? AND title = ?').run(uid, id);
    this.db.prepare('UPDATE users SET title = NULL WHERE id = ? AND title = ?').run(uid, id);
  }
  /** A title taken out of the catalog: nobody has it any more. */
  dropTitle(id: string) { this.db.prepare('DELETE FROM user_titles WHERE title = ?').run(id); this.db.prepare('UPDATE users SET title = NULL WHERE title = ?').run(id); }
  /** How many players have each title now. */
  titleCounts(now = Date.now()): Record<string, number> {
    const out: Record<string, number> = {};
    for (const r of this.db.prepare('SELECT title, COUNT(*) AS n FROM user_titles WHERE until = 0 OR until > ? GROUP BY title').all(now) as { title: string; n: number }[]) out[r.title] = Number(r.n);
    return out;
  }
  titleHolders(id: string, limit = 100, now = Date.now()) {
    return this.db.prepare(`SELECT t.user_id AS id, u.name, u.pid, t.ts, t.until, t.note FROM user_titles t JOIN users u ON u.id = t.user_id
      WHERE t.title = ? AND (t.until = 0 OR t.until > ?) ORDER BY t.ts DESC LIMIT ?`).all(id, now, limit) as { id: string; name: string; pid: string; ts: number; until: number; note: string | null }[];
  }

  /** A finished online game counts for the month's standings in its game: 3 points a win, 1 for playing. */
  addMonthly(uid: string, game: string, won: boolean, month: string) {
    this.db.prepare(`INSERT INTO monthly (month, game, user_id, points, games, wins) VALUES (?, ?, ?, ?, 1, ?)
      ON CONFLICT(month, game, user_id) DO UPDATE SET points = points + excluded.points, games = games + 1, wins = wins + excluded.wins`)
      .run(month, game, uid, won ? 3 : 1, won ? 1 : 0);
  }
  /** The month's standings in one game (players with at least `minGames` games). */
  monthlyBoard(game: string, month: string, limit = 10, minGames = 0) {
    return this.db.prepare(`SELECT m.user_id AS id, u.name, u.pid, u.ch, m.points, m.games, m.wins FROM monthly m JOIN users u ON u.id = m.user_id
      WHERE m.month = ? AND m.game = ? AND m.games >= ? AND u.banned = 0 ORDER BY m.points DESC, m.wins DESC, m.games ASC LIMIT ?`)
      .all(month, game, minGames, limit) as { id: string; name: string; pid: string; ch: number; points: number; games: number; wins: number }[];
  }

  /* ---------- support messages ---------- */

  addSupport(m: { uid: string | null; name: string; contact: string; text: string; app: string }): number {
    const r = this.db.prepare('INSERT INTO support (user_id, name, contact, text, app, ts) VALUES (?, ?, ?, ?, ?, ?)').run(m.uid, m.name, m.contact, m.text, m.app, Date.now());
    return Number(r.lastInsertRowid);
  }
  supportMailed(id: number) { this.db.prepare('UPDATE support SET mailed = 1 WHERE id = ?').run(id); }
  supportAll(limit = 200) { return this.db.prepare('SELECT * FROM support ORDER BY id DESC LIMIT ?').all(limit) as { id: number; user_id: string | null; name: string; contact: string; text: string; app: string; ts: number; mailed: number }[]; }

  changes(): number { return Number((this.db.prepare('SELECT total_changes() AS n').get() as { n: number }).n); }
  /** A consistent copy of the whole database in one file (safe while the game keeps running). */
  snapshot(file: string) { fs.rmSync(file, { force: true }); this.db.exec(`VACUUM INTO '${file.replace(/'/g, "''")}'`); }

  close() { this.db.close(); }
}

/** The equipped skins, stored as JSON. */
export function parseEquip(raw: string | null | undefined): Equipped {
  try { const o = JSON.parse(raw || '{}'); return o && typeof o === 'object' ? o as Equipped : {}; } catch { return {}; }
}
export const toPublic = (u: UserRow): PublicUser => ({ id: u.id, name: u.name, ch: u.ch, photo: u.photo ?? null, email: u.email, rating: u.rating, games: u.games, wins: u.wins, coins: u.coins, gifts: u.gifts, ratings: {}, adsLeft: 0, adFreeUntil: u.ad_free_until ?? 0, skins: [], equip: parseEquip(u.equip),
  phone: u.phone ? maskPhone(u.phone) : null, google: u.google_sub ? (u.google_email || 'Google') : null, apple: u.apple_sub ? (u.apple_email || 'Apple') : null, facebook: !!u.fb_sub, playGames: !!u.pg_id, code: u.friend_code ?? '', pid: u.pid ?? publicId(u.id) });

/** Referrals: the bonus each side gets, how long a new player has to enter a code, and the most one inviter is paid for. */
export const REFER_DAYS = 7, REFER_MAX = 20;
/** The coins for an invited friend's first game (to both): the dashboard sets it (ECONOMY.referralBonus). */
export const referBonus = () => ECONOMY.referralBonus;

export interface PrizeDb { id: number; user_id: string; month: string; game: string; egp: number; status: PrizeRow['status']; phone: string | null; method?: string | null; ts: number; claim_ts: number | null; done_ts: number | null; note: string | null }
const toPrize = (p: PrizeDb): PrizeRow => ({ id: p.id, month: p.month, game: p.game, egp: p.egp, status: p.status, phone: p.phone, method: p.method === 'instapay' ? 'instapay' : 'vf', ts: p.ts, doneTs: p.done_ts, note: p.note });
