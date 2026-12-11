// The App Store listing (design/store/appstore.md): name, subtitle and privacy link in Arabic and English, the
// categories, the version's description, keywords and links, the screenshots (6.9-inch iPhone, landscape), the
// age rating, and the contact for App Review. Safe to run again: it updates what exists.
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { all, get, post, patch, del, theApp } from './asc.mjs';

const here = path.dirname(new URL(import.meta.url).pathname);
const root = path.resolve(here, '../..');
const SITE = 'https://qimma-labs.com/boardbattles';
const L = {
  'en-US': {
    name: 'Board Battles: Qahwa Games', subtitle: 'Dominoes, Tawla, Chess & Ludo',
    keywords: 'dominoes,domino,tawla,backgammon,chess,ludo,board games,cafe,ahwa,egypt,arabic,multiplayer',
    promo: 'The games of the Egyptian café, online with friends: dominoes, tawla, chess and ludo.',
    description: fs.readFileSync(path.join(here, 'listing/description-en.txt'), 'utf8').trim(), shots: 'en',
  },
  'ar-SA': {
    name: 'Board Battles: Qahwa Games', subtitle: 'دومينو وطاولة وشطرنج ولودو',
    keywords: 'دومينو,طاولة,شطرنج,لودو,قهوة,ألعاب,مصري,اونلاين,زهر,محبوسة',
    promo: 'ألعاب القهوة المصرية أونلاين مع صحابك: دومينو وطاولة وشطرنج ولودو.',
    description: fs.readFileSync(path.join(here, 'listing/description-ar.txt'), 'utf8').trim(), shots: 'ar',
  },
};
async function step(label, fn) { try { await fn(); console.log('ok  ', label); } catch (e) { console.log('FAIL', label, '-', e.message); } }

const app = await theApp();
console.log('app', app.id);

/* ---------- app information: names, subtitles, privacy policy, categories, age rating ---------- */
const infos = await all(`/v1/apps/${app.id}/appInfos`);
const info = infos.find(i => ['PREPARE_FOR_SUBMISSION', 'DEVELOPER_REJECTED', 'REJECTED', 'WAITING_FOR_REVIEW'].includes(i.attributes.appStoreState || i.attributes.state)) || infos[0];
const infoLocs = await all(`/v1/appInfos/${info.id}/appInfoLocalizations`);
for (const [locale, t] of Object.entries(L)) {
  const attrs = { name: t.name, subtitle: t.subtitle, privacyPolicyUrl: SITE + '/privacy' };
  const have = infoLocs.find(l => l.attributes.locale === locale);
  await step('app info ' + locale, () => have
    ? patch(`/v1/appInfoLocalizations/${have.id}`, { data: { type: 'appInfoLocalizations', id: have.id, attributes: attrs } })
    : post('/v1/appInfoLocalizations', { data: { type: 'appInfoLocalizations', attributes: { locale, ...attrs }, relationships: { appInfo: { data: { type: 'appInfos', id: info.id } } } } }));
}
await step('categories (Games: Board, Card)', () => patch(`/v1/appInfos/${info.id}`, { data: { type: 'appInfos', id: info.id, relationships: {
  primaryCategory: { data: { type: 'appCategories', id: 'GAMES' } },
  primarySubcategoryOne: { data: { type: 'appCategories', id: 'GAMES_BOARD' } },
  primarySubcategoryTwo: { data: { type: 'appCategories', id: 'GAMES_CARD' } } } } }));
