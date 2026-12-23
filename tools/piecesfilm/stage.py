# The "game pieces" advert, in Blender (bpy): a café table where a domino, a chess king, two backgammon dice and a
# ludo pawn argue about who is the best. Everything is modelled here (no outside assets). Units: 1 = 1 cm.
# The pieces face -Y. Each Piece has squash/lean/hop, eyes that look somewhere, lids, brows and a talking mouth.
import bpy, math, random
from mathutils import Vector, Matrix, Euler
C = bpy.context; D = bpy.data

def srgb(h):
    h = h.lstrip('#'); v = [int(h[i:i+2], 16) / 255 for i in (0, 2, 4)]
    return tuple(c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4 for c in v) + (1,)

def mat(name, col, rough=.4, metal=0, coat=0, sss=0, trans=0, ior=1.45, emit=0, bump=0, bscale=8):
    m = D.materials.get(name)
    if m: return m
    m = D.materials.new(name); m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    c = srgb(col) if isinstance(col, str) else col
    b.inputs['Base Color'].default_value = c; b.inputs['Roughness'].default_value = rough; b.inputs['Metallic'].default_value = metal
    b.inputs['Coat Weight'].default_value = coat; b.inputs['Coat Roughness'].default_value = .08
    b.inputs['Subsurface Weight'].default_value = sss; b.inputs['Subsurface Radius'].default_value = (.5, .3, .15); b.inputs['Subsurface Scale'].default_value = .4
    b.inputs['Transmission Weight'].default_value = trans; b.inputs['IOR'].default_value = ior
    if emit: b.inputs['Emission Color'].default_value = c; b.inputs['Emission Strength'].default_value = emit
    if bump:
        nt = m.node_tree; n = nt.nodes.new('ShaderNodeTexNoise'); n.inputs['Scale'].default_value = bscale; n.inputs['Detail'].default_value = 6
        bp = nt.nodes.new('ShaderNodeBump'); bp.inputs['Strength'].default_value = bump; bp.inputs['Distance'].default_value = .05
        tc = nt.nodes.new('ShaderNodeTexCoord'); nt.links.new(tc.outputs['Object'], n.inputs['Vector'])
        nt.links.new(n.outputs[0], bp.inputs['Height']); nt.links.new(bp.outputs[0], b.inputs['Normal'])
    return m

def link(o, parent=None, m=None, smooth=True):
    C.scene.collection.objects.link(o)
    if parent: o.parent = parent
    if m: o.data.materials.append(m)
    if smooth and o.type == 'MESH':
        for f in o.data.polygons: f.use_smooth = True
    return o
def empty(name, parent=None, loc=(0, 0, 0)):
    o = D.objects.new(name, None); C.scene.collection.objects.link(o); o.parent = parent; o.location = loc; return o
def mesh(name, v, f, parent=None, m=None, smooth=True):
    me = D.meshes.new(name); me.from_pydata(v, [], f); me.update(); return link(D.objects.new(name, me), parent, m, smooth)
def lathe(name, prof, parent=None, m=None, n=64):
    v, f = [], []
    for r, z in prof:
        for i in range(n): a = 2 * math.pi * i / n; v.append((r * math.cos(a), r * math.sin(a), z))
    for j in range(len(prof) - 1):
        for i in range(n): k = (i + 1) % n; f.append((j*n+i, j*n+k, (j+1)*n+k, (j+1)*n+i))
    return mesh(name, v, f, parent, m)
def catmull(pts, k=8):
    out = []
    for i in range(len(pts) - 1):
        p0, p1, p2, p3 = pts[max(0, i-1)], pts[i], pts[i+1], pts[min(len(pts)-1, i+2)]
        for s in range(k):
            t = s / k; out.append(tuple(.5*(2*b+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(3*b-a-3*c+d)*t**3) for a, b, c, d in zip(p0, p1, p2, p3)))
    return out + [pts[-1]]
