"""The twerk emote, authored with Codex (GPT-6.3 Astra). Writes twerk.json; pack_emote.py turns that into twerk.emote."""
from kit import *
import kit
FPS, BEAT, COUNT = 30,15,120
HITS = [0,15,30,45,60,67,75,82,90,105,120]
ACCENTS = [1,.91,1,1,.82,.69,.83,.72,1.06,.93,1]
TILT, SNAP, LEAN = 21,34,39
LOW, BOUNCE, BACK, KICK = .621,.058,-.264,.054
SWAY, ROLL, TWIST = .064,8,6
STANCE, TOE, POLE = .269,26,.59
GRIP, BANK, CURL = .157,.64,3
WRIST={-1:.102,1:.110}
LOOK_FRAME, LOOK_WIDTH, LOOK_ANGLE = 43,10,39
X,Y,Z=np.eye(3)
norm=np.linalg.norm
def unit(v): return v/norm(v)
def turn(x=0,y=0,z=0):
    return qmul(qaxis(Y,y),qmul(qaxis(Z,z),qaxis(X,x)))
def align(a,b,c,d):
    q=qfromto(a,c)
    u=unit(c)
    v=unit(np.cross(u,qrot(q,b)))
    w=unit(np.cross(u,d))
    return qmul(qaxis(u,np.degrees(np.arctan2(u@np.cross(v,w),v@w))),q)
P,Q,_=fk()
names=list(HUMAN.values())
ids=[INDEX[n] for n in names]
def solve(a,b,c,start,end,pole):
    first,second=P[b]-P[a],P[c]-P[b]
    length=norm(end-start)
    axis=(end-start)/length
    along=(length**2+first@first-second@second)/(2*length)
    h=first@first-along**2
    assert h>0,(a,length)
    mid=start+along*axis+np.sqrt(h)*unit(pole-axis*(axis@pole))
    return mid,mid-start,end-mid

def ease(x): return x*x*(3-2*x)
def pulse(t):
    t%=COUNT
    i=np.searchsorted(HITS,t,side='right')-1
    u=(t-HITS[i])/(HITS[i+1]-HITS[i])
    if u<.68: return ACCENTS[i]*(1-ease(u/.68))
    return ACCENTS[i+1]*ease((u-.68)/.32)
def pose(t,debug=False):
    hit=pulse(t)
    lift=pulse(t-.28)
    phase=np.pi*t/BEAT
    sway=np.cos(phase)*(.19+.81*np.cos(np.pi*(t-37.5)/COUNT)**12)
    glance=np.exp(-((t-LOOK_FRAME)/LOOK_WIDTH)**2)
    root=np.array([SWAY*sway,LOW+BOUNCE*lift,BACK-KICK*hit])
    off=root-P[140]
    D={140:turn(TILT+SNAP*hit,TWIST*sway,ROLL*sway),
       145:turn(49-6*hit,3*sway,3*sway),
       146:turn(48-3*lift,-3*sway,-3*sway),
       147:turn(LEAN-2*lift,-5*sway,-4*sway),
       211:turn(18,17*glance),212:turn(4,LOOK_ANGLE*glance-4*sway)}
    shoulder=root.copy()
    for a,b in [(140,145),(145,146),(146,147)]:
        shoulder+=qrot(D[a],P[b]-P[a])
    for s,l,r in [(-1,323,153),(1,330,181)]:
        hip=root+qrot(D[140],P[l]-P[140])
        ankle=np.array([s*STANCE,P[l+2,1],-.045])
        k,u,v=solve(l,l+1,l+2,hip,ankle,[s*POLE,0,1])
        side=s*X
        hinge=np.cross(u,v)
        D[l]=align(P[l+1]-P[l],X,u,hinge)
        D[l+1]=align(P[l+2]-P[l+1],X,v,hinge)
        toe=P[l+5]-P[l+2]
        D[l+2]=turn(0,s*TOE-np.degrees(np.arctan2(toe[0],toe[2])))
        D[l+5]=D[l+2]
        D[r-1]=qmul(D[147],turn(0,-s*9))
        arm=shoulder+qrot(D[147],P[r-1]-P[147])+qrot(D[r-1],P[r]-P[r-1])
        line=unit(u)
        out=Y+BANK*side
        n=unit(out-line*(line@out))
        wrist=k-GRIP*line+WRIST[s]*n
        line=unit(line-.30*s*np.cross(n,line))
        finger=line*np.cos(np.radians(CURL))-n*np.sin(np.radians(CURL))
        D[r+2]=align(P[r+13]-P[r+2],side,finger,n)
        elbow,f,g=solve(r,r+1,r+2,arm,wrist,side-.65*Z)
        D[r]=align(P[r+1]-P[r],X,f,-np.cross(f,g))
        D[r+1]=align(P[r+2]-P[r+1],side,g,qrot(D[r+2],side))
        if debug: print(s,*[p.round(3) for p in [hip,k,arm,elbow,wrist]])
    rot=[]
    for i in ids:
        parent=BONES[i]['parent']
        while parent>=0 and parent not in D: parent=BONES[parent]['parent']
        delta=qmul(qinv(D.get(parent,[0,0,0,1])),D[i])
        rot.append(unit(qmul(qmul(qinv(Q[BONES[i]['parent']]),delta),Q[i])))
    return dict(zip(names,rot)),off
