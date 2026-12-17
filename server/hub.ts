import { StoreBilling } from './billing';
import crypto from 'node:crypto';
import { GAMES, GameId, MODES, MODE_PLAYERS, Mode, defaultTarget, gameOf, isTeamMode, targetOptions, teamOf } from '../shared/engine';
import type { C2S, Emote, FriendRow, IceServer, PlayerCard, S2C } from '../shared/protocol';
import { GOV_WEEK, GOVS, isGov } from '../shared/govs';
import { RANK_TITLES, RANK_TITLE_DAYS, isCountry, type RankScope } from '../shared/ranks';
import { govTitleId } from '../shared/titles';
import { ECONOMY, STAKES, giftByKind, drinkOnMenu, isStake, winnings, NO_ADS, XP, WEEKLY_PRIZES, MONTHLY_EARNER_PRIZES, weekKey, ADS, WHEEL } from '../shared/gifts';
import { EMOTES } from '../shared/protocol';
import { Table, publicId, Player, BotMaker } from '../shared/table';
import { botIdentity } from '../shared/botnames';
import { missionById } from '../shared/missions';
import { SP, SEASON_PASS, seasonOf, seasonEndsAt, isBoost, boostPackById } from '../shared/season';
import { itemPackById, stickerPackOf, VIP } from '../shared/shop';
import { Titles } from './titles';
import { activeEvent } from '../shared/events';
import { skinFor } from '../shared/skins';
import { Tourney, Entrant, TOURNEY } from './tourney';
import type { Settings, GameSettings } from './settings';
import { parseEquip } from './db';
import { BoardTable } from '../shared/boardtable';
import type { BoardAction } from '../shared/games/defs';

/** Any game table: domino has its own; chess, tawla and ludo share the board-game table. */
type Room = Table | BoardTable;
import { Limiter, Tokens, checkPassword, hashPassword } from './auth';
import { Store, UserRow } from './db';
import { GoogleSignIn, PhoneCodes, normalizePhone } from './login';
import { AdTickets } from './ads';
import { AppleSignIn } from './apple';
import { FacebookSignIn } from './facebook';

export interface Conn {
  send(msg: S2C): void;
  close(code: number, reason: string): void;
  ip: string;
}

/** The first app build that lets you pick the boneyard's end (top or bottom); older apps get drawn for. */
const YARD_PICK_BUILD = 236;
/** An iPhone app: it says so (builds from December 2026 on), or its build number is an iPhone one (they count
 * from 1; Android's were past 200 before the iPhone app existed). */
function isIos(s: { platform?: string; build?: number }): boolean {
  if (s.platform) return s.platform === 'ios';
  return (s.build ?? 0) > 0 && (s.build ?? 0) < 100;
}
interface Session { conn: Conn; uid: string | null; msgs: Limiter; v?: number; build?: number; country?: string; platform?: string }
interface QEntry { uid: string; since: number; rating: number; coins: number }
/** Coins on a table for the match being played: who paid in, from which seat, and who has walked away. */
interface Escrow { stake: number; mode: Mode; paid: Map<string, { seat: number; left: boolean }> }

export interface HubOptions {
  turnMs: number; dominoTurnMs?: number; botFillMs: number; nextRoundMs: number; botDelay: [number, number]; lobbyAfterMatchMs: number; msgsPer5s?: number;
  stunUrls?: string[]; turnUrls?: string[]; turnSecret?: string;
  autoMoveMs?: number; chessClockMs?: number;
  phones?: PhoneCodes; google?: GoogleSignIn; apple?: AppleSignIn; facebook?: FacebookSignIn; defaultCountry?: string;
  adsSsv?: boolean;
  /** Guests may play online (false: matchmaking, rooms and the tournament need a signed-in account). */
  guestsOnline?: boolean;
  billing?: StoreBilling;
  /** A winner gave their number: a prize to pay (e-mail the team). */
  onPrize?: (id: number, egp: number) => void;
  /** A player won a weekly prize (the server sends them a push). */
  onWeeklyPrize?: (uid: string, rank: number, coins: number) => void;
  /** A push to players' phones (the tournament's reminders, a referral bonus). */
  push?: (uids: string[], ar: [string, string], en: [string, string]) => void;
  /** Whether push notifications are set up (Firebase). */
  pushOn?: () => boolean;
  /** How long a player who dropped out has to come back before the computer plays for them (default 30 s). */
  graceMs?: number;
  /** This server's https address (players' own pictures are served from it). */
  publicUrl?: string;
  /** The live settings from the dashboard (prizes, maintenance, notice, how play runs). */
  settings?: Settings;
  titles?: Titles;
  /** Files a support message (and e-mails it); the server sets it up (server/support.ts). */
  support?: (m: { uid: string | null; name: string; contact: string; text: string; app: string }) => number;
}

const CODE_ALPHABET = 'abcdefghjkmnpqrstuvwxyz23456789';
const cleanName = (s: unknown) => String(s ?? '').replace(/[\u0000-\u001f\u007f-\u009f​-‏‪-‮⁦-⁩<>]/g, '').trim().slice(0, 14);
const EMAIL_RE = /^[^\s@]{1,64}@[^\s@]{1,190}\.[^\s@]{2,24}$/;

/** Everything live on the server: who is connected, the matchmaking queues and every table. */
/** A real account: signed in with Google, Apple, a phone number, Play Games or an e-mail and password. */
/** The games' names in notifications. */
const GAME_NAMES: Record<string, { ar: string; en: string }> = { domino: { ar: 'دومينو', en: 'dominoes' }, tawla: { ar: 'طاولة', en: 'backgammon' }, chess: { ar: 'شطرنج', en: 'chess' }, ludo: { ar: 'لودو', en: 'ludo' }, estimation: { ar: 'استيميشن', en: 'estimation' } };
export const isSignedIn = (u: UserRow) => !!(u.google_sub || u.apple_sub || u.fb_sub || u.phone || u.pg_id || u.email);

export class Hub {
  private sessions = new Set<Session>();
  private byUser = new Map<string, Session>();
  private tables = new Map<string, Room>();
  private byCode = new Map<string, Room>();
  private userTable = new Map<string, Room>();
  /** Matchmaking queues, one per mode and stake ("ffa2|20000"). */
  private queues = new Map<string, QEntry[]>();
  private escrow = new Map<string, Escrow>();
  private stopping = false;
  private adTickets = new AdTickets();
  private adLimiter = new Limiter(1, 20_000);
  private emptySince = new Map<string, number>();
  private authLimiter = new Limiter(10, 60_000);
  private giftLimiter = new Limiter(1, 1200);
  private drinkLimiter = new Limiter(1, 5000);
  private reportLimiter = new Limiter(10, 60_000);
  /** The last win of each player with coins at stake, which one rewarded ad can pay again (once). */
  private doubles = new Map<string, { coins: number; at: number; used: boolean }>();
  private buyLimiter = new Limiter(20, 60_000);
  private reportLimiter = new Limiter(10, 60 * 60_000);
  private friendLimiter = new Limiter(30, 60 * 60_000);
  private photoLimiter = new Limiter(6, 24 * 60 * 60_000);   // own pictures: a few a day
  private inviteLimiter = new Limiter(20, 60_000);
  private startedAt = Date.now();
  /** Invitations sent to offline friends as a notification: shown when they open the game (for 15 minutes). */
  private pendingInvites = new Map<string, { msg: S2C; code: string; from: string; at: number }>();
  /** "Your friend is online" notifications: when each player last got one, and when each player last caused one. */
  private onlinePushTo = new Map<string, number>();
  private onlinePushFrom = new Map<string, number>();
  private cashLimiter = new Limiter(6, 60 * 60_000);
  private supportLimiter = new Limiter(5, 60 * 60_000);
  private practiceLimiter = new Limiter(20, 60 * 60_000);
  private referLimiter = new Limiter(10, 60 * 60_000);
  private ticker: ReturnType<typeof setInterval>;
  /** Rematch votes after a matchmade game, per table. */
  private rematch = new Map<string, Set<string>>();
  /** Tables of the weekly tournament: who sits in seat 0 and 1. */
  private tourneyTables = new Map<string, (string | null)[]>();
  readonly tourney: Tourney;

  /** The titles catalog (designs), changed from the dashboard. */
  readonly titles: Titles;
  constructor(private store: Store, private tokens: Tokens, private opts: HubOptions) {
    this.titles = opts.titles ?? new Titles(store);
    this.titles.onChange(() => { for (const ss of this.byUser.values()) ss.conn.send({ t: 'titles', list: this.titles.list }); });
    this.tourney = new Tourney({
      regs: ev => this.store.tourneyRegs(ev),
      entrant: uid => { const u = this.store.get(uid); return u ? { uid, name: u.name, ch: u.ch, bot: false, rating: this.store.ratingOf(uid, 'domino') } : null; },
      table: (ev, a, b, mode, target) => this.tourneyTable(a, b, mode, target),
      send: (uid, msg) => this.byUser.get(uid)?.conn.send(msg),
      online: uid => this.byUser.has(uid),
      pay: (uid, coins, place) => {
        this.store.addCoins(uid, coins); this.store.logCoins(uid, 'tourney', coins);
        this.sendUser(uid);
        if (place) this.opts.push?.([uid], ['مبروك! 🏆', `جيت المركز ${place} في البطولة وكسبت ${coins.toLocaleString('en')} كوين`], ['Congratulations! 🏆', `You came #${place} in the tournament and won ${coins.toLocaleString('en')} coins`]);
      },
      push: (uids, ar, en) => this.opts.push?.(uids, ar, en),
      metaGet: k => this.store.metaGet(k),
      metaSet: (k, v) => this.store.metaSet(k, v),
    });
    this.ticker = setInterval(() => {
      this.matchmake(); this.sweep();
      try { this.tourney.tick(); } catch (e) { console.error('[tourney]', (e as Error).message); }
      if (++this.ticks % 60 === 0) { this.weeklyPrizes(); try { this.monthlyTitles(); } catch (e) { console.error('[titles]', (e as Error).message); } try { this.monthlyEarners(); } catch (e) { console.error('[earners]', (e as Error).message); } try { this.monthlyPrize(); } catch (e) { console.error('[prize]', (e as Error).message); } }
      if (this.ticks % 3600 === 0) { this.store.expirePrizes(this.prizeCfg.claimDays); this.nudgeAway(); }
    }, 1000);
  }

