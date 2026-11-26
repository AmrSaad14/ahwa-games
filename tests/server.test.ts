import { test, before, after } from 'node:test';
import assert from 'node:assert/strict';
import WebSocket from 'ws';
import { createServer } from '../server/index';
import { config } from '../server/config';
import { chooseMove } from '../shared/bot';
import { normalizePhone } from '../server/login';
import { verifySsv } from '../server/ads';
import crypto from 'node:crypto';
import type { S2C, C2S, TableView, BoardView } from '../shared/protocol';

let app: ReturnType<typeof createServer>;
let port = 0;

before(async () => {
  app = createServer({ ...config, port: 0, host: '127.0.0.1', dbPath: ':memory:', staticDir: '/nonexistent',
    turnMs: 3000, botFillMs: 300, nextRoundMs: 30, botDelay: [5, 10], lobbyAfterMatchMs: 200, msgsPer5s: 10000, chessClockMs: 15_000, autoMoveMs: 30,
    login: { ...config.login, sms: 'console' }, billing: { ...config.billing, testMode: true, serviceAccount: '' } } as typeof config);
  port = await app.listen();
});
after(async () => { await app.close(); });

/** A scripted player that keeps every message and can auto-play its turns. */
class Client {
  ws!: WebSocket; msgs: S2C[] = []; view: TableView | null = null; board: BoardView | null = null; token = ''; uid = ''; autoplay = false; waiters: (() => void)[] = [];
  async open(token?: string) {
    this.ws = new WebSocket(`ws://127.0.0.1:${port}/ws`);
    await new Promise<void>((r, j) => { this.ws.once('open', () => r()); this.ws.once('error', j); });
    this.ws.on('message', d => {
      const m = JSON.parse(d.toString()) as S2C; this.msgs.push(m);
      if (m.t === 'welcome') { this.token = m.token; this.uid = m.user.id; }
      if (m.t === 'table') { if (m.view.game === 'domino') this.view = m.view; else this.board = m.view; if (this.autoplay) this.play(); }
      if (m.t === 'left') this.view = null;
      if (m.t === 'err' && process.env.DEBUG) console.log('err', m.code);
      this.waiters.splice(0).forEach(w => w());
    });
    this.send({ t: 'hello', token });
    await this.until(() => !!this.uid && this.msgs.some(m => m.t === 'welcome'));
    return this;
  }
  send(m: C2S) { this.ws.send(JSON.stringify(m)); }
  async until(fn: () => boolean, ms = 15000) {
    const end = Date.now() + ms;
    while (!fn()) {
      if (Date.now() > end) throw new Error('timed out waiting\n' + this.dump());
      await new Promise<void>(r => { this.waiters.push(r); setTimeout(r, 50); });
    }
  }
  dump() { return this.msgs.filter(m => m.t !== "table").map(m => JSON.stringify(m).slice(0, 120)).slice(-8).join("\n") + "\nVIEW " + JSON.stringify(this.view && { phase: this.view.phase, turn: this.view.turn, you: this.view.you, hand: this.view.hand, yard: this.view.yard, last: this.view.last }); }
  last<T extends S2C['t']>(t: T) { return [...this.msgs].reverse().find(m => m.t === t) as Extract<S2C, { t: T }> | undefined; }
  play() {
    const b = this.board;
    if (b && b.phase === 'play' && b.turn === b.you) {
      // play the first legal option, like an impatient player
      if (b.chess && b.chess.legal.length) { const [from, to] = b.chess.legal[0]; return this.send({ t: 'act', a: { t: 'move', from, to } }); }
      if (b.tawla) { if (!b.tawla.rolled) return this.send({ t: 'act', a: { t: 'roll' } }); const st = b.tawla.steps[0]; if (st) return this.send({ t: 'act', a: { t: 'step', from: st[0], to: st[1] } }); return; }
      if (b.ludo) { if (b.ludo.die === null) return this.send({ t: 'act', a: { t: 'roll' } }); if (b.ludo.movable.length) return this.send({ t: 'act', a: { t: 'pawn', i: b.ludo.movable[0] } }); return; }
    }
    const v = this.view; if (!v || v.phase !== 'play' || v.turn !== v.you) return;
    if (v.open !== null && v.hand.includes(v.open)) return this.send({ t: 'act', a: { t: 'play', id: v.open, e: 'C' } });   // the heaviest double opens
    const m = chooseMove(v.line, v.hand, v.yard);
    this.send({ t: 'act', a: m.t === 'play' ? { t: 'play', id: m.id, e: m.e } : m });
  }
  close() { this.ws.close(); }
}