def preview():
    for t,y in [(0,90),(10,90),(30,0),(45,145),(75,180)]:
        render(*pose(t,True),yaw=y,size=620).crop((55,80,565,600)).save(f'p{t}.png')

mesh=kit._B
owner=mesh['bone'][np.arange(len(mesh['bone'])),mesh['weight'].argmax(1)]
def gap(points,tri,n):
    # Project vertices onto the opposite surface along the palm normal.
    x=unit(np.cross(n,Z))
    basis=np.array([x,np.cross(n,x),n]).T
    a,b,c=(tri@basis).transpose(1,0,2)
    b=b-a
    c=c-a
    det=b[:,0]*c[:,1]-b[:,1]*c[:,0]
    p=points@basis
    lo,hi=p.min(0),p.max(0)
    use=(abs(det)>1e-11)&(np.maximum.reduce([a,a+b,a+c])[:,:2]>=lo[:2]).all(1)&(np.minimum.reduce([a,a+b,a+c])[:,:2]<=hi[:2]).all(1)
    a,b,c,det=[v[use] for v in (a,b,c,det)]
    d=p[:,None,:]-a
    u=(d[:,:,0]*c[:,1]-d[:,:,1]*c[:,0])/det
    v=(d[:,:,1]*b[:,0]-d[:,:,0]*b[:,1])/det
    return (d[:,:,2]-u*b[:,2]-v*c[:,2])[(u>=0)&(v>=0)&(u+v<=1)].min(initial=1.)
def contacts(p,m):
    for s,l,r in [(-1,323,153),(1,330,181)]:
        line=unit(p[l+1]-p[l])
        out=Y+BANK*s*X
        n=unit(out-line*(line@out))
        leg=(owner>=l)&(owner<=l+1)
        hand=(owner>=r+2)&(owner<r+27)
        tri=mesh['tri']
        yield min(gap(m[hand],m[tri[leg[tri].all(1)]],n),gap(m[leg],m[tri[hand[tri].all(1)]],-n))*1000

def check():
    clip,frames=load_clip('twerk.json')
    assert clip['bones']==names and len(frames)==COUNT
    qs=np.array([frame['rot'] for frame in clip['frames']])
    dots=(qs*np.roll(qs,1,0)).sum(2)
    steps=2*np.degrees(np.arccos(dots.clip(-1,1)))
    err=abs(norm(qs,axis=2)-1).max()
    print('seam, internal, dot, norm error',steps[0].max(),steps[1:].max(),dots.min(),err)
    assert dots.min()>0 and err<1e-10 and steps[0].max()<=steps[1:].max()
    pos=[]; clear=[]; soles=[]; angles=[]
    rest=skin()
    for f in frames:
        p=fk(*f)[0]
        pos.append(p)
        m=skin(*f)
        clear.append(list(contacts(p,m)))
        for i in (325,332):
            mask=(owner>=i)&(owner<=i+3)
            soles.append([a[mask,1].min()*1000 for a in (rest,m)])
        angles.append([np.degrees(np.arccos(unit(p[b]-p[b-1])@unit(p[b+1]-p[b]))) for b in (324,331,154,182)])
    pos=np.array(pos)
    drift=1000*norm(pos[:,[325,332]]-pos[0,[325,332]],axis=2).max(0)
    dist=norm(pos[:,ids]-np.roll(pos[:,ids],1,0),axis=2)*1000
    print('joint mm seam/internal',dist[0].max(),dist[1:].max())
    print('ankle drift mm',drift,'sole error mm',np.max(np.abs(np.diff(soles,axis=1))))
    for label,v in [('sole rest/posed mm',soles),('gap mm',clear),('flex degrees',angles),('head m',pos[:,212])]:
        print(label,np.min(v,0),np.max(v,0))
    assert drift.max()<5 and np.max(np.abs(np.diff(soles,axis=1)))<.25
    assert np.min(clear)>0 and np.max(clear)<30 and np.min(angles)>0

def build():
    frames=[]
    for t in range(COUNT):
        local,offset=pose(t)
        q=np.array(list(local.values()))
        if frames:
            q[(q*prev).sum(1)<0]*=-1
        prev=q
        frames.append(dict(hips=offset.tolist(),rot=q.tolist()))
    with open('twerk.json','w') as file:
        json.dump(dict(fps=FPS,bones=names,frames=frames),file,separators=(',',':'))
    check()
    sheet('twerk.json','sheet.png',count=11,size=210)
    gif('twerk.json','twerk.gif',size=390,step=1)
    # GIF stores centiseconds. Alternate delays to keep the four-second phrase.
    from pathlib import Path
    path=Path('twerk.gif')
    data=bytearray(path.read_bytes())
    cursor=0
    for i in range(COUNT):
        cursor=data.index(b'\x21\xf9\x04',cursor)+4
        data[cursor:cursor+2]=(round((i+1)*100/FPS)-round(i*100/FPS)).to_bytes(2,'little')
    path.write_bytes(data)
    with Image.open(path) as im:
        assert im.n_frames==COUNT
        for i in range(COUNT):
            im.seek(i)
            im.load()

if __name__=='__main__':
    build()
