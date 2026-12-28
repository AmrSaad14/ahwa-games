/* The preview app: a real game of dominoes against the computer in the new look, and taps that open every other screen. */
const go = (q) => { const p = new URLSearchParams(location.search); for (const k in q) p.set(k, q[k]); location.search = p.toString(); };
const toast = (t, ms = 1900) => { let e = document.getElementById('toast'); if (!e) { e = document.createElement('div'); e.id = 'toast'; document.body.appendChild(e); } e.className = 'pl c nw'; e.style.cssText = 'position:absolute;left:50%;top:' + (ins[0] + 10) + 'px;transform:translateX(-50%);height:38px;padding:0 20px;font-size:16px;z-index:60;color:#ffdf94'; e.textContent = t; clearTimeout(toast.t); toast.t = setTimeout(() => e.remove(), ms); };

const Rules = {
  deck() { const d = []; for (let a = 0; a < 7; a++) for (let b = 0; b <= a; b++) d.push([a, b]); return d; },
  ends(chain) { return chain.length ? [chain[0].o, chain[chain.length - 1].o] : []; },
  // chain: tiles from the left end to the right end; each {t, i: the number touching inward, o: the number facing out, s: side played}
  fits(t, chain) { if (!chain.length) return ['R']; const [l, r] = Rules.ends(chain), s = []; if (t[0] === l || t[1] === l) s.push('L'); if (t[0] === r || t[1] === r) s.push('R'); return s; },
  put(t, side, chain) {
    if (!chain.length) return [{ t, i: t[0], o: t[0], ol: t[0], first: true }];
    const [l, r] = Rules.ends(chain), v = side === 'L' ? l : r, o = t[0] === v ? t[1] : t[0], p = { t, i: v, o };
    return side === 'L' ? [p, ...chain] : [...chain, p];
  },
};