test('guests get a token and come back as the same player', async () => {
  const a = await new Client().open();
  const uid = a.uid, token = a.token; a.close();
  const b = await new Client().open(token);
  assert.equal(b.uid, uid);
  b.close();
});

test('register, then log in from another device', async () => {
  const a = await new Client().open();
  a.send({ t: 'profile', name: 'Amr <b>', ch: 3 });
  a.send({ t: 'register', email: 'Amr@Example.com', pw: 'secret123' });
  await a.until(() => a.last('user')?.user.email === 'amr@example.com');
  assert.equal(a.last('user')!.user.name, 'Amr b');
  const b = await new Client().open();
  b.send({ t: 'login', email: 'amr@example.com', pw: 'wrong' });
  await b.until(() => b.last('err')?.code === 'bad_login');
  b.send({ t: 'login', email: 'amr@example.com', pw: 'secret123' });
  await b.until(() => b.uid === a.uid);
  a.close(); b.close();
});

test('a player can delete their account', async () => {
  const a = await new Client().open();
  a.send({ t: 'register', email: 'gone@example.com', pw: 'secret123' });
  await a.until(() => a.last('user')?.user.email === 'gone@example.com');
  const old = a.uid;
  a.send({ t: 'delete' });
  await a.until(() => a.uid !== old);
  const b = await new Client().open();
  b.send({ t: 'login', email: 'gone@example.com', pw: 'secret123' });
  await b.until(() => b.last('err')?.code === 'bad_login');
  a.close(); b.close();
});

test('private room: create, join by code, play a full match with hidden hands', async () => {
  const host = await new Client().open(), guest = await new Client().open();
  host.send({ t: 'create', mode: 'ffa2', target: 51 });
  await host.until(() => !!host.view?.code);
  const code = host.view!.code!;
  guest.send({ t: 'join', code: code.toUpperCase() });
  await guest.until(() => guest.view?.seats.filter(Boolean).length === 2);
  guest.send({ t: 'start' });
  await guest.until(() => guest.last('err')?.code === 'not_host');
  host.autoplay = guest.autoplay = true;
  host.send({ t: 'start' });
  await host.until(() => host.view?.phase === 'play');
  // each player only ever sees their own tiles
  const hv = host.view!, gv = guest.view!;
  assert.equal(hv.hand.length + gv.hand.length + hv.yard + (hv.line.f === null ? 0 : 1 + hv.line.L.length + hv.line.R.length) <= 28, true);
  assert.ok(!hv.hand.some(id => gv.hand.includes(id)), 'hands must not overlap');
  host.play(); guest.play();
  await host.until(() => host.view?.phase === 'mend', 60000);
  assert.ok(Math.max(...host.view!.match!.scores) >= 51);
  // private rooms return to the room afterwards
  await host.until(() => host.view?.phase === 'lobby', 5000);
  host.close(); guest.close();
});

test('quick match fills empty seats with computer players and updates rating', async () => {
  const p = await new Client().open();
  const before = p.last('welcome')!.user.rating;
  p.autoplay = true;
  p.send({ t: 'quick', mode: 'ffa4' });
  await p.until(() => p.last('queue')?.mode === 'ffa4');
  await p.until(() => p.view?.phase === 'play');
  assert.equal(p.view!.seats.filter(s => s?.bot).length, 3);
  p.play();
  await p.until(() => p.view?.phase === 'mend', 90000);
  const delta = p.view!.match!.deltas[p.view!.you];
  assert.equal(typeof delta, 'number');
  await p.until(() => p.last('user')?.user.games === 1);
  assert.equal(p.last('user')!.user.rating, Math.max(100, before + delta!));
  p.close();
});

test('two people searching together are matched against each other', async () => {
  const a = await new Client().open(), b = await new Client().open();
  a.send({ t: 'quick', mode: 'ffa2' }); b.send({ t: 'quick', mode: 'ffa2' });
  await a.until(() => a.view?.phase === 'play'); await b.until(() => b.view?.phase === 'play');
  assert.equal(a.view!.id, b.view!.id);
  assert.equal(a.view!.seats.filter(s => s?.bot).length, 0);
  a.send({ t: 'emote', k: 'gg' });
  await b.until(() => b.last('emote')?.k === 'gg');
  // b drops and comes back: still at the same table
  const token = b.token; b.close();
  await new Promise(r => setTimeout(r, 100));
  const b2 = await new Client().open(token);
  await b2.until(() => b2.view?.id === a.view!.id);
  b2.send({ t: 'leave' }); a.send({ t: 'leave' });
  await a.until(() => a.last('left') !== undefined);
  a.close(); b2.close();
});

