# The small Facebook mark on the "Continue with Facebook" button (Resources/UI/Icons/facebook.png): a white
# circle with the "f" cut out in Facebook blue, as Meta's login-button guidelines show it. Drawn 4x and scaled down.
from PIL import Image, ImageDraw, ImageFont
import sys
S, K = 192, 4
N = S * K
BLUE = (24, 119, 242, 255)
im = Image.new('RGBA', (N, N), (0, 0, 0, 0))
d = ImageDraw.Draw(im)
d.ellipse((0, 0, N - 1, N - 1), fill=(255, 255, 255, 255))
font = ImageFont.truetype('/usr/share/fonts/truetype/google-fonts/Poppins-Bold.ttf', int(N * 1.02))
box = d.textbbox((0, 0), 'f', font=font)
w = box[2] - box[0]
x = N * 0.56 - w / 2 - box[0]
y = N - box[3] + N * 0.10   # the f runs off the bottom of the circle, like the real mark
mask = Image.new('L', (N, N), 0)
ImageDraw.Draw(mask).text((x, y), 'f', font=font, fill=255)
circle = Image.new('L', (N, N), 0); ImageDraw.Draw(circle).ellipse((0, 0, N - 1, N - 1), fill=255)
from PIL import ImageChops
mask = ImageChops.multiply(mask, circle)
im.paste(Image.new('RGBA', (N, N), BLUE), (0, 0), mask)
im.resize((S, S), Image.LANCZOS).save(sys.argv[1] if len(sys.argv) > 1 else 'unity/Assets/Resources/UI/Icons/facebook.png')
