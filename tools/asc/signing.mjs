// App Store signing for the iPhone build, made with the team key (no Mac with Xcode, no test iPhone needed):
// an Apple Distribution certificate from the CSR the build made (only the newest two are kept: Apple allows a few),
// and an App Store provisioning profile for the app with it. Writes dist.cer and the profile, prints its name.
//   node tools/asc/signing.mjs <csr.pem> <outdir>
import fs from 'node:fs';
import path from 'node:path';
import { all, post, del, BUNDLE_ID } from './asc.mjs';

const [csrFile, out] = process.argv.slice(2);
const PROFILE = 'BoardBattles AppStore CI';
const csr = fs.readFileSync(csrFile, 'utf8').replace(/-----[^-]+-----/g, '').replace(/\s+/g, '');

// the certificate: room for a new one (Apple allows only a few), then the new one
const certs = (await all('/v1/certificates?filter[certificateType]=DISTRIBUTION&limit=200'))
  .sort((a, b) => Date.parse(a.attributes.expirationDate) - Date.parse(b.attributes.expirationDate));
for (const c of certs.slice(0, Math.max(0, certs.length - 1))) { await del(`/v1/certificates/${c.id}`); console.log('revoked an older distribution certificate', c.id); }
const cert = (await post('/v1/certificates', { data: { type: 'certificates', attributes: { certificateType: 'DISTRIBUTION', csrContent: csr } } })).data;
fs.writeFileSync(path.join(out, 'dist.cer'), Buffer.from(cert.attributes.certificateContent, 'base64'));
console.log('certificate', cert.id, cert.attributes.name);

// the profile: the app's bundle id with this certificate (the old one of the same name goes)
const bundle = (await all(`/v1/bundleIds?filter[identifier]=${BUNDLE_ID}&limit=50`)).find(b => b.attributes.identifier === BUNDLE_ID);
if (!bundle) throw new Error('bundle id ' + BUNDLE_ID + ' is not registered');
for (const p of await all(`/v1/profiles?filter[name]=${encodeURIComponent(PROFILE)}&limit=50`)) await del(`/v1/profiles/${p.id}`);
const prof = (await post('/v1/profiles', { data: { type: 'profiles', attributes: { name: PROFILE, profileType: 'IOS_APP_STORE' },
  relationships: { bundleId: { data: { type: 'bundleIds', id: bundle.id } }, certificates: { data: [{ type: 'certificates', id: cert.id }] } } } })).data;
fs.writeFileSync(path.join(out, 'profile.mobileprovision'), Buffer.from(prof.attributes.profileContent, 'base64'));
fs.writeFileSync(path.join(out, 'profile.txt'), prof.attributes.uuid + '\n' + PROFILE + '\n');
console.log('profile', prof.attributes.uuid, PROFILE);
