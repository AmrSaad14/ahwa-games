import { deletePage, prizeRulesPage, privacyPage, termsPage } from './legal';
import http from 'node:http';
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { WebSocketServer, WebSocket } from 'ws';
import { config } from './config';
import { Store } from './db';
import { Limiter, Tokens } from './auth';
import { Hub } from './hub';
import { GoogleSignIn, PhoneCodes, backToAppPage } from './login';
import { AppleSignIn } from './apple';
import { FacebookSignIn } from './facebook';
import { verifySsv, verifyUnityS2S } from './ads';
import { GitHubBackup } from './backup';
import { PlayBilling, StoreBilling } from './billing';
import { AppStoreBilling } from './appstore';
import { Push } from './push';
import { supportPage, invitePage, referPage } from './admin';
import { Settings } from './settings';
import { adminApi } from './adminapi';
import { dashboardPage } from './dashboard';
import { supportDesk } from './support';
import { api } from './api';
import type { S2C } from '../shared/protocol';

const MIME: Record<string, string> = {
  '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.css': 'text/css; charset=utf-8',
  '.json': 'application/json', '.webmanifest': 'application/manifest+json', '.svg': 'image/svg+xml', '.png': 'image/png', '.mp3': 'audio/mpeg', '.m4a': 'audio/mp4', '.ogg': 'audio/ogg', '.wav': 'audio/wav',
  '.ico': 'image/x-icon', '.woff2': 'font/woff2', '.txt': 'text/plain; charset=utf-8', '.map': 'application/json',
};