function startDomino() {
  const saved = (() => { try { return JSON.parse(sessionStorage.getItem('dm') || 'null'); } catch (e) { return null; } })();
  const G = { score: saved ? saved.score : [0, 0], round: saved ? saved.round : 1, starter: saved ? saved.starter : -1, turn: 0, hand: [[], []], yard: [], chain: [], busy: true, pick: null, sel: null };
  const ppm = V / .84, cx = VW / 2, cy = VH / 2 - .097 * ppm;                     // the mat's middle on the screen
  const inL = -.505 * ppm, inR = .505 * ppm, inT = -.245 * ppm, inB = .245 * ppm;  // the green
  const layer = document.createElement('div'); layer.className = 'fill'; document.body.appendChild(layer);
  const el = {}, id = t => t[0] * 10 + t[1], idx = t => t[0] * (t[0] + 1) / 2 + t[1];
  const cell = [208, 368];                                                       // one tile's place in the picture of all tiles
  Rules.deck().forEach(t => { const e = document.createElement('div'); e.className = 'tile'; e.innerHTML = '<div class="f"></div><div class="b"></div>'; layer.appendChild(e); el[id(t)] = e; e.t = t; e.onpointerdown = ev => tap(t, ev); });
  const face = (d, n, w) => { const k = w / 160; d.style.cssText = `width:${w}px;height:${2 * w}px;background-size:${1664 * k}px ${1472 * k}px;background-position:${-(24 + (n % 8) * cell[0]) * k}px ${-(24 + Math.floor(n / 8) * cell[1]) * k}px`; };
  function place(t, x, y, w, rot, up, z, cls = '') { const e = el[id(t)]; e.className = 'tile ' + cls; e.style.width = w + 'px'; e.style.height = 2 * w + 'px'; e.style.zIndex = z; e.style.transform = `translate(${x - w / 2}px,${y - w}px) rotate(${rot}deg)`; const [f, b] = e.children; face(f, idx(t), w); face(b, 28, w); f.style.visibility = up ? 'visible' : 'hidden'; b.style.visibility = up ? 'hidden' : 'visible'; }

  // the played tiles: from the first one to the right (then down, then back), and to the left (then up, then back)
  function layout(w, right) {
    const out = [], c = G.chain, f = c.findIndex(q => q.first); if (f < 0) return out;
    const L = inL + 4, R = right, T = inT + 3, B = inB - 3; let ok = true;
    const add = (q, x, y, D, len) => { const dbl = q.t[0] === q.t[1]; let rot; if (D === 'V') rot = 0; else { const a = { r: -90, l: 90, d: 0, u: 180 }[D]; rot = a + (q.t[0] === q.i ? 0 : 180); } const hz = !(rot % 180 === 0), hw = hz ? w : w / 2, hh = hz ? w / 2 : w; if (x - hw < L - 1 || x + hw > R + 1 || y - hh < T - 1 || y + hh > B + 1) ok = false; out.push({ q, x, y, rot }); };
    const ft = c[f], fd = ft.t[0] === ft.t[1], x0 = (L + R) / 2, y0 = 0;
    out.push({ q: ft, x: x0, y: y0, rot: fd ? 0 : -90 });
    for (const [arm, d0, sy] of [[c.slice(f + 1), 1, 1], [c.slice(0, f).reverse(), -1, -1]]) {
      let d = d0, x = x0 + d * (fd ? w / 2 : w), y = y0, i = 0;
      while (i < arm.length) {
        const q = arm[i], dbl = q.t[0] === q.t[1], len = dbl ? w : 2 * w, lim = d > 0 ? R : L;
        if ((x + d * (len + w) - lim) * d > 0) {                                    // no room: two tiles down (or up), then back
          const vx = x + d * w / 2; add(q, vx, y + sy * w / 2, sy > 0 ? 'd' : 'u'); i++;
          if (i < arm.length) { add(arm[i], vx, y + sy * w * 2.5, sy > 0 ? 'd' : 'u'); i++; }
          y += sy * 3 * w; d = -d; x = vx + d * w / 2; continue;
        }
        add(q, x + d * len / 2, y, dbl ? 'V' : d > 0 ? 'r' : 'l'); x += d * len; i++;
      }
    }
    out.ok = ok; return out;
  }
  let CW = .066 * ppm;
  function draw() {
    const yw = Math.min(.046 * ppm, (inB - inT) / 8.5), hasYard = G.yard.length > 0, right = inR - (hasYard ? yw * 2 * 1.18 + 14 : 6);
    let w = .068 * ppm, l = layout(w, right); while (!l.ok && w > 9) { w *= .95; l = layout(w, right); if (!G.chain.length) break; } CW = w; G.lay = l;
    l.forEach(p => place(p.q.t, cx + p.x, cy + p.y, w, p.rot, 1, 5, 'on'));
    // the draw pile, on the green, clear of the played tiles
    G.yard.forEach((t, i) => { const n = Math.min(7, G.yard.length), r = i % 7, col = Math.floor(i / 7); place(t, cx + inR - yw - 6 - col * 3, cy + (r - (n - 1) / 2) * yw * 1.2 - col * 3, yw, 90, 0, 3 + col, 'yard' + (G.need ? ' glow' : '')); });
    // your hand
    const h = G.hand[0], n = h.length, hy = VH - ins[2] - M, hh = Math.min(.176 * ppm, hy - (cy + .325 * ppm) - 4), hw = Math.min(hh / 2, (W - 2 * (SW + M + GAP)) / (n * 1.13)), my = G.turn === 0 && !G.busy;
    h.forEach((t, i) => { const can = my && !G.need && Rules.fits(t, G.chain).length > 0; place(t, cx + (i - (n - 1) / 2) * hw * 1.13, hy - hw - (can ? hw * .16 : 0), hw, 0, 1, 10, 'hand' + (my ? (can ? ' can' : ' no') : '') + (G.sel === t ? ' sel' : '')); });
    // the computer's tiles: only their number, in the panel; they wait above the screen
    G.hand[1].forEach(t => place(t, cx, -60, .05 * ppm, 0, 0, 2));
    panel_();
  }
  const right0 = safe.children[1];
  function panel_() {
    const a = G.turn === 0; safe.children[0].outerHTML = left({ t: 'دومينو 101', b: 'الجولة ' + G.round }, [0, 1].map(k => prow({ f: k ? 'HajjMahmoud' : 'CaptainSami', n: k ? 'محمود' : 'إنت', s: G.hand[k].length + ' حجارة', k: G.score[k] }, G.turn === k ? 100 : 0, H < 420 ? 58 : 66)).join('<div style="height:1px;background:#ffffff1f;margin:0 6px"></div>'));
    hint_();
  }
  let left_ = 20, tick;
  function hint_() { const b = document.getElementById('tb'); if (!b) return; const my = G.turn === 0; b.innerHTML = timer(my ? String(left_) : '…', my ? left_ * 5 : 0) + hint(my ? 'دورك' : 'دور محمود', my ? (G.need ? 'اسحب من الكوم' : G.sel ? 'اختار الناحية' : 'العب حجر منوّر') : 'بيفكّر…'); }
  function clock() { clearInterval(tick); left_ = 20; tick = setInterval(() => { if (G.turn !== 0 || G.busy) return; left_--; hint_(); if (left_ <= 0) { clearInterval(tick); if (G.need) drawOne(); else { const t = G.hand[0].find(q => Rules.fits(q, G.chain).length); if (t) play(0, t, Rules.fits(t, G.chain)[0]); } } }, 1000); }
  const spots = []; function clearSpots() { spots.splice(0).forEach(e => e.remove()); }
  function askSide(t) {
    G.sel = t; draw(); clearSpots();
    for (const s of ['L', 'R']) { const p = G.lay.find(q => q.q === (s === 'L' ? G.chain[0] : G.chain[G.chain.length - 1])); const e = document.createElement('div'); e.className = 'spot'; const z = Math.max(44, CW * 2.1); e.style.cssText = `width:${z}px;height:${z}px;left:${cx + p.x - z / 2}px;top:${cy + p.y - z / 2}px`; e.onpointerdown = ev => { ev.stopPropagation(); clearSpots(); play(0, t, s); }; layer.appendChild(e); spots.push(e); }
  }
  function tap(t) {
    if (G.busy || G.turn !== 0) return;
    if (G.yard.includes(t)) { if (G.need) drawOne(t); else toast('عندك حجر ينفع يتلعب'); return; }
    if (!G.hand[0].includes(t) || G.need) return;
    clearSpots(); const f = Rules.fits(t, G.chain);
    if (!f.length) { toast('الحجر ده ماينفعش دلوقتي'); return; }
    const [l, r] = Rules.ends(G.chain); if (G.sel === t) { G.sel = null; draw(); return; }
    if (f.length === 2 && l !== r) askSide(t); else play(0, t, f[0]);
  }
  function drawOne(t) { t = t || G.yard[G.yard.length - 1]; G.yard.splice(G.yard.indexOf(t), 1); G.hand[0].push(t); G.need = Rules.fits(t, G.chain).length === 0 && G.yard.length > 0; if (!G.need && !Rules.fits(t, G.chain).length) { draw(); toast('مفيش حاجة تتلعب: باص'); G.passes++; next(); return; } left_ = 20; draw(); if (!tick || left_ <= 0) clock(); clock(); }
  function play(k, t, side) { G.sel = null; clearSpots(); G.hand[k].splice(G.hand[k].indexOf(t), 1); G.chain = Rules.put(t, side, G.chain); G.passes = 0; if (!G.hand[k].length) { G.busy = true; draw(); setTimeout(() => end(k), 1000); return; } next(); }
  function next() {
    G.turn = 1 - G.turn; G.busy = true; G.need = false; draw();
    if (G.passes >= 2) { setTimeout(() => { const s = [0, 1].map(k => G.hand[k].reduce((a, t) => a + t[0] + t[1], 0)); end(s[0] === s[1] ? -1 : s[0] < s[1] ? 0 : 1); }, 900); return; }
    if (G.turn === 1) setTimeout(bot, 900); else setTimeout(mine, 450);
  }
  function mine() { G.busy = false; const can = G.hand[0].some(t => Rules.fits(t, G.chain).length); if (!can && !G.yard.length) { toast('مفيش حاجة تتلعب: باص'); G.passes++; G.busy = true; draw(); setTimeout(next, 1100); return; } G.need = !can; draw(); if (!can) toast('مفيش حجر ينفع، اسحب من الكوم'); clock(); }
  function bot() {
    const h = G.hand[1]; let o = h.filter(t => Rules.fits(t, G.chain).length);
    if (!o.length) { if (G.yard.length) { h.push(G.yard.pop()); draw(); toast('محمود بيسحب', 800); setTimeout(bot, 650); return; } toast('محمود: باص'); G.passes++; setTimeout(next, 900); return; }
    // the heaviest tile, doubles first, keeping numbers he holds more of open
    const val = (t, s) => { const c = Rules.put(t, s, G.chain), e = Rules.ends(c); return t[0] + t[1] + (t[0] === t[1] ? 4 : 0) + 2 * h.filter(q => q !== t && (e.includes(q[0]) || e.includes(q[1]))).length; };
    let best = null; o.forEach(t => Rules.fits(t, G.chain).forEach(s => { const v = val(t, s); if (!best || v > best[0]) best = [v, t, s]; })); play(1, best[1], best[2]);
  }
  function end(k) {
    clearInterval(tick); const pts = k < 0 ? 0 : G.hand[1 - k].reduce((a, t) => a + t[0] + t[1], 0); if (k >= 0) G.score[k] += pts; G.starter = k; draw();
    const over = k >= 0 && G.score[k] >= 101; try { sessionStorage.setItem('dm', JSON.stringify({ score: over ? [0, 0] : G.score, round: over ? 1 : G.round + 1, starter: over ? -1 : k })); } catch (e) {}
    const d = document.createElement('div'); d.className = 'fill'; d.style.cssText = 'z-index:50;background:#04100fb0'; const rest = k < 0 ? [] : G.hand[1 - k];
    d.innerHTML = `<div class="dlg" style="width:${Math.min(470, W - 12)}px;align-items:center;gap:10px"><b style="font-size:30px;color:#ffdf94">${k < 0 ? 'تعادل!' : over ? (k ? 'محمود كسب الماتش' : 'كسبت الماتش!') : k ? 'محمود كسب الجولة' : 'كسبت الجولة!'}</b><div class="row c" style="gap:12px;font-size:16px">${bust('CaptainSami', 76, 84, k === 0 ? 100 : 0, 1.5)}<span class="n c" style="background:linear-gradient(#36c29b,#0f7a62);width:70px;height:46px;border-radius:13px;font-size:25px">${G.score[0]}</span><span class="n c" style="background:linear-gradient(#e8505e,#a01628);width:70px;height:46px;border-radius:13px;font-size:25px">${G.score[1]}</span>${bust('HajjMahmoud', 76, 84, k === 1 ? 100 : 0, 1.5)}</div><span class="sub">${k < 0 ? 'محدش خد حاجة' : '+' + pts + ' نقطة من الحجارة اللي فضلت'}</span><div data-go="next" class="gold c" style="width:260px;height:52px;font-size:21px;flex:none">${over ? 'ماتش جديد' : 'الجولة الجاية'}</div></div>`;
    document.body.appendChild(d); d.querySelector('[data-go]').onclick = () => over && k === 0 ? go({ s: 'win' }) : location.reload();
  }
  // deal
  const d = Rules.deck(); let seed = +(q.get('seed') || 0); const rnd = seed ? () => (seed = (seed * 16807) % 2147483647) / 2147483647 : Math.random;
  for (let i = d.length - 1; i > 0; i--) { const j = Math.floor(rnd() * (i + 1)); [d[i], d[j]] = [d[j], d[i]]; }
  G.hand = [d.slice(0, 7), d.slice(7, 14)]; G.yard = d.slice(14); G.passes = 0; G.hand[0].sort((a, b) => b[0] - a[0] || b[1] - a[1]);
  if (G.starter < 0) { const best = k => Math.max(...G.hand[k].map(t => t[0] === t[1] ? 100 + t[0] : t[0] + t[1])); G.turn = best(0) >= best(1) ? 0 : 1; } else G.turn = G.starter;
  draw(); window.G = G; window.GT = { tap, Rules, layout: () => G.lay, w: () => CW, drawOne, play };
  setTimeout(() => { layer.classList.add('live'); if (G.turn === 0) mine(); else bot(); }, 500);
}

