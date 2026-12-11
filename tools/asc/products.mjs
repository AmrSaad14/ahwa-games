// The App Store side of the shop (the same product ids as Google Play; Billing.cs, shared/shop.ts): one-time
// purchases and the two monthly subscriptions, each with Arabic and English names and an Egyptian-pound price
// (the closest of Apple's price points), available everywhere the app is. Safe to run again: what exists is kept.
import crypto from 'node:crypto';
import fs from 'node:fs';
import { all, get, post, patch, theApp } from './asc.mjs';

// the picture App Review sees for each purchase (the shop in the game)
const REVIEW_SHOT = fs.readFileSync(new URL('./listing/iap-review.png', import.meta.url));
async function reviewShot(kind, rel, relType, id) {
  const have = await get(`/v${kind === 'inAppPurchaseAppStoreReviewScreenshots' ? 2 : 1}/${relType}/${id}/appStoreReviewScreenshot`).catch(() => null);
  if (have?.data) return;
  const shot = (await post(`/v1/${kind}`, { data: { type: kind, attributes: { fileName: 'shop.png', fileSize: REVIEW_SHOT.length },
    relationships: { [rel]: { data: { type: relType, id } } } } })).data;
  for (const op of shot.attributes.uploadOperations) {
    const headers = {}; for (const h of op.requestHeaders || []) headers[h.name] = h.value;
    const r = await fetch(op.url, { method: op.method, headers, body: REVIEW_SHOT.subarray(op.offset, op.offset + op.length) });
    if (!r.ok) throw new Error('upload ' + r.status);
  }
  await patch(`/v1/${kind}/${shot.id}`, { data: { type: kind, id: shot.id, attributes: { uploaded: true, sourceFileChecksum: crypto.createHash('md5').update(REVIEW_SHOT).digest('hex') } } });
}

const ONE_TIME = [
  { id: 'season_pass', type: 'CONSUMABLE', egp: 299, ar: ['تذكرة الموسم', 'كل جوايز الموسم المميزة'], en: ['Season Pass', "Unlock the season's premium rewards"] },
  { id: 'boost_win2x_5', type: 'CONSUMABLE', egp: 49, ar: ['مضاعف المكسب ×٥', 'اكسب الضعف في ٥ ماتشات'], en: ['Double Win ×5', 'Double your winnings for 5 matches'] },
  { id: 'boost_win2x_10', type: 'CONSUMABLE', egp: 89, ar: ['مضاعف المكسب ×١٠', 'اكسب الضعف في ١٠ ماتشات'], en: ['Double Win ×10', 'Double your winnings for 10 matches'] },
  { id: 'starter_pack', type: 'NON_CONSUMABLE', egp: 35, ar: ['باقة البداية', 'حجارة لاتيه ومضاعف مكسب'], en: ['Starter Pack', 'Latte tiles and a double-win boost'] },
  { id: 'bundle_andalus', type: 'NON_CONSUMABLE', egp: 129, ar: ['طقم الأندلس', 'ترابيزة وحجارة وزهر وقشاط أندلسي'], en: ['Andalusian Set', 'Andalusian table, tiles, dice, checkers'] },
  { id: 'stickers_cafe', type: 'NON_CONSUMABLE', egp: 29, ar: ['ستيكرات القهوة', '٦ ستيكرات مرسومة للشات'], en: ['Café Stickers', '6 drawn stickers for the table chat'] },
];
const SUBS = [
  { id: 'no_ads_monthly', egp: 199, level: 2, ar: ['شهر من غير إعلانات', 'من غير إعلانات بين الماتشات'], en: ['No Ads Monthly', 'No full-screen ads for a month'] },
  { id: 'vip_monthly', egp: 249, level: 1, ar: ['VIP شهري', 'من غير إعلانات وبوست أسبوعي ولقب VIP'], en: ['VIP Monthly', 'No ads, a weekly boost and the VIP title'] },
];
const LOCALES = [['ar-SA', 'ar'], ['en-US', 'en']];
const TERRITORY = 'EGY';

