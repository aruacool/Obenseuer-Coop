from kit import *
import kit
SPACING=.24
ROOT=np.array([-.015,.16,-.045])
PELVIS=-15
SPINE=(-9,-5,1)
NECK=6
HEAD=10
THIGH=(31,35)
SHIN=(-39,-39)
ANKLE=13
BREATH=2.15
SHOULDER=(26,22)
N=240
ROLL=(-55,15,74)
WRIST=(14,-21,-30,14,14)
SIDE_BEND=(-5,-6,-5,-1,12,8)
NECK_COMP=6
HEAD_COMP=4
X,Y,Z=np.eye(3)
LAY=np.full(4,.5)
P,Q,S=fk()
IDS=[INDEX[n] for n in HUMAN.values()]
B=kit._B['bone'][:,0]
T=kit._B['tri']
def unit(v):return v/np.linalg.norm(v)
def mul(a,*args):
 for b in args:a=qmul(a,b)
 return unit(a)
def align(i,f,axis,ref):
 a=unit(P[i+1]-P[i]); b=unit(f)
 q=qfromto(a,b)
 c=unit(np.cross(b,qrot(q,axis))); d=unit(np.cross(b,ref))
 return mul(qfromto(c,d),q)
def pose(t,near=False):
 breath=(1-np.cos(4*np.pi*t/N))/2
 D={}; p={140:ROOT}
 def child(i,j):
    p[j]=p[i]+qrot(D[i],P[j]-P[i])
    return p[j]
 for i,j,a,tilt in zip([140,145,146,147,211,212],[145,146,147,211,212,213],[PELVIS,*SPINE,NECK,HEAD],np.array(SIDE_BEND)+breath*np.array([0,0,0,0,NECK_COMP,HEAD_COMP])):
    D[i]=mul(qaxis(X,tilt-(BREATH*breath if i in (145,146,147) else 0)),qaxis(Y,a),LAY)
    child(i,j)
 for k,(s,l,r) in enumerate([(-1,323,153),(1,330,181)]):
    child(140,l)
    for i,angle,h in [(l,THIGH[k],.071 if k==0 else .169),(l+1,SHIN[k],.051 if k==0 else .116)]:
        f=qrot(qaxis(Y,-angle),-Z)
        dy=(h-p[i][1])/np.linalg.norm(P[i+1]-P[i])
        D[i]=align(i,f*np.sqrt(1-dy*dy)+Y*dy,X,Y)
        child(i,i+1)
    D[l+2]=D[l+5]=mul(qaxis(Y,-SHIN[k]+ANKLE),LAY)
    child(147,r-1)
    D[r-1]=mul(qaxis(Z,-s*SHOULDER[k]),D[147])
    a=child(r-1,r)
    if s<0:
        e=[.194,.019,.22]; w=[.09,.15,.445]; roll=ROLL[0]
    elif near:
        e=[.224,.36,.21]; w=[.359,.433,.40]; roll=ROLL[2]
    else:
        e=[.187,.285,.21]; w=[.267,.118,.307]; roll=ROLL[1]
    f=unit(e-a); g=unit(w-(a+f*np.linalg.norm(P[r+1]-P[r])))
    axis=unit(np.cross(g,f))
    D[r]=align(r,f,X,axis)
    D[r+1]=mul(qaxis(g,roll),align(r+1,g,X,axis))
    D[r+2]=mul(qaxis(Z,WRIST[4]),qaxis(Y,WRIST[0]),qaxis(X,WRIST[1]),D[r+1]) if s>0 and not near else mul(qaxis(Z,WRIST[2]),qaxis(X,WRIST[3]),D[r+1]) if s>0 else D[r+1]
    child(r,r+1);child(r+1,r+2)
 out={}
 for i in IDS:
    j=m=BONES[i]['parent']
    while j>=0 and j not in D:j=BONES[j]['parent']
    out[BONES[i]['name']]=mul(qinv(Q[m]),qinv(D.get(j,[0,0,0,1])),D[i],Q[i])
 return out,ROOT-P[140]
def inspect():
 for near in [False,True]:
    a=pose(0,near);v=skin(*a);p=fk(*a)[0]
    print(v.min(0),v.max(0))
    for i,j in [(140,152),(152,153),(153,154),(154,155),(155,180),(181,182),(182,183),(183,208),(212,323),(323,324),(324,325),(325,330),(330,331),(331,332),(332,337)]:
        if near and i not in (181,182,183):continue
        u=v[(B>=i)&(B<j)]
        print(i,p[i].round(3),u.min(0).round(3),u.max(0).round(3))

