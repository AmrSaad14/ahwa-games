# where each table's close picture lies in the lobby's picture (so the two stay locked together while the view moves in)
import sys,json; sys.path.insert(0,'/home/claude/newlook')
if __name__=='__main__': sys.argv=['x','lobby','2304','1536','1','/tmp/x.jpg']
import scene; from scene import *; import numpy as np
from bpy_extras.object_utils import world_to_camera_view as wc
SPOT=dict(domino=(-1.30,1.15),tawla=(1.30,1.15),chess=(-2.35,3.58),ludo=(0,3.62),estimation=(2.35,3.58))
def view(g,t):
    x,y=SPOT[g]; A=Vector((0,-3.0,3.75)); LA=Vector((0,2.32,-.12)); B=Vector((x,y-1.95,1.62)); LB=Vector((x,y+.22,.12))
    # (t: how far in; the distance shrinks evenly)
    p=A.lerp(B,t); l=LA.lerp(LB,t); f=45+5*t; shot(cam,p,l,12/math.tan(rad(f/2)),64,l); cam.data.shift_x=.215*t; C.view_layer.update()
def pts(g):
    x,y=SPOT[g]; return np.array([wc(s,cam,Vector((x+.70*cos(rad(22.5+45*i)),y+.70*sin(rad(22.5+45*i)),0)))[:2] for i in range(8)])
if __name__=='__main__':
    view('domino',0); print('check',[[round(q,3) for q in wc(s,cam,Vector((*SPOT[g],0)))[:2]] for g in SPOT])
    out={}
    for g in SPOT:
        view(g,0); a=pts(g); o=[]
        for t in (.42,.74,1):
            view(g,t); b=pts(g); r=[]
            for k in (0,1): m,c0=np.polyfit(b[:,k],a[:,k],1); r.append((c0,m)); 
            err=np.abs(np.stack([b[:,k]*r[k][1]+r[k][0] for k in (0,1)],1)-a).max(0)/np.array([r[0][1],r[1][1]])
            o.append([round(float(v),4) for v in (r[0][0],r[1][0],r[0][1],r[1][1])]+[round(float(e),3) for e in err])
        out[g]=o; print(g,o)
    json.dump(out,open('fit.json','w'))