const app = await theApp();
console.log('app', app.id, app.attributes.name);
const territories = (await all('/v1/territories?limit=200')).map(t => ({ type: 'territories', id: t.id }));

function closest(points, egp, priceOf) {
  let best = null, bestD = Infinity;
  for (const p of points) { const v = parseFloat(priceOf(p)); const d = Math.abs(v - egp); if (d < bestD) { best = p; bestD = d; } }
  return best;
}
async function safe(label, fn) {
  try { return await fn(); } catch (e) { if (e.status === 409) { console.log('  (already) ' + label); return null; } console.log('  ! ' + label + ': ' + e.message); return null; }
}

/* ---------- one-time purchases ---------- */
const existing = await all(`/v1/apps/${app.id}/inAppPurchasesV2?limit=200`);
for (const p of ONE_TIME) {
  let iap = existing.find(x => x.attributes.productId === p.id);
  if (!iap) {
    iap = (await post('/v2/inAppPurchases', { data: { type: 'inAppPurchases', attributes: { name: p.en[0], productId: p.id, inAppPurchaseType: p.type, familySharable: false },
      relationships: { app: { data: { type: 'apps', id: app.id } } } } })).data;
    console.log('created', p.id, iap.id);
  } else console.log('exists', p.id, iap.id);
  const locs = await all(`/v2/inAppPurchases/${iap.id}/inAppPurchaseLocalizations`);
  for (const [locale, k] of LOCALES) if (!locs.find(l => l.attributes.locale === locale))
    await safe(p.id + ' ' + locale, () => post('/v1/inAppPurchaseLocalizations', { data: { type: 'inAppPurchaseLocalizations', attributes: { locale, name: p[k][0], description: p[k][1] },
      relationships: { inAppPurchaseV2: { data: { type: 'inAppPurchases', id: iap.id } } } } }));
  // the price, from Egypt (Apple works out the other countries from it)
  const points = await all(`/v2/inAppPurchases/${iap.id}/pricePoints?filter[territory]=${TERRITORY}&limit=200`);
  const pt = closest(points, p.egp, x => x.attributes.customerPrice);
  if (pt) await safe(p.id + ' price', async () => {
    await post('/v1/inAppPurchasePriceSchedules', { data: { type: 'inAppPurchasePriceSchedules', relationships: {
        inAppPurchase: { data: { type: 'inAppPurchases', id: iap.id } }, baseTerritory: { data: { type: 'territories', id: TERRITORY } },
        manualPrices: { data: [{ type: 'inAppPurchasePrices', id: '${price}' }] } } },
      included: [{ type: 'inAppPurchasePrices', id: '${price}', attributes: { startDate: null }, relationships: { inAppPurchasePricePoint: { data: { type: 'inAppPurchasePricePoints', id: pt.id } } } }] });
    console.log('  price', pt.attributes.customerPrice, 'EGP');
  });
  await safe(p.id + ' review picture', () => reviewShot('inAppPurchaseAppStoreReviewScreenshots', 'inAppPurchaseV2', 'inAppPurchases', iap.id));
  await safe(p.id + ' availability', () => post('/v1/inAppPurchaseAvailabilities', { data: { type: 'inAppPurchaseAvailabilities', attributes: { availableInNewTerritories: true },
    relationships: { inAppPurchase: { data: { type: 'inAppPurchases', id: iap.id } }, availableTerritories: { data: territories } } } }));
}

