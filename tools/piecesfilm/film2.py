# The second advert, "nobody plays with us any more": a dim café after closing, three bored pieces, and the ludo pawn
# riding in on a phone that lights the place up.  python3 film2.py <v|l> <width> <samples> <out> at 1.2,3 | <first> <last> <step>
import sys, os, json, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from stage import *
HERE = os.path.dirname(os.path.abspath(__file__)); VD = os.environ.get('VOICE', os.path.join(HERE, 'voice2')); SD = os.path.join(HERE, 'shots'); FPS = 24
L = {}; mouth = None; TL = []
if os.path.exists(os.path.join(VD, 'timeline.json')):
    TL = json.load(open(os.path.join(VD, 'timeline.json')))['lines']; mouth = json.load(open(os.path.join(VD, 'mouth.json')))
    for l in TL: L[l['id']] = (l['who'], l['start'], l['end'])
else:
    T0 = 0
    for l in json.load(open(os.path.join(HERE, 'lines2.json'), encoding='utf8'))['lines']: T0 += l['before']; d = .4 + len(l['text']) * .068; L[l['id']] = (l['who'], T0, T0 + d); T0 += d
S = lambda i: L[i][1]; E = lambda i: L[i][2]; a1, a2, a3, a4, a5, a6, a7, a8 = (S(f'a{i}') for i in range(1, 9)); GAG = E('a8') + .6; END = GAG + 2.1
cl = lambda x: max(0, min(1, x)); ease = lambda x: cl(x) ** 2 * (3 - 2 * cl(x)); mix = lambda a, b, k: a + (b - a) * k; up_ = Vector((0, 0, 1))
def talk(w, t):
    if mouth: i = int(t * 30); return mouth['open'][i] if 0 <= i < len(mouth['open']) and mouth['who'][i] == w else 0
    return next((.25 + .6 * abs(math.sin(t * 13) * math.sin(t * 7.3 + 1)) for q, a, b in L.values() if q == w and a <= t < b), 0)
def blink(s, t): p = 2.7 + s % 7 * .23; x = (t + s * .37) % p; return max(0, 1 - abs(x - .09) / .09)
def bob(w, t): return 1 + .03 * math.sin(t * 15) * (talk(w, t) > .05) + .008 * math.sin(t * 2.4 + len(w))
def hop(t, at, dur=.42, h=1.4):
    k = (t - at) / dur; return (h * 4 * k * (1 - k), 1 + .12 * math.sin(math.pi * k)) if 0 < k < 1 else (0, 1 - .2 * math.exp(-9 * (t - at - dur)) * math.cos(18 * (t - at - dur)) if k >= 1 else 1)
def hops(t, at, every, h): return hop(t, at + every * math.floor((t - at) / every), .4, h) if t > at else (0, 1)
vert = sys.argv[1] == 'v'; W = int(sys.argv[2]); H = W * 16 // 9 if vert else W * 9 // 16; w = lambda a, b: a if vert else b
cam = setup(W, H, int(sys.argv[3])); cafe()
if os.environ.get('THREADS'): C.scene.render.threads_mode = 'FIXED'; C.scene.render.threads = int(os.environ['THREADS'])
d, k, z, z2, p = domino(), king(), die('zahr', '#c4161c', '#fff8ea'), die('zahr2', '#c4161c', '#fff8ea'), pawn(); tea(9.2, 8)
ph, tex, emi = phone(os.path.join(SD, 'cafe', '0001.jpg')); glow = area('Glow', (0, 4, 16), (0, -2, 3), 0, 9, '#ffe3b8')
# everything that dims: lights, lamps, the room
DIM = [(l.data, 'energy', l.data.energy, dict(Key=.26, Fill=.6, RimL=.4, RimR=.2).get(l.name, 1)) for l in D.objects if l.type == 'LIGHT' and l.name != 'Glow']
for m in D.materials:
    for n in m.node_tree.nodes if m.node_tree else []:
        if n.type == 'BSDF_PRINCIPLED' and m.name.startswith('L#'): DIM.append((n.inputs['Emission Strength'], 'default_value', 16, .1))
        if n.type == 'MAP_RANGE': q = .55 if m.name == 'Dusk' else .16; DIM += [(n.inputs[i], 'default_value', n.inputs[i].default_value, q) for i in (3, 4)]
