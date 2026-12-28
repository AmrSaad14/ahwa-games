import cairocffi as cairo, numpy as np, cv2, math
S=2048; pi=math.pi
def h(c): c=c.lstrip('#'); return tuple(int(c[i:i+2],16)/255 for i in (0,2,4))
def fbm(w,hh,sx,sy,seed,o=5):
    r=np.random.default_rng(seed); a=np.zeros((hh,w),np.float32); k=1
    for i in range(o):
        n=r.normal(0,1,(max(2,int(hh/sy*2**i))+2,max(2,int(w/sx*2**i))+2)).astype(np.float32); a+=k*cv2.resize(n,(w,hh),interpolation=cv2.INTER_CUBIC); k*=.5
    return a
def wood(w,hh,a,b,seed=1,vert=False):
    if vert: return np.rot90(wood(hh,w,a,b,seed)).copy()
    y,x=np.mgrid[0:hh,0:w].astype(np.float32); n=fbm(w,hh,900,120,seed,4); g=fbm(w,hh,500,5,seed+1,2)
    t=.5+.28*np.sin((y/hh*26+n*2.2)*2)+.16*g+.12*n; t=np.clip(t,0,1)[...,None]
    c=np.array(h(a))[None,None]*(1-t)+np.array(h(b))[None,None]*t
    return np.dstack([(c[...,::-1]*255).clip(0,255).astype(np.uint8),np.full((hh,w),255,np.uint8)])
def surf(img): img=np.ascontiguousarray(img); s=cairo.ImageSurface.create_for_data(memoryview(img.reshape(-1)),cairo.FORMAT_ARGB32,img.shape[1],img.shape[0],img.shape[1]*4); s._k=img; return s,cairo.Context(s)
def star(c,x,y,r,n=8,k=.765,a0=0):
    c.new_sub_path()
    for i in range(2*n): a=a0+pi*i/n; q=r if i%2==0 else r*k; (c.move_to if i==0 else c.line_to)(x+q*math.cos(a),y+q*math.sin(a))
    c.close_path()
PEARL,EB,BR,RW,TQ='#f1e9d8','#1c120d','#d8a545','#7a2a18','#1f7f78'
rng=np.random.default_rng(8)
def khatam(c,x0,y0,x1,y1,g):
    c.save(); c.rectangle(x0,y0,x1-x0,y1-y0); c.clip(); c.set_source_rgb(*h(EB)); c.paint(); nx,ny=round((x1-x0)/g),round((y1-y0)/g)
    for j in range(ny+1):
        for i in range(nx+1):
            x,y=x0+(i+.5)*g,y0+(j+.5)*g; p=1-.10*rng.random(); q=np.array(h(PEARL))*p*np.array([1,.97+.05*rng.random(),.95+.08*rng.random()])
            c.set_source_rgb(*np.clip(q,0,1)); star(c,x,y,g*.47); c.fill(); c.set_source_rgb(*h(RW if (i+j)%2 else TQ)); star(c,x,y,g*.25,8,.765,pi/8); c.fill(); c.set_source_rgb(*h(BR)); c.arc(x,y,g*.075,0,2*pi); c.fill()
            c.set_source_rgb(*h(BR)); X,Y=x+g/2,y+g/2; star(c,X,Y,g*.17,4,.5); c.fill()
    c.restore()
def tri(c,x0,y0,L,w,n,vert=False):   # a strip of small triangles
    c.save(); c.translate(x0,y0); (c.rotate(pi/2),c.translate(0,-w)) if vert else 0; c.set_source_rgb(*h(EB)); c.rectangle(0,0,L,w); c.fill(); d=L/n
    for i in range(n): c.set_source_rgb(*(np.array(h(PEARL))*(1-.08*rng.random()))); c.move_to(i*d,w); c.line_to((i+.5)*d,0); c.line_to((i+1)*d,w); c.close_path(); c.fill()
    c.restore()
def frame(c,W,H,m,b,g):   # inlaid frame: brass, triangles, stars, triangles, brass
    def ring(o,w,col): c.set_source_rgb(*h(col)); c.set_line_width(w); c.rectangle(o+w/2,o+w/2,W-2*o-w,H-2*o-w); c.stroke()
    ring(m-8,8,BR); t=22
    for a,bb in ((m,m+t),(m+t+b,m+2*t+b)):
        n=int((W-2*a)/28); tri(c,a,a,W-2*a,t,n); tri(c,a,H-a-t,W-2*a,t,n); n=int((H-2*a)/28); tri(c,a,a,H-2*a,t,n,True); tri(c,W-a-t,a,H-2*a,t,n,True)
    a=m+t; gx=(W-2*a)/round((W-2*a)/b); khatam(c,a,a,W-a,a+b,b) ; khatam(c,a,H-a-b,W-a,H-a,b); khatam(c,a,a,a+b,H-a,b); khatam(c,W-a-b,a,W-a,H-a,b); ring(m+2*t+b,9,BR); return m+2*t+b+9
