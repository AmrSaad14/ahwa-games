// iPhone notifications through Apple's push service, answered by a stand-in HTTP/2 server.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import http2 from 'node:http2';
import { Push } from '../server/push';

test('apns: an iPhone token gets a signed HTTP/2 push; a removed app\'s token is forgotten', async () => {
  const { privateKey, publicKey } = crypto.generateKeyPairSync('ec', { namedCurve: 'prime256v1' });
  const seen: { path: string; topic: string; body: { aps: { alert: { title: string } } } }[] = [];
  const server = http2.createServer();
  server.on('stream', (s, h) => {
    let body = '';
    s.on('data', c => { body += c; });
    s.on('end', () => {
      const [head, claims, sig] = String(h.authorization).replace('bearer ', '').split('.');
      assert.ok(crypto.verify('sha256', Buffer.from(`${head}.${claims}`), { key: publicKey, dsaEncoding: 'ieee-p1363' }, Buffer.from(sig, 'base64url')));
      assert.equal(JSON.parse(Buffer.from(head, 'base64url').toString()).kid, 'KEY123');
      assert.equal(JSON.parse(Buffer.from(claims, 'base64url').toString()).iss, 'TEAM123');
      seen.push({ path: String(h[':path']), topic: String(h['apns-topic']), body: JSON.parse(body) });
      const gone = String(h[':path']).endsWith('dead');
      s.respond({ ':status': gone ? 410 : 200 });
      s.end(gone ? '{"reason":"Unregistered"}' : '');
    });
  });
  await new Promise<void>(r => server.listen(0, '127.0.0.1', r));
  const port = (server.address() as { port: number }).port;
  const dropped: string[] = [];
  const store = { dropPushToken: (t: string) => dropped.push(t) } as unknown as ConstructorParameters<typeof Push>[0];
  const push = new Push(store, { serviceAccount: '', times: '', tz: 'Africa/Cairo',
    apns: { key: privateKey.export({ type: 'pkcs8', format: 'pem' }).toString(), keyId: 'KEY123', teamId: 'TEAM123', topic: 'com.ahwa.boardbattles', host: `http://127.0.0.1:${port}` } });
  assert.ok(push.enabled && push.apnsOn);
  assert.equal(await push.send('apns:abc123', 'Hi', 'There'), true);
  assert.equal(await push.send('apns:dead', 'Hi', 'There'), false);
  assert.equal(await push.send('android-fcm-token', 'Hi', 'There'), false, 'no Firebase key: Android tokens are skipped');
  assert.deepEqual(seen.map(s => s.path), ['/3/device/abc123', '/3/device/dead']);
  assert.equal(seen[0].topic, 'com.ahwa.boardbattles');
  assert.equal(seen[0].body.aps.alert.title, 'Hi');
  assert.deepEqual(dropped, ['apns:dead']);
  push.close();
  await new Promise(r => server.close(r));
});
