"""Sitting, holding and playing the guitar, and a tool swing, authored with Codex (GPT-6.3 Astra). Writes the four json clips;
pack_emote.py turns each into its .emote file."""
from kit import *
import kit
from example_animate_twerk import align, solve, unit, turn, X,Y,Z, ease
SEAT_HEIGHT=.46
ROOT_HEIGHT=.518
SIT=180
HOLD=90
PLAY=120
BEAT=15
LOOK=18
SHIFT=2.2
BREATH=1.15
STRUM=.069
NOD=3
POLE=.64
ANGLE=66
CENTER=np.array([-.035,1.221,.124])
CHORDS=[.379,.456,.417,.379]
WIND=9
HIT=14
END=28
# torso yaw, lean, upper and lower arm elevation from down, tool pitch, arm spread, aim
KEYS={
0:[0,0,3,35,24,6,0],
4:[10,-2,31,96,88,23,13],
9:[32,-6,86,183,164,33,16],
10:[24,-3,94,186,165,31,13],
11:[10,2,96,170,157,27,6],
12:[-6,7,87,148,134,19,-4],
13:[-15,10,68,118,98,10,-12],
14:[-19,12,43,61,18,4,-17],
15:[-21,14,31,46,0,1,-20],
16:[-21,14,28,42,-4,0,-21],
20:[-12,8,24,49,10,4,-12],
25:[-2,1,5,39,24,6,-2],
28:[0,0,3,35,24,6,0]}
P,Q,S=fk()
UP=[145,146,147,211,212,152,180,153,181,154,182,155,183]
ALL=[INDEX[n] for n in HUMAN.values()]
G=turn(y=19,z=ANGLE)
GP=qrot(qinv(Q[147]),CENTER-P[147])
GR=unit(qmul(qinv(Q[147]),G))
chair=box([-.24,SEAT_HEIGHT-.06,-.22],[.24,SEAT_HEIGHT,.2],[110,78,62])
def local(D,ids):
 out={}
 for i in ids:
    k=BONES[i]['parent']
    j=k
    while j>=0 and j not in D:j=BONES[j]['parent']
    d=qmul(qinv(D.get(j,[0,0,0,1])),D[i])
    out[BONES[i]['name']]=unit(qmul(qmul(qinv(Q[k]),d),Q[i]))
 return out
def curve(t,keys):
 a,b=next((a,b) for a,b in zip(keys,list(keys)[1:]) if a<=t<=b)
 return np.array(keys[a])+(np.array(keys[b])-keys[a])*ease((t-a)/(b-a))
