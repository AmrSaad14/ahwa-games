# The advert itself: what every piece, the phone and the camera do at time t, timed to the voices.
#   python3 film.py <v|l> <width> <samples> <out dir> <first> <last> [step] | python3 film.py v 540 16 out at 1.2,4.5
# reads voice/timeline.json and voice/mouth.json (or a plain timing without them) and shots/<game>/%04d.jpg
import sys, os, json, time; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from stage import *
HERE = os.path.dirname(os.path.abspath(__file__)); VD = os.environ.get('VOICE', os.path.join(HERE, 'voice')); SD = os.environ.get('SHOTS', os.path.join(HERE, 'shots')); FPS = int(os.environ.get('RATE', 24))
spec = json.load(open(os.path.join(HERE, 'lines.json'), encoding='utf8'))['lines']; L = {}; mouth = None
if os.path.exists(os.path.join(VD, 'timeline.json')):
    TL = json.load(open(os.path.join(VD, 'timeline.json')))['lines']
    for l in TL: L[l['id']] = (l['who'], l['start'], l['end'])
    mouth = json.load(open(os.path.join(VD, 'mouth.json')))
else:
    T0 = 0
    for l in spec: T0 += l.get('before', 0); d = .35 + len(l['text']) * .066; L[l['id']] = (l['who'], T0, T0 + d); T0 += d + l.get('after', 0)
S = lambda i: L[i][1]; E = lambda i: L[i][2]; GAG = E('d3') + .75; END = GAG + 2.1
cl = lambda x, a=0, b=1: max(a, min(b, x)); ease = lambda x: (lambda x: x * x * (3 - 2 * x))(cl(x)); mix = lambda a, b, k: a + (b - a) * k
def back(x, s=1.9): x = cl(x) - 1; return x * x * ((s + 1) * x + s) + 1          # overshoots, then settles
def ring(t, f=5, d=6): return math.exp(-d * t) * math.sin(2 * math.pi * f * t) if t > 0 else 0
def talk(who, t):
    if mouth:
        i = int(t * 30); return mouth['open'][i] if 0 <= i < len(mouth['open']) and mouth['who'][i] == who else 0
    return next((.25 + .6 * abs(math.sin(t * 13) * math.sin(t * 7.3 + 1)) for w, a, b in L.values() if w == who and a <= t < b), 0)
says = lambda who, t: any(w == who and a - .1 <= t < b + .1 for w, a, b in L.values())
def blink(seed, t): p = 2.7 + seed % 7 * .23; x = (t + seed * .37) % p; return max(0, 1 - abs(x - .09) / .09)
def bob(who, t): return 1 + .035 * math.sin(t * 15) * (says(who, t)) + .008 * math.sin(t * 2.6 + len(who))
def hop(t, at, dur=.42, h=1.6):
    k = (t - at) / dur; return (h * 4 * k * (1 - k), 1 + .12 * math.sin(math.pi * k)) if 0 < k < 1 else (0, 1 - .22 * math.exp(-9 * (t - at - dur)) * math.cos(18 * (t - at - dur)) if k >= 1 else 1)

vert = sys.argv[1] == 'v'; W = int(sys.argv[2]); H = W * 16 // 9 if vert else W * 9 // 16
cam = setup(W, H, int(sys.argv[3])); cafe()
if os.environ.get('THREADS'): C.scene.render.threads_mode = 'FIXED'; C.scene.render.threads = int(os.environ['THREADS'])
d, k, z, z2, p = domino(), king(), die('zahr', '#c4161c', '#fff8ea'), die('zahr2', '#c4161c', '#fff8ea'), pawn(); glass = tea(8.6, 8)
ph, tex, emi = phone(os.path.join(SD, 'cafe', '0001.jpg')); glow = area('Glow', (0, 4, 16), (0, -2, 3), 0, 9, '#bfe0ff')
PH = (0, 6.5); GAMES = ['domino', 'tawla', 'chess', 'ludo']; v1a, v1b = S('v1'), E('v1')
# which game is on the phone when: the four names take the first part of the line, then they go round again
NAMES = next(l['parts'] for l in TL if l['id'] == 'v1')[1:]
def screen(t):
    if t < NAMES[0]: return 'cafe', max(0, t - S('k2') + 1)
    for i in range(4):
        if t < NAMES[i + 1]: return GAMES[i], t - NAMES[i]
    if t < S('v2') - .1: u = t - NAMES[4]; n = (S('v2') - .1 - NAMES[4]) / 4; i = min(3, int(u / n)); return GAMES[i], 1.6 + u - i * n
    return 'logo', 0