await step('age rating', async () => {
  const ar = (await get(`/v1/appInfos/${info.id}/ageRatingDeclaration`)).data;
  const want = {
    alcoholTobaccoOrDrugUseOrReferences: 'NONE', gamblingSimulated: 'INFREQUENT_OR_MILD', horrorOrFearThemes: 'NONE',
    matureOrSuggestiveThemes: 'NONE', medicalOrTreatmentInformation: 'NONE', profanityOrCrudeHumor: 'NONE',
    sexualContentGraphicAndNudity: 'NONE', sexualContentOrNudity: 'NONE', violenceCartoonOrFantasy: 'NONE',
    violenceRealistic: 'NONE', violenceRealisticProlongedGraphicOrSadistic: 'NONE', contests: 'NONE',
    gambling: false, unrestrictedWebAccess: false, lootBox: false,
    // (the newer questions) ads are shown; players chat and pick names and pictures (with reporting and blocking);
    // no parental controls or age checks of its own; no weapons, no health topics, not a social network
    advertising: true, userGeneratedContent: true, messagingAndChat: true, socialMedia: false,
    parentalControls: false, ageAssurance: false, healthOrWellnessTopics: false, gunsOrOtherWeapons: 'NONE',
    datingAndRelationships: false, sharedLocation: false, socialMediaAgeRestricted: false,
  };
  // (only the questions this declaration has: Apple adds new ones from time to time)
  const attrs = {}; for (const k of Object.keys(want)) if (k in (ar.attributes || {}) || ['advertising', 'userGeneratedContent', 'messagingAndChat', 'socialMedia', 'parentalControls', 'ageAssurance', 'healthOrWellnessTopics', 'gunsOrOtherWeapons', 'datingAndRelationships', 'sharedLocation', 'socialMediaAgeRestricted'].includes(k)) attrs[k] = want[k];
  await patch(`/v1/ageRatingDeclarations/${ar.id}`, { data: { type: 'ageRatingDeclarations', id: ar.id, attributes: attrs } });
  const left = Object.entries(ar.attributes || {}).filter(([k, v]) => v === null && !(k in attrs)).map(([k]) => k);
  if (left.length) console.log('     still to answer in App Store Connect:', left.join(', '));
});

await step('content rights (no third-party content)', () => patch(`/v1/apps/${app.id}`, { data: { type: 'apps', id: app.id, attributes: { contentRightsDeclaration: 'DOES_NOT_USE_THIRD_PARTY_CONTENT' } } }));
await step('free', async () => {
  const pts = await get(`/v1/apps/${app.id}/appPricePoints?filter[territory]=EGY&limit=200`);
  const free = pts.data.find(p => parseFloat(p.attributes.customerPrice) === 0);
  await post('/v1/appPriceSchedules', { data: { type: 'appPriceSchedules', relationships: { app: { data: { type: 'apps', id: app.id } },
      baseTerritory: { data: { type: 'territories', id: 'EGY' } }, manualPrices: { data: [{ type: 'appPrices', id: '${price}' }] } } },
    included: [{ type: 'appPrices', id: '${price}', attributes: { startDate: null }, relationships: { appPricePoint: { data: { type: 'appPricePoints', id: free.id } } } }] });
});
await step('available in every country', async () => {
  const terr = (await all('/v1/territories?limit=200')).map(t => t.id);
  await post('/v2/appAvailabilities', { data: { type: 'appAvailabilities', attributes: { availableInNewTerritories: true },
      relationships: { app: { data: { type: 'apps', id: app.id } }, territoryAvailabilities: { data: terr.map((t, i) => ({ type: 'territoryAvailabilities', id: '${t' + i + '}' })) } } },
    included: terr.map((t, i) => ({ type: 'territoryAvailabilities', id: '${t' + i + '}', attributes: { available: true, releaseDate: null, preOrderEnabled: false },
      relationships: { territory: { data: { type: 'territories', id: t } } } })) });
});