def pose(name,t):
 sit=name=='sit'
 swing=name=='swing'
 play=name in ('guitar_play','sit_guitar')
 root=np.array([0,ROOT_HEIGHT,0]) if sit else P[140]
 sn=lambda x:np.sin(2*np.pi*x)
 D={140:turn()}
 if sit:
    w=SHIFT*sn(t/SIT)
    b=BREATH*sn(2*t/SIT)
    look=LOOK*np.sin(np.pi*np.clip((t-40)/93,0,1))**4
    D.update({145:turn(4+b,0,w*.5),146:turn(6+b,0,w),147:turn(3+b,0,w*.65),211:turn(2,look*.4),212:turn(4-b,look,-w*.4)})
 elif swing:
    yaw,bend,u,v,h,spread,aim=curve(t,KEYS)
    D.update({145:turn(.42*bend,.4*yaw),146:turn(.72*bend,.73*yaw),147:turn(bend,yaw,-yaw*.18),211:turn(.6*bend,.56*yaw),212:turn(.4*bend,.15*yaw)})
 else:
    phase=t/PLAY if play else t/HOLD+.25
    b=BREATH*sn(phase)
    beat=sn((t-2)/BEAT) if play else 0
    D.update({145:turn(.4*b),146:turn(.7*b),147:turn(b+.32*beat,-2+sn(phase),.65*sn(phase)),211:turn(4+beat,-4),212:turn(9+NOD*beat+b,-9+4*sn(phase),-3)})
    stroke=STRUM*curve(t%60,{0:1,7:-1,15:.87,22:-.83,30:.92,37:-.52,45:.68,52:-.92,60:1}) if play else .038
    chord=curve(t,{0:CHORDS[0],24:CHORDS[0],31:CHORDS[1],55:CHORDS[1],62:CHORDS[2],87:CHORDS[2],94:CHORDS[3],120:CHORDS[3]}) if play else CHORDS[2]
 chest=root.copy()
 for i,j in [(140,145),(145,146),(146,147)]:chest+=qrot(D[i],P[j]-P[i])
 for s,l,r in [(-1,323,153),(1,330,181)]:
    side=s*X
    if swing:
        D[r-1]=qmul(D[147],turn(0,-s*abs(yaw)*.43,s*max(yaw,0)*.34))
        if s==1:
            A=turn(0,aim)
            f=qrot(A, qrot(turn(-u),-Y)+np.tan(np.radians(spread))*X)
            g=qrot(A, qrot(turn(-v),-Y)-.12*X)
            hand=qmul(A,qmul(turn(-h),turn(z=180)))
            D[r+2]=qmul(hand,qinv(Q[r+2]))
            D[r]=align(P[r+1]-P[r],X,f,X)
            D[r+1]=align(P[r+2]-P[r+1],X,g,qrot(A,X))
        else:
            lift=curve(t,{0:0,9:32,11:29,15:3,20:0,28:0})
            D[r]=turn(-1.35*lift,yaw*.45,-abs(yaw)*.62)
            D[r+1]=D[r+2]=turn(-2.2*lift-8,yaw*.38,-abs(yaw)*.48)
        continue
    D[r-1]=qmul(D[147],turn(0,-s*(12 if sit else (16 if s<0 else 30)+beat*1.6),0 if sit else s*beat+(17 if s>0 else 0)))
    arm=chest+qrot(D[147],P[r-1]-P[147])+qrot(D[r-1],P[r]-P[r-1])
    if sit:
        hip=root+P[l]-P[140]
        k,u,v=solve(l,l+1,l+2,hip,np.array([s*.166,P[l+2,1],.435+.025*s]),[s*.23,0,1])
        for i,m in [(l,u),(l+1,v)]:D[i]=align(P[i+1]-P[i],X,m,np.cross(u,v))
        D[l+2]=D[l+5]=turn(0,s*12-np.degrees(np.arctan2(*(P[l+5]-P[l+2])[[0,2]])))
        line=unit(u)
        n=unit(Y+.34*side-line*(line@(Y+.34*side)))
        wrist=k-(.157+.012*s)*line+.103*n
        D[r+2]=align(P[r+13]-P[r+2],side,line-.36*side-.16*n,n)
        pole=side-.8*Z
    else:
        R=qmul(D[147],G)
        origin=chest+qrot(D[147],CENTER-P[147])
        if s<0:
            palm=[-.038,chord,.079]
            hand=align(Y,-X,[1,.22,.265],-Z)
            pole=-Y-.48*X-.3*Z
        else:
            palm=[stroke,.008+.22*stroke,.126+.004*abs(stroke/STRUM)]
            hand=align(Y,X,[-.72+stroke*4,1,-.14],-Z)
            pole=X+POLE*Y-.16*Z
        W=qmul(R,hand)
        D[r+2]=qmul(W,qinv(Q[r+2]))
        wrist=origin+qrot(R,palm)-qrot(W,PALM['hand.L' if s<0 else 'hand.R'])
    elbow,f,g=solve(r,r+1,r+2,arm,wrist,pole)
    D[r]=align(P[r+1]-P[r],X,f,-np.cross(f,g))
    D[r+1]=align(P[r+2]-P[r+1],side,g,qrot(D[r+2],side))
 return local(D,ALL if sit else UP),root-P[140]
def guitar(a,b):
 p,q,_=fk(a,b)
 return p[147]+qrot(q[147],GP),qmul(q[147],GR)
def show(name,t,size=460,yaws=(0,90,180,-40)):
 a,b=pose(name,t)
 if name=='sit_guitar':
    d,b=pose('sit',t)
    a={**d,**a}
 props=([chair] if name.startswith('sit') else [])+(tool_prop(a,b) if name=='swing' else [] if name=='sit' else [guitar_prop(*guitar(a,b))])
 im=Image.new('RGB',(len(yaws)*size,size))
 for i,y in enumerate(yaws):im.paste(render(a,b,y,size,props=props,text=f'{name}  {t}   {y}'),(i*size,0))
 return im


mesh=kit._B
owner=mesh['bone'][np.arange(len(mesh['bone'])),mesh['weight'].argmax(1)]
body=(owner<153)|(owner>=208)
head=(owner>=212)&(owner<323)
gv=GUITAR['v']
ys=np.unique(gv[(gv[:,1]<.33)&(gv[:,2]<.003),1])
width=np.array([abs(gv[(gv[:,1]==y)&(gv[:,2]<.003),0]).max() for y in ys])
def depth(v,mask):
 x,y,z=v[mask].T
 return np.maximum(0,np.minimum.reduce([np.interp(y,ys,width,left=0,right=0)-abs(x),z,.085-z])).max()
def combo(t):
 a,b=pose('sit',t)
 return {**a,**pose('guitar_play',t)[0]},b