export function createServer(opts = config) {
  const store = new Store(opts.dbPath);
  const tokens = new Tokens(store.secret(opts.secret));
  const phones = new PhoneCodes(opts.login), google = new GoogleSignIn(opts.login);
  const l = opts.login as typeof opts.login & { appleServiceId?: string; appleTeamId?: string; appleKeyId?: string; applePrivateKey?: string };
  const apple = new AppleSignIn({ serviceId: l.appleServiceId ?? '', teamId: l.appleTeamId ?? '', keyId: l.appleKeyId ?? '', privateKey: l.applePrivateKey ?? '', publicUrl: l.publicUrl, appScheme: l.appScheme, bundleId: (opts.billing as { iosBundleId?: string }).iosBundleId });
  const lf = opts.login as typeof opts.login & { facebookAppId?: string; facebookAppSecret?: string };
  const facebook = new FacebookSignIn({ appId: lf.facebookAppId ?? '', appSecret: lf.facebookAppSecret ?? '', publicUrl: lf.publicUrl, appScheme: lf.appScheme });
  const ob = opts.billing as typeof opts.billing & { iosBundleId?: string; appleSandbox?: boolean };
  const billing = new StoreBilling(new PlayBilling(opts.billing), new AppStoreBilling({ bundleId: ob.iosBundleId ?? 'com.ahwa.boardbattles', sandbox: ob.appleSandbox ?? true, testMode: opts.billing.testMode }));
  const desk = supportDesk(store, opts.support);
  // the live settings the dashboard changes (cash-out, tournament, season pass, economy, maintenance, notice)
  const settings = new Settings(store, { botFillSeconds: Math.round(opts.botFillMs / 1000), turnSeconds: Math.round(opts.turnMs / 1000), dominoTurnSeconds: Math.round(opts.dominoTurnMs / 1000) });
  const hub = new Hub(store, tokens, { phones, google, apple, facebook, billing, support: m => desk.file(m), settings,
    push: (uids, ar, en) => { for (const u of uids) push.toUser(u, ar, en).catch(() => {}); }, pushOn: () => push.enabled,
    // a monthly winner gave their Vodafone Cash number: tell the team (support inbox and e-mail)
    onPrize: (id, egp) => { desk.file({ uid: null, name: 'Monthly prize', contact: '', text: `Prize #${id}: ${egp} EGP to pay by Vodafone Cash. Open the dashboard → Prizes.`, app: 'prizes' }); },
    onWeeklyPrize: (uid, rank, coins) => { push.toUser(uid, ['مبروك! 🏆', `جيت المركز ${rank} الأسبوع ده وكسبت ${coins.toLocaleString('en')} كوين`], ['Congratulations! 🏆', `You finished #${rank} this week and won ${coins.toLocaleString('en')} coins`]).catch(() => {}); }, defaultCountry: opts.login.defaultCountry, adsSsv: opts.adsSsv, turnMs: opts.turnMs, dominoTurnMs: opts.dominoTurnMs, botFillMs: opts.botFillMs, nextRoundMs: opts.nextRoundMs, botDelay: opts.botDelay, lobbyAfterMatchMs: opts.lobbyAfterMatchMs, msgsPer5s: (opts as { msgsPer5s?: number }).msgsPer5s, graceMs: (opts as { graceMs?: number }).graceMs,
    stunUrls: opts.stunUrls, turnUrls: opts.turnUrls, turnSecret: opts.turnSecret, autoMoveMs: opts.autoMoveMs, chessClockMs: opts.chessClockMs,
    guestsOnline: (opts as { guestsOnline?: boolean }).guestsOnline ?? true, publicUrl: opts.login.publicUrl });
  const push = new Push(store, opts.push);
  if (settings.saved) hub.setTiming(settings.value.play.botFillSeconds * 1000, settings.value.play.turnSeconds * 1000, settings.value.play.dominoTurnSeconds * 1000);
  settings.onChange((now, before) => {
    hub.setTiming(now.play.botFillSeconds * 1000, now.play.turnSeconds * 1000, now.play.dominoTurnSeconds * 1000);
    const t = now.tourney, b = before.tourney;
    if (t.weekday !== b.weekday || t.hour !== b.hour || t.game !== b.game || t.enabled !== b.enabled) hub.tourney.reschedule();
    // the app's part of the settings (ads between games, games off, stakes, the wheel): to everyone online at once
    if (JSON.stringify([now.ads, now.games, now.economy.stakes, now.economy.wheelCoins]) !== JSON.stringify([before.ads, before.games, before.economy.stakes, before.economy.wheelCoins])) hub.configChanged();
  });
  const admin = adminApi({ store, hub, settings, adminKey: opts.adminKey, secret: store.secret(opts.secret), ip: req => clientIp(req), pushOn: () => push.enabled,
    push: (uids, ar, en) => { for (const u of uids) push.toUser(u, ar, en).catch(() => {}); }, pushNow: (uids, ar, en) => push.deliver(uids, ar, en) });
  const pushTimer = setInterval(() => { push.tick().catch(e => console.error('[push]', (e as Error).message)); }, 60_000);
  const staticRoot = path.resolve(opts.staticDir);
  const perIp = new Map<string, number>();
  const supportLimiter = new Limiter(10, 60 * 60_000);
  let restApi: ReturnType<typeof api> | null = null;

  const clientIp = (req: http.IncomingMessage) => {
    const fwd = opts.trustProxy ? String(req.headers['x-forwarded-for'] || '').split(',')[0].trim() : '';
    return fwd || req.socket.remoteAddress || 'unknown';
  };

  const server = http.createServer((req, res) => {
    const url = new URL(req.url || '/', 'http://x');
    res.setHeader('X-Content-Type-Options', 'nosniff');
    res.setHeader('Referrer-Policy', 'no-referrer');
    // the HTTP API: /api/v1/… and its docs at /api/docs (server/api.ts)
    // the dashboard: its page at /admin, its API at /api/admin/… (server/adminapi.ts)
    if (admin(req, res, url)) return;
    if (url.pathname === '/admin' || url.pathname === '/admin/') {
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store', 'X-Robots-Tag': 'noindex', 'X-Frame-Options': 'DENY' });
      return res.end(dashboardPage());
    }
    restApi ??= api({ store, tokens, hub, support: m => desk.file(m), ip: clientIp });
    if (restApi(req, res, url)) return;
    // players' own pictures (small JPEGs kept in the database)
    const ph = /^\/photo\/([0-9a-f]{20})\.jpg$/.exec(url.pathname);
    if (ph) {
      const data = store.photoData(ph[1]);
      if (!data) { res.writeHead(404); return res.end(); }
      res.writeHead(200, { 'Content-Type': 'image/jpeg', 'Content-Length': data.length, 'Cache-Control': 'public, max-age=31536000, immutable', 'X-Content-Type-Options': 'nosniff' });
      return res.end(data);
    }
    if (url.pathname === '/healthz') {
      res.writeHead(200, { 'Content-Type': 'application/json' });
      return res.end(JSON.stringify({ ok: true, ...hub.stats() }));
    }
    // app-ads.txt: AdMob checks it on the website given in the Play listing before serving real ads
    if (url.pathname === '/app-ads.txt') {
      res.writeHead(200, { 'Content-Type': 'text/plain; charset=utf-8', 'Cache-Control': 'max-age=3600' });
      return res.end(`google.com, ${process.env.ADMOB_PUBLISHER_ID || 'pub-3492998296780013'}, DIRECT, f08c47fec0942fa0\n`);
    }
    // the privacy policy, the terms and the delete-account page (Google Play links to them)
    const legal = url.pathname === '/privacy' ? privacyPage : url.pathname === '/terms' ? termsPage : url.pathname === '/prize-rules' ? prizeRulesPage : url.pathname === '/delete-account' ? deletePage : null;
    if (legal) {
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'max-age=300' });
      return res.end(legal(settings.value.prizes));
    }
    if (url.pathname === '/api/leaderboard') {
      res.writeHead(200, { 'Content-Type': 'application/json', 'Access-Control-Allow-Origin': '*', 'Cache-Control': 'max-age=30' });
      const g = url.searchParams.get('game');
      return res.end(JSON.stringify(store.leaderboard(null, (['domino', 'tawla', 'chess', 'ludo', 'estimation'] as const).find(x => x === g) ?? 'domino', 50)));
    }
    if (url.pathname === '/api/admin/reports') {
      const key = url.searchParams.get('key') || '';
      const ok = !!opts.adminKey && key.length === opts.adminKey.length && crypto.timingSafeEqual(Buffer.from(key), Buffer.from(opts.adminKey));
      res.writeHead(ok ? 200 : 403, { 'Content-Type': 'application/json', 'Cache-Control': 'no-store' });
      return res.end(JSON.stringify(ok ? { reports: store.reports(200) } : { error: 'forbidden' }));
    }
    const isAdmin = (key: string) => !!opts.adminKey && key.length === opts.adminKey.length && crypto.timingSafeEqual(Buffer.from(key), Buffer.from(opts.adminKey));
    // the reminders: a free cron service can call this to wake a sleeping server (see server/push.ts)
    if (url.pathname === '/api/cron/push') {
      if (!isAdmin(url.searchParams.get('key') || '')) { res.writeHead(403); return res.end(); }
      const force = url.searchParams.get('now') === '1';
      push.tick(new Date(), force)
        .then(r => { res.writeHead(200, { 'Content-Type': 'application/json', 'Cache-Control': 'no-store' }); res.end(JSON.stringify({ enabled: push.enabled, ...r })); })
        .catch(e => { res.writeHead(500, { 'Content-Type': 'text/plain' }); res.end((e as Error).message); });
      return;
    }
    // the weekly tournament: see it, or start it now for a test (/admin/tourney?key=…&start=1)
    if (url.pathname === '/admin/tourney') {
      if (!isAdmin(url.searchParams.get('key') || '')) { res.writeHead(403); return res.end(); }
      if (url.searchParams.get('start') === '1') hub.tourney.startNow();
      res.writeHead(200, { 'Content-Type': 'application/json', 'Cache-Control': 'no-store' });
      return res.end(JSON.stringify(hub.tourney.view(null), null, 1));
    }
    // invite links with a friend code: a new player who installs from it is credited to the friend who shared it
    const ref = url.pathname.match(/^\/i\/([A-Za-z0-9]{4,8})$/);
    if (ref) {
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' });
      return res.end(referPage(ref[1].toUpperCase(), opts.login.appScheme, opts.billing.packageName, process.env.IOS_APP_ID || ''));
    }
    // "Play with me" links: open the app straight into a friend's room (or get it from Google Play)
    const join = url.pathname.match(/^\/join\/([A-Za-z0-9]{4,8})$/);
    if (join) {
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' });
      return res.end(invitePage(join[1].toUpperCase(), opts.login.appScheme, opts.billing.packageName, process.env.IOS_APP_ID || ''));
    }
    // support: the web app (and anything else) can send a message here too; the team reads them at /admin/support
    if (url.pathname === '/api/support' && req.method === 'POST') {
      const ip = clientIp(req);
      if (!supportLimiter.allow(ip)) { res.writeHead(429); return res.end(); }
      let raw = '';
      req.on('data', c => { raw += c; if (raw.length > 16_384) req.destroy(); });
      req.on('end', () => {
        let j: { text?: unknown; contact?: unknown; name?: unknown; app?: unknown } = {};
        try { j = JSON.parse(raw || '{}'); } catch { /* not JSON */ }
        const text = String(j.text ?? '').trim().slice(0, 4000);
        res.setHeader('Access-Control-Allow-Origin', '*');
        if (text.length < 3) { res.writeHead(400, { 'Content-Type': 'application/json' }); return res.end('{"error":"empty"}'); }
        const id = desk.file({ uid: null, name: String(j.name ?? '').slice(0, 60), contact: String(j.contact ?? '').slice(0, 200), text, app: String(j.app ?? 'web').slice(0, 80) });
        res.writeHead(200, { 'Content-Type': 'application/json' }); res.end(JSON.stringify({ ok: true, id }));
      });
      return;
    }
    if (url.pathname === '/admin/support') {
      const key = url.searchParams.get('key') || '';
      if (!isAdmin(key)) { res.writeHead(403, { 'Content-Type': 'text/plain' }); return res.end('forbidden'); }
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store', 'X-Robots-Tag': 'noindex' });
      return res.end(supportPage(store.supportAll(300), desk.mailOn, opts.support.to));
    }
    // cash-out requests are in the dashboard now
    if (url.pathname === '/admin/cashouts' || url.pathname === '/admin/prizes') { res.writeHead(302, { Location: '/admin#prizes' }); return res.end(); }
    // AdMob server-side verification: Google calls this after a player watched a rewarded ad
    if (url.pathname === '/ads/unity') {
      // Unity Ads' server-to-server callback: "1" means rewarded; anything else and Unity tries again later
      const v = verifyUnityS2S(url.searchParams, config.unityAdsSecret);
      console.log(`[ads] Unity callback: ${!config.unityAdsSecret ? 'no UNITY_ADS_SECRET set yet' : v ? 'signature ok' : 'bad signature'}`);
      if (!v) { res.writeHead(403, { 'Content-Type': 'text/plain' }); return res.end('bad signature'); }
      const ok = hub.rewardAd(v.uid, v.ticket);
      res.writeHead(ok ? 200 : 400, { 'Content-Type': 'text/plain' });
      return res.end(ok ? '1' : 'Duplicate order');
    }
    if (url.pathname === '/ads/ssv') {
      const raw = (req.url || '').split('?')[1] || '';
      verifySsv(raw).then(q => {
        if (!q) { res.writeHead(403); return res.end(); }
        const uid = q.get('user_id'), ticket = q.get('custom_data');
        if (uid && ticket) hub.rewardAd(uid, ticket);
        res.writeHead(200); res.end('ok');   // AdMob retries anything but 200, including its own "verify URL" test
      });
      return;
    }
    // Google sign-in: send the player to Google, then back to the game with a one-time ticket
    if (url.pathname === '/auth/google/start') {
      if (!google.enabled) { res.writeHead(404, { 'Content-Type': 'text/plain' }); return res.end('Google sign-in is not set up on this server.'); }
      res.writeHead(302, { Location: google.startUrl(url.searchParams.get('to') === 'app' ? 'app' : 'web'), 'Cache-Control': 'no-store' });
      return res.end();
    }
    if (url.pathname === '/auth/google/callback') {
      const code = url.searchParams.get('code'), state = url.searchParams.get('state') || '';
      const page = (link: string, ok: boolean) => { res.writeHead(ok ? 200 : 400, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' }); res.end(backToAppPage(link, opts.login.appName, ok)); };
      if (!code) return page('', false);
      google.callback(code, state)
        .then(({ to, ticket }) => {
          if (to === 'web') { res.writeHead(302, { Location: google.webLink(ticket), 'Cache-Control': 'no-store' }); return res.end(); }
          page(google.appLink(ticket), true);
        })
        .catch(e => { console.error('[google]', (e as Error).message); page('', false); });
      return;
    }
    // Facebook login: the same round trip as Google
    if (url.pathname === '/auth/facebook/start') {
      if (!facebook.enabled) { res.writeHead(404, { 'Content-Type': 'text/plain' }); return res.end('Facebook login is not set up on this server.'); }
      res.writeHead(302, { Location: facebook.startUrl(url.searchParams.get('to') === 'app' ? 'app' : 'web'), 'Cache-Control': 'no-store' });
      return res.end();
    }
    if (url.pathname === '/auth/facebook/callback') {
      const code = url.searchParams.get('code'), state = url.searchParams.get('state') || '';
      const page = (link: string, ok: boolean) => { res.writeHead(ok ? 200 : 400, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' }); res.end(backToAppPage(link, opts.login.appName, ok)); };
      if (!code) return page('', false);   // the player said no (error=access_denied)
      facebook.callback(code, state)
        .then(({ to, ticket }) => {
          if (to === 'web') { res.writeHead(302, { Location: facebook.webLink(ticket), 'Cache-Control': 'no-store' }); return res.end(); }
          page(facebook.appLink(ticket), true);
        })
        .catch(e => { console.error('[facebook]', (e as Error).message); page('', false); });
      return;
    }
    // Sign in with Apple: the same round trip; Apple comes back with a form POST
    if (url.pathname === '/auth/apple/start') {
      if (!apple.enabled) { res.writeHead(404, { 'Content-Type': 'text/plain' }); return res.end('Sign in with Apple is not set up on this server.'); }
      res.writeHead(302, { Location: apple.startUrl(url.searchParams.get('to') === 'app' ? 'app' : 'web'), 'Cache-Control': 'no-store' });
      return res.end();
    }
    if (url.pathname === '/auth/apple/callback' && req.method === 'POST') {
      let raw = '';
      req.on('data', c => { raw += c; if (raw.length > 16_384) req.destroy(); });
      req.on('end', () => {
        const f = new URLSearchParams(raw);
        const page = (link: string, ok: boolean) => { res.writeHead(ok ? 200 : 400, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' }); res.end(backToAppPage(link, opts.login.appName, ok)); };
        const code = f.get('code');
        if (!code) return page('', false);
        apple.callback(code, f.get('state') || '', f.get('user') || '')
          .then(({ to, ticket }) => {
            if (to === 'web') { res.writeHead(302, { Location: apple.webLink(ticket), 'Cache-Control': 'no-store' }); return res.end(); }
            page(apple.appLink(ticket), true);
          })
          .catch(e => { console.error('[apple]', (e as Error).message); page('', false); });
      });
      return;
    }
    if (req.method !== 'GET' && req.method !== 'HEAD') { res.writeHead(405); return res.end(); }
    // static client
    let file = path.normalize(path.join(staticRoot, decodeURIComponent(url.pathname)));
    if (!file.startsWith(staticRoot)) { res.writeHead(403); return res.end(); }
    if (!fs.existsSync(file) || fs.statSync(file).isDirectory()) file = path.join(staticRoot, 'index.html');
    if (!fs.existsSync(file)) {
      res.writeHead(200, { 'Content-Type': 'text/plain; charset=utf-8' });
      return res.end('Domino server is running. Build the client (npm run build) to serve the game here.');
    }
    const ext = path.extname(file);
    const immutable = url.pathname.startsWith('/assets/');
    res.writeHead(200, {
      'Content-Type': MIME[ext] || 'application/octet-stream',
      'Cache-Control': immutable ? 'public, max-age=31536000, immutable' : 'no-cache',
    });
    if (req.method === 'HEAD') return res.end();
    fs.createReadStream(file).pipe(res);
  });

  const wss = new WebSocketServer({ noServer: true, maxPayload: 48 * 1024 });
  server.on('upgrade', (req, socket, head) => {
    const url = new URL(req.url || '/', 'http://x');
    if (url.pathname !== '/ws') return socket.destroy();
    const ip = clientIp(req);
    if ((perIp.get(ip) || 0) >= opts.maxConnectionsPerIp) return socket.destroy();
    wss.handleUpgrade(req, socket, head, ws => wss.emit('connection', ws, req, ip));
  });

  wss.on('connection', (ws: WebSocket & { alive?: boolean }, _req: http.IncomingMessage, ip: string) => {
    perIp.set(ip, (perIp.get(ip) || 0) + 1);
    ws.alive = true;
    const session = hub.connect({
      ip,
      send: (m: S2C) => { if (ws.readyState === WebSocket.OPEN) ws.send(JSON.stringify(m)); },
      close: (code, reason) => ws.close(code, reason),
    });
    ws.on('pong', () => { ws.alive = true; });
    ws.on('message', (data: Buffer, isBinary: boolean) => { if (!isBinary) hub.handle(session, data.toString()); });
    ws.on('close', () => {
      hub.disconnect(session);
      const n = (perIp.get(ip) || 1) - 1; if (n <= 0) perIp.delete(ip); else perIp.set(ip, n);
    });
    ws.on('error', () => ws.terminate());
  });

  const heartbeat = setInterval(() => {
    wss.clients.forEach((ws: WebSocket & { alive?: boolean }) => {
      if (!ws.alive) return ws.terminate();
      ws.alive = false; ws.ping();
    });
  }, 25_000);

  return {
    server, hub, store, phones, google, apple, facebook,
    listen: () => new Promise<number>(r => server.listen(opts.port, opts.host, () => r((server.address() as { port: number }).port))),
    /** Stop the game (stakes in play are refunded); `last` runs just before the database closes (final backup). */
    close: async (last?: () => Promise<void>) => {
      clearInterval(heartbeat); clearInterval(pushTimer); hub.stop();
      wss.clients.forEach(c => c.terminate());
      await new Promise(r => server.close(r));
      if (last) await last().catch(e => console.error('[backup]', (e as Error).message));
      store.close();
    },
  };
}

async function main() {
  const b = config.backup;
  const backup = b.repo && b.token ? new GitHubBackup(b.repo, b.token, b.api ? { api: b.api, uploads: b.api } : {}) : null;
  // a fresh disk (free hosts after a restart): bring the players back first. If GitHub can't be reached, play
  // on but never upload, so an empty database can't replace the real one.
  let canSave = !!backup;
  if (backup && !fs.existsSync(config.dbPath)) {
    let ok = false;
    for (let i = 0; i < 4 && !ok; i++) {
      try { await backup.restore(config.dbPath); ok = true; }
      catch (e) { console.error('[backup] restore failed:', (e as Error).message); await new Promise(r => setTimeout(r, 3000 * (i + 1))); }
    }
    if (!ok) { canSave = false; console.error('[backup] could not restore: running WITHOUT backups this time'); }
  }
  const app = createServer();
  await app.listen();
  console.log(`Board Battles server listening on http://${config.host}:${config.port}${backup ? (canSave ? ' (backups on)' : ' (backups OFF)') : ''}`);

  let savedAt = -1, saving: Promise<void> | null = null;
  const save = async (force = false) => {
    if (!backup || !canSave) return;
    const n = app.store.changes();
    if (!force && n === savedAt) return;
    const tmp = config.dbPath + '.snapshot';
    app.store.snapshot(tmp);
    await backup.save(tmp);
    fs.rmSync(tmp, { force: true });
    savedAt = n;
  };
  const tick = () => { if (!saving) saving = save().catch(e => console.error('[backup] save failed:', (e as Error).message)).finally(() => { saving = null; }); };
  if (backup && canSave) setInterval(tick, Math.max(1, b.minutes) * 60_000);

  let stopping = false;
  const shutdown = () => {
    if (stopping) return; stopping = true;
    console.log('Shutting down…');
    setTimeout(() => process.exit(1), backup ? 25_000 : 5000);
    app.close(async () => { await saving; if (app.store.changes() !== savedAt) await save(true); }).then(() => process.exit(0));
  };
  process.on('SIGTERM', shutdown); process.on('SIGINT', shutdown);
}

if (require.main === module) main();