/* ---------- the version: description, keywords, links, screenshots, review contact ---------- */
let version = (await all(`/v1/apps/${app.id}/appStoreVersions?filter[platform]=IOS`)).find(v => ['PREPARE_FOR_SUBMISSION', 'DEVELOPER_REJECTED', 'REJECTED', 'METADATA_REJECTED'].includes(v.attributes.appStoreState));
if (!version) { console.log('no version to edit'); process.exit(0); }
console.log('version', version.attributes.versionString, version.id);
await step('copyright', () => patch(`/v1/appStoreVersions/${version.id}`, { data: { type: 'appStoreVersions', id: version.id, attributes: { copyright: '2026 Amr Amer' } } }));
const vLocs = await all(`/v1/appStoreVersions/${version.id}/appStoreVersionLocalizations`);
for (const [locale, t] of Object.entries(L)) {
  const attrs = { description: t.description, keywords: t.keywords, supportUrl: SITE, marketingUrl: SITE, promotionalText: t.promo };
  let loc = vLocs.find(l => l.attributes.locale === locale);
  await step('version text ' + locale, async () => {
    if (loc) await patch(`/v1/appStoreVersionLocalizations/${loc.id}`, { data: { type: 'appStoreVersionLocalizations', id: loc.id, attributes: attrs } });
    else loc = (await post('/v1/appStoreVersionLocalizations', { data: { type: 'appStoreVersionLocalizations', attributes: { locale, ...attrs }, relationships: { appStoreVersion: { data: { type: 'appStoreVersions', id: version.id } } } } })).data;
  });
  if (!loc) continue;
  await step('screenshots ' + locale, () => screenshots(loc.id, t.shots));
}
await step('review contact and notes', async () => {
  const notes = fs.readFileSync(path.join(root, 'design/store/appstore.md'), 'utf8').split('## Review notes (App Review Information)')[1]?.trim() || '';
  const attrs = { contactFirstName: 'Amr', contactLastName: 'Amer', contactEmail: 'devamrsaad@gmail.com', demoAccountRequired: false, notes };
  if (process.env.REVIEW_PHONE) attrs.contactPhone = process.env.REVIEW_PHONE;
  const have = await get(`/v1/appStoreVersions/${version.id}/appStoreReviewDetail`).catch(() => null);
  if (have?.data) await patch(`/v1/appStoreReviewDetails/${have.data.id}`, { data: { type: 'appStoreReviewDetails', id: have.data.id, attributes: attrs } });
  else await post('/v1/appStoreReviewDetails', { data: { type: 'appStoreReviewDetails', attributes: attrs, relationships: { appStoreVersion: { data: { type: 'appStoreVersions', id: version.id } } } } });
});

/** The landscape 6.9-inch screenshots for one language, in order (replacing what's there). */
async function screenshots(locId, lang) {
  const dir = path.join(root, 'design/store/screenshots-ios');
  const files = fs.readdirSync(dir).filter(f => f.startsWith(lang + '-') && f.endsWith('.png')).sort((a, b) => parseInt(a.split('-')[1]) - parseInt(b.split('-')[1]));
  const sets = await all(`/v1/appStoreVersionLocalizations/${locId}/appScreenshotSets`);
  let set = sets.find(s => ['APP_IPHONE_67', 'APP_IPHONE_69'].includes(s.attributes.screenshotDisplayType));
  if (!set) {
    for (const type of ['APP_IPHONE_67', 'APP_IPHONE_69']) {
      try { set = (await post('/v1/appScreenshotSets', { data: { type: 'appScreenshotSets', attributes: { screenshotDisplayType: type }, relationships: { appStoreVersionLocalization: { data: { type: 'appStoreVersionLocalizations', id: locId } } } } })).data; break; }
      catch (e) { if (type === 'APP_IPHONE_69') throw e; }
    }
  }
  for (const old of await all(`/v1/appScreenshotSets/${set.id}/appScreenshots`)) await del(`/v1/appScreenshots/${old.id}`);
  for (const f of files.slice(0, 10)) {
    const buf = fs.readFileSync(path.join(dir, f));
    const shot = (await post('/v1/appScreenshots', { data: { type: 'appScreenshots', attributes: { fileName: f, fileSize: buf.length }, relationships: { appScreenshotSet: { data: { type: 'appScreenshotSets', id: set.id } } } } })).data;
    for (const op of shot.attributes.uploadOperations) {
      const headers = {}; for (const h of op.requestHeaders || []) headers[h.name] = h.value;
      const r = await fetch(op.url, { method: op.method, headers, body: buf.subarray(op.offset, op.offset + op.length) });
      if (!r.ok) throw new Error('upload ' + f + ' ' + r.status);
    }
    await patch(`/v1/appScreenshots/${shot.id}`, { data: { type: 'appScreenshots', id: shot.id, attributes: { uploaded: true, sourceFileChecksum: crypto.createHash('md5').update(buf).digest('hex') } } });
    console.log('     ', f);
  }
}
