// Puts an Android App Bundle on Google Play's production track and sends it for review, through the Play
// Developer API with the Play service account (the one the server uses for purchases; it needs the
// "Release to production" permission in Play Console → Users and permissions).
// Env: PLAY_SA (the service-account JSON, raw or base64), AAB (path), PACKAGE, NOTES_AR, NOTES_EN.
import crypto from 'node:crypto';
import fs from 'node:fs';

const raw = process.env.PLAY_SA || '';
const sa = JSON.parse(raw.trim().startsWith('{') ? raw : Buffer.from(raw, 'base64').toString('utf8'));
const pkg = process.env.PACKAGE || 'com.ahwa.boardbattles';
const aab = process.env.AAB;
const API = `https://androidpublisher.googleapis.com/androidpublisher/v3/applications/${pkg}`;
const UPLOAD = `https://androidpublisher.googleapis.com/upload/androidpublisher/v3/applications/${pkg}`;

async function token() {
  const b64 = o => Buffer.from(JSON.stringify(o)).toString('base64url');
  const now = Math.floor(Date.now() / 1000);
  const body = b64({ alg: 'RS256', typ: 'JWT' }) + '.' + b64({ iss: sa.client_email, scope: 'https://www.googleapis.com/auth/androidpublisher', aud: 'https://oauth2.googleapis.com/token', iat: now, exp: now + 3600 });
  const sig = crypto.createSign('RSA-SHA256').update(body).sign(sa.private_key).toString('base64url');
  const r = await fetch('https://oauth2.googleapis.com/token', { method: 'POST', headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ grant_type: 'urn:ietf:params:oauth:grant-type:jwt-bearer', assertion: body + '.' + sig }) });
  if (!r.ok) throw new Error('token: ' + r.status + ' ' + await r.text());
  return (await r.json()).access_token;
}

const t = await token();
async function call(method, url, body, type = 'application/json') {
  const r = await fetch(url, { method, headers: { Authorization: 'Bearer ' + t, ...(body ? { 'Content-Type': type } : {}) }, body: body && type === 'application/json' ? JSON.stringify(body) : body });
  const text = await r.text();
  if (!r.ok) throw new Error(`${method} ${url.replace(/^https:\/\/[^/]+/, '')}: ${r.status} ${text.slice(0, 600)}`);
  return text ? JSON.parse(text) : {};
}

const edit = await call('POST', `${API}/edits`, {});
console.log('edit', edit.id);
const bundle = await call('POST', `${UPLOAD}/edits/${edit.id}/bundles?uploadType=media`, fs.readFileSync(aab), 'application/octet-stream');
console.log('uploaded version code', bundle.versionCode);
const notes = [];
if (process.env.NOTES_AR) notes.push({ language: 'ar', text: process.env.NOTES_AR.slice(0, 500) });
if (process.env.NOTES_EN) notes.push({ language: 'en-US', text: process.env.NOTES_EN.slice(0, 500) });
await call('PUT', `${API}/edits/${edit.id}/tracks/production`, { track: 'production', releases: [{ versionCodes: [String(bundle.versionCode)], status: 'completed', releaseNotes: notes }] });
// committing sends the release for review (unless the app uses managed publishing)
const done = await call('POST', `${API}/edits/${edit.id}:commit`);
console.log('committed edit', done.id, '- version', bundle.versionCode, 'is on production and sent for review');