test('team game (2 vs 2) runs to the end', async () => {
  const p = await new Client().open(); p.autoplay = true;
  p.send({ t: 'quick', mode: 'team' });
  await p.until(() => p.view?.phase === 'play');
  assert.equal(p.view!.scores.length, 2);
  p.play();
  await p.until(() => p.view?.phase === 'mend', 90000);
  p.close();
});

test('daily bonus, gifts between players, and coins', async () => {
  const a = await new Client().open(), b = await new Client().open();
  // older apps get the daily reward as they connect; newer ones (v2) collect it themselves
  assert.equal(a.last('bonus')?.coins, 5_000, 'daily bonus on first visit');
  const start = a.last('welcome')!.user.coins;
  assert.equal(start, 105_000);
  assert.equal(a.last('welcome')!.user.daily?.ready, false);
  // a second visit the same day gives no bonus
  const a2 = await new Client().open(a.token);
  assert.equal(a2.last('bonus'), undefined);
  a2.close();
  await new Promise(r => setTimeout(r, 100));
  const a3 = await new Client().open(a.token);
  a.close();
  a3.send({ t: 'create', mode: 'ffa3', target: 51 });
  await a3.until(() => !!a3.view?.code);
  b.send({ t: 'join', code: a3.view!.code! });
  await b.until(() => b.view?.seats.filter(Boolean).length === 2);
  a3.send({ t: 'bot', seat: 2 });
  await a3.until(() => !!a3.view?.seats[2]);
  const bSeat = b.view!.you;
  a3.send({ t: 'gift', to: bSeat, k: 'rose' });
  await b.until(() => b.last('gift')?.k === 'rose');
  assert.equal(b.last('gift')!.from, a3.view!.you);
  await a3.until(() => a3.last('user')?.user.coins === start - 3_000);
  await b.until(() => b.last('user')?.user.gifts === 1);
  // gifts to computer players are refused, and so are gifts you can't afford
  await new Promise(r => setTimeout(r, 1300));
  a3.send({ t: 'gift', to: 2, k: 'tea' });
  await a3.until(() => a3.last('err')?.code === 'gift_bot');
  a3.send({ t: 'gift', to: bSeat, k: 'diamond' });
  await a3.until(() => a3.last('user')?.user.coins === start - 53_000);
  await new Promise(r => setTimeout(r, 1300));
  a3.send({ t: 'gift', to: bSeat, k: 'diamond' });
  await a3.until(() => a3.last('user')?.user.coins === start - 103_000);
  await new Promise(r => setTimeout(r, 1300));
  a3.send({ t: 'gift', to: bSeat, k: 'diamond' });
  await a3.until(() => a3.last('err')?.code === 'not_enough_coins');
  // reporting another player is accepted
  a3.send({ t: 'report', seat: bSeat, reason: 'abuse' });
  await new Promise(r => setTimeout(r, 200));
  assert.equal((app.store.reports() as unknown[]).length, 1);
  a3.close(); b.close();
});

test('voice: offers pass between the people at the same table, mic on or not; the mic flag shows who talks', async () => {
  const a = await new Client().open(), b = await new Client().open(), c = await new Client().open();
  a.send({ t: 'create', mode: 'ffa2', target: 51 });
  await a.until(() => !!a.view?.code);
  b.send({ t: 'join', code: a.view!.code! });
  await a.until(() => a.view?.seats.filter(Boolean).length === 2);
  await b.until(() => !!b.view);
  const sig = { type: 'offer' as const, sdp: 'v=0 fake', table: '' };
  // someone not at the table can't reach them
  c.send({ t: 'rtc', to: b.view!.you, data: sig });
  await new Promise(r => setTimeout(r, 300));
  assert.equal(b.last('rtc'), undefined, 'not relayed from outside the table');
  // at the table it passes even with no mic on (everyone listens)
  a.send({ t: 'rtc', to: b.view!.you, data: sig });
  await b.until(() => b.last('rtc')?.data.sdp === 'v=0 fake');
  assert.equal(b.last('rtc')!.from, a.view!.you);
  assert.ok(Array.isArray(a.last('welcome')!.ice) && a.last('welcome')!.ice.length >= 1, 'ICE servers are provided');
  // turning the mic on and off is visible to the other player
  b.send({ t: 'voice', on: true });
  await a.until(() => a.view?.seats[b.view!.you]?.mic === true);
  b.send({ t: 'voice', on: false });
  await a.until(() => a.view?.seats[b.view!.you]?.mic === false);
  a.close(); b.close(); c.close();
});

