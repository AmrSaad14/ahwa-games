# New look: you sit at an inlaid Egyptian table, the café regulars sit round it.  python3 scene.py <shot> <w> <h> <spp> <out>
import sys, os; T='/home/claude/ahwa-games/tools/'; sys.path[:0]=[T+'castfilm',T+'piecesfilm']; HERE=os.path.dirname(os.path.abspath(__file__))+'/'
SHOT,W_,H_,SPP,OUT=sys.argv[1],*map(int,sys.argv[2:5]),sys.argv[5]; sys.argv=sys.argv[:1]
from set5 import *; import random; HERE='/home/claude/newlook/'
cam=setup(W_,H_,SPP); s=C.scene; s.view_settings.look='None'; s.view_settings.view_transform='Khronos PBR Neutral'; s.view_settings.exposure=float(os.environ.get('EXPO','.25')); s.cycles.adaptive_threshold=.02; s.cycles.max_bounces=5; s.cycles.diffuse_bounces=2; s.cycles.glossy_bounces=2; s.cycles.transmission_bounces=5; s.cycles.transparent_max_bounces=8; s.render.image_settings.quality=96
def tex(name,file,rough=.3,coat=.5,emit=0,rep=None,bump=0,metal=0):
    m=D.materials.new(name); m.use_nodes=True; nt=m.node_tree; b=next(n for n in nt.nodes if n.type=='BSDF_PRINCIPLED'); t=nt.nodes.new('ShaderNodeTexImage'); t.image=D.images.load(HERE+'tex/'+file+'.png',check_existing=True)
    if rep: u,mp=nt.nodes.new('ShaderNodeUVMap'),nt.nodes.new('ShaderNodeMapping'); mp.inputs['Scale'].default_value=(*rep,1); nt.links.new(u.outputs[0],mp.inputs[0]); nt.links.new(mp.outputs[0],t.inputs[0])
    nt.links.new(t.outputs[0],b.inputs['Base Color']); b.inputs['Roughness'].default_value=rough; b.inputs['Coat Weight'].default_value=coat; b.inputs['Coat Roughness'].default_value=.12
    if emit: nt.links.new(t.outputs[0],b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value=emit
    return m
def sheet(name,pts,m,uv=((0,0),(1,0),(1,1),(0,1))):
    o=mesh(name,pts,[tuple(range(len(pts)))],None,m,False); l=o.data.uv_layers.new(name='UVMap'); [setattr(l.data[i],'uv',q) for i,q in enumerate(uv)]; return o
GOLD=mat('Gold','#dfa945',.2,1); BRASS=mat('Brass2','#c99238',.28,1); WAL=wood('WalnutX','#25100a','#5b2a15',9); IV=mat('Ivory','#f4ead4',.22,coat=.7,bump=.03,bscale=60); INK=mat('Ink','#130e0b',.25,coat=.8)
# ---- the table: an octagon with a mother-of-pearl band, brass edge
TY=.90; TR=.735
def table(topmat='table'):
    ap=TR*cos(pi/8); P=[(TR*cos(pi/8+i*pi/4),TR*sin(pi/8+i*pi/4)) for i in range(8)]
    o=sheet('top',[(x,TY+y,0) for x,y in P],tex('Top',topmat,.32,.6 if topmat=='table' else 0),[(.5+x/ap/2,.5+y/ap/2) for x,y in P])
    def prism(r,z0,z1,m,b=.006):
        v=[(r*cos(pi/8+i*pi/4),TY+r*sin(pi/8+i*pi/4),z) for z in (z0,z1) for i in range(8)]; f=[tuple(range(7,-1,-1)),tuple(range(8,16))]+[(i,(i+1)%8,8+(i+1)%8,8+i) for i in range(8)]; o=mesh('pr',v,f,None,m,False); md=o.modifiers.new('b','BEVEL'); md.width=b; md.segments=4; return o
    prism(TR*1.012,-.030,-.0012,GOLD,.004); prism(TR*1.0,-.085,-.030,WAL); prism(TR*.93,-.16,-.085,WAL)
def board(name,w,d,y=.88,h=.022,rough=.3,coat=.6):
    rbox('bd',(w+.016,d+.016,h),.006,None,WAL,(0,y,h/2-.0005),4); rbox('bg',(w+.006,d+.006,h),.003,None,GOLD,(0,y,h/2),2)
    sheet('bt',[(-w/2,y-d/2,h+.0006),(w/2,y-d/2,h+.0006),(w/2,y+d/2,h+.0006),(-w/2,y+d/2,h+.0006)],tex('B'+name,name,rough,coat)); deep('B'+name,*{'ludo':(1.35,.62),'domino':(1.1,.72),'tawla':(1.1,.85),'chess':(1.15,.88)}[name]); return h+.0006
def deep(m,sat,val):
    nt=D.materials[m].node_tree; b=next(q for q in nt.nodes if q.type=='BSDF_PRINCIPLED'); t=next(q for q in nt.nodes if q.type=='TEX_IMAGE'); x=nt.nodes.new('ShaderNodeHueSaturation'); x.inputs['Saturation'].default_value=sat; x.inputs['Value'].default_value=val; nt.links.new(t.outputs[0],x.inputs['Color']); nt.links.new(x.outputs[0],b.inputs['Base Color'])
meta=lambda n: eval(open(HERE+f'tex/{n}.txt').read())
PIP={0:[],1:[(0,0)],2:[(-1,1),(1,-1)],3:[(-1,1),(0,0),(1,-1)],4:[(a,b) for a in(-1,1) for b in(-1,1)],5:[(a,b) for a in(-1,1) for b in(-1,1)]+[(0,0)],6:[(a,b) for a in(-1,1) for b in(-1,0,1)]}
def tile(a,b,w=.040,back=None):   # face up (z), long side along y
    r=empty('tl'); L,t=w*2,w*.27; rbox('t',(w,L,t),w*.10,r,IV,(0,0,0),5); rbox('tb',(w*1.002,L*1.001,t*.42),w*.09,r,back or mat('Ebony','#8c1420',.3,coat=.8),(0,0,-t*.33),4)
    rbox('ln',(w*.74,w*.035,w*.02),w*.004,r,BRASS,(0,0,t/2),1); ball('pn',w*.06,r,BRASS,(0,0,t/2),(1,1,.5),16)
    for n,s_ in ((a,1),(b,-1)):
        for x,y in PIP[n]: ball('p',w*.088,r,INK,(x*w*.27,s_*L/4+y*w*.27,t/2-.0002),(1,1,.22),18)
    return r
def checker(m,r=.026,t=.0125):
    e=empty('ck'); lathe('c',disc_prof(r,t),e,m,56); lathe('cg',[(r*.60,t*.80),(r*.66,t*.80)],e,GOLD,48).location=(0,0,.0006); return e
def tea_(x,y,k=.0105): t=tea(x,y,k); return t
# ---- the café behind: arches with lit mashrabiya, tiled dado, brass lanterns
def cafe_new(warm=1):
    Y=3.7; Z=-1.05; wall=mat('Plaster','#0d3436',.9,bump=.25,bscale=5); rbox('wall',(14,.2,6),.01,None,wall,(0,Y+.1,1.6),1)
    sheet('dado',[(-7,Y-.02,-1.2),(7,Y-.02,-1.2),(7,Y-.02,-.78),(-7,Y-.02,-.78)],tex('Tiles','tile',.35,.3,rep=(8.3,.25))); rbox('rail',(14,.10,.07),.015,None,WAL,(0,Y-.05,-.75),2); rbox('rail',(14,.08,.012),.004,None,GOLD,(0,Y-.07,-.708),1)
    for k in range(-2,3):
        x=(k+.0)*1.50; w,z0,z1=.50,-.62,.12; n=28; arc=[(w*cos(pi*i/n),z1+w*1.12*sin(pi*i/n)) for i in range(n+1)]; pts=[(-w,z0),(w,z0)]+arc
        sheet('mash',[(x+a,Y-.03,b) for a,b in pts],tex('Mash%d'%k,'mash',.6,0,emit=0,rep=(1.0,1.45)),[((a+w)/(2*w),(b-z0)/(z1+w-z0)) for a,b in pts])
        m=D.materials['Mash%d'%k]; b=next(q for q in m.node_tree.nodes if q.type=='BSDF_PRINCIPLED'); t=next(q for q in m.node_tree.nodes if q.type=='TEX_IMAGE'); mx=m.node_tree.nodes.new('ShaderNodeValToRGB'); mx.color_ramp.elements[0].color=srgb('#1a0c06'); mx.color_ramp.elements[1].color=srgb('#ffb257'); m.node_tree.links.new(t.outputs[0],mx.inputs[0]); m.node_tree.links.new(mx.outputs[0],b.inputs['Base Color']); m.node_tree.links.new(mx.outputs[0],b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value=.62*warm
        fr=[(x-w-.05,Y-.06,z0-.02)]+[(x-(w+.05)*cos(pi*i/12),Y-.06,z1+(w+.05)*1.12*sin(pi*i/12)) for i in range(13)]+[(x+w+.05,Y-.06,z0-.02)]; tube('fr',fr,[.045]*len(fr),None,WAL); tube('fr2',[(a,b-.045,c) for a,b,c in fr],[.010]*len(fr),None,GOLD)
        x2=x+.75; ball('sc',.075,None,mat('Globe','#ffd9a0',.4,emit=3.5*warm),(x2,Y-.16,.12),(1,1,1.15),24); tube('sa',[(x2,Y-.02,-.10),(x2,Y-.12,-.12),(x2,Y-.16,0)],[.012,.012,.018],None,BRASS)
    rn=random.Random(4)
    for i,(x,y,z) in enumerate([(-1.15,2.25,.42),(1.18,2.3,.46),(-.72,2.9,.38),(.80,2.95,.36),(-1.9,2.6,.30),(1.95,2.65,.34)]):   # lanterns
        r=empty('lan',None,(x,y,z)); g=mat('LGlass%d'%(i%3),('#ffb14a','#ff8a3a','#5fe0cf')[i%3],.3,emit=3.2*warm); lathe('g',catmull([(.045,-.12),(.085,-.06),(.095,.02),(.07,.10),(.04,.14)],6),r,g,8)
        for a in range(8): q=2*pi*a/8; tube('rb',[(rr*1.05*cos(q),rr*1.05*sin(q),zz) for rr,zz in ((.045,-.12),(.085,-.06),(.095,.02),(.07,.10),(.04,.14))],[.005]*5,r,BRASS)
        lathe('cp',catmull([(.05,.135),(.062,.15),(.03,.20),(.012,.24),(.001,.26)],5),r,BRASS,24); lathe('bt',catmull([(.05,-.115),(.04,-.135),(.015,-.16),(.001,-.18)],5),r,BRASS,24); tube('ch',[(0,0,.25),(0,0,2.5)],[.004,.004],r,BRASS)
    for j,(y,z,sag) in enumerate(((3.3,.62,.16),(2.7,.70,.2))):
        for i in range(-16,17): x=i*.26+j*.1; q=((x+1.3)%2.6)/2.6; ball('bl',.018,None,mat('LB2','#ffc173',.5,emit=14*warm),(x,y,z-sag*4*q*(1-q)),(1,1,1.35),10)
    area('Key',(-1.5,-.7,1.75),(0,1.4,.40),120,.9,'#fff0dc'); area('Fill',(1.9,-.4,1.1),(0,1.4,.35),30,1.8,'#bfe6ff'); area('RimL',(-1.3,2.9,1.55),(0,1.45,.5),95,.5,'#ffc182'); area('RimR',(1.45,2.8,1.4),(0,1.45,.5),90,.5,'#7fe6dc'); area('TableL',(0,1.05,1.75),(0,.95,0),20,.8,'#ffe9c8'); area('Room',(0,2.6,3.0),(0,3.6,.5),120,2.5,'#ffcf97')
    sheet('floor',[(-7,0,-1.18),(7,0,-1.18),(7,Y,-1.18),(-7,Y,-1.18)],tex('Floor','tile',.35,.2,rep=(9,2.4)));  fm=D.materials['Floor']; nt=fm.node_tree; b=next(q for q in nt.nodes if q.type=='BSDF_PRINCIPLED'); hs=nt.nodes.new('ShaderNodeHueSaturation'); hs.inputs['Value'].default_value=.22; hs.inputs['Saturation'].default_value=.7; t=next(q for q in nt.nodes if q.type=='TEX_IMAGE'); nt.links.new(t.outputs[0],hs.inputs['Color']); nt.links.new(hs.outputs[0],b.inputs['Base Color'])
    for x,y in ((-1.75,2.6),(1.8,2.65),(-2.5,1.6),(2.6,1.7)):
        lathe('rt',catmull([(1e-3,0),(.36,0),(.38,.015),(.36,.03),(1e-3,.03)],3),None,WAL,48).location=(x,y,-.46); lathe('rg',[(.375,.005),(.385,.015),(.375,.026)],None,GOLD,48).location=(x,y,-.46); lathe('rl',catmull([(.03,-.72),(.05,-.4),(.03,0)],4),None,BRASS,20).location=(x,y,-.46); ball('cd',.035,None,mat('Candle','#ffb45a',.4,emit=16*warm),(x,y,-.36),(1,1,1.3),16); tea(x+.14,y-.1,.010).location.z=-.43
    for n in ('Key','Fill','RimL','RimR','TableL','Room'): D.objects[n].visible_glossy=n in ('Key',)
    w=D.worlds.new('W'); s.world=w; w.use_nodes=True; b=next(q for q in w.node_tree.nodes if q.type=='BACKGROUND'); b.inputs[0].default_value=srgb('#3f5f66'); b.inputs[1].default_value=.42
# ---- people
import re
F5=open(T+'castfilm/film5.py',encoding='utf8').read(); exec(F5[F5.index('H = dict('):F5.index('def lh(')])
H['play']=((.05,-.52,1.185),(.8,.2,-1),(-.2,-1,-.25),0,(24,30,55,65)); H['rest']=((.19,-.36,1.165),(.8,.2,-1),(-.55,-1,-.05),0,18); H['cards']=((.075,-.33,1.235),(.6,.3,-1),(-.35,-.55,.75),35,(40,44,48,52)); H['think']=H['chin']
def person(a,loc,turn=0,face={},L='rest',R='rest',look=(0,0,.9),lean=2,side=0,twist=0,tilt=0,nod=0,sit=1,k=.7,h=None,raw=0):
    fz=a.eyeR['L'].translation.z; a.show(True); a.begin(loc,turn); K_=.80*1.571/fz if sit and not raw else 1; a.M=a.M@Matrix.Scale(K_,4); a.M.translation.z=(.150-1.165*K_ if sit and not raw else loc[2])-globals().get('SINK',0); a.rig.matrix_world=a.M; a.Mi=a.M.inverted(); sit and a.sit()
    a.turn('Spine',x=lean*.4,y=side*.4,z=twist*.35); a.turn('Spine1',x=lean*.35,y=side*.3,z=twist*.35); a.turn('Spine2',x=lean*.25,y=side*.3,z=twist*.3)
    if a.name=='Mona':
        q0=a.R[MX+'Spine'].translation
        for q in 'RL': a.arm(q,(q0.x+(.065 if q=='L' else -.065),q0.y-(.28 if q=='L' else .245),q0.z+(.112 if q=='L' else .10)),(.9,.35,-1),(-1,-.21,-.11),world=False); a.fingers(q,18)
    else:
        for q,n in (('L',L),('R',R)): p=H[n]; t=Vector(p[0]); t.x*=1 if q=='L' else -1; t.z=(t.z+(fz-1.571)*cl((t.z-1.17)/.3)) if sit else t.z*fz/1.571; a.arm(q,a.M@t,p[1],p[2],p[3]); a.fingers(q,p[4])
    a.look(look,k,tilt=tilt,nod=nod); f={**dict(up=.22,smile=.35),**face}
    if a.name in('AmFathi','Ziko','CaptainSami','HajjMahmoud') and f.get('down',0)<.3: f['sad']=f.get('sad',0)+.35; f['up']+=.15
    a.face(**f); a.end()
def groom():
    for m in D.materials:
        if m.node_tree and re.search('hair|beard|moust|brow',m.name,re.I) and not m.get('gr'):
            m['gr']=1; nt=m.node_tree; b=next((q for q in nt.nodes if q.type=='BSDF_PRINCIPLED'),None)
            if not b or b.inputs['Normal'].is_linked: continue
            tc,mp,n,bp=(nt.nodes.new('ShaderNode'+q) for q in ('TexCoord','Mapping','TexNoise','Bump')); mp.inputs['Scale'].default_value=(260,260,9); n.inputs['Detail'].default_value=4; bp.inputs['Strength'].default_value=.55; bp.inputs['Distance'].default_value=.004; L=nt.links.new; L(tc.outputs['Object'],mp.inputs[0]); L(mp.outputs[0],n.inputs[0]); L(n.outputs[0],bp.inputs['Height']); L(bp.outputs[0],b.inputs['Normal']); b.inputs['Roughness'].default_value=.42; print(end='')
def load(names):
    A=cast5(names); 'HajjMahmoud' in A and vest(A['HajjMahmoud']); return A
OPP=(0,1.66,0)
def pov(z=.84,y=.15,ly=1.05,lz=.105,fov=60,f=(0,1.10,.1),fs=2.4): shot(cam,(0,y,z),(0,ly,lz),12/math.tan(rad(fov/2)),fs,f)
EYE=(0,.1,.80)
def domino_(o):
    table(); tea_(-.54,.95); h=board('domino',.86,.70,y=.86); w=.049; z=h+w*.135
    def lay(a,b,x,y,r=0): t=tile(a,b,w); t.location=(x,y,z); t.rotation_euler=(0,0,rad(r)); return t
    g=.0006; x=-.275; Y=.92; Lh=w; seq_=[(6,4,0),(4,4,1),(4,1,0),(1,1,1),(1,5,0),(5,5,1),(5,3,0)]
    for a,b,d in seq_:   # a line, doubles across it
        ww=w if d else 2*w; lay(a,b,x+ww/2,Y,0 if d else 90); x+=ww+g*2
    lay(3,0,x+w/2,Y-w/2,0).rotation_euler=(0,0,0)
    lay(0,2,x+w/2,Y-w/2-2*w-g*2,0)
    lay(6,6,-.275-w/2-g,Y,0); 
    for i in range(9): t=tile(0,0,.042); t.rotation_euler=(0,pi,rad(90)); t.location=(.530+.0*i,.66+i*.052,.007)
    for i in range(5): t=tile(0,0,w); t.rotation_euler=(rad(90+8),0,pi); t.location=((i-2)*.058,1.262,w+.004)
    rbox('rack',(.32,.03,.012),.004,None,WAL,(0,1.262,.006),3)
    for i,(a,b,up) in enumerate(HAND): t=tile(a,b,.066); t.rotation_euler=(rad(34),0,0); t.location=((i-(len(HAND)-1)/2)*.078,.470+(.030 if up else 0),.075+(.022 if up else 0)); [q.material_slots and None for q in t.children]
    rbox('rk',(.078*len(HAND)+.05,.07,.02),.008,None,WAL,(0,.430,.022),4); rbox('rkg',(.078*len(HAND)+.052,.004,.008),.002,None,GOLD,(0,.394,.028),2)
HAND=[(4,3,0),(6,3,1),(5,0,0),(2,2,1),(4,0,0)]
def tawla_():
    table(); tea_(.585,.80,.0095); M=meta('tawla'); w=.92; d=w*M['H']/M['W']*.93; h=board('tawla',w,d,y=.86); k=w/M['W']; X=lambda i:-w/2+(M['q']+(i+.5)*M['cw']+(M['bar'] if i>5 else 0))*k; yb,yt=.90-d/2+M['q']*k*.93,+.86+d/2-M['q']*k*.93; r=M['cw']*k*.46
    a,b=mat('CkI','#f3e7cc',.16,coat=1),mat('CkR','#a3161f',.14,coat=1)
    # numbers along the points: (column, near side?, how many, whose)
    for i,near,n,m in ((0,1,4,b),(4,1,3,a),(6,1,4,a),(8,1,1,b),(11,1,2,b),(2,1,1,a),(0,0,5,a),(4,0,3,b),(6,0,4,b),(11,0,2,a),(9,0,1,b)):
        for j in range(n): c=checker(m,r,r*.46); c.location=(X(i),(yb+r*1.06+j*2.05*r) if near else (yt-r*1.06-j*2.05*r),h)
    rb=(.012,.03)
    for sx in (-1,1): rbox('rim',(.022,d+.03,.045),.006,None,WAL,(sx*(w/2+.008),.86,.022),4); rbox('rg',(.004,d+.02,.003),.001,None,GOLD,(sx*(w/2+.008),.86,.0455),1)
    for y in (-1,1): rbox('rim',(w+.038,.022,.045),.006,None,WAL,(0,+.86+y*(d/2+.008),.022),4); rbox('rg',(w+.02,.004,.003),.001,None,GOLD,(0,+.86+y*(d/2+.008),.0455),1)
    d1,d2=reddie('d1'),reddie('d2'); d1.scale=d2.scale=(.024,)*3; rest(d1,.19,.86,0,Q((0,0,1),.5)); rest(d2,.255,.885,0,Q((0,0,1),-.35)@Q((1,0,0),pi/2)); d1.location.z+=h; d2.location.z+=h
def piece(kind,m,u):
    e=empty('pc'); B=[(1e-3,0),(.40,0),(.42,.05),(.38,.12),(.30,.16),(.31,.21),(.25,.27)]
    tops=dict(P=[(.17,.45),(.13,.72),(.23,.78),(.13,.82)],R=[(.21,.5),(.19,.95),(.29,1.02),(.30,1.28),(.21,1.28),(.20,1.18),(1e-3,1.18)],B=[(.18,.5),(.13,1.02),(.25,1.08),(.14,1.13),(.21,1.30),(.19,1.45),(.07,1.62),(1e-3,1.64)],Q=[(.20,.5),(.14,1.25),(.28,1.32),(.16,1.38),(.20,1.55),(.29,1.82),(.22,1.80),(.10,1.88),(1e-3,1.90)],K=[(.21,.5),(.15,1.35),(.30,1.42),(.17,1.48),(.21,1.62),(.27,1.90),(.14,1.99),(1e-3,2.02)],N=[(.24,.32),(1e-3,.34)])
    lathe('b',catmull(B+tops[kind],5),e,m,40); lathe('gr',catmull([(.385,.10),(.41,.125),(.375,.15)],4),e,GOLD,40)
    if kind=='P': ball('h',.19,e,m,(0,0,.96),seg=28)
    if kind=='B': ball('h',.055,e,GOLD,(0,0,1.67),seg=16)
    if kind=='Q': [ball('q',.045,e,GOLD,(.27*cos(i*pi/4),.27*sin(i*pi/4),1.85),seg=12) for i in range(8)]; ball('h',.07,e,GOLD,(0,0,1.95),seg=16)
    if kind=='K': rbox('k',(.07,.05,.24),.01,e,GOLD,(0,0,2.14),2); rbox('k',(.19,.05,.07),.01,e,GOLD,(0,0,2.16),2)
    if kind=='R': [rbox('cr',(.13,.09,.10),.015,e,m,(.25*cos(i*pi/3),.25*sin(i*pi/3),1.32),2).__setattr__('rotation_euler',(0,0,i*pi/3+pi/2)) for i in range(6)]
    if kind=='N':
        P=[(-.22,.30),(-.24,.55),(-.20,.85),(-.10,1.12),(.02,1.30),(.06,1.42),(.11,1.30),(.20,1.22),(.36,1.00),(.40,.88),(.33,.80),(.22,.86),(.12,.86),(.16,.70),(.24,.52),(.24,.30)]; P=catmull(P,3); n=len(P); v=[(x,y,z) for y in (-.12,.12) for x,z in P]; f=[tuple(range(n)),tuple(range(2*n-1,n-1,-1))]+[(i,n+i,n+(i+1)%n,(i+1)%n) for i in range(n)]; o=mesh('n',v,f,e,m); md=o.modifiers.new('b','BEVEL'); md.width=.045; md.segments=4; md.limit_method='ANGLE'
        for y in (-1,1): ball('ey',.03,e,INK,(.12,y*.122,1.10),seg=10)
    e.scale=(u*1.02,)*3; return e
def chess_():
    table(); tea_(-.54,.95); M=meta('chess'); w=.80; h=board('chess',w,w,y=.88); k=w/M['W']; sq=M['sq']*k; q=-w/2+M['q']*k; XY=lambda f,r:(q+(f+.5)*sq,.88+q+(r+.5)*sq); a,b=mat('ChW','#f2e4c6',.18,coat=.9),mat('ChB','#2a120c',.16,coat=1)
    pos=dict(w='Ra1 Nc3 Bc1 Qd1 Kg1 Bc4 Nf3 Rf1 Pa2 Pb2 Pc2 Pd3 Pe4 Pf2 Pg2 Ph2',b='Ra8 Nc6 Bc8 Qd8 Ke8 Bc5 Nf6 Rh8 Pa7 Pb7 Pc7 Pd6 Pe5 Pf7 Pg7 Ph7')
    for c,l in pos.items():
        for p in l.split(): o=piece(p[0],a if c=='w' else b,sq*.92); x,y=XY('abcdefgh'.index(p[1]),int(p[2])-1); o.location=(x,y,h); o.rotation_euler=(0,0,(pi/2 if c=='w' else -pi/2)+(.5 if p[0]=='N' else 0))
def pawnm(col,u):
    e=empty('lp'); lathe('p',catmull([(1e-3,0),(.40,0),(.43,.06),(.39,.15),(.25,.27),(.15,.60),(.13,.80),(.22,.86),(.12,.91)],6),e,col,40); ball('h',.23,e,col,(0,0,1.08),seg=32); lathe('r',catmull([(.235,.84),(.25,.865),(.23,.89)],3),e,GOLD,32); e.scale=(u,)*3; return e
def ludo_():
    table(); M=meta('ludo'); w=.80; h=board('ludo',w,w,y=.88,rough=.22,coat=.9); k=w/M['W']; u=M['u']*k; q=-w/2+M['q']*k; at=lambda i,j:(q+(i+.5)*u,.88-q-(j+.5)*u)
    cm=dict(R=mat('LR','#c4141f',.1,coat=1,sss=.05),G=mat('LG','#0b8a4c',.1,coat=1,sss=.05),Y=mat('LY','#ffb900',.12,coat=1,sss=.05),B=mat('LBu','#125cc0',.1,coat=1,sss=.05))
    c0=dict(G=(3,3),Y=(12,3),B=(12,12),R=(3,12)); home={k_:[(x-.5+a*.85,y-.5+b*.85) for a in(-1,1) for b in(-1,1)] for k_,(x,y) in c0.items()}
    for k_,cells in dict(R=home['R'][:2]+[(6,9),(3,8)],G=home['G'][1:]+[(8,4)],Y=home['Y'][:3]+[(11,6)],B=home['B'][:2]+[(9,8),(8,11)]).items():
        for i,j in cells: o=pawnm(cm[k_],u*.98); x,y=at(i,j); o.location=(x,y,h)
    d=reddie('d1',1.25); d.scale=(.030,)*3; rest(d,.0,.88,0,Q((0,0,1),.45)); d.location.z+=h
def cardm(i):
    n=f'c{i}' if i>=0 else 'back'; m=D.materials.get('K'+n)
    if m: return m
    m=D.materials.new('K'+n); m.use_nodes=True; nt=m.node_tree; b=next(q for q in nt.nodes if q.type=='BSDF_PRINCIPLED'); t=nt.nodes.new('ShaderNodeTexImage'); t.image=D.images.load(f'/home/claude/ahwa-games/unity/Assets/Resources/UI/Cards/{n}.png'); nt.links.new(t.outputs[0],b.inputs['Base Color']); nt.links.new(t.outputs[1],b.inputs['Alpha']); b.inputs['Roughness'].default_value=.35; return m
def card(i,w=.075,bk=False):
    e=empty('cd'); h=w*1.4
    for z,j in ((.0004,i),(-.0004,-1)): o=sheet('c',[(-w/2,-h/2,z),(w/2,-h/2,z),(w/2,h/2,z),(-w/2,h/2,z)] if z>0 else [(w/2,-h/2,z),(-w/2,-h/2,z),(-w/2,h/2,z),(w/2,h/2,z)],cardm(j)); o.parent=e
    return e
cid=lambda s_,r:s_*13+r-1
def fan(center,turn,n,tilt=68,w=.06):   # someone's cards, backs to the camera
    r=empty('fan',None,center); r.rotation_euler=(0,0,rad(turn))
    for i in range(n): c=card(-1,w); c.parent=r; a=(i-(n-1)/2)*7; c.rotation_euler=(rad(tilt),0,0); c.rotation_euler=(Matrix.Rotation(rad(tilt),3,'X')@Matrix.Rotation(rad(-a),3,'Z')).to_euler(); c.location=(sin(rad(a))*.11,-.0012*i,cos(rad(a))*.11-.11+w*.7)
def est_():
    table('baize'); deep('Top',1.1,.72)
    ap=TR*cos(pi/8)
    for i,(s_,r,x,y,a) in enumerate(((1,11,.17,.93,-10),(1,3,.0,1.09,3),(1,8,-.17,.92,8))): c=card(cid(s_,r),.125); c.location=(x,y,.003+.001*i); c.rotation_euler=(0,0,rad(a))
    hand=[(0,1),(0,11),(0,7),(1,13),(1,12),(1,9),(3,13),(2,12),(2,6)]; n=len(hand)
    for i,(s_,r) in enumerate(hand): ok=s_==1; c=card(cid(s_,r),.118); a=(i-(n-1)/2)*3.6; R=.95; c.rotation_euler=(Matrix.Rotation(rad(36),3,'X')@Matrix.Rotation(rad(-a),3,'Z')).to_euler(); up=.030 if ok else 0; c.location=(sin(rad(a))*(R+up)*1.05,.475+.8*((cos(rad(a))-1)*R+up)+.0010*i,.085+.59*((cos(rad(a))-1)*R+up)+.0022*i)
TILT=10
def tilt(f,*a):
    b=set(D.objects); f(*a); p=empty('tilt',None,(0,.42,0)); C.view_layer.update()
    for o in [o for o in D.objects if o not in b and o.parent is None and o is not p]: o.parent=p; o.matrix_parent_inverse=Matrix.Translation((0,-.42,0))
    p.rotation_euler=(rad(TILT),0,0); return p
def cards_in_hand(a,n):
    g=(a.grip('L',1.1)+a.grip('R',1.1))/2; d=math.degrees(math.atan2(-g.x,g.y-.2)); b=set(D.objects); fan(g+Vector((0,-.01,.045)),0,n,80,.062); f=[o for o in D.objects if o not in b and o.name.startswith('fan')][0]; f.rotation_euler=(0,0,rad(d)*-1 if abs(g.x)>.2 else 0)
def go(kind):
    warm=1; cafe_new()
    if kind=='domino': A=load(['HajjMahmoud']); tilt(domino_,0); person(A['HajjMahmoud'],OPP,0,dict(smile=.5,up=.35,slit=.15),'rest','think',look=(0,.95,.05),lean=9,k=.55); pov()
    if kind=='tawla': A=load(['AmFathi']); tilt(tawla_); person(A['AmFathi'],OPP,0,dict(smile=.55,up=.4,cock=.4,slit=.1),'rest','rest',look=EYE,lean=6,k=.7,tilt=3); pov()
    if kind=='chess': A=load(['CaptainSami']); tilt(chess_); person(A['CaptainSami'],(0,1.66,0),0,dict(up=.15,slit=.15,smile=.2,down=.2),'rest','think',look=(0,.95,.1),lean=10,k=.55); pov()
    if kind=='ludo': A=load(['Nada','Ziko','Mona']); tilt(ludo_); person(A['Nada'],OPP,0,dict(smile=.8,up=.5,slit=.1),'rest','rest',look=EYE,lean=8,k=.7,tilt=-4); person(A['Ziko'],(-.95,1.30,0),52,dict(smile=.6,up=.4),'rest','rest',look=(0,.95,.05),lean=8); person(A['Mona'],(.95,1.30,0),-52,dict(smile=.55,up=.4),look=(0,.95,.1),lean=5); pov()
    if kind=='estimation': A=load(['HajjMahmoud','Ziko','AmFathi']); tilt(est_); person(A['HajjMahmoud'],OPP,0,dict(smile=.3,up=.4),'cards','cards',look=(0,1.0,.05),lean=4,k=.6); person(A['Ziko'],(-.95,1.30,0),52,dict(smile=.5,up=.3),'cards','cards',look=(0,1.0,.05),lean=5); person(A['AmFathi'],(.95,1.30,0),-52,dict(smile=.6,cock=.5),'cards','cards',look=EYE,lean=5); [cards_in_hand(a,9) for a in A.values()]; pov()
    for a in list(globals().get('A',{}).values()): pass

def lights_top():
    area('Key',(-1.5,1.9,1.9),(0,.9,0),120,.8,'#fff1de'); area('Fill',(1.8,.2,1.8),(0,.9,0),42,1.8,'#dcecff'); area('Amb',(0,.9,3.2),(0,.9,0),55,3,'#fff4e6')
    for n in ('Key','Fill','Amb'): D.objects[n].visible_glossy=False
    w=D.worlds.new('W'); s.world=w; w.use_nodes=True; b=next(q for q in w.node_tree.nodes if q.type=='BACKGROUND'); b.inputs[0].default_value=srgb('#5a5148'); b.inputs[1].default_value=.35
def top_cam(cy,view,pitch,F=1.8):   # view: metres from the top to the bottom of a phone's screen; the picture itself is 1.8 times that
    d=3.6; full=view*F; f=2*math.atan(full/2/d); p=rad(pitch); shot(cam,(0,cy-d*cos(p),d*sin(p)),(0,cy,0),12/math.tan(f/2),64,(0,cy,0)); cam.data.dof.use_dof=False
def star_back(t,w):
    z=-w*.135-w*.21+w*.045-.0004; z=-(w*.27*.33+w*.27*.21)-.0004
    v=[]; 
    for i in range(16): a=pi*i/8; q=w*.30*(1 if i%2==0 else .72); v.append((q*cos(a),q*sin(a),z))
    mesh('sb',v,[tuple(range(15,-1,-1))],t,GOLD,False)
def plate(kind):
    global TR,TY,TILT; TR=1.28; TY=.92; lights_top()
    if kind.startswith('domino'):
        four=kind=='domino4'; table(); w0,d0=1.16,.62; cy=.955; h=board('domino',w0,d0,y=cy); w=.073; z=h+w*.135; g=.0008; Y=cy+.118
        if kind=='domino0': top_cam(.858,.84,84,2.05); return
        def lay(a,b,x,y,r=0): t=tile(a,b,w); t.location=(x,y,z); t.rotation_euler=(0,0,rad(r))
        x=-.355 if four else -.435; lay(6,6,x-w/2-g,Y,0)
        for a,b,dd in [(6,4,0),(4,4,1),(4,1,0),(1,1,1),(1,5,0)]: ww=w if dd else 2*w; lay(a,b,x+ww/2,Y,0 if dd else 90); x+=ww+g*2
        lay(5,3,x+w/2,Y-w/2); lay(3,2,x+w/2,Y-w/2-2*w-g*2)
        if four:
            yb=Y-w/2-2*w-g*2-w/2; xv=x+w/2; lay(6,2,xv-w/2-g-w,yb,90); lay(0,6,xv-w/2-3*g-3*w,yb,90)
            for sx,n_ in ():
                for i in range(n_): t=tile(0,0,.05); t.rotation_euler=(0,pi,rad(90)); t.location=(sx*.643,cy+(i-(n_-1)/2)*.056,.008); star_back(t,.05)
        for i in range(0 if four else 8): t=tile(0,0,.050); t.rotation_euler=(0,pi,rad(90)); t.location=(.445,cy-.2065+i*.059,h+.0075); star_back(t,.050)
        for i in range(0): t=tile(0,0,.05); t.rotation_euler=(0,pi,0); t.location=((i-(1.5 if four else 2))*.056,1.335,.008); star_back(t,.05)
        n=len(HAND); rbox('rk',(.101*n+.03,.190,.012),.012,None,WAL,(0,.530,.004),4); rbox('rkg',(.101*n+.036,.196,.006),.012,None,GOLD,(0,.530,.003),4)
        for i,(a,b,up) in enumerate([(4,3,0),(6,3,1),(5,0,1),(2,2,0),(4,0,1)] if four else HAND): t=tile(a,b,.088); t.rotation_euler=(rad(6),0,0); t.location=((i-(n-1)/2)*.101,.530+(.028 if up else 0),.024+(.012 if up else 0)); up or [o.material_slots and o.data.materials and None for o in t.children]
        top_cam(.858,.84,84,2.05)
    if kind=='tawla':
        table(); D.objects.remove  # the board is laid out by tawla_
        globals()['table']=lambda *a:None; tawla_(); [D.objects.remove(o,do_unlink=True) for o in []]; top_cam(.86,.845,83)
    if kind=='chess': chess_(); top_cam(.905,.90,67)
    if kind=='ludo': ludo_(); top_cam(.89,.845,76)
    if kind=='estimation':
        table('baize'); deep('Top',1.1,.72)
        for i,(s_,r,x,y,a) in enumerate(((1,11,.235,.985,-7),(1,3,.0,1.10,2),(1,8,-.235,.985,6))): c=card(cid(s_,r),.180); c.location=(x,y,.003+.001*i); c.rotation_euler=(0,0,rad(a))
        for cx,cy,rot,n in ():
            for i in range(n): c=card(-1,.085); a=rot+(i-(n-1)/2)*7; c.location=(cx+sin(rad(a))*-.13*1+sin(rad(rot))*.13,cy+cos(rad(a))*.13-cos(rad(rot))*.13,.003+.0012*i); c.rotation_euler=(0,0,rad(a))
        hand=[(0,1),(0,11),(0,7),(1,13),(1,12),(1,9),(3,13),(2,12),(2,6)]; n=len(hand)
        for i,(s_,r) in enumerate(hand): ok=s_==1; c=card(cid(s_,r),.190); a=(i-(n-1)/2)*2.1; R=2.4; q=R+(.035 if ok else 0); c.location=(sin(rad(a))*q,.60-R+cos(rad(a))*q,.012+.0022*i); c.rotation_euler=(0,rad(-1.2),rad(-a))
        top_cam(.90,.90,85)
MOOD=dict(HajjMahmoud=dict(smile=.6,up=.35,slit=.12),AmFathi=dict(smile=.6,up=.35,cock=.35,slit=.08),CaptainSami=dict(smile=.55,up=.3),Nada=dict(smile=.75,up=.45,slit=.05),Ziko=dict(smile=.7,up=.4),Mona=dict(smile=.6,up=.4))
def bust(n):
    a=load([n])[n]; s.render.film_transparent=True; s.render.image_settings.file_format='PNG'; s.render.image_settings.color_mode='RGBA'; fz=a.eyeR['L'].translation.z; s_=1 if n in ('HajjMahmoud','Ziko','AmFathi') else -1
    H['folded']=((-.02,-.27,1.13),(1,.05,-.6),(-1,-.10,.10),0,14)
    C_=Vector((s_*.10,-2.1,fz+.03)); person(a,(0,0,0),s_*-12,MOOD[n],'down','down',look=C_,lean=0,sit=0,k=.8,tilt=s_*3)
    area('Key',(-.9*s_,-1.5,fz+.75),(0,0,fz-.1),46,.8,'#fff0df'); area('Fill',(1.4*s_,-1.4,fz+.1),(0,0,fz-.1),13,1.4,'#cfe4ff'); area('Rim',(1.0*s_,1.1,fz+.5),(0,0,fz-.05),75,.5,'#ffbf78'); area('Rim2',(-1.1*s_,.9,fz+.3),(0,0,fz-.1),45,.5,'#6fe0d4')
    w=D.worlds.new('W'); s.world=w; w.use_nodes=True; b=next(q for q in w.node_tree.nodes if q.type=='BACKGROUND'); b.inputs[0].default_value=srgb('#8a7f74'); b.inputs[1].default_value=.35
    shot(cam,C_,(0,0,fz-.10),12/math.tan(rad(23/2)),64,(0,0,fz)); cam.data.dof.use_dof=False
def home(ph=0):
    global TR,TY; TR=.80; TY=.92
    b=set(D.objects); cafe_new(1.0); p=empty('up'); C.view_layer.update()
    for o in [o for o in D.objects if o not in b and o.parent is None and o is not p and o.type!='LIGHT']: o.parent=p
    p.location=(0,.35,.62); A=load(['AmFathi','HajjMahmoud','Nada','Ziko','CaptainSami','Mona'])
    globals()['table']=table; tawla_()
    c=(.02,-1.35,.62); hp=lambda **k:{**dict(smile=.95,up=.4),**k}
    person(A['AmFathi'],(0,1.80,-1.12),0,dict(smile=1,up=.4,cock=.4,slit=.1),'rest','point',look=c,lean=6,raw=1); person(A['HajjMahmoud'],(-.66,1.74,-1.12),20,hp(slit=.1),'rest','chest',look=c,lean=3,raw=1); person(A['Nada'],(.66,1.72,-1.12),-20,dict(smile=.85,up=.5),'cheer','rest',look=c,lean=3,raw=1)
    person(A['Ziko'],(-1.12+.14*ph,2.35,-.80-.22*ph),18,dict(smile=1,up=.45,slit=.15,laugh=.15),'down','down',look=c,sit=0); person(A['CaptainSami'],(1.12-.10*ph,2.35,-.80-.24*ph),-18,dict(smile=1,up=.45,slit=.15,laugh=.1),'down','down',look=c,sit=0); person(A['Mona'],(.36,2.42,-.74),-5,hp(),look=c,sit=0)
    area('Front',(-.9,-1.0,1.5),(0,1.7,.5),60,1.0,'#fff0df'); area('F2',(1.3,-.6,1.2),(.5,1.9,.5),26,.9,'#ffe2c0'); D.objects['F2'].visible_glossy=False; D.objects['Front'].visible_glossy=False
    shot(cam,c,(0,1.6,.44 if ph else .37),12/math.tan(rad((21.5 if ph else 33)/2)),1.5,(0,1.6,.45))
def tiles():   # the 28 tiles and the back, from straight above, on nothing
    s.render.film_transparent=True; s.render.image_settings.file_format='PNG'; s.render.image_settings.color_mode='RGBA'; lights_top(); n=0; w=.1
    for a in range(7):
        for b in range(a+1): t=tile(a,b,w); t.location=((n%8)*.13,.92-.6-(n//8)*.23,0); n+=1
    t=tile(0,0,w); t.rotation_euler=(0,pi,0); t.location=((n%8)*.13,.92-.6-(n//8)*.23,0); star_back(t,w)
    cam.data.type='ORTHO'; cam.data.sensor_fit='AUTO'; cam.data.ortho_scale=8*.13; cam.location=(3.5*.13,.32-1.5*.23,2); cam.rotation_euler=(0,0,0); cam.data.dof.use_dof=False
    for o,x,y in (('Key',-1.1,1.0),('Fill',2.0,-.9),('Amb',.45,0)): D.objects[o].location.x=x; D.objects[o].location.y=y
if __name__=='__main__':
    import time; t0=time.time(); (tiles() if SHOT=='tiles' else home(SHOT=='homew') if SHOT.startswith('home') else bust(SHOT[5:]) if SHOT.startswith('bust_') else plate(SHOT[6:]) if SHOT.startswith('plate_') else go(SHOT)); C.view_layer.update()
    for m in D.materials: m.cycles.emission_sampling='NONE'
    for m in D.materials:
        b=next((q for q in m.node_tree.nodes if q.type=='BSDF_PRINCIPLED'),None) if m.node_tree else None
        if b and re.search('polo|tshirt|t-shirt|shirt|cloth|suit|galab|pants|trouser|jean',m.name,re.I) and not b.inputs['Roughness'].is_linked: b.inputs['Roughness'].default_value=.82; b.inputs['Coat Weight'].default_value=0; b.inputs['Specular IOR Level'].default_value=.25
    if os.environ.get('MATS'): print('MATS line ',[m.name for m in D.materials if '.' in m.name])
    groom(); s.render.filepath=OUT; bpy.ops.render.render(write_still=True); print('done',SHOT,round(time.time()-t0))