/* ---------- the subscriptions (one group: VIP is the higher level) ---------- */
let group = (await all(`/v1/apps/${app.id}/subscriptionGroups`)).find(g => g.attributes.referenceName === 'Board Battles');
if (!group) {
  group = (await post('/v1/subscriptionGroups', { data: { type: 'subscriptionGroups', attributes: { referenceName: 'Board Battles' }, relationships: { app: { data: { type: 'apps', id: app.id } } } } })).data;
  console.log('created group', group.id);
}
const gl = await all(`/v1/subscriptionGroups/${group.id}/subscriptionGroupLocalizations`);
for (const [locale, k] of LOCALES) if (!gl.find(l => l.attributes.locale === locale))
  await safe('group ' + locale, () => post('/v1/subscriptionGroupLocalizations', { data: { type: 'subscriptionGroupLocalizations', attributes: { locale, name: k === 'ar' ? 'اشتراكات بورد باتلز' : 'Board Battles' },
    relationships: { subscriptionGroup: { data: { type: 'subscriptionGroups', id: group.id } } } } }));
const subsNow = await all(`/v1/subscriptionGroups/${group.id}/subscriptions`);
for (const s of SUBS) {
  let sub = subsNow.find(x => x.attributes.productId === s.id);
  if (!sub) {
    sub = (await post('/v1/subscriptions', { data: { type: 'subscriptions', attributes: { name: s.en[0], productId: s.id, subscriptionPeriod: 'ONE_MONTH', familySharable: false, groupLevel: s.level },
      relationships: { group: { data: { type: 'subscriptionGroups', id: group.id } } } } })).data;
    console.log('created', s.id, sub.id);
  } else console.log('exists', s.id, sub.id);
  const locs = await all(`/v1/subscriptions/${sub.id}/subscriptionLocalizations`);
  for (const [locale, k] of LOCALES) if (!locs.find(l => l.attributes.locale === locale))
    await safe(s.id + ' ' + locale, () => post('/v1/subscriptionLocalizations', { data: { type: 'subscriptionLocalizations', attributes: { locale, name: s[k][0], description: s[k][1] },
      relationships: { subscription: { data: { type: 'subscriptions', id: sub.id } } } } }));
  await safe(s.id + ' review picture', () => reviewShot('subscriptionAppStoreReviewScreenshots', 'subscription', 'subscriptions', sub.id));
  await safe(s.id + ' availability', () => post('/v1/subscriptionAvailabilities', { data: { type: 'subscriptionAvailabilities', attributes: { availableInNewTerritories: true },
    relationships: { subscription: { data: { type: 'subscriptions', id: sub.id } }, availableTerritories: { data: territories } } } }));
  // the price in Egypt; then the same price, converted by Apple, everywhere else
  const points = await all(`/v1/subscriptions/${sub.id}/pricePoints?filter[territory]=${TERRITORY}&limit=200`);
  const pt = closest(points, s.egp, x => x.attributes.customerPrice);
  if (pt) {
    await safe(s.id + ' price', () => post('/v1/subscriptionPrices', { data: { type: 'subscriptionPrices', attributes: { startDate: null, preserveCurrentPrice: false },
      relationships: { subscription: { data: { type: 'subscriptions', id: sub.id } }, subscriptionPricePoint: { data: { type: 'subscriptionPricePoints', id: pt.id } },
        territory: { data: { type: 'territories', id: TERRITORY } } } } }));
    console.log('  price', pt.attributes.customerPrice, 'EGP');
    const eq = await all(`/v1/subscriptionPricePoints/${pt.id}/equalizations?include=territory&limit=200`).catch(() => []);
    let n = 0;
    for (const e of eq) {
      const terr = e.relationships?.territory?.data?.id; if (!terr || terr === TERRITORY) continue;
      const ok = await safe(s.id + ' price ' + terr, () => post('/v1/subscriptionPrices', { data: { type: 'subscriptionPrices', attributes: { startDate: null, preserveCurrentPrice: false },
        relationships: { subscription: { data: { type: 'subscriptions', id: sub.id } }, subscriptionPricePoint: { data: { type: 'subscriptionPricePoints', id: e.id } },
          territory: { data: { type: 'territories', id: terr } } } } }));
      if (ok) n++;
    }
    console.log('  prices in', n, 'more countries');
  }
}
console.log('done');