def pose(t):
    d1, k1, z1, p1, d2, k2, p2, v1, v2, d3 = (S(i) for i in ('d1', 'k1', 'z1', 'p1', 'd2', 'k2', 'p2', 'v1', 'v2', 'd3'))
    A = E('d2') + .15; up = ease((t - A) / 1.5)                          # the phone comes down, glowing
    pz = mix(30, 6.3 if t < v1 - .4 else mix(6.3, 7.2, ease((t - v1 + .4) / .8)), up) + .18 * math.sin(t * 1.9); PC = (PH[0], PH[1], pz + 3.8)
    ph.location = (PH[0], PH[1], pz); ph.rotation_euler = (math.radians(6 + 2 * math.sin(t * 1.3)), 0, math.radians(5 * math.sin(t * .9) + 200 * (1 - back((t - A) / 1.6, 1)) * (t > A)))
    glow.data.energy = 5200 * up * (1 + .12 * math.sin(t * 9) * (1 - ease((t - A - 1.5) / .5))); glow.location = (0, 3, pz + 1)
    g, u = screen(t); f = os.path.join(SD, g, f'{int(u * 30) + 1:04d}.jpg')
    if g == 'logo' or not os.path.exists(f): n = sorted(os.listdir(os.path.join(SD, g))); f = os.path.join(SD, g, n[-1])
    if bpy.path.abspath(tex.image.filepath) != f: tex.image.filepath = f; tex.image.reload()
    party = t > v1 - .5; show = t > A + .25; cm = tuple(cam.location)
    # ---- the domino: drops onto the table, struts, looks down on the pawn
    land = .42; fall = cl(t / land); dz = 13 * (1 - fall * fall); sq = 1 if t < land else 1 - .34 * math.exp(-7 * (t - land)) * math.cos(20 * (t - land))
    look = cm if t < E('d1') else (k.pos + Vector((0, 0, 4)) if t < z1 - .4 else z.pos + Vector((0, 0, 1.3)) if t < p1 - .1 else p.pos + Vector((0, 0, 2.6)))
    lean = 0; turn = 0; nod = 0; br = .75; bh = 0; lid = .22; sm = .55
    if d1 - .1 < t < E('d1'): lean = 4 * math.sin((t - d1) * 5.5); turn = 8 * math.sin((t - d1) * 2.4); nod = 4 * ease((t - d1) / .4)
    elif t < z1: turn = 22 * ease((t - E('d1')) / .3); br = .3; bh = .5; sm = 0
    elif t < A: turn = 26; nod = 9 * ease((t - d2 + .3) / .3) if t > d2 - .3 else 0; br = .5 if t < d2 - .3 else .1; bh = .9 * ease((t - d2 + .3) / .25); lid = .3 if t > d2 - .3 else .12
    if show: look = PC; br = -.45; bh = 1; lid = 0; sm = .2; turn = mix(26, 30, ease((t - A) / .5)); nod = -9 * ease((t - A - .2) / .5); lean = 0
    h, s2 = (0, 1)
    if party: h, s2 = hop(t, v1 + .05 + .9 * math.floor((t - v1) / .9), .4, .9); look = PC if (t * .7) % 2 < 1.1 else cm; br = 0; bh = .7; sm = .9; turn = 14; nod = -4; lean = 5 * math.sin(t * 7)
    if t > v2 - .2: h, s2 = 0, 1; look = cm; turn = 6; lean = 3 * math.sin(t * 5) * (t < d3); nod = 0; br = .2; bh = .6; lid = .1
    win = 0
    if k2 - .1 < t < p2 - .1: look = PC if t < k2 + .75 else cm; br = 0; bh = .9; sm = .9; turn = mix(28, 4, ease((t - k2 - .6) / .3)); nod = 3; lean = 4 * math.sin((t - k2) * 6)
    if d3 - .1 < t < GAG: look = p.pos + Vector((0, 0, 2.7)); turn = 30; br = -.7; bh = 1.2; lid = 0; sm = -.5; nod = 0; lean = -5 * ease((t - d3 - .1) / .15); s2 = 1 + .1 * math.exp(-6 * max(0, t - d3 - .1)) * (t > d3 + .1)
    if t > GAG: h, s2 = hop(t, GAG + .1 + .8 * math.floor((t - GAG - .1) / .8), .4, .8); sm = .9; br = 0; bh = .7
    X = -3.4; Y = 0
    if party: X, Y = -4.3, -.6
    d.set(X, Y, dz + h, turn, lean, nod, sq * bob('dosh', t) * s2, look, max(blink(d.seed, t), win), lid, br, bh, talk('dosh', t), .1, sm)
    # ---- the king: slow, offended; knocked by the dice
    hit = z1 - .12; kl = 15 * ring(t - hit, 1.6, 2.6); kx = 1.7 + (.55 * back((t - hit) / .3) if t > hit else 0); look = d.pos + Vector((0, 0, 4)); kb = .1; kh = .2; lid = .3; sm = -.25; turn = -14; nod = 0; o = talk('malek', t)
    if t > k1 - .35: kh = 1 * ease((t - k1 + .35) / .2); kb = -.1; lid = .22; turn = mix(-14, -24, ease((t - k1) / .5)); nod = -5 * ease((t - k1) / .3)
    if t > k1 + .9: look = cm if t < E('k1') else look; turn = mix(-24, -4, ease((t - k1 - .9) / .35)); lid = .3
    if t > hit: look = z.pos + Vector((0, 0, 1.3)); turn = 24; kb = .9; kh = .2; lid = .08 if t < hit + .7 else .25; nod = 0
    if t > p1 - .1: look = p.pos + Vector((0, 0, 2.5)); turn = -22; kb = 0; kh = .7
    if show: look = PC; kb = -.6; kh = 1; lid = 0; sm = 0; turn = -30; nod = -8
    h, s2 = (0, 1)
    if party: h, s2 = hop(t, v1 + .5 + .9 * math.floor((t - v1 - .45) / .9), .4, .7); look = PC if (t * .6 + 1) % 2 < 1.1 else cm; sm = .7; kb = 0; kh = .7; turn = -12; nod = -3; kl = 4 * math.sin(t * 7 + 1); lid = .05
    if t > v2 - .2: h, s2 = 0, 1; g3 = d3 - .1 < t < GAG; look = d.pos + Vector((0, 0, 4)) if g3 else cm; turn = -22 if g3 else -5; kl = 2 * math.sin(t * 5 + 1); nod = 0; lid = .15; sm = .8; kh = 1 if g3 else .5
    if t > GAG: h, s2 = hop(t, GAG + .35 + .8 * math.floor((t - GAG - .35) / .8), .4, .7)
    if party: kx = 4.0
    k.set(kx, 1.6 if not party else .4, h, turn, kl, nod, bob('malek', t) * s2, look, blink(k.seed, t), lid, kb, kh, o, 0, sm)
    # ---- the dice: roll in together and bump him
    for q, (dd, off, yy) in enumerate(((z, 0, -1.5), (z2, .13, 1.2))):
        ro = cl((t - hit + .62 - off) / .62); e = 1 - (1 - ro) ** 1.7; tx = (4.75, 7.2)[q]; a = 540 * (1 - e) if ro < 1 else 0; r = 2.15 / 2; ar = math.radians(a)
        cx = mix(24, tx, e); cz = r * (abs(math.cos(ar)) + abs(math.sin(ar))) + 1.2 * abs(math.sin(e * math.pi * 2.5)) * (1 - e); jx = cx - r * math.sin(ar); jz = cz - r * math.cos(ar)
        look = cm; tn = -14 - 10 * q; ln = math.degrees(ar); sm = .85; br = .3; bh = .3; lid = .05
        if t < E('z1') and ro >= 1: ln = 7 * math.sin((t - z1) * 9 + q)
        elif ro >= 1: look = p.pos + Vector((0, 0, 2.4)); tn = -36; sm = .4; ln = 0
        if show: look = PC; tn = -34; sm = .3; bh = 1; br = -.4; lid = 0; ln = 0
        h, s2 = (0, 1)
        if party: h, s2 = hop(t, v1 + .25 * q + .75 * math.floor((t - v1 - .25 * q) / .75), .36, 1.1); look = cm if (t * .8 + q) % 2 < 1 else PC; tn = -10; sm = 1; jx, jz = (1.35, 6.0)[q], 0; ln = 6 * math.sin(t * 8 + q)
        if t > v2 - .2: look = cm; ln = 4 * math.sin(t * 6 + q); h, s2 = hop(t, max(d3, GAG * (t > GAG)) + .1 * q, .4, 1.0)
        o = talk('zahr', t) if ro >= 1 else .5
        dd.set(jx, yy if not party else (-3.2, -2.4)[q], jz + h, tn, ln, 0, bob('zahr', t + q * .1) * s2, look, blink(dd.seed + q * 3, t), lid, br, bh, o, .3, sm)
    # ---- the ludo pawn: springs in at the front, furious and tiny
    pin = p1 - .5; h, s2 = hop(t, pin, .46, 3.2); px = mix(-9, -.2, ease((t - pin) / .46)); py = -4.6; pw = 0; look = cm; tn = 0; br = .9; bh = 0; lid = .15; sm = .1; nod = 0; ln = 0; o = talk('asfar', t)
    if p1 - .05 < t < E('p1') + .1: ln = 9 * math.sin((t - p1) * 11); look = d.pos + Vector((0, 0, 4)) if t < p1 + .55 else cm; tn = -30 * (t < p1 + .55)
    elif t > E('p1'): look = d.pos + Vector((0, 0, 4)); tn = -46; br = .6; nod = -10
    if show: look = PC; tn = 0; br = -.5; bh = 1; lid = 0; sm = .9; nod = -8
    if p2 - .25 < t < v1 - .5: h, s2 = hop(t, p2 - .2 + .55 * math.floor((t - p2 + .2) / .55), .42, 1.0); look = cm if (t - p2) > .5 else PC; sm = 1; br = -.2; tn = 6 * math.sin(t * 6); nod = 0
    if party: h, s2 = hop(t, v1 + .55 * math.floor((t - v1) / .55), .4, 1.4); px, py = -1.6, -3.4; look = cm if t % 1.6 < .8 else PC; sm = 1; br = -.1; bh = .7; nod = 0; ln = 7 * math.sin(t * 9)
    if t > v2 - .2: h, s2 = hop(t, d3 - .05, .36, 1.3); look = cm; tn = 0; br = .25; ln = 0; pw = ease((t - E('d3') - .08) / .1) * (1 - ease((t - E('d3') - .5) / .12))
    if t > GAG: h, s2 = hop(t, GAG + .55 * math.floor((t - GAG) / .55), .4, 1.3); ln = 6 * math.sin(t * 9)
    if t < pin: px, py, h = -40, -40, 0
    p.set(px, py, h, tn, ln, nod, bob('asfar', t) * s2, look, blink(p.seed, t), lid, br, bh, o, .25, sm, pw)
    # the tea jumps when the domino lands
    b = ring(t - land, 7, 7); glass.location.z = .5 * abs(b); glass.rotation_euler = (0, math.radians(3 * b), 0)
    # ---- the camera: (vertical, landscape)
    sh = .16 * ring(t - land, 11, 6) + .07 * ring(t - hit, 12, 8); w = lambda a, b: a if vert else b
    if t < E('d1') + .1:
        q = ease((t - .5) / (E('d1') - .4)); shot(cam, (mix(-1.2, -3.0, q), mix(-19, -14.5, q), mix(3.4, 4.3, q) + sh), (-3.2, 0, 3.6 + sh), w(38, 44), .13, (-3.4, -.6, 3.8))
    elif t < hit - .62:
        q = ease((t - E('d1')) / 2.2); shot(cam, (mix(.2, 1.0, q), mix(-16, -14, q), 5.6), (1.6, 1.6, 4.4), w(38, 42), .12, (1.7, .5, 4.2))
    elif t < p1 - .55: shot(cam, (2.6, -19 + sh, 5.0 + sh), (w(3.3, 3.2), 0, w(3.5, 3.2)), w(38, 46), .16, (4.2, -1.5, 2.4))
    elif t < E('p1') + .12: q = ease((t - p1 + .3) / 1.6); shot(cam, (mix(0, .3, q), mix(-23, -14.5, q), mix(5.4, 3.0, q)), (mix(.2, -.2, q), -3.4, mix(3.3, 2.3, q)), w(38, 44), .15, (-.2, -5.4, 2.4))
    elif t < A + .1: shot(cam, (.8, -13.5, 1.9), (-2.9, 0, 4.1), w(36, 42), .16, (-3.4, -.6, 4))
    elif t < k2 - .12: q = ease((t - A) / 1.2); shot(cam, (0, mix(-25, -28, q), 5.4), (0, 1, mix(4.4, 6.6, q)), w(34, 42), .3, (0, -1, 4))
    elif t < p2 - .12: q = ease((t - k2 + .1) / 1.8); shot(cam, (mix(-1.0, -2.6, q), mix(w(-20, -16.5), w(-15.5, -14.5), q), 4.2), (mix(-1.2, w(-2.9, -2.2), q), 0, w(4.6, 4.3)), w(35, 44), .16, (-3.2, -.6, 4))
    elif t < v1 - .5: shot(cam, (.6, -14.2, 3.3), (-.1, -4.6, 2.9), w(38, 44), .13, (-.2, -5.5, 2.5))
    elif d3 - .12 < t < GAG: q = ease((t - d3) / .5); shot(cam, (-1.7, mix(-19, -17.5, q), 3.3), (w(-2.7, -2.4), -2, 3.1), w(38, 46), .16, (-1.7, -4.2, 2.6))
    else:
        q = ease((t - v1 + .5) / 1.3); e = ease((t - v2 + .3) / .9); shot(cam, (mix(1.5, 0, q), mix(-26, w(-39, -29), q), w(7.8, 7.4)), (0, 2, mix(7.6, w(6.6, 6.9), q) + w(1.2, 0) * e), w(35, 40), .5, (0, 1.5, 6))

if __name__ == '__main__':
    out = sys.argv[4]; os.makedirs(out, exist_ok=True)
    fr = [int(float(x) * FPS) for x in sys.argv[6].split(',')] if sys.argv[5] == 'at' else range(int(sys.argv[5]), min(int(sys.argv[6]), int(END * FPS)) + 1, int(sys.argv[7]) if len(sys.argv) > 7 else 1)
    print('length', round(END, 2), {i: round(S(i), 2) for i in L}, flush=True)
    for f in fr:
        if os.path.exists(os.path.join(out, f'{f:05d}.jpg')): continue
        t = f / FPS; pose(t); pose(t); a = time.time(); C.scene.cycles.seed = f; C.scene.render.filepath = os.path.join(out, f'{f:05d}.jpg'); bpy.ops.render.render(write_still=True); print('frame', f, round(time.time() - a, 1), flush=True)
