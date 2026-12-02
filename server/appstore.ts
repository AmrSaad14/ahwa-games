// Checks App Store (iPhone) purchases before anything is given, the same way billing.ts checks Google Play's.
//
// The iPhone app buys with StoreKit 2 and sends the purchase's signed transaction (a JWS that Apple signed) with
// the token "apple:<transactionId>". Nothing needs a key here: Apple's signature is checked against its
// certificate chain, which must end in Apple Root CA - G3 (pinned by its SHA-256 fingerprint, published at
// support.apple.com/126047), and the purchase must be for this app, this product, and this player.
//
//   IOS_BUNDLE_ID          the app's bundle id (default com.ahwa.boardbattles)
//   APPLE_SANDBOX=0        refuse sandbox (test) purchases. They are accepted by default: Apple's reviewers and
//                          TestFlight testers buy in the sandbox, against this same server.
import crypto from 'node:crypto';
import { NO_ADS, packById } from '../shared/gifts';
import { SEASON_PASS, boostPackById } from '../shared/season';
import { itemPackById, VIP } from '../shared/shop';
import type { Verified, Refused } from './billing';

/** Apple Root CA - G3, SHA-256. */
const APPLE_ROOT_G3 = '63343ABFB89A6A03EBB57E9B3F5FA7BE7C4F5C756F3017B3A8C488C3653E9179';
// the certificate marks (OIDs) Apple puts on the App Store's signing certificate and its intermediate
const LEAF_OID = Buffer.from('060a2a864886f76364060b01', 'hex');       // 1.2.840.113635.100.6.11.1
const INTERMEDIATE_OID = Buffer.from('060a2a864886f76364060201', 'hex'); // 1.2.840.113635.100.6.2.1

/** The purchase's account mark: a UUID made from the player id's MD5 (StoreKit's appAccountToken is a UUID). */
export function appAccountToken(uid: string) {
  const h = crypto.createHash('md5').update(uid).digest('hex');
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`;
}

export interface AppleTransaction {
  transactionId: string; originalTransactionId?: string; bundleId: string; productId: string; type?: string;
  appAccountToken?: string; expiresDate?: number; revocationDate?: number; environment?: string; signedDate?: number;
}

/** The payload of an Apple-signed JWS, or null when the signature or the certificate chain is wrong. */
export function verifyAppleJws(jws: string, roots = [APPLE_ROOT_G3]): AppleTransaction | null {
  try {
    const [h, p, s] = jws.split('.');
    if (!h || !p || !s) return null;
    const head = JSON.parse(Buffer.from(h, 'base64url').toString('utf8')) as { alg?: string; x5c?: string[] };
    if (head.alg !== 'ES256' || !Array.isArray(head.x5c) || head.x5c.length < 3) return null;
    const [leaf, mid, root] = head.x5c.slice(0, 3).map(c => new crypto.X509Certificate(Buffer.from(c, 'base64')));
    if (!roots.includes(root.fingerprint256.replace(/:/g, '').toUpperCase())) return null;
    if (!root.verify(root.publicKey) || !mid.verify(root.publicKey) || !leaf.verify(mid.publicKey)) return null;
    if (!leaf.raw.includes(LEAF_OID) || !mid.raw.includes(INTERMEDIATE_OID)) return null;
    const ok = crypto.verify('sha256', Buffer.from(`${h}.${p}`), { key: leaf.publicKey, dsaEncoding: 'ieee-p1363' }, Buffer.from(s, 'base64url'));
    if (!ok) return null;
    const body = JSON.parse(Buffer.from(p, 'base64url').toString('utf8')) as AppleTransaction;
    // the certificates were valid when Apple signed it
    const at = body.signedDate ?? Date.now();
    for (const c of [leaf, mid]) if (at < Date.parse(c.validFrom) || at > Date.parse(c.validTo)) return null;
    return body;
  } catch { return null; }
}

export class AppStoreBilling {
  constructor(private cfg: { bundleId: string; sandbox: boolean; testMode?: boolean; roots?: string[] }) {}
  /** Always on: checking Apple's signature needs no key. */
  get enabled() { return true; }

  /** Is `jws` a real, paid purchase of `product` by player `uid`, with this `token` ("apple:<transactionId>")? */
  async verify(uid: string, product: string, token: string, jws: string): Promise<Verified | Refused> {
    const boost = boostPackById(product) ?? itemPackById(product);
    const pack = packById(product) ?? (product === SEASON_PASS.id || boost ? { coins: 0 } : undefined), sub = product === NO_ADS.id || product === VIP.id;
    if (!pack && !sub) return { ok: false, code: 'bad_product' };
    if (!jws || jws.length > 20_000) return { ok: false, code: 'bad_purchase' };
    if (this.cfg.testMode && jws.startsWith('test:')) {
      return { ok: true, coins: pack?.coins ?? 0, until: sub ? Date.now() + NO_ADS.days * 86_400_000 : 0, orderId: null };
    }
    const t = verifyAppleJws(jws, this.cfg.roots);
    if (!t) return { ok: false, code: 'bad_purchase' };
    if (t.bundleId !== this.cfg.bundleId || t.productId !== product || token !== 'apple:' + t.transactionId) return { ok: false, code: 'bad_purchase' };
    if (t.environment === 'Sandbox' && !this.cfg.sandbox) return { ok: false, code: 'bad_purchase' };
    if (t.revocationDate) return { ok: false, code: 'bad_purchase' };
    if (t.appAccountToken && t.appAccountToken.toLowerCase() !== appAccountToken(uid)) return { ok: false, code: 'wrong_account' };
    if (sub) {
      const until = t.expiresDate ?? 0;
      if (until <= Date.now()) return { ok: false, code: 'expired' };
      return { ok: true, coins: 0, until, orderId: t.transactionId };
    }
    return { ok: true, coins: pack!.coins, until: 0, orderId: t.transactionId };
  }
}