/* every other screen: where its buttons lead */
let spun = 0, spinning = 0;
function spinWheel() {   // the first spin is free; the next ones need ads, which this trial doesn't have
  if (spinning) return; if (spun) return toast('الإعلانات مقفولة في نسخة التجربة');
  let r = Math.random() * 99, i = 0; for (const w of [22, 12, 20, 3, 16, 7, 18, 1]) { if (r < w) break; r -= w; i++; } i = Math.min(i, 7); spinning = 1;
  const d = document.getElementById('wd'); d.style.transition = 'transform 4.2s cubic-bezier(.12,.75,.2,1)'; d.style.transform = `rotate(${2160 - (i * 45 + 22.5 + Math.random() * 30 - 15)}deg)`;
  setTimeout(() => { spinning = 0; spun = 1; window.WON = i; document.getElementById('wt').textContent = '▶ شوف إعلان 0/1'; document.getElementById('wi').textContent = 'اللفّة الجاية بـ 1 إعلان'; toast('مبروك!  +' + WC[i].toLocaleString('en') + ' كوين (تجربة)', 3000); }, 4300);
}
const NAV = { home: [['العجلة', { s: 'wheel' }], ['البطولة|طريقة اللعب', () => toast('الشاشة دي لسه بتتصمم')], ['الموسم', { s: 'passpromo' }], ['1,000', { s: 'prize' }], ['المتصدرين', { s: 'leaders' }], ['الإعدادات', { s: 'settings' }], ['صحابك', { s: 'friends' }], ['المكافآت', { s: 'daily' }], ['المتجر|إعلان', { s: 'shop' }], ['دخول', { s: 'signin' }], ['العب دلوقتي|دومينو', { s: 'picker' }], ['طاولة', { s: 'tawla' }], ['شطرنج', { s: 'chess' }], ['لودو', { s: 'ludo' }], ['استميشن', { s: 'call' }]],
  wheel: [['لفّ ببلاش|▶', spinWheel]], prize: [['العب دلوقتي', { s: 'play' }], ['شوف السباق', { s: 'race' }]], race: [['العب دلوقتي', { s: 'play' }]], passpromo: [['شوف الموسم', { s: 'season' }], ['بعدين', { s: 'home' }], ['افتح المميز', () => toast('الشراء مقفول في نسخة التجربة')]], season: [['افتح المميز', () => toast('الشراء مقفول في نسخة التجربة')]], noads: [['بعدين', { s: 'home' }], ['اشترك', () => toast('الشراء مقفول في نسخة التجربة')]], starter: [['بعدين', { s: 'home' }], ['35', () => toast('الشراء مقفول في نسخة التجربة')]],
  picker: [['لعب سريع', { s: 'search' }], ['العب مع صاحبك', { s: 'friend' }], ['تدريب|فردي', { s: 'play' }], ['٤ لاعبين', { s: 'dominoffa' }], ['زوجي', { s: 'domino4' }], ['٣ لاعبين', () => toast('الشاشة دي لسه بتتصمم')]],
  friend: [['اعمل غرفة|غرفة ودية|ادخل', { s: 'room' }], ['رجوع', { s: 'picker' }]], room: [['خروج', { s: 'home' }], ['ابدأ', { s: 'ludo' }]], search: [['إلغاء', { s: 'picker' }]],
  call: [['اطلب|باص', { s: 'guess' }]], win: [['العب تاني|ماتش تاني', { s: 'play' }], ['خروج', { s: 'home' }]], signin: [['كمّل', { s: 'home' }]] };
