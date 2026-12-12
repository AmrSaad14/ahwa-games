# The store listing's gameplay video, from the frames of the game's "-storefilm" run (App.StoreFilmRun):
# the parts marked in film.txt, each trimmed to its length, a short Arabic caption on each, quick cross-fades,
# and the game's café music. App Store previews: 15–30 s, 1920×886, 30 fps, H.264, stereo AAC.
#   python3 cut.py <frames dir> <film.txt> <music.ogg> <font.ttf> <out.mp4> <width> <height> <seconds>
import os, shutil, subprocess, sys
from PIL import Image, ImageDraw, ImageFont, features

frames, marks_path, music, font_path, out, W, H, total = sys.argv[1:9]
W, H, total = int(W), int(H), float(total)
FPS = 30

# the parts, in order, with their length (seconds) and caption
PLAN = [
    ("cafe",   3.0, "قهوة بلدي في جيبك"),
    ("domino", 7.0, "دومينو"),
    ("tawla",  6.0, "طاولة"),
    ("chess",  5.0, "شطرنج"),
    ("ludo",   5.0, "لودو"),
    ("home",   3.0, "العب مع صحابك أو ضد الكمبيوتر"),
]
scale = total / sum(p[1] for p in PLAN)
marks = []
for line in open(marks_path, encoding="utf-8"):
    f, tag = line.split(maxsplit=1)
    marks.append((int(f), tag.strip()))
starts = {tag: f for f, tag in marks}
ends = {}
for i, (f, tag) in enumerate(marks):
    nxt = next((g for g, _ in marks[i + 1:] if g > f), None)
    ends[tag] = nxt
n_frames = len([x for x in os.listdir(frames) if x.endswith(".png")])
print("marks", marks, "frames", n_frames, "raqm", features.check("raqm"))

def shape(text):
    if features.check("raqm"): return text, {"direction": "rtl", "language": "ar"}
    import arabic_reshaper
    from bidi.algorithm import get_display
    return get_display(arabic_reshaper.reshape(text)), {}

font = ImageFont.truetype(font_path, int(H * 0.062))
def caption(text):
    t, kw = shape(text)
    probe = ImageDraw.Draw(Image.new("RGBA", (10, 10)))
    x0, y0, x1, y1 = probe.textbbox((0, 0), t, font=font, **kw)
    pw, ph = x1 - x0 + int(H * 0.09), y1 - y0 + int(H * 0.045)
    im = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle((0, 0, pw - 1, ph - 1), radius=ph // 2, fill=(28, 18, 10, 200), outline=(212, 170, 92, 255), width=max(2, H // 300))
    d.text((pw // 2 - (x1 - x0) // 2 - x0, ph // 2 - (y1 - y0) // 2 - y0), t, font=font, fill=(250, 226, 170, 255), **kw)
    return im

def frame_img(i):
    im = Image.open(os.path.join(frames, f"f{i:04d}.png")).convert("RGB")
    if im.size != (W, H):
        # fill the frame (crop the edges), never stretch
        s = max(W / im.width, H / im.height)
        im = im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS)
        l, t = (im.width - W) // 2, (im.height - H) // 2
        im = im.crop((l, t, l + W, t + H))
    return im

seq = out + ".seq"
shutil.rmtree(seq, ignore_errors=True); os.makedirs(seq)
k = 0
prev_tail = None   # the last few frames of the part before, for the cross-fade
XF = 6             # cross-fade frames
for tag, secs, text in PLAN:
    if tag not in starts:
        print("missing part", tag); continue
    a = starts[tag]
    b = ends.get(tag) or n_frames
    want = round(secs * scale * FPS)
    have = b - a
    # most parts start a moment in: the first move is a beat after the deal
    skip = max(0, min(int(FPS * 0.4), have - want)) if tag not in ("cafe", "home") else 0
    idx = list(range(a + skip, min(b, a + skip + want)))
    # a part shorter than planned holds its last frame
    while len(idx) < want and idx: idx.append(idx[-1])
    cap = caption(text)
    print(tag, "frames", a, b, "using", len(idx))
    if prev_tail is not None: k -= XF   # the cross-fade replaces the last frames of the part before
    for j, i in enumerate(idx):
        im = frame_img(i)
        if prev_tail is not None and j < XF:
            im = Image.blend(prev_tail[j], im, (j + 1) / (XF + 1))
        # the caption fades in over a third of a second, at the top
        alpha = min(1.0, j / (FPS * 0.33))
        if alpha > 0:
            c = cap.copy()
            if alpha < 1: c.putalpha(c.getchannel("A").point(lambda v: int(v * alpha)))
            base = im.convert("RGBA"); base.alpha_composite(c, ((W - c.width) // 2, int(H * 0.035))); im = base.convert("RGB")
        im.save(os.path.join(seq, f"{k:05d}.png"), compress_level=1)
        k += 1
    prev_tail = [Image.open(os.path.join(seq, f"{k - XF + q:05d}.png")).convert("RGB") for q in range(XF)] if len(idx) >= XF else None

for f in os.listdir(seq):
    if int(f.split(".")[0]) >= k: os.remove(os.path.join(seq, f))
dur = k / FPS
print("frames", k, "seconds", round(dur, 2))
subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-framerate", str(FPS), "-i", os.path.join(seq, "%05d.png"),
    "-stream_loop", "-1", "-i", music,
    "-filter_complex", f"[1:a]atrim=0:{dur:.3f},afade=t=in:st=0:d=0.6,afade=t=out:st={max(0, dur - 1.2):.3f}:d=1.2,aformat=sample_rates=48000:channel_layouts=stereo[a]",
    "-map", "0:v", "-map", "[a]", "-c:v", "libx264", "-profile:v", "high", "-level", "4.0", "-pix_fmt", "yuv420p", "-r", str(FPS),
    "-b:v", "11M", "-maxrate", "12M", "-bufsize", "24M", "-c:a", "aac", "-b:a", "256k", "-ar", "48000", "-ac", "2",
    "-t", f"{dur:.3f}", "-movflags", "+faststart", out], check=True)
shutil.rmtree(seq, ignore_errors=True)
print("wrote", out)
