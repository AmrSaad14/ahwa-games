// Facebook login, the web way (like Google and Apple: no Facebook SDK in the app, no key hashes): the app opens
// /auth/facebook/start in the phone's browser, Facebook sends the player back to /auth/facebook/callback, and the
// server hands the app a one-time ticket through the ahwagames:// link.
//
// Only the public profile is asked for (the Facebook id, first name and profile picture): no email, no friends,
// no posting. The picture is copied to our server (Facebook's own picture links stop working after a while).
// Needs, on developers.facebook.com (the app 1547863203850153):
//   - the Facebook Login product, with https://YOUR-SERVER/auth/facebook/callback as a valid OAuth redirect URI
//   - the app in Live mode (in Development only the app's own people can log in)
//   - FACEBOOK_APP_SECRET in the server's settings (App settings → Basic → App secret; never in the game)
import crypto from 'node:crypto';

export interface FacebookConfig { appId: string; appSecret: string; publicUrl: string; appScheme: string; api?: string; /** tests: a stand-in picture server */ picHost?: string }
export interface FacebookProfile { sub: string; name: string | null; photo?: Buffer | null }

const VERSION = 'v21.0';

export class FacebookSignIn {
  private states = new Map<string, { to: 'app' | 'web'; exp: number }>();
  private tickets = new Map<string, FacebookProfile & { exp: number }>();
  constructor(private cfg: FacebookConfig) {}

  get enabled() { return !!(this.cfg.appId && this.cfg.appSecret && this.cfg.publicUrl); }
  private get redirectUri() { return this.cfg.publicUrl.replace(/\/$/, '') + '/auth/facebook/callback'; }
  private get graph() { return (this.cfg.api || 'https://graph.facebook.com') + '/' + VERSION; }

  startUrl(to: 'app' | 'web'): string {
    const state = crypto.randomBytes(18).toString('base64url');
    this.sweep();
    this.states.set(state, { to, exp: Date.now() + 10 * 60_000 });
    const q = new URLSearchParams({ client_id: this.cfg.appId, redirect_uri: this.redirectUri, response_type: 'code', scope: 'public_profile', state });
    return `https://www.facebook.com/${VERSION}/dialog/oauth?` + q;
  }

  /** Facebook sent the player back: trade the code (with our secret) for a token, then ask who it is. */
  async callback(code: string, state: string): Promise<{ to: 'app' | 'web'; ticket: string }> {
    const st = this.states.get(state);
    this.states.delete(state);
    if (!st || st.exp < Date.now()) throw new Error('expired');
    const q = new URLSearchParams({ client_id: this.cfg.appId, client_secret: this.cfg.appSecret, redirect_uri: this.redirectUri, code });
    const r = await fetch(this.graph + '/oauth/access_token?' + q, { signal: AbortSignal.timeout(10_000) });
    const tok = await r.json().catch(() => ({})) as { access_token?: string; error?: { message?: string } };
    if (!r.ok || !tok.access_token) throw new Error('facebook token: ' + (tok.error?.message || r.status));
    // appsecret_proof: the token only works together with our secret
    const proof = crypto.createHmac('sha256', this.cfg.appSecret).update(tok.access_token).digest('hex');
    const me = await fetch(this.graph + '/me?' + new URLSearchParams({ fields: 'id,first_name,picture.width(256).height(256){url,is_silhouette}', access_token: tok.access_token, appsecret_proof: proof }), { signal: AbortSignal.timeout(10_000) });
    const p = await me.json().catch(() => ({})) as { id?: string; first_name?: string; picture?: { data?: { url?: string; is_silhouette?: boolean } } };
    if (!me.ok || typeof p.id !== 'string' || !/^\d{1,30}$/.test(p.id)) throw new Error('facebook me: ' + me.status);
    // their profile picture (not Facebook's grey figure for people without one); sign-in goes on without it if it fails
    const pic = p.picture?.data;
    const photo = pic && !pic.is_silhouette && typeof pic.url === 'string' ? await this.picture(pic.url).catch(() => null) : null;
    const ticket = crypto.randomBytes(24).toString('base64url');
    this.tickets.set(ticket, { sub: p.id, name: typeof p.first_name === 'string' ? p.first_name : null, photo, exp: Date.now() + 5 * 60_000 });
    return { to: st.to, ticket };
  }

  /** Downloads a profile picture from Facebook's picture servers: a JPEG of at most 300 KB, or null. */
  private async picture(url: string): Promise<Buffer | null> {
    const ok = (u: string) => { try { const h = new URL(u); return this.cfg.picHost ? h.host === this.cfg.picHost : h.protocol === 'https:' && (/(^|\.)fbcdn\.net$/.test(h.hostname) || /(^|\.)fbsbx\.com$/.test(h.hostname)); } catch { return false; } };
    if (!ok(url)) return null;
    const r = await fetch(url, { signal: AbortSignal.timeout(10_000) });
    if (!r.ok || !ok(r.url || url) || Number(r.headers.get('content-length') ?? 0) > 300_000) return null;
    const b = Buffer.from(await r.arrayBuffer());
    return b.length >= 500 && b.length <= 300_000 && b[0] === 0xff && b[1] === 0xd8 && b[2] === 0xff ? b : null;
  }

  /** Tests: a ticket as if Facebook had signed this person in. */
  testTicket(p: FacebookProfile) { const t = crypto.randomBytes(24).toString('base64url'); this.tickets.set(t, { ...p, exp: Date.now() + 60_000 }); return t; }

  take(ticket: unknown): FacebookProfile | null {
    const t = this.tickets.get(String(ticket ?? ''));
    if (!t) return null;
    this.tickets.delete(String(ticket));
    return t.exp > Date.now() ? { sub: t.sub, name: t.name, photo: t.photo ?? null } : null;
  }

  appLink(ticket: string) { return `${this.cfg.appScheme}://auth?ticket=${encodeURIComponent(ticket)}`; }
  webLink(ticket: string) { return this.cfg.publicUrl.replace(/\/$/, '') + '/?ticket=' + encodeURIComponent(ticket); }

  private sweep() {
    const now = Date.now();
    if (this.states.size > 5000) for (const [k, v] of this.states) if (v.exp < now) this.states.delete(k);
    if (this.tickets.size > 5000) for (const [k, v] of this.tickets) if (v.exp < now) this.tickets.delete(k);
  }
}