test('tawla, ludo and chess play to the end online, with ratings kept per game', async () => {
  // tawla against the computer (quick match fills the empty seat)
  const p = await new Client().open(); p.autoplay = true;
  p.send({ t: 'quick', mode: 'tawla' });
  await p.until(() => p.board?.game === 'tawla' && p.board.phase === 'play');
  p.play();
  await p.until(() => p.board?.phase === 'mend', 120000);
  assert.ok(Math.max(...p.board!.match!.scores) >= 3, 'quick tawla plays a set to 3');
  await p.until(() => p.last('user')?.user.ratings.tawla?.games === 1);
  p.send({ t: 'leave' }); await p.until(() => p.last('left') !== undefined);
  // ludo for four: one person and three computer players
  p.send({ t: 'quick', mode: 'ludo4' });
  await p.until(() => p.board?.game === 'ludo' && p.board.phase === 'play');
  assert.equal(p.board!.seats.filter(s => s?.bot).length, 3);
  p.play();
  await p.until(() => p.board?.phase === 'mend', 120000);
  await p.until(() => p.last('user')?.user.ratings.ludo?.games === 1);
  p.send({ t: 'lb', game: 'ludo' });
  await p.until(() => p.last('lb')?.game === 'ludo');
  p.close();
  // chess between two people in a private room
  const a = await new Client().open(), b = await new Client().open();
  a.autoplay = b.autoplay = true;
  a.send({ t: 'create', mode: 'chess', target: 1 });
  await a.until(() => !!a.board?.code);
  b.send({ t: 'join', code: a.board!.code! });
  await a.until(() => a.board?.seats.filter(Boolean).length === 2);
  a.send({ t: 'start' });
  await a.until(() => a.board?.phase === 'play');
  await b.until(() => b.board?.phase === 'play');
  assert.ok(a.board!.clocks && a.board!.clocks[0] > 0, 'chess has clocks');
  a.play(); b.play();
  await a.until(() => a.board?.phase === 'mend' || a.board?.phase === 'lobby', 60000);   // 15-second clocks in tests
  a.close(); b.close();
});

test('leaderboard and health endpoints answer', async () => {
  const c = await new Client().open();
  c.send({ t: 'lb' });
  await c.until(() => !!c.last('lb'));
  // the ranking: every game together, all time or this month, everyone / your country / your governorate
  c.send({ t: 'rank', period: 'month', scope: 'all' });
  await c.until(() => c.last('rank')?.period === 'month');
  c.send({ t: 'rank', scope: 'gov' });
  await c.until(() => c.last('rank')?.scope === 'gov');
  assert.equal(c.last('rank').rows.length, 0, 'no governorate picked: nothing to show');
  // the governorate comes from the phone's location (not picked), and stays 60 days
  c.send({ t: 'setGov', gov: 'cairo' });
  await c.until(() => c.last('err')?.code === 'gov_auto');
  c.send({ t: 'location', lat: 31.2001, lon: 29.9187 });   // Alexandria
  await c.until(() => c.last('user')?.user.gov === 'alex' && c.last('user')?.user.country === 'EG');
  assert.ok(c.last('user').user.govNext > Date.now() + 59 * 86_400_000);
  c.send({ t: 'location', lat: 30.0444, lon: 31.2357 });   // Cairo, a week later: still Alexandria
  await c.until(() => c.last('placed')?.result === 'locked');
  assert.equal(c.last('user').user.gov, 'alex');
  c.send({ t: 'titleBoard' });
  await c.until(() => !!c.last('titleBoard'));
  assert.equal(c.last('titleBoard').days, 30);
  assert.deepEqual(c.last('titleBoard').race.map((r: { title: string }) => r.title), ['potm_all', 'champ_country', 'potm_gov_alex']);
  const res = await fetch(`http://127.0.0.1:${port}/healthz`);
  assert.equal(res.status, 200);
  assert.equal((await res.json()).ok, true);
  c.close();
});