def screen(t):
    G = ['domino', 'tawla', 'chess', 'ludo']; P = next((l['parts'] for l in TL if l['id'] == 'a6'), None) or [a6 + (E('a6') - a6) * q for q in (0, .15, .29, .43, .6)]
    if t < P[0]: return 'cafe', max(0, t - a4)
    for i in range(3):
        if t < P[i + 1]: return G[i], 1 + t - P[i]
    if t < P[4]: return 'ludo', .6 + t - P[3]
    if t < a7 - .1: n = (a7 - .1 - P[4]) / 4; i = min(3, int((t - P[4]) / n)); return G[i], 2 + t - P[4] - i * n
    return 'logo', 0
def pose(t):
    A = a4 - 1.05; sl = ease((t - A) / .85); on = ease((t - A - .1) / 1.1); rise = ease((t - E('a4') - .1) / .8); fl = math.sin(t * 40) * math.exp(-5 * max(0, t - A)) * .25 * (t > A)
    for o, at, full, q in DIM: setattr(o, at, full * mix(q, 1, cl(on + fl)))
    px, pz = mix(30, 0, sl), mix(.1, 6.4, rise) + .15 * math.sin(t * 1.9) * rise; PC = Vector((px, 6.5, pz + 3.8))
    ph.location = (px, 6.5, pz); ph.rotation_euler = (math.radians(5 * rise), math.radians(-10 * math.sin(math.pi * cl((t - A) / 1.2)) * (t > A)), math.radians(4 * math.sin(t * .9) * rise)); glow.data.energy = 2600 * on * mix(.45, 1, rise); glow.location = (px, 1.5, pz + 8)
    g, u = screen(t); f = os.path.join(SD, g, f'{int(max(0, u) * 30) + 1:04d}.jpg')
    if not os.path.exists(f): f = os.path.join(SD, g, sorted(os.listdir(os.path.join(SD, g)))[-1])
    if bpy.path.abspath(tex.image.filepath) != f: tex.image.filepath = f; tex.image.reload()
    cm = Vector(cam.location); show = t > A + .25; party = t > a6 - .45; end = t > a7 - .15; gag = a8 - .12 < t < GAG
    # عم فتحي: slumped; then amazed
    sigh = math.sin(cl((t - .5) / 1) * math.pi); look, br, bh, lid, sm, turn, nod, lean = Vector((-1, -8, 0)), -.6, .1, .42, -.6, 6, 9, -4; h, s2 = 0, 1 + .05 * sigh
    if t > a1 + .9: look = cm; lid = .34
    if t > a2 - .1: look = k.pos + up_ * 4; turn = 22; nod = 3
    if t > a3 - .1: look = z.pos + up_ * 1.3; turn = 26
    if show: look = PC; br, bh, lid, sm, turn, nod, lean = -.4, 1, 0, .1, 26, -5, 0
    if a5 - .15 < t: look = PC if t < a5 + .9 else cm; br, bh, sm, turn, nod = 0, 1.1, .9, mix(24, 5, ease((t - a5 - .8) / .3)), 0; h, s2 = hops(t, a5 - .1, .8, .9); lean = 4 * math.sin(t * 7)
    if end: look = cm; turn = 6; br, bh, lid = .2, .6, .08; h, s2 = (0, 1); lean = 3 * math.sin(t * 5)
    if gag: look = k.pos + up_ * 4; turn = 26; br, bh, sm = -.1, .9, .5
    if t > GAG: h, s2 = hops(t, GAG, .8, .9); look = cm; turn = 6; sm = .9
    d.set(*((-3.4, 0) if not party else (-4.3, -.6)), h, turn, lean, nod, bob('dosh', t) * s2, look, blink(d.seed, t), lid, br, bh, talk('dosh', t), .1, sm)
    # الملك: stands to attention, exhausted; at the end he topples over asleep on his feet
    look, br, bh, lid, sm, turn, nod, lean = Vector((3, -9, 1)), -.5, .1, .5, -.5, -8, 5, 3 + 1.2 * math.sin(t * 1.7); h, s2 = 0, 1; x, y = 1.7, 1.4
    if t > a2 - .15: look = cm; bh, br, lid, nod = .9, -.7, .24, -3; lean = 3 + 5 * math.sin((t - a2) * 6) * (t < E('a2'))
    if t > E('a2') + .15: look = z.pos + up_ * 1.3; turn = 18; lid = .4; bh = .2; lean = 3
    if show: look = PC; br, bh, lid, sm, turn, nod, lean = -.5, 1, 0, 0, -24, -6, 0
    if party: x, y = 4.0, .4; look = PC if t % 1.7 < .9 else cm; sm, bh, lid, turn = .7, .7, .05, -10; h, s2 = hops(t, a6 - .2, .9, .7); lean = 4 * math.sin(t * 7 + 1)
    if end: look = cm; h, s2 = 0, 1; lean = 2 * math.sin(t * 4); lid = .2; sm = .3
    if t > a8 - .15: br, bh, lid, sm, nod = -.8, .9, .3, -.4, 0; lean = 3 * math.sin((t - a8) * 5)
    fall = ease((t - E('a8') - .1) / .42)
    if fall: lean = -86 * fall; nod = 0; br, lid, sm, bh = 0, mix(.3, 1, ease((t - E('a8') - .6) / .3)), .8, .5; x, y = mix(4, 4.6, fall), mix(.4, -5.2, fall); h = 1.4 * fall; turn = mix(-10, 0, fall)
    k.set(x, y, h, turn, lean, nod, bob('malek', t) * s2, look, blink(k.seed, t), lid, br, bh, talk('malek', t), 0, sm)
    # الزهر: two dice staring at each other, trying to remember
    for q, (dd, X, Y) in enumerate(((z, 4.9, -1.6), (z2, 7.3, .3))):
        o = (z2, z)[q]; look = o.pos + up_ * 1.2 if t < a3 - .1 else cm; br, bh, lid, sm, turn, lean = -.5, .2, .36, -.3, (10, -30)[q], 0; h, s2 = 0, 1
        if a3 - .1 < t < A + .25: turn = -10 - 8 * q; bh = .8; lid = .1; lean = 6 * math.sin((t - a3) * 6 + q * 2); sm = -.1
        if show: look = PC; turn = -32; br, bh, lid, sm = -.4, 1, 0, .4
        if party: X, Y = (1.35, 6.0)[q], (-3.2, -2.4)[q]; look = cm if (t * .8 + q) % 2 < 1.3 else PC; turn = -8; sm, lid = 1, .04; h, s2 = hops(t, a6 - .3 + .22 * q, .75, 1.1); lean = 6 * math.sin(t * 8 + q)
        if end: h, s2 = 0, 1; look = cm; lean = 4 * math.sin(t * 6 + q)
        if gag: look = k.pos + up_ * 3
        if t > GAG - .2: h, s2 = hops(t, GAG - .15 + .1 * q, .8, 1.0); look = cm
        dd.set(X, Y, h, turn, lean, 0, bob('zahr', t + q * .1) * s2, look, blink(dd.seed + 3 * q, t), lid, br, bh, talk('zahr', t), .3, sm)
    # الأصفر: rides in on top of the phone, then jumps down to the front
    J = E('a4') + .05; jk = cl((t - J) / .55); look, br, bh, lid, sm, turn, lean = cm, -.1, .8, .03, 1, 0, 7 * math.sin(t * 10) * (t < J); hz, s2 = hops(t, a4 - .1, .5, .7) if t < J else (0, 1)
    X, Y, Z = px + .2, 6.5, pz + 7.6 + hz
    if jk: X, Y, Z = mix(.2, -.9, jk), mix(6.5, -3.6, jk), mix(7.7, 0, jk ** 1.6) + 3 * math.sin(math.pi * jk); s2 = 1 + .1 * math.sin(math.pi * jk) if jk < 1 else 1 - .3 * math.exp(-8 * (t - J - .55)) * math.cos(18 * (t - J - .55))
    if a5 - .1 < t < a6 - .45: look = d.pos + up_ * 4; turn = -30
    if party: X, Y = -1.6, -3.4; Z, s2 = hops(t, a6 - .3, .55, 1.3); look = cm if t % 1.6 < 1 else PC; lean = 7 * math.sin(t * 9)
    if end: Z, s2 = 0, 1; lean = 3 * math.sin(t * 7)
    if gag: look = k.pos + up_ * 3; turn = 24
    if t > GAG: Z, s2 = hops(t, GAG, .55, 1.3); look = cm
    if t < A: X = 60
    p.set(X, Y, Z, turn, lean, 0, bob('asfar', t) * s2, look, blink(p.seed, t), lid, br, bh, talk('asfar', t), .25, sm)
    # the camera
    if t < a2 - .12: q = ease(t / (a2 - .2)); shot(cam, (mix(1.6, -2.2, q), mix(-26, -15.5, q), mix(6.4, 4.4, q)), (mix(.6, -3, q), 0, mix(3.9, 3.5, q)), w(38, 46), .16, (mix(0, -3.4, q), -.6, 3.8))
    elif t < a3 - .12: q = ease((t - a2) / 2); shot(cam, (mix(.6, 1.1, q), mix(-16, -14, q), 5.4), (1.7, 1.4, 4.4), w(38, 44), .12, (1.7, .4, 4.2))
    elif t < A: shot(cam, (4.6, mix(-17, -15.5, ease((t - a3) / 2)), 3.4), (w(5.4, 5.0), -1, 2.0), w(38, 46), .14, (5, -2.6, 1.4))
    elif t < a5 - .12: q = ease((t - A) / 1.4); shot(cam, (0, mix(-27, w(-34, -27), q), 5.6), (0, 1, mix(4.6, w(6.4, 6.6), q)), w(35, 40), .3, (0, 2, 5))
    elif t < a6 - .45: q = ease((t - a5) / 1.6); shot(cam, (mix(-1.0, -2.6, q), mix(w(-20, -16.5), w(-15.5, -14.5), q), 4.2), (mix(-1.2, w(-2.9, -2.2), q), 0, w(4.6, 4.3)), w(35, 44), .16, (-3.2, -.6, 4))
    elif a8 - .12 < t < GAG: q = ease((t - E('a8') - .1) / .45); shot(cam, (mix(3.4, 1.6, q), mix(-20, w(-26, -22), q), 4.6), (mix(w(3.4, 2.6), 1.4, q), 0, mix(3.4, 2.9, q)), w(38, 46), .24, (mix(4, 2, q), mix(-.8, -6, q), 2.6))
    else: q = ease((t - a6 + .45) / 1.2); shot(cam, (mix(1.5, 0, q), mix(-26, w(-39, -29), q), w(7.8, 7.4)), (0, 2, mix(7.6, w(6.6, 6.9), q) + w(1.2, 0) * ease((t - a7 + .3) / .9)), w(35, 40), .5, (0, 1.5, 6))
if __name__ == '__main__':
    out = sys.argv[4]; os.makedirs(out, exist_ok=True); print('length', round(END, 2), {i: (round(a, 2), round(b, 2)) for i, (_, a, b) in L.items()}, 'A', round(a4 - 1.05, 2), flush=True)
    for f in ([int(float(x) * FPS) for x in sys.argv[6].split(',')] if sys.argv[5] == 'at' else range(int(sys.argv[5]), min(int(sys.argv[6]), int(END * FPS)) + 1, int(sys.argv[7]))):
        fn = os.path.join(out, f'{f:05d}.jpg')
        if os.path.exists(fn): continue
        pose(f / FPS); pose(f / FPS); C.scene.cycles.seed = f; C.scene.render.filepath = fn; bpy.ops.render.render(write_still=True); print('frame', f, flush=True)
