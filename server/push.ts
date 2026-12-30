// Push notifications: Firebase Cloud Messaging (FCM HTTP v1) for Android phones, Apple's push service (APNs) for
// iPhones (their tokens are kept as "apns:<hex>"), and the twice-daily "come and play" reminders.
//
//   FIREBASE_SERVICE_ACCOUNT  the Firebase project's service account key (JSON, or the same JSON base64-encoded):
//                             Firebase console → Project settings → Service accounts → Generate new private key
//   APNS_KEY, APNS_KEY_ID     an Apple key with "Apple Push Notifications service" (the .p8 file's text, or base64)
//                             and its id (developer.apple.com → Keys). Without them: the Sign in with Apple key
//                             (APPLE_PRIVATE_KEY, APPLE_KEY_ID), when that key has push turned on too.
//   APNS_TEAM_ID              the Apple team id (default APPLE_TEAM_ID); APNS_TOPIC the bundle id
//                             (default com.ahwa.boardbattles); APNS_SANDBOX=1 for builds run from Xcode
//   PUSH_TIMES                when the reminders go out, Cairo time (default "14:00,20:00")
//   PUSH_TZ                   the time zone of PUSH_TIMES (default Africa/Cairo)
//   DAILY_PUSH_TIME           when signed-in players who haven't collected today's daily reward are reminded
//                             (default "18:00"; empty: no daily-reward reminder)
//
// Free hosts that sleep when nobody plays can't run a clock: point any free cron service (cron-job.org, for
// example) at PUBLIC_URL/api/cron/push?key=ADMIN_KEY every 15 minutes; it wakes the server and sends any reminder
// that is due. A reminder is sent at most once per time slot, even across restarts.
import { prayerOn, prayerTimes, PRAYERS, PRAYER_TEXT } from './prayer';
import crypto from 'node:crypto';
import http2 from 'node:http2';
import type { Store } from './db';