test('stakes: the winner takes the loser\'s stake less 10%, and it shows in the coin history', async () => {
  const a = await new Client().open(), b = await new Client().open();
  const coins = (c: Client) => (c.last('user') ?? c.last('welcome'))!.user.coins;
  const startA = coins(a), startB = coins(b);
  // a stake you can't cover is refused
  a.send({ t: 'quick', mode: 'ffa2', stake: 1_000_000 });
  await a.until(() => a.last('err')?.code === 'not_enough_coins');
  a.send({ t: 'create', mode: 'ffa2', target: 51, stake: 20_000 });
  await a.until(() => a.view?.stake === 20_000 && !!a.view.code);
  b.send({ t: 'join', code: a.view!.code! });
  await a.until(() => a.view?.seats.filter(Boolean).length === 2);
  a.autoplay = b.autoplay = true;
  a.send({ t: 'start' });
  await a.until(() => a.view?.phase === 'play');
  assert.equal(coins(a), startA - 20_000, 'the stake is taken when the match starts');
  await a.until(() => !!a.last('payout') && !!b.last('payout'), 120_000);
  const pa = a.last('payout')!, pb = b.last('payout')!;
  const [w, l] = pa.kind === 'win' ? [pa, pb] : [pb, pa];
  assert.deepEqual([w.kind, w.delta, w.fee], ['win', 18_000, 2_000]);
  assert.deepEqual([l.kind, l.delta], ['loss', -20_000]);
  await a.until(() => coins(a) === startA + pa.delta); await b.until(() => coins(b) === startB + pb.delta);
  a.send({ t: 'coins' });
  await a.until(() => !!a.last('coins'));
  const row = a.last('coins')!.rows[0];
  assert.equal(row.kind, pa.kind); assert.equal(row.delta, pa.delta); assert.equal(row.mode, 'ffa2'); assert.equal(row.balance, coins(a));
  a.close(); b.close();
});

test('stakes: walking out of a match loses the stake', async () => {
  const p = await new Client().open();
  const start = p.last('welcome')!.user.coins;
  p.send({ t: 'quick', mode: 'ffa2', stake: 50_000 });
  await p.until(() => p.view?.phase === 'play' && p.view.stake === 50_000);
  p.send({ t: 'leave' });
  await p.until(() => p.last('payout')?.kind === 'left');
  assert.equal(p.last('payout')!.delta, -50_000);
  await p.until(() => p.last('user')?.user.coins === start - 50_000);
  p.close();
});

test('phone numbers: Egyptian mobiles with or without +20, Arabic digits too', () => {
  assert.equal(normalizePhone('01012345678'), '+201012345678');
  assert.equal(normalizePhone('+20 115 123 4567'), '+201151234567');
  assert.equal(normalizePhone('٠١٢٢٣٤٥٦٧٨٩'), '+201223456789');
  assert.equal(normalizePhone('00966501234567'), '+966501234567');
  assert.equal(normalizePhone('0131234567'), null, 'not an Egyptian mobile');
  assert.equal(normalizePhone('hello'), null);
});

test('sign in with a mobile number: the guest keeps their coins', async () => {
  const a = await new Client().open();
  const coins = a.last('welcome')!.user.coins;
  assert.deepEqual(a.last('welcome')!.login, { google: false, apple: false, facebook: false, phone: true });
  a.send({ t: 'otp', phone: '01012345678' });
  await a.until(() => a.last('otp')?.phone === '+201012345678');
  a.send({ t: 'otpCheck', phone: '01012345678', code: app.phones.lastCode.get('+201012345678') === '000000' ? '111111' : '000000' });
  await a.until(() => a.last('err')?.code === 'bad_code');
  a.send({ t: 'otpCheck', phone: '01012345678', code: app.phones.lastCode.get('+201012345678')! });
  await a.until(() => !!a.last('signedIn'));
  assert.deepEqual(a.last('signedIn'), { t: 'signedIn', via: 'phone', fresh: true });
  await a.until(() => a.last('user')?.user.phone === '+2010•••••678');
  assert.equal(a.last('user')!.user.coins, coins);
  // asking for another code straight away is refused (one a minute per number)
  a.send({ t: 'otp', phone: '+201012345678' });
  await a.until(() => a.last('err')?.code === 'slow_down');
  a.close();
});

