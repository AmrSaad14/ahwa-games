// A small App Store Connect API client: a JWT signed with the team key (ASC_KEY_ID, ASC_ISSUER_ID, ASC_KEY_P8 in
// the environment, from the repository's secrets), and JSON in and out.
import crypto from 'node:crypto';

const KEY_ID = process.env.ASC_KEY_ID, ISSUER = process.env.ASC_ISSUER_ID, P8 = process.env.ASC_KEY_P8;
if (!KEY_ID || !ISSUER || !P8) { console.error('ASC_KEY_ID, ASC_ISSUER_ID and ASC_KEY_P8 are needed'); process.exit(1); }

const b64u = (b) => Buffer.from(b).toString('base64url');
let token = '', tokenAt = 0;
function jwt() {
  const now = Math.floor(Date.now() / 1000);
  if (token && now - tokenAt < 600) return token;
  const head = b64u(JSON.stringify({ alg: 'ES256', kid: KEY_ID, typ: 'JWT' }));
  const body = b64u(JSON.stringify({ iss: ISSUER, iat: now, exp: now + 1100, aud: 'appstoreconnect-v1' }));
  const sig = crypto.sign('sha256', Buffer.from(head + '.' + body), { key: P8, dsaEncoding: 'ieee-p1363' });
  token = head + '.' + body + '.' + b64u(sig); tokenAt = now;
  return token;
}

export async function api(method, path, body) {
  const url = path.startsWith('http') ? path : 'https://api.appstoreconnect.apple.com' + path;
  for (let attempt = 0; ; attempt++) {
    const r = await fetch(url, {
      method, headers: { Authorization: 'Bearer ' + jwt(), 'Content-Type': 'application/json' },
      body: body ? JSON.stringify(body) : undefined,
    });
    const text = await r.text();
    if ((r.status === 429 || r.status >= 500) && attempt < 4) { await new Promise(s => setTimeout(s, 2000 * (attempt + 1))); continue; }
    let json = null; try { json = text ? JSON.parse(text) : null; } catch { /* not json */ }
    if (!r.ok) {
      const errs = json?.errors?.map(e => `${e.code}: ${e.detail || e.title}`).join(' | ') || text.slice(0, 400);
      const e = new Error(`${method} ${path} → ${r.status} ${errs}`); e.status = r.status; e.json = json; throw e;
    }
    return json;
  }
}
export const get = (p) => api('GET', p);
export const post = (p, b) => api('POST', p, b);
export const patch = (p, b) => api('PATCH', p, b);
export const del = (p) => api('DELETE', p);

/** Every page of a list. */
export async function all(path) {
  const out = []; let next = path;
  while (next) { const r = await get(next); out.push(...(r.data || [])); next = r.links?.next || null; }
  return out;
}

export const BUNDLE_ID = process.env.IOS_BUNDLE_ID || 'com.ahwa.boardbattles';
export async function theApp() {
  const r = await get(`/v1/apps?filter[bundleId]=${BUNDLE_ID}`);
  if (!r.data?.length) throw new Error('No app with bundle id ' + BUNDLE_ID + ' in App Store Connect');
  return r.data[0];
}
