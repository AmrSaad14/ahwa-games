// The public pages Google Play asks for: the privacy policy (/privacy), the terms of use (/terms), and a page
// to ask for an account to be deleted without the app (/delete-account). Arabic and English on each page.
// The deletion form files a support message (read at /admin/support); in the app, Settings → Delete my account
// deletes at once.

const STYLE = `body{margin:0;background:#1b120c;color:#f4e6c8;font:16px/1.65 system-ui,-apple-system,"Segoe UI",sans-serif}
main{max-width:760px;margin:0 auto;padding:28px 20px 60px}h1{color:#f3cd62;font-size:28px;margin:0 0 4px}h2{color:#f3cd62;font-size:19px;margin:28px 0 6px}
.sub{opacity:.7;font-size:14px}.ar{direction:rtl;text-align:right;border-top:1px solid rgba(243,205,98,.25);margin-top:36px;padding-top:12px}
a{color:#f3cd62}ul{padding-inline-start:22px}nav{display:flex;gap:16px;margin-bottom:18px;font-size:14px}
form{display:grid;gap:10px;margin-top:14px}input,textarea{font:inherit;padding:10px 12px;border-radius:10px;border:1px solid rgba(243,205,98,.35);background:#2a1c13;color:#fff}
button{font:inherit;font-weight:700;padding:12px;border:0;border-radius:10px;background:#f3cd62;color:#1b120c;cursor:pointer}.ok{color:#8fd19e;font-weight:700}`;

function page(title: string, body: string): string {
  return `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>${title} · Board Battles</title><style>${STYLE}</style></head><body><main>
<nav><a href="privacy">Privacy</a><a href="terms">Terms</a><a href="prize-rules">Monthly prize</a><a href="delete-account">Delete account</a></nav>${body}</main></body></html>`;
}

const UPDATED = '19 November 2026';

/** The monthly prizes right now (the dashboard's settings). */
export interface PrizeTerms { enabled: boolean; egp: number; claimDays?: number; minGames?: number }
const fmt = (n: number) => n.toLocaleString('en');