test('sign in with Google: a ticket opens the account linked to that Google id', async () => {
  const a = await new Client().open();
  a.send({ t: 'ticket', ticket: app.google.testTicket({ sub: 'g-123', email: 'amr@example.com', name: 'Amr' }) });
  await a.until(() => a.last('signedIn')?.via === 'google');
  await a.until(() => a.last('user')?.user.google === 'amr@example.com');
  assert.equal(a.last('user')!.user.name, 'Amr', 'a PlayerNNNN guest name becomes the Google first name');
  const id = a.uid;
  // a used ticket doesn't work twice
  const t = app.google.testTicket({ sub: 'g-123', email: 'amr@example.com', name: 'Amr' });
  const b = await new Client().open();
  b.send({ t: 'ticket', ticket: t });
  await b.until(() => b.last('signedIn')?.fresh === false);
  await b.until(() => b.msgs.filter(m => m.t === 'welcome').length === 2);
  assert.equal(b.last('welcome')!.user.id, id, 'the second device opened the same account');
  b.send({ t: 'ticket', ticket: t });
  await b.until(() => b.last('err')?.code === 'ticket_expired');
  a.close(); b.close();
});

test('rewarded ads: 5K per watched ad, one reward per ticket, ten a day', async () => {
  const a = await new Client().open();
  const start = a.last('welcome')!.user.coins;
  assert.equal(a.last('welcome')!.user.adsLeft, 10);
  a.send({ t: 'adStart' });
  await a.until(() => !!a.last('adTicket'));
  const { ticket, ssv } = a.last('adTicket')!;
  assert.equal(ssv, false);
  a.send({ t: 'adWatched', ticket });
  await a.until(() => a.last('adReward')?.coins === 2_000);
  await a.until(() => a.last('user')?.user.coins === start + 2_000 && a.last('user')!.user.adsLeft === 9);
  // the same ticket doesn't pay twice
  await new Promise(r => setTimeout(r, 20_100));
  a.send({ t: 'adWatched', ticket });   // (the app resends after a reconnect: ignored, no error)
  await new Promise(r => setTimeout(r, 500));
  assert.equal(a.last('user')!.user.coins, start + 2_000);
  assert.ok(!a.msgs.some(m => m.t === 'err' && m.code === 'ad_limit'));
  // the daily limit
  for (let i = 0; i < 9; i++) app.hub.rewardAd(a.uid, (app.hub as unknown as { adTickets: { issue(u: string): string } }).adTickets.issue(a.uid));
  await a.until(() => a.last('user')?.user.adsLeft === 0);
  a.send({ t: 'adStart' });
  await a.until(() => a.msgs.filter(m => m.t === 'err' && m.code === 'ad_limit').length === 1);
  a.send({ t: 'coins' });
  await a.until(() => !!a.last('coins'));
  assert.equal(a.last('coins')!.rows.filter(r => r.kind === 'ad').length, 10);
  a.close();
}, );

test('rewarded ads: AdMob\'s signed callback is checked', async () => {
  const { privateKey, publicKey } = crypto.generateKeyPairSync('ec', { namedCurve: 'P-256' });
  const msg = 'ad_network=5450213213286189855&ad_unit=1234&custom_data=tk&reward_amount=1&reward_item=coins&timestamp=1&transaction_id=x&user_id=u1';
  const sig = crypto.sign('sha256', Buffer.from(msg), privateKey).toString('base64url');
  const ok = await verifySsv(`${msg}&signature=${sig}&key_id=3335741209`, publicKey);
  assert.equal(ok?.get('user_id'), 'u1');
  assert.equal(ok?.get('custom_data'), 'tk');
  assert.equal(await verifySsv(`${msg.replace('u1', 'u2')}&signature=${sig}&key_id=3335741209`, publicKey), null, 'a changed callback is refused');
});

