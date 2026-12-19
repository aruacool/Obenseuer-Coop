"""The three /twerk dances (classic turbo, chicken wiggle, lasso), authored with Codex (GPT-6.3 Astra).
Writes twerk_a/b/c.json; pack_emote.py turns each into its .emote. Run next to kit.py, rig.json and body.npz."""
from kit import *
import kit
from pathlib import Path

FPS, COUNT = 30,120
# Peak frames, including the next loop's first peak.
HITS = {'a':[0,9,18,24,30,36,45,54,60,66,72,93,102,108,114,120],
        'b':list(range(0,121,10)),
        'c':[0,9,18,27,36,45,54,60,75,84,93,102,111,120]}
FREEZE, HOLD = 60,0  # a held pose read as the dance hanging in the game
LAPS = 5
TILT,SNAP = 6,68
LOW,BOUNCE,BACK,KICK = .575,.120,-.245,.066
STANCE,TOE,POLE = .295,26,.65
SWAY = dict(a=.045,b=.084,c=.048)
GRIP,BANK,CURL=.157,.64,3
WRIST={-1:.105,1:.113}
LOLL, NOD, LOOK = 21,19,70
FLAP, WING = .74,.32
RADIUS, REACH = .143,.39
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

def pose(t,kind):
    t=t%COUNT
    time=t
    if kind=='c':
        time=t-np.clip(t-FREEZE,0,HOLD)
    hits=HITS[kind]
    j=np.searchsorted(hits,t,side='right')-1
    u=(t-hits[j])/(hits[j+1]-hits[j])
    # Shorter attack than recovery. Keep the surprise pose absolutely still.
    hit=1-ease(u/.56) if u<.56 else ease((u-.56)/.44)
    if kind=='c' and FREEZE<=t<=FREEZE+HOLD: hit=1.
    phase=2*np.pi*time/(COUNT-HOLD if kind=='c' else COUNT)
    flap=surprise=0.
    if kind=='a':
        sway=np.sin(phase*4)
        neck=turn(8,9*np.sin(phase),6*np.cos(phase))
        head=turn(-13+5*np.cos(phase*2),23*np.sin(phase),LOLL*np.cos(phase))
    elif kind=='b':
        sway=np.sin(6*phase)
        flap=np.cos(6*phase)
        bob=np.sin(12*phase-.6)
        neck=turn(26+NOD*bob,6*sway)
        head=turn(4-11*bob,18*sway,-9*sway)
    else:
        sway=np.sin(3*phase)
        surprise=ease(max(0,1-abs(time-FREEZE)/8))
        neck=turn(16+16*surprise,-32*surprise)
        head=turn(-6+31*surprise,-LOOK*surprise+12*np.sin(phase),-18*surprise)
    root=np.array([SWAY[kind]*sway,LOW+BOUNCE*hit,BACK-KICK*hit])
    off=root-P[140]
    D={140:turn(TILT+SNAP*hit,7*sway,8*sway),
       145:turn(51-9*hit,3*sway,3*sway),
       146:turn(51-6*hit,-3*sway,-3*sway),
       147:turn(42-3*hit+5*flap,-6*sway-10*surprise,-5*sway),
       211:neck,212:head}
    shoulder=root.copy()
    for a,b in [(140,145),(145,146),(146,147)]:
        shoulder+=qrot(D[a],P[b]-P[a])
    for s,l,r in [(-1,323,153),(1,330,181)]:
        hip=root+qrot(D[140],P[l]-P[140])
        ankle=np.array([s*STANCE,P[l+2,1],-.045])
        # Center the right boot skin deformation around rest height.
        if kind=="b" and s==1: ankle[1]+=.00005
        k,u,v=solve(l,l+1,l+2,hip,ankle,[s*(POLE+FLAP*flap),0,1])
        side=s*X
        hinge=np.cross(u,v)
        D[l]=align(P[l+1]-P[l],X,u,hinge)
        D[l+1]=align(P[l+2]-P[l+1],X,v,hinge)
        toe=P[l+5]-P[l+2]
        D[l+2]=turn(0,s*TOE-np.degrees(np.arctan2(toe[0],toe[2])))
        D[l+5]=D[l+2]
        D[r-1]=qmul(D[147],turn(0,-s*20,s*5))
        arm=shoulder+qrot(D[147],P[r-1]-P[147])+qrot(D[r-1],P[r]-P[r-1])
        if kind=='c' and s==1:
            angle=LAPS*phase
            D[r-1]=turn(15,24,44)
            arm=shoulder+qrot(D[147],P[r-1]-P[147])+qrot(D[r-1],P[r]-P[r-1])
            radial=X*np.cos(angle)+Z*np.sin(angle)
            wrist=arm+.05*X+REACH*Y+RADIUS*radial
            elbow,f,g=solve(r,r+1,r+2,arm,wrist,X-.35*Z)
            D[r]=align(P[r+1]-P[r],X,f,-np.cross(f,g))
            D[r+1]=align(P[r+2]-P[r+1],X,g,-np.cross(f,g))
            D[r+2]=qmul(qfromto(g,unit(g)+.38*radial),D[r+1])
            continue
        line=unit(u)
        out=Y+BANK*side
        n=unit(out-line*(line@out))
        wrist=k-GRIP*line+WRIST[s]*n
        line=unit(line-.30*s*np.cross(n,line))
        finger=line*np.cos(np.radians(CURL))-n*np.sin(np.radians(CURL))
        D[r+2]=align(P[r+13]-P[r+2],side,finger,n)
        elbow,f,g=solve(r,r+1,r+2,arm,wrist,side+((-.55 if kind=="b" else -.63)-WING*flap)*Z)
        D[r]=align(P[r+1]-P[r],X,f,-np.cross(f,g))
        D[r+1]=align(P[r+2]-P[r+1],side,g,qrot(D[r+2],side))

    rot=[]
    for i in ids:
        parent=BONES[i]['parent']
        while parent>=0 and parent not in D: parent=BONES[parent]['parent']
        delta=qmul(qinv(D.get(parent,[0,0,0,1])),D[i])
        rot.append(unit(qmul(qmul(qinv(Q[BONES[i]['parent']]),delta),Q[i])))
    return dict(zip(names,rot)),off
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