def save(s,n): s.flush(); cv2.imwrite(f'tex/{n}.png',s._k[...,:3])
# table top, octagon
s,c=surf(wood(S,S,'#2a120a','#6b3218',3))
def octa(r,cx=S/2,cy=S/2):
    for i in range(8): a=pi/8+i*pi/4; (c.move_to if i==0 else c.line_to)(cx+r*math.cos(a),cy+r*math.sin(a))
    c.close_path()
R=S/2/math.cos(pi/8)*math.cos(pi/8)
c.save(); octa(R*1.03); octa(R*.86); c.set_fill_rule(cairo.FILL_RULE_EVEN_ODD); c.clip(); c.set_fill_rule(cairo.FILL_RULE_WINDING); khatam(c,0,0,S,S,64); c.restore()
for r,w,k in ((1.0,16,BR),(.975,30,'#2a120a'),(.955,9,BR),(.862,9,BR),(.845,14,EB),(.832,7,PEARL)): c.set_source_rgb(*h(k)); c.set_line_width(w); octa(R*r); c.stroke()
save(s,'table')
# domino mat: deep green baize in an inlaid frame
W,H=2560,1368; g=np.dstack([np.full((H,W),v,np.float32) for v in (62,84,16)])*(1+.05*fbm(W,H,6,6,5,2)+.05*fbm(W,H,400,400,6,2))[...,None]
s,c=surf(np.dstack([g.clip(0,255).astype(np.uint8),np.full((H,W),255,np.uint8)])); q=frame(c,W,H,20,74,0)
c.set_source_rgba(*h(BR),.55); c.set_line_width(5); c.rectangle(q+34,q+34,W-2*q-68,H-2*q-68); c.stroke()
for r,a in ((250,.5),(232,.3)): c.set_source_rgba(*h(BR),a); c.set_line_width(5); star(c,W/2,H/2,r); c.stroke(); star(c,W/2,H/2,r*.72,8,.765,pi/8); c.stroke()
save(s,'domino'); W,H=2048,1850
# tawla
s,c=surf(wood(W,H,'#c08a4c','#e0b577',9,True)); q=frame(c,W,H,20,62,0); iw=(W-2*q); bar=110; cw=(iw-bar)/12; xs=[q+i*cw+(bar if i>5 else 0) for i in range(12)]; L=(H-2*q)*.42
for i,x in enumerate(xs):
    for top in (0,1):
        d=(i+top)%2; y=q if top else H-q; t=y+L*(1 if top else -1); c.move_to(x+5,y); c.line_to(x+cw-5,y); c.line_to(x+cw/2,t); c.close_path(); c.set_source_rgb(*h('#5a1812' if d else '#173f38')); c.fill_preserve(); c.set_source_rgb(*h(PEARL)); c.set_line_width(4); c.stroke()
        c.set_source_rgb(*h(BR)); c.arc(x+cw/2,t,8,0,2*pi); c.fill()
c.set_source_rgb(*h('#3a190c')); c.rectangle(q+6*cw,q,bar,H-2*q); c.fill(); n=16
khatam(c,q+6*cw+18,q,q+6*cw+bar-18,H-q,bar-36)
save(s,'tawla'); open('tex/tawla.txt','w').write(repr(dict(W=W,H=H,q=q,cw=cw,bar=bar,L=L)))
# chess
W=H=2048; s,c=surf(wood(W,H,'#3a190c','#6d351a',12)); q=frame(c,W,H,16,70,0); c1=wood(W,H,'#ead3a6','#f6e6c4',21)[...,:4]; c2=wood(W,H,'#4b1f10','#7b3c1e',22)[...,:4]; sq=(W-2*q-24)/8; q+=12
s1,_=surf(c1); s2,_=surf(c2)
for i in range(8):
    for j in range(8): c.set_source_surface(s1 if (i+j)%2==0 else s2,-37*i%400-200,-91*j%400-200); c.rectangle(q+i*sq,q+j*sq,sq+.6,sq+.6); c.fill()
c.set_source_rgb(*h(BR)); c.set_line_width(7); c.rectangle(q-3,q-3,8*sq+6,8*sq+6); c.stroke(); save(s,'chess'); open('tex/chess.txt','w').write(repr(dict(W=W,q=q,sq=sq)))
# ludo
s,c=surf(wood(W,H,'#3a190c','#6d351a',14)); q=frame(c,W,H,16,66,0)+10; u=(W-2*q)/15; col=dict(R='#c4202a',G='#128a52',Y='#ffc60a',B='#1c62b8'); cream='#fbf3df'
R_=lambda x,y,w,hh: c.rectangle(q+x*u,q+y*u,w*u,hh*u)
c.set_source_rgb(*h(cream)); R_(0,0,15,15); c.fill()
for k,(x,y) in dict(G=(0,0),Y=(9,0),B=(9,9),R=(0,9)).items():
    c.set_source_rgb(*h(col[k])); R_(x,y,6,6); c.fill(); cx,cy=q+(x+3)*u,q+(y+3)*u; c.set_source_rgba(1,1,1,.16); c.set_line_width(6)
    for r in (2.85*u,2.6*u): star(c,cx,cy,r*1.0); c.stroke()
    c.set_source_rgb(*h(cream)); star(c,cx,cy,2.42*u,8,.88); c.fill_preserve(); c.set_source_rgb(*h(BR)); c.set_line_width(9); c.stroke()
    for a in (-1,1):
        for b in (-1,1): c.set_source_rgb(*h(col[k])); c.arc(cx+a*.85*u,cy+b*.85*u,.55*u,0,2*pi); c.fill(); c.set_source_rgb(*h(cream)); c.arc(cx+a*.85*u,cy+b*.85*u,.40*u,0,2*pi); c.fill()