  private ticks = 0;
  /** After a month ends, the whole game's top three earners of that month get coins (once). */
  monthlyEarners(now = Date.now()): { uid: string; rank: number; coins: number; month: string }[] {
    const d = new Date(now);
    const thisStart = Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), 1), prevStart = Date.UTC(d.getUTCFullYear(), d.getUTCMonth() - 1, 1);
    const pd = new Date(prevStart), month = `${pd.getUTCFullYear()}-${String(pd.getUTCMonth() + 1).padStart(2, '0')}`;
    if (this.store.metaGet('earners_paid_' + month)) return [];
    this.store.metaSet('earners_paid_' + month, String(now));
    void thisStart; void prevStart;
    const top = this.store.monthRanking(month).slice(0, MONTHLY_EARNER_PRIZES.length);
    const out: { uid: string; rank: number; coins: number; month: string }[] = [];
    top.forEach((r, i) => {
      const uid = r.id;
      const coins = MONTHLY_EARNER_PRIZES[i];
      this.store.addCoins(uid, coins); this.store.logCoins(uid, 'monthly', coins);
      out.push({ uid, rank: i + 1, coins, month });
      console.log(`[earners] ${month}: #${i + 1} ${r.name} +${coins}`);
      this.byUser.get(uid)?.conn.send({ t: 'monthlyPrize', rank: i + 1, coins, month });
      this.sendUser(uid);
      this.opts.push?.([uid], ['مبروك! 🏆', `جيت المركز ${i + 1} في الترتيب الشهر اللي فات وكسبت ${coins.toLocaleString('en')} كوين`], ['Congratulations! 🏆', `You finished #${i + 1} in last month's ranking and won ${coins.toLocaleString('en')} coins`]);
    });
    return out;
  }

  /** After a week ends, its first gets the prize (once). */
  weeklyPrizes(): { uid: string; rank: number; coins: number }[] {
    if (!WEEKLY_ON) return [];
    const last = weekKey(Date.now() - 7 * 86_400_000);
    const paid = this.store.payWeekly(last);
    for (const p of paid) {
      console.log(`[weekly] ${last}: #${p.rank} +${p.coins}`);
      this.byUser.get(p.uid)?.conn.send({ t: 'weeklyPrize', rank: p.rank, coins: p.coins, week: last });
      this.sendUser(p.uid);
      this.opts.onWeeklyPrize?.(p.uid, p.rank, p.coins);
    }
    return paid;
  }

  /** The month's money prize race as the app shows it (cached a minute: everyone opens it). */
  private raceCache: { at: number; month: string; rows: ReturnType<Store['prizeRace']> } | null = null;
  prizeRace(uid: string, now = Date.now()) {
    const c = this.prizeCfg, month = seasonOf(now), min = c.minGames ?? 30;
    if (!this.raceCache || this.raceCache.month !== month || now - this.raceCache.at > 60_000) this.raceCache = { at: now, month, rows: this.store.prizeRace(month, min, 10) };
    const last = this.store.metaGet('prize_winner');
    return {
      month, endsAt: seasonEndsAt(now), egp: c.egp, minGames: min, on: c.enabled,
      rows: this.raceCache.rows.map((r, i) => ({ rank: i + 1, pid: r.pid, name: r.name, ch: r.ch, photo: r.photo, points: r.points, games: r.games, wins: r.wins, me: r.id === uid })),
      me: this.store.prizeRaceOf(uid, month, min),
      winner: last ? JSON.parse(last) as { name: string; month: string } : null,
    };
  }

  /** On the first day of a month (prizes on): last month's first in the prize race wins the money (once). They give
   *  their Vodafone Cash or InstaPay number in the game; the team checks the games and pays within 24 hours. */
  monthlyPrize(now = Date.now()): { uid: string; month: string; egp: number } | null {
    const c = this.prizeCfg;
    const [y, mo] = seasonOf(now).split('-').map(Number);
    const prev = mo === 1 ? `${y - 1}-12` : `${y}-${String(mo - 1).padStart(2, '0')}`;
    if (this.store.metaGet('prize_' + prev)) return null;
    this.store.metaSet('prize_' + prev, String(now));
    if (!c.enabled) return null;
    const top = this.store.prizeRace(prev, c.minGames ?? 30, 1)[0];
    if (!top) return null;
    const id = this.store.createPrize(top.id, prev, 'all', c.egp, now);
    if (id == null) return null;
    this.store.metaSet('prize_winner', JSON.stringify({ name: top.name, month: prev }));
    console.log(`[prize] ${prev}: ${top.name} wins ${c.egp} EGP (#${id})`);
    this.byUser.get(top.id)?.conn.send({ t: 'prizeWon', id, game: 'all', month: prev, egp: c.egp });
    this.opts.push?.([top.id], ['مبروك! كسبت جايزة الشهر 🏆', `${c.egp} جنيه ليك! افتح اللعبة واكتب رقمك عشان نحولهولك`], ['You won the monthly prize! 🏆', `${c.egp} EGP is yours: open the game and enter your number to get it`]);
    this.sendUser(top.id);
    return { uid: top.id, month: prev, egp: c.egp };
  }

  /** On the first day of a month, the top of last month's ranking (with enough games) gets a title for 30 days:
   *  the player of the month, the champion of each country and of each governorate (once per month). */
  monthlyTitles(now = Date.now()): { uid: string; game: string; title: string; month: string; prize: number | null; where?: string }[] {
    const cfg = this.opts.settings?.value.titles ?? { monthly: true, minGames: 10 };
    const [y, mo] = seasonOf(now).split('-').map(Number);
    const prev = mo === 1 ? `${y - 1}-12` : `${y}-${String(mo - 1).padStart(2, '0')}`;
    if (this.store.metaGet('potm_' + prev)) return [];
    this.store.metaSet('potm_' + prev, String(now));
    if (!cfg.monthly) return [];
    const until = now + RANK_TITLE_DAYS * 86_400_000;
    const rows = this.store.monthRanking(prev, cfg.minGames);
    const won: { uid: string; game: string; title: string; month: string; prize: number | null; where?: string }[] = [];
    const give = (scope: RankScope, r: typeof rows[number], where: string) => {
      const t = this.titles.get(scope === 'gov' ? govTitleId(where) : RANK_TITLES[scope]); if (!t) return;
      this.store.grantTitle(r.id, t.id, until, prev + (where ? '|' + where : ''));
      won.push({ uid: r.id, game: 'all', title: t.id, month: prev, prize: null, where: where || undefined });
      console.log(`[titles] ${prev} ${t.id}${where ? ' ' + where : ''}: ${r.name}`);
      this.byUser.get(r.id)?.conn.send({ t: 'titleWon', id: t.id, month: prev });
      this.opts.push?.([r.id], ['مبروك! 🏅', `انت ${t.ar} — اللقب بتاعك ${RANK_TITLE_DAYS} يوم`], ['Congratulations! 🏅', `You are ${t.en}: the title is yours for ${RANK_TITLE_DAYS} days`]);
    };
    // the governorates first, then the countries, then the whole game: the biggest title is the one worn
    const seenGov = new Set<string>(), seenCountry = new Set<string>();
    for (const r of rows) if (r.gov && !seenGov.has(r.gov)) { seenGov.add(r.gov); give('gov', r, r.gov); }
    for (const r of rows) if (r.country && !seenCountry.has(r.country)) { seenCountry.add(r.country); give('country', r, r.country); }
    if (rows[0]) give('all', rows[0], '');
    for (const uid of new Set(won.map(w => w.uid))) { this.titleToTable(uid); this.sendUser(uid); }
    this.store.metaSet('potm_winners_' + prev, JSON.stringify(won.map(w => ({ ...w, name: this.store.get(w.uid)?.name ?? '' }))));
    return won;
  }

  /** The monthly titles: who wears them now (and where), and who leads this month's race for the player's own. */
  private titleBoard(uid: string, now = Date.now()) {
    const me = this.store.get(uid);
    const cfg = this.opts.settings?.value.titles ?? { monthly: true, minGames: 10 };
    const holders: { title: string; where: string | null; pid: string; name: string; ch: number; photo: string | null; until: number; me: boolean }[] = [];
    const ids = [RANK_TITLES.all, RANK_TITLES.country, ...GOVS.map(g => govTitleId(g.id))];
    for (const id of ids) {
      for (const h of this.store.titleHolders(id, 100, now)) {
        const u = this.store.get(h.id); if (!u) continue;
        const where = (h.note ?? '').split('|')[1] || null;
        holders.push({ title: id, where, pid: u.pid ?? '', name: u.name, ch: u.ch, photo: u.photo ?? null, until: h.until, me: h.id === uid });
      }
    }
    // this month: who leads (with enough games) for each of the player's titles
    const month = seasonOf(now), rows = this.store.monthRanking(month, cfg.minGames);
    const lead = (f: (r: typeof rows[number]) => boolean) => { const r = rows.find(f); return r ? { name: r.name, points: Number(r.points), me: r.id === uid } : null; };
    const race = [
      { title: RANK_TITLES.all, where: null as string | null, leader: lead(() => true) },
      ...(me?.country ? [{ title: RANK_TITLES.country, where: me.country, leader: lead(r => r.country === me.country) }] : []),
      ...(me?.gov ? [{ title: govTitleId(me.gov), where: me.gov, leader: lead(r => r.gov === me.gov) }] : []),
    ];
    return { holders, race, on: cfg.monthly, minGames: cfg.minGames, days: RANK_TITLE_DAYS, next: seasonEndsAt(now) };
  }

  /** The event on now, as a player sees it (or null). */
  private eventFor(uid: string) {
    const ev = activeEvent(); if (!ev) return null;
    return { id: ev.id, kind: ev.kind, ar: ev.ar, en: ev.en, to: ev.to, spMult: ev.spMult, missionMult: ev.missionMult, titleId: ev.titleId, titleGames: ev.titleGames, games: this.store.eventGames(ev.id, uid) };
  }

  /** Players away for a few days get one push: we miss you, and a gift is waiting (hourly). */
  nudgeAway(now = Date.now()): string[] {
    const days = ECONOMY.comebackDays; if (!days || !this.opts.push) return [];
    const ids = this.store.awayToNudge(days, now);
    const c = ECONOMY.comebackCoins.toLocaleString('en');
    if (ids.length) this.opts.push(ids, ['وحشتنا! 👋', `القهوة مستنياك، وفي ${c} كوين هدية أول ما ترجع`], ['We miss you! 👋', `The café is waiting, with a ${c}-coin gift when you come back`]);
    return ids;
  }

  /** This month's race for a game's title, as one player sees it. */
  private monthRace(uid: string, game: GameId, now = Date.now()) {
    const t = this.titles.monthlyFor(game); if (!t) return undefined;
    const cfg = this.opts.settings?.value.titles ?? { monthly: true, minGames: 10 };
    const month = seasonOf(now), top = this.store.monthlyBoard(game, month, 50, 0);
    const lead = top.find(r => r.games >= cfg.minGames) ?? null;
    const i = top.findIndex(r => r.id === uid);
    const holder = this.store.titleHolders(t.id, 1, now)[0]?.name ?? null;
    return { title: t.id, on: cfg.monthly, leader: lead?.name ?? null, leaderPoints: lead?.points ?? 0, place: i + 1, points: i >= 0 ? top[i].points : 0, endsAt: seasonEndsAt(now), minGames: cfg.minGames, holder };
  }

  stop() { this.stopping = true; clearInterval(this.ticker); this.tables.forEach(t => t.close()); }

  stats() { return { connections: this.sessions.size, tables: this.tables.size, queued: [...this.queues.values()].reduce((a, q) => a + q.length, 0) }; }

  /* ---------------- connections ---------------- */

  connect(conn: Conn): Session {
    const s: Session = { conn, uid: null, msgs: new Limiter(this.opts.msgsPer5s ?? 60, 5000) };
    this.sessions.add(s);
    return s;
  }

  disconnect(s: Session) {
    this.sessions.delete(s);
    if (!s.uid || this.byUser.get(s.uid) !== s) return;
    this.byUser.delete(s.uid);
    this.friendsChanged(s.uid);
    this.dequeue(s.uid);
    this.userTable.get(s.uid)?.setOnline(s.uid, false);
  }

  handle(s: Session, raw: string) {
    if (!s.msgs.allow('m')) { s.conn.close(4008, 'rate_limited'); return; }
    let m: C2S;
    try { m = JSON.parse(raw); } catch { return; }
    if (!m || typeof m !== 'object' || typeof (m as { t?: unknown }).t !== 'string') return;
    if (m.t === 'ping') return s.conn.send({ t: 'pong', c: Number(m.c) || 0, now: Date.now() });
    if (m.t === 'hello') { s.v = typeof m.v === 'number' ? m.v : 1; s.build = typeof m.build === 'number' ? m.build : 0; s.country = isCountry((m as { country?: unknown }).country) ? (m as { country: string }).country : undefined; const pf = (m as { platform?: unknown }).platform; s.platform = pf === 'ios' || pf === 'android' ? pf : undefined; return this.hello(s, m.token); }
    if (!s.uid) return s.conn.send({ t: 'err', code: 'not_ready' });
    const uid = s.uid;
    const err = (code: string) => s.conn.send({ t: 'err', code });
    // online play needs a signed-in account (Google, Apple, phone or Play Games) unless guests are allowed
    const ONLINE = ['quick', 'create', 'join', 'invite', 'groupPlay', 'tourneyJoin'];
    if (this.opts.guestsOnline === false && ONLINE.includes(m.t)) {
      const me = this.store.get(uid);
      if (me && !isSignedIn(me)) return err('sign_in_required');
    }
    const table = this.userTable.get(uid);
    // maintenance (dashboard): no new games start; games already on finish
    if (this.opts.settings?.value.maintenance.on && ['quick', 'create', 'join', 'tourneyJoin', 'rematch'].includes(m.t)) return err('maintenance');
    // a game switched off in the dashboard: no new tables of it (games already on finish)
    if (['quick', 'create', 'practice', 'groupPlay', 'invite'].includes(m.t) && typeof (m as { mode?: unknown }).mode === 'string' && this.gameOff((m as { mode: Mode }).mode)) return err('game_off');
    // an app older than the dashboard's minimum: no new games until it's updated
    if (this.outdated(s) && ['quick', 'create', 'join', 'tourneyJoin', 'rematch', 'invite', 'practice', 'groupPlay'].includes(m.t)) return err('update');
    if (['quick', 'create', 'join', 'practice', 'tourneyGo', 'groupPlay'].includes(m.t)) this.unwatch(uid);   // off to play: stop watching
    switch (m.t) {
      case 'daily': {
        const d = this.store.claimDaily(uid);
        if (d.coins) s.conn.send({ t: 'bonus', coins: d.coins, streak: d.streak });
        return this.sendUser(uid);
      }
      case 'rematch': return this.voteRematch(uid);
      case 'mission': {
        const r = this.store.missionClaim(uid, String(m.id || ''));
        if (typeof r === 'string') return err(r);
        s.conn.send({ t: 'missionClaimed', id: String(m.id), coins: r.coins, xp: r.xp });
        const x = this.store.addXp(uid, r.xp); s.conn.send({ t: 'xp', ...x });
        return this.sendUser(uid);
      }
      case 'seasonBuy': {
        if (!SEASON_PASS.enabled) return err('season_off');
        const e = this.store.seasonPremium(uid, false);
        if (e) return err(e);
        return this.sendUser(uid);
      }
      case 'useBoost': {
        if (!isBoost(m.kind)) return err('bad_boost');
        const e = this.store.useBoost(uid, m.kind);
        if (e) return err(e);
        s.conn.send({ t: 'boostOn', kind: m.kind, left: this.store.boostsOf(uid)[m.kind].left });
        return this.sendUser(uid);
      }
      case 'seasonClaim': {
        if (!SEASON_PASS.enabled) return err('season_off');
        const track = m.track === 'prem' ? 'prem' : 'free';
        const r = this.store.seasonClaim(uid, Number(m.tier), track);
        if (typeof r === 'string') return err(r);
        s.conn.send({ t: 'seasonClaimed', tier: Number(m.tier), track, ...r });
        return this.sendUser(uid);
      }
      case 'tourney': return s.conn.send({ t: 'tourney', view: this.tourney.view(uid) });
      case 'tourneyJoin': case 'tourneyLeave': {
        if (m.t === 'tourneyJoin' && !TOURNEY.enabled) return err('tourney_off');
        if (this.tourney.state !== 'open') return err('tourney_started');
        if (m.t === 'tourneyJoin') this.store.tourneyJoin(this.tourney.event, uid); else this.store.tourneyLeave(this.tourney.event, uid);
        return s.conn.send({ t: 'tourney', view: this.tourney.view(uid) });
      }
      case 'tourneyGo': {
        // go to your tournament match (leaving whatever table you're at)
        const id = this.tourney.tableOf(uid), t = id ? this.tables.get(id) : undefined;
        if (!t || t.closed) return err('no_match');
        this.dequeue(uid);
        if (table && table !== t) this.leaveTable(uid);
        this.userTable.set(uid, t);
        t.setOnline(uid, true);
        return this.pushView(t, uid);
      }
      case 'referral': {
        if (!this.referLimiter.allow(uid)) return err('slow_down');
        const e = this.store.setReferrer(uid, String(m.code || ''));
        if (e) return err(e);
        // already played? the bonus is paid now
        const u = this.store.get(uid);
        if (u && u.games > 0) this.payReferral(uid);
        return this.sendUser(uid);
      }
      case 'profile': {
        const u = this.store.get(uid)!;
        const name = m.name !== undefined ? cleanName(m.name) || u.name : u.name;
        const ch = m.ch !== undefined && Number.isInteger(m.ch) && m.ch >= 0 && m.ch <= 5 ? m.ch : u.ch;
        this.store.setProfile(uid, name, ch);
        if (table && table.phase === 'lobby') table.join(this.player(uid, gameOf(table.mode)));
        return this.sendUser(uid);
      }
      case 'photo': {
        // a picture from the phone: the app sends a small square JPEG (it re-draws the picture, so no hidden
        // details like the place it was taken come along); checked here before anyone else can see it
        if (m.remove) { this.store.removeOwnPhoto(uid); return this.sendUser(uid); }
        if (!isSignedIn(this.store.get(uid)!)) return err('photo_sign_in');   // guests: their character's face
        if (!this.photoLimiter.allow(uid)) return err('slow_down');
        if (this.store.mutedUntil(uid) > Date.now()) return err('chat_muted');
        const b64 = typeof m.jpeg === 'string' ? m.jpeg : '';
        const jpeg = b64.length <= 44_000 && /^[A-Za-z0-9+/=]+$/.test(b64) ? Buffer.from(b64, 'base64') : null;
        if (!jpeg || jpeg.length < 500 || jpeg[0] !== 0xff || jpeg[1] !== 0xd8 || jpeg[2] !== 0xff) return err('bad_photo');
        this.store.setOwnPhoto(uid, jpeg, this.opts.publicUrl ?? '');
        return this.sendUser(uid);
      }
      case 'register': {
        if (!this.authLimiter.allow(s.conn.ip)) return err('slow_down');
        const email = String(m.email || '').trim().toLowerCase(), pw = String(m.pw || '');
        if (!EMAIL_RE.test(email)) return err('bad_email');
        if (pw.length < 6 || pw.length > 128) return err('weak_password');
        const u = this.store.get(uid)!;
        if (u.email) return err('already_registered');
        if (this.store.byEmail(email)) return err('email_taken');
        this.store.setCredentials(uid, email, hashPassword(pw));
        return this.sendUser(uid);
      }
      case 'login': {
        if (!this.authLimiter.allow(s.conn.ip)) return err('slow_down');
        const u = this.store.byEmail(String(m.email || '').trim().toLowerCase());
        if (!u || !checkPassword(String(m.pw || ''), u.pw)) return err('bad_login');
        this.detach(s);
        return this.attach(s, u);
      }
      case 'otp': {
        const phone = normalizePhone(m.phone, this.opts.defaultCountry);
        if (!phone) return err('bad_phone');
        if (!this.opts.phones) return err('phone_off');
        this.opts.phones.send(phone, s.conn.ip).then(e => e ? err(e) : s.conn.send({ t: 'otp', phone }));
        return;
      }
      case 'otpCheck': {
        const phone = normalizePhone(m.phone, this.opts.defaultCountry);
        if (!phone || !this.opts.phones) return err('bad_code');
        if (!this.authLimiter.allow('otp:' + s.conn.ip)) return err('slow_down');
        this.opts.phones.check(phone, m.code).then(ok => {
          if (s.uid !== uid) return;
          if (!ok) return err('bad_code');
          this.signIn(s, 'phone', phone, null, null);
        });
        return;
      }
      case 'ticket': {
        // a one-time ticket from the Google or the Apple sign-in page
        const p = this.opts.google?.take(m.ticket);
        if (p) return this.signIn(s, 'google', p.sub, p.email, p.name, p.picture ?? null);
        const a = this.opts.apple?.take(m.ticket);
        if (a) return this.signIn(s, 'apple', a.sub, a.email, a.name);
        const f = this.opts.facebook?.take(m.ticket);
        if (f) return this.signIn(s, 'facebook', f.sub, null, f.name, f.photo ?? null);
        return err('ticket_expired');
      }
      case 'appleToken': {
        // the iPhone's own Sign in with Apple sheet: the identity token Apple gave the app
        if (typeof m.idToken !== 'string' || m.idToken.length > 8000 || !this.authLimiter.allow(uid)) return err('apple_failed');
        this.opts.apple?.verifyNative(m.idToken, typeof m.name === 'string' ? m.name : null).then(a => {
          if (s.uid !== uid) return;
          if (!a) return err('apple_failed');
          this.signIn(s, 'apple', a.sub, a.email, a.name);
        });
        return;
      }
      case 'playGames': {
        const g = this.opts.google;
        if (!g?.playGamesEnabled || typeof m.code !== 'string' || !this.authLimiter.allow(uid)) return err('play_games_off');
        g.playGames(m.code).then(p => this.signIn(s, 'playgames', p.sub, null, p.name), () => s.conn.send({ t: 'err', code: 'play_games_failed' }));
        return;
      }
      /* ---------- friends ---------- */
      /* ---------- the café floor: how many people play each game right now (the tables' badges) ---------- */
      case 'lobby': return s.conn.send({ t: 'lobby', playing: this.playingByGame() });
      case 'friends': return this.sendFriends(uid);
      case 'friendAdd': {
        if (!this.friendLimiter.allow(uid)) return err('slow_down');
        let other: UserRow | undefined;
        if (typeof m.code === 'string') other = this.store.byFriendCode(m.code.trim().replace(/[^a-z0-9]/gi, ''));
        else if (typeof m.pid === 'string') other = this.store.byPid(m.pid);
        else if (typeof m.seat === 'number' && table) { const p = table.seats[m.seat]; if (p && !p.bot) other = this.store.get(p.uid); }
        if (!other) return err('friend_not_found');
        if (other.id === uid) return err('friend_self');
        if (this.store.friendCount(uid) >= 300) return err('friends_full');
        const r = this.store.friendRequest(uid, other.id);
        const me = this.store.get(uid)!;
        if (r === 'sent') { s.conn.send({ t: 'friendNews', kind: 'sent', name: other.name }); this.byUser.get(other.id)?.conn.send({ t: 'friendNews', kind: 'request', name: me.name }); }
        if (r === 'friends') { s.conn.send({ t: 'friendNews', kind: 'added', name: other.name }); this.byUser.get(other.id)?.conn.send({ t: 'friendNews', kind: 'accepted', name: me.name }); }
        if (r === 'already') s.conn.send({ t: 'friendNews', kind: 'added', name: other.name });
        this.sendFriends(uid); this.sendFriends(other.id);
        return;
      }
      case 'friendAnswer': {
        const other = typeof m.pid === 'string' ? this.store.byPid(m.pid) : this.store.get(String(m.id));
        if (!other) return err('friend_not_found');
        if (m.yes) { if (this.store.friendAccept(uid, other.id)) this.byUser.get(other.id)?.conn.send({ t: 'friendNews', kind: 'accepted', name: this.store.get(uid)!.name }); }
        else this.store.friendRemove(uid, other.id);
        this.sendFriends(uid); this.sendFriends(other.id);
        return;
      }
      case 'friendRemove': {
        const id = typeof m.pid === 'string' ? this.store.byPid(m.pid)?.id ?? '' : String(m.id);
        this.store.friendRemove(uid, id);
        this.sendFriends(uid); this.sendFriends(id);
        if (typeof m.pid === 'string') { const c = this.card(uid, m.pid); if (c) s.conn.send({ t: 'profileCard', card: c }); }
        return;
      }
      case 'profileOf': {
        let pid = typeof m.pid === 'string' ? m.pid : '';
        if (!pid && typeof m.seat === 'number' && table) { const p = table.seats[m.seat]; if (p && !p.bot) pid = publicId(p.uid); }
        const c = pid ? this.card(uid, pid) : null;
        if (!c) return err('player_not_found');
        return s.conn.send({ t: 'profileCard', card: c });
      }
      case 'invite': {
        // invite a friend to the private room you are in (still gathering players)
        const id = String(m.id);
        if (!this.inviteLimiter.allow(uid)) return err('slow_down');
        if (this.store.friendStatus(uid, id) !== 'friend') return err('not_friends');
        const to = this.byUser.get(id);
        // offline: a notification on their phone instead (if they have one); the invitation waits for them
        if (!to && (!this.opts.pushOn?.() || !this.store.pushTokensOf(id).length)) return err('friend_offline');
        let room = table;
        if (!room || !room.code || room.phase !== 'lobby') {
          // one tap from the friends list: open a room for the two of you first (just for fun, no stake)
          const mode = m.mode && MODES.includes(m.mode) ? m.mode : 'ffa2';
          this.dequeue(uid);
          if (room) this.leaveTable(uid);
          room = this.newTable(mode, defaultTarget(mode), true, 0);
          room.join(this.player(uid, gameOf(mode)));
          this.userTable.set(uid, room);
          this.pushView(room, uid);
        }
        // a team game: the friend is invited to be your partner (the seat across from you is kept for them)
        if (isTeamMode(room.mode) && room.n === 4) { const mine = room.seatOf(uid); if (mine >= 0) room.reserve(id, (mine + 2) % 4); }
        const me = this.store.get(uid)!;
        const msg: S2C = { t: 'invited', from: { id: uid, name: me.name, ch: me.ch, photo: me.photo ?? null }, code: room.code!, mode: room.mode, stake: room.stake };
        if (to) return to.conn.send(msg);
        this.pendingInvites.set(id, { msg, code: room.code!, from: uid, at: Date.now() });
        const g = GAME_NAMES[gameOf(room.mode)] ?? { ar: '', en: 'game' };
        const En = g.en.charAt(0).toUpperCase() + g.en.slice(1);
        this.opts.push?.([id], [`${me.name} بيدعوك لماتش ${g.ar} 🎲`, `ادخل دلوقتي، ${me.name} مستنيك على الترابيزة`], [`${me.name} invited you to a ${En} match 🎲`, `Tap to join, ${me.name} is waiting at the table`]);
        return s.conn.send({ t: 'invitePushed', name: this.store.get(id)?.name ?? '' });
      }
      case 'logout': {
        this.detach(s);
        return this.attach(s, this.newGuest());
      }
      case 'delete': {
        this.detach(s);
        this.store.deleteUser(uid);
        return this.attach(s, this.newGuest());
      }
      case 'quick': {
        if (!MODES.includes(m.mode)) return err('bad_mode');
        const stake = isStake(m.stake) ? m.stake : STAKES[0];
        if (this.store.coinsOf(uid) < stake) return err('not_enough_coins');
        if (table) this.leaveTable(uid);
        this.dequeue(uid);
        const key = m.mode + '|' + stake;
        if (!this.queues.has(key)) this.queues.set(key, []);
        this.queues.get(key)!.push({ uid, since: Date.now(), rating: this.store.ratingOf(uid, gameOf(m.mode)), coins: this.store.coinsOf(uid) });
        this.sendQueue(key);
        return this.matchmake();
      }
      case 'cancel': this.dequeue(uid); return s.conn.send({ t: 'queue', mode: null, count: 0, need: 0, botsAt: 0, now: Date.now() });
      case 'coins': return s.conn.send({ t: 'coins', rows: this.store.coinHistory(uid) });
      case 'adStart': {
        // an ad towards a skin (signed-in players only: the progress is kept on the account)
        if (m.skin) {
          const me = this.store.get(uid);
          if (me && !isSignedIn(me)) return err('sign_in_required');
          const e = this.store.skinAdCheck(uid, String(m.skin));
          if (e) return err(e);
          return s.conn.send({ t: 'adTicket', ticket: this.adTickets.issue(uid, String(m.skin)), ssv: !!this.opts.adsSsv });
        }
        // an ad that pays your last win again
        if (m.double) {
          const d = this.doubles.get(uid);
          if (!d || d.used || Date.now() - d.at > ECONOMY.doubleMinutes * 60_000) return err('double_gone');
          return s.conn.send({ t: 'adTicket', ticket: this.adTickets.issue(uid, { double: String(d.at) }), ssv: !!this.opts.adsSsv, double: true });
        }
        // an ad towards the next spin of the lucky wheel
        if (m.wheel) {
          const me = this.store.get(uid); if (!me) return;
          const st = this.store.wheelState(me);
          if (st.spins >= st.max) return err('wheel_done');
          if (st.ads >= st.cost) return err('wheel_ready');
          return s.conn.send({ t: 'adTicket', ticket: this.adTickets.issue(uid, { wheel: true }), ssv: !!this.opts.adsSsv, wheel: true });
        }
        if (this.store.adsToday(uid) >= ECONOMY.adsPerDay) return err('ad_limit');
        return s.conn.send({ t: 'adTicket', ticket: this.adTickets.issue(uid), ssv: !!this.opts.adsSsv });
      }
      case 'adWatched': {
        // with server-side verification on, only AdMob's signed call (/ads/ssv) pays out
        if (this.opts.adsSsv) return;
        if (!this.adLimiter.allow(uid)) return err('slow_down');
        // a ticket already paid (the app resends after a reconnect) is ignored; only a real limit is reported
        if (!this.rewardAd(uid, String(m.ticket || ''))) { if (this.store.adsToday(uid) >= ECONOMY.adsPerDay) return err('ad_limit'); }
        return;
      }
      case 'buySkin': {
        const e = this.store.buySkin(uid, String(m.id || ''));
        if (e) return err(e);
        return this.sendUser(uid);
      }
      case 'equipSkin': {
        const e = this.store.equipSkin(uid, String(m.id || ''));
        if (e) return err(e);
        return this.sendUser(uid);
      }
      case 'buy': {
        // a Google Play or App Store purchase: check it with the store, then credit it exactly once
        const product = String(m.product || ''), token = String(m.token || ''), jws = typeof m.jws === 'string' ? m.jws : '';
        const fail = (code: string) => s.conn.send({ t: 'buyFailed', product, token, code });
        if (!this.buyLimiter.allow(uid)) return fail('slow_down');
        const billing = this.opts.billing;
        if (!billing?.enabledFor(token)) return fail('purchases_off');
        if (product === SEASON_PASS.id && !SEASON_PASS.enabled && !this.store.purchase(token)) return fail('season_off');
        const seen = this.store.purchase(token);
        if (seen && seen.product !== NO_ADS.id && seen.product !== VIP.id) {
          // already credited (the app asks again until it hears back): just confirm
          if (seen.user_id !== uid) return fail('wrong_account');
          return s.conn.send({ t: 'bought', product, token, coins: 0, adFreeUntil: this.store.get(uid)?.ad_free_until ?? 0 });
        }
        billing.verify(uid, product, token, jws).then(r => {
          if (!r.ok) return fail(r.code);
          let coins = 0;
          if (product === NO_ADS.id) this.store.setAdFree(uid, token, product, r.orderId, r.until);
          else if (product === VIP.id) {
            // VIP: no ads while it's paid, its title by your name until then, and the week's boost
            this.store.setAdFree(uid, token, product, r.orderId, r.until);
            this.store.grantTitle(uid, VIP.title, r.until, null, !this.store.wornTitle(uid));
            this.store.vipWeekly(uid);
          }
          else if (itemPackById(product)) { if (this.store.creditPack(uid, token, product, r.orderId, 0)) this.store.grantPack(uid, itemPackById(product)!); }
          else if (product === SEASON_PASS.id) { if (this.store.creditPack(uid, token, product, r.orderId, 0)) this.store.seasonPremium(uid, true); }
          else if (boostPackById(product)) { const bp = boostPackById(product)!; if (this.store.creditPack(uid, token, product, r.orderId, 0)) this.store.addBoost(uid, bp.boost, bp.count); }
          else if (this.store.creditPack(uid, token, product, r.orderId, r.coins)) coins = r.coins;
          const now = this.byUser.get(uid);
          now?.conn.send({ t: 'bought', product, token, coins, adFreeUntil: this.store.get(uid)?.ad_free_until ?? 0 });
          this.sendUser(uid);
        }).catch(e => { console.error('[billing]', (e as Error).message); fail('store_unreachable'); });
        return;
      }
      case 'practice': {
        // a free, unrated game against computer players, started at once (the Unity app's practice mode)
        if (!MODES.includes(m.mode)) return err('bad_mode');
        this.dequeue(uid);
        if (table) this.leaveTable(uid);
        const level = m.level === 'easy' || m.level === 'hard' ? m.level : 'normal';
        const t = this.newTable(m.mode, defaultTarget(m.mode), true, 0, false, level);
        t.join(this.player(uid, gameOf(m.mode)));
        this.userTable.set(uid, t);
        t.fillBots();
        t.start(null);
        return;
      }
      case 'create': {
        if (!MODES.includes(m.mode)) return err('bad_mode');
        const target = targetOptions(m.mode).includes(m.target) ? m.target : defaultTarget(m.mode);
        // a room for friends: any stake from the list, or 0 to play just for fun
        const stake = m.stake === 0 ? 0 : isStake(m.stake) ? m.stake : STAKES[0];
        if (this.store.coinsOf(uid) < stake) return err('not_enough_coins');
        this.dequeue(uid);
        if (table) this.leaveTable(uid);
        const t = this.newTable(m.mode, target, true, stake);
        if (m.block && t instanceof Table) t.block = true;   // house rule: the block game (dominoes)
        t.join(this.player(uid, gameOf(m.mode)));
        this.userTable.set(uid, t);
        return this.pushView(t, uid);
      }
      case 'join': {
        const code = String(m.code || '').toLowerCase().replace(/[^a-z0-9]/g, '');
        const t = this.byCode.get(code);
        if (!t || t.closed) return err('room_not_found');
        if (t.seatOf(uid) < 0 && this.store.coinsOf(uid) < t.stake) return err('not_enough_coins');
        if (table && table !== t) this.leaveTable(uid);
        this.dequeue(uid);
        const r = t.join(this.player(uid, gameOf(t.mode)));
        if (typeof r === 'string') return err(r);
        this.userTable.set(uid, t);
        return this.pushView(t, uid);
      }
      case 'sit': {
        if (!table) return err('no_table');
        const e = table.sit(uid, Number(m.seat));
        return e ? err(e) : undefined;
      }
      case 'leave': {
        this.dequeue(uid);
        this.unwatch(uid);
        if (table) this.leaveTable(uid);
        return s.conn.send({ t: 'left' });
      }
      case 'setup': {
        if (!table) return err('no_table');
        const mode = m.mode && MODES.includes(m.mode) ? m.mode : undefined;
        if (mode && gameOf(mode) !== gameOf(table.mode)) return err('bad_mode');
        const target = m.target !== undefined && targetOptions(mode ?? table.mode).includes(m.target) ? m.target : undefined;
        const stake = isStake(m.stake) ? m.stake : undefined;
        const block = typeof m.block === 'boolean' && table instanceof Table ? m.block : undefined;
        const e = table instanceof Table ? table.setup(uid, mode, target, stake, block) : table.setup(uid, mode, target, stake); return e ? err(e) : undefined;
      }
      case 'bot': { if (!table) return err('no_table'); const e = table.addBot(uid, Number(m.seat)); return e ? err(e) : undefined; }
      case 'kick': {
        if (!table) return err('no_table');
        const victim = table.seats[Number(m.seat)];
        const e = table.kick(uid, Number(m.seat));
        if (e) return err(e);
        if (victim && !victim.bot) { this.userTable.delete(victim.uid); this.byUser.get(victim.uid)?.conn.send({ t: 'left' }); }
        return;
      }
      case 'start': {
        if (!table) return err('no_table');
        if (uid !== table.hostUid) return err('not_host');
        if (table.phase !== 'lobby') return err('in_progress');
        if (table.seats.some(x => !x)) return err('seats_empty');
        // everyone puts their stake in before the first move
        if (!this.takeStakes(table)) return err('player_short');
        const e = table.start(uid);
        if (e) { this.refundAll(table, false); return err(e); }
        return;
      }
      case 'act': {
        if (!table) return err('no_table');
        const a = m.a as Record<string, unknown>;
        if (!a || typeof a !== 'object' || typeof a.t !== 'string') return err('bad_action');
        let e: string | null;
        if (table instanceof Table) {
          e = table.act(uid, a.t === 'play' ? { t: 'play', id: Number(a.id), e: a.e as 'L' | 'R' | 'C' | undefined } : a.t === 'draw' ? { t: 'draw', from: a.from === 'top' || a.from === 'bottom' ? a.from : undefined } : a.t === 'peek' ? { t: 'peek', from: a.from === 'bottom' ? 'bottom' : 'top' } : { t: 'pass' });
        } else {
          // keep only the fields each kind of move uses, as numbers
          const n = (x: unknown) => Number(x);
          const clean: BoardAction | null =
            a.t === 'move' ? { t: 'move', from: n(a.from), to: n(a.to), promo: (['q', 'r', 'b', 'n'] as const).find(p => p === a.promo) } :
            a.t === 'step' ? { t: 'step', from: n(a.from), to: n(a.to), via: Array.isArray(a.via) ? a.via.slice(0, 4).map(n) : undefined } :
            a.t === 'pawn' ? { t: 'pawn', i: n(a.i) } : a.t === 'roll' ? { t: 'roll' } : a.t === 'pass' ? { t: 'pass' } :
            // the card games: play a card, bid, name a trump, call, estimate (konkan's moves too)
            a.t === 'card' ? { t: 'card', id: n(a.id) } : a.t === 'bid' ? { t: 'bid', n: n(a.n) } : a.t === 'trump' ? { t: 'trump', suit: n(a.suit) } :
            a.t === 'call' ? { t: 'call', n: n(a.n), suit: a.suit === undefined ? undefined : n(a.suit) } : a.t === 'est' ? { t: 'est', n: n(a.n) } :
            a.t === 'draw' ? { t: 'draw' } : a.t === 'take' ? { t: 'take' } : a.t === 'back' ? { t: 'back' } : a.t === 'throw' ? { t: 'throw', id: n(a.id) } :
            a.t === 'add' ? { t: 'add', id: n(a.id), meld: n(a.meld) } :
            a.t === 'down' && Array.isArray(a.melds) ? { t: 'down', melds: (a.melds as unknown[]).slice(0, 8).map(m => (Array.isArray(m) ? m.slice(0, 14).map(n) : [])) } : null;
          e = clean ? table.act(uid, clean) : 'bad_action';
        }
        if (e) { err(e); this.pushView(table, uid); }
        return;
      }
      case 'emote': {
        if (!table || !EMOTES.includes(m.k)) return;
        const sp = stickerPackOf(m.k); if (sp && !this.store.packsOf(uid).includes(sp.id)) return err('not_owned');   // a paid sticker: owners only
        if (this.store.mutedUntil(uid) > Date.now()) return err('chat_muted');
        table.emote(uid, m.k); return;
      }
      case 'rank': {
        const period = m.period === 'month' ? 'month' : 'all';
        const scope: RankScope = m.scope === 'country' || m.scope === 'gov' ? m.scope : 'all';
        const me = this.store.get(uid);
        const where = scope === 'country' ? me?.country ?? '' : scope === 'gov' ? me?.gov ?? '' : '';
        const lb = this.store.rankBoard(uid, period, scope, where, seasonOf(Date.now()));
        return s.conn.send({ t: 'rank', period, scope, where: where || null, rows: lb.rows, me: lb.me, prizes: [...MONTHLY_EARNER_PRIZES] });
      }
      case 'titleBoard': return s.conn.send({ t: 'titleBoard', ...this.titleBoard(uid) });
      case 'setCountry': return err('country_auto');   // from the phone's settings and location
      case 'lb': {
        if (m.game === 'coins') {
          // the whole game: the most coins won in games, every game together (all time, or this month)
          const month = m.period === 'month';
          const d = new Date(); const since = month ? Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), 1) : 0;
          const lb = this.store.coinsBoard(uid, since);
          return s.conn.send({ t: 'lb', game: 'coins', period: month ? 'month' : 'all', rows: lb.rows, me: lb.me });
        }
        if (m.game === 'week') {
          const lb = this.store.weeklyBoard(uid);
          return s.conn.send({ t: 'lb', game: 'week', rows: lb.rows, me: lb.me, week: weekKey(), endsAt: weekEndsAt(), prizes: [...WEEKLY_PRIZES] });
        }
        const game: GameId = m.game && (GAMES as string[]).includes(m.game) ? m.game as GameId : 'domino';
        const lb = this.store.leaderboard(uid, game);
        return s.conn.send({ t: 'lb', game, rows: lb.rows, me: lb.me, month: this.monthRace(uid, game) });
      }
      case 'gift': {
        if (!table) return err('no_table');
        const from = table.seatOf(uid), to = Number(m.to), target = table.seats[to];
        const g = giftByKind(String(m.k));
        if (!g || from < 0 || !target || to === from) return err('bad_gift');
        if (target.bot) return err('gift_bot');
        if (!this.giftLimiter.allow(uid)) return err('slow_down');
        if (!this.store.sendGift(uid, target.uid, g.k, g.price)) return err('not_enough_coins');
        for (const p of table.seats) if (p && !p.bot && this.userTable.get(p.uid) === table) this.byUser.get(p.uid)?.conn.send({ t: 'gift', from, to, k: g.k });
        for (const id of this.store.missionProgress(uid, { type: 'gift' })) s.conn.send({ t: 'missionDone', id });
        this.sendUser(uid); this.sendUser(target.uid);
        return;
      }
      case 'order': {
        // a drink for yourself, during a game: paid, then the waiter brings it and everyone at the table sees it
        if (!table) return err('no_table');
        const seat = table.seatOf(uid), d = drinkOnMenu(String(m.k));
        if (!d || seat < 0 || !table.seats[seat] || table.phase === 'lobby') return err('bad_order');
        if (!this.drinkLimiter.allow(uid)) return err('slow_down');
        if (!this.store.buyDrink(uid, d.price)) return err('drink_no_coins');
        for (const p of table.seats) if (p && !p.bot && this.userTable.get(p.uid) === table) this.byUser.get(p.uid)?.conn.send({ t: 'served', seat, k: d.k });
        table.seats[seat]!.served = d.k;
        table.refresh();
        this.sendUser(uid);
        return;
      }
      case 'voice': { table?.setMic(uid, !!m.on); return; }
      case 'rtc': {
        // pass an audio offer/answer to another person at the same table: everyone at a table listens, and
        // whoever turns their mic on is heard (the mic flag only shows who is talking)
        if (!table || !m.data || typeof m.data.sdp !== 'string' || m.data.sdp.length > 20_000) return;
        const from = table.seatOf(uid), target = table.seats[Number(m.to)];
        if (from < 0 || !target || target.bot || !target.uid) return;
        if (this.userTable.get(target.uid) !== table) return;
        const type = m.data.type === 'answer' ? 'answer' : 'offer';
        this.byUser.get(target.uid)?.conn.send({ t: 'rtc', from, data: { type, sdp: m.data.sdp, table: table.id } });
        return;
      }
      case 'pushToken': {
        const tok = String(m.token || '');
        if (tok.length < 20 || tok.length > 4096) return;
        this.store.savePushToken(uid, tok, m.lang === 'en' ? 'en' : 'ar', m.platform === 'ios' ? 'ios' : 'android');
        return;
      }
      case 'wearTitle': {
        const id = typeof m.id === 'string' && m.id ? m.id : null;
        if (id && !this.titles.get(id)) return err('bad_title');
        if (!this.store.wearTitle(uid, id)) return err('bad_title');
        if (table) table.setTitle(uid, id ?? undefined);
        return this.sendUser(uid);
      }
      case 'practiceDone': {
        // a game against the computer on the phone: a little experience (limited, so it can't be farmed)
        if (!this.practiceLimiter.allow(uid)) return;
        const r = this.store.addXp(uid, m.won ? XP.practiceWin : XP.practiceLoss);
        s.conn.send({ t: 'xp', ...r });
        const game: GameId = (GAMES as string[]).includes(m.game) ? m.game as GameId : 'domino';
        this.store.track(uid, 'practice', game);
        this.afterGame(uid, game, !!m.won, false, m.won ? SP.practiceWin : SP.practiceLoss);
        return this.sendUser(uid);
      }
      case 'support': {
        const text = String(m.text || '').trim().slice(0, 4000);
        if (text.length < 3) return err('support_empty');
        if (!this.supportLimiter.allow(uid) || !this.opts.support) return err('slow_down');
        const u = this.store.get(uid);
        const contact = String(m.contact || '').trim().slice(0, 200) || u?.google_email || u?.email || u?.phone || '';
        const id = this.opts.support({ uid, name: u?.name ?? '', contact, text, app: String(m.app || '').slice(0, 80) });
        return s.conn.send({ t: 'supportSent', id });
      }
      case 'groups': return this.sendGroups(uid);
      case 'groupCreate': {
        if (!this.groupLimiter.allow(uid)) return err('slow_down');
        const r = this.store.groupCreate(uid, String(m.name || ''));
        if (typeof r === 'string') return err(r);
        this.sendGroups(uid); return this.sendGroup(uid, r);
      }
      case 'groupJoin': {
        if (!this.groupLimiter.allow(uid)) return err('slow_down');
        const r = this.store.groupJoin(uid, String(m.code || ''));
        if (typeof r === 'string') return err(r);
        this.sendGroups(uid); this.sendGroup(uid, r);
        for (const o of this.store.groupMembers(r)) if (o !== uid && this.byUser.has(o)) { this.sendGroups(o); }
        return;
      }
      case 'groupLeave': {
        const id = Number(m.id); if (!this.store.groupMembers(id).includes(uid)) return err('not_member');
        this.store.groupLeave(uid, id); return this.sendGroups(uid);
      }
      case 'groupView': {
        const id = Number(m.id); if (!this.store.groupMembers(id).includes(uid)) return err('not_member');
        return this.sendGroup(uid, id);
      }
      case 'groupPlay': {
        // a room for the group: everyone in it who is online gets an invite
        const id = Number(m.id), g = this.store.groupGet(id), members = this.store.groupMembers(id);
        if (!g || !members.includes(uid)) return err('not_member');
        if (!MODES.includes(m.mode)) return err('bad_mode');
        if (!this.inviteLimiter.allow(uid)) return err('slow_down');
        this.dequeue(uid);
        if (table) this.leaveTable(uid);
        const room = this.newTable(m.mode, defaultTarget(m.mode), true, 0);
        room.join(this.player(uid, gameOf(m.mode)));
        this.userTable.set(uid, room);
        this.pushView(room, uid);
        const me = this.store.get(uid)!;
        let n = 0;
        for (const o of members) {
          if (o === uid) continue;
          const to = this.byUser.get(o); if (!to) continue;
          to.conn.send({ t: 'invited', from: { id: uid, name: me.name, ch: me.ch, photo: me.photo ?? null }, code: room.code!, mode: room.mode, stake: 0, group: g.name });
          n++;
        }
        this.opts.push?.(members.filter(o => o !== uid && !this.byUser.has(o)), [g.name + ' ☕', `${me.name} فاتح ترابيزة للشلة، تعالى العب`], [g.name + ' ☕', `${me.name} opened a table for the group: come and play`]);
        return s.conn.send({ t: 'notice', text: n ? `✓ ${n}` : '✓' });
      }
      case 'watch': {
        const e = this.watch(uid, { pid: typeof m.pid === 'string' ? m.pid : undefined, table: typeof m.table === 'string' ? m.table : undefined });
        return e ? err(e) : undefined;
      }
      case 'unwatch': return this.unwatch(uid, true);
      case 'track': {
        // a few things only the app knows, for the dashboard's analytics
        const name = String(m.name || '');
        if (['guide_start', 'guide_skip', 'shop_open', 'season_open', 'groups_open'].includes(name)) this.store.track(uid, name);
        return;
      }
      case 'setLudoColor': {
        const c = Number(m.color);
        if (!Number.isInteger(c) || c < -1 || c > 3) return err('bad_color');
        this.store.setLudoColor(uid, c);
        return this.sendUser(uid);
      }
      case 'setGov': return err('gov_auto');   // the governorate comes from the player's location now
      case 'location': {
        // the phone's rough location, turned into a governorate here (the place itself is not kept)
        const lat = Number(m.lat), lon = Number(m.lon);
        if (!Number.isFinite(lat) || !Number.isFinite(lon) || Math.abs(lat) > 90 || Math.abs(lon) > 180) return err('bad_location');
        const r = this.store.placeFrom(uid, lat, lon);
        s.conn.send({ t: 'placed', result: r });
        return this.sendUser(uid);
      }
      case 'govBoard': {
        const me = this.store.get(uid);
        const govs = this.store.govBoard();
        const gov = typeof m.gov === 'string' && isGov(m.gov) ? m.gov : me?.gov || govs[0]?.gov || '';
        const last = this.store.govBoard(weekKey(Date.now() - 7 * 86_400_000))[0]?.gov ?? null;
        return s.conn.send({ t: 'govBoard', govs, gov, players: gov ? this.store.govPlayers(gov, uid) : [], mine: me?.gov || null, lastWinner: last, prize: GOV_WEEK.prize, minGames: GOV_WEEK.minGames });
      }
      case 'wheelSpin': {
        const r = this.store.wheelSpin(uid);
        if (!r) return err('wheel_not_ready');
        const me = this.store.get(uid);
        s.conn.send({ t: 'wheelResult', ...r, wheel: me ? this.store.wheelState(me) : null });
        this.sendUser(uid);
        return;
      }
      case 'crashReport': {
        // crash and error reports from the app, into the server log (for finding crashes on some phones)
        if (!this.reportLimiter.allow(uid)) return;
        const c = (v: unknown, n: number) => String(v ?? '').replace(/[\r\n]+/g, ' | ').slice(0, n);
        console.log(`[client ${c(m.kind, 10)}] ${c(m.model, 40)} · ${c(m.gpu, 80)} · ${c(m.api, 20)} · ${c(m.os, 60)} · ${Number(m.mem) || 0} MB RAM, ${Number(m.gmem) || 0} MB GPU · v${c(m.ver, 12)} · at ${c(m.where, 30)} · ${c(m.msg, 1500)}`);
        return;
      }
      case 'prayerPush': { this.store.setPrayerPush(uid, !!m.on); this.sendUser(uid); return; }
      case 'tutorialDone': {
        // the first-game guide: its reward, once
        const coins = this.store.tutorialDone(uid, ECONOMY.tutorialCoins);
        if (coins) s.conn.send({ t: 'tutorialReward', coins });
        return this.sendUser(uid);
      }
      case 'chestOpen': {
        const r = this.store.chestOpen(uid, Number(m.step));
        if (typeof r === 'string') return err(r);
        s.conn.send({ t: 'chestOpened', step: Number(m.step), ...r });
        const x = this.store.addXp(uid, r.xp); s.conn.send({ t: 'xp', ...x });
        return this.sendUser(uid);
      }
      case 'prizeRace': {
        // the month's money prize: the leaders, where the player stands, how long is left
        return s.conn.send({ t: 'prizeRace', ...this.prizeRace(uid) });
      }
      case 'prizeClaim': {
        // the month's winner gives the number to pay the prize to: Vodafone Cash (010) or InstaPay (any Egyptian mobile)
        const u = this.store.get(uid); if (!u) return;
        // paid to a real wallet: only for accounts that can be got back (Google, Apple, mobile number or e-mail)
        if (!u.google_sub && !u.apple_sub && !u.fb_sub && !u.phone && !u.email) return err('sign_in_first');
        const method = m.method === 'instapay' ? 'instapay' : 'vf';
        const phone = walletNumber(String(m.phone || ''), method === 'vf' ? ['010'] : this.prizeCfg.prefixes);
        if (!phone) return err(method === 'vf' ? 'bad_wallet' : 'bad_phone');
        const e = this.store.claimPrize(uid, Number(m.id), phone, Date.now(), method);
        if (e) return err(e);
        const p = this.store.prizeGet(Number(m.id))!;
        console.log(`[prize] #${p.id} ${p.month} ${p.game}: ${p.egp} EGP asked for by ${method === 'vf' ? 'Vodafone Cash' : 'InstaPay'}`);
        this.opts.onPrize?.(p.id, p.egp);
        s.conn.send({ t: 'prizeClaimed', id: p.id });
        return this.sendUser(uid);
      }
      case 'report': {
        // someone at your table (by seat), or anyone by the pid on their card
        const byPid = typeof m.pid === 'string' ? this.store.byPid(m.pid) : undefined;
        const about = byPid ? { uid: byPid.id, bot: false } : table ? table.seats[Number(m.seat)] : null;
        if (!about || about.bot || about.uid === uid) return err('bad_report');
        if (!this.reportLimiter.allow(uid)) return err('slow_down');
        this.store.report(uid, about.uid, String(m.reason || '').slice(0, 40), table?.id ?? 'card');
        // three different players reporting someone in a day switch their chat off for a day
        if (this.store.reporters(about.uid, Date.now() - 86_400_000) >= 3 && this.store.mutedUntil(about.uid) < Date.now()) {
          this.store.mute(about.uid, Date.now() + 86_400_000);
          this.store.removeOwnPhoto(about.uid);   // and their own picture comes down (it may be what was reported)
          console.log('[report] chat muted for a day, own picture removed:', publicId(about.uid));
          for (const t of this.tables.values()) if (t.seatOf(about.uid) >= 0) { const st = t.seats[t.seatOf(about.uid)]; if (st) st.muted = true; t.refresh(); }
          this.sendUser(about.uid);
        }
        return;
      }
    }
  }

  /** A player's card as `viewer` sees it (null viewer: anyone, e.g. the public API). */
  card(viewer: string | null, pid: string): PlayerCard | null {
    const u = this.store.byPid(pid);
    const st = u ? this.store.playerStats(u.id) : null;
    if (!u || !st) return null;
    const t = this.userTable.get(u.id);
    return { pid, name: u.name, ch: u.ch, photo: u.photo ?? null, title: this.store.wornTitle(u.id), ...st, online: this.byUser.has(u.id), playing: !!t && !t.closed && t.phase !== 'lobby',
      me: viewer === u.id, friend: viewer && viewer !== u.id ? this.store.friendStatus(viewer, u.id) : null,
      vsYou: viewer && viewer !== u.id ? this.store.headToHead(viewer, u.id) : null };
  }

  /** Lets a player's open app know their friends list changed (after the HTTP API changed it). */
  friendsUpdated(uid: string) { this.sendFriends(uid); }
  /** Who is connected right now. */
  isOnline(uid: string) { return this.byUser.has(uid); }
  /** Sends any message to a player's open app. */
  notify(uid: string, msg: S2C) { this.byUser.get(uid)?.conn.send(msg); }

  /* ---------------- identity ---------------- */

  /** A player's friends list, with who is online and who is in a game right now. */
  private sendFriends(uid: string) {
    const s = this.byUser.get(uid); if (!s) return;
    const rows: FriendRow[] = [];
    for (const l of this.store.friendLinks(uid)) {
      const u = this.store.get(l.other); if (!u) continue;
      const t = this.userTable.get(u.id);
      rows.push({ id: u.id, pid: publicId(u.id), name: u.name, ch: u.ch, photo: u.photo ?? null, status: l.status, online: this.byUser.has(u.id), playing: !!t && !t.closed && t.phase !== 'lobby' });
    }
    rows.sort((a, b) => (a.status === 'incoming' ? 0 : 1) - (b.status === 'incoming' ? 0 : 1) || Number(b.online) - Number(a.online) || a.name.localeCompare(b.name));
    s.conn.send({ t: 'friends', rows });
  }
  /** Someone came online or left: their online friends see it. */
  private friendsChanged(uid: string) {
    if (this.stopping) return;   // (shutting down: the database may be closed already)
    for (const l of this.store.friendLinks(uid)) if (l.status === 'friend' && this.byUser.has(l.other)) this.sendFriends(l.other);
  }

  private newGuest(): UserRow {
    return this.store.createGuest('Player' + Math.floor(1000 + Math.random() * 9000), Math.floor(Math.random() * 5));
  }

  /**
   * Signing in with a phone number or Google: an account that already uses it is opened (as with email);
   * otherwise it is added to the account in use, so a guest keeps their coins, ratings and name.
   */
  private signIn(s: Session, via: 'phone' | 'google' | 'playgames' | 'apple' | 'facebook', key: string, email: string | null, name: string | null, photo: string | Buffer | null = null) {
    const uid = s.uid; if (!uid) return;
    const existing = via === 'phone' ? this.store.byPhone(key) : via === 'google' ? this.store.byGoogle(key) : via === 'apple' ? this.store.byApple(key) : via === 'facebook' ? this.store.byFacebook(key) : this.store.byPlayGames(key);
    console.log(`[signin] ${via}: session ${uid.slice(0, 6)} → ${existing ? 'existing ' + existing.id.slice(0, 6) + (existing.banned ? ' (banned)' : '') : 'new link'}`);
    if (existing) {
      if (photo) this.setSignInPhoto(existing.id, photo);   // the picture follows the Google / Facebook account
      if (existing.id !== uid) { this.detach(s); this.attach(s, existing); } else if (photo) this.sendUser(uid);
      return s.conn.send({ t: 'signedIn', via, fresh: false });
    }
    const link = (id: string) => {
      if (via === 'phone') this.store.setPhone(id, key); else if (via === 'google') this.store.setGoogle(id, key, email); else if (via === 'apple') this.store.setApple(id, key, email); else if (via === 'facebook') this.store.setFacebook(id, key); else this.store.setPlayGames(id, key);
      if (photo) this.setSignInPhoto(id, photo);
      const u = this.store.get(id)!;
      // a guest name like Player1234 becomes the Google first name
      const clean = cleanName(name);
      if (via !== 'phone' && clean && /^Player\d{4}$/.test(u.name)) this.store.setProfile(id, clean, u.ch);
    };
    const me = this.store.get(uid)!;
    if (via === 'phone' ? me.phone : via === 'google' ? me.google_sub : via === 'apple' ? me.apple_sub : via === 'facebook' ? me.fb_sub : me.pg_id) {
      // this account already has a different number / Google account: start a new account for this one
      this.detach(s);
      const u = this.newGuest(); link(u.id);
      this.attach(s, this.store.get(u.id)!);
    } else { link(uid); this.sendUser(uid); }
    s.conn.send({ t: 'signedIn', via, fresh: true });
  }

  /** Google gives a picture's link; Facebook's picture is downloaded and kept here (its links expire). */
  private setSignInPhoto(id: string, photo: string | Buffer) {
    if (typeof photo === 'string') this.store.setPhoto(id, photo); else this.store.setSignInPhoto(id, photo, this.opts.publicUrl ?? '');
  }

  /** The phone app is older than the dashboard's minimum build for its platform (the website, which has no
   * build, never is). iPhone builds count from 1 (App Store Connect), Android's from the Unity build's number. */
  private outdated(s: Session): boolean {
    const up = this.opts.settings?.value.update;
    const min = (isIos(s) ? up?.minBuildIos : up?.minBuild) ?? 0;
    return min > 0 && (s.v ?? 1) >= 2 && (s.build ?? 0) < min;
  }

  private hello(s: Session, token: unknown) {
    if (s.uid) return;
    const id = this.tokens.verify(token);
    const u = (id && this.store.get(id)) || this.newGuest();
    if (u.banned) { s.conn.send({ t: 'err', code: 'banned', reason: u.ban_reason ?? '' }); s.conn.close(4003, 'banned'); return; }
    this.attach(s, u);
    // the dashboard's notice and maintenance message
    const st = this.opts.settings?.value;
    if (st?.notice.text && st.notice.until > Date.now()) s.conn.send({ t: 'notice', text: st.notice.text });
    if (st?.maintenance.on) s.conn.send({ t: 'notice', text: st.maintenance.message });
    // too old: the app's update dialog (apps from before the dialog read the notice)
    if (this.outdated(s)) {
      s.conn.send({ t: 'mustUpdate', min: isIos(s) ? st!.update.minBuildIos : st!.update.minBuild });
      if (!s.build) s.conn.send({ t: 'notice', text: 'لازم تحدّث اللعبة من جوجل بلاي عشان تكمل لعب · Please update the game on Google Play to keep playing' });
    }
    s.conn.send({ t: 'titles', list: this.titles.list });
  }

  private attach(s: Session, u: UserRow) {
    const prev = this.byUser.get(u.id);
    if (prev && prev !== s) { prev.uid = null; prev.conn.close(4001, 'replaced'); }
    s.uid = u.id;
    this.byUser.set(u.id, s);
    // back after a while away: a gift (before `touch` moves "last seen")
    const back = this.store.comebackGift(u, ECONOMY.comebackDays, ECONOMY.comebackCoins);
    // a season ended since last time: the league rewards
    const leagueRewards = this.store.leagueRewards(u.id);
    // last week's governorate of the week was yours, and you played for it
    const govPrize = WEEKLY_ON ? this.store.govPrize(u.id) : null;
    // the country, from the phone's settings, the first time (the player can change it in Settings)
    if (!u.country && s.country) this.store.setCountry(u.id, s.country);
    this.store.touch(u.id);
    // VIP: this week's double-win boost, if a week has passed
    const vipGift = this.store.vipWeekly(u.id);
    // the daily reward: newer phones show the track and the player collects it; older ones get it at once
    const daily = (s.v ?? 1) < 2 ? this.store.claimDaily(u.id) : { coins: 0, streak: 0 };
    const fresh = this.store.get(u.id) ?? u;
    s.conn.send({ t: 'welcome', user: this.pub(fresh), token: this.tokens.issue(u.id), now: Date.now(), ice: this.iceFor(u.id), guestsOnline: this.opts.guestsOnline !== false,
      config: this.config(),
      login: { google: !!this.opts.google?.enabled, apple: !!this.opts.apple?.enabled, facebook: !!this.opts.facebook?.enabled && !!this.opts.settings?.value.login?.facebook, phone: !!this.opts.phones?.enabled, playGames: this.opts.google?.playGamesEnabled ? this.opts.google.clientId : undefined } });
    this.friendsChanged(u.id);
    this.friendOnlinePush(u);
    if (leagueRewards.length) s.conn.send({ t: 'leagueRewards', rows: leagueRewards });
    if (govPrize) s.conn.send({ t: 'govPrize', ...govPrize });
    if (vipGift) s.conn.send({ t: 'vipGift' });
    // a friend invited you while you were away (you got a notification): the invitation, if the room still waits
    const inv = this.pendingInvites.get(u.id);
    if (inv) {
      this.pendingInvites.delete(u.id);
      const room = this.byCode.get(inv.code);
      if (Date.now() - inv.at < 15 * 60_000 && room && !room.closed && room.phase === 'lobby' && room.seatOf(inv.from) >= 0) s.conn.send(inv.msg);
    }
    if (daily.coins) s.conn.send({ t: 'bonus', coins: daily.coins, streak: daily.streak });
    if (back) s.conn.send({ t: 'comeback', coins: back, days: Math.floor((Date.now() - u.seen) / 86_400_000) });
    const t = this.userTable.get(u.id);
    if (t && !t.closed) { t.setOnline(u.id, true); this.pushView(t, u.id); }
  }

  private detach(s: Session) {
    if (!s.uid) return;
    const uid = s.uid;
    this.dequeue(uid);
    this.unwatch(uid);
    if (this.userTable.has(uid)) this.leaveTable(uid);
    this.byUser.delete(uid);
    s.uid = null;
    if (!this.stopping) this.store.touch(uid);   // "last seen": when they left
  }

  /**
   * A signed-in player came back after at least 30 minutes away: their friends who aren't in the game get a
   * notification. Each friend gets at most one of these every 3 hours, and each player causes at most one round
   * every 6 hours. None for a few minutes after the server starts (everyone reconnects then).
   */
  private friendOnlinePush(u: UserRow) {
    const now = Date.now();
    if (!this.opts.push || !isSignedIn(u) || now - this.startedAt < 5 * 60_000 || now - (u.seen ?? 0) < 30 * 60_000) return;
    if (now - (this.onlinePushFrom.get(u.id) ?? 0) < 6 * 3600_000) return;
    const to = this.store.friendLinks(u.id).filter(l => l.status === 'friend' && !this.byUser.has(l.other) && now - (this.onlinePushTo.get(l.other) ?? 0) >= 3 * 3600_000)
      .map(l => l.other).slice(0, 100);
    if (!to.length) return;
    this.onlinePushFrom.set(u.id, now);
    for (const id of to) this.onlinePushTo.set(id, now);
    this.opts.push(to, ['صاحبك متصل دلوقتي 🟢', `${u.name} دخل القهوة، تعالى العب معاه`], ['A friend is online 🟢', `${u.name} just came in. Come and play together`]);
  }

  /** STUN servers plus short-lived TURN credentials (coturn "use-auth-secret" scheme). */
  private iceFor(uid: string): IceServer[] {
    const out: IceServer[] = [];
    if (this.opts.stunUrls?.length) out.push({ urls: this.opts.stunUrls });
    if (this.opts.turnUrls?.length && this.opts.turnSecret) {
      const username = `${Math.floor(Date.now() / 1000) + 24 * 3600}:${uid}`;
      const credential = crypto.createHmac('sha1', this.opts.turnSecret).update(username).digest('base64');
      out.push({ urls: this.opts.turnUrls, username, credential });
    }
    return out;
  }

  /** A player's app should show what changed (the dashboard settled their prize). */
  refreshPlayer(uid: string) { this.sendUser(uid); }
  private get prizeCfg(): GameSettings['prizes'] { return this.opts.settings?.value.prizes ?? PRIZES; }
  /** A player as the app sees them, with their monthly prizes and what the prizes are this month. */
  private pub(u: UserRow) {
    const c = this.prizeCfg;
    return { ...this.store.publicUser(u), prizes: this.store.prizesOf(u.id), prize: { on: c.enabled, egp: c.egp, claimDays: c.claimDays, minGames: c.minGames ?? 30, endsAt: seasonEndsAt(Date.now()), payHours: 24 }, adReward: ECONOMY.adReward, tutorialCoins: ECONOMY.tutorialCoins,
      // what the dashboard switched on: the tournament section and the season pass
      features: { tourney: TOURNEY.enabled !== false, season: SEASON_PASS.enabled },
      event: this.eventFor(u.id) };
  }
  /** How long matchmaking waits for people, and a turn's length (dashboard). */
  setTiming(botFillMs: number, turnMs: number, dominoTurnMs?: number) { this.opts.botFillMs = botFillMs; this.opts.turnMs = turnMs; if (dominoTurnMs) this.opts.dominoTurnMs = dominoTurnMs; }
  /** Players online now. */
  get onlineIds(): string[] { return [...this.byUser.keys()]; }
  /** A message on every open app (the dashboard's notice). */
  noticeAll(text: string) { for (const ss of this.byUser.values()) ss.conn.send({ t: 'notice', text }); }
  /** Someone's account changed from the dashboard: their app updates (or, banned, they are sent away). */
  /** What the app takes from the dashboard's settings: how often ads show between games, the games that are off,
   *  the table stakes and the lucky wheel's prizes. Sent at sign-in and again to everyone when it changes. */
  config() {
    const off = this.opts.settings?.value.games?.off ?? [];
    return { adEvery: ADS.every, gamesOff: off, stakes: [...STAKES], wheel: WHEEL.segments.map(x => x.coins) };
  }
  configChanged() { const c = this.config(); for (const ss of this.byUser.values()) ss.conn.send({ t: 'config', ...c }); }
  private gameOff(mode: Mode) { return MODES.includes(mode) && (this.opts.settings?.value.games?.off ?? []).includes(gameOf(mode)); }

  /** The dashboard's live view: every table now, and who is online. */
  live() {
    const tables = [...this.tables.values()].filter(t => !t.closed).map(t => ({
      id: t.id, mode: t.mode, game: gameOf(t.mode), stake: t.stake ?? 0, phase: t.phase, private: !!t.code, code: t.code,
      seats: t.seats.map(x => x ? { uid: x.uid, name: x.name, bot: x.bot, online: x.online } : null),
    }));
    const online = [...this.byUser.keys()].map(uid => {
      const u = this.store.get(uid), t = this.userTable.get(uid);
      return { uid, name: u?.name ?? '?', coins: u?.coins ?? 0, table: t && !t.closed ? t.id : null, mode: t && !t.closed ? t.mode : null };
    });
    return { tables, online, queued: [...this.queues.entries()].map(([k, q]) => ({ key: k, players: q.length })).filter(q => q.players > 0) };
  }
  /** Real people at a game right now (online, at an open table that has started), for each game. */
  playingByGame(): Record<string, number> {
    const n: Record<string, number> = {};
    for (const t of this.tables.values()) {
      if (t.closed || t.phase === 'lobby') continue;
      const k = gameOf(t.mode);
      n[k] = (n[k] ?? 0) + t.humans().filter(h => h.online).length;
    }
    return n;
  }
  /** Closes a player's connection (the app reconnects by itself: a fresh start for a stuck player). */
  kick(uid: string) { const ss = this.byUser.get(uid); if (!ss) return false; ss.conn.close(4000, 'kicked'); return true; }

  adminChanged(uid: string) {
    const u = this.store.get(uid), ss = this.byUser.get(uid);
    if (!u || !ss) return;
    if (u.banned) { ss.conn.send({ t: 'err', code: 'banned', reason: u.ban_reason ?? '' }); this.detach(ss); ss.conn.close(4003, 'banned'); return; }
    this.titleToTable(uid);
    this.sendUser(uid);
  }
  /** The title a player wears, onto their seat at the table (when it changed from outside the game). */
  private titleToTable(uid: string) { const t = this.userTable.get(uid); if (t && !t.closed) t.setTitle(uid, this.store.wornTitle(uid) ?? undefined); }

  private sendUser(uid: string) {
    const u = this.store.get(uid); const s = this.byUser.get(uid);
    if (u && s) s.conn.send({ t: 'user', user: this.pub(u) });
  }

  /* ---------------- tables ---------------- */

  /** A person as they sit at a table: name, character, rating in this game and their look (hat, drink). */
  private player(uid: string, game: GameId): Player {
    const u = this.store.get(uid)!;
    const eq = parseEquip(u.equip), owned = this.store.skinsOf(uid);
    return { uid, name: u.name, ch: u.ch, photo: u.photo ?? null, bot: false, rating: this.store.ratingOf(uid, game),
      hat: skinFor('hat', eq, owned), drink: skinFor('drink', eq, owned), muted: (u.muted_until ?? 0) > Date.now(), title: this.store.wornTitle(uid) ?? undefined, win: skinFor('win', eq, owned),
      ludoColor: typeof u.ludo_color === 'number' && u.ludo_color >= 0 ? u.ludo_color : undefined,
      yardPick: [...this.sessions].some(x => x.uid === uid && (isIos(x) || (x.build ?? 0) >= YARD_PICK_BUILD)) };
  }

  /** Computer players in matchmade games and the tournament get people's names and a rating near the table's. */
  private botMaker(rating: number): BotMaker { return (_seat, used) => botIdentity(used, rating); }

  private newTable(mode: Mode, target: number, isPrivate: boolean, stake: number, humanBots = false, botLevel?: 'easy' | 'normal' | 'hard'): Room {
    let code: string | null = null;
    if (isPrivate) {
      do { code = Array.from({ length: 5 }, () => CODE_ALPHABET[crypto.randomInt(CODE_ALPHABET.length)]).join(''); } while (this.byCode.has(code));
    }
    const opts = {
      id: crypto.randomUUID(), code, mode, target, private: isPrivate, stake,
      turnMs: gameOf(mode) === 'domino' ? this.opts.dominoTurnMs ?? this.opts.turnMs : this.opts.turnMs, nextRoundMs: this.opts.nextRoundMs, botDelay: this.opts.botDelay, offlineGraceMs: this.opts.graceMs ?? 30_000, lobbyAfterMatchMs: this.opts.lobbyAfterMatchMs, humanBots,
      autoMoveMs: this.opts.autoMoveMs, chessClockMs: this.opts.chessClockMs, botLevel,
    };
    const hooks = {
      changed: (tb: Room) => this.broadcast(tb),
      emote: (tb: Room, seat: number, k: Emote) => this.emote(tb, seat, k),
      matchEnd: (tb: Room, res: { team: number; scores: number[]; deltas: (number | null)[] }) => this.onMatchEnd(tb, res),
      closed: (tb: Room) => this.onClosed(tb),
    };
    const t: Room = gameOf(mode) === 'domino' ? new Table(opts, hooks) : new BoardTable(opts, hooks);
    this.tables.set(t.id, t);
    if (code) this.byCode.set(code, t);
    return t;
  }

  private leaveTable(uid: string) {
    const t = this.userTable.get(uid);
    this.userTable.delete(uid);
    if (t) this.forfeit(t, uid);
    // walking out of a match between two sides (1 v 1, or two teams) loses it: the other side wins at once and
    // takes the stakes; with three or four sides the game goes on (the computer plays the empty seat)
    if (t && (t.phase === 'play' || t.phase === 'rend') && t.scores.length === 2) {
      const seat = t.seatOf(uid);
      if (seat >= 0) t.forfeitTo(1 - teamOf(t.mode, seat));
    }
    t?.leave(uid);
    if (t && this.rematch.has(t.id)) this.sendRematch(t, true);
  }

  /* ---------------- rematch: the same people again ---------------- */

  private voteRematch(uid: string) {
    const t = this.userTable.get(uid);
    // (a practice game against the computer: the app simply starts a new one)
    if (!t || t.closed || t.phase !== 'mend' || this.tourneyTables.has(t.id) || (t.isPrivate && t.opts.botLevel)) return;
    const votes = this.rematch.get(t.id) ?? new Set<string>();
    votes.add(uid); this.rematch.set(t.id, votes);
    const here = t.humans().filter(h => h.online && this.userTable.get(h.uid) === t);
    if (here.every(h => votes.has(h.uid))) return t.isPrivate ? this.roomRematch(t) : this.startRematch(t, here.map(h => h.uid));
    this.sendRematch(t, here.length < t.humans().length);
  }

  private sendRematch(t: Room, gone: boolean) {
    const votes = this.rematch.get(t.id) ?? new Set<string>();
    const seats = t.seats.map((s, i) => (s && !s.bot && votes.has(s.uid) ? i : -1)).filter(i => i >= 0);
    const here = t.humans().filter(h => h.online && this.userTable.get(h.uid) === t);
    for (const h of here) this.byUser.get(h.uid)?.conn.send({ t: 'rematch', seats, need: here.length, gone: gone || here.length < t.humans().length });
  }

  /** A room with friends: everyone asked to play again, so the next match starts in the same room (same code, same
   *  seats, the same house rules); if a seat emptied, the room screen comes back to wait for someone. */
  private roomRematch(t: Room) {
    this.rematch.delete(t.id);
    t.backToLobby();
    if (t.closed) return;
    const host = t.hostUid;
    if (host && t.seats.every(Boolean)) {
      if (!this.takeStakes(t)) {
        for (const h of t.humans()) this.byUser.get(h.uid)?.conn.send({ t: 'err', code: 'rematch_coins' });
      } else {
        const e = t.start(host);
        if (e) this.refundAll(t, false); else return;
      }
    }
    this.broadcast(t);
  }

  private startRematch(old: Room, people: string[]) {
    this.rematch.delete(old.id);
    if (people.some(uid => this.store.coinsOf(uid) < old.stake)) {
      for (const uid of people) this.byUser.get(uid)?.conn.send({ t: 'err', code: 'rematch_coins' });
      return;
    }
    const t = this.newTable(old.mode, old.target, false, old.stake, true);
    const game = gameOf(old.mode);
    // the same seats: people where they sat, the same computer players in theirs
    old.seats.forEach((s, i) => {
      if (s && !s.bot && people.includes(s.uid)) { t.join(this.player(s.uid, game)); this.userTable.set(s.uid, t); }
      else if (s?.bot) { t.join({ uid: 'bot' + i, name: s.name, ch: s.ch, bot: true, rating: s.rating }); }
      else t.join({ uid: 'bot' + i, ...botIdentity(t.seats.filter(Boolean).map(x => x!.ch), 1000), bot: true });
    });
    if (!this.takeStakes(t)) { people.forEach(uid => { this.userTable.delete(uid); this.byUser.get(uid)?.conn.send({ t: 'err', code: 'rematch_coins' }); }); t.close(); return; }
    t.start(null);
    old.close();
    this.botHello(t);
  }

  /* ---------------- the weekly tournament's tables ---------------- */

  /** A match of the tournament: both entrants seated (people as away until they come), started at once. */
  private tourneyTable(a: Entrant, b: Entrant, mode: Mode, target: number): string {
    const t = this.newTable(mode, target, false, 0, true);
    const game = gameOf(mode);
    for (const e of [a, b]) {
      if (e.uid) t.join(this.player(e.uid, game));
      else t.join({ uid: 'bot' + t.seats.filter(Boolean).length, name: e.name, ch: e.ch, bot: true, rating: e.rating });
    }
    this.tourneyTables.set(t.id, [a.uid, b.uid]);
    t.start(null);
    // people who aren't at this table yet: away until they open their match (the computer covers after the grace time)
    for (const e of [a, b]) if (e.uid && this.userTable.get(e.uid) !== t) t.setOnline(e.uid, false);
    // anyone sitting idle in the menus is taken there straight away
    for (const e of [a, b]) if (e.uid && this.byUser.has(e.uid) && !this.userTable.has(e.uid)) { this.userTable.set(e.uid, t); t.setOnline(e.uid, true); this.pushView(t, e.uid); }
    return t.id;
  }

  /* ---------------- rewarded ads ---------------- */

  /** Pays for one watched ad. False if the ticket is unknown or used, or today's limit is reached. */
  rewardAd(uid: string, ticket: string): boolean {
    const tk = this.store.get(uid) ? this.adTickets.take(ticket, uid) : null;
    if (!tk) return false;
    if (tk.double) {
      const d = this.doubles.get(uid);
      if (!d || d.used || String(d.at) !== tk.double) return false;
      d.used = true;
      this.store.addCoins(uid, d.coins);
      this.store.logCoins(uid, 'double', d.coins);
      this.byUser.get(uid)?.conn.send({ t: 'doubled', coins: d.coins });
      this.sendUser(uid);
      return true;
    }
    if (tk.wheel) {
      if (!this.store.wheelAd(uid)) return false;
      const me = this.store.get(uid);
      this.byUser.get(uid)?.conn.send({ t: 'wheelAd', wheel: me ? this.store.wheelState(me) : null });
      this.sendUser(uid);
      return true;
    }
    if (tk.skin) {
      // an ad towards a skin: one step closer, and the skin once enough are watched
      const r = this.store.addSkinAd(uid, tk.skin);
      if (!r) return false;
      this.byUser.get(uid)?.conn.send({ t: 'skinAd', skin: tk.skin, ...r });
      this.sendUser(uid);
      return true;
    }
    if (this.store.adsToday(uid) >= ECONOMY.adsPerDay) return false;
    this.store.addCoins(uid, ECONOMY.adReward);
    this.store.logCoins(uid, 'ad', ECONOMY.adReward);
    this.byUser.get(uid)?.conn.send({ t: 'adReward', coins: ECONOMY.adReward });
    this.sendUser(uid);
    return true;
  }

  /* ---------------- coins on the table ---------------- */

  /** Takes every person's stake as the match starts. Computer players' stakes come from the game. */
  private takeStakes(t: Room): boolean {
    const people = t.seats.map((s, i) => ({ s, i })).filter(x => x.s && !x.s.bot);
    if (!t.stake) return true;
    if (!this.store.takeStakes(people.map(x => x.s!.uid), t.stake)) return false;
    this.escrow.set(t.id, { stake: t.stake, mode: t.mode, paid: new Map(people.map(x => [x.s!.uid, { seat: x.i, left: false }])) });
    people.forEach(x => this.sendUser(x.s!.uid));
    return true;
  }

  /** Walking out of a match in progress loses the stake. */
  private forfeit(t: Room, uid: string) {
    const e = this.escrow.get(t.id), p = e?.paid.get(uid);
    if (!e || !p || p.left) return;
    p.left = true;
    this.store.logCoins(uid, 'left', -e.stake, { stake: e.stake, mode: e.mode });
    this.byUser.get(uid)?.conn.send({ t: 'payout', kind: 'left', delta: -e.stake, fee: 0, stake: e.stake });
    this.sendUser(uid);
  }

  /** Gives the stakes back (a server restart, or a match that couldn't start). */
  private refundAll(t: Room, log: boolean) {
    const e = this.escrow.get(t.id); if (!e) return;
    this.escrow.delete(t.id);
    for (const [uid, p] of e.paid) {
      if (p.left) continue;
      this.store.addCoins(uid, e.stake);
      if (log) this.store.logCoins(uid, 'refund', 0, { stake: e.stake, mode: e.mode });
      this.sendUser(uid);
    }
  }

  /** The winners take the losers' stakes, less the game's 10%. */
  private settle(t: Room, team: number) {
    const e = this.escrow.get(t.id); if (!e) return;
    this.escrow.delete(t.id);
    const won = (i: number) => teamOf(t.mode, i) === team;
    const winners = t.seats.filter((_, i) => won(i)).length, losers = t.seats.length - winners;
    const w = winnings(e.stake, winners, losers);
    for (const [uid, p] of e.paid) {
      if (p.left) continue;
      let kind: string, delta: number, fee = 0;
      const boosted = this.store.boostMatch(uid, 'win2x');   // a double-win-coins boost on: this match uses one of its matches
      if (team < 0) { kind = 'draw'; delta = 0; this.store.addCoins(uid, e.stake); }
      else if (won(p.seat)) { kind = 'win'; delta = w.net; fee = w.fee; this.store.addCoins(uid, e.stake + w.net); }   // (the old "watch an ad to double" offer is gone: double-win boosts replaced it)
      else { kind = 'loss'; delta = -e.stake; }
      this.store.logCoins(uid, kind, delta, { fee, stake: e.stake, mode: e.mode });
      const dbl = 0;
      let boost = 0;
      if (boosted && kind === 'win' && delta > 0) { boost = delta; this.store.addCoins(uid, boost); this.store.logCoins(uid, 'boost', boost, { stake: e.stake, mode: e.mode }); }
      const boostLeft = boosted ? this.store.boostsOf(uid).win2x.left : undefined;
      this.byUser.get(uid)?.conn.send({ t: 'payout', kind, delta, fee, stake: e.stake, double: dbl, boost, boostLeft });
      this.sendUser(uid);
    }
  }

  private pushView(t: Room, uid: string) {
    const s = this.byUser.get(uid);
    if (s && this.userTable.get(uid) === t) s.conn.send({ t: 'table', view: t.view(uid) });
  }

  private broadcast(t: Room) {
    for (const seat of t.seats) if (seat && !seat.bot) this.pushView(t, seat.uid);
    // people watching (a friend's game, a tournament match): the table as an onlooker sees it
    for (const w of this.watchers.get(t.id) ?? []) this.byUser.get(w)?.conn.send({ t: 'table', view: t.view(w), watch: true });
  }

  /* ---------------- friends' café groups ---------------- */

  private readonly groupLimiter = new Limiter(10, 60_000);
  private sendGroups(uid: string) {
    const rows = this.store.groupsOf(uid).map(g => ({ id: g.id, name: g.name, code: g.code, members: g.members, owner: g.owner === uid,
      online: this.store.groupMembers(g.id).filter(o => this.byUser.has(o)).length }));
    this.byUser.get(uid)?.conn.send({ t: 'groups', rows });
  }
  private sendGroup(uid: string, id: number) {
    const g = this.store.groupGet(id); if (!g) return;
    const week = weekKey();
    const members = this.store.groupWeekly(id, week).map((r, i) => {
      const t = this.userTable.get(r.id);
      return { pid: r.pid, name: r.name, ch: r.ch, photo: r.photo ?? null, online: this.byUser.has(r.id), playing: !!t && !t.closed && t.phase !== 'lobby', title: this.store.wornTitle(r.id),
        points: r.points, games: r.games, wins: r.wins, rank: i + 1, me: r.id === uid };
    });
    this.byUser.get(uid)?.conn.send({ t: 'group', group: { id, name: g.name, code: g.code, owner: g.owner === uid, week, endsAt: weekEndsAt(), members } });
  }

  /* ---------------- watching a game ---------------- */

  /** Who watches which table (table id → user ids), and the other way round. */
  private readonly watchers = new Map<string, Set<string>>();
  private readonly watching = new Map<string, string>();

  /** Watch a friend's game (by their public id) or a tournament match (by table id). */
  private watch(uid: string, target: { pid?: string; table?: string }): string | null {
    let t: Room | undefined;
    if (target.pid) {
      const f = this.store.byPid(target.pid); if (!f) return 'player_not_found';
      if (this.store.friendStatus(uid, f.id) !== 'friend' && !this.store.shareGroup(uid, f.id)) return 'not_friends';
      t = this.userTable.get(f.id);
    } else if (target.table) {
      if (!this.tourneyTables.has(target.table)) return 'not_watchable';
      t = this.tables.get(target.table);
    }
    if (!t || t.closed || t.phase === 'lobby') return 'not_playing';
    if (t.seatOf(uid) >= 0) return 'not_watchable';
    const mine = this.userTable.get(uid);
    if (mine && !mine.closed && mine.phase !== 'lobby' && mine.seatOf(uid) >= 0) return 'in_game';
    this.dequeue(uid);
    if (mine) this.leaveTable(uid);
    this.unwatch(uid);
    if (!this.watchers.has(t.id)) this.watchers.set(t.id, new Set());
    this.watchers.get(t.id)!.add(uid); this.watching.set(uid, t.id);
    this.byUser.get(uid)?.conn.send({ t: 'table', view: t.view(uid), watch: true });
    return null;
  }
  private unwatch(uid: string, tell = false) {
    const id = this.watching.get(uid); if (!id) return;
    this.watching.delete(uid);
    const set = this.watchers.get(id); set?.delete(uid); if (set && !set.size) this.watchers.delete(id);
    if (tell) this.byUser.get(uid)?.conn.send({ t: 'left' });
  }
  /** How many are watching a table. */
  watchCount(tableId: string) { return this.watchers.get(tableId)?.size ?? 0; }

  private emote(t: Room, seat: number, k: Emote) {
    for (const s of t.seats) if (s && !s.bot && this.userTable.get(s.uid) === t) this.byUser.get(s.uid)?.conn.send({ t: 'emote', seat, k });
  }

  private onMatchEnd(t: Room, res: { team: number; scores: number[]; deltas: (number | null)[] }) {
    const game = gameOf(t.mode);
    const players = t.seats.map(s => s && { uid: s.bot ? null : s.uid, bot: s.bot, rating: s.rating });
    // the weekly leaderboard counts matchmade games and rooms with at least two people (not a room full of bots)
    const weekly = !t.isPrivate || t.seats.filter(s => s && !s.bot).length >= 2;
    const vsPeople = t.seats.filter(s => s && !s.bot).length >= 2 || !t.isPrivate;
    const humans = t.seats.filter(s => s && !s.bot).map(s => s!.uid);
    const xpFor = (uid: string, won: boolean) => {
      // the month's money prize counts matchmade games only (never a room with friends)
      if (!t.isPrivate && res.team >= 0) this.store.addPrizeRace(uid, won, seasonOf(Date.now()));
      const r = this.store.addXp(uid, won ? XP.win : XP.loss);
      this.byUser.get(uid)?.conn.send({ t: 'xp', ...r });
      // missions: a friend at the table, a big stake
      const friend = humans.some(o => o !== uid && this.store.friendStatus(uid, o) === 'friend');
      this.afterGame(uid, game, won, vsPeople, won ? SP.win : SP.loss, { friend, stake: t.stake });
    };
    // the tournament: who goes on
    if (this.tourneyTables.has(t.id)) setTimeout(() => this.tourney.onResult(t.id, res.team), 0);
    // computer players with people's names say "good game" sometimes
    if (!t.isPrivate) t.seats.forEach((s, i) => { if (s?.bot && Math.random() < 0.45) setTimeout(() => { if (!t.closed) this.emote(t, i, Math.random() < 0.7 ? 'gg' : 'clap'); }, 1200 + Math.random() * 2500); });
    if (!t.isPrivate) {
      // Elo against the average rating of the other side(s). Computer players count as 1000.
      t.seats.forEach((s, i) => {
        if (!s || s.bot) return;
        const myTeam = teamOf(t.mode, i);
        const opp = t.seats.filter((o, j) => o && teamOf(t.mode, j) !== myTeam).map(o => (o!.bot ? 1000 : o!.rating));
        const avg = opp.reduce((a, b) => a + b, 0) / Math.max(1, opp.length);
        const expected = 1 / (1 + Math.pow(10, (avg - s.rating) / 400));
        const won = myTeam === res.team, draw = res.team < 0;
        const played = this.store.ratingsOf(s.uid)?.[game]?.games ?? 0;
        const k = played < 20 ? 40 : 28;
        res.deltas[i] = Math.round(k * ((draw ? 0.5 : won ? 1 : 0) - expected));
        this.store.recordResult(s.uid, res.deltas[i], won, game, weekly);
        if (!draw && !this.tourneyTables.has(t.id)) this.store.addLeague(s.uid, game, won);
        xpFor(s.uid, won);
        this.sendUser(s.uid);
      });
    } else {
      t.seats.forEach((s, i) => { if (s && !s.bot) { const won = teamOf(t.mode, i) === res.team; this.store.recordResult(s.uid, null, won, game, weekly); xpFor(s.uid, won); this.sendUser(s.uid); } });
    }
    this.settle(t, res.team);
    this.store.saveMatch({ id: t.id + ':' + Date.now(), mode: t.mode, private: t.isPrivate, players, scores: res.scores, team: res.team });
  }

  /** After any finished game (online or practice on the phone): missions, season points, the referral bonus. */
  private afterGame(uid: string, game: GameId, won: boolean, online: boolean, sp: number, extra: { friend?: boolean; stake?: number } = {}) {
    const conn = this.byUser.get(uid)?.conn;
    for (const id of this.store.missionProgress(uid, { type: 'game', game, won, online, ...extra })) conn?.send({ t: 'missionDone', id });
    if (online) { this.store.addMonthly(uid, game, won, seasonOf(Date.now())); this.store.track(uid, 'online', game); }   // the race for player of the month
    // an event on: its title for playing enough online games during it
    const ev = activeEvent();
    if (online && ev) {
      const n = this.store.eventGame(ev.id, uid);
      const t = this.titles.get(ev.titleId);
      if (t && ev.titleGames > 0 && n === ev.titleGames) {
        this.store.grantTitle(uid, t.id, ev.to + 30 * 86_400_000, ev.id);
        conn?.send({ t: 'titleWon', id: t.id, month: ev.id });
        this.titleToTable(uid);
        this.opts.push?.([uid], ['لقب جديد 🏅', `بقيت «${t.ar}»`], ['A new title 🏅', `You are now "${t.en}"`]);
      }
    }
    const tier = this.store.addSeasonSp(uid, sp);
    if (tier.to > tier.from) conn?.send({ t: 'seasonTier', tier: tier.to });
    this.payReferral(uid);
  }

  private payReferral(uid: string) {
    const r = this.store.referralFirstGame(uid);
    if (!r) return;
    const name = this.store.get(r.referrer)?.name ?? '';
    this.byUser.get(uid)?.conn.send({ t: 'referral', coins: r.coins, name, you: 'invited' });
    this.byUser.get(r.referrer)?.conn.send({ t: 'referral', coins: r.coins, name: r.name, you: 'inviter' });
    this.sendUser(uid); this.sendUser(r.referrer);
    this.opts.push?.([r.referrer], ['صاحبك وصل! 🎁', `${r.name} لعب أول ماتش، وخدتوا انتو الاتنين ${r.coins.toLocaleString('en')} كوين`], ['Your friend joined! 🎁', `${r.name} played their first game: you both got ${r.coins.toLocaleString('en')} coins`]);
  }

  private onClosed(t: Room) {
    this.rematch.delete(t.id);
    for (const w of [...(this.watchers.get(t.id) ?? [])]) this.unwatch(w, true);
    const tt = this.tourneyTables.get(t.id);
    if (tt) {
      this.tourneyTables.delete(t.id);
      // closed before the end (everyone left): whoever is still seated and online goes on
      const stayed = t.match ? null : tt.findIndex(uid => uid && t.seatOf(uid) >= 0 && t.seats[t.seatOf(uid)]?.online);
      if (!t.match) this.tourney.onClosed(t.id, stayed !== null && stayed >= 0 ? stayed : (tt[0] === null ? 0 : tt[1] === null ? 1 : null));
    }
    // a match nobody finished: on a server restart everyone gets their stake back, otherwise those who walked away lose it
    if (this.escrow.has(t.id)) {
      if (this.stopping) this.refundAll(t, true);
      else { for (const uid of this.escrow.get(t.id)!.paid.keys()) this.forfeit(t, uid); this.escrow.delete(t.id); }
    }
    this.tables.delete(t.id);
    if (t.code) this.byCode.delete(t.code);
    this.emptySince.delete(t.id);
    for (const s of t.seats) {
      if (s && !s.bot && this.userTable.get(s.uid) === t) {
        this.userTable.delete(s.uid);
        this.byUser.get(s.uid)?.conn.send({ t: 'left' });
      }
    }
  }

  /** Close tables nobody is connected to any more. */
  private sweep() {
    const now = Date.now();
    for (const t of this.tables.values()) {
      if (this.tourneyTables.has(t.id)) continue;   // tournament matches play on (the computer covers people who aren't there)
      const online = t.seats.some(s => s && !s.bot && this.byUser.has(s.uid) && this.userTable.get(s.uid) === t);
      if (online) { this.emptySince.delete(t.id); continue; }
      const since = this.emptySince.get(t.id) ?? now;
      this.emptySince.set(t.id, since);
      if (now - since > 3 * 60_000) t.close();
    }
  }

  /* ---------------- matchmaking ---------------- */

  private dequeue(uid: string) {
    for (const [key, q] of this.queues) {
      const i = q.findIndex(e => e.uid === uid);
      if (i >= 0) { q.splice(i, 1); this.sendQueue(key); }
    }
  }

  private sendQueue(key: string) {
    const q = this.queues.get(key) ?? [];
    const [mode, st] = key.split('|') as [Mode, string];
    const need = MODE_PLAYERS[mode];
    const botsAt = q.length ? q[0].since + this.opts.botFillMs : 0;
    for (const e of q) this.byUser.get(e.uid)?.conn.send({ t: 'queue', mode, count: q.length, need, botsAt, now: Date.now(), stake: Number(st) });
  }

  /**
   * Matchmaking. People wait in a queue per game mode and stake. A table is formed from players of a similar
   * level (rating) and wealth (coins): at first only close matches, the range widening the longer the first
   * person has waited. After botFillMs (8 s) the table is filled with computer players instead.
   */
  private matchmake() {
    const now = Date.now();
    for (const [key, q] of this.queues) {
      const [mode, st] = key.split('|') as [Mode, string];
      const stake = Number(st), need = MODE_PLAYERS[mode];
      // drop anyone who disconnected or can no longer cover the stake
      for (let i = q.length - 1; i >= 0; i--) {
        if (!this.byUser.has(q[i].uid)) q.splice(i, 1);
        else if (this.store.coinsOf(q[i].uid) < stake) { this.byUser.get(q[i].uid)?.conn.send({ t: 'err', code: 'not_enough_coins' }); q.splice(i, 1); }
      }
      let formed = false;
      while (q.length) {
        const first = q[0];
        const waited = (now - first.since) / 1000;
        const close = (e: QEntry) => {
          const w = Math.max(waited, (now - e.since) / 1000);
          const ratingOk = Math.abs(e.rating - first.rating) <= 120 + 30 * w;
          const lo = Math.max(1, Math.min(e.coins, first.coins)), hi = Math.max(e.coins, first.coins);
          const coinsOk = hi / lo <= 6 * Math.pow(2, w / 3);
          return ratingOk && coinsOk;
        };
        const group = [first, ...q.slice(1).filter(close)].slice(0, need);
        const timeUp = now - first.since >= this.opts.botFillMs;
        if (group.length < need && !timeUp) break;
        for (const e of group) q.splice(q.indexOf(e), 1);
        const t = this.newTable(mode, defaultTarget(mode), false, stake, true);
        const game = gameOf(mode);
        group.forEach(e => { t.join(this.player(e.uid, game)); this.userTable.set(e.uid, t); });
        const avg = group.reduce((a, e) => a + e.rating, 0) / group.length;
        t.fillBots(this.botMaker(avg));
        if (!this.takeStakes(t)) { group.forEach(e => { this.userTable.delete(e.uid); this.byUser.get(e.uid)?.conn.send({ t: 'err', code: 'not_enough_coins' }); }); t.close(); continue; }
        t.start(null);
        this.botHello(t);
        formed = true;
      }
      if (formed || q.length) this.sendQueue(key);
      if (!q.length) this.queues.delete(key);
    }
  }

  /** Computer players with people's names greet the table now and then, like people do. */
  private botHello(t: Room) {
    t.seats.forEach((s, i) => {
      if (s?.bot && s.name && Math.random() < 0.35) setTimeout(() => { if (!t.closed) this.emote(t, i, Math.random() < 0.75 ? 'hi' : 'think'); }, 1500 + Math.random() * 4000);
    });
  }
}

