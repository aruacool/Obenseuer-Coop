"""Needs rig.json, body.npz and guitar.npz, the skeleton, a preview body and the guitar read from the game files; they are game data and not in this repository.
Rig kit: forward kinematics, skinning and a preview renderer for the game's player body.
Unity space: left handed, x = the character's RIGHT, y = up, z = FORWARD (the face looks to +z). Metres. Quaternions are (x,y,z,w)."""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw
HERE = os.path.dirname(os.path.abspath(__file__))
RIG = json.load(open(os.path.join(HERE, 'rig.json')))
BONES = RIG['bones']; HUMAN = RIG['human']; INDEX = {}
for i, b in enumerate(BONES): INDEX.setdefault(b['name'], i)
_B = np.load(os.path.join(HERE, 'body.npz'))

def qmul(a, b):
    x1,y1,z1,w1 = a; x2,y2,z2,w2 = b
    return np.array([w1*x2+x1*w2+y1*z2-z1*y2, w1*y2-x1*z2+y1*w2+z1*x2, w1*z2+x1*y2-y1*x2+z1*w2, w1*w2-x1*x2-y1*y2-z1*z2])
def qinv(q): return np.array([-q[0],-q[1],-q[2],q[3]])
def qaxis(axis, degrees):
    a = np.asarray(axis, float); a = a/np.linalg.norm(a); h = np.radians(degrees)/2
    return np.append(a*np.sin(h), np.cos(h))
def qrot(q, v): return qmat(q) @ np.asarray(v, float)
def qmat(q):
    x,y,z,w = np.asarray(q, float)/np.linalg.norm(q)
    return np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],[2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],[2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])
def qfromto(a, b):
    """Shortest rotation that turns direction a into direction b."""
    a = np.asarray(a,float)/np.linalg.norm(a); b = np.asarray(b,float)/np.linalg.norm(b); d = a@b
    if d < -0.999999:
        o = np.cross(a,[1,0,0]) if abs(a[0])<0.9 else np.cross(a,[0,1,0]); return qaxis(o,180)
    q = np.append(np.cross(a,b), 1+d); return q/np.linalg.norm(q)

def fk(local_rot=None, hips_offset=(0,0,0)):
    """local_rot: {game bone name: local quaternion}; bones left out keep their rest rotation.
    hips_offset: metres, added to the hips ('spine') rest position, in character space (x right, y up, z forward).
    Returns (world positions [n,3], world rotations [list of quats], world scales)."""
    local_rot = local_rot or {}; P=[];Q=[];S=[]
    for i,b in enumerate(BONES):
        r = np.asarray(local_rot.get(b['name'], b['rot']) if INDEX[b['name']]==i else b['rot'], float)
        p = np.array(b['pos']); s = np.array(b['scale'])
        if b['parent'] < 0: P.append(p);Q.append(r);S.append(s); continue
        k = b['parent']; wp = P[k] + qrot(Q[k], S[k]*p)
        if b['name']=='spine' and INDEX['spine']==i: wp = wp + np.asarray(hips_offset, float)
        P.append(wp); Q.append(qmul(Q[k], r)); S.append(S[k]*s)
    return np.array(P), Q, np.array(S)

def skin(local_rot=None, hips_offset=(0,0,0)):
    P,Q,S = fk(local_rot, hips_offset)
    M = np.array([qmat(q)*s for q,s in zip(Q,S)])
    b = _B['bone']; v = np.einsum('vkij,vkj->vki', M[b], _B['local']) + P[b]
    return (v*_B['weight'][:,:,None]).sum(1)

GUITAR = np.load(os.path.join(HERE, 'guitar.npz'))
def place(v, pos, rot): return np.array(v)@qmat(rot).T + np.asarray(pos, float)
def guitar_prop(pos, rot):
    """The game's guitar, mesh space -> character space with this position and rotation."""
    return place(GUITAR['v'], pos, rot), GUITAR['tri'], np.tile([150,92,44],(len(GUITAR['tri']),1))
def box(lo, hi, color):
    x=np.array([[a,b,c] for a in (lo[0],hi[0]) for b in (lo[1],hi[1]) for c in (lo[2],hi[2])],float)
    f=np.array([[0,1,3],[0,3,2],[4,6,7],[4,7,5],[0,4,5],[0,5,1],[2,3,7],[2,7,6],[0,2,6],[0,6,4],[1,5,7],[1,7,3]])
    return x, f, np.tile(color,(12,1))
