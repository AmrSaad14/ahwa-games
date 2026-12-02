// Google Play purchase checks, with Google's token and Play Developer API answered by a stand-in fetch.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import { PlayBilling } from '../server/billing';

const { privateKey, publicKey } = crypto.generateKeyPairSync('rsa', { modulusLength: 2048 });
const sa = { client_email: 'shop@game.iam.gserviceaccount.com', private_key: privateKey.export({ type: 'pkcs8', format: 'pem' }).toString() };

function fakeGoogle(answers: Record<string, unknown>) {
  const calls: string[] = [];
  const real = globalThis.fetch;
  globalThis.fetch = (async (url: string, init: RequestInit = {}) => {
    const u = String(url); calls.push(`${init.method || 'GET'} ${u.replace(/^https:\/\/[^/]+/, '')}`);
    if (u === 'https://oauth2.googleapis.com/token') {
      // the JWT must be signed by the service account's key
      const jwt = new URLSearchParams(String(init.body)).get('assertion')!.split('.');
      const ok = crypto.createVerify('RSA-SHA256').update(`${jwt[0]}.${jwt[1]}`).verify(publicKey, Buffer.from(jwt[2], 'base64url'));
      const claims = JSON.parse(Buffer.from(jwt[1], 'base64url').toString());
      assert.ok(ok, 'JWT signature'); assert.equal(claims.iss, sa.client_email); assert.match(claims.scope, /androidpublisher/);
      return new Response(JSON.stringify({ access_token: 'ya29.test', expires_in: 3600 }));
    }
    assert.equal((init.headers as Record<string, string>).Authorization, 'Bearer ya29.test');
    const key = Object.keys(answers).find(k => u.includes(k));
    return key ? new Response(JSON.stringify(answers[key]), { status: 200 }) : new Response('{}', { status: 404 });
  }) as typeof fetch;
  return { calls, restore: () => { globalThis.fetch = real; } };
}

test('billing: a paid season pass is accepted and consumed; pending and other-account purchases are not', async () => {
  const g = fakeGoogle({
    '/products/season_pass/tokens/good': { purchaseState: 0, consumptionState: 0, orderId: 'GPA.1', obfuscatedExternalAccountId: crypto.createHash('md5').update('u1').digest('hex') },
    '/products/season_pass/tokens/pending': { purchaseState: 2 },
    '/products/boost_win2x_10/tokens/boost': { purchaseState: 0, consumptionState: 0, orderId: 'GPA.3', obfuscatedExternalAccountId: crypto.createHash('md5').update('u1').digest('hex') },
    '/products/season_pass/tokens/theirs': { purchaseState: 0, obfuscatedExternalAccountId: 'someone-else' },
    ':consume': {},
  });
  try {
    const b = new PlayBilling({ serviceAccount: Buffer.from(JSON.stringify(sa)).toString('base64'), packageName: 'com.ahwa.domino', testMode: false });
    assert.deepEqual(await b.verify('u1', 'season_pass', 'good'), { ok: true, coins: 0, until: 0, orderId: 'GPA.1' });
    assert.ok(g.calls.some(c => c.startsWith('POST') && c.includes('/tokens/good:consume')), 'consumed on the server too');
    assert.deepEqual(await b.verify('u1', 'season_pass', 'pending'), { ok: false, code: 'purchase_pending' });
    assert.deepEqual(await b.verify('u1', 'season_pass', 'theirs'), { ok: false, code: 'wrong_account' });
    assert.deepEqual(await b.verify('u1', 'season_pass', 'unknown'), { ok: false, code: 'bad_purchase' });
    assert.deepEqual(await b.verify('u1', 'coins_100k', 'good'), { ok: false, code: 'bad_product' }, 'coins are not sold');
    assert.deepEqual(await b.verify('u1', 'boost_win2x_10', 'boost'), { ok: true, coins: 0, until: 0, orderId: 'GPA.3' }, 'the double-win boosts are sold');
    assert.equal(g.calls.filter(c => c.includes('oauth2') || c.startsWith('POST /token')).length, 1, 'one access token, reused');
  } finally { g.restore(); }
});

test('billing: an active ad-free subscription returns its paid-until date and gets acknowledged', async () => {
  const until = new Date(Date.now() + 30 * 86_400_000).toISOString();
  const g = fakeGoogle({
    '/subscriptionsv2/tokens/sub': { subscriptionState: 'SUBSCRIPTION_STATE_ACTIVE', acknowledgementState: 'ACKNOWLEDGEMENT_STATE_PENDING', latestOrderId: 'GPA.2', lineItems: [{ productId: 'no_ads_monthly', expiryTime: until }] },
    '/subscriptionsv2/tokens/old': { subscriptionState: 'SUBSCRIPTION_STATE_EXPIRED', lineItems: [{ productId: 'no_ads_monthly', expiryTime: '2020-01-01T00:00:00Z' }] },
    ':acknowledge': {},
  });
  try {
    const b = new PlayBilling({ serviceAccount: JSON.stringify(sa), packageName: 'com.ahwa.domino', testMode: false });
    const r = await b.verify('u1', 'no_ads_monthly', 'sub');
    assert.ok(r.ok && r.until === Date.parse(until));
    assert.ok(g.calls.some(c => c.includes('/subscriptions/no_ads_monthly/tokens/sub:acknowledge')));
    assert.deepEqual(await b.verify('u1', 'no_ads_monthly', 'old'), { ok: false, code: 'expired' });
  } finally { g.restore(); }
});

test('billing: VIP is a subscription like no-ads; the starter pack, skin set and sticker pack are one-time products', async () => {
  const until = new Date(Date.now() + 30 * 86_400_000).toISOString();
  const mine = crypto.createHash('md5').update('u1').digest('hex');
  const g = fakeGoogle({
    '/subscriptionsv2/tokens/vip': { subscriptionState: 'SUBSCRIPTION_STATE_ACTIVE', acknowledgementState: 'ACKNOWLEDGEMENT_STATE_PENDING', latestOrderId: 'GPA.9', lineItems: [{ productId: 'vip_monthly', expiryTime: until }] },
    '/products/starter_pack/tokens/st': { purchaseState: 0, consumptionState: 0, orderId: 'GPA.10', obfuscatedExternalAccountId: mine },
    '/products/bundle_andalus/tokens/bu': { purchaseState: 0, consumptionState: 0, orderId: 'GPA.11', obfuscatedExternalAccountId: mine },
    '/products/stickers_cafe/tokens/sk': { purchaseState: 0, consumptionState: 0, orderId: 'GPA.12', obfuscatedExternalAccountId: mine },
    ':acknowledge': {}, ':consume': {},
  });
  try {
    const b = new PlayBilling({ serviceAccount: JSON.stringify(sa), packageName: 'com.ahwa.domino', testMode: false });
    const r = await b.verify('u1', 'vip_monthly', 'vip');
    assert.ok(r.ok && r.until === Date.parse(until));
    assert.ok(g.calls.some(c => c.includes('/subscriptions/vip_monthly/tokens/vip:acknowledge')));
    for (const [p, t] of [['starter_pack', 'st'], ['bundle_andalus', 'bu'], ['stickers_cafe', 'sk']]) assert.ok((await b.verify('u1', p, t)).ok, p);
  } finally { g.restore(); }
});