/** No weekly rankings any more (the leaderboard is all time or monthly): no weekly prizes either. */
const WEEKLY_ON = false;

/** The monthly prizes when the dashboard hasn't changed anything (see server/settings.ts). */
export const PRIZES: GameSettings['prizes'] = { enabled: false, egp: 1000, claimDays: 30, prefixes: ['010', '011', '012', '015'], minGames: 30 };

/** A Vodafone Cash number in any common form (Arabic digits, +20…) as 010xxxxxxxx, or null if it isn't one. */
export function walletNumber(raw: string, prefixes: string[] = ['010']): string | null {
  let d = raw.replace(/[\u0660-\u0669]/g, c => String(c.charCodeAt(0) - 0x0660)).replace(/[\u06F0-\u06F9]/g, c => String(c.charCodeAt(0) - 0x06F0)).replace(/\D/g, '');
  if (d.startsWith('0020')) d = '0' + d.slice(4);
  else if (d.startsWith('20') && d.length === 12) d = '0' + d.slice(2);
  else if (d.length === 10 && d.startsWith('1')) d = '0' + d;
  return /^01\d{9}$/.test(d) && prefixes.includes(d.slice(0, 3)) ? d : null;
}

/** When this week's leaderboard closes (next Monday 00:00 UTC). */
export function weekEndsAt(ms = Date.now()): number {
  const d = new Date(ms); d.setUTCHours(0, 0, 0, 0);
  const day = (d.getUTCDay() + 6) % 7;
  return d.getTime() + (7 - day) * 86_400_000;
}