clips={'sit':SIT,'guitar_hold':HOLD,'guitar_play':PLAY,'swing':END+1}
def export(name):
 names=[BONES[i]['name'] for i in (ALL if name=='sit' else UP)]
 frames=[]
 c=dict(fps=30,loop=name!='swing',bones=names,frames=frames)
 if name.startswith('guitar'):c['guitar']=dict(bone='spine.003',pos=GP.tolist(),rot=GR.tolist())
 if name=='swing':c.update(windup_end=WIND,hit=HIT)
 for t in range(clips[name]):
    a,b=pose(name,t)
    rot=np.array([a[k] for k in names])
    if t:rot[(rot*prev).sum(1)<0]*=-1
    frames.append(dict(hips=b.tolist(),rot=rot.tolist()))
    prev=rot
 with open(name+'.json','w') as file: json.dump(c,file,separators=(',',':'))
def preview(name):
 count=clips[name]
 picks=[0,4,9,12,13,14,16,22,28] if name=='swing' else [0,7,26,32,52,63,84,97] if name=='guitar_play' else [int(i*count/6) for i in range(6)]
 out=Image.new('RGB',(320*len(picks),1280))
 for j,t in enumerate(picks):
    im=show(name,t,320)
    for k in range(4):out.paste(im.crop((k*320,0,k*320+320,320)),(320*j,320*k))
 out.save(name+'_sheet.png')
 step=1 if name in ['swing','guitar_play'] else 2
 frames=[show(name,t,360,(15,90)) for t in range(0,count,step)]
 ms=[10*(round((i+1)*step*100/30)-round(i*step*100/30)) for i in range(len(frames))]
 if name=='swing':ms[-1]+=650
 frames[0].save(name+'.gif',save_all=True,append_images=frames[1:],duration=ms,loop=0)
def check(name):
 c,fr=load_clip(name+'.json')
 rots=np.array([f['rot'] for f in c['frames']])
 dots=(rots*np.roll(rots,1,axis=0)).sum(2)
 angles=np.degrees(2*np.arccos(dots.clip(-1,1)))
 print(name,'norm error',abs(np.linalg.norm(rots,axis=2)-1).max(),'dot',dots[int(not c['loop']):].min(),'seam/internal deg',angles[0].max(),angles[1:].max())
 values=[]
 for t,(a,b) in enumerate(fr):
    p,q,s=fk(a,b)
    v=skin(a,b)
    if name=='sit':
        values.append([*p[[325,332]].flatten(),*[v[(owner>=i)&(owner<=i+4),1].min() for i in (325,332)],v[(v[:,2]<.20)&(v[:,1]>.3),1].min(),v[np.isin(owner,[324,331]),2].min()-.2])
    elif name=='swing':
        o=p[183]+qrot(q[183],PALM['hand.R']*s[183])
        R=qmat(q[183])
        pts=(v[head]-o)@R
        def gap(lo,hi):
            return np.linalg.norm(pts-pts.clip(lo,hi),axis=1).min()
        values.append([*(o+R@[0,.035,.32]),min(gap([-.012,-.016,-.08],[.012,.016,.36]),gap([-.014,-.04,.28],[.014,.11,.36]))])
    else:
        o,r=guitar(a,b)
        L,H=[(p[i]+qrot(q[i],PALM[BONES[i]['name']]*s[i])-o)@qmat(r) for i in [155,183]]
        m=(v-o)@qmat(r)
        d,e=fr_sit[t]
        vs=(skin({**d,**a},e)-(o+e))@qmat(r)
        values.append([np.hypot(L[0],L[2]-.07),H[2]-.085,depth(m,body),depth(vs,body),depth(vs,owner>=323),depth(m,owner==181),depth(m,(owner>=183)&(owner<208)),L[1]])
 vals=np.array(values)
 print('min/max',vals.min(0),vals.max(0))
 if name=='sit':print('drift',np.linalg.norm((vals[:,:6]-vals[0,:6]).reshape(-1,3),axis=1).max())
 if name=='swing':
    speed=np.linalg.norm(np.diff(vals[:,:3],axis=0),axis=1)*30
    print(vals[[WIND,HIT,END]],speed.max(),speed.argmax()+1)
if __name__=='__main__':
 kit._B=dict(kit._B)
 if len(sys.argv)==1 or 'data' in sys.argv:
    for n in clips:export(n)
    fr_sit=load_clip('sit.json')[1]
    for n in clips:check(n)
 if len(sys.argv)==1 or 'images' in sys.argv:
    show('sit_guitar',7,600).save('sit_guitar.png')
    for n in clips:preview(n)