def ball(name, r, parent=None, m=None, loc=(0,0,0), scale=(1,1,1), seg=40):
    prof = [(max(1e-4, r*math.sin(math.pi*i/(seg//2))), -r*math.cos(math.pi*i/(seg//2))) for i in range(seg//2+1)]
    o = lathe(name, prof, parent, m, seg); o.location = loc; o.scale = scale; return o
def rbox(name, size, bev, parent=None, m=None, loc=(0,0,0), seg=6):
    x, y, z = (s/2 for s in size)
    v = [(a*x, b*y, c*z) for a in (-1,1) for b in (-1,1) for c in (-1,1)]
    f = [(0,1,3,2),(4,6,7,5),(0,4,5,1),(2,3,7,6),(0,2,6,4),(1,5,7,3)]
    o = mesh(name, v, f, parent, m); o.location = loc
    b = o.modifiers.new('b', 'BEVEL'); b.width = bev; b.segments = seg; b.limit_method = 'NONE'; return o
def tube(name, pts, rad, parent=None, m=None):
    cu = D.curves.new(name, 'CURVE'); cu.dimensions = '3D'; cu.bevel_depth = 1; cu.bevel_resolution = 6; cu.use_fill_caps = True
    P = catmull(pts, 8); R = [r[0] for r in catmull([(r,) for r in rad], 8)]
    s = cu.splines.new('POLY'); s.points.add(len(P) - 1)
    for q, p, r in zip(s.points, P, R): q.co = (*p, 1); q.radius = r
    s.use_smooth = True
    o = D.objects.new(name, cu); C.scene.collection.objects.link(o); o.parent = parent
    if m: cu.materials.append(m)
    return o

class Piece:
    """front(x, z) → y of the face surface at that spot, so features sit on flat and round bodies alike."""
    def __init__(s, name, front, eye_z, eye_dx, eye_r, mouth_z, mouth_w, height, brow='#2a1a10', brow_w=1.0, iris='#6b3f1d', lid='#efe3c8'):
        s.name, s.front, s.mz, s.mw, s.h = name, front, mouth_z, mouth_w, height
        s.root = empty(name); s.body = empty(name + '_b', s.root)
        s.er = eye_r; s.eyes = []; s.lids = []; s.brows = []; s.seed = sum(map(ord, name))
        W, I, K, L = mat('EyeW', '#fbfaf5', .12, coat=1), mat('Iris' + iris, iris, .15, coat=1), mat('Pupil', '#050403', .08, coat=1), mat('Lid' + lid, lid, .45, sss=.1)
        for sx in (-1, 1):
            x = sx * eye_dx; y = front(x, eye_z)
            e = empty('eye', s.body, (x, y + eye_r * .28, eye_z)); g = empty('gaze', e)
            ball('white', eye_r, g, W)
            ball('iris', eye_r * .56, g, I, (0, -eye_r * .82, 0), (1, .36, 1)); ball('pupil', eye_r * .33, g, K, (0, -eye_r * .93, 0), (1, .36, 1))
            ball('glint', eye_r * .1, e, mat('Glint', '#ffffff', .3, emit=2.5), (eye_r * .24, -eye_r * 1.06, eye_r * .26))
            n = 16; prof = [(eye_r * 1.1 * math.sin(math.pi / 2 * i / n), eye_r * 1.1 * math.cos(math.pi / 2 * i / n)) for i in range(n, -1, -1)]
            up = lathe('lid', [(max(r, 1e-4), z) for r, z in prof], e, L, 40); lo = lathe('lid2', [(max(r, 1e-4), z) for r, z in prof], e, L, 40)
            for o in (up, lo): md = o.modifiers.new('s', 'SOLIDIFY'); md.thickness = eye_r * .07
            s.eyes.append(g); s.lids.append((up, lo))
            bz = eye_z + eye_r * 1.32; br = empty('brow', s.body, (x, front(x, bz) - eye_r * .16, bz)); w = eye_r * .95
            tube('browm', [(-w, .06, -.08*w), (-w*.3, -.02, .16*w), (w*.35, -.02, .16*w), (w, .06, -.05*w)], [eye_r*.07*brow_w, eye_r*.2*brow_w, eye_r*.2*brow_w, eye_r*.07*brow_w], br, mat('Brow' + brow, brow, .75))
            s.brows.append((br, sx, bz))
        # the mouth: a grid; rows of it are teeth, dark, tongue
        s.nu, s.nv = 28, 14
        v = [(0, 0, 0)] * (s.nu * s.nv); f = [(j*s.nu+i, j*s.nu+i+1, (j+1)*s.nu+i+1, (j+1)*s.nu+i) for j in range(s.nv-1) for i in range(s.nu-1)]
        s.mouth = mesh('mouth', v, f, s.body)
        for m in (mat('Teeth', '#fffdf4', .2, coat=.6), mat('MouthIn', '#3a0a0c', .5), mat('Tongue', '#c8434a', .3, coat=.5)): s.mouth.data.materials.append(m)
        for k, p in enumerate(s.mouth.data.polygons): j = k // (s.nu - 1); p.material_index = 0 if j < 3 else 2 if j > 8 else 1
        s.lip = tube('lip', [(i, 0, 0) for i in range(5)], [mouth_w * .035] * 5, s.body, mat('Lip', '#5a1d17', .4))
        s.set()
    def set(s, x=0, y=0, z=0, turn=0, lean=0, nod=0, squash=1, look=None, blink=0, lid=.12, brow=0, brow_h=0, open_=0, wide=0, smile=.5, wink=0):
        """turn/lean/nod in degrees; look: world point; lid: 0 wide open..1 shut; brow: + angry, - worried; brow_h: raise."""
        s.root.location = (x, y, z); s.root.rotation_euler = (math.radians(nod), math.radians(lean), math.radians(turn))
        k = 1 / math.sqrt(max(.2, squash)); s.body.scale = (k, k, squash)
        s.pos = Vector((x, y, z))
        yaw = pit = 0
        if look is not None:
            M = Matrix.LocRotScale(s.root.location, s.root.rotation_euler, None); l = M.inverted() @ Vector(look)
            d = l - Vector((0, s.eyes[0].parent.location.y, s.eyes[0].parent.location.z))
            yaw = math.atan2(d.x, -d.y); pit = math.atan2(d.z, math.hypot(d.x, d.y))
            yaw = max(-.62, min(.62, yaw)); pit = max(-.42, min(.42, pit))
        for g in s.eyes: g.rotation_euler = (-pit, 0, yaw)
        shut = max(lid, blink)
        for n_, (up, lo) in enumerate(s.lids):   # half shells turning about the eye's side axis
            shut = max(lid, blink, wink if n_ else 0)
            up.rotation_euler = (math.radians(-66 + 72 * shut), 0, 0); lo.rotation_euler = (math.radians(180 + 52 - 42 * shut), 0, 0)
        for br, sx, bz in s.brows:
            br.rotation_euler = (0, math.radians(sx * 24 * -brow), 0); br.location.z = bz + s.er * (.42 * brow_h - .28 * max(0, brow))
        w = s.mw * (1 + .25 * wide - .28 * open_); h = s.mw * (.03 + .95 * open_); sm = s.mw * .32 * (smile - .15 * open_)
        def pt(u, v, off):   # u -1..1, v 0 top..1 bottom
            X = u * w / 2; arch = (1 - u * u)
            top = sm * (u * u) - sm * .5 + arch * h * .12; bot = top - h * math.sqrt(max(0, arch)) * (1 - .1 * u * u)
            Z = s.mz + top + (bot - top) * v; return (X, s.front(X, Z) - off, Z)
        co = []
        for j in range(s.nv):
            for i in range(s.nu): co += pt(-1 + 2 * i / (s.nu - 1), j / (s.nv - 1), .012)
        s.mouth.data.vertices.foreach_set('co', co); s.mouth.data.update()
        loop = [pt(-1 + 2 * i / 16, 0, .02) for i in range(17)] + [pt(1 - 2 * i / 16, 1, .02) for i in range(17)]
        sp = s.lip.data.splines[0]; n = len(sp.points); sp.use_cyclic_u = False
        P = loop + [loop[0]]
        for i, q in enumerate(sp.points):
            a = i / (n - 1) * (len(P) - 1); k0 = min(int(a), len(P) - 2); t = a - k0; q.co = tuple(P[k0][c] * (1 - t) + P[k0+1][c] * t for c in range(3)) + (1,)

def domino():
    W, H, T = 2.7, 5.3, 1.15; F = lambda x, z: -T / 2
    p = Piece('dosh', F, 3.98, .56, .5, 2.78, 1.05, H, brow='#e9e6df', brow_w=1.5, lid='#eadfc4')
    iv = mat('Ivory', '#f3e8cf', .28, coat=.6, sss=.25, bump=.04, bscale=2)
    rbox('tile', (W, T, H), .3, p.body, iv, (0, 0, H/2)); blk = mat('Pip', '#15110e', .25, coat=.8)
    rbox('line', (W * .74, .05, .07), .02, p.body, blk, (0, -T/2, 2.12), 2); ball('pin', .15, p.body, mat('Brass', '#d9a441', .22, 1), (0, -T/2, 2.12), (1, .5, 1))
    for sx in (-1, 1):
        for z in (.5, 1.07, 1.64): ball('pip', .22, p.body, blk, (sx * .68, -T/2 + .02, z), (1, .3, 1))
        tube('mo', [(0, -T/2 - .12, 3.2), (sx*.32, -T/2 - .2, 3.24), (sx*.68, -T/2 - .16, 3.05), (sx*1.0, -T/2 - .12, 3.2), (sx*1.1, -T/2 - .1, 3.42)], [.13, .2, .17, .09, .03], p.body, mat('BrowW', '#efece6', .8))
    fz = empty('fez', p.body, (.12, 0, H - .06)); fz.rotation_euler = (0, math.radians(7), 0)
    lathe('tar', catmull([(1e-3, 0), (.86, 0), (.88, .05), (.84, .4), (.7, 1.25), (.66, 1.34), (.6, 1.37), (1e-3, 1.37)], 6), fz, mat('Felt', '#a3141b', .85, bump=.25, bscale=40)).scale = (1.12, .74, 1)
    tube('tas', [(0, 0, 1.4), (.4, -.1, 1.44), (.75, -.12, 1.2), (.86, -.12, .75), (.88, -.12, .35)], [.035, .035, .04, .06, .11], fz, mat('Tassel', '#0d0b0b', .8))
    return p

def king():
    prof = [(1e-3, 0), (1.5, 0), (1.55, .12), (1.5, .4), (1.32, .55), (1.36, .7), (1.2, .95), (1.02, 1.3), (.98, 2.2), (1.04, 3.2), (1.14, 4.3), (1.2, 5.0), (1.34, 5.12), (1.36, 5.28), (1.2, 5.42), (1.02, 5.5)]
    P = catmull(prof, 5)
    def rad(z):
        for (r0, z0), (r1, z1) in zip(P, P[1:]):
            if z0 <= z <= z1 and z1 > z0: return r0 + (r1 - r0) * (z - z0) / (z1 - z0)
        return 1.0
    F = lambda x, z: -math.sqrt(max(.05, rad(z) ** 2 - x * x))
    p = Piece('malek', F, 4.15, .43, .42, 2.85, .82, 7.2, brow='#1a0f0a', brow_w=1.1, iris='#3f6b45', lid='#54240f')
    w = mat('Rosewood', '#6b2c14', .25, coat=.9, bump=.05, bscale=3); g = mat('Gold', '#e6b04a', .18, 1)
    lathe('kb', P, p.body, w); 
    lathe('ring', catmull([(1.4, .5), (1.47, .57), (1.4, .66)], 5), p.body, g); lathe('ring2', catmull([(1.3, 5.06), (1.42, 5.2), (1.3, 5.34)], 5), p.body, g)
    n = 96; v, f = [], []   # the crown: a wall whose top edge rises in five points
    for i in range(n):
        a = 2 * math.pi * i / n; tip = abs(((i / n * 6) % 1) - .5) * 2; zt = 6.05 + .6 * tip ** 1.4; r = 1.0 + .0 * tip
        v += [(1.0*math.cos(a), 1.0*math.sin(a), 5.42), ((1.12+.14*tip)*math.cos(a), (1.12+.14*tip)*math.sin(a), zt)]
    for i in range(n): k = (i+1) % n; f.append((2*i, 2*k, 2*k+1, 2*i+1))
    cr = mesh('crown', v, f, p.body, g); cr.modifiers.new('s', 'SOLIDIFY').thickness = .1
    for i in range(6): a = 2 * math.pi * i / 6; ball('jew', .13, p.body, mat('Pearl', '#fff6e6', .15, coat=1), (1.27*math.cos(a), 1.27*math.sin(a), 6.72))
    lathe('velvet', catmull([(1.02, 5.5), (.98, 6.0), (.7, 6.4), (1e-3, 6.52)], 6), p.body, mat('Velvet', '#7a1026', .8)); ball('top', .22, p.body, g, (0, 0, 6.65))
    for sx in (-1, 1):
        y = lambda x, z: F(x, z) - .1
        tube('mo', [(0, y(0, 3.25), 3.25), (sx*.28, y(.28, 3.27) - .04, 3.27), (sx*.6, y(.6, 3.2), 3.18), (sx*.86, y(.8, 3.4) - .1, 3.42), (sx*.74, y(.74, 3.6) - .12, 3.62)], [.08, .13, .09, .05, .02], p.body, mat('Brow#1a0f0a', '#1a0f0a', .75))
    return p

def die(name, col, pip, face=True):
    S = 2.15; F = lambda x, z: -S / 2
    p = Piece(name, F, 1.32, .46, .4, .66, .78, S, brow='#2a0d0a', iris='#2f5f86', lid=col)
    m = mat('Die' + col, col, .12, coat=1, sss=.3); rbox('cube', (S,) * 3, .34, p.body, m, (0, 0, S/2), 8); pm = mat('DP' + pip, pip, .25, coat=.5)
    h = S / 2
    for sx in (-1, 1):   # five on top, six on the sides
        for a, b in ((-.55, 0), (0, 0), (.55, 0)):
            for c in (-.45, .45): ball('p', .2, p.body, pm, (sx * (h - .02), c, h + a), (.3, 1, 1), 20)
    for a, b in ((-.5, -.5), (.5, -.5), (0, 0), (-.5, .5), (.5, .5)): ball('p', .2, p.body, pm, (a, b, S - .02), (1, 1, .3), 20)
    return p

def pawn():
    prof = [(1e-3, 0), (1.12, 0), (1.18, .12), (1.12, .34), (.9, .5), (.66, .9), (.5, 1.5), (.46, 1.72), (.62, 1.8), (.64, 1.9), (.5, 1.98)]
    F = lambda x, z: -math.sqrt(max(.03, 1.02 ** 2 - x * x - (z - 2.75) ** 2))
    p = Piece('asfar', F, 2.92, .4, .4, 2.32, .62, 3.8, brow='#7a4a00', iris='#3a2a1a', lid='#f2b21a')
    y = mat('Yellow', '#f7b512', .16, coat=1, sss=.2); lathe('b', catmull(prof, 5), p.body, y); ball('h', 1.02, p.body, y, (0, 0, 2.75), seg=56); return p

def tea(x, y, s=1):
    r = empty('tea', None, (x, y, 0)); r.scale = (s,) * 3
    lathe('saucer', catmull([(1e-3, .1), (2.2, .1), (3.2, .38), (3.9, .62), (3.95, .72), (3.2, .52), (2.2, .26), (1e-3, .24)], 5), r, mat('China', '#f7f3ea', .15, coat=1))
    o = catmull([(1.9, .3), (2.05, .5), (2.0, 1.5), (1.85, 3.2), (2.05, 5.2), (2.45, 7.2)], 6); i = [(a - .14, max(b, .62)) for a, b in o]
    lathe('glass', [(1e-3, .3)] + o + i[::-1] + [(1e-3, .62)], r, mat('Glass', '#ffffff', .01, trans=1, ior=1.45))
    t = [(a - .15, b) for a, b in o if .64 <= b <= 5.9]; lathe('liq', [(1e-3, .64)] + t + [(1e-3, t[-1][1])], r, mat('Tea', '#8a2607', .02, trans=1, ior=1.33))
    lathe('band', [(a + .012, b) for a, b in o if 5.9 < b < 6.5], r, mat('Gold', '#e6b04a', .18, 1))
    for k in range(5): a = k * 1.3; q = ball('mint', .55, r, mat('Mint', '#2f7d32', .5, sss=.2), (.8*math.cos(a), .8*math.sin(a), 6.0 + .15*k), (1, .55, .16), 16); q.rotation_euler = (.4*math.sin(a), .5, a)
    return r

def phone(img=None):
    r = empty('phone'); L, H, T = 16.2, 7.6, .8
    rbox('pb', (L, T, H), .38, r, mat('PhoneB', '#101114', .25, .7, coat=.6), (0, 0, H/2), 8)
    sc = mesh('screen', [(-L/2+.3, -T/2-.012, .3), (L/2-.3, -T/2-.012, .3), (L/2-.3, -T/2-.012, H-.3), (-L/2+.3, -T/2-.012, H-.3)], [(0, 1, 2, 3)], r, smooth=False)
    uv = sc.data.uv_layers.new(); [setattr(uv.data[i], 'uv', c) for i, c in enumerate(((0, 0), (1, 0), (1, 1), (0, 1)))]
    m = D.materials.new('Screen'); m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
    e = nt.nodes.new('ShaderNodeEmission'); o = nt.nodes.new('ShaderNodeOutputMaterial'); t = nt.nodes.new('ShaderNodeTexImage'); t.name = 'shot'
    if img: t.image = D.images.load(img, check_existing=True)
    nt.links.new(t.outputs[0], e.inputs[0]); nt.links.new(e.outputs[0], o.inputs[0]); e.inputs[1].default_value = 1.6; sc.data.materials.append(m)
    r['ok'] = 1; return r, t, e

def wood(name, a, b, scale=.16):
    m = D.materials.new(name); m.use_nodes = True; nt = m.node_tree; bs = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    N = nt.nodes.new; tc, mp, wv, ns, cr, bp = N('ShaderNodeTexCoord'), N('ShaderNodeMapping'), N('ShaderNodeTexWave'), N('ShaderNodeTexNoise'), N('ShaderNodeValToRGB'), N('ShaderNodeBump')
    mp.inputs['Scale'].default_value = (scale * .22, scale * .75, scale); wv.inputs['Scale'].default_value = 1.1; wv.bands_direction = 'Y'
    wv.inputs['Distortion'].default_value = 11; wv.inputs['Detail'].default_value = 5; wv.inputs['Detail Scale'].default_value = 1.3
    ns.inputs['Scale'].default_value = 9; ns.inputs['Detail'].default_value = 8
    mix = N('ShaderNodeMath'); mix.operation = 'MULTIPLY_ADD'; mix.inputs[1].default_value = .55
    L = nt.links.new; L(tc.outputs['Object'], mp.inputs[0]); L(mp.outputs[0], wv.inputs[0]); L(mp.outputs[0], ns.inputs[0])
    L(wv.outputs['Fac'] if 'Fac' in wv.outputs else wv.outputs[1], mix.inputs[0]); half = N('ShaderNodeMath'); half.operation = 'MULTIPLY'; half.inputs[1].default_value = .45; L(ns.outputs[0], half.inputs[0]); L(half.outputs[0], mix.inputs[2])
    L(mix.outputs[0], cr.inputs[0]); cr.color_ramp.elements[0].color = srgb(a); cr.color_ramp.elements[1].color = srgb(b); cr.color_ramp.elements[0].position = .25; cr.color_ramp.elements[1].position = .8
    L(cr.outputs[0], bs.inputs['Base Color']); L(mix.outputs[0], bp.inputs['Height']); bp.inputs['Strength'].default_value = .08; bp.inputs['Distance'].default_value = .1; L(bp.outputs[0], bs.inputs['Normal'])
    bs.inputs['Roughness'].default_value = .3; bs.inputs['Coat Weight'].default_value = .5; bs.inputs['Coat Roughness'].default_value = .12; return m

def area(name, loc, aim, power, size, col):
    l = D.lights.new(name, 'AREA'); l.energy = power; l.size = size; l.color = srgb(col)[:3]; o = D.objects.new(name, l); C.scene.collection.objects.link(o)
    o.location = loc; o.rotation_euler = (Vector(aim) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler(); return o

def cafe():
    """The table, and a café far behind it (always out of focus): green dado, cream wall, arches, lanterns, chairs."""
    t = rbox('table', (74, 46, 3), .5, None, wood('Walnut', '#3a1a0c', '#6a3417'), (0, 8, -1.5), 4)
    rnd = random.Random(4)
    for sx in (-1, 1): rbox('inlay', (.5, 42, .02), .01, None, mat('Brass', '#d9a441', .22, 1), (sx * 33, 8, .005), 1)
    for y in (-11.5, 27.5): rbox('inlay', (66.5, .5, .02), .01, None, mat('Brass', '#d9a441', .22, 1), (0, y, .005), 1)
    rbox('wall', (420, 2, 190), .1, None, mat('Cream', '#d9b071', .9), (0, 150, 60), 1); rbox('dado', (420, 3, 62), .1, None, mat('Green', '#0f4a35', .6), (0, 148.6, -8), 1); rbox('rail', (420, 4, 3), .1, None, mat('Red', '#8a1a14', .5), (0, 148, 24), 1)
    for k in (-1, 0, 1):   # arched windows onto a dusk street
        x = k * 74 + 6; n = 24; v = [(x - 20, 146.8, 30), (x + 20, 146.8, 30)] + [(x + 20 * math.cos(math.pi * i / n), 146.8, 78 + 20 * math.sin(math.pi * i / n)) for i in range(n + 1)]
        mesh('win', v, [tuple(range(len(v)))], None, mat('Dusk', '#3b6fb5', .5, emit=1.3), False)
        for q in range(-1, 2): rbox('bar', (1.6, 1, 70), .1, None, mat('DarkW', '#2b140a', .6), (x + q * 13, 146, 62), 1)
    rnd2 = random.Random(9); cols = ['#ffb347', '#ff8a3c', '#ffc45e', '#ff9a4a', '#ffd08a', '#5fe0c0', '#ff5f52']
    for i in range(26):
        x = -95 + 190 * ((i * .618) % 1); y = rnd2.uniform(92, 140); z = rnd2.uniform(24, 62); c = cols[(i * 3) % 7 if i % 4 else (i // 4) % 5]; r = rnd2.uniform(1.5, 3.1)
        ball('lamp', r, None, mat('L' + c, c, .5, emit=16), (x, y, z), (1, 1, 1.3), 20); rbox('cord', (.3, .3, 90), .05, None, mat('DarkW', '#2b140a', .6), (x, y, z + 47), 1)
    for x, y in [(-60, 96), (-30, 118), (34, 112), (66, 92)]:   # other tables and chairs
        lathe('tb', [(1e-3, -12), (13, -12), (13, -10.6), (1e-3, -10.6)], None, mat('DarkW', '#2b140a', .6)).location = (x, y, 0)
        for d in (-1, 1):
            for q in range(3): rbox('slat', (1.4, 1.2, 20), .3, None, mat('Chair', '#7a3d17', .5), (x + d * 15 + (q - 1) * 3.2, y, -2), 1)
            rbox('top', (9, 1.6, 2.4), .4, None, mat('Chair', '#7a3d17', .5), (x + d * 15, y, 8.5), 1)
        ball('tg', 1.8, None, mat('TeaFar', '#d0581a', .2, emit=1.5), (x + 3, y, -7.6), (1, 1, 1.5), 16)
    area('Key', (-26, -30, 40), (0, 0, 3), 26000, 16, '#ffe2bd'); area('Fill', (34, -26, 18), (0, 0, 3), 7000, 26, '#b9d2ff')
    area('RimL', (-24, 30, 26), (0, 0, 4), 19000, 10, '#ffb066'); area('RimR', (26, 28, 22), (0, 0, 4), 15000, 10, '#ff8f4d')
    for n in ('Cream', 'Green', 'Red', 'DarkW', 'Chair', 'Dusk', 'TeaFar'):
        m = D.materials.get(n)
        if not m: continue
        nt = m.node_tree; col = next(x for x in nt.nodes if x.type == 'BSDF_PRINCIPLED').inputs['Base Color'].default_value[:]; nt.nodes.clear(); N = nt.nodes.new
        e, o, tc, vm, mr = N('ShaderNodeEmission'), N('ShaderNodeOutputMaterial'), N('ShaderNodeNewGeometry'), N('ShaderNodeVectorMath'), N('ShaderNodeMapRange'); vm.operation = 'DISTANCE'; vm.inputs[1].default_value = (0, 146, 42)
        k = {'Cream': 1.05, 'Dusk': 1.1, 'TeaFar': 1.5}.get(n, .85); e.inputs[0].default_value = col; mr.inputs[1].default_value = 10; mr.inputs[2].default_value = 130; mr.inputs[3].default_value = k * 1.15; mr.inputs[4].default_value = k * .35
        nt.links.new(tc.outputs['Position'], vm.inputs[0]); nt.links.new(vm.outputs['Value'], mr.inputs[0]); nt.links.new(mr.outputs[0], e.inputs[1]); nt.links.new(e.outputs[0], o.inputs[0])
    for m in D.materials: m.cycles.emission_sampling = 'NONE'
    w = D.worlds.new('W'); C.scene.world = w; w.use_nodes = True; b = next(n for n in w.node_tree.nodes if n.type == 'BACKGROUND'); b.inputs[0].default_value = srgb('#5b3a26'); b.inputs[1].default_value = .55

def setup(w, h, spp):
    for o in list(D.objects): D.objects.remove(o)
    s = C.scene; s.render.engine = 'CYCLES'; s.cycles.device = 'CPU'; s.cycles.samples = spp; s.cycles.use_adaptive_sampling = True; s.cycles.adaptive_threshold = .03
    s.cycles.use_denoising = True; s.cycles.denoiser = 'OPENIMAGEDENOISE'; s.cycles.max_bounces = 6; s.cycles.transmission_bounces = 6; s.cycles.diffuse_bounces = 1; s.cycles.glossy_bounces = 2
    s.cycles.sample_clamp_indirect = 4; s.cycles.caustics_reflective = s.cycles.caustics_refractive = False
    s.render.resolution_x, s.render.resolution_y, s.render.resolution_percentage = w, h, 100; s.render.use_persistent_data = True
    s.render.image_settings.file_format = 'JPEG'; s.render.image_settings.quality = 95
    s.view_settings.view_transform = 'AgX'
    for l in ('AgX - Medium High Contrast', 'Medium High Contrast'):
        try: s.view_settings.look = l; break
        except TypeError: pass
    c = D.cameras.new('cam'); o = D.objects.new('cam', c); s.collection.objects.link(o); s.camera = o; c.sensor_fit = 'VERTICAL'; c.sensor_height = 24; c.clip_end = 2000
    c.dof.use_dof = True; c.dof.aperture_fstop = .12; return o
def shot(cam, pos, look, lens=50, fstop=.12, focus=None, roll=0):
    p, l = Vector(pos), Vector(look); cam.location = p; q = (l - p).to_track_quat('-Z', 'Y'); cam.rotation_euler = (q @ Euler((0, 0, math.radians(roll))).to_quaternion()).to_euler()
    cam.data.lens = lens; cam.data.dof.aperture_fstop = fstop; cam.data.dof.focus_distance = ((Vector(focus) if focus else l) - p).length
