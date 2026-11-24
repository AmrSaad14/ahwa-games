"""English versions of the drawn chat stickers (Resources/UI/Stickers/s_*.png -> s_*_en.png).

The Arabic words are painted out (the card's own colour filled in under them), and the English words are written
in their place, white with the same dark outline, tilted with the card.
Run: python3 tools/stickers/english.py
"""
import os
import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
DIR = os.path.join(HERE, '..', '..', 'unity', 'Assets', 'Resources', 'UI', 'Stickers')
FONT = os.path.join(HERE, '..', '..', 'unity', 'Assets', 'Resources', 'Fonts', 'PoppinsBold.ttf')
WORDS = {
    's_yasater': 'Yikes!', 's_allem': 'Schooled!', 's_khalasna': 'Hurry up!', 's_halawa': 'Sweet!',
    's_afla': 'Locked!', 's_hazz': 'What luck!', 's_rakkez': 'Focus, boss!', 's_teesh': 'Next time!',
}


def card_mask(rgba):
    a = rgba[:, :, 3] > 200
    rgb = rgba[:, :, :3].astype(int)
    white = (rgb.min(axis=2) > 205) & a
    inner = a & ~white
    # the card face: the coloured inside, closed so the words inside it are included
    face = cv2.morphologyEx(inner.astype(np.uint8), cv2.MORPH_CLOSE, np.ones((25, 25), np.uint8))
    face = cv2.erode(face, np.ones((5, 5), np.uint8))
    return a, white, face.astype(bool)


def make(key, text):
    im = Image.open(os.path.join(DIR, key + '.png')).convert('RGBA')
    rgba = np.array(im)
    a, white, face = card_mask(rgba)
    # the words: white (and their dark outline) inside the card face, below the emoji (the lower 55% of the face)
    ys, xs = np.nonzero(face)
    top, bot = ys.min(), ys.max()
    cut = top + int((bot - top) * 0.42)
    tail = bot - int((bot - top) * 0.13)   # the speech-bubble tail stays
    rgb = rgba[:, :, :3].astype(int)
    dark = rgb.max(axis=2) < 90
    words = (white | dark) & face
    words[:cut, :] = False
    # the speech-bubble tail (the white mark that reaches the bottom edge of the card) stays
    n, lab, stats, _ = cv2.connectedComponentsWithStats((white & (np.arange(white.shape[0])[:, None] >= tail)).astype(np.uint8))
    keep = np.zeros_like(words)
    best = max(range(1, n), key=lambda i: (stats[i, cv2.CC_STAT_TOP] + stats[i, cv2.CC_STAT_HEIGHT], stats[i, cv2.CC_STAT_AREA]), default=0)
    if best: keep = cv2.dilate((lab == best).astype(np.uint8), np.ones((9, 9), np.uint8)).astype(bool)
    words &= ~keep
    words = cv2.dilate(words.astype(np.uint8), np.ones((7, 7), np.uint8)).astype(bool) & face & ~keep
    bgr = cv2.cvtColor(rgba[:, :, :3], cv2.COLOR_RGB2BGR)
    filled = cv2.inpaint(bgr, words.astype(np.uint8) * 255, 9, cv2.INPAINT_TELEA)
    out = rgba.copy()
    out[:, :, :3] = cv2.cvtColor(filled, cv2.COLOR_BGR2RGB)
    # the card's tilt
    cnts, _ = cv2.findContours(face.astype(np.uint8), cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
    box = cv2.boxPoints(cv2.minAreaRect(max(cnts, key=cv2.contourArea)))
    edges = [(box[(i + 1) % 4] - box[i]) for i in range(4)]
    e = max(edges, key=lambda v: abs(v[0]) / (abs(v[1]) + 1e-6))   # the most level edge: the card's top or bottom
    if e[0] < 0: e = -e
    ang = float(np.degrees(np.arctan2(e[1], e[0])))                 # image y points down: positive = clockwise
    w = max(float(np.hypot(*v)) for v in edges)
    # where the words were (their centre), and how wide the card is there
    wy, wx = np.nonzero(words)
    tx, ty = (wx.min() + wx.max()) / 2, (wy.min() + wy.max()) / 2
    size = 46
    while size > 16:
        f = ImageFont.truetype(FONT, size)
        l, t, r, b = f.getbbox(text, stroke_width=4)
        if r - l <= w * 0.82: break
        size -= 2
    layer = Image.new('RGBA', (r - l + 20, b - t + 20), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    d.text((10 - l, 10 - t), text, font=f, fill=(255, 255, 255, 255), stroke_width=4, stroke_fill=(40, 22, 12, 230))
    layer = layer.rotate(-ang, resample=Image.BICUBIC, expand=True)
    res = Image.fromarray(out)
    res.alpha_composite(layer, (int(tx - layer.width / 2), int(ty - layer.height / 2)))
    res.save(os.path.join(DIR, key + '_en.png'))
    print(key, text, 'tilt', round(ang, 1), 'size', size)


if __name__ == '__main__':
    for k, t in WORDS.items():
        make(k, t)
