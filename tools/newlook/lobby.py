# The lobby: the café from a little above, a table for every game, a regular at each.  python3 lobby.py <view> <w> <h> <spp> <out>   (view: all, or a game: its table close)
import sys, os; VIEW=sys.argv[1]; sys.path.insert(0,'/home/claude/newlook'); sys.argv=['x','lobby']+sys.argv[2:]
import scene; from scene import *; import json
FL=-.78
SPOT=dict(domino=(-1.30,1.15),tawla=(1.30,1.15),chess=(-2.35,3.58),ludo=(0,3.62),estimation=(2.35,3.58))
def grab(f,*a):
    b=set(D.objects); f(*a); C.view_layer.update(); return [o for o in D.objects if o not in b]
def put(g,f):
    x,y=SPOT[g]; new=grab(f); p=empty('grp'); C.view_layer.update()
    for o in new:
        if o.parent is None and o is not p: o.parent=p; o.matrix_parent_inverse=Matrix.Translation((0,-.90,0))
    p.location=(x,y,0); return p
def under(x,y):
    lathe('ped',catmull([(.34,FL+.0),(.33,FL+.03),(.12,FL+.07),(.055,FL+.16),(.07,FL+.34),(.045,FL+.46),(.10,FL+.60),(.30,-.16)],6),None,WAL,40).location=(x,y,0)
    lathe('pr',[(.345,FL+.004),(.352,FL+.016),(.338,FL+.028)],None,GOLD,48).location=(x,y,0); lathe('pr',[(.072,FL+.33),(.078,FL+.345),(.07,FL+.36)],None,GOLD,32).location=(x,y,0)
SEAT=None
def chair(x,y,turn):   # a café chair of bent wood, its seat of woven cane
    global SEAT; SEAT=SEAT or mat('Cane','#c9964f',.6,bump=.5,bscale=140); r=empty('chr',None,(x,y,FL)); r.rotation_euler=(0,0,rad(turn)); z=.40
    lathe('s',catmull([(1e-3,z),(.17,z),(.185,z+.012),(.17,z+.024),(1e-3,z+.022)],3),r,SEAT,40); lathe('sr',[(.18,z-.012),(.200,z+.004),(.196,z+.026),(.178,z+.030)],r,WAL,40)
    for a,b in ((-1,-1),(1,-1),(-1,1),(1,1)): tube('l',[(a*.13,b*.13,z),(a*.165,b*.17,0)],[.014,.011],r,WAL)
    lathe('st',[(.146,.16),(.152,.166),(.146,.172)],r,WAL,32)
    n=20
    for w,h0,k in ((.17,.40,.015),(.105,.31,.010)): tube('bk',[(-w*cos(pi*i/n)*1.0,.165+.05*sin(pi*i/n),z+(.02 if i in (0,n) else .02+h0*sin(pi*i/n)**.62)) for i in range(n+1)],[k]*(n+1),r,WAL)
    return r
def room():
    b=set(D.objects); cafe_new(1.0); C.view_layer.update(); new=[o for o in D.objects if o not in b]
    for o in list(new):
        kill=o.type=='LIGHT' or o.name.split('.')[0] in ('rt','rg','rl','cd','floor') or (o.parent is None and o.type=='EMPTY' and o.name.startswith('tea'))
        if kill:
            for c in list(o.children_recursive)+[o]: new.remove(c) if c in new else None; D.objects.remove(c,do_unlink=True)
    # glasses that stood on the side tables
    k=1.5; p=empty('up'); C.view_layer.update()
    for o in new:
        if o.parent is None: 
            if o.location.y in (0,) and False: pass
            o.parent=p
    p.scale=(k,k,k); p.location=(0,.25,FL+1.18*k)
    fm=tex('Floor2','tile',.28,.35,rep=(6,5)); sheet('floor',[(-6.5,-4,FL),(6.5,-4,FL),(6.5,6.2,FL),(-6.5,6.2,FL)],fm); deep('Floor2',.55,.17)
    for x in (-5.0,5.0): rbox('side',(.2,12,6),.01,None,D.materials['Plaster'],(x,2,2),1)
def lights():
    area('Sky',(0,1.6,4.6),(0,2.2,0),190,5.0,'#ffe6c6'); area('KeyA',(-3.2,-1.6,3.6),(0,2.2,0),210,1.4,'#fff0dc'); area('Cool',(3.6,-1.0,2.6),(0,2.4,0),60,2.0,'#bfe9ff')
    for g,(x,y) in SPOT.items(): area('T'+g,(x-.25,y-.25,2.1),(x,y,0),20,.45,'#ffd9a4')
    area('Wall',(0,3.2,3.2),(0,5.6,1.0),70,3,'#ffc588')
    for o in D.objects:
        if o.type=='LIGHT': o.visible_glossy=o.name.startswith('Key')
    w=D.worlds.new('W'); s.world=w; w.use_nodes=True; b=next(q for q in w.node_tree.nodes if q.type=='BACKGROUND'); b.inputs[0].default_value=srgb('#4a5f62'); b.inputs[1].default_value=.40
