import path from 'node:path';

const num = (v: string | undefined, d: number) => (v && !Number.isNaN(Number(v)) ? Number(v) : d);

export const config = {
  port: num(process.env.PORT, 8080),
  host: process.env.HOST || '0.0.0.0',
  dbPath: process.env.DB_PATH || path.resolve('data/domino.db'),
  staticDir: process.env.STATIC_DIR || path.resolve('client/dist'),
  secret: process.env.SECRET || '',                       // generated and stored in the database when empty
  turnMs: num(process.env.TURN_SECONDS, 10) * 1000,              // tawla and ludo: time for a move
  dominoTurnMs: num(process.env.DOMINO_TURN_SECONDS, 20) * 1000,  // dominoes: time for a move
  botFillMs: num(process.env.BOT_FILL_SECONDS, 60) * 1000,
  nextRoundMs: num(process.env.NEXT_ROUND_SECONDS, 7) * 1000,
  botDelay: [900, 1700] as [number, number],
  // chess: each mode has its own clock (1, 3, 5 or 10 minutes); CHESS_MINUTES forces one length for all of them
  chessClockMs: process.env.CHESS_MINUTES ? num(process.env.CHESS_MINUTES, 5) * 60_000 : undefined,
  autoMoveMs: 900,
  lobbyAfterMatchMs: 25_000,
  // Voice chat: STUN finds a direct route between phones; TURN relays audio when a direct route is blocked (common on mobile data).
  stunUrls: (process.env.STUN_URLS || 'stun:stun.l.google.com:19302,stun:stun1.l.google.com:19302').split(',').map(s => s.trim()).filter(Boolean),
  turnUrls: (process.env.TURN_URLS || '').split(',').map(s => s.trim()).filter(Boolean),
  turnSecret: process.env.TURN_SECRET || '',
  adminKey: process.env.ADMIN_KEY || '',                  // lets you read player reports at /api/admin/reports?key=…
  trustProxy: process.env.TRUST_PROXY === '1',             // read client IPs from X-Forwarded-For (behind Caddy/nginx)
  maxConnectionsPerIp: num(process.env.MAX_CONNECTIONS_PER_IP, 20),
  // Rewarded ads: ADS_SSV=1 once AdMob's server-side verification calls PUBLIC_URL/ads/ssv (README → Ads)
  // (Unity's server callback only comes for rewarded videos; the app now earns coins from the skippable ad, which
  // Google Play's Families policy asks for, so the app reports the watched ad itself, once per ticket)
  adsSsv: process.env.ADS_SSV === '1',
  unityAdsSecret: process.env.UNITY_ADS_SECRET || '',
  // online games (matchmaking, rooms, invitations, the tournament) need a signed-in account; guests play the
  // computer on their phone. GUESTS_ONLINE=1 lets guests play online too (the default when not in production).
  guestsOnline: process.env.GUESTS_ONLINE ? process.env.GUESTS_ONLINE === '1' : process.env.NODE_ENV !== 'production',
  // Shop: Google Play purchases are checked with Google (server/billing.ts)
  billing: {
    serviceAccount: process.env.GOOGLE_PLAY_SERVICE_ACCOUNT || '',
    packageName: process.env.ANDROID_PACKAGE || 'com.ahwa.boardbattles',
    testMode: process.env.PURCHASES_TEST === '1',
    // App Store purchases (server/appstore.ts): checked against Apple's signature, no key needed
    iosBundleId: process.env.IOS_BUNDLE_ID || 'com.ahwa.boardbattles',
    appleSandbox: process.env.APPLE_SANDBOX !== '0',
  },
  // Push reminders with Firebase Cloud Messaging (server/push.ts)
  push: {
    serviceAccount: process.env.FIREBASE_SERVICE_ACCOUNT || '',
    times: process.env.PUSH_TIMES || '14:00,20:00',
    dailyTime: process.env.DAILY_PUSH_TIME ?? '18:00',
    tz: process.env.PUSH_TZ || 'Africa/Cairo',
    // iPhones: Apple's push service (server/push.ts); one Apple key can do both this and Sign in with Apple
    apns: {
      key: process.env.APNS_KEY || process.env.APPLE_PRIVATE_KEY || '',
      keyId: process.env.APNS_KEY_ID || process.env.APPLE_KEY_ID || '',
      teamId: process.env.APNS_TEAM_ID || process.env.APPLE_TEAM_ID || '',
      topic: process.env.APNS_TOPIC || process.env.IOS_BUNDLE_ID || 'com.ahwa.boardbattles',
      sandbox: process.env.APNS_SANDBOX === '1',
    },
  },
  // Support messages from the app ("Contact support" in settings) are kept on the server and e-mailed (server/mail.ts)
  support: {
    to: process.env.SUPPORT_EMAIL || 'amrsaadamer14@gmail.com',
    smtp: {
      host: process.env.SMTP_HOST || '', port: num(process.env.SMTP_PORT, 465),
      user: process.env.SMTP_USER || '', pass: process.env.SMTP_PASS || '', from: process.env.MAIL_FROM || '',
    },
  },
  // Hosts that wipe the disk on restart (free plans): back the database up to a private GitHub repo (server/backup.ts)
  backup: {
    repo: process.env.BACKUP_GITHUB_REPO || '',
    token: process.env.BACKUP_GITHUB_TOKEN || '',
    minutes: num(process.env.BACKUP_MINUTES, 3),
    api: process.env.BACKUP_GITHUB_API || undefined,          // tests only: a stand-in for api.github.com / uploads.github.com
  },
  // Sign-in (see README → Sign-in with Google and a mobile number)
  login: {
    publicUrl: process.env.PUBLIC_URL || 'https://qimma-labs.com/boardbattles',   // https address players reach this server on (sign-in comes back here)
    appScheme: process.env.APP_SCHEME || 'ahwagames',
    appName: process.env.APP_NAME || 'Board Battles',
    googleClientId: process.env.GOOGLE_CLIENT_ID || '',
    googleClientSecret: process.env.GOOGLE_CLIENT_SECRET || '',
    // Sign in with Apple (server/apple.ts)
    appleServiceId: process.env.APPLE_SERVICE_ID || '',
    appleTeamId: process.env.APPLE_TEAM_ID || '',
    appleKeyId: process.env.APPLE_KEY_ID || '',
    applePrivateKey: process.env.APPLE_PRIVATE_KEY || '',
    // Facebook login (server/facebook.ts): the app id is public; the secret only ever lives here
    facebookAppId: process.env.FACEBOOK_APP_ID || '1547863203850153',
    facebookAppSecret: process.env.FACEBOOK_APP_SECRET || '',
    sms: (process.env.SMS_PROVIDER || '') as 'twilio' | 'http' | 'console' | '',
    twilioSid: process.env.TWILIO_ACCOUNT_SID || '',
    twilioToken: process.env.TWILIO_AUTH_TOKEN || '',
    twilioVerifySid: process.env.TWILIO_VERIFY_SID || '',
    smsHttpUrl: process.env.SMS_HTTP_URL || '',
    smsHttpToken: process.env.SMS_HTTP_TOKEN || '',
    defaultCountry: process.env.DEFAULT_COUNTRY_CODE || '20',
  },
};