test('shop: the season pass is credited once per purchase (no ad removal), the no-ads plan removes ads, coins are not sold', async () => {
  const a = await new Client().open(), b = await new Client().open();
  const before = a.last('welcome')!.user.coins;
  a.send({ t: 'buy', product: 'season_pass', token: 'test:order-1' });
  await a.until(() => !!a.last('bought'));
  assert.equal(a.last('bought')!.coins, 0);
  assert.equal(app.store.seasonState(a.uid).premium, true);
  assert.equal(app.store.coinsOf(a.uid), before);
  // the app may ask again (it retries until it hears back): never credited twice
  a.msgs = [];
  a.send({ t: 'buy', product: 'season_pass', token: 'test:order-1' });
  await a.until(() => !!a.last('bought'));
  assert.equal(a.last('bought')!.coins, 0);
  // coin packs are not sold any more
  a.msgs = [];
  a.send({ t: 'buy', product: 'coins_50k', token: 'test:order-2' });
  await a.until(() => !!a.last('buyFailed'));
  assert.equal(a.last('buyFailed')!.code, 'bad_product');
  assert.equal(app.store.coinsOf(a.uid), before);
  // someone else can't claim the same purchase
  b.send({ t: 'buy', product: 'season_pass', token: 'test:order-1' });
  await b.until(() => !!b.last('buyFailed'));
  assert.equal(b.last('buyFailed')!.code, 'wrong_account');
  // the season pass doesn't remove ads any more
  assert.equal(app.store.publicUser(app.store.get(a.uid)!).adFreeUntil, 0);
  // the no-ads plan does: 30 days
  a.msgs = [];
  a.send({ t: 'buy', product: 'no_ads_monthly', token: 'test:sub-1' });
  await a.until(() => !!a.last('bought'));
  assert.ok(a.last('bought')!.adFreeUntil > Date.now() + 29 * 86_400_000);
  assert.ok(app.store.publicUser(app.store.get(a.uid)!).adFreeUntil > Date.now() + 29 * 86_400_000);
  // unknown products and unverifiable tokens are refused
  b.msgs = [];
  b.send({ t: 'buy', product: 'coins_free', token: 'test:x' });
  await b.until(() => !!b.last('buyFailed'));
  assert.equal(b.last('buyFailed')!.code, 'bad_product');
  b.msgs = [];
  b.send({ t: 'buy', product: 'season_pass', token: 'real-looking-token' });
  await b.until(() => !!b.last('buyFailed'));
  assert.equal(b.last('buyFailed')!.code, 'purchases_off');
  a.ws.close(); b.ws.close();
});

test('skin shop: buying takes the coins once and wears the skin; no coins or not owned is refused', async () => {
  const a = await new Client().open();
  assert.deepEqual(a.last('welcome')!.user.skins, []);
  app.store.addCoins(a.uid, 200_000);   // a new player's 110K isn't enough for the cheapest tiles (150K)
  const start = { coins: app.store.coinsOf(a.uid) };
  // too expensive for a new player (1M+ needed for gold tiles after buying ebony)
  a.send({ t: 'equipSkin', id: 'tiles_ebony' });
  await a.until(() => a.msgs.some(m => m.t === 'err' && m.code === 'not_owned'));
  a.send({ t: 'buySkin', id: 'tiles_ebony' });
  await a.until(() => a.msgs.some(m => m.t === 'user' && m.user.skins.includes('tiles_ebony')));
  const u = [...a.msgs].reverse().find(m => m.t === 'user') as Extract<S2C, { t: 'user' }>;
  assert.equal(u.user.coins, start.coins - 150_000);
  assert.equal(u.user.equip.tiles, 'tiles_ebony', 'a new skin is worn straight away');
  // buying again costs nothing
  a.msgs = [];
  a.send({ t: 'buySkin', id: 'tiles_ebony' });
  await a.until(() => a.msgs.some(m => m.t === 'user'));
  assert.equal((a.last('user')!).user.coins, start.coins - 150_000);
  // back to the free classic tiles
  a.send({ t: 'equipSkin', id: 'tiles_ivory' });
  await a.until(() => a.last('user')?.user.equip.tiles === 'tiles_ivory');
  a.msgs = [];
  a.send({ t: 'buySkin', id: 'tiles_gold' });   // 900K: more than this player has left
  await a.until(() => a.msgs.some(m => m.t === 'err'));
  assert.equal((a.last('err'))!.code, 'not_enough_coins');
  a.send({ t: 'buySkin', id: 'no_such_skin' });
  await a.until(() => a.msgs.some(m => m.t === 'err' && m.code === 'bad_skin'));
  a.ws.close();
});