def write(kind):
    frames=[]
    for t in range(COUNT):
        local,offset=pose(t,kind)
        q=np.array(list(local.values()))
        if frames:
            q[(q*prev).sum(1)<0]*=-1
        prev=q
        frames.append(dict(hips=offset.tolist(),rot=q.tolist()))
    path='twerk_'+kind+'.json'
    Path(path).write_text(json.dumps(dict(fps=FPS,loop=True,bones=names,frames=frames),separators=(',',':')))
    return path

def preview(kind):
    stem='twerk_'+kind
    _,frames=load_clip(stem+'.json')
    picks={'a':[0,5,23,36,52,72,84,109],'b':[0,3,5,8,10,13,15,18],
           'c':[0,5,11,16,54,60,80,99]}[kind]
    sheet=Image.new('RGB',(280*len(picks),280*4))
    for row,yaw in enumerate((0,90,180,145)):
        for col,i in enumerate(picks):
            sheet.paste(render(*frames[i],yaw=yaw,size=280,text=f'f{i}   {yaw} deg'),(280*col,280*row))
    sheet.save(stem+'_sheet.png')
    ims=[]
    for f in frames:
        im=Image.new('RGB',(800,400))
        for i,w in enumerate((145,90)):
            im.paste(render(*f,yaw=w,size=400),(400*i,0))
        ims.append(im)
    delays=(10*np.diff(np.rint(np.arange(COUNT+1)*100/FPS))).astype(int).tolist()
    ims[0].save(stem+'.gif',save_all=True,append_images=ims[1:],duration=delays,loop=0,optimize=False)
    with Image.open(stem+'.gif') as im:
        total=0
        for i in range(im.n_frames):
            im.seek(i)
            im.load()
            total+=im.info['duration']
        print(stem,im.n_frames,total)
        assert total==4000 and im.info['loop']==0

