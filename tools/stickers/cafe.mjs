// The café sticker pack (stickers_cafe): six drawn stickers in the style of the free ones (a tilted card with a
// white rim, an emoji on top, the words under it, a speech-bubble tail), in Arabic and English.
// Run: node tools/stickers/cafe.mjs  →  unity/Assets/Resources/UI/Stickers/c_*.png and c_*_en.png
import { chromium } from 'playwright';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import fs from 'node:fs';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.join(here, '..', '..');
const out = path.join(root, 'unity/Assets/Resources/UI/Stickers');
const fonts = path.join(root, 'unity/Assets/Resources/Fonts');
const font = f => 'data:font/ttf;base64,' + fs.readFileSync(path.join(fonts, f)).toString('base64');
const KUFI = font('ReemKufi.ttf'), POPPINS = font('PoppinsBold.ttf');
// a dark outline all round the words (shadows, so joined Arabic letters keep clean insides)
const OUTLINE = Array.from({ length: 16 }, (_, i) => { const a = i / 16 * Math.PI * 2; return `${(Math.cos(a) * 3).toFixed(1)}px ${(Math.sin(a) * 3).toFixed(1)}px 0 #2a1206`; }).join(',') + ',0 4px 0 #2a1206';
const STICKERS = [
  { k: 'c_shay', ar: 'واحد شاي!', en: 'One tea!', emoji: '☕', c: ['#2aa08c', '#15675a'], tilt: -6 },
  { k: 'c_maalem', ar: 'يا معلّم!', en: 'Boss move!', emoji: '😎', c: ['#3b6fd0', '#1d3f8a'], tilt: 5 },
  { k: 'c_dorak', ar: 'دورك يا باشا', en: 'Your turn, pasha', emoji: '👉', c: ['#8a4fd0', '#4f2490'], tilt: -4 },
  { k: 'c_gada3', ar: 'جدع!', en: 'Respect!', emoji: '🤝', c: ['#3a9a48', '#1d5f28'], tilt: 6 },
  { k: 'c_feen', ar: 'إنت فين؟', en: 'Where are you?', emoji: '👀', c: ['#e0663a', '#9a3412'], tilt: -5 },
  { k: 'c_ezzay', ar: 'إزاي كده؟!', en: 'How?!', emoji: '😱', c: ['#d03a52', '#8a1428'], tilt: 4 },
];
const page = (s, en) => `<!doctype html><html><head><meta charset="utf-8"><style>
@font-face{font-family:K;src:url(${KUFI})}@font-face{font-family:P;src:url(${POPPINS})}
html,body{margin:0;width:256px;height:256px;background:transparent;overflow:hidden}
.w{position:absolute;left:26px;top:40px;width:204px;height:164px;transform:rotate(${s.tilt}deg)}
.rim{position:absolute;inset:0;background:#fff;border-radius:26px;box-shadow:0 6px 0 #c9c4bc,0 10px 14px rgba(0,0,0,.28)}
.card{position:absolute;inset:8px;border-radius:20px;background:linear-gradient(160deg,${s.c[0]},${s.c[1]});display:flex;flex-direction:column;align-items:center;justify-content:center;gap:2px}
.e{font-family:'Noto Color Emoji';font-size:54px;line-height:60px}
.t{font-family:${en ? 'P' : 'K'};white-space:nowrap;font-size:${(en ? s.en : s.ar).length > 9 ? (en ? 20 : 29) : (en ? 27 : 37)}px;color:#fff;line-height:1.05;text-align:center;padding:0 10px;
   word-spacing:${en ? 0 : 7}px;text-shadow:${OUTLINE};${en ? '' : 'direction:rtl;'}}
.tail{position:absolute;left:92px;bottom:-16px;width:0;height:0;border-left:13px solid transparent;border-right:13px solid transparent;border-top:18px solid #fff}
.tail2{position:absolute;left:97px;bottom:-6px;width:0;height:0;border-left:8px solid transparent;border-right:8px solid transparent;border-top:11px solid ${s.c[1]}}
</style></head><body><div class="w"><div class="rim"></div><div class="tail"></div><div class="card"><div class="e">${s.emoji}</div><div class="t">${en ? s.en : s.ar}</div></div><div class="tail2"></div></div></body></html>`;

const b = await chromium.launch();
const p = await b.newPage({ viewport: { width: 256, height: 256 }, deviceScaleFactor: 1 });
for (const s of STICKERS) for (const en of [false, true]) {
  await p.setContent(page(s, en)); await p.evaluate(() => document.fonts.ready); await p.waitForTimeout(150);
  await p.screenshot({ path: path.join(out, s.k + (en ? '_en' : '') + '.png'), omitBackground: true });
}
await b.close();
console.log('stickers:', STICKERS.length * 2);