test('friends: add by code, accept, see online, invite to a private room, remove', async () => {
  const a = await new Client().open(), b = await new Client().open();
  const codeB = a.last('welcome') && b.last('welcome')!.user.code!;
  assert.match(codeB, /^[A-Z2-9]{6}$/);
  a.send({ t: 'friendAdd', code: codeB.toLowerCase() });
  await a.until(() => a.last('friends')?.rows.some(r => r.id === b.uid && r.status === 'outgoing') ?? false);
  await b.until(() => b.last('friendNews')?.kind === 'request');
  await b.until(() => b.last('friends')?.rows.some(r => r.id === a.uid && r.status === 'incoming') ?? false);
  b.send({ t: 'friendAnswer', id: a.uid, yes: true });
  await a.until(() => a.last('friends')?.rows.some(r => r.id === b.uid && r.status === 'friend' && r.online) ?? false);
  // a opens a private room and invites b, who joins with the code
  a.send({ t: 'create', mode: 'ffa2', target: 101, stake: 5000 });
  await a.until(() => !!a.view?.code);
  a.send({ t: 'invite', id: b.uid });
  await b.until(() => !!b.last('invited'));
  const inv = b.last('invited')!;
  assert.equal(inv.from.id, a.uid); assert.equal(inv.code, a.view!.code);
  b.send({ t: 'join', code: inv.code });
  await b.until(() => b.view?.code === inv.code);
  // not friends any more: no invites
  b.send({ t: 'leave' }); a.send({ t: 'friendRemove', id: b.uid });
  await a.until(() => !(a.last('friends')?.rows.some(r => r.id === b.uid) ?? true));
  a.send({ t: 'invite', id: b.uid });
  await a.until(() => a.last('err')?.code === 'not_friends');
  a.ws.close(); b.ws.close();
});

test('friends: adding yourself or an unknown code fails, mutual requests become friends', async () => {
  const a = await new Client().open(), b = await new Client().open();
  a.send({ t: 'friendAdd', code: a.last('welcome')!.user.code! });
  await a.until(() => a.last('err')?.code === 'friend_self');
  a.send({ t: 'friendAdd', code: 'ZZZZZZ' });
  await a.until(() => a.last('err')?.code === 'friend_not_found');
  a.send({ t: 'friendAdd', code: b.last('welcome')!.user.code! });
  await b.until(() => b.last('friendNews')?.kind === 'request');
  b.send({ t: 'friendAdd', code: a.last('welcome')!.user.code! });
  await b.until(() => b.last('friends')?.rows.some(r => r.id === a.uid && r.status === 'friend') ?? false);
  a.ws.close(); b.ws.close();
});

test('Google Play Games sign-in links the player id to the account', async () => {
  app.google.testPlayGames = code => (code === 'good-code' ? { sub: 'pg-777', email: null, name: 'Samy' } : null);
  try {
    const a = await new Client().open();
    a.send({ t: 'playGames', code: 'bad' });
    await a.until(() => a.last('err')?.code === 'play_games_failed');
    a.send({ t: 'playGames', code: 'good-code' });
    await a.until(() => a.last('signedIn')?.via === 'playgames');
    await a.until(() => a.last('user')?.user.playGames === true);
    const uid = a.uid; a.ws.close();
    // on another phone, the same Play Games player opens the same account
    const c = await new Client().open();
    c.send({ t: 'playGames', code: 'good-code' });
    await c.until(() => c.msgs.filter(m => m.t === 'welcome').length === 2);
    assert.equal(c.uid, uid);
    c.ws.close();
  } finally { app.google.testPlayGames = null; }
});

test('ordering a drink: paid with coins, brought to your seat, seen by everyone at the table', async () => {
  const a = await new Client().open(), b = await new Client().open();
  const start = a.last('welcome')!.user.coins;
  a.send({ t: 'create', mode: 'ffa2', target: 51 });
  await a.until(() => !!a.view?.code);
  // not before the game starts (the lobby)
  a.send({ t: 'order', k: 'drink_tea' });
  await a.until(() => a.last('err')?.code === 'bad_order');
  b.send({ t: 'join', code: a.view!.code! });
  await b.until(() => b.view?.seats.filter(Boolean).length === 2);
  a.send({ t: 'start' });
  await a.until(() => a.view?.phase === 'play');
  const mine = a.view!.you;
  await new Promise(r => setTimeout(r, 300));
  const before = a.last('user')?.user.coins ?? start;
  a.send({ t: 'order', k: 'drink_coffee' });
  await b.until(() => b.last('served')?.k === 'drink_coffee');
  assert.equal(b.last('served')!.seat, mine);
  await b.until(() => b.view?.seats[mine]?.served === 'drink_coffee');
  await a.until(() => a.last('user')?.user.coins === before - 2_000);
  // something not on the menu is refused
  a.send({ t: 'order', k: 'diamond' });
  await a.until(() => a.last('err')?.code === 'bad_order');
  a.close(); b.close();
});
