// A player's own picture from their phone: stored and served by the server, shown instead of the Google one,
// refused when it isn't a small JPEG, and taken down by the player, by three reports or by the team.
import { test, before, after } from 'node:test';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import WebSocket from 'ws';
import { createServer } from '../server/index';
import { config } from '../server/config';

// a made-up Firebase key: push counts as set up (sending fails quietly here, there is no network)
const { privateKey } = crypto.generateKeyPairSync('rsa', { modulusLength: 2048 });
const SA = JSON.stringify({ client_email: 'test@example.iam.gserviceaccount.com', project_id: 'test', private_key: privateKey.export({ type: 'pkcs8', format: 'pem' }).toString() });

let app: ReturnType<typeof createServer>;
let port = 0;
before(async () => {
  app = createServer({ ...config, port: 0, host: '127.0.0.1', dbPath: ':memory:', staticDir: '/nonexistent', botFillMs: 60_000, msgsPer5s: 10000,
    guestsOnline: false, adminKey: 'push-admin-key', push: { ...config.push, serviceAccount: SA }, login: { ...config.login, sms: 'console' } } as typeof config);
  port = await app.listen();
});
after(async () => { await app.close(); });

async function client(token?: string) {
  const ws = new WebSocket(`ws://127.0.0.1:${port}/ws`);
  const msgs: any[] = [];
  ws.on('message', d => msgs.push(JSON.parse(d.toString())));
  await new Promise<void>((r, j) => { ws.once('open', () => r()); ws.once('error', j); });
  ws.send(JSON.stringify({ t: 'hello', v: 2, token }));
  const until = async (fn: () => boolean) => { const end = Date.now() + 8000; while (!fn()) { if (Date.now() > end) throw new Error('timed out: ' + JSON.stringify(msgs.slice(-4)).slice(0, 400)); await new Promise(r => setTimeout(r, 30)); } };
  await until(() => msgs.some(m => m.t === 'welcome'));
  const last = (t: string) => [...msgs].reverse().find(m => m.t === t);
  return { ws, msgs, until, last, send: (m: unknown) => ws.send(JSON.stringify(m)), welcome: msgs.find(m => m.t === 'welcome') };
}
async function signedIn(sub: string, name: string) {
  const c = await client();
  c.send({ t: 'ticket', ticket: app.google.testTicket({ sub, email: sub + '@example.com', name }) });
  await c.until(() => c.msgs.some(m => m.t === 'signedIn'));
  await c.until(() => c.last('user')?.user.name === name);
  return c;
}


// a tiny real JPEG (SOI ... EOI) padded to look like a photo
const JPEG = Buffer.concat([Buffer.from([0xff, 0xd8, 0xff, 0xe0]), Buffer.alloc(2000, 7), Buffer.from([0xff, 0xd9])]);

test('a player puts up their own picture: served at /photo/<id>.jpg, it stays after a Google sign-in, and they can take it down', async () => {
  const a = await signedIn('g-photo', 'Nour');
  const id = a.welcome.user.id;
  a.send({ t: 'photo', jpeg: JPEG.toString('base64') });
  await a.until(() => /\/photo\/[0-9a-f]{20}\.jpg$/.test(a.last('user')?.user.photo ?? ''));
  const url: string = a.last('user').user.photo;
  const res = await fetch(`http://127.0.0.1:${port}` + url.slice(url.indexOf('/photo/')));
  assert.equal(res.status, 200);
  assert.equal(res.headers.get('content-type'), 'image/jpeg');
  assert.deepEqual(Buffer.from(await res.arrayBuffer()), JPEG);
  // the Google picture doesn't replace it
  app.store.setPhoto(id, 'https://lh3.googleusercontent.com/someone=s96-c');
  assert.equal(app.store.get(id)!.photo, url);
  // a new one replaces the old (the old address stops working)
  a.send({ t: 'photo', jpeg: Buffer.concat([JPEG, Buffer.from([1])]).toString('base64') });
  await a.until(() => a.last('user')?.user.photo !== url);
  assert.equal((await fetch(`http://127.0.0.1:${port}` + url.slice(url.indexOf('/photo/')))).status, 404);
  // and back to the character
  a.send({ t: 'photo', remove: true });
  await a.until(() => a.last('user')?.user.photo == null);
  a.ws.close();
});

test('anything that is not a small JPEG is refused', async () => {
  const a = await signedIn('g-photo-bad', 'Rami');
  a.send({ t: 'photo', jpeg: Buffer.from('<svg onload=alert(1)>').toString('base64') });
  await a.until(() => a.msgs.some(m => m.t === 'err' && m.code === 'bad_photo'));
  a.send({ t: 'photo', jpeg: Buffer.alloc(33_500, 0xff).toString('base64') });   // too big (bigger still: the connection itself refuses it)
  await a.until(() => a.msgs.filter(m => m.t === 'err' && m.code === 'bad_photo').length === 2);
  assert.equal(app.store.hasOwnPhoto(a.welcome.user.id), false);
  a.ws.close();
});

test('three players reporting someone takes their own picture down (and mutes their chat)', async () => {
  const bad = await signedIn('g-photo-rep', 'Bad');
  bad.send({ t: 'photo', jpeg: JPEG.toString('base64') });
  await bad.until(() => !!bad.last('user')?.user.photo);
  const pid = bad.last('user').user.pid;
  for (const n of ['r1', 'r2', 'r3']) {
    const r = await signedIn('g-photo-' + n, n);
    r.send({ t: 'report', pid, reason: 'picture' });
    await new Promise(res => setTimeout(res, 80));
    r.ws.close();
  }
  await bad.until(() => bad.last('user')?.user.photo == null);
  assert.equal(app.store.hasOwnPhoto(bad.welcome.user.id), false);
  bad.ws.close();
});