function wire() {
  document.addEventListener('click', ev => {
    let e = ev.target; const b = e.closest('[data-k],.gold,.soft,.green,.pl,.x,.c'); if (e.closest('.x')) return go({ s: 'home' });
    for (let n = e; n && n !== document.body; n = n.parentElement) {
      const t = (n.innerText || '').trim(); if (!t) continue; if (t.length > 40) break;
      for (const [w, to] of NAV[s] || []) if (new RegExp('^(' + w + ')').test(t)) return typeof to === 'function' ? to() : go(to);
      if (/^خروج/.test(t)) return go({ s: 'home' });
    }
    if (s === 'guess' && /^[0-5]$/.test((e.innerText || '').trim())) return go({ s: 'estimation' });
    if (['tawla', 'chess', 'ludo', 'estimation', 'domino4', 'dominoffa'].includes(s) && !e.closest('.pl')) toast('دي صورة للشكل الجديد. الدومينو الفردي هو اللي بيتلعب');
  });
  if (s === 'search') setTimeout(() => go({ s: 'play' }), 1800);
  // hold anywhere for a second: the list of all the screens
  let h; const names = { home: 'الرئيسية', play: 'دومينو (لعب)', domino4: 'دومينو ٢ ضد ٢', dominoffa: 'دومينو ٤ لاعبين', tawla: 'طاولة', chess: 'شطرنج', ludo: 'لودو', estimation: 'استميشن', call: 'الطلب', guess: 'التخمين', round: 'كسب الجولة', win: 'كسب الماتش', picker: 'اختيار اللعب', friend: 'مع صاحبك', room: 'الغرفة', search: 'البحث', settings: 'الإعدادات', signin: 'الدخول', daily: 'الجايزة', shop: 'المتجر', leaders: 'المتصدرين', friends: 'صحابك', wheel: 'عجلة الحظ', prize: 'جايزة الشهر', race: 'سباق الجايزة', passpromo: 'عرض الموسم', season: 'الموسم', noads: 'من غير إعلانات', starter: 'عرض البداية' };
  const list = () => { if (document.getElementById('lst')) return; const d = document.createElement('div'); d.id = 'lst'; d.className = 'fill'; d.style.cssText = 'z-index:80;background:#04100fcc'; d.innerHTML = `<div class="dlg" style="width:${Math.min(640, W - 12)}px"><div class="hd c"><b>كل الشاشات</b></div><div style="display:grid;grid-template-columns:repeat(4,1fr);gap:7px">${Object.entries(names).map(([k, v]) => `<div data-s="${k}" class="soft c nw" style="height:36px;font-size:13px">${v}</div>`).join('')}</div></div>`; document.body.appendChild(d); let ready = 0; setTimeout(() => ready = 1, 350); d.addEventListener('click', ev => { ev.stopPropagation(); if (!ready) return; const k = ev.target.closest('[data-s]'); k ? go({ s: k.dataset.s }) : d.remove(); }, true); };
  addEventListener('pointerdown', () => { clearTimeout(h); h = setTimeout(list, 900); }, true); for (const e of ['pointerup', 'pointercancel']) addEventListener(e, () => clearTimeout(h), true); addEventListener('contextmenu', e => e.preventDefault());
}
if (q.get('app') === '1') { if (s === 'play') startDomino(); wire(); if (s === 'home' && !sessionStorage.getItem('hi')) { try { sessionStorage.setItem('hi', '1'); } catch (e) {} setTimeout(() => toast('نسخة تجربة للشكل الجديد · دوس مطوّل تشوف كل الشاشات', 5000), 500); } }
if (q.get('light') === '1') { const st = document.createElement('style'); st.textContent = '*{filter:none!important;backdrop-filter:none!important;box-shadow:none!important}'; document.head.appendChild(st); }