interface ServiceAccount { client_email: string; private_key: string; project_id: string }
export interface ApnsConfig { key: string; keyId: string; teamId: string; topic: string; sandbox?: boolean; host?: string }
const b64url = (b: Buffer | string) => Buffer.from(b).toString('base64').replace(/=+$/, '').replace(/\+/g, '-').replace(/\//g, '_');

/** The reminder texts, a different one each time (Arabic and English). */
const REMINDERS: { ar: [string, string]; en: [string, string] }[] = [
  { ar: ['القهوة مستنياك ☕', 'الترابيزة جاهزة والعيال مستنيين… العب دور واكسب كوينز'], en: ['The café is waiting ☕', 'The table is set and the regulars are waiting. Play a round and win coins'] },
  { ar: ['مكافأتك اليومية مستنياك 🎁', 'ادخل خد كوينز النهارده'], en: ['Your daily bonus is waiting 🎁', 'Come and grab today\'s free coins'] },
  { ar: ['دور دومينو؟ 🁣', 'عم فتحي بيقول محدش يقدر يغلبه… وريه'], en: ['A round of dominoes? 🁣', 'Am Fathi says nobody can beat him. Show him'] },
  { ar: ['طاولة على السريع 🎲', 'ارمي الزهر واكسب كوينز'], en: ['A quick game of tawla 🎲', 'Roll the dice and win coins'] },
  { ar: ['الشلة مستنياك 🃏', 'ادخل العب دور لودو مع صحابك'], en: ['Your friends are waiting 🃏', 'Jump in for a round of ludo'] },
  { ar: ['الكابتن سامي عايز ماتش شطرنج ♟️', 'ادخل العب ماتش سريع'], en: ['Captain Samy wants a chess match ♟️', 'Jump in for a quick game'] },
];

/** What happened to a dashboard push: phones it was for, sent, gone (the app was removed), failed, still sending. */
export interface PushResult { phones: number; sent: number; gone: number; failed: number; pending: boolean; error: string }

export class Push {
  private sa: ServiceAccount | null = null;
  private token: { value: string; until: number } | null = null;
  private times: string[];
  private dailyTime: string;
  private tz: string;
  private running = false;

  private apns: ApnsConfig | null = null;
  private apnsKey: crypto.KeyObject | null = null;
  private apnsJwt: { value: string; at: number } | null = null;
  private apnsSession: http2.ClientHttp2Session | null = null;

  constructor(private store: Store, cfg: { serviceAccount: string; times: string; tz: string; dailyTime?: string; apns?: ApnsConfig }) {
    if (cfg.apns?.key && cfg.apns.keyId && cfg.apns.teamId) {
      const k = cfg.apns.key.trim();
      try { this.apnsKey = crypto.createPrivateKey(k.includes('BEGIN') ? k.replace(/\\n/g, '\n') : Buffer.from(k, 'base64').toString('utf8')); this.apns = cfg.apns; }
      catch { console.error('[push] APNS_KEY is not a valid .p8 key'); }
    }
    const raw = cfg.serviceAccount.trim();
    if (raw) {
      try { this.sa = JSON.parse(raw.startsWith('{') ? raw : Buffer.from(raw, 'base64').toString('utf8')) as ServiceAccount; }
      catch { console.error('[push] FIREBASE_SERVICE_ACCOUNT is not valid JSON'); }
    }
    this.times = cfg.times.split(',').map(s => s.trim()).filter(s => /^\d{1,2}:\d{2}$/.test(s));
    this.tz = cfg.tz;
    const d = (cfg.dailyTime ?? '18:00').trim();
    this.dailyTime = /^\d{1,2}:\d{2}$/.test(d) ? d : '';
  }
  get enabled() { return !!this.sa || !!this.apns; }
  get apnsOn() { return !!this.apns; }
  /** Closes the connection to Apple (shutting down). */
  close() { this.apnsSession?.close(); this.apnsSession = null; }

  /** The token Apple's push service wants: a JWT signed with the .p8 key, made again every 50 minutes. */
  private apnsToken(): string {
    if (this.apnsJwt && Date.now() - this.apnsJwt.at < 50 * 60_000) return this.apnsJwt.value;
    const a = this.apns!, now = Math.floor(Date.now() / 1000);
    const data = `${b64url(JSON.stringify({ alg: 'ES256', kid: a.keyId }))}.${b64url(JSON.stringify({ iss: a.teamId, iat: now }))}`;
    const sig = crypto.sign('sha256', Buffer.from(data), { key: this.apnsKey!, dsaEncoding: 'ieee-p1363' });
    this.apnsJwt = { value: `${data}.${b64url(sig)}`, at: Date.now() };
    return this.apnsJwt.value;
  }

  /** One notification to an iPhone through APNs (HTTP/2). False when the phone's token is gone. */
  private sendApns(token: string, title: string, body: string, data: Record<string, string>): Promise<boolean> {
    const a = this.apns!;
    const host = a.host ?? (a.sandbox ? 'https://api.sandbox.push.apple.com' : 'https://api.push.apple.com');
    if (!this.apnsSession || this.apnsSession.closed || this.apnsSession.destroyed) {
      this.apnsSession = http2.connect(host);
      this.apnsSession.on('error', () => { this.apnsSession = null; });
      this.apnsSession.unref();
    }
    const device = token.slice(5);
    return new Promise((resolve, reject) => {
      const req = this.apnsSession!.request({
        ':method': 'POST', ':path': `/3/device/${device}`, authorization: `bearer ${this.apnsToken()}`,
        'apns-topic': a.topic, 'apns-push-type': 'alert', 'apns-priority': '10', 'content-type': 'application/json',
      });
      let status = 0, text = '';
      req.setTimeout(15_000, () => { req.close(); reject(new Error('APNs timeout')); });
      req.on('response', h => { status = Number(h[':status']); });
      req.on('data', c => { text += c; });
      req.on('end', () => {
        if (status === 200) return resolve(true);
        if (status === 410 || /BadDeviceToken|Unregistered|DeviceTokenNotForTopic/.test(text)) { this.store.dropPushToken(token); return resolve(false); }
        reject(new Error(`APNs ${status}: ${text.slice(0, 200)}`));
      });
      req.on('error', reject);
      req.end(JSON.stringify({ aps: { alert: { title, body }, sound: 'default' }, ...data }));
    });
  }

  private async accessToken(): Promise<string> {
    if (this.token && this.token.until > Date.now() + 60_000) return this.token.value;
    const sa = this.sa!, now = Math.floor(Date.now() / 1000);
    const head = b64url(JSON.stringify({ alg: 'RS256', typ: 'JWT' }));
    const body = b64url(JSON.stringify({ iss: sa.client_email, scope: 'https://www.googleapis.com/auth/firebase.messaging', aud: 'https://oauth2.googleapis.com/token', iat: now, exp: now + 3600 }));
    const sig = b64url(crypto.createSign('RSA-SHA256').update(`${head}.${body}`).sign(sa.private_key));
    const r = await fetch('https://oauth2.googleapis.com/token', {
      method: 'POST', headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      body: new URLSearchParams({ grant_type: 'urn:ietf:params:oauth:grant-type:jwt-bearer', assertion: `${head}.${body}.${sig}` }),
    });
    const j = await r.json() as { access_token?: string; expires_in?: number; error?: string };
    if (!j.access_token) throw new Error('Google token: ' + (j.error || r.status));
    this.token = { value: j.access_token, until: Date.now() + (j.expires_in ?? 3600) * 1000 };
    return j.access_token;
  }

  /** Sends one notification. Returns false when the phone's token is gone (the app was removed): it is forgotten. */
  async send(token: string, title: string, body: string, data: Record<string, string> = {}): Promise<boolean> {
    if (token.startsWith('apns:')) return this.apns ? this.sendApns(token, title, body, data) : false;
    if (!this.sa) return false;
    const r = await fetch(`https://fcm.googleapis.com/v1/projects/${encodeURIComponent(this.sa.project_id)}/messages:send`, {
      method: 'POST',
      headers: { Authorization: `Bearer ${await this.accessToken()}`, 'Content-Type': 'application/json' },
      body: JSON.stringify({ message: {
        token, notification: { title, body }, data,
        android: { priority: 'high', notification: { channel_id: 'reminders', sound: 'default' } },
      } }),
    });
    if (r.ok) return true;
    const text = await r.text().catch(() => '');
    if (r.status === 404 || /UNREGISTERED|INVALID_ARGUMENT.*token|registration-token-not-registered/i.test(text)) { this.store.dropPushToken(token); return false; }
    throw new Error(`FCM ${r.status}: ${text.slice(0, 200)}`);
  }

  /** A message to every phone of one player (cash-out paid, for example). */
  async toUser(uid: string, ar: [string, string], en: [string, string]) {
    if (!this.enabled) return;
    for (const t of this.store.pushTokensOf(uid)) {
      const [title, body] = t.lang === 'en' ? en : ar;
      await this.send(t.token, title, body).catch(e => console.error('[push]', (e as Error).message));
    }
  }

  /** A message from the dashboard: sent now (16 at a time), and what happened to each phone counted, so the team
   *  sees whether it really went out. Waits at most `waitMs`; anything still sending after that finishes on its own. */
  async deliver(uids: string[], ar: [string, string], en: [string, string], waitMs = 25_000): Promise<PushResult> {
    const out: PushResult = { phones: 0, sent: 0, gone: 0, failed: 0, pending: false, error: '' };
    if (!this.enabled) return { ...out, error: 'push_off' };
    const jobs = uids.flatMap(u => this.store.pushTokensOf(u));
    out.phones = jobs.length;
    if (!jobs.length) return out;
    // the Google sign-in first: if the service account is wrong, say so instead of failing every phone
    if (this.sa && jobs.some(j => !j.token.startsWith('apns:'))) try { await this.accessToken(); } catch (e) { console.error('[push]', (e as Error).message); return { ...out, failed: jobs.length, error: 'google_auth' }; }
    let next = 0;
    const worker = async () => {
      while (next < jobs.length) {
        const t = jobs[next++];
        const [title, body] = t.lang === 'en' ? en : ar;
        try { if (await this.send(t.token, title, body, { kind: 'admin' })) out.sent++; else out.gone++; }
        catch (e) { out.failed++; if (!out.error) out.error = (e as Error).message.slice(0, 160); console.error('[push]', (e as Error).message); }
      }
    };
    const all = Promise.all(Array.from({ length: Math.min(16, jobs.length) }, worker));
    const done = await Promise.race([all.then(() => true), new Promise<boolean>(r => setTimeout(() => r(false), waitMs))]);
    return { ...out, pending: !done };
  }

  /** The current time slot that is due and not sent yet ("2026-10-20 14:00"), or null. Slots stay due for 3 hours. */
  private dueSlot(now = new Date(), times = this.times, key = 'push_slot_'): string | null {
    const parts = Object.fromEntries(new Intl.DateTimeFormat('en-CA', { timeZone: this.tz, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
      .formatToParts(now).map(p => [p.type, p.value]));
    const day = `${parts.year}-${parts.month}-${parts.day}`, mins = Number(parts.hour) * 60 + Number(parts.minute);
    for (const t of times) {
      const [h, m] = t.split(':').map(Number), at = h * 60 + m;
      if (mins >= at && mins < at + 180) {
        const slot = `${day} ${t}`;
        if (this.store.metaGet(key + t) !== slot) return slot;
      }
    }
    return null;
  }

  /** The daily-reward reminder: once a day, to signed-in players who haven't collected today's reward yet. */
  async dailyTick(now = new Date(), force = false): Promise<number> {
    if (!this.enabled || (!this.dailyTime && !force)) return 0;
    const slot = force ? 'now' : this.dueSlot(now, [this.dailyTime], 'push_daily_');
    if (!slot) return 0;
    if (!force) this.store.metaSet('push_daily_' + this.dailyTime, slot);
    let sent = 0;
    for (const t of this.store.dailyPushTargets(2 * 3600_000, now.getTime())) {
      const streak = t.day > 1;
      const msg: [string, string] = t.lang === 'en'
        ? ['Your daily reward is waiting 🎁', streak ? `Day ${t.day} in a row: collect it before midnight to keep your streak` : 'Open the game and collect today\'s free coins']
        : ['مكافأتك اليومية مستنياك 🎁', streak ? `اليوم ${t.day} على التوالي: خدها قبل نص الليل عشان ما تخسرش السلسلة` : 'ادخل خد كوينز النهارده ببلاش'];
      try { if (await this.send(t.token, msg[0], msg[1], { kind: 'daily' })) sent++; }
      catch (e) { console.error('[push]', (e as Error).message); }
    }
    console.log(`[push] daily reward reminder ${slot}: sent to ${sent} phones`);
    return sent;
  }

  /** At each prayer time in Cairo (a few minutes' window, once each): a notification to every phone that wants it. */
  async prayerTick(now = new Date()): Promise<number> {
    if (!this.enabled || !prayerOn()) return 0;
    const times = prayerTimes(now);
    for (const p of PRAYERS) {
      const at = times[p];
      if (now.getTime() < at || now.getTime() > at + 5 * 60_000) continue;
      const key = `push_prayer_${new Date(at).toISOString().slice(0, 10)}_${p}`;
      if (this.store.metaGet(key)) continue;
      this.store.metaSet(key, '1');   // mark first: a crash can't send it twice
      let sent = 0;
      for (const t of this.store.prayerPushTargets()) {
        const [title, body] = t.lang === 'en' ? PRAYER_TEXT[p].en : PRAYER_TEXT[p].ar;
        try { if (await this.send(t.token, title, body, { kind: 'prayer' })) sent++; }
        catch (e) { console.error('[push]', (e as Error).message); }
      }
      console.log(`[push] prayer ${p}: sent to ${sent} phones`);
      return sent;
    }
    return 0;
  }

  /** Sends the reminder if one is due. Called every minute, and by the cron URL. */
  async tick(now = new Date(), force = false): Promise<{ slot: string | null; sent: number }> {
    if (!this.enabled || this.running) return { slot: null, sent: 0 };
    if (!force) await this.dailyTick(now).catch(e => console.error('[push]', (e as Error).message));
    if (!force) await this.prayerTick(now).catch(e => console.error('[push]', (e as Error).message));
    const slot = force ? 'now' : this.dueSlot(now);
    if (!slot) return { slot: null, sent: 0 };
    this.running = true;
    if (!force) this.store.metaSet('push_slot_' + slot.split(' ')[1], slot);   // mark first: a crash can't send it twice
    let sent = 0;
    try {
      const n = Number(this.store.metaGet('push_count') || '0');
      this.store.metaSet('push_count', String(n + 1));
      const msg = REMINDERS[n % REMINDERS.length];
      // players who were in the game in the last two hours don't need reminding
      for (const t of this.store.pushTargets(2 * 3600_000)) {
        const [title, body] = t.lang === 'en' ? msg.en : msg.ar;
        try { if (await this.send(t.token, title, body, { kind: 'reminder' })) sent++; }
        catch (e) { console.error('[push]', (e as Error).message); }
      }
      console.log(`[push] reminder ${slot}: sent to ${sent} phones`);
    } finally { this.running = false; }
    return { slot, sent };
  }
}