COLORS=[[204,92,62],[55,159,145],[216,155,51],[82,117,191]]
VIEWS=[(90,90),(90,0),(-90,0),(180,0),(65,42)]
def scene(n,t):
 bodies=[]
 for j in range(n):
    v=skin(*pose((t+31*j)%N,j<n-1))+X*(j-(n-1)/2)*SPACING
    color=kit._B['color'].astype(float).copy()
    mask=((B[T]>=212)&(B[T]<323)| (B[T]>=155)&(B[T]<180)|(B[T]>=183)&(B[T]<208)).sum(1)<2
    color[mask]=COLORS[3-n+1+j]
    bodies.append((v,T,color))
 return bodies
def view(bodies,yaw,pitch,width=850):
 a,c=np.radians([yaw,pitch])
 f=-np.array([np.sin(a)*np.cos(c),np.sin(c),np.cos(a)*np.cos(c)])
 r=unit(np.cross(Y,f));u=np.cross(f,r)
 mat=np.array([r,-u,f]).T
 bed=box([-.5,-.16,-1],[.5,0,1],[169,191,207])
 pillow=box([-.5,0,.42],[.5,.12,.90],[249,242,222])
 corners=np.vstack([bed[0],pillow[0],*([v for v,t,col in bodies])])@mat
 scale=width/2.36
 height=int(width*({90:.66,0:.33,42:.72}[pitch]))
 if yaw==180:width=int(width*.66)
 offset=np.array([width,height])/2-((corners.min(0)+corners.max(0))[:2]/2 if pitch!=42 else (np.array([.065,.085,0])@mat)[:2])*scale
 im=Image.new('RGB',(width,height),(240,242,245));draw=ImageDraw.Draw(im)
 for group in [[bed],[pillow],bodies]:
    if group is bodies and pitch>0:
        from PIL import ImageFilter
        shadow=Image.new('L',im.size)
        pen=ImageDraw.Draw(shadow)
        for v,t,col in bodies:
            a=v.copy()
            a[:,1]=np.where(a[:,2]>.54,.12,0)
            a[:,0]=np.clip(a[:,0],-.5,.5)
            xy=(a@mat)[:,:2]*scale+offset
            for tri in xy[t].reshape(-1,6).tolist():pen.polygon(tri,85)
        im.paste((33,47,62),(0,0,*im.size),shadow.filter(ImageFilter.GaussianBlur(.038*scale)))
    coords=[];colors=[];depth=[]
    for v,t,col in group:
        xyz=v@mat;tv=v[t]
        normals=np.cross(tv[:,1]-tv[:,0],tv[:,2]-tv[:,0])
        normals/=np.linalg.norm(normals,axis=1)[:,None]+1e-10
        face=normals@f
        keep=face<0 if len(t)>12 else face*np.sum(normals*(tv.mean(1)-v.mean(0)),axis=1)<0
        normals[face>0]*=-1
        light=.51+.48*np.clip(normals@unit(.65*Y-.35*Z-.7*f),0,1)
        coords.append((xyz[:,:2]*scale+offset)[t[keep]].reshape(-1,6))
        colors.append((col*light[:,None])[keep].astype('uint8'))
        depth.append(xyz[:,2][t[keep]].mean(1))
    pts=np.vstack(coords).tolist();rgb=np.vstack(colors).tolist()
    for i in np.argsort(-np.concatenate(depth)):draw.polygon(pts[i],tuple(rgb[i]))
 return im
def sheet_n(n,name,size=1450):
 bodies=scene(n,0)
 ims=[view(bodies,*v,size) for v in VIEWS]
 out=Image.new('RGB',(size,sum(i.height for i in ims)),(240,242,245))
 y=0
 for im in ims:
    out.paste(im,((size-im.width)//2,y));y+=im.height
 out.save(name+'_sheet.png')

def export():
 for n,name in enumerate(['sleep','sleep_near']):
    frames=[]
    for t in range(N):
        rot,hips=pose(t,n)
        frames.append(dict(hips=hips.tolist(),rot=[rot[k].tolist() for k in HUMAN.values()]))
    with open(name+'.json','w') as f:
        json.dump(dict(fps=30,loop=True,bones=list(HUMAN.values()),frames=frames),f,separators=(',',':'))
def previews():
 for n,name in [(1,'sleep'),(2,'two'),(4,'four')]:sheet_n(n,name)
 frames=[]
 for t in range(0,N//2,3):
    im=view(scene(4,t),*VIEWS[-1],1440).resize((900,648),Image.Resampling.LANCZOS)
    if not frames:pal=im.quantize(256)
    frames.append(im.quantize(palette=pal,dither=Image.Dither.NONE))
 frames[0].save('four.gif',save_all=True,append_images=frames[1:]+frames,duration=100,loop=0,optimize=False)
if __name__=='__main__':
 export()
 previews()
