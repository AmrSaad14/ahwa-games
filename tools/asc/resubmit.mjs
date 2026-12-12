// After App Review held the submission: the age rating's simulated gambling to "none" (with the explanation in
// the review notes, design/store/appstore.md), then the same submission sent again (the app version, the in-app
// purchases and the subscriptions). Prints no contact details (the logs are public).
import fs from 'node:fs';
import path from 'node:path';
import { all, api, get, post, patch, theApp } from './asc.mjs';

const here = path.dirname(new URL(import.meta.url).pathname);
const root = path.resolve(here, '../..');
const app = await theApp();
let failed = false;
async function step(label, fn) { try { const r = await fn(); console.log('ok  ', label, r ?? ''); return r; } catch (e) { failed = true; console.log('FAIL', label, '-', e.message); if (e.json) console.log('DETAIL', JSON.stringify(e.json).replace(/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+/g, '[email]').slice(0, 6000)); } }

// 1. the age rating, on every app info that can still change
for (const info of await all(`/v1/apps/${app.id}/appInfos`)) {
  const st = info.attributes.appStoreState || info.attributes.state;
  if (['READY_FOR_SALE', 'READY_FOR_DISTRIBUTION', 'REPLACED_WITH_NEW_INFO'].includes(st)) continue;
  await step(`age rating (${st}): simulated gambling none`, async () => {
    const ar = (await get(`/v1/appInfos/${info.id}/ageRatingDeclaration`)).data;
    await patch(`/v1/ageRatingDeclarations/${ar.id}`, { data: { type: 'ageRatingDeclarations', id: ar.id, attributes: { gamblingSimulated: 'NONE' } } });
    const now = (await get(`/v1/appInfos/${info.id}/ageRatingDeclaration`)).data.attributes;
    return `now ${now.gamblingSimulated}, gambling ${now.gambling}, loot box ${now.lootBox}`;
  });
}

// 2. the review notes, with the explanation
const versions = await all(`/v1/apps/${app.id}/appStoreVersions?filter[platform]=IOS&limit=10`);
const version = versions.find(v => !['READY_FOR_SALE', 'READY_FOR_DISTRIBUTION', 'REPLACED_WITH_NEW_VERSION'].includes(v.attributes.appStoreState)) || versions[0];
console.log('version', version.attributes.versionString, version.attributes.appStoreState);
await step('review notes', async () => {
  const notes = fs.readFileSync(path.join(root, 'design/store/appstore.md'), 'utf8').split('## Review notes (App Review Information)')[1]?.trim() || '';
  const have = await get(`/v1/appStoreVersions/${version.id}/appStoreReviewDetail`);
  await patch(`/v1/appStoreReviewDetails/${have.data.id}`, { data: { type: 'appStoreReviewDetails', id: have.data.id, attributes: { notes } } });
  return `${notes.length} characters`;
});

// 3. send it again
if (failed) { console.log('Not resubmitting: a step above failed.'); process.exit(1); }
const subs = await all(`/v1/reviewSubmissions?filter[app]=${app.id}&filter[platform]=IOS&limit=20`);
for (const s of subs) console.log('submission', s.id, s.attributes.state);
const held = subs.find(s => s.attributes.state === 'UNRESOLVED_ISSUES');
const open = subs.find(s => s.attributes.state === 'READY_FOR_REVIEW');
const target = held || open;
if (!target) { console.log('No held or open submission to send.'); process.exit(1); }
// a rejected version item can't go back as it is: take it out and put the version in again
if (held) {
  const items = await get(`/v1/reviewSubmissions/${held.id}/items?include=appStoreVersion&limit=50`);
  for (const it of items.data || []) {
    if (it.attributes.state !== 'REJECTED') continue;
    await step('remove the rejected item ' + it.id, () => api('DELETE', `/v1/reviewSubmissionItems/${it.id}`));
    await step('add version ' + version.attributes.versionString + ' again', async () => {
      const r = await post('/v1/reviewSubmissionItems', { data: { type: 'reviewSubmissionItems', relationships: {
        reviewSubmission: { data: { type: 'reviewSubmissions', id: held.id } },
        appStoreVersion: { data: { type: 'appStoreVersions', id: version.id } } } } });
      return 'item ' + r.data.attributes.state;
    });
  }
  failed = false;
}
const sent = await step('resubmit ' + target.id, async () => {
  const r = await patch(`/v1/reviewSubmissions/${target.id}`, { data: { type: 'reviewSubmissions', id: target.id, attributes: { submitted: true } } });
  return 'state ' + r.data.attributes.state;
});
for (const it of await all(`/v1/reviewSubmissions/${target.id}/items?limit=50`)) console.log('  item', it.attributes.state);
console.log('version state now', (await get(`/v1/appStoreVersions/${version.id}`)).data.attributes.appStoreState);
if (!sent) process.exit(1);
