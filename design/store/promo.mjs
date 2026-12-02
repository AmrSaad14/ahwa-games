// Renders promo.html to the Google Play promotional content image: 1920 x 1080 JPEG under 1 MB (Spotlight).
import { chromium } from 'playwright';
import path from 'node:path';
const here = path.dirname(new URL(import.meta.url).pathname);
const out = process.argv[2] || path.join(here, 'promo-1920x1080.jpg');
const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
await page.goto('file://' + path.join(here, 'promo.html'));
await page.waitForTimeout(800);
await page.screenshot({ path: out, type: 'jpeg', quality: 88 });
await browser.close();
console.log(out);
