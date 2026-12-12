// Where the app stands in App Review: versions and their states, review submissions and their items,
// and the state of every in-app purchase and subscription. Prints no contact details (the logs are public).
import { get, all, theApp } from './asc.mjs';

const app = await theApp();
console.log('app', app.id, app.attributes.name);

const versions = await all(`/v1/apps/${app.id}/appStoreVersions?limit=20`);
for (const v of versions) {
  const a = v.attributes;
  console.log(`version ${a.versionString} ${a.platform} state=${a.appStoreState} appVersionState=${a.appVersionState || ''} created=${a.createdDate}`);
  try {
    const b = await get(`/v1/appStoreVersions/${v.id}/build`);
    if (b.data) console.log(`  build ${b.data.attributes.version} processing=${b.data.attributes.processingState}`);
  } catch (e) { console.log('  build ?', e.message); }
}

try {
  const subs = await all(`/v1/reviewSubmissions?filter[app]=${app.id}&limit=20`);
  for (const s of subs) {
    const a = s.attributes;
    console.log(`submission ${s.id} state=${a.state} platform=${a.platform} submitted=${a.submittedDate || ''}`);
    try {
      const items = await all(`/v1/reviewSubmissions/${s.id}/items?limit=50`);
      for (const it of items) {
        const rel = Object.entries(it.relationships || {}).filter(([, r]) => r.data).map(([k, r]) => `${k}:${r.data.id}`).join(' ');
        console.log(`  item state=${it.attributes.state} ${rel}`);
      }
    } catch (e) { console.log('  items ?', e.message); }
  }
} catch (e) { console.log('submissions ?', e.message); }

const iaps = await all(`/v1/apps/${app.id}/inAppPurchasesV2?limit=50`);
for (const i of iaps) console.log(`iap ${i.attributes.productId} ${i.attributes.inAppPurchaseType} state=${i.attributes.state}`);
const groups = await all(`/v1/apps/${app.id}/subscriptionGroups?limit=20`);
for (const g of groups) {
  const subs = await all(`/v1/subscriptionGroups/${g.id}/subscriptions?limit=50`);
  for (const s of subs) console.log(`sub ${s.attributes.productId} state=${s.attributes.state}`);
  try {
    const locs = await all(`/v1/subscriptionGroups/${g.id}/subscriptionGroupLocalizations`);
    console.log(`group ${g.attributes.referenceName} localizations=${locs.map(l => l.attributes.locale + ':' + l.attributes.state).join(',') || 'none'}`);
  } catch (e) { console.log('group locs ?', e.message); }
}
