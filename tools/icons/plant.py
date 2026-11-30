# The café plant in the table's front corners: broad tropical leaves, lit warm from the lamp, a little out of focus.
import math
from PIL import Image, ImageDraw, ImageFilter, ImageChops
S=3; W=512; N=W*S
out=Image.new('RGBA',(N,N),(0,0,0,0))
def leaf(base, ang, length, width, light, droop):
    bx,by=base; n=60; mid=[]
    for i in range(n+1):
        t=i/n; a=math.radians(ang)-droop*t*t*(1 if ang<90 else -1)
        if i==0: x,y=bx,by
        else:
            px,py,_=mid[-1]; x=px+math.cos(a)*length/n; y=py-math.sin(a)*length/n
        mid.append((x,y,a))
    L=[];R=[]
    for i,(x,y,a) in enumerate(mid):
        t=i/n; w=width*(math.sin(math.pi*t)**0.7)*(1-0.15*t)
        nx,ny=-math.sin(a),-math.cos(a)
        L.append((x+nx*w,y+ny*w)); R.append((x-nx*w,y-ny*w))
    m=Image.new('L',(N,N),0); d=ImageDraw.Draw(m)
    d.polygon([(p[0]*S,p[1]*S) for p in L+R[::-1]],fill=255)
    # colour: dark at the stem, yellow-green towards the tip (lit), one half a little darker
    g=Image.new('RGBA',(N,N)); gd=ImageDraw.Draw(g)
    for i in range(n):
        t=i/n
        c=(int((40+110*t)*light),int((80+120*t)*light),int((20+35*t)*light))
        x0,y0,_=mid[i]; x1,y1,_=mid[i+1]
        w=width*1.3
        gd.line([(x0*S,y0*S),(x1*S,y1*S)],fill=c+(255,),width=int(w*2*S))
    half=Image.new('L',(N,N),0); hd=ImageDraw.Draw(half)
    hd.polygon([(p[0]*S,p[1]*S) for p in R+[(q[0],q[1]) for q in mid][::-1]],fill=70)
    g=Image.composite(Image.new('RGBA',(N,N),(0,0,0,255)),g,half.point(lambda v: v))  # darken one half
    shade=Image.new('RGBA',(N,N),(0,0,0,0)); shade.paste(g,(0,0),m)
    out.alpha_composite(shade)
    vd=ImageDraw.Draw(out)
    vd.line([(q[0]*S,q[1]*S) for q in mid[2:-4]],fill=(int(170*light),int(195*light),90,170),width=int(1.8*S))
for bx,ang,L,wd,li,dr in [(10,150,300,48,0.6,0.5),(25,128,360,58,0.8,0.6),(40,104,390,62,1.0,0.5),(55,82,380,60,1.1,0.55),(70,60,350,56,1.2,0.6),(80,38,320,50,1.25,0.6),(60,20,270,44,1.1,0.4),(30,115,260,46,0.75,0.3),(50,70,250,44,1.3,0.3)]:
    leaf((bx,W-6),ang,L,wd,li,dr)
img=out.resize((W,W),Image.LANCZOS).filter(ImageFilter.GaussianBlur(2.4))
img.save('plant.png')
bg=Image.new('RGBA',(W,W),(30,34,48,255)); bg.alpha_composite(img); bg.convert('RGB').save('check.jpg')
