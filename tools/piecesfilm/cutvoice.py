# The voices from the recorded lines (the ad-voice, ad-voice-salon, ad-voice-cartoon and game-voice releases, in <src>):
# cuts, pitches each for its piece, lays them out in time. Writes voice/{voice.wav,timeline.json,mouth.json}.
import json, os, subprocess, sys, numpy as np, wave
SR = 48000; src = sys.argv[1]; os.makedirs('voice', exist_ok=True)
# id, who, before, file, [(from, to), ...] pieces kept, pause between them, semitones, tempo, text
CUT = [
 ('d1', 'dosh', .8, 'ad-voice-cartoon/f1', [(.12, .75), (1.46, 3.6)], .1, -1, 1.1, 'دُش! مين يقدر يقفل على عم فتحي؟'),
 ('k1', 'malek', .4, 'ad-voice/l4', [(.12, 1.55)], 0, -1.5, .97, 'محدش بيغلبني!'),
 ('z1', 'zahr', .85, 'ad-voice-salon/f2', [(1.26, 2.0)], 0, 8, 1, 'طاولة!'),
 ('p1', 'asfar', 1.15, 'ad-voice-salon/m1', [(.16, 1.3), (1.46, 2.3)], .06, 5, 1.1, 'معلش يا حاج، أكلتك!'),
 ('d2', 'dosh', .3, 'ad-voice-salon/f4', [(.16, 1.7)], 0, -1, 1, 'هو انتو كلكو معاه؟!'),
 ('k2', 'dosh', 1.45, 'ad-voice-cartoon/f4', [(.15, 1.1), (1.41, 3.05)], .08, -1, 1.08, 'يا ولاد، القهوة بقت في جيبي!'),
 ('p2', 'asfar', .25, 'ad-voice-cartoon/n1', [(.13, 1.55), (1.7, 3.3)], .06, 4, 1.12, 'إيه يا عم فتحي، هتلعب ولا هتتفرج؟'),
 ('v1', 'zahr', .6, 'ad-voice-cartoon/z2', [(.15, 1.35), (1.97, 2.68), (2.96, 3.72), (4.21, 4.98), (5.31, 6.02), (6.66, 8.55)], .08, 3, 1.1, 'في بورد باتلز! دومينو، وطاولة، وشطرنج، ولودو. أونلاين مع ناس من مصر كلها.'),
 ('v2', 'dosh', .35, 'ad-voice/l7', [(.14, 1.25), (1.51, 2.75), (2.99, 4.45)], .1, -1, 1.09, 'بورد باتلز، نزّلها ببلاش، وتعالى اقعد معانا!'),
 ('d3', 'asfar', .35, 'game-voice/afla_nada', [(.14, .85)], 0, 4, .95, 'آفلة!')]
def rd(p, af='anull'): return np.frombuffer(subprocess.run(['ffmpeg', '-loglevel', 'error', '-i', p, '-af', af, '-f', 'f32le', '-ac', '1', '-ar', str(SR), '-'], capture_output=True, check=True).stdout, np.float32)
def wr(p, a):
    with wave.open(p, 'wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((np.clip(a, -1, 1) * 32767).astype('<i2').tobytes())
T = 0; lines = []; out = np.zeros(SR * 60, np.float32); who = {}
for i, w, bef, f, segs, gap, semi, tempo, text in CUT:
    a = rd(f'{src}/{f}.wav'); parts = []; at = []; n = 0; fd = int(.012 * SR)
    for s, e in segs:
        q = a[int(s * SR):int(e * SR)].copy(); q[:fd] *= np.linspace(0, 1, fd); q[-fd:] *= np.linspace(1, 0, fd); at.append(n / SR / tempo); parts += [q, np.zeros(int(gap * SR), np.float32)]; n += len(q) + int(gap * SR)
    wr('voice/_t.wav', np.concatenate(parts)[:n - int(gap * SR)]); q = rd('voice/_t.wav', f'rubberband=pitch={2 ** (semi / 12):.5f}:tempo={tempo}:formant=shifted')
    q = q / (np.sqrt((q[np.abs(q) > .02] ** 2).mean()) + 1e-6) * .16; T += bef; k = int(T * SR); out[k:k + len(q)] += q; d = len(q) / SR
    lines.append(dict(id=i, who=w, start=round(T, 3), end=round(T + d, 3), text=text, parts=[round(T + x, 3) for x in at])); T += d
out = out[:int((T + 4) * SR)]; os.remove('voice/_t.wav'); wr('voice/voice.wav', np.tanh(out * 1.1) * .9)
N = int((T + 4) * 30); op = []; wh = []; h = SR // 30
for n in range(N):
    e = float(np.sqrt((out[n * h:(n + 1) * h] ** 2).mean() + 1e-12)); t = n / 30; l = next((l for l in lines if l['start'] <= t < l['end']), None); wh.append(l['who'] if l else ''); op.append(min(1, max(0, e - .012) / .2) ** .75 if l else 0)
sm = [op[0]] + [.25 * op[i - 1] + .5 * op[i] + .25 * op[i + 1] for i in range(1, N - 1)] + [0]
json.dump(dict(lines=lines), open('voice/timeline.json', 'w'), ensure_ascii=False, indent=1); json.dump(dict(open=[round(x, 3) for x in sm], who=wh), open('voice/mouth.json', 'w'))
print([(l['id'], l['start'], l['end']) for l in lines], 'mouth max', max(sm))
