// Prints the Google Play store listing in every language it has (title, short description, the start of the full
// description, and how many screenshots each language has). Read only: the edit is opened and thrown away.
// Env: PLAY_SA (the service-account JSON, raw or base64), PACKAGE.
import crypto from 'node:crypto';

const raw = process.env.PLAY_SA || '';
const sa = JSON.parse(raw.trim().startsWith('{') ? raw : Buffer.from(raw, 'base64').toString('utf8'));
const pkg = process.env.PACKAGE || 'com.ahwa.boardbattles';
const API = `https://androidpublisher.googleapis.com/androidpublisher/v3/applications/${pkg}`;
const b64 = o => Buffer.from(JSON.stringify(o)).toString('base64url');
const now = Math.floor(Date.now() / 1000);
const body = b64({ alg: 'RS256', typ: 'JWT' }) + '.' + b64({ iss: sa.client_email, scope: 'https://www.googleapis.com/auth/androidpublisher', aud: 'https://oauth2.googleapis.com/token', iat: now, exp: now + 3600 });
const sig = crypto.createSign('RSA-SHA256').update(body).sign(sa.private_key).toString('base64url');
const tr = await fetch('https://oauth2.googleapis.com/token', { method: 'POST', headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
  body: new URLSearchParams({ grant_type: 'urn:ietf:params:oauth:grant-type:jwt-bearer', assertion: body + '.' + sig }) });
const t = (await tr.json()).access_token;
const call = async (m, u) => { const r = await fetch(u, { method: m, headers: { Authorization: 'Bearer ' + t } }); const x = await r.text(); if (!r.ok) throw new Error(`${m} ${u}: ${r.status} ${x.slice(0, 300)}`); return x ? JSON.parse(x) : {}; };

const edit = await call('POST', `${API}/edits`);
const details = await call('GET', `${API}/edits/${edit.id}/details`);
console.log('default language:', details.defaultLanguage);
const { listings = [] } = await call('GET', `${API}/edits/${edit.id}/listings`);
for (const l of listings) {
  const shots = await call('GET', `${API}/edits/${edit.id}/listings/${l.language}/phoneScreenshots`);
  const feature = await call('GET', `${API}/edits/${edit.id}/listings/${l.language}/featureGraphic`);
  console.log(`\n=== ${l.language}\ntitle: ${l.title}\nshort: ${l.shortDescription}\nfull (${(l.fullDescription || '').length} chars): ${(process.env.FULL ? (l.fullDescription || '') : (l.fullDescription || '').slice(0, 300).replace(/\n/g, ' / '))}\nphone screenshots: ${(shots.images || []).length}, feature graphic: ${(feature.images || []).length}`);
}
await call('DELETE', `${API}/edits/${edit.id}`);