export function privacyPage(c?: PrizeTerms): string {
  return page('Privacy policy', `
<h1>Privacy policy</h1><div class="sub">Board Battles, by Qimma Labs · last updated ${UPDATED}</div>
<h2>What we keep</h2><ul>
<li><b>Your game account:</b> a player id the app makes on first start, the name and character you choose, your coins, level, ratings, game results, skins, friends, missions and season progress.</li>
<li><b>If you sign in:</b> with Google, your Google account id, name and e-mail; with Apple, your Apple id (and e-mail if you share it); with Facebook, your Facebook id for this app, your first name and your profile picture (shown as your picture in the game; nothing else: no e-mail, friends list or posts, and we never post anything); with Google Play Games, your Play Games player id and name; with a mobile number, that number.</li>
<li><b>Purchases:</b> what you bought on Google Play and its order number, to credit it once. We never see your card or payment details.</li>
<li><b>Your picture:</b> if you put one up, the picture you choose from your phone with Android's photo picker. The app makes it a small square and saves it again, so nothing else from the file (like where or when it was taken) is sent. Other players see it on your player card, tables and leaderboards. You can take it down any time (Profile → Change picture); it's deleted with your account, and pictures other players report are taken down. The app can't see the other photos on your phone.</li>
<li><b>Messages to support</b> and reports you send about other players, with your player id.</li>
<li><b>Notifications:</b> your device's push token, if you allow reminders.</li>
<li><b>Your governorate:</b> if you allow it, your phone's rough location (city-sized) is used once to find your governorate for its ranking; we keep the governorate, not the location.</li>
${c?.enabled ? '<li><b>Monthly prize:</b> if you win it, the Vodafone Cash or InstaPay number you give us, the amount and the date, to pay you and keep a record.</li>' : ''}</ul>
<h2>What we don't keep</h2><ul><li>Voice chat goes directly between the players' phones (or through our relay when a direct route is blocked); it is never recorded.</li>
<li>Table chat is quick phrases and emojis, not stored after the game.</li><li>We don't sell your data and don't use it for anything but running the game.</li></ul>
<h2>Services we use</h2><ul>
<li><b>Google Play</b> (purchases, the install referrer for invite codes), <b>Unity Ads</b> (ads, which may be personalised: Unity uses your device's advertising id, device information and approximate location from your IP address to choose, deliver and measure ads; you can reset or delete the advertising id, or opt out of personalised ads, in your phone's Google settings → Ads, see <a href="https://unity.com/legal/game-player-and-app-user-privacy-policy">Unity's privacy policy</a>), <b>Firebase Cloud Messaging</b> (reminders), <b>Meta app events</b> (to measure our ads on Facebook and Instagram: Meta receives that the app was installed and opened, purchases made through Google Play, and game milestones such as finishing the guide, signing in or reaching a new level, with device information such as the model and system version; never your name, email, messages or the advertising id; see <a href="https://www.facebook.com/privacy/policy/">the Meta privacy policy</a>).</li>
<li><b>Google</b>, <b>Google Play Games</b>, <b>Facebook</b> and <b>Apple</b> sign-in, and an SMS provider for mobile-number codes, only when you choose them.</li></ul>
<h2>How long</h2><p>As long as your account exists. Delete it any time: in the app, Settings → Delete my account, or on the <a href="delete-account">delete-account page</a>. Everything above is removed; purchase records the law requires us to keep are kept for that time only.</p>
<h2>Children</h2><p>Board Battles is for players 16 and over. Ads can be closed. We collect only what the game needs to work (above); signing in, notifications, the microphone and the governorate are all optional. ${c?.enabled ? 'Monthly cash prizes are for adults (18+) living in Egypt: a prize number must be given by someone 18 or over or by a parent. ' : ''}Coins can't be cashed out. A parent can ask us to delete a child's account at any time on the <a href="delete-account">delete-account page</a> or through Settings → Contact support.</p>
<h2>Contact</h2><p>In the app: Settings → Contact support.</p>
<div class="ar"><h1>سياسة الخصوصية</h1>
<h2>بنحتفظ بإيه</h2><ul><li>حسابك في اللعبة: رقم اللاعب، الاسم والشخصية، الكوينز، المستوى، النتايج، السكينز، الصحاب، المهام والموسم.</li>
<li>لو سجلت دخول: بجوجل (رقم الحساب والاسم والإيميل)، بأبل (رقم الحساب، والإيميل لو شاركته)، بفيسبوك (رقم حسابك في اللعبة واسمك الأول وصورة البروفايل اللي بتبقى صورتك في اللعبة، من غير إيميل ولا أصحاب ولا منشورات، وعمرنا ما بننشر حاجة)، بـ Play Games (رقم اللاعب واسمه)، أو برقم الموبايل.</li>
<li>المشتريات من Google Play ورقم الطلب، عشان تتحسب مرة واحدة. عمرنا ما بنشوف بيانات الكارت.</li>
<li>صورتك لو حطيت واحدة: الصورة اللي بتختارها من موبايلك. اللعبة بتصغرها وتحفظها من جديد، فمفيش أي حاجة تانية من الملف بتتبعت (زي مكان أو وقت التصوير). اللاعيبة بيشوفوها على كارتك وعلى الترابيزة وفي الترتيب. تقدر تشيلها في أي وقت، وبتتمسح مع حسابك، والصور اللي بيتبلغ عنها بتتشال. اللعبة مش بتشوف باقي صور موبايلك.</li>
<li>رسايل الدعم والبلاغات، وتوكن الإشعارات لو سمحت بيها.</li>${c?.enabled ? '<li>لو كسبت جايزة الشهر: رقم فودافون كاش أو إنستاباي اللي بتكتبه، عشان نحولك ونحتفظ بسجل.</li>' : ''}</ul>
<h2>مش بنحتفظ بـ</h2><ul><li>الكلام الصوتي مش بيتسجل. شات الترابيزة مش بيتخزن. مش بنبيع بياناتك.</li></ul>
<h2>خدمات بنستخدمها</h2><ul><li>Google Play، Unity Ads للإعلانات (ممكن تبقى مخصصة: Unity بتستخدم معرّف الإعلانات بتاع موبايلك ومعلومات الجهاز والمكان التقريبي من الـ IP عشان تختار الإعلانات؛ تقدر تمسح المعرّف أو توقف الإعلانات المخصصة من إعدادات جوجل في موبايلك ← الإعلانات)، Firebase للإشعارات، أحداث تطبيقات Meta عشان نقيس إعلاناتنا على فيسبوك وإنستجرام (تثبيت اللعبة وفتحها، والشراء من Google Play، وإنجازات زي خلصت الشرح أو مستوى جديد، مع نوع الموبايل ونظامه، من غير اسمك أو إيميلك أو رسايلك أو معرّف الإعلانات)، وتسجيل الدخول بجوجل أو Play Games أو فيسبوك أو أبل أو الموبايل لو اخترته.</li>
<li>لو سمحت: موقعك التقريبي مرة واحدة عشان نعرف محافظتك (بنحتفظ بالمحافظة بس).</li></ul>
<h2>الأطفال</h2><p>اللعبة لسن ١٦ سنة وأكبر. جوايز الفلوس للكبار (١٨ سنة وأكبر) أو ولي الأمر.</p>
<h2>امسح حسابك</h2><p>من اللعبة: الإعدادات ← امسح حسابي، أو من <a href="delete-account">صفحة مسح الحساب</a>.</p></div>`);
}