def pierces(a,b):
    # Moller-Trumbore, three edges of each candidate triangle.
    u,v,w=b.transpose(1,0,2)
    e,h=v-u,w-u
    for j in range(3):
        d=a[:,(j+1)%3]-a[:,j]
        t=a[:,j]-u
        p=np.cross(d,h)
        q=np.cross(t,e)
        dot=lambda x,y:np.einsum('ij,ij->i',x,y)
        det=dot(e,p)
        inv=np.divide(1.,det,out=np.zeros_like(det),where=abs(det)>1e-13)
        x,y,z=dot(t,p)*inv,dot(d,q)*inv,dot(h,q)*inv
        if np.any((x>=0)&(y>=0)&(x+y<=1)&(z>0)&(z<1)): return True
    return False

tri=mesh['tri']
def faces(mask):return tri[mask[tri].all(1)]
arms=faces(((owner>=153)&(owner<=178))|((owner>=181)&(owner<=206)))
body=faces((owner<152)|(owner>=208))
def collision(m):
    return any(intersects(m[part],m[body]) for part in (arms[owner[arms[:,0]]<180],arms[owner[arms[:,0]]>=180]))
def intersects(a,b):
    def trim(a,b):
        return a[((a.max(1)>=b.min((0,1)))&(a.min(1)<=b.max((0,1)))).all(1)]
    b=trim(b,a)
    if not len(b):return False
    a=trim(a,b)
    lo,hi=b.min(1),b.max(1)
    for chunk in np.array_split(a,1+len(a)//160):
        l,r=chunk.min(1),chunk.max(1)
        overlap=lambda j:(r[:,None,j]>=lo[:,j])&(l[:,None,j]<=hi[:,j])
        i,j=np.where(overlap(0)&overlap(1)&overlap(2))
        if len(i) and (pierces(chunk[i],b[j]) or pierces(b[j],chunk[i])):return True
    return False

def check(kind):
    c,fs=load_clip('twerk_'+kind+'.json')
    assert c['bones']==names and len(fs)==COUNT and c['fps']==FPS and c['loop']
    if kind=='c':assert all(f==c['frames'][FREEZE] for f in c['frames'][FREEZE:FREEZE+HOLD+1])
    q=np.array([f['rot'] for f in c['frames']])
    dots=(q*np.roll(q,1,0)).sum(2)
    assert dots.min()>0 and abs(norm(q,axis=2)-1).max()<1e-10
    steps=2*np.degrees(np.arccos(dots.clip(-1,1)))
    pos=[]; gaps=[]; soles=[]; bends=[]; pitch=[]; collisions=[]
    rest=skin()
    for t,f in enumerate(fs):
        p,r,_=fk(*f)
        pos.append(p)
        d=qmat(qmul(r[140],qinv(Q[140])))
        pitch.append(np.degrees(np.arctan2(d[2,1]*d[0,0]-d[0,1]*d[2,0],
                                            d[2,2]*d[0,0]-d[0,2]*d[2,0])))
        m=skin(*f)
        if collision(m): collisions.append(t)
        gaps.append(list(contacts(p,m))[:1 if kind=='c' else 2])
        for i in (325,332):
            mask=(owner>=i)&(owner<=i+3)
            soles.append([a[mask,1].min()*1000 for a in (rest,m)])
        bends.append([np.degrees(np.arccos(unit(p[b]-p[b-1])@unit(p[b+1]-p[b]))) for b in (324,331,154,182)])
    pos=np.array(pos)
    drift=1000*norm(pos[:,[325,332]]-pos[0,[325,332]],axis=2).max(0)
    dist=norm(pos[:,ids]-np.roll(pos[:,ids],1,0),axis=2)*1000
    sole=np.max(np.abs(np.diff(soles,axis=1)))
    print(kind,'crossings',collisions,'ankle mm',drift,'sole error',sole)
    for a in (steps,dist):print('seam, internal',a[0].max(),a[1:].max())
    for label,v in [('sole',soles),('gaps',gaps),('flex',bends),('pitch',pitch),('height',pos[:,140,1]),('knee width',pos[:,331,0]-pos[:,324,0])]:
        print(label,np.min(v,0),np.max(v,0))
    assert drift.max()<5 and sole<.25 and not collisions
    assert np.min(gaps)>0 and np.max(gaps)<30 and np.min(bends)>0
    assert all(a[0].max()<=a[1:].max()+1e-6 for a in (steps,dist))

if __name__=='__main__':
    for kind in 'abc':
        write(kind)
        check(kind)
        preview(kind)
