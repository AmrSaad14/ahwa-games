# Sound and finish: voices + café music (ducked) + effects made here, captions, logo line; frames → mp4.
#   python3 finish.py <frames dir> <out.mp4> [step: frames rendered every n-th]
import json, sys, os, subprocess, glob, math, wave, numpy as np, cv2
from PIL import Image, ImageDraw, ImageFont, features
fd, out = sys.argv[1:3]; RES = '../../unity/Assets/Resources/'; SR = 48000; FPS = 24; W, H = 1080, 1920
TL = json.load(open('voice/timeline.json'))['lines']; L = {l['id']: l for l in TL}; S = lambda i: L[i]['start']; E = lambda i: L[i]['end']; GAG = E('d3') + .75; END = GAG + 2.1; NF = int(END * FPS)
# ---- sound
def rd(p, af='anull'): return np.frombuffer(subprocess.run(['ffmpeg', '-loglevel', 'error', '-i', p, '-af', af, '-f', 'f32le', '-ac', '1', '-ar', str(SR), '-'], capture_output=True, check=True).stdout, np.float32).copy()
N = int(END * SR); fx = np.zeros(N + SR * 3, np.float32); rng = np.random.default_rng(3)
def put(t, a, g=1): k = int(max(0, t) * SR); fx[k:k + len(a)] += a[:len(fx) - k] * g
tt = lambda d: np.arange(int(d * SR)) / SR
def lp(a, k): return np.convolve(a, np.ones(k) / k, 'same')
def slam(): t = tt(.7); return (np.sin(2*np.pi*(70*t + 9*(1-np.exp(-t*30)))) * np.exp(-t*9) * .9 + lp(rng.normal(0, 1, len(t)), 5) * np.exp(-t*60) * .9 + np.sin(2*np.pi*1150*t) * np.exp(-t*70) * .4).astype('f')
def clack(f=1900): t = tt(.12); return ((np.sin(2*np.pi*f*t) + .6*np.sin(2*np.pi*f*1.53*t)) * np.exp(-t*75) * .4 + rng.normal(0, .5, len(t)) * np.exp(-t*220)).astype('f')
def boing(a, b, d=.25): t = tt(d); f = a + (b - a) * (t / d); return (np.sin(2*np.pi*np.cumsum(f)/SR) * np.sin(np.pi*t/d) * .35).astype('f')
def whoosh(d=.5): t = tt(d); return (lp(rng.normal(0, 1, len(t)), 14) * np.sin(np.pi*t/d)**2 * 1.1).astype('f')
def bell(f, d=1.6): t = tt(d); return (sum(np.sin(2*np.pi*f*m*t) * g * np.exp(-t*(2.2+m)) for m, g in ((1, .5), (2.01, .25), (3.9, .12)))).astype('f')
def glassy(): t = tt(.5); return ((np.sin(2*np.pi*3120*t) + .7*np.sin(2*np.pi*4710*t)) * np.exp(-t*14) * .16).astype('f')
put(.0, whoosh(.45), .5); put(.40, slam(), 1.0); put(.44, glassy()); put(.58, glassy(), .5)
hit = S('z1') - .12
for k in range(7): put(hit - .62 + .62 * (1 - (1 - k/7)**1.7), clack(1500 + 140*k), .55)
put(hit - .02, slam(), .55); put(hit, clack(900), .9); pin = S('p1') - .5; put(pin, boing(260, 760, .42)); put(pin + .46, clack(1200), .5)
put(S('d2') - .12, whoosh(.25), .35); A = E('d2') + .15; put(A, whoosh(1.3), .7)
for k, f in enumerate((523, 659, 784, 1047, 1319)): put(A + .25 + k*.13, bell(f), .32)
for k in range(5): put(S('p2') - .2 + .55*k, boing(420, 700, .16), .25)
for p in L['v1']['parts'][1:5]: put(p - .05, clack(2300), .5); put(p - .05, bell(1568, .5), .15)
b = S('v1') + .05
while b < S('v2') - .5: put(b + .4, clack(1000), .28); b += .9
put(S('v2') - .15, whoosh(.4), .4)
for k, f in enumerate((392, 523, 659, 784)): put(S('v2') + .02*k, bell(f), .25)
put(S('d3') - .05, boing(300, 820, .3), .6); put(S('d3') + .31, slam(), .75)
for k, f in enumerate((523, 659, 784, 1047, 1568)): put(GAG + .03*k, bell(f, 2), .34)
vo = rd('voice/voice.wav'); vo = np.pad(vo, (0, max(0, N - len(vo))))[:N]; mus = rd(RES + 'Audio/CafeMusic.ogg'); amb = rd(RES + 'Audio/CafeAmbience.ogg')
mus = np.resize(mus, N); amb = np.resize(amb, N); nz = lambda a, r: a / (np.sqrt((a**2).mean()) + 1e-6) * r
env = lp((np.abs(vo) > .02).astype('f'), int(.3 * SR)); duck = 1 - .62 * np.clip(env * 1.6, 0, 1); t = np.arange(N) / SR
hush = 1 - .85 * np.exp(-((t - S('d3') - .75) / .45) ** 2); fade = np.clip(t / .3, 0, 1) * np.clip((END - t) / .9, 0, 1)
mix = vo * 1.15 + nz(mus, .075) * duck * hush * fade + nz(amb, .012) * fade + fx[:N] * .42 * np.clip((END - t) / .3, 0, 1)
with wave.open('/tmp/pf/mix.wav', 'wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((np.clip(mix, -1, 1) * 32000).astype('<i2').tobytes())
# ---- captions
F = lambda s: ImageFont.truetype(RES + 'Fonts/PlexArabicBold.ttf', s); kw = dict(direction='rtl', language='ar')
COL = dict(dosh=(255, 244, 214), malek=(255, 205, 96), zahr=(255, 120, 104), asfar=(255, 214, 40))
def cap(lines, col, size=86, pad=30):
    f = F(size); lh = int(size * 1.42); im = Image.new('RGBA', (1000, lh * len(lines) + 2 * pad)); d = ImageDraw.Draw(im)
    for i, l in enumerate(lines): d.text((500, pad + i * lh), l, font=f, fill=col + (255,), stroke_width=9, stroke_fill=(28, 10, 6, 255), anchor='ma', **kw)
    return np.array(im)
C = []   # (from, to, picture, y centre)
def say(i, rows, cuts=None, y0=1500):
    a = [S(i)] + [L[i]['parts'][c] for c in (cuts or [])] + [E(i) + .22]
    for r, x, y in zip(rows, a, a[1:]): C.append((x - .04, y - .04, cap(r, COL[L[i]['who']]), y0))
say('d1', [['دُش!'], ['مين يقدر يقفل', 'على عم فتحي؟']], [1]); say('k1', [['محدش بيغلبني!']]); say('z1', [['طاولة!']], y0=1660)
say('p1', [['معلش يا حاج…'], ['أكلتك!']], [1]); say('d2', [['هو انتو كلكو معاه؟!']]); say('k2', [['يا ولاد!'], ['القهوة بقت في جيبي!']], [1])
say('p2', [['إيه يا عم فتحي؟'], ['هتلعب ولا هتتفرج؟']], [1])
say('v1', [['في بورد باتلز!'], ['دومينو'], ['وطاولة'], ['وشطرنج'], ['ولودو'], ['أونلاين مع ناس', 'من مصر كلها']], [1, 2, 3, 4, 5])
say('v2', [['بورد باتلز'], ['نزّلها ببلاش'], ['وتعالى اقعد معانا!']], [1, 2]); say('d3', [['آفلة!']])
def pill():
    im = Image.new('RGBA', (1000, 330)); d = ImageDraw.Draw(im); d.rounded_rectangle((110, 20, 890, 215), 97, fill=(244, 190, 64, 255), outline=(255, 238, 190, 255), width=6)
    d.text((500, 112), 'نزّلها ببلاش', font=F(104), fill=(72, 10, 18, 255), anchor='mm', **kw); d.text((500, 278), 'بورد باتلز', font=F(62), fill=(255, 240, 205, 255), stroke_width=7, stroke_fill=(40, 10, 10, 255), anchor='mm', **kw); return np.array(im)
C.append((GAG + .12, END + 1, pill(), 330))
def lay(im, pic, cy, k):
    if k != 1: pic = cv2.resize(pic, None, fx=k, fy=k, interpolation=cv2.INTER_LINEAR)
    h, w = pic.shape[:2]; x, y = (W - w) // 2, int(cy - h / 2)
    if x < 0: pic = pic[:, -x:-x + W]; w = pic.shape[1]; x = 0
    a = pic[..., 3:].astype(np.uint16); r = im[y:y + h, x:x + w]; r[:] = ((pic[..., :3].astype(np.uint16) * a + r.astype(np.uint16) * (255 - a)) // 255).astype(np.uint8)
def pop(u): u = min(1, max(0, u / .16)) - 1; return .72 + .28 * (u * u * (2.7 * u + 1.7) + 1)
if __name__ == '__main__':
    ff = subprocess.Popen(['ffmpeg', '-loglevel', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', f'{W}x{H}', '-r', str(FPS), '-i', '-', '-i', '/tmp/pf/mix.wav', '-filter_complex', '[1:a]loudnorm=I=-14:TP=-1.2:LRA=9,aformat=sample_rates=48000:channel_layouts=stereo[a]', '-map', '0:v', '-map', '[a]', '-c:v', 'libx264', '-preset', 'medium', '-crf', '17', '-pix_fmt', 'yuv420p', '-colorspace', 'bt709', '-color_primaries', 'bt709', '-color_trc', 'bt709', '-c:a', 'aac', '-b:a', '192k', '-movflags', '+faststart', '-shortest', out], stdin=subprocess.PIPE)
    last = None; miss = 0
    for n in range(NF):
        p = f'{fd}/{n:05d}.jpg'
        if os.path.exists(p): last = cv2.cvtColor(cv2.imread(p), cv2.COLOR_BGR2RGB); last = cv2.resize(last, (W, H), interpolation=cv2.INTER_CUBIC); last = cv2.addWeighted(last, 1.35, cv2.GaussianBlur(last, (0, 0), 2.2), -.35, 0)
        else: miss += 1
        im = last.copy(); t = n / FPS
        for a, b, pic, cy in C:
            if a <= t < b: lay(im, pic, cy, pop(t - a))
        ff.stdin.write(im.tobytes())
    ff.stdin.close(); ff.wait(); print('frames', NF, 'held', miss, 'seconds', round(END, 2))
