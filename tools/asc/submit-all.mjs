// The first submission with in-app purchases, in the order App Store Connect wants: the version must be editable
// while the purchases are sent (they attach to it), then the version is submitted. If the version is already
// waiting for review without the purchases, that submission is cancelled first. Prints no contact details.
import { all, get, post, patch, theApp } from './asc.mjs';

const app = await theApp();
const sleep = (ms) => new Promise(r => setTimeout(r, ms));
async function step(label, fn) { try { const r = await fn(); console.log('ok  ', label, r ?? ''); return r ?? true; } catch (e) { console.log('FAIL', label, '-', e.message); return null; } }

const versions = await all(`/v1/apps/${app.id}/appStoreVersions?filter[platform]=IOS&limit=10`);
const version = versions.find(v => !['READY_FOR_SALE', 'READY_FOR_DISTRIBUTION', 'REPLACED_WITH_NEW_VERSION'].includes(v.attributes.appStoreState)) || versions[0];
const vstate = async () => (await get(`/v1/appStoreVersions/${version.id}`)).data.attributes.appStoreState;
console.log('version', version.attributes.versionString, await vstate());

const iaps = (await all(`/v1/apps/${app.id}/inAppPurchasesV2?limit=50`)).filter(i => i.attributes.state === 'READY_TO_SUBMIT');
const subsReady = [];
for (const g of await all(`/v1/apps/${app.id}/subscriptionGroups?limit=20`))
  for (const s of await all(`/v1/subscriptionGroups/${g.id}/subscriptions?limit=50`)) if (s.attributes.state === 'READY_TO_SUBMIT') subsReady.push(s);
console.log('ready to send:', iaps.length, 'purchases,', subsReady.length, 'subscriptions');

// 1. the version back to editable, if it went to review without the purchases
if (iaps.length + subsReady.length && ['WAITING_FOR_REVIEW', 'IN_REVIEW'].includes(await vstate())) {
  for (const s of await all(`/v1/reviewSubmissions?filter[app]=${app.id}&filter[platform]=IOS&limit=20`)) {
    if (!['WAITING_FOR_REVIEW', 'IN_REVIEW'].includes(s.attributes.state)) continue;
    await step('cancel submission ' + s.id, async () => (await patch(`/v1/reviewSubmissions/${s.id}`, { data: { type: 'reviewSubmissions', id: s.id, attributes: { canceled: true } } })).data.attributes.state);
  }
  for (let i = 0; i < 24; i++) { const st = await vstate(); console.log('  version', st); if (!['WAITING_FOR_REVIEW', 'IN_REVIEW'].includes(st)) break; await sleep(15000); }
}

// 2. the purchases and subscriptions, attached to the editable version
let bad = 0;
for (const i of iaps) if (!await step('purchase ' + i.attributes.productId, async () => (await post('/v1/inAppPurchaseSubmissions', { data: { type: 'inAppPurchaseSubmissions',
  relationships: { inAppPurchaseV2: { data: { type: 'inAppPurchases', id: i.id } } } } })).data.id)) bad++;
for (const s of subsReady) if (!await step('subscription ' + s.attributes.productId, async () => (await post('/v1/subscriptionSubmissions', { data: { type: 'subscriptionSubmissions',
  relationships: { subscription: { data: { type: 'subscriptions', id: s.id } } } } })).data.id)) bad++;

// 3. the version
let sub = (await all(`/v1/reviewSubmissions?filter[app]=${app.id}&filter[platform]=IOS&limit=20`)).find(s => s.attributes.state === 'READY_FOR_REVIEW');
if (!sub) sub = await step('new submission', async () => (await post('/v1/reviewSubmissions', { data: { type: 'reviewSubmissions', attributes: { platform: 'IOS' },
  relationships: { app: { data: { type: 'apps', id: app.id } } } } })).data);
const items = await all(`/v1/reviewSubmissions/${sub.id}/items?include=appStoreVersion&limit=50`);
if (!items.some(it => it.relationships?.appStoreVersion?.data?.id === version.id))
  await step('add version', async () => (await post('/v1/reviewSubmissionItems', { data: { type: 'reviewSubmissionItems', relationships: {
    reviewSubmission: { data: { type: 'reviewSubmissions', id: sub.id } }, appStoreVersion: { data: { type: 'appStoreVersions', id: version.id } } } } })).data.attributes.state);
const sent = await step('submit ' + sub.id, async () => (await patch(`/v1/reviewSubmissions/${sub.id}`, { data: { type: 'reviewSubmissions', id: sub.id, attributes: { submitted: true } } })).data.attributes.state);

await sleep(5000);
console.log('version now', await vstate());
for (const i of await all(`/v1/apps/${app.id}/inAppPurchasesV2?limit=50`)) console.log('now', i.attributes.productId, i.attributes.state);
for (const g of await all(`/v1/apps/${app.id}/subscriptionGroups?limit=20`))
  for (const s of await all(`/v1/subscriptionGroups/${g.id}/subscriptions?limit=50`)) console.log('now', s.attributes.productId, s.attributes.state);
if (!sent || bad) process.exit(1);
