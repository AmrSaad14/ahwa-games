// Facebook login's round trip (server/facebook.ts), against a stand-in for graph.facebook.com.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import http from 'node:http';
import crypto from 'node:crypto';
import type { AddressInfo } from 'node:net';
import { FacebookSignIn } from '../server/facebook';

const JPEG = Buffer.concat([Buffer.from([0xff, 0xd8, 0xff, 0xe0]), Buffer.alloc(800, 7)]);

test('Facebook login: the start link, the code trade with our secret, and a one-time ticket', async () => {
  const seen: string[] = [];
  const graph = http.createServer((req, res) => {
    const u = new URL(req.url!, 'http://x');
    seen.push(u.pathname);
    if (u.pathname === '/v21.0/oauth/access_token') {
      assert.equal(u.searchParams.get('client_secret'), 'shh');
      assert.equal(u.searchParams.get('redirect_uri'), 'https://games.test/bb/auth/facebook/callback');
      if (u.searchParams.get('code') !== 'good') { res.writeHead(400); return res.end(JSON.stringify({ error: { message: 'bad code' } })); }
      return res.end(JSON.stringify({ access_token: 'tok' }));
    }
    if (u.pathname === '/v21.0/me') {
      assert.equal(u.searchParams.get('fields'), 'id,first_name,picture.width(256).height(256){url,is_silhouette}');
      assert.equal(u.searchParams.get('appsecret_proof'), crypto.createHmac('sha256', 'shh').update('tok').digest('hex'));
      const pic = u.searchParams.get('access_token') === 'tok' ? 'http://' + req.headers.host + '/pic.jpg' : 'https://evil.example/x.jpg';
      return res.end(JSON.stringify({ id: '10224466881', first_name: 'Mona', picture: { data: { url: pic, is_silhouette: false } } }));
    }
    if (u.pathname === '/pic.jpg') { res.writeHead(200, { 'content-type': 'image/jpeg' }); return res.end(JPEG);
    }
    res.writeHead(404); res.end('{}');
  });
  await new Promise<void>(r => graph.listen(0, '127.0.0.1', r));
  const api = 'http://127.0.0.1:' + (graph.address() as AddressInfo).port;
  const picHost = '127.0.0.1:' + (graph.address() as AddressInfo).port;
  try {
    assert.equal(new FacebookSignIn({ appId: '1', appSecret: '', publicUrl: 'https://x', appScheme: 'a' }).enabled, false);
    const fb = new FacebookSignIn({ appId: '1547863203850153', appSecret: 'shh', publicUrl: 'https://games.test/bb/', appScheme: 'ahwagames', api, picHost });
    assert.equal(fb.enabled, true);
    const start = new URL(fb.startUrl('app'));
    assert.equal(start.host, 'www.facebook.com');
    assert.equal(start.searchParams.get('client_id'), '1547863203850153');
    assert.equal(start.searchParams.get('scope'), 'public_profile');
    const state = start.searchParams.get('state')!;

    await assert.rejects(fb.callback('good', 'not-a-state'), /expired/);
    await assert.rejects(fb.callback('bad', state), /facebook token: bad code/);
    await assert.rejects(fb.callback('good', state), /expired/);   // a state works once

    const state2 = new URL(fb.startUrl('app')).searchParams.get('state')!;
    const { to, ticket } = await fb.callback('good', state2);
    assert.equal(to, 'app');
    assert.equal(fb.appLink(ticket), 'ahwagames://auth?ticket=' + encodeURIComponent(ticket));
    assert.deepEqual(fb.take(ticket), { sub: '10224466881', name: 'Mona', photo: JPEG });   // their picture, copied
    assert.equal(fb.take(ticket), null);   // once
    assert.deepEqual(seen.filter(p => p === '/v21.0/me').length, 1);
  } finally { graph.close(); }
});