hm=dict(G=[(i,7) for i in range(1,6)]+[(1,6)],Y=[(7,i) for i in range(1,6)]+[(8,1)],B=[(i,7) for i in range(9,14)]+[(13,8)],R=[(7,i) for i in range(9,14)]+[(6,13)])
for k,v in hm.items():
    for x,y in v: c.set_source_rgb(*h(col[k])); R_(x,y,1,1); c.fill()
c.set_source_rgb(*h('#b9a27c')); c.set_line_width(4)
for i in range(15):
    for j in range(15):
        if (6<=i<=8)!=(6<=j<=8): R_(i,j,1,1); c.stroke()
for x,y in ((8,2),(2,6),(6,12),(12,8)): c.set_source_rgb(*h(BR)); star(c,q+(x+.5)*u,q+(y+.5)*u,.36*u); c.fill()
for k,p in dict(G=((6,6),(6,9)),Y=((6,6),(9,6)),B=((9,6),(9,9)),R=((6,9),(9,9))).items(): c.move_to(q+7.5*u,q+7.5*u); [c.line_to(q+a*u,q+b*u) for a,b in p]; c.close_path(); c.set_source_rgb(*h(col[k])); c.fill()
c.set_source_rgb(*h(cream)); star(c,q+7.5*u,q+7.5*u,.85*u); c.fill_preserve(); c.set_source_rgb(*h(BR)); c.set_line_width(8); c.stroke()
c.set_source_rgb(*h(BR)); c.set_line_width(9); R_(0,0,15,15); c.stroke(); save(s,'ludo'); open('tex/ludo.txt','w').write(repr(dict(W=W,q=q,u=u)))
# estimation baize (round, for the octagon table)
g=np.dstack([np.full((S,S),v,np.float32) for v in (70,92,14)])*(1+.05*fbm(S,S,6,6,5,2)+.05*fbm(S,S,400,400,6,2))[...,None]; s,c=surf(np.dstack([g.clip(0,255).astype(np.uint8),np.full((S,S),255,np.uint8)]))
for r,w in ((.95,8),(.92,4)): c.set_source_rgba(*h(BR),.8); c.set_line_width(w); octa(S/2*r/ math.cos(pi/8)*.96); c.stroke()
for r in (300,276): star(c,S/2,S/2,r); c.set_source_rgba(*h(BR),.45); c.set_line_width(5); c.stroke(); star(c,S/2,S/2,r*.72,8,.765,pi/8); c.stroke()
save(s,'baize')
# mashrabiya screen: white where light passes
s,c=surf(np.dstack([np.zeros((1024,1024,3),np.uint8),np.full((1024,1024),255,np.uint8)])); g=128
for j in range(9):
    for i in range(9): c.set_source_rgb(1,1,1); star(c,i*g,j*g,g*.34); c.fill(); c.set_source_rgb(0,0,0); star(c,i*g,j*g,g*.15); c.fill(); c.set_source_rgb(1,1,1); star(c,(i+.5)*g,(j+.5)*g,g*.24,4,.5,pi/4); c.fill()
save(s,'mash')
# wall tiles
s,c=surf(np.dstack([np.full((1024,1024,3),255,np.uint8)]*1+[np.full((1024,1024),255,np.uint8)])); g=256
for j in range(4):
    for i in range(4):
        x,y=(i+.5)*g,(j+.5)*g; c.set_source_rgb(*h('#e9dfc8')); c.rectangle(i*g,j*g,g,g); c.fill(); c.set_source_rgb(*h('#0f5b57')); star(c,x,y,g*.5); c.fill(); c.set_source_rgb(*h('#e9dfc8')); star(c,x,y,g*.36,8,.765,pi/8); c.fill(); c.set_source_rgb(*h('#b5562b')); star(c,x,y,g*.22); c.fill(); c.set_source_rgb(*h('#e3b457')); c.arc(x,y,g*.07,0,2*pi); c.fill()
        c.set_source_rgb(*h('#123b52')); star(c,i*g,j*g,g*.16,4,.5); c.fill(); c.set_source_rgba(0,0,0,.35); c.set_line_width(4); c.rectangle(i*g,j*g,g,g); c.stroke()
save(s,'tile')
