# The loading screen's picture: the five games' pieces on the inlaid table, the café's lights behind.  python3 splash.py <w> <h> <spp> <out>
import sys; sys.path.insert(0,'/home/claude/newlook'); sys.argv=['x','splash']+sys.argv[1:]
import scene, time; from scene import *; t0=time.time()
cafe_new(1.15); C.view_layer.update()
scene.TR=1.05; scene.TY=1.02; table()
def stand(a,b,x,y,r,w=.105,lean=0): t=tile(a,b,w); t.rotation_euler=(Matrix.Rotation(rad(r),3,'Z')@Matrix.Rotation(rad(90-lean),3,'X')).to_euler(); t.location=(x,y,w*cos(rad(lean))+w*.135*sin(rad(lean))); return t
def flat(a,b,x,y,r,w=.105,z=0): t=tile(a,b,w); t.rotation_euler=(0,0,rad(r)); t.location=(x,y,w*.135+z); return t
W_CH,B_CH=mat('ChW','#f2e4c6',.16,coat=1),mat('ChB','#2a120c',.14,coat=1)
def pc(k,m,x,y,u,r=0): o=piece(k,m,u); o.location=(x,y,0); o.rotation_euler=(0,0,rad(r)); return o
# left: the king and his knight, tawla checkers
pc('K',B_CH,-.47,1.12,.175,20); pc('N',W_CH,-.30,.97,.150,-35); pc('P',W_CH,-.585,.93,.135)
a,b=mat('CkI','#f3e7cc',.16,coat=1),mat('CkR','#a3161f',.12,coat=1)
for i,m in enumerate((b,a,b)): c=checker(m,.066,.030); c.location=(-.455+.006*(i%2),.80-.004*i,.0305*i)
c=checker(a,.066,.030); c.location=(-.325,.72,0)
# the middle, low: a line of dominoes and the two dice
flat(6,4,-.105,.80,78); flat(4,4,.040,.845,-8); flat(4,1,.185,.815,96)
d1,d2=reddie('d1'),reddie('d2'); d1.scale=d2.scale=(.043,)*3; rest(d1,-.10,.975,0,Q((0,0,1),.5)); rest(d2,.045,1.03,0,Q((0,0,1),-.35)@Q((1,0,0),pi/2))
# right: tiles on their ends, ludo pawns, a hand of cards, a glass of tea
stand(5,6,.335,1.04,-12,.122); stand(3,3,.485,1.12,-24,.122)
cm=dict(R=mat('LR','#c4141f',.1,coat=1,sss=.05),G=mat('LG','#0b8a4c',.1,coat=1,sss=.05),Y=mat('LY','#ffb900',.12,coat=1,sss=.05),B=mat('LBu','#125cc0',.1,coat=1,sss=.05))
for k,x,y,u in (('Y',.365,.80,.115),('R',.485,.865,.125),('B',.60,.80,.115),('G',.605,.985,.13)): o=pawnm(cm[k],u); o.location=(x,y,0)
r=empty('fan',None,(-.655,1.31,.02)); r.rotation_euler=(0,0,rad(16)); hand=[(1,1),(1,13),(1,12),(1,11)]
for i,(s_,q) in enumerate(hand): c=card(cid(s_,q),.20); c.parent=r; an=(i-1.5)*13; c.rotation_euler=(Matrix.Rotation(rad(80),3,'X')@Matrix.Rotation(rad(-an),3,'Z')).to_euler(); c.location=(sin(rad(an))*.26,-.004*i,cos(rad(an))*.26-.10)
tea(.74,1.22,.024)
area('Front',(-.7,-.5,1.5),(0,.95,.1),13,.7,'#fff0df'); area('Glint',(.9,1.9,1.0),(.2,.95,.1),40,.4,'#ffc27a'); area('GlintL',(-1.1,1.9,.9),(-.3,.95,.1),34,.4,'#7fe6dc')
for n in ('Glint','GlintL','Front','RimL','RimR','Key','Fill','TableL','Room'): D.objects[n].visible_glossy=False
for n,k in (('Key',.55),('Fill',.5),('TableL',.6),('RimL',2.1),('RimR',1.8)): D.objects[n].data.energy*=k
next(q for q in s.world.node_tree.nodes if q.type=='BACKGROUND').inputs[1].default_value=.24
area('Soft',(-1.6,.2,1.5),(0,.95,.1),15,.5,'#fff1dd'); s.view_settings.exposure=.05
c=(0,-.62,.40); L_=(0,1.0,.175); shot(cam,c,L_,12/math.tan(rad(36/2)),float(os.environ.get('FS','1.0')),(0,.90,.10))
for m in D.materials: m.cycles.emission_sampling='NONE'
if os.environ.get('DICE'):   # the two dice dropping onto the table, only their part of the picture (the game plays it over the still)
    X0,X1,Y0,Y1=.375,.575,.50,.74; r=s.render; r.use_border=r.use_crop_to_border=True; r.border_min_x,r.border_max_x,r.border_min_y,r.border_max_y=X0,X1,1-Y1,1-Y0
    N=20; end=[]
    for d,ax,turn,late,dx in ((d1,(.6,1,.3),-7.0,0,-.03),(d2,(1,-.5,.4),8.0,.045,.05)): d.rotation_mode='QUATERNION'; C.view_layer.update(); q=d.matrix_world.to_quaternion(); end.append((d,d.location.copy(),q,Vector(ax).normalized(),turn,late,dx))
    def high(t):
        for a,b,h in ((0,.20,.40),(.20,.42,.085),(.42,.55,.022)):
            if t<b: return h*(1-(t/b)**2) if a==0 else h*4*(t-a)*(b-t)/(b-a)**2
        return 0
    for i in range(N):
        if i%int(os.environ.get('OF','1'))!=int(os.environ.get('K','0')): continue
        for d,p,q,ax,turn,late,dx in end:
            t=i/30-late; k=max(0,min(1,t/.56)); u=(1-k)**1.6; m=Q(ax,turn*u).to_3x3()@q.to_matrix(); d.rotation_quaternion=m.to_quaternion(); half=p.z; z=half*sum(abs(m[2][j]) for j in range(3))+high(max(0,t)); d.location=(p.x+dx*u,p.y+.02*u,z if i<N-1 else p.z)
        s.render.filepath=OUT+'%02d.png'%i; s.render.image_settings.file_format='PNG'; bpy.ops.render.render(write_still=True); print('dice',i,round(time.time()-t0),flush=True)
    sys.exit()
s.render.filepath=OUT; bpy.ops.render.render(write_still=True); print('done',round(time.time()-t0))