PALM = {'hand.R': np.array([0.017,0.073,0.005]), 'hand.L': np.array([-0.017,0.073,0.005])}
def tool_prop(local_rot=None, hips_offset=(0,0,0), hand='hand.R', sign=1):
    """A stand-in hatchet the way the mod holds tools: the handle runs through the palm point along the hand bone's z
    (the head on the +z side for sign=1), the blade edge toward the bone's +y."""
    P,Q,S = fk(local_rot, hips_offset); i=INDEX[hand]; o=P[i]+qrot(Q[i], PALM[hand]*S[i]); out=[]
    for v,t,c in (box((-.012,-.016,-.08),(.012,.016,.36*1),(120,84,50)), box((-.014,-.04,.28),(.014,.11,.36),(150,155,165))):
        v=v*np.array([1,1,sign]); out.append((np.array([o+qrot(Q[i],p) for p in v]), t, c))
    return out
def render(local_rot=None, hips_offset=(0,0,0), yaw=0, size=360, pitch=8, text=None, props=()):
    """props: list of (vertices in character space [n,3], triangles [m,3], colours [m,3]).
    yaw 0 = camera in front, 90 = camera at the character's right side, 180 = behind, 35/145 = three quarter."""
    v = skin(local_rot, hips_offset); a=np.radians(yaw); c=np.radians(pitch)
    f = -np.array([np.sin(a)*np.cos(c), np.sin(c), np.cos(a)*np.cos(c)])      # view direction
    r = np.cross([0,1,0], f); r/=np.linalg.norm(r); u = np.cross(f, r)
    ctr = np.array([0,0.92,0]); scale = size/2.15
    pr = lambda w: np.c_[size/2+(w-ctr)@r*scale, size/2-(w-ctr)@u*scale]
    t=_B['tri']; color=_B['color']; body=len(t)
    for pv,pt,pc in props: t=np.vstack([t,np.asarray(pt)+len(v)]); v=np.vstack([v,pv]); color=np.vstack([color,pc])
    xy = pr(v); z=(v-ctr)@f; tv=v[t]
    n = np.cross(tv[:,1]-tv[:,0], tv[:,2]-tv[:,0]); n/= np.linalg.norm(n,axis=1,keepdims=True)+1e-9
    face = n@f; keep = np.where((face<0)|(np.arange(len(t))>=body))[0]
    n = np.where(face[:,None]>0,-n,n)
    light = np.clip(n@(np.array([0.35,0.8,0])+-0.5*f),0,1)*0.65+0.35
    col = np.clip(color*light[:,None],0,255).astype(int)
    img = Image.new('RGB',(size,size),(226,228,232)); d = ImageDraw.Draw(img)
    for g in np.arange(-1,1.01,0.25):
        for p in ((np.array([[g,0,-1],[g,0,1]])),(np.array([[-1,0,g],[1,0,g]]))): d.line([tuple(q) for q in pr(p)], fill=(190,194,200))
    for i in keep[np.argsort(-z[t[keep]].mean(1))]: d.polygon([tuple(q) for q in xy[t[i]]], fill=tuple(col[i]))
    if text: d.text((6,4),text,fill=(30,30,30))
    return img

def load_clip(path):
    """{'fps':30,'bones':[names],'frames':[{'hips':[x,y,z],'rot':[[x,y,z,w],... same order as bones]}]}"""
    c = json.load(open(path)); return c, [(dict(zip(c['bones'],f['rot'])), f['hips']) for f in c['frames']]

def sheet(path, out, yaws=(0,90,180,145), count=8, size=260):
    c, fr = load_clip(path); pick=[round(i*len(fr)/count)%len(fr) for i in range(count)]
    im = Image.new('RGB',(size*count,size*len(yaws)))
    for y,w in enumerate(yaws):
        for x,i in enumerate(pick): im.paste(render(*fr[i],yaw=w,size=size,text='f%d yaw%d'%(i,w)),(x*size,y*size))
    im.save(out)

def gif(path, out, yaws=(145,90), size=320, step=2):
    c, fr = load_clip(path); ims=[]
    for f in fr[::step]:
        im=Image.new('RGB',(size*len(yaws),size))
        for k,w in enumerate(yaws): im.paste(render(*f,yaw=w,size=size),(k*size,0))
        ims.append(im)
    ims[0].save(out,save_all=True,append_images=ims[1:],duration=1000*step/c['fps'],loop=0)

if __name__=='__main__':
    im=Image.new('RGB',(360*4,360))
    for k,w in enumerate((0,90,180,145)): im.paste(render(yaw=w,text='rest yaw%d'%w),(k*360,0))
    im.save(os.path.join(HERE,'rest.png'))
    P,Q,S=fk()
    for h,n in HUMAN.items(): print(h,n,P[INDEX[n]].round(3))