def plant(x,y,k=1):
    r=empty('pl',None,(x,y,FL)); r.scale=(k,)*3; lathe('pot',catmull([(1e-3,0),(.13,0),(.17,.12),(.19,.26),(.165,.29),(.15,.27)],5),r,mat('Pot','#1c7f79',.25,coat=.8),36); lathe('pb',[(.188,.235),(.196,.255),(.185,.275)],r,GOLD,36); g=mat('Leaf','#1f6b3a',.45,coat=.3); rn=random.Random(int(x*10))
    for i in range(16):
        a=i*2.4; h=.45+rn.random()*.4; q=.18+rn.random()*.22; tube('lf',[(0,0,.26),(cos(a)*q*.4,sin(a)*q*.4,.26+h*.65),(cos(a)*q,sin(a)*q,.26+h),(cos(a)*q*1.55,sin(a)*q*1.55,.26+h*.88)],[.006,.028,.034,.002],r,g)
c=(0,-3.0,3.75)
if __name__=='__main__':
    import time; t0=time.time(); scene.TR=.735; scene.TY=.90; room(); lights()
    put('domino',lambda:domino_(0)); put('tawla',tawla_); put('chess',chess_); put('ludo',ludo_)
    put('estimation',est_)
    for g,(x,y) in SPOT.items():
        under(x,y)
        for ch in ([(-.80,.18,60),(.80,.18,-60)] if g!='domino' else [(-.86,-.10,80)]): chair(x+ch[0]*1.02,y+ch[1],0).rotation_euler=(0,0,rad(ch[2]+0))
    who=os.environ.get('WHO','HajjMahmoud,AmFathi,Ziko,CaptainSami,Nada,Mona'); A=load(who.split(',')) if who else {}
    seat=dict(HajjMahmoud=('domino',-.02,.97,0,'rest','think'),AmFathi=('domino',.88,.38,-58,'rest','rest'),Ziko=('tawla',0,.90,0,'rest','rest'),CaptainSami=('chess',0,.90,8,'rest','think'),Nada=('ludo',0,.84,0,'rest','rest'),Mona=('estimation',0,.97,-6,'rest','rest'))
    for n,(g,dx,dy,t,L_,R_) in seat.items():
        x,y=SPOT[g]; chair(x+dx*1.06,y+dy*1.06+.02,t)
        scene.SINK=dict(Ziko=.13,CaptainSami=.13,HajjMahmoud=.10,Mona=.06,Nada=.05,AmFathi=.08)[n]   # (their knees go under the table)
        if n in A: person(A[n],(x+dx,y+dy,0),t,dict(smile=.8,up=.4,slit=.1),L_,R_,look=c if n!='AmFathi' else (x-.1,y+.7,.5),lean=4,k=.6)
    plant(-3.75,4.75,1.25); plant(3.8,4.8,1.25); plant(-3.55,2.0,1.0); plant(3.55,2.0,1.0)
    W,H=W_,H_
    if VIEW=='mids':   # two camera positions on the way in to each table (the game flies through them)
        import fit
        for m in D.materials: m.cycles.emission_sampling='NONE'
        groom()
        for g in SPOT:
            for i,t in enumerate((.42,.74)): fit.view(g,t); cam.data.dof.use_dof=False; s.render.filepath=OUT+f'{g}_{i+1}.jpg'; bpy.ops.render.render(write_still=True); print('mid',g,i+1,round(time.time()-t0),flush=True)
        sys.exit()
    if VIEW=='all': L_=(0,2.32,-.12); f=float(os.environ.get('FOV','45')); shot(cam,c,L_,12/math.tan(rad(f/2)),64,L_)
    else: x,y=SPOT[VIEW]; L_=(x,y+.22,.12); shot(cam,(x,y-1.95,1.62),L_,12/math.tan(rad(50/2)),64,L_); cam.data.shift_x=.215   # the table on the left, room for the choices on the right
    cam.data.dof.use_dof=False; C.view_layer.update()
    from bpy_extras.object_utils import world_to_camera_view as wc
    if VIEW=='all': json.dump({g:[wc(s,cam,Vector((x+dx,y+dy,0)))[:2] for dx,dy in ((0,0),(-.74,0),(.74,0),(0,-.74),(0,.74))] for g,(x,y) in SPOT.items()},open('/home/claude/newlook/lobby.json','w'))
    for m in D.materials: m.cycles.emission_sampling='NONE'
    groom(); s.render.filepath=OUT; bpy.ops.render.render(write_still=True); print('done',time.time()-t0)
