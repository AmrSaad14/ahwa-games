// App Store purchase checks: a stand-in Apple certificate chain (made here with openssl, with Apple's marks on
// the certificates) signs the transactions, and its root is the one trusted instead of Apple's.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { AppStoreBilling, appAccountToken, verifyAppleJws } from '../server/appstore';

const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'apple-'));
const ssl = (...a: string[]) => execFileSync('openssl', a, { cwd: dir, stdio: 'pipe' });
fs.writeFileSync(path.join(dir, 'ext.cnf'), `[mid]\nbasicConstraints=critical,CA:true\n1.2.840.113635.100.6.2.1=ASN1:NULL\n[leaf]\nbasicConstraints=CA:false\n1.2.840.113635.100.6.11.1=ASN1:NULL\n`);
for (const n of ['root', 'mid', 'leaf']) ssl('ecparam', '-name', 'prime256v1', '-genkey', '-noout', '-out', `${n}.key`);
ssl('req', '-x509', '-new', '-key', 'root.key', '-subj', '/CN=Test Root', '-days', '30', '-out', 'root.pem');
ssl('req', '-new', '-key', 'mid.key', '-subj', '/CN=Test WWDR', '-out', 'mid.csr');
ssl('x509', '-req', '-in', 'mid.csr', '-CA', 'root.pem', '-CAkey', 'root.key', '-CAcreateserial', '-days', '30', '-extfile', 'ext.cnf', '-extensions', 'mid', '-out', 'mid.pem');
ssl('req', '-new', '-key', 'leaf.key', '-subj', '/CN=Test Store', '-out', 'leaf.csr');
ssl('x509', '-req', '-in', 'leaf.csr', '-CA', 'mid.pem', '-CAkey', 'mid.key', '-CAcreateserial', '-days', '30', '-extfile', 'ext.cnf', '-extensions', 'leaf', '-out', 'leaf.pem');
const pem = (n: string) => new crypto.X509Certificate(fs.readFileSync(path.join(dir, n)));
const [root, mid, leaf] = ['root.pem', 'mid.pem', 'leaf.pem'].map(pem);
const leafKey = crypto.createPrivateKey(fs.readFileSync(path.join(dir, 'leaf.key')));
const ROOT = root.fingerprint256.replace(/:/g, '');

function sign(body: object, key = leafKey) {
  const h = Buffer.from(JSON.stringify({ alg: 'ES256', x5c: [leaf, mid, root].map(c => c.raw.toString('base64')) })).toString('base64url');
  const p = Buffer.from(JSON.stringify(body)).toString('base64url');
  const s = crypto.sign('sha256', Buffer.from(`${h}.${p}`), { key, dsaEncoding: 'ieee-p1363' }).toString('base64url');
  return `${h}.${p}.${s}`;
}
const store = (sandbox = true) => new AppStoreBilling({ bundleId: 'com.ahwa.boardbattles', sandbox, roots: [ROOT] });
const tx = (over: object = {}) => ({ transactionId: '2000000123', bundleId: 'com.ahwa.boardbattles', productId: 'season_pass', type: 'Consumable',
  appAccountToken: appAccountToken('u1'), environment: 'Production', signedDate: Date.now(), ...over });

test('appstore: a signed season pass for this player is accepted; the token is the transaction id', async () => {
  const r = await store().verify('u1', 'season_pass', 'apple:2000000123', sign(tx()));
  assert.deepEqual(r, { ok: true, coins: 0, until: 0, orderId: '2000000123' });
  assert.equal(appAccountToken('u1').length, 36);
});

test('appstore: a forged signature, an untrusted root, another product, app or player are refused', async () => {
  const other = crypto.generateKeyPairSync('ec', { namedCurve: 'prime256v1' }).privateKey;
  assert.equal(verifyAppleJws(sign(tx(), other), [ROOT]), null);
  assert.equal(verifyAppleJws(sign(tx())), null, 'only Apple\'s own root is trusted by default');
  assert.equal((await store().verify('u1', 'boost_win2x_5', 'apple:2000000123', sign(tx()))).ok, false);
  assert.equal((await store().verify('u1', 'season_pass', 'apple:999', sign(tx()))).ok, false);
  assert.equal((await store().verify('u1', 'season_pass', 'apple:2000000123', sign(tx({ bundleId: 'com.other.app' })))).ok, false);
  assert.deepEqual(await store().verify('u2', 'season_pass', 'apple:2000000123', sign(tx())), { ok: false, code: 'wrong_account' });
  assert.equal((await store().verify('u1', 'season_pass', 'apple:2000000123', sign(tx({ revocationDate: Date.now() })))).ok, false);
  assert.equal((await store(false).verify('u1', 'season_pass', 'apple:2000000123', sign(tx({ environment: 'Sandbox' })))).ok, false);
  assert.equal((await store(true).verify('u1', 'season_pass', 'apple:2000000123', sign(tx({ environment: 'Sandbox' })))).ok, true);
});

test('appstore: VIP is paid until its expiry date; an expired one is refused', async () => {
  const until = Date.now() + 30 * 86_400_000;
  const ok = await store().verify('u1', 'vip_monthly', 'apple:2000000123', sign(tx({ productId: 'vip_monthly', type: 'Auto-Renewable Subscription', expiresDate: until })));
  assert.deepEqual(ok, { ok: true, coins: 0, until, orderId: '2000000123' });
  const old = await store().verify('u1', 'vip_monthly', 'apple:2000000123', sign(tx({ productId: 'vip_monthly', expiresDate: Date.now() - 1000 })));
  assert.deepEqual(old, { ok: false, code: 'expired' });
});

test('apple: the iPhone\'s own sign-in token is checked with Apple\'s published key and this app\'s bundle id', async () => {
  const { AppleSignIn } = await import('../server/apple');
  const { privateKey, publicKey } = crypto.generateKeyPairSync('rsa', { modulusLength: 2048 });
  const jwk = { ...publicKey.export({ format: 'jwk' }), kid: 'K1', alg: 'RS256', use: 'sig' };
  const real = globalThis.fetch;
  globalThis.fetch = (async () => new Response(JSON.stringify({ keys: [jwk] }))) as typeof fetch;
  const tok = (claims: object) => {
    const h = Buffer.from(JSON.stringify({ alg: 'RS256', kid: 'K1' })).toString('base64url'), p = Buffer.from(JSON.stringify(claims)).toString('base64url');
    return `${h}.${p}.${crypto.sign('sha256', Buffer.from(`${h}.${p}`), privateKey).toString('base64url')}`;
  };
  const a = new AppleSignIn({ serviceId: '', teamId: '', keyId: '', privateKey: '', publicUrl: 'https://x', appScheme: 'ahwagames', bundleId: 'com.ahwa.boardbattles' });
  const good = { iss: 'https://appleid.apple.com', aud: 'com.ahwa.boardbattles', sub: '001.abc', exp: Date.now() / 1000 + 600, email: 'a@privaterelay.appleid.com', email_verified: 'true' };
  try {
    assert.deepEqual(await a.verifyNative(tok(good), ' Amr '), { sub: '001.abc', email: 'a@privaterelay.appleid.com', name: 'Amr' });
    assert.equal(await a.verifyNative(tok({ ...good, aud: 'com.other' }), null), null);
    assert.equal(await a.verifyNative(tok({ ...good, exp: 1 }), null), null);
    assert.equal(await a.verifyNative(tok(good).slice(0, -4) + 'AAAA', null), null);
  } finally { globalThis.fetch = real; }
});