export function termsPage(c?: PrizeTerms): string {
  return page('Terms of use', `
<h1>Terms of use</h1><div class="sub">Board Battles, by Qimma Labs · last updated ${UPDATED}</div>
<ul><li>Board Battles is a game for fun. Coins can't be sold or traded between players.</li>
<li><b>Coins have no money value</b>: they can't be bought, sold or cashed out.</li>
${c?.enabled ? `<li><b>Monthly prize:</b> each month the first player of the month's prize race wins ${fmt(c.egp)} EGP, paid by Vodafone Cash or InstaPay within 24 hours of giving the number in the game. Free to enter; nothing bought counts. The full official rules are on the <a href="prize-rules">monthly prize page</a>. Google and Apple are not sponsors of the prize and are not involved in it in any way.</li>` : ''}
<li>Coins can't be bought. Purchases (the season pass, which unlocks skins, and the no-ads plan, a monthly subscription you can cancel any time in Google Play) are digital items for the game, sold through Google Play under its refund rules.</li>
<li>Be decent: no cheating, no abuse in names, pictures or chat, no harassment. Your picture must be one you're allowed to use, with nothing offensive, sexual, violent or someone else's private details. Players others report are muted automatically, and we may close accounts that break these rules.</li>
<li>One account per player. Don't use bots or modified apps.</li>
<li>The game is provided as it is; we do our best to keep it running but can't promise it never stops. We may change or end features and seasons.</li>
<li>You must be 16 or over to play.</li></ul>
<div class="ar"><h1>شروط الاستخدام</h1><ul>
<li>بورد باتلز لعبة للتسلية. الكوينز مش بتتباع ولا بتتبادل بين اللاعيبة.</li>
<li><b>الكوينز ملهاش قيمة فلوس</b>: مش بتتشترى ولا بتتباع ولا بتتسحب.</li>
${c?.enabled ? `<li><b>جايزة الشهر:</b> كل شهر الأول في سباق جايزة الشهر بيكسب ${fmt(c.egp)} جنيه على فودافون كاش أو إنستاباي، بتتحول خلال ٢٤ ساعة من كتابة الرقم في اللعبة. الاشتراك ببلاش ومفيش حاجة بتتشترى بتفرق. القواعد الكاملة في <a href="prize-rules">صفحة جايزة الشهر</a>. جوجل وأبل مش راعيين للجايزة ومالهمش أي علاقة بيها.</li>` : ''}
<li>الكوينز مش بتتباع. المشتريات (الموسم المميز بيفتح سكينز، واشتراك "بدون إعلانات" الشهري اللي تقدر تلغيه في أي وقت من Google Play) حاجات رقمية جوه اللعبة، بتتباع من خلال Google Play وبقواعد الاسترجاع بتاعته.</li>
<li>خليك محترم: ممنوع الغش والشتيمة والمضايقة، والصورة لازم تكون من حقك ومفيهاش حاجة مسيئة أو خادشة أو عنيفة أو بيانات حد تاني. اللي بيتبلغ عنه بيتكتم، وممكن نقفل الحساب اللي بيكسر القواعد.</li>
<li>حساب واحد لكل لاعب، وممنوع البوتات والنسخ المعدلة. لازم يكون عندك ١٦ سنة أو أكتر.</li></ul></div>`);
}

/** The monthly money prize's official rules (Arabic and English), linked from the game and the terms. */
export function prizeRulesPage(c?: PrizeTerms): string {
  const egp = fmt(c?.egp ?? 1000), days = c?.claimDays ?? 30, min = c?.minGames ?? 30;
  return page('Monthly prize rules', `
<h1>Monthly prize: official rules</h1><div class="sub">Board Battles, by Qimma Labs · last updated ${UPDATED_PRIZE}${c?.enabled ? '' : ' · <b>the prize is paused right now</b>'}</div>
<h2>The prize</h2><ul><li>Every calendar month (Cairo time), <b>one player</b> wins <b>${egp} EGP</b>: the first of that month's prize race.</li>
<li>Paid by <b>Vodafone Cash</b> or <b>InstaPay</b> to the mobile number the winner gives in the game, <b>within 24 hours</b> of giving it.</li></ul>
<h2>Free to enter: nothing bought counts</h2><ul><li>Everyone who plays online is in the race automatically. There is no entry fee.</li>
<li>Points come only from playing: <b>3 points for a win, 1 point for a finished game</b>, in online matchmade games (Play now, and tournaments).</li>
<li>Coins, coin doublers, the season pass, VIP, skins and every other purchase add no points and give no advantage in the race.</li>
<li>Games in private rooms with friends don't count, and neither do practice games against the computer.</li></ul>
<h2>Who wins</h2><ul><li>The player with the most points at the end of the month, among players with at least <b>${min} games</b> that month.</li>
<li>Ties: more wins first, then whoever reached that score first.</li>
<li>The race and your place in it are in the game (Rankings → Monthly prize).</li></ul>
<h2>Who can win</h2><ul><li>Players 18 or over who live in Egypt and have an Egyptian mobile number for Vodafone Cash or InstaPay. A player under 18 can win only if a parent or guardian receives the prize.</li>
<li>One account per person, signed in (Google, Apple, Facebook or mobile number).</li></ul>
<h2>Getting the prize</h2><ul><li>The winner gets a notification on the 1st of the next month and enters the number in the game (Rankings → Monthly prize) within ${days} days; after that the prize expires.</li>
<li>We check the winner's games, then pay within 24 hours of the number being given. If we can't pay that number, we ask for it again in the game.</li></ul>
<h2>Fair play</h2><ul><li>Cheating, more than one account, playing against yourself, arranging results with other players or using automation makes the prize void, and the account may be closed. A voided prize goes to the next eligible player.</li></ul>
<h2>Other</h2><ul><li>The organizer is Qimma Labs, the maker of Board Battles. We may change or end the prize for future months; changes are shown in the game first.</li>
<li><b>Google and Apple are not sponsors of this prize and are not involved in it in any way.</b></li>
<li>Questions: in the game, Settings → Contact support.</li></ul>
<div class="ar"><h1>جايزة الشهر: القواعد الرسمية</h1>
<h2>الجايزة</h2><ul><li>كل شهر (بتوقيت القاهرة) <b>لاعب واحد</b> بيكسب <b>${egp} جنيه</b>: الأول في سباق جايزة الشهر.</li>
<li>بتتحول على <b>فودافون كاش</b> أو <b>إنستاباي</b> على الرقم اللي بيكتبه الفايز في اللعبة، <b>خلال ٢٤ ساعة</b> من كتابته.</li></ul>
<h2>الاشتراك ببلاش ومفيش حاجة بتتشترى بتفرق</h2><ul><li>أي حد بيلعب أونلاين داخل السباق لوحده. مفيش رسوم.</li>
<li>النقط من اللعب بس: <b>٣ نقط للمكسب ونقطة لكل دور بيخلص</b>، في الماتشات الأونلاين (العب دلوقتي والبطولات).</li>
<li>الكوينز ومضاعف الكوينز والموسم المميز وVIP والسكينز وأي مشتريات تانية مش بتزود نقط ومش بتديك أي ميزة في السباق.</li>
<li>الأوض الخاصة مع صحابك واللعب ضد الكمبيوتر مش بيتحسبوا.</li></ul>
<h2>مين بيكسب</h2><ul><li>صاحب أكتر نقط في آخر الشهر، من اللي لعبوا <b>${min} دور</b> على الأقل في الشهر.</li>
<li>لو في تعادل: الأكتر مكسب، وبعدين اللي وصل للنقط دي الأول.</li><li>السباق ومكانك فيه موجودين في اللعبة (الترتيب ← جايزة الشهر).</li></ul>
<h2>مين يقدر يكسب</h2><ul><li>اللي عنده ١٨ سنة أو أكتر وساكن في مصر ومعاه رقم موبايل مصري لفودافون كاش أو إنستاباي. اللي أقل من ١٨ يكسب بس لو ولي أمره هو اللي يستلم.</li>
<li>حساب واحد لكل شخص، ومسجّل دخول (جوجل أو أبل أو فيسبوك أو رقم الموبايل).</li></ul>
<h2>استلام الجايزة</h2><ul><li>الفايز بيجيله إشعار يوم ١ في الشهر اللي بعده، ويكتب رقمه في اللعبة (الترتيب ← جايزة الشهر) خلال ${days} يوم، وبعدها الجايزة بتنتهي.</li>
<li>بنراجع أدوار الفايز وبنحوّل خلال ٢٤ ساعة من كتابة الرقم. لو الرقم ما ينفعش، بنطلب رقم تاني في اللعبة.</li></ul>
<h2>اللعب النضيف</h2><ul><li>الغش، أو أكتر من حساب، أو اللعب ضد نفسك، أو الاتفاق على النتايج مع لاعيبة تانيين، أو أي برامج بتلعب لوحدها: الجايزة بتتلغي وممكن الحساب يتقفل، والجايزة بتروح للي بعده.</li></ul>
<h2>حاجات تانية</h2><ul><li>المنظّم هو Qimma Labs، صانع بورد باتلز. ممكن نغيّر الجايزة أو نوقفها في الشهور الجاية، وأي تغيير بيظهر في اللعبة الأول.</li>
<li><b>جوجل وأبل مش راعيين للجايزة ومالهمش أي علاقة بيها.</b></li><li>أسئلة: من اللعبة، الإعدادات ← كلّم الدعم.</li></ul></div>`);
}
const UPDATED_PRIZE = '6 December 2026';

export function deletePage(_?: PrizeTerms): string {
  return page('Delete your account', `
<h1>Delete your Board Battles account</h1>
<p><b>Fastest, in the game:</b> Settings → <b>Delete my account</b>. It is deleted at once.</p>
<p><b>Without the app:</b> send your friend code (Friends → Your code) and how you signed in. We delete the account within 7 days:
your profile, coins, games, skins, friends and messages. Records of Google Play purchases are kept only as long as the law requires.</p>
<form id="f"><input name="code" placeholder="Your friend code (e.g. M6QUVY)" maxlength="12" required>
<input name="contact" placeholder="How you signed in (Google e-mail, phone number…)" maxlength="200">
<textarea name="note" rows="3" placeholder="Anything else (optional)" maxlength="500"></textarea>
<button>Ask to delete my account · امسح حسابي</button><div id="m"></div></form>
<div class="ar"><h1>امسح حسابك</h1><p>من اللعبة: الإعدادات ← <b>امسح حسابي</b>، وبيتمسح على طول.</p>
<p>من غير اللعبة: اكتب كود الصحاب بتاعك وإزاي كنت بتسجل دخول، وهنمسح الحساب خلال ٧ أيام.</p></div>
<script>document.getElementById('f').onsubmit=async function(e){e.preventDefault();var d=new FormData(this),m=document.getElementById('m');
var text='Account deletion request. Friend code: '+d.get('code')+'. '+(d.get('note')||'');
try{var r=await fetch('api/support',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({text:text,contact:d.get('contact'),app:'delete-account page'})});
m.className=r.ok?'ok':'';m.textContent=r.ok?'Received. Your account will be deleted within 7 days. · وصلنا طلبك.':'Something went wrong, try again.';if(r.ok)this.reset();}catch(_){m.textContent='Something went wrong, try again.'}};</script>`);
}
