// Adds or updates one language of the Google Play store listing: the text (from LISTING, a JSON file with language,
// title, shortDescription, fullDescription), the phone screenshots (SHOTS: a space-separated list of images,
// replacing that language's screenshots) and the feature graphic (FEATURE). Committing sends it to Google's review.
// Env: PLAY_SA (the service-account JSON, raw or base64), PACKAGE, LISTING, SHOTS, FEATURE.
import crypto from 'node:crypto';
import fs from 'node:fs';

const raw = process.env.PLAY_SA || '';
const sa = JSON.parse(raw.trim().startsWith('{') ? raw : Buffer.from(raw, 'base64').toString('utf8'));
const pkg = process.env.PACKAGE || 'com.ahwa.boardbattles';
const API = `https://androidpublisher.googleapis.com/androidpublisher/v3/applications/${pkg}`;
const UPLOAD = `https://androidpublisher.googleapis.com/upload/androidpublisher/v3/applications/${pkg}`;
const b64 = o => Buffer.from(JSON.stringify(o)).toString('base64url');
const now = Math.floor(Date.now() / 1000);
const body = b64({ alg: 'RS256', typ: 'JWT' }) + '.' + b64({ iss: sa.client_email, scope: 'https://www.googleapis.com/auth/androidpublisher', aud: 'https://oauth2.googleapis.com/token', iat: now, exp: now + 3600 });
const sig = crypto.createSign('RSA-SHA256').update(body).sign(sa.private_key).toString('base64url');
const tr = await fetch('https://oauth2.googleapis.com/token', { method: 'POST', headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
  body: new URLSearchParams({ grant_type: 'urn:ietf:params:oauth:grant-type:jwt-bearer', assertion: body + '.' + sig }) });
const t = (await tr.json()).access_token;
async function call(method, url, data, type = 'application/json') {
  const r = await fetch(url, { method, headers: { Authorization: 'Bearer ' + t, ...(data ? { 'Content-Type': type } : {}) }, body: data && type === 'application/json' ? JSON.stringify(data) : data });
  const x = await r.text();
  if (!r.ok) throw new Error(`${method} ${url.replace(/^https:\/\/[^/]+/, '')}: ${r.status} ${x.slice(0, 500)}`);
  return x ? JSON.parse(x) : {};
}
const mime = f => f.endsWith('.png') ? 'image/png' : 'image/jpeg';

const l = JSON.parse(fs.readFileSync(process.env.LISTING, 'utf8'));
const edit = await call('POST', `${API}/edits`);
console.log('edit', edit.id, 'language', l.language);
await call('PUT', `${API}/edits/${edit.id}/listings/${l.language}`, { language: l.language, title: l.title, shortDescription: l.shortDescription, fullDescription: l.fullDescription });
console.log('text set');
const shots = (process.env.SHOTS || '').split(/\s+/).filter(Boolean);
if (shots.length) {
  await call('DELETE', `${API}/edits/${edit.id}/listings/${l.language}/phoneScreenshots`);
  for (const f of shots) await call('POST', `${UPLOAD}/edits/${edit.id}/listings/${l.language}/phoneScreenshots?uploadType=media`, fs.readFileSync(f), mime(f));
  console.log('phone screenshots:', shots.length);
}
if (process.env.FEATURE) {
  await call('DELETE', `${API}/edits/${edit.id}/listings/${l.language}/featureGraphic`);
  await call('POST', `${UPLOAD}/edits/${edit.id}/listings/${l.language}/featureGraphic?uploadType=media`, fs.readFileSync(process.env.FEATURE), mime(process.env.FEATURE));
  console.log('feature graphic set');
}
const done = await call('POST', `${API}/edits/${edit.id}:commit`);
console.log('committed edit', done.id, '- the', l.language, 'listing is sent to Google Play');
