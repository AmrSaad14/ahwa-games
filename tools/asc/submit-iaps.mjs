// Sends the in-app purchases and subscriptions that are ready to App Review (they are reviewed with the app version
// that is in review). Prints no contact details (the logs are public).
import { all, post, theApp } from './asc.mjs';

const app = await theApp();
let bad = 0;
async function step(label, fn) { try { const r = await fn(); console.log('ok  ', label, r ?? ''); } catch (e) { bad++; console.log('FAIL', label, '-', e.message); } }
for (const i of await all(`/v1/apps/${app.id}/inAppPurchasesV2?limit=50`)) {
  if (i.attributes.state !== 'READY_TO_SUBMIT') { console.log('skip', i.attributes.productId, i.attributes.state); continue; }
  await step(i.attributes.productId, async () => (await post('/v1/inAppPurchaseSubmissions', { data: { type: 'inAppPurchaseSubmissions',
    relationships: { inAppPurchaseV2: { data: { type: 'inAppPurchases', id: i.id } } } } })).data.id);
}
for (const g of await all(`/v1/apps/${app.id}/subscriptionGroups?limit=20`)) {
  for (const s of await all(`/v1/subscriptionGroups/${g.id}/subscriptions?limit=50`)) {
    if (s.attributes.state !== 'READY_TO_SUBMIT') { console.log('skip', s.attributes.productId, s.attributes.state); continue; }
    await step(s.attributes.productId, async () => (await post('/v1/subscriptionSubmissions', { data: { type: 'subscriptionSubmissions',
      relationships: { subscription: { data: { type: 'subscriptions', id: s.id } } } } })).data.id);
  }
}
for (const i of await all(`/v1/apps/${app.id}/inAppPurchasesV2?limit=50`)) console.log('now', i.attributes.productId, i.attributes.state);
for (const g of await all(`/v1/apps/${app.id}/subscriptionGroups?limit=20`))
  for (const s of await all(`/v1/subscriptionGroups/${g.id}/subscriptions?limit=50`)) console.log('now', s.attributes.productId, s.attributes.state);
if (bad) process.exit(1);
