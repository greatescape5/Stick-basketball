"""Makes every piece of clothing in the game from the pictures in Pictures/.

    python build_clothes.py            all 21 pieces, about 15 seconds each
    python build_clothes.py "T-shirt"  only the ones named

Needs bpy 5 (pip install bpy), numpy, scipy and Pillow, and the two .blend files of the base bodies. Each picture shows the regular man
from the front, the side and the back, drawn over our own model, so a pixel is a known place on the body. For each piece this

  1. models it on the regular man, from the outline in the pictures and the cuts listed in SP (metres),
  2. refits it to all four builds of both bodies by moving it the way the skin under it moves, and pushes it clear of the skin,
  3. paints its texture: folds and stitching from the pictures (red), and where the trim colour goes (green),
  4. moves it through poses.npz, 38 poses from real games, and lets its bones follow the skin more closely wherever skin came through,
  5. works out which parts of the body are safely hidden, and how loosely each part hangs,
  6. writes Assets/Resources/Clothes/<name>.bytes and <name>_Map.png.

Assets/Scripts/Sim/Garment.cs reads the .bytes file, so change export() and that class together.
Blender axes here: x is the wearer's left, -y is forward, z is up.
"""
import sys,os,json,bpy
import numpy as np
from PIL import Image
from scipy import ndimage as nd
HERE=os.path.dirname(os.path.abspath(__file__));ROOT=os.path.dirname(os.path.dirname(HERE));D=os.path.join(HERE,'Pictures');OUT=os.path.join(ROOT,'Assets','Resources','Clothes');BODIES=os.path.join(ROOT,'Assets','Art','Characters','Base')
# ---------------------------------------------------------------- the bodies
def readbody(k):
    bpy.ops.wm.open_mainfile(filepath=os.path.join(BODIES,f'DH_Body_{k}.blend'))
    o=bpy.data.objects[f'DH_Body_{k}_LOD0'];m=o.data
    kb=m.shape_keys.key_blocks;co={n:np.array([v.co for v in kb[n].data]) for n in('Basis','Build_Slim','Build_Buff','Build_Stocky')}
    names=[g.name for g in o.vertex_groups];w=np.zeros((len(m.vertices),len(names)))
    for v in m.vertices:
        for q in v.groups:w[v.index,q.group]=q.weight
    m.calc_loop_triangles();t=np.array([x.vertices for x in m.loop_triangles]);tl=np.array([x.loops for x in m.loop_triangles]);mat=np.array([x.material_index for x in m.loop_triangles])
    uv=np.array([l.uv for l in m.uv_layers[0].data]);bones={b.name:np.array(b.head_local) for b in bpy.data.objects['DH_Rig'].data.bones}
    bpy.ops.import_scene.fbx(filepath=os.path.join(BODIES,'Resources',f'DH_Extras_{k}.fbx'));sv,st,n=[],[],0
    for x in('ShoeL','ShoeR'):
        q=next(a for a in bpy.data.objects if a.name.startswith(x));q.data.calc_loop_triangles();sv.append(np.array([q.matrix_world@v.co for v in q.data.vertices]));st.append(np.array([a.vertices for a in q.data.loop_triangles])+n);n+=len(sv[-1])
    return dict(shoe=np.concatenate(sv),shoet=np.concatenate(st),names=names,w=w,t=t,tl=tl,mat=mat,uv=uv,bn=list(bones),bp=np.array(list(bones.values())),**co)
# ---------------------------------------------------------------- the pictures
def load(n):return np.asarray(Image.open(f'{D}/{n}.png').convert('L'),float)/255
N=load('Socks/No-show socks')
def mask(n):
    g=load(n);r=N[:g.shape[0],:g.shape[1]]
    if g.shape!=N.shape:
        r=np.pad(r,((0,0),(0,0)));g=np.pad(g,((0,N.shape[0]-g.shape[0]),(0,N.shape[1]-g.shape[1])),mode='edge');r=N
    bg=np.median(g[:,:40]);body0=nd.binary_fill_holes(np.abs(N-np.median(N[:,:40]))>.06)
    fig=nd.binary_opening(np.abs(g-nd.gaussian_filter(np.full_like(g,bg),1))>.035,iterations=1)
    skin=(g>.38)&(g<.60)&body0&(np.abs(g-N)<.09)
    m=((np.abs(g-N)>.07)&(body0|(np.abs(g-bg)>.03)))
    m=nd.binary_closing(nd.binary_opening(m,iterations=2),iterations=4);m=nd.binary_fill_holes(m)
    l,k=nd.label(m);s=nd.sum(m,l,range(1,k+1));m=np.isin(l,1+np.nonzero(s>900)[0]);return g,m
S=406.;FX,BX,Z0=310,1551,826;SY=764-7+.426*S
def cloth(g):return (g>.60)|(g<.405)
def measure(n):
    g,m=mask(n);bg=np.median(g[:,:40]);c=cloth(g)&m;c=nd.binary_closing(c,iterations=2)
    fig=nd.binary_closing(np.abs(g-bg)>.03,iterations=2);fig=nd.binary_fill_holes(fig);o={}
    return dict(g=g,m=m,fig=fig,bg=bg),o
from scipy.spatial import cKDTree
from scipy.ndimage import gaussian_filter,gaussian_filter1d as g1,map_coordinates
from mathutils import Vector,Quaternion
from mathutils.bvhtree import BVHTree
Hm=1.98
class Body:
    def __init__(s,k):
        d={a:np.asarray(q) for a,q in readbody(k).items()};s.k=k;s.co={n:d[n] for n in('Basis','Build_Slim','Build_Buff','Build_Stocky')};s.w=d['w'];s.names=[str(x).split(':')[-1] for x in d['names']]
        s.t=d['t'][d['mat']==0];s.tl=d['tl'][d['mat']==0];s.uv=d['uv'];s.shoe=(d['shoe'],d['shoet']);s.bone={str(n).split(':')[-1]:p for n,p in zip(d['bn'],d['bp'])}
        c=lambda f:s.w[:,[i for i,n in enumerate(s.names) if f(n)]].sum(1)
        s.arm=c(lambda n:n.endswith(('Arm','ForeArm')) or 'Hand' in n);s.fore=c(lambda n:n.endswith('ForeArm') or 'Hand' in n);s.head=c(lambda n:n in('Neck','Head','Jaw') or 'Eye' in n);s.leg=c(lambda n:n.endswith(('UpLeg','Leg')) or 'Foot' in n or 'Toe' in n)
        s.skin=np.zeros(len(s.w),bool);s.skin[s.t.ravel()]=True
    def tree(s,b='Basis',f=None):
        t=s.t if f is None else s.t[f];return BVHTree.FromPolygons(s.co[b].tolist(),t.tolist())
M,F=Body('M'),Body('F')
def last_hit(tr,o,d,far=1.0):
    "outermost surface along a ray, from outside in"
    p=Vector(o)+Vector(d)*far;h=tr.ray_cast(p,-Vector(d),far);return far-h[3] if h[0] is not None else np.nan
def nanfill(R,s):
    m=np.isfinite(R);a=np.where(m,R,0)
    f=lambda x:gaussian_filter(x,s,mode=('nearest','wrap'))
    for k in range(6):
        b,w=f(a*m),f(m*1.);q=~np.isfinite(R)&(w>1e-3);R=np.where(q,b/np.maximum(w,1e-9),R);m=np.isfinite(R);a=np.where(m,R,0)
        if m.all():break
    return np.where(np.isfinite(R),R,np.nanmean(R))
def sup(W,A,B,th,n):
    "radius of an oval: half width W, front A, back B. th 0 is front, pi/2 is left (+x)"
    c,s=np.abs(np.cos(th)),np.abs(np.sin(th));d=np.where(np.cos(th)>0,A,B);return ((c/d)**n+(s/W)**n)**(-1/n)
def grid(r,c,wrap):
    q=[]
    for i in range(r-1):
        for j in range(c if wrap else c-1):
            k=(j+1)%c;q.append((i*c+j,i*c+k,(i+1)*c+k,(i+1)*c+j))
    return q
class Mesh:
    def __init__(s):s.v=np.zeros((0,3));s.uv=np.zeros((0,2));s.t=np.zeros((0,3),int);s.zone=np.zeros((0,4));s.part=np.zeros(0,int);s.f=np.zeros(0)
    def add(s,v,uv,t,zone,part,f=None):
        t=np.asarray(t)
        if t.shape[1]==4:t=np.concatenate([t[:,[0,1,2]],t[:,[0,2,3]]])
        if part!=5:
            # outward facing triangles: away from the middle of the body, arm or leg
            q=v[t];nn=np.cross(q[:,1]-q[:,0],q[:,2]-q[:,0]);ce=q.mean(1);ax=np.zeros_like(ce);ok=np.ones(len(ce),bool)
            b=M.bone;
            if part==0:ax[:]=(0,-.02,0);ax[:,2]=np.minimum(ce[:,2],1.4)
            elif part in(1,2):
                sg=1 if part==1 else -1;A,E=b['LeftArm']*[sg,1,1],b['LeftForeArm']*[sg,1,1];k=((ce-A)@(E-A))/((E-A)@(E-A));ax=A+k[:,None]*(E-A)
            else:ax[:,0]=np.sign(ce[:,0])*.15;ax[:,1]=-.01;ax[:,2]=ce[:,2];ok=np.abs(ce[:,0])>.1
            if (np.einsum('ij,ij->i',nn,ce-ax)*ok).sum()<0:t=t[:,::-1]
        s.t=np.concatenate([s.t,t+len(s.v)]);s.v=np.concatenate([s.v,v]);s.uv=np.concatenate([s.uv,uv]);s.zone=np.concatenate([s.zone,zone]);s.part=np.concatenate([s.part,np.full(len(v),part)]);s.f=np.concatenate([s.f,np.ones(len(v)) if f is None else f])
    def clip(s):
        "cut along f=0, sliding cut points onto the line"
        A=np.concatenate([s.v,s.uv,s.zone,s.part[:,None]],1);f=s.f.copy();new=[];tri=[];memo={};n=len(A)
        # Pull points that are close to the line onto it, which avoids sliver triangles.
        def cut(a,b):
            k=(min(a,b),max(a,b))
            if k not in memo:
                t=f[a]/(f[a]-f[b]);memo[k]=n+len(new);new.append(A[a]+(A[b]-A[a])*t)
            return memo[k]
        for t in s.t:
            i=[q for q in t if f[q]>0]
            if len(i)==3:tri.append(t);continue
            if not i:continue
            p=[]
            for a,b in zip(t,np.roll(t,-1)):
                if f[a]>0:p.append(a)
                if (f[a]>0)!=(f[b]>0):p.append(cut(a,b))
            tri+= [(p[0],p[j],p[j+1]) for j in range(1,len(p)-1)]
        A=np.concatenate([A,np.array(new).reshape(-1,A.shape[1])]);tri=np.array(tri);u,inv=np.unique(tri,return_inverse=True);A=A[u];s.t=inv.reshape(-1,3);s.v,s.uv,s.zone,s.part=A[:,:3],A[:,3:5],A[:,5:9],A[:,9].round().astype(int);s.f=np.ones(len(A));s.isnew=u>=n
def weld(v,t,eps=1.5e-5):
    from scipy.sparse import coo_matrix;from scipy.sparse.csgraph import connected_components as cc
    p=cKDTree(v).query_pairs(eps,output_type='ndarray');n=len(v);_,l=cc(coo_matrix((np.ones(len(p)),(p[:,0],p[:,1])),shape=(n,n)),directed=False);_,i,inv=np.unique(l,return_index=True,return_inverse=True);return i,inv.ravel()
def normals(v,t):
    "smooth normals, shared across texture seams"
    _,inv=weld(v,t);n=np.cross(v[t[:,1]]-v[t[:,0]],v[t[:,2]]-v[t[:,0]]);o=np.zeros((inv.max()+1,3))
    for k in range(3):np.add.at(o,inv[t[:,k]],n)
    o=o/np.maximum(np.linalg.norm(o,axis=1),1e-12)[:,None];return o[inv]
def lap(v,t,steps,lam=.5,mask=None,hold=True):
    i,inv=weld(v,t);x=v[i].copy();T=inv[t];e=np.unique(np.sort(np.concatenate([T[:,[0,1]],T[:,[1,2]],T[:,[2,0]]]),1),axis=0);e=e[e[:,0]!=e[:,1]]
    n=len(x);d=np.bincount(e.ravel(),minlength=n)
    c=np.concatenate([T[:,[0,1]],T[:,[1,2]],T[:,[2,0]]]);_,cnt=np.unique(np.sort(c,1),axis=0,return_counts=True);ue=np.unique(np.sort(c,1),axis=0);rim=np.zeros(n,bool);rim[ue[cnt==1].ravel()]=True
    m=np.ones(n) if mask is None else mask[i]
    if hold:m=m*~rim
    for _ in range(steps):
        s=np.zeros_like(x);np.add.at(s,e[:,0],x[e[:,1]]);np.add.at(s,e[:,1],x[e[:,0]]);x+=(s/np.maximum(d,1)[:,None]-x)*(lam*m)[:,None]
    return x[inv],rim[inv]
def runs(n,side='f'):
    o,_=measure_(n);return o
cache={}
def measure_(n):
    if n not in cache:
        O,o=measure(n)
        if 'Tops' in n:O['m']=nd.binary_fill_holes(nd.binary_closing(np.pad(O['m'],30),nd.generate_binary_structure(2,1),iterations=14)[30:-30,30:-30]);O['m'][:, :]=O['m']&~((O['g']>.38)&(O['g']<.6)&nd.binary_erosion(np.abs(N-np.median(N[:,:40]))>.06)&(np.abs(O['g']-N)<.05)&~nd.binary_erosion(O['m'],iterations=12))
        cache[n]=(O,o)
    return cache[n]
def smoothq(z,a,s):
    "median then blur over height, skipping gaps"
    a=np.array(a,float);ok=np.isfinite(a);a=np.interp(z,z[ok],a[ok]);a=nd.median_filter(a,5,mode='nearest');return g1(a,s,mode='nearest')
def half(row,cx,d,gapok=0):
    x=cx
    while 0<x<len(row)-1 and row[x]:x+=d
    return abs(x-cx)/S
# ---------------------------------------------------------------- tops
def top(name,sp):
    O,m=measure_(name);g,fig,c=O['g'],O['fig']|O['m'],cloth(O['g'])
    hem=sp['hem'];yc=-.02;z0=1.40;N=96
    zs=np.linspace(hem,z0,int((z0-hem)/.0155));th=np.linspace(-np.pi,np.pi,N+1);phi=np.radians(np.linspace(0,84,34)[1:])
    # outline from the picture
    Z=np.arange(max(hem+.012,.9),1.44,.01);W=[];B=[];FR=[]
    for z in Z:
        r=int(Z0-z*S)
        W.append(np.median([half(fig[r],cx,d) for cx in(FX,BX) for d in(-1,1)]) if z>hem+.01 else np.nan)
        s_=fig[r,700:1100];q=np.nonzero(s_)[0]+700;B.append((q.max()-SY)/S)
        li=nd.binary_opening(c[r,700:1100]&s_,iterations=3);q=np.nonzero(li)[0]+700;FR.append((SY-q.min())/S if len(q) and not 1.10<z<1.5 else np.nan)
    W=[q if q>.12 else np.nan for q in W];FR=[q if q>.085 else np.nan for q in FR];B=[q if q>.085 else np.nan for q in B]
    W=np.minimum(W,.26);W,B,FR=(smoothq(Z,a,1.5) for a in(W,B,FR));
    if sp.get('tight'):pass
    lo_=Z<hem+.04
    for q in(W,B,FR):q[lo_]=q[~lo_][0]
    if not sp.get('tight'):
        W,B,FR=(np.maximum.accumulate(q[::-1])[::-1] for q in(W,B,FR))
        W,B,FR=(g1(q,2.5,mode='nearest') for q in(W,B,FR))
    W,B,FR=W,B-yc,FR+yc
    arm=M.arm[M.t].mean(1);ce=M.co['Basis'][M.t].mean(1)
    f=(M.fore[M.t].mean(1)<.2)&(M.head[M.t].mean(1)<.6)&~((arm>.35)&((ce[:,2]<1.5)|(np.abs(ce[:,0])>.24)));tr=M.tree(f=f)
    R0=np.full((len(zs)+len(phi),N+1),np.nan);dirs=np.zeros(R0.shape+(3,));org=np.zeros(R0.shape+(3,))
    for i in range(R0.shape[0]):
        cp,spn=(1,0) if i<len(zs) else (np.cos(phi[i-len(zs)]),np.sin(phi[i-len(zs)]));z=zs[i] if i<len(zs) else z0
        for j,a in enumerate(th):
            d=(np.sin(a)*cp,-np.cos(a)*cp,spn);dirs[i,j]=d;org[i,j]=(0,yc,z);h=last_hit(tr,(0,yc,z),d,.6);R0[i,j]=h if h<.5 else np.nan
    R0=nanfill(R0[:,:-1],1.5);R0=np.concatenate([R0,R0[:,:1]],1)
    ease=sp.get('ease',.009);Rb=R0+.006;R=Rb+ease-.006
    for i,z in enumerate(zs):
        # cloth bridges hollows such as the spine
        if not sp.get('tight'):
            p=np.stack([np.sin(th[:-1]),-np.cos(th[:-1])],1)*R[i,:-1,None]
            from scipy.spatial import ConvexHull
            h=ConvexHull(p);eq=h.equations;u=np.stack([np.sin(th),-np.cos(th)],1);den=u@eq[:,:2].T;R[i]=np.min(np.where(den>1e-6,-eq[:,2]/np.maximum(den,1e-6),9),1)
        w,a_,b_=(np.interp(z,Z,q) for q in(W,FR,B));e=sup(w,a_,b_,th,sp.get('n',2.5));k=1 if not sp.get('tight') else .0
        up=np.clip((z0+.02-z)/.12,0,1)
        R[i]=np.maximum(R[i],e*k*up+R[i]*(1-k*up))
    # the extra room fades out toward the shoulders
    ex=(R-R0)[len(zs)-4:len(zs)].mean(0);
    for q in range(len(phi)):
        fd=max(0,1-np.degrees(phi[q])/48)**1.5;R[len(zs)+q]=np.maximum(R[len(zs)+q],R0[len(zs)+q]+ease+(ex-ease)*fd)
    fo=sp.get('folds',0)
    if fo:
        low=np.clip((1.25-zs)/(1.25-hem),0,1)[:,None]**1.3;t_=th[None];zz=(zs[:,None]-hem)
        R[:len(zs)]+=fo*low*(np.sin(9*t_+1.3+3*zz)*.6+np.sin(14*t_+.4-4*zz)*.4)
    q=gaussian_filter(R[:,:-1],(3,1.5),mode=('nearest','wrap'));k=np.exp(-((np.arange(len(R))-len(zs))/4.)**2)[:,None];R[:,:-1]=R[:,:-1]*(1-k)+q*k;R[:,-1]=R[:,0]
    R=np.maximum(gaussian_filter(R[:,:-1],(1.1,1.1),mode=('nearest','wrap')),Rb[:,:-1]);R=np.concatenate([R,R[:,:1]],1)
    v=org+dirs*R[...,None];P=v.reshape(-1,3);z=P[:,2];x=np.abs(P[:,0])
    rows=R.shape[0];u=np.broadcast_to((th/(2*np.pi)+.5)[None],R.shape);sl=sp.get('sleeve');v0=.36 if sl else 0
    # even texture spacing by length along the back of the shirt
    ln=np.concatenate([[0],np.cumsum(np.linalg.norm(np.diff(v[:,N//4],axis=0),axis=1))]);vv=np.broadcast_to((v0+.004+(ln/ln[-1])*(1-v0-.008))[:,None],R.shape)
    # neckline and armholes, front and back
    nf,nb=np.array(sp['neckf']),np.array(sp['neckb']);af,ab=np.array(sp['armf']),np.array(sp['armb'])
    ridge=np.interp(x,[0,.1,.2],[-.005,-.0,.01]);bl=np.clip((P[:,1]-ridge)/.05+.5,0,1)
    nk=np.interp(x,*nf.T)*(1-bl)+np.interp(x,*nb.T)*bl;am=np.interp(z,*af.T)*(1-bl)+np.interp(z,*ab.T)*bl
    fn=(nk-z)*.8;fn[x>nf[-1,0]+.03]=1;fa=am-x;fl=np.minimum(fn,fa)
    me=Mesh();zn=np.zeros((len(P),4));zn[:,0]=np.clip((sp.get('loose_from',1.36)-z)/(sp.get('loose_from',1.36)-hem),0,1)**1.4
    me.add(P,np.stack([u.ravel()*.996+.002,vv.ravel()],1),np.array(grid(rows,N+1,False)),zn,0,fl)
    me.clip()
    if sl:
        for s in(1,-1):sleeve(me,sp,s)
        k=np.clip(1.3-seam(me)/.035,0,1)
        for c in me.cap:k=np.maximum(k,np.clip(1.7-np.linalg.norm(me.v-c,axis=1)/.035,0,1))
        me.v=lap(me.v,me.t,40,mask=k)[0]
    return me
def seam(me):
    "how far every point is from where the sleeves are sewn on, along the cloth"
    from scipy.sparse import coo_matrix;from scipy.sparse.csgraph import dijkstra
    i,inv=weld(me.v,me.t);T=inv[me.t];V=me.v[i];n=len(i);e=np.unique(np.sort(np.concatenate([T[:,[0,1]],T[:,[1,2]],T[:,[2,0]]]),1),axis=0);h=np.zeros((n,2),bool);h[inv,np.minimum(me.part,1)]=True
    return dijkstra(coo_matrix((np.maximum(np.linalg.norm(V[e[:,0]]-V[e[:,1]],axis=1),1e-5),(e[:,0],e[:,1])),(n,n)).tocsr(),False,np.nonzero(h.all(1))[0],min_only=True)[inv]
def hole(me,s):
    "the points around one armhole, in order, starting underneath"
    i,inv=weld(me.v,me.t);T=inv[me.t];c=np.concatenate([T[:,[0,1]],T[:,[1,2]],T[:,[2,0]]]);e,n=np.unique(np.sort(c,1),axis=0,return_counts=True);V=me.v[i];e=e[(n==1)&(e[:,0]!=e[:,1])];e=e[((V[e][:,:,0]*s>.13)&(V[e][:,:,2]>1.3)).all(1)];nb={}
    for a,b in e:nb.setdefault(a,[]).append(b);nb.setdefault(b,[]).append(a)
    assert all(len(x)==2 for x in nb.values()),'armhole is not one loop'
    loops=[];todo=set(nb)
    while todo:
        o=[min(todo,key=lambda q:V[q,2])];o.append(nb[o[0]][0])
        while o[-1]!=o[0]:a,b=nb[o[-1]];o.append(b if a==o[-2] else a)
        loops.append(o);todo-=set(o)
    loops.sort(key=len)
    me.cap=getattr(me,'cap',[])
    for o in loops[:-1]:   # small ones next to it are closed
        me.cap.append(V[o].mean(0))
        q=i[np.array(o[:-1])];t=np.array([(q[0],q[k+1],q[k]) for k in range(1,len(q)-1)]);d=np.array(o[:2]);f=(T==d[0])&(np.roll(T,-1,1)==d[1]);me.t=np.concatenate([me.t,t if f.any() else t[:,::-1]])
    # its points are spread evenly, so the sleeve that starts from them has no slivers
    o=np.array(loops[-1]);H=V[o];l=np.r_[0,np.cumsum(np.linalg.norm(np.diff(H,axis=0),axis=1))];t=np.linspace(0,l[-1],len(l));G=np.stack([np.interp(t,l,H[:,k]) for k in range(3)],1)
    H=G.copy();H[:-1]=nd.gaussian_filter1d(G[:-1],1.5,axis=0,mode='wrap');H[-1]=H[0];W=V.copy();W[o]=H;me.v=W[inv];return H
def sleeve(me,sp,s):
    sl=sp['sleeve'];b=M.bone;A,E,Hn=(b['Left'+n] for n in('Arm','ForeArm','Hand'));K=40
    L=np.linalg.norm(E-A);ss=np.linspace(-.075,sl['len'],22);f=(M.arm[M.t].mean(1)>.25)&(M.co['Basis'][M.t][:,:,0].mean(1)>0);tr=M.tree(f=f)
    dv=(E-A)/L;dw=(Hn-E)/np.linalg.norm(Hn-E);V=np.zeros((len(ss),K+1,3));RR=np.zeros((len(ss),K+1));fr=[]
    for i,q in enumerate(ss):
        k=np.clip((q-L+.05)/.1,0,1);d=dv*(1-k)+dw*k;d/=np.linalg.norm(d);o=A+dv*min(q,L)+dw*max(q-L,0)
        sd=np.cross(d,[0,1,0]);sd/=np.linalg.norm(sd);up=-sd if sd[2]<0 else sd;fw=np.cross(up,d);fw=fw if fw[1]<0 else -fw;fr.append((o,up,fw))
        for j in range(K):
            a=2*np.pi*j/K;r=last_hit(tr,o,up*np.cos(a)+fw*np.sin(a),.3);RR[i,j]=r if r<.14 else np.nan
    RR[:,:-1]=nanfill(RR[:,:-1],1.3);RR[:,:-1]=np.minimum(RR[:,:-1],.115);RR[:,-1]=RR[:,0];t=np.clip((ss)/sl['len'],0,1)
    for i in range(len(ss)):
        o,up,fw=fr[i];a=2*np.pi*np.arange(K+1)/K;want=RR[i].mean()*(1-t[i])+sl['r']*t[i];e0=sp['ease']+.0008;r=np.maximum(RR[i]+.009+(e0-.009)*(1-t[i])**2,want*t[i]**.7+(RR[i]+.009)*(1-t[i]**.7))
        # hangs below the arm more than above it
        r=np.maximum(RR[i]+.007,r+.35*(r-RR[i]-.009)*-np.cos(a)*1.0);RR[i]=r;
    RR[:,:-1]=gaussian_filter(RR[:,:-1],(1,1.2),mode=('nearest','wrap'));RR[:,-1]=RR[:,0]
    for i in range(len(ss)):
        o,up,fw=fr[i];a=2*np.pi*np.arange(K+1)/K;V[i]=o+(up*np.cos(a)[:,None]+fw*np.sin(a)[:,None])*RR[i][:,None]
    # starts exactly on the edge of the armhole, so shirt and sleeve are one piece of cloth
    H=hole(me,s)*[s,1,1];o,up,fw=fr[0];q=H-A;s0=np.minimum(q@dv,sl['len']-.05);a0=np.unwrap(np.arctan2(q@fw,q@up));n=len(H);a1=a0[0]+np.linspace(0,1,n)*(a0[-1]-a0[0]);a1+=(a0-a1).mean();a0[:-1]=a1[:-1]+nd.gaussian_filter1d((a0-a1)[:-1],3,mode='wrap');a0[-1]=a0[0]+np.sign(a0[-1]-a0[0])*2*np.pi;s0[:-1]=nd.gaussian_filter1d(s0[:-1],3,mode='wrap');s0[-1]=s0[0];g=np.linspace(0,1,20)[:,None];S_=s0+(sl['len']-s0)*g;ix=(S_-ss[0])/(ss[1]-ss[0]);a=a0*(1-g)+a1*g
    k=np.clip((S_-L+.05)/.1,0,1)[...,None];d=dv*(1-k)+dw*k;d/=np.linalg.norm(d,axis=-1,keepdims=True);Up=np.cross(d,[0,1,0]);Up/=np.linalg.norm(Up,axis=-1,keepdims=True);Up=np.where(Up[...,2:]<0,-Up,Up);Fw=np.cross(Up,d);Fw=np.where(Fw[...,1:2]<0,Fw,-Fw)
    r=nd.map_coordinates(np.tile(RR[:,:-1],(1,3)),[np.clip(ix,0,len(ss)-1),(a/(2*np.pi)%1+1)*K],order=1,mode='nearest')[...,None]
    P=A+dv*np.minimum(S_,L)[...,None]+dw*np.maximum(S_-L,0)[...,None]+(Up*np.cos(a)[...,None]+Fw*np.sin(a)[...,None])*r;f=np.clip(1-(S_-s0)/.07,0,1)[...,None];P=P+(H-P[0])*f*f*(3-2*f);P[0]=H;P=P.reshape(-1,3)
    l=np.r_[0,np.cumsum(np.linalg.norm(np.diff(H,axis=0),axis=1))];u=np.tile(l/l[-1],20)*.49+.004+(0 if s>0 else .5);tt=np.clip(S_/sl['len'],0,1).ravel();Sv=S_-np.maximum(s0+.012-min([x[0] for x in sp.get('stripes',[])]+[9])*(ss[-1]-ss[0])-ss[0],0)*(1-g)**1.5;vv=np.clip(1-(Sv.ravel()-ss[0])/(ss[-1]-ss[0]),0,1)*.34+.004   # under the arm, where the sleeve is short, stripes bend toward the cuff just enough to fit
    zn=np.zeros((len(P),4));zn[:,1 if s>0 else 2]=(tt*np.clip((S_-s0)/.07,0,1).ravel())**1.3   # nothing at the seam, so that the shirt and the sleeve swing as one there
    me.add(P*[s,1,1],np.stack([u,vv],1),np.array(grid(20,n,False)),zn,1 if s>0 else 2)
# ---------------------------------------------------------------- bottoms
def girth(K,z,b='Basis'):
    "the outline of the hips at one height, as cloth pulled tight around them: no dip at the back"
    from scipy.spatial import ConvexHull
    c=K.co[b];q=c[K.skin&(K.arm<.1)&(np.abs(c[:,2]-z)<.03)][:,:2];q=np.concatenate([q,q*[-1,1]]);return q[ConvexHull(q).vertices]
def reach(h,o,d):
    "how far the outline is from a point inside it, in the directions d"
    a=h;e=np.roll(h,-1,0)-h;R=np.full(len(d),0.)
    for i,(x,y) in enumerate(d):
        dt=x*e[:,1]-y*e[:,0];w=a-o;ok=np.abs(dt)>1e-12;t=np.full(len(a),-1.);u=t.copy();t[ok]=(w[ok,0]*e[ok,1]-w[ok,1]*e[ok,0])/dt[ok];u[ok]=(w[ok,0]*y-w[ok,1]*x)/dt[ok];g=(t>0)&(u>=-1e-6)&(u<=1+1e-6);R[i]=t[g].max() if g.any() else 0
    return R
def bottom(name,sp):
    O,m=measure_(name);g,fig,ms=O['g'],O['fig'],O['m'];hem,wa,zc=sp['hem'],sp['waist'],sp['crotch'];yc=-.0;no,ni=36,16
    Z=np.arange(max(hem,.05),wa,.01);xo,xi,fr,bk=[],[],[],[]
    base=nd.binary_fill_holes(np.abs(N-np.median(N[:,:40]))>.06)
    for z in Z:
        r=int(Z0-z*S);a,b=[],[]
        for cx in(FX,BX):
            for d in(-1,1):
                row=fig[r];x=cx+d*(4)
                if z<zc+.02:
                    st=x
                    while abs(x-cx)<120 and not row[x]:x+=d
                    b.append(abs(x-cx)/S)
                    if abs(x-cx)>=120:continue
                while row[x] and abs(x-cx)<180:x+=d
                a.append(abs(x-cx)/S)
        xo.append(max(a) if a else np.nan);xi.append(np.median(b) if b else 0)
        q=nd.binary_opening(fig[r,700:1100],iterations=12);q=np.nonzero(q)[0]+700
        if z>1.05 and len(q):  # the hand hangs in front of the waist
            q2=np.nonzero(nd.binary_opening(ms[r,700:1100],iterations=12))[0]+700;q=q2 if len(q2) else q
        fv=(SY-q.min())/S if len(q) else np.nan
        if sp.get('string',9)-.05<z<wa-.05:fv=np.nan  # the drawstring hangs in front of the cloth in the side picture
        fr.append(fv);bk.append((q.max()-SY)/S if len(q) else np.nan)
    sm=sp.get('smooth',1.6);xo,xi,fr,bk=(smoothq(Z,a,sm) for a in(xo,xi,fr,bk))
    fz=sp.get('foot',0)
    if fz:
        for a in(xo,xi,fr,bk):a[Z<fz]=np.interp(fz,Z,a)
    nz=int((wa-hem)/.0165);zs=np.linspace(hem,wa,nz);ic=int(np.argmin(np.abs(zs-zc)));zs[ic]=zc
    C=np.zeros((nz,no+ni+1,3));
    def rs(p,n):
        d=np.concatenate([[0],np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))]);s_=np.linspace(0,d[-1],n);return np.stack([np.interp(s_,d,p[:,k]) for k in(0,1)],1)
    tr=M.tree(f=M.arm[M.t].mean(1)<.3)
    for i,z in enumerate(zs):
        W,I,A,B=(np.interp(z,Z,a) for a in(xo,xi,fr,bk));I=max(I,np.interp(z,*zip(*sp.get('gap',[(0,0)]))));W+=np.interp(z,*zip(*sp.get('wide',[(0,0)])));y=(B-A)/2;dep=(A+B)/2+sp.get('deep',0);n=sp.get('n',2.5)
        # the whole seat: half an oval from centre front round the side to centre back
        t=np.linspace(0,np.pi,181);r=sup(max(W,.05),dep,dep,t,n);D=np.stack([np.sin(t)*r,y-np.cos(t)*r],1)
        if z>=zc-.13:
            rb=np.array([last_hit(tr,(0,y,z),(np.sin(q),-np.cos(q),0),.5) for q in t[::6]]);rb=np.interp(t,t[::6],np.where(np.isfinite(rb)&(rb<.3),rb,0))
            if z>zc:
                r=np.maximum(r,g1(rb,3)+sp.get('ease',.01));k=np.clip((z-.74)/.25,0,1);k=k*k*(3-2*k)*sp.get('snug',0);
                if k>0:hr=reach(girth(M,z),np.array([0,y]),np.stack([np.sin(t),-np.cos(t)],1));r=np.where(hr>0,r*(1-k)+(g1(hr,2)+.012)*k,r)
            if z>zc:D=np.stack([np.sin(t)*r,y-np.cos(t)*r],1);D[[0,-1],0]=0
        oD=rs(D,no+1);iD=np.stack([np.zeros(ni+1),np.linspace(D[-1,1],D[0,1],ni+1)],1)
        if z<zc:
            k=np.clip((zc-z)/sp.get('split',.12),0,1);k=k*k*(3-2*k);cx=(W+I)/2;hw=(W-I)/2;a0=np.radians(-52)
            t=np.linspace(a0,np.pi-a0,181);leg=2 if sp.get('snug') else 2.3;r=sup(hw,dep,dep,t,leg);G=np.stack([cx+np.sin(t)*r,y-np.cos(t)*r],1);t2=np.linspace(np.pi-a0,2*np.pi+a0,91);r2=sup(hw,dep,dep,t2,leg);G2=np.stack([cx+np.sin(t2)*r2,y-np.cos(t2)*r2],1)
            oD=oD*(1-k)+rs(G,no+1)*k;iD=iD*(1-k)+rs(G2,ni+1)*k
        C[i,:no+1,:2]=oD;C[i,no:,:2]=iD;C[i,:,2]=z
    if sp.get('snug'):   # no step where the close hips turn into the loose legs
        for _ in range(8):q=C[:,:no+1,:2].copy();h=np.clip((C[1:-1,0,2]-zc-.005)/.03,0,1)[:,None,None]*.5;C[1:-1,:no+1,:2]=q[1:-1]*(1-h)+(q[:-2]+q[2:])/2*h
        m=C[:,0,2]>=zc-1e-6;C[m,0,0]=0;C[m,no,0]=0   # the middle seam stays shut
    fo=sp.get('folds',0)
    if fo:
        for i in range(ic):
            q=(1-i/ic)**1.2;c=C[i,:,:2].mean(0);d=C[i,:,:2]-c;a=np.arctan2(d[:,1],d[:,0]);C[i,:,:2]=c+d*(1+fo*q*(np.sin(5*a+zs[i]*9)+.6*np.sin(8*a-zs[i]*14+1))[:,None])
    st=sp.get('stack',0)
    if st:  # heavy cloth piling up on the shoes
        for i in range(ic):
            q=np.clip(1-(zs[i]-hem)/.24,0,1);c=C[i,:,:2].mean(0);a=np.linspace(0,2*np.pi,no+ni+1);C[i,:,:2]=c+(C[i,:,:2]-c)*(1+st*q*np.sin(zs[i]*95+1.2*np.sin(a*1+.5)))[:,None]
    me=Mesh()
    for s in(1,-1):
        nc=no+ni+1;P=C.reshape(-1,3).copy();u=np.concatenate([np.linspace(0,.70,no+1),np.linspace(.70,1,ni+1)[1:]])*.49+.005;u=u if s>0 else u+.5
        vv=np.repeat((zs-hem)/(wa-hem),nc)*.992+.004;q=[a for a in grid(nz,nc,False) if not(a[0]//nc>=ic and a[0]%nc>=no)]
        h=np.clip((zc+.06-P[:,2])/(zc+.06-hem),0,1);zn=np.zeros((len(P),4));kn=M.bone['LeftLeg'][2]
        up=np.clip((zc+.1-P[:,2])/(zc+.1-max(hem,kn)),0,1)**1.3*(1 if hem>kn-.2 else np.clip((P[:,2]-kn+.18)/.2,0,1));lo=0 if hem>kn-.2 else np.clip((kn-P[:,2])/(kn-hem),0,1)**1.2
        if s>0:zn[:,0]=up;zn[:,2]=lo
        else:zn[:,1]=up;zn[:,3]=lo;P[:,0]*=-1
        zn*=np.clip(np.abs(P[:,0])/.06,0,1)[:,None]  # both legs move as one where they meet
        f=np.ones(len(P))
        if 'notch' in sp:
            y0,hw_,dp=sp['notch'];f=np.where(np.tile(np.arange(nc),nz)<no,np.minimum((P[:,2]-hem)-dp*(1-np.abs(P[:,1]-y0)/hw_),.05),.05);f=np.where((np.abs(P[:,1]-y0)>hw_*.999)|(np.tile(np.arange(nc),nz)<4),np.maximum(f,1e-4),f)
            f=np.where(np.abs(P[:,0])<.12,.05,f)
        me.add(P,np.stack([np.tile(u,nz),vv],1),np.array(q),zn,3 if s>0 else 4,f)
    me.clip();return me
# ---------------------------------------------------------------- socks
def sock(name,sp):
    b=M;h=sp['top'];c=b.co['Basis'];near=(c[:,2]<h+.07)&b.skin;me=Mesh();t=b.t[near[b.t].all(1)];u,inv=np.unique(t,return_inverse=True);t=inv.reshape(-1,3);P=c[u];nn=normals(P,t)
    P2,_=lap(P,t,14,.5,mask=np.clip((.11-P[:,2])/.03,0,1));nn=normals(P2,t);tr=b.tree()
    # a sock bridges the gaps between toes
    V=P2+nn*.004
    for k in range(3):
        for i in range(len(V)):
            a,n,_,d=tr.find_nearest(Vector(V[i]))
            if a is not None and (Vector(V[i])-a).dot(n)<.0028:V[i]=np.array(a+n*.0032)
        V,_=lap(V,t,2,.4)
    fn=normals(V,t);side=np.sign(V[t].mean(1)[:,0]);out_=fn[t].mean(1)[:,0]*side>0;vs=[];us=[];ts=[];fs=[];k=0
    for i,(sd,o) in enumerate(((1,1),(1,0),(-1,1),(-1,0))):
        q=t[(side==sd)&(out_==bool(o))];u,inv=np.unique(q,return_inverse=True);p=V[u];ts.append(inv.reshape(-1,3)+k);vs.append(p);us.append(np.stack([(i+.05+.9*(p[:,1]+.25)/.42)/4,.01+p[:,2]/(h+.04)*.97],1));k+=len(p)
    v=np.concatenate(vs);rim=h+sp.get('dip',0)*np.clip((v[:,1]+.02)/.1,-1,1);me.add(v,np.concatenate(us),np.concatenate(ts),np.zeros((len(v),4)),5,rim-v[:,2]);me.clip();return me
# ---------------------------------------------------------------- fitting to the other bodies
def refit(me,near=.045):
    "displacements and weights for both sexes and every build. near: how far around a point the body is averaged"
    c=M.co['Basis'];ok=M.skin&(M.head<.9);idx=np.nonzero(ok)[0];tree=cKDTree(c[idx]);o={}
    i0,inv=weld(me.v,me.t);V=me.v[i0];pt=me.part[i0];n=len(V)
    nor=normals(me.v,me.t)[i0];bt={p:None for p in np.unique(pt)}
    d,nn=tree.query(V,k=700);nn=idx[nn]
    nr_=np.where(pt==5,.3,1)[:,None]*near*.5*(1+2.2*np.where(pt==0,np.clip((1.16-V[:,2])/.14,0,1),0))[:,None];W=np.exp(-((d-d[:,:1])/nr_)**2/2)
    side=np.sign(c[nn][:,:,0]);ar=M.arm[nn];
    hand=M.w[:,[i for i,q in enumerate(M.names) if 'Hand' in q]].sum(1)[nn]
    W*=1-hand*.999
    sl=(pt==1)|(pt==2);rt=np.clip(me.zone[i0][:,1:3].max(1)*10,0,1)[:,None];W*=np.where(sl[:,None],(ar+.02)*rt+(1-rt),1);
    tor=(pt==0);W*=np.where(tor[:,None]&(V[:,2:]<1.42),np.maximum(1-ar,1e-4),1)
    lg=(pt>=3);W*=np.where(lg[:,None],np.maximum(1-ar,1e-4),1)
    # legs listen to their own side
    me_s=np.sign(np.where(pt==3,1,np.where(pt==4,-1,0)));low=V[:,2]<.9
    cr=np.clip(1-np.abs(V[:,0])/.05,0,1)[:,None];W*=np.where((lg&low)[:,None]&(side*me_s[:,None]<0),1e-4+cr,1);W/=W.sum(1,keepdims=True)
    for K in(M,F):
        sw=np.einsum('ij,ijk->ik',W,K.w[nn])
        # a shirt hangs from the hips, so its hem follows the legs only part of the way
        lw=[i for i,q in enumerate(K.names) if q.endswith('UpLeg')];hp=K.names.index('Hips');k=np.where(pt==0,np.clip((1.2-V[:,2])/.15,0,1)*.22,0);sw[:,hp]+=(sw[:,lw].sum(1))*k;sw[:,lw]*=(1-k)[:,None]
        fw=[i for i,q in enumerate(K.names) if 'Foot' in q or 'Toe' in q]
        if (pt<5).all():
            for sd in('Left','Right'):
                l=K.names.index(sd+'Leg');q=[i for i in fw if K.names[i].startswith(sd)];sw[:,l]+=sw[:,q].sum(1)*.75;sw[:,q]*=.25
        o[K.k+'_w']=sw[inv]
        for b in K.co:
            dv=K.co[b]-c;D=np.einsum('ij,ijk->ik',W,dv[nn]);o[K.k+b]=V+D
    def relax(D,steps):
        x=np.zeros((len(me.v),3));x=D[inv];return lap_scalar(x,me.v,me.t,steps)[i0]
    for K in(M,F):
        for b in K.co:
            k=K.k+b;v=V+relax(o[k]-V,6)
            o[k]=pushout(K,b,v,pt,me.t,inv,gap=.0032 if (pt==5).all() else .007)[inv]
            if (pt==1).any():o[k]=me.v+evenseam(me,o[k]-me.v,3)
        o[K.k+'_w']=lap_scalar(o[K.k+'_w'],me.v,me.t,8)
        if (pt==1).any():o[K.k+'_w']=evenseam(me,o[K.k+'_w'],5)
        w=o[K.k+'_w'];th=np.sort(w,1)[:,-4][:,None];w=np.where(w>=th,w,0);o[K.k+'_w']=w/w.sum(1,keepdims=True)
    return o
def lap_scalar(x,v,t,steps,lam=.5):
    i,inv=weld(v,t);T=inv[t];e=np.unique(np.sort(np.concatenate([T[:,[0,1]],T[:,[1,2]],T[:,[2,0]]]),1),axis=0);e=e[e[:,0]!=e[:,1]];x=x[i].copy();d=np.maximum(np.bincount(e.ravel(),minlength=len(i)),1)[:,None]
    for _ in range(steps):
        s=np.zeros_like(x);np.add.at(s,e[:,0],x[e[:,1]]);np.add.at(s,e[:,1],x[e[:,0]]);x+=(s/d-x)*lam
    return x[inv]
def pushout(K,b,v,pt,t,inv,gap=None,rounds=4):
    "nothing of the body may show through: tests the body's own points against the cloth as well as the cloth's points against the body"
    sock=(pt==5).all();gap=gap or (.0028 if sock else .007);hand=K.w[:,[i for i,q in enumerate(K.names) if 'Hand' in q]].sum(1)
    leg=(pt>=3).all();f=(K.arm[K.t].mean(1)<.3) if leg else (hand[K.t].mean(1)<.3)&(K.fore[K.t].mean(1)<(.9 if (pt==1).any() else .3))
    tr=K.tree(b,f);T=inv[t];c=K.co[b];v=v.copy();bv=np.unique(K.t[f])
    tl=cKDTree(c[bv]);bn=normals(c,K.t)
    for r in range(rounds):
        mv=np.zeros_like(v);ct=np.zeros(len(v))
        for i in range(len(v)):
            a,n,_,d=tr.find_nearest(Vector(v[i]),.12)
            if a is None:continue
            s=(Vector(v[i])-a).dot(n)
            if s<gap:v[i]=np.array(a+n*gap)
        ct_=BVHTree.FromPolygons(v.tolist(),T.tolist())
        # body points poking through the middle of a cloth triangle
        cand=bv[cKDTree(v).query(c[bv])[0]<.035];dst=np.zeros(len(v))
        for q in cand:
            p=Vector(c[q]);n=Vector(bn[q]);h=ct_.ray_cast(p+n*.001,-n,.02)
            if h[0] is None:continue
            # is there cloth just outside already?
            if ct_.ray_cast(p,n,.05)[0] is not None:continue
            for j in T[h[2]]:dst[j]=max(dst[j],h[3]+.004)
        if not dst.any():break
        vn=vnorm(v,T);v+=vn*np.minimum(dst,.012)[:,None]
    return v
def vnorm(v,T):
    n=np.cross(v[T[:,1]]-v[T[:,0]],v[T[:,2]]-v[T[:,0]]);o=np.zeros_like(v)
    for k in range(3):np.add.at(o,T[:,k],n)
    return o/np.maximum(np.linalg.norm(o,axis=1),1e-12)[:,None]
# ---------------------------------------------------------------- texture from the pictures
def raster(me,size,attrs):
    o=[np.zeros((size,size,a.shape[1])) for a in attrs];cov=np.zeros((size,size),bool)
    for t in me.t:
        u=me.uv[t]*size-.5;lo=np.maximum(np.floor(u.min(0)).astype(int),0);hi=np.minimum(np.ceil(u.max(0)).astype(int)+1,size)
        X,Y=np.meshgrid(np.arange(lo[0],hi[0]),np.arange(lo[1],hi[1]));d=np.array([u[1]-u[0],u[2]-u[0]]);dt=d[0,0]*d[1,1]-d[0,1]*d[1,0]
        if abs(dt)<1e-9:continue
        x,y=X-u[0,0],Y-u[0,1];a=(x*d[1,1]-y*d[1,0])/dt;b=(y*d[0,0]-x*d[0,1])/dt;q=(a>=-.02)&(b>=-.02)&(a+b<=1.02)
        if not q.any():continue
        w=np.stack([1-a-b,a,b],-1)[q];cov[Y[q],X[q]]=True
        for k,at in enumerate(attrs):o[k][Y[q],X[q]]=w@at[t]
    return o,cov
def rims(me):
    "points along the open edges, and where they belong: 0 neck, 1 armhole, 2 hem or cuff, 3 waist"
    i,inv=weld(me.v,me.t);T=inv[me.t];c=np.concatenate([T[:,[0,1]],T[:,[1,2]],T[:,[2,0]]]);own=np.concatenate([me.t[:,0]]*3);e,ix,n=np.unique(np.sort(c,1),axis=0,return_index=True,return_counts=True)
    e=e[n==1];p=me.part[own[ix[n==1]]];V=me.v[i];return V[e[:,0]],V[e[:,1]],p
def colfill(f,ok):
    "gaps in a column take the value just below them, or above when there is none"
    f=f.copy();h=f.shape[0]
    for x in np.nonzero(ok.any(0))[0]:
        r=np.nonzero(ok[:,x])[0];i=np.searchsorted(r,np.arange(h));below=r[np.minimum(i,len(r)-1)];f[:,x]=np.where(ok[:,x],f[:,x],f[below,x])
    return f
def bake(name,me,sp,size=1024):
    if (me.part==5).all():return sockpaint(me,sp,512)
    O,_=measure_(name);g,ms=O['g'],O['m'];n=normals(me.v,me.t);(pos,nr,pt),cov=raster(me,size,[me.v,n,me.part[:,None].astype(float)])
    P,Nn=pos[cov],nr[cov];pt=pt[cov][:,0].round();Nn/=np.linalg.norm(Nn,axis=1)[:,None]+1e-9;row=Z0-P[:,2]*S
    dk=nd.binary_dilation(ms&(g<sp.get('clean',.66)),iterations=3) if sp.get('clean',1) else np.zeros_like(ms);E=nd.binary_erosion(ms,iterations=3)&~dk;l,k=nd.label(E);sz=nd.sum(E,l,range(1,k+1));E=np.isin(l,1+np.nonzero(sz>400)[0])
    ix=nd.distance_transform_edt(~E,return_distances=False,return_indices=True);f=g[tuple(ix)]
    sv=np.zeros_like(E);sv[(0 if not sp.get('sleeve') else int(Z0-(1.36 if sp['sleeve']['len']<.2 else 1.2)*S)):,700:1100]=E[(0 if not sp.get('sleeve') else int(Z0-(1.36 if sp['sleeve']['len']<.2 else 1.2)*S)):,700:1100];fs=g.copy();fs=colfill(fs,sv);okc=sv.any(0);ix=nd.distance_transform_edt(~okc,return_distances=False,return_indices=True)[0];fs=fs[:,ix]
    dist=nd.distance_transform_edt(~E)
    sleeve_=(pt==1)|(pt==2);num=np.zeros(len(P));den=np.zeros(len(P));p=sp.get('side',1.)
    for x,w,k in((FX+P[:,0]*S,-Nn[:,1],0),(BX-P[:,0]*S,Nn[:,1],1),(SY+P[:,1]*S,np.abs(Nn[:,0]),2)):
        v=nd.map_coordinates(fs if k==2 else f,[row,x],order=1,mode='nearest');far=nd.map_coordinates(dist,[row,x],order=1,mode='nearest')
        w=np.clip(w,0,1)**(16 if sp.get('auto') else 6)
        if k==2:w=w*p*np.where(sleeve_,0,1)*np.exp(-np.minimum(far,60)/40.)
        else:w=w*np.exp(-np.minimum(far,40)/6.)
        num+=v*(w+1e-6);den+=w+1e-6
    lum=num/den;hi=sp.get('white',.90)
    shade=lum/hi;trim=np.zeros(len(P));
    if sp.get('auto'):
        lo,up=sp['auto'];trim=np.clip((up-lum)/(up-lo),0,1)*np.clip((np.abs(P[:,0])-.03)/.015,0,1);shade=np.where(trim>0,(1-trim)*shade+trim*np.clip(.92+(lum-.33)*.8,.7,1.05),shade)
    hem=sp.get('hem',-1)
    def ramp(d):return np.clip(d/.0025+.5,0,1)
    for y0,y1,z0,z1 in sp.get('panels',[]):
        k=ramp(np.minimum(np.minimum(P[:,1]-y0,y1-P[:,1]),np.minimum(P[:,2]-z0,z1-P[:,2])))*(np.abs(P[:,0])>.1)*(~sleeve_)
        if (pt>=3).any():k=k*(np.sign(P[:,0])*Nn[:,0]>-.0)
        trim=np.maximum(trim,k);shade=shade*(1-k)+k*np.clip(shade,.9,1)
    X_,Y_,Z_=np.abs(P[:,0]),P[:,1],P[:,2];outw=np.clip(np.sign(P[:,0])*Nn[:,0]*6+.5,0,1)
    for z0,z1 in sp.get('rings',[]):
        k=ramp(np.minimum(Z_-z0,z1-Z_));trim=np.maximum(trim,k);shade=shade*(1-k)+k*(.9+.05*np.cos(np.arctan2(Y_,X_-np.where(Z_<.6,.2,0))*(60 if z0>.6 else 30)))
    for f_ in sp.get('darker',[]):
        k=f_(X_,Y_,Z_,outw);shade=shade*(1-k*.17)
    for f_,wd in sp.get('lines',[]):
        k=np.clip((wd/2-np.abs(f_(X_,Y_,Z_)))/.0025+.5,0,1)*(outw if sp.get('outer') else 1);trim=np.maximum(trim,k);shade=shade*(1-k)+.95*k
    # drawstrings, numbers and the like are copied from the picture: view, x0, x1, z0, z1, darkest to lightest
    for vw,x0,x1,z0,z1,lo,up in sp.get('copy',[]):
        x=(FX+P[:,0]*S) if vw=='f' else (BX-P[:,0]*S);v=nd.map_coordinates(nd.gaussian_filter(g,.6),[row,x],order=1,mode='nearest');k=(P[:,0]>x0)&(P[:,0]<x1)&(P[:,2]>z0)&(P[:,2]<z1)&((Nn[:,1]<-.25) if vw=='f' else (Nn[:,1]>.05))&~sleeve_
        k=k*np.clip((up-v)/(up-lo),0,1);trim=np.maximum(trim,k);shade=shade*(1-k)+k*np.clip(.9+(v-lo)*.8,.7,1)
    for t0,t1 in sp.get('stripes',[]):
        v=me_v=None
        uv=raster(me,size,[me.uv])[0][0][cov];tt=1-(uv[:,1]-.004)/.34;k=ramp(np.minimum(tt-t0,t1-tt)*.3)*sleeve_;trim=np.maximum(trim,k);shade=shade*(1-k)+.93*k
    A,B,pp=rims(me);t=np.linspace(0,1,9)[:,None,None];q=(A*(1-t)+B*t).reshape(-1,3);pp=np.tile(pp,9)
    both=sp.get('bands',{})
    if 'neckf' in sp and (me.part==0).any():
        m=(pp==0)&(q[:,2]>hem+.05);wd=max([both[k][0] for k in('neck','arm') if k in both]+[0]);d=np.where(sleeve_,1,cKDTree(q[m]).query(P)[0])
        if 'arm' not in both:d=np.where(np.abs(P[:,0])>sp['neckf'][-1][0]+.01,1,d)
        k=np.clip((wd+.016-d)/.004,0,1);trim=trim*(1-k);shade=shade*(1-k)+np.maximum(shade,.93)*k  # hides where the picture's own band did not land on the edge
    for kind,(wd,col) in both.items():
        z=q[:,2];x=np.abs(q[:,0])
        nx=sp['neckf'][-1][0]-.012 if 'neckf' in sp else 0;m={'hem':(pp==0)&(z<hem+.03),'cuff':(pp==1)|(pp==2)}.get(kind)
        if kind=='arm':m=(pp==0)&(x>nx)&(z>hem+.05)
        if kind=='neck':m=(pp==0)&(z>1.5)&~(x>nx)
        if kind=='leg':m=(pp>=3)&(z<hem+.12)
        if kind=='cuff' and m.any():
            s_=np.abs(q[:,0]);m=m&(s_>.25)
        if not m.any():continue
        d=cKDTree(q[m]).query(P)[0]
        if kind in('neck','arm','hem'):d=np.where(sleeve_,1,d)
        if kind=='cuff':d=np.where(sleeve_,d,1)
        k=np.clip((wd-d)/.0025+.5,0,1);line=np.exp(-((d-wd)/.0022)**2)*.28
        trim=trim*(1-k)+k*col;base=nd.median_filter(shade,1);shade=np.where(k>0,shade*(1-k)+k*np.clip(.93+0*shade,0,1),shade)*(1-line)
    im=np.zeros((size,size,2));im[cov]=np.stack([np.clip(shade,0,1.1)/1.1,trim],1);ix=nd.distance_transform_edt(~cov,return_distances=False,return_indices=True);return im[tuple(ix)],cov
def sockpaint(me,sp,size):
    (pos,),cov=raster(me,size,[me.v]);P=pos[cov];x,y,z=P.T;r=lambda d:np.clip(d/.003+.5,0,1);cx=np.interp(z,[0,.1,.6],[.222,.222,.165])
    trim=np.maximum(r(-.187-y),r(y-.0)*r(.077-z-.3*np.maximum(.03-y,0)))
    for a,b in sp.get('stripes',[]):trim=np.maximum(trim,r(np.minimum(z-a,b-z)))
    a=np.arctan2(np.abs(x)-cx,-(y-np.interp(z,[0,.1,.6],[.0,.0,.03])));rib=.95+.05*np.cos(a*44);k=np.clip((z-.09)/.03,0,1);sh=1-k+k*rib
    sh*=1-.25*np.exp(-((sp['top']-.02-z)/.002)**2);im=np.zeros((size,size,2));im[cov]=np.stack([sh/1.1,trim],1);ix=nd.distance_transform_edt(~cov,return_distances=False,return_indices=True);return im[tuple(ix)],cov
def cover(me,fit,sp):
    "how safely each point of the body is under the cloth, 0 to 1. Judged on every shape and the least covered one wins"
    i,inv=weld(me.v,me.t);T=inv[me.t];out=np.ones(len(M.w));nbody=None
    r=sp.get('edge',dict(neck=.02,low=.07) if (me.part<5).any() else dict(neck=.03,low=.012))
    if (me.part>=3).all() and (me.part<5).all():
        for K in(M,F):
            for b in K.co:
                z=K.co[b][:,2];V=fit[K.k+b][:,2];out=np.minimum(out,np.clip((z-V.min()-.06)/.02,0,1)*np.clip((V.max()-.03-z)/.02,0,1)*(K.arm<.1)*K.skin)
        return out
    sleeved=(me.part==1).any()
    for K in(M,F):
        for b in('Basis','Build_Stocky','Build_Slim','Build_Buff'):
            v=fit[K.k+b];tr=BVHTree.FromPolygons(v[i].tolist(),T.tolist());c=K.co[b];n=normals(c,K.t);A,B,pp=rims_at(me,v)
            A0=rims_at(me,me.v)[0];pa=me.part[pp];keep=np.where(pa==0,(A0[:,2]<1.34)|(np.abs(A0[:,0])<.165),me.zone[pp].max(1)>.5) if sleeved else np.ones(len(A),bool);A=A[keep];A0=A0[keep]
            hi=(A0[:,2]>1.3)|(np.abs(A0[:,0])>.27);o=np.zeros(len(c));cand=np.nonzero(K.skin&(c[:,2]<K.bone['Neck'][2]+.1)&(c[:,2]>v[:,2].min()-.02))[0]
            dl=cKDTree(A[~hi]).query(c)[0] if (~hi).any() else np.full(len(c),9.);dh=cKDTree(A[hi]).query(c)[0] if hi.any() else np.full(len(c),9.)
            near=np.minimum(dl/r['low'],dh/r['neck'])
            for q in cand:
                if near[q]<1 or K.arm[q]>(2 if sleeved else .8):continue
                if sleeved and K.arm[q]>.1:
                    sa=K.bone['LeftArm'];e_=K.bone['LeftForeArm'];p=np.abs(c[q]*[1,0,0])+c[q]*[0,1,1];L_=np.linalg.norm(e_-sa);tt=(p-sa)@(e_-sa)/L_
                    o[q]=tt<sp['sleeve']['len']*L_/np.linalg.norm(M.bone['LeftForeArm']-M.bone['LeftArm'])-.03;continue
                if sleeved and K.arm[q]<=.1 and c[q,2]<K.bone['LeftArm'][2]-.03:o[q]=1;continue
                h=tr.ray_cast(Vector(c[q]),Vector(n[q]),.14)[0]
                if h is not None:o[q]=1
            out=np.minimum(out,o)
    return out
def rims_at(me,v):
    i,inv=weld(me.v,me.t);T=inv[me.t];c=np.concatenate([T[:,[0,1]],T[:,[1,2]],T[:,[2,0]]]);e,n=np.unique(np.sort(c,1),axis=0,return_counts=True);e=e[n==1];V=v[i];return V[e[:,0]],V[e[:,1]],i[e[:,0]]
# ---------------------------------------------------------------- moving with the body
DRV="Hips Spine Spine1 Spine2 Neck Head LeftShoulder RightShoulder LeftArm RightArm LeftForeArm RightForeArm LeftHand RightHand LeftUpLeg RightUpLeg LeftLeg RightLeg LeftFoot RightFoot".split()
def driver(n):
    if n in DRV:return DRV.index(n)
    for s in('Left','Right'):
        if n.startswith(s+'Hand'):return DRV.index(s+'Hand')
        if n.startswith(s+'Toe'):return DRV.index(s+'Foot')
    return 5
PO=np.load(os.path.join(HERE,'poses.npz'))
def rot(q):
    return np.array(Quaternion((q[3],q[0],q[2],-q[1])).to_matrix())
POSE={K.k:[[(rot(x[3:]),np.array([-x[0],-x[2],x[1]])) for x in X] for X in PO[K.k].astype(float)] for K in(M,F)}
def collapse(K,w):
    W=np.zeros((len(w),20))
    for i,n in enumerate(K.names):W[:,driver(n)]+=w[:,i]
    return W
def posed(K,v,W,X,n=None):
    o=np.zeros_like(v);m=None if n is None else np.zeros_like(v)
    for j,(R,t) in enumerate(X):
        q=W[:,j:j+1]
        if not q.any():continue
        o+=q*((v-K.bone[DRV[j]])@R.T+t)
        if n is not None:m+=q*(n@R.T)
    return o if n is None else (o,m/np.maximum(np.linalg.norm(m,axis=1),1e-9)[:,None])
def under_points(K,me,v,T,sp,bld='Basis'):
    """what the cloth has to stay outside of: the body under it, and for long bottoms the shoes"""
    c=K.co[bld];n=normals(c,K.t);W=collapse(K,K.w);tr=BVHTree.FromPolygons(v.tolist(),T.tolist());leg=(me.part>=3).all();top_=(me.part<3).all();own=me.t[:,0]
    ok=K.skin&(K.head<.3)&((K.arm<.3)|(not leg));q=np.nonzero(ok)[0];hit=[tr.ray_cast(Vector(c[i]),Vector(n[i]),.16) for i in q]
    # cloth seen from its outer side is another part's, such as the shirt's side next to an arm
    hit=np.array([h[0] is not None and h[1].dot(Vector(n[i]))>.1 and not(top_ and K.arm[i]>.3 and me.part[own[h[2]]]==0) for i,h in zip(q,hit)]);q=q[hit]
    C,N_,Wp,ids=c[q],n[q],W[q],q
    if leg and (me.part<5).all() and v[:,2].min()<.2:
        sv,st=K.shoe;sn=normals(sv,st);h=np.array([tr.ray_cast(Vector(a),Vector(b),.1)[0] is not None and z>v[:,2].min()+.012 for a,b,z in zip(sv,sn,sv[:,2])]);
        w=np.zeros((h.sum(),20));w[:,18]=sv[h,0]>0;w[:,19]=sv[h,0]<=0;C,N_,Wp,ids=np.r_[C,sv[h]],np.r_[N_,sn[h]],np.r_[Wp,w],np.r_[ids,np.full(h.sum(),-1)]
    return C,N_,Wp,ids
def out_in(K,C,N_,Wp,v,Wc,T,X,margin,body=None):
    "which points are outside the cloth in one pose: index, triangle, how deep the cloth is under them"
    b,bn=posed(K,C,Wp,X,N_);tr=BVHTree.FromPolygons(posed(K,v,Wc,X).tolist(),T.tolist());r=[]
    for i in range(len(C)):
        d=Vector(bn[i]);p=Vector(b[i])+d*margin[i]
        if tr.ray_cast(p,d,.16)[0] is not None:continue
        h=tr.ray_cast(p,-d,.045)
        if h[0] is not None and h[1].dot(d)>.1 and not(body is not None and body[h[2]] and Wp[i,8:14].sum()>.3):r.append((i,h[2],h[3]))
    return r
def four(w):
    th=np.sort(w,1)[:,-4][:,None];w=np.where(w>=th,w,0);return w/w.sum(1,keepdims=True)
def evenseam(me,x,n,wide=.05):
    "blends the bones of shirt and sleeve into each other around the seam"
    k=np.clip(1.5-seam(me)/wide,0,1)[:,None]
    for _ in range(n):x=x*(1-k)+lap_scalar(x,me.v,me.t,6)*k
    return x
def smooth_fork(me,fit,sp):
    "irons out the point where the legs meet"
    i,inv=weld(me.v,me.t);T=inv[me.t];e=np.unique(np.sort(np.concatenate([T[:,[0,1]],T[:,[1,2]],T[:,[2,0]]]),1),axis=0);deg=np.bincount(e.ravel(),minlength=len(i))[:,None];V=me.v[i]
    k=(np.clip(1.6-np.sqrt((V[:,0]/.05)**2+(np.maximum(np.abs(V[:,2]-sp['crotch'])-.02,0)/.06)**2),0,1)*.6)[:,None]
    for a in fit:
        x=fit[a][i]
        for _ in range(12):s=np.zeros_like(x);np.add.at(s,e[:,0],x[e[:,1]]);np.add.at(s,e[:,1],x[e[:,0]]);x=x*(1-k)+s/deg*k
        if a.endswith('_w') and 'snug' in sp:   # and lets the hips bend over a longer stretch, which keeps loose cloth from creasing there
            h=(np.clip((.20-np.abs(V[:,2]-.93))/.06,0,1)*.9)[:,None]
            for _ in range(60):s=np.zeros_like(x);np.add.at(s,e[:,0],x[e[:,1]]);np.add.at(s,e[:,1],x[e[:,0]]);x=x*(1-h)+s/deg*h
        fit[a]=(four(x) if a.endswith('_w') else x)[inv]
def part_legs(me,fit,sp):
    "keeps the gap between the legs open on every build, as far as the thighs leave room"
    if 'gap' not in sp:return
    z=me.v[:,2];x0=np.abs(me.v[:,0]);want=np.interp(z,*zip(*sp['gap']))*np.clip((sp['crotch']-z)/.05,0,1);sg=np.where(me.part==3,1,-1);zz=np.arange(.3,.95,.02)
    for K in(M,F):
        for b in K.co:
            c=K.co[b][K.skin&(K.arm<.1)];c=c[c[:,2]<1];v=fit[K.k+b];tr=cKDTree(np.c_[c[:,1],c[:,2]]);room=np.full(len(v),.3)
            for q in np.nonzero(z<sp['crotch'])[0]:
                m=tr.query_ball_point(v[q,1:],.032);m=[h for h in m if c[h,0]*sg[q]>0]
                if m:room[q]=np.abs(c[m,0]).min()-.011
            # seen from a little to one side the legs cover each other, so the opening widens toward the front and the back
            a=sg*v[:,0];mid=np.interp(z,zz,[np.median(me.v[np.abs(z-h)<.03][:,1]) if (np.abs(z-h)<.03).any() else 0 for h in zz]);lim=np.minimum(want+.48*np.maximum(np.abs(me.v[:,1]-mid)-.03,0)*(want>0),room);near=np.clip(1-(x0-want)/.06,0,1);full=np.maximum(lim-a,0)
            # the cloth beside the opening moves over a little too, so it is not squeezed flat
            full=lap_scalar(full[:,None]*(near>0)[:,None],me.v,me.t,4)[:,0];v[:,0]+=sg*full
            fit[K.k+b]=v
def in_shoe(K,p,deep=.016):
    "which points are inside the shoe and at least this far below its opening"
    sv,st=K.shoe;tr=BVHTree.FromPolygons(sv.tolist(),st.tolist());o=np.zeros(len(p),bool)
    for i,q in enumerate(p):
        if q[2]>.16:continue
        if q[2]<.088:o[i]=True;continue   # lower than any part of the opening, even where a heel is a little bigger than the shoe
        h=[tr.ray_cast(Vector(q+[0,0,deep]),Vector((np.cos(a),np.sin(a),0)),.3)[0] is not None for a in np.arange(12)*np.pi/6]
        o[i]=sum(h)>=12
    return o
def intoshoe(me,fit):
    "the part of a sock inside the shoe is left out, and the part around the opening moves with the foot, like the shoe"
    i,inv=weld(me.v,me.t);gone=np.ones(len(i),bool)
    for K in(M,F):
        for b in K.co:gone&=in_shoe(K,fit[K.k+b][i])
        v=fit[K.k+'Basis'];k=np.clip((.150-v[:,2])/.035,0,1)[:,None];W=np.zeros_like(fit[K.k+'_w']);left=v[:,0]>0
        for s,q in(('Left',left),('Right',~left)):W[q,K.names.index(s+'Foot')]=1
        fit[K.k+'_w']=four(fit[K.k+'_w']*(1-k)+W*k)
    me.t=me.t[~gone[inv[me.t]].all(1)];u,n=np.unique(me.t,return_inverse=True);me.t=n.reshape(-1,3)
    for a in('v','uv','zone','part'):setattr(me,a,getattr(me,a)[u])
    for a in fit:fit[a]=fit[a][u]
    return np.minimum(*[in_shoe(K,K.co['Basis'],.012)&(K.skin) for K in(M,F)])
def movefit(me,fit,sp,rounds=14):
    """lets the cloth's bones follow the skin under it more closely wherever skin came through in the poses in poses.npz, which are from real games"""
    i,inv=weld(me.v,me.t);T=inv[me.t];top_=(me.part<3).all();e=np.unique(np.sort(np.concatenate([T[:,[0,1]],T[:,[1,2]],T[:,[2,0]]]),1),axis=0);deg=np.maximum(np.bincount(e.ravel(),minlength=len(i)),1)[:,None]
    def near(x):s=np.zeros_like(x);np.add.at(s,e[:,0],x[e[:,1]]);np.add.at(s,e[:,1],x[e[:,0]]);return s/deg
    pt=me.part[i];V0=me.v[i]
    left={};side_=(pt[T]==0).all(1)&(V0[T][:,:,2].max(1)<1.44)   # the shirt's side never follows the arm beside it
    for K in(M,F):
        idx=[next((j for j,n in enumerate(K.names) if n==d)) for d in DRV];w=fit[K.k+'_w'][i].copy();push=np.zeros(len(i));sets=[];cuff=np.clip((.36-V0[:,2])/.24,0,1)*(pt>=3).all();cap=.012+sp.get('cuff',.014)*cuff   # cuffs may open wider, over the shoes
        for b in('Basis','Build_Stocky','Build_Slim','Build_Buff'):
            v=fit[K.k+b][i];C,N_,Wp,ids=under_points(K,me,v,T,sp,b);m=np.where(top_&(C[:,2]<1.2),.008,np.where(ids<0,.006,.003));sets.append((b,v,C,N_,Wp,ids,m))
        for r in range(rounds):
            add=np.zeros((len(i),20));tot=np.zeros(len(i));deep=np.zeros(len(i))
            Wc=collapse(K,w);pull=np.zeros(len(i))
            for k,X in enumerate(POSE[K.k]):
                if r<rounds-2 and (k+r)%2:continue
                b,v,C,N_,Wp,ids,m=sets[(k//2+r//2)%4];vn=vnorm(v,T);vv=v+vn*push[:,None]
                # where the cloth is torn long between two bones, its weights are blended more
                pv=posed(K,vv,Wc,X);l0=np.linalg.norm(vv[e[:,0]]-vv[e[:,1]],axis=1);l1=np.linalg.norm(pv[e[:,0]]-pv[e[:,1]],axis=1);far=np.clip((l1/np.maximum(l0,.004)-1.6)/1.2,0,1)*(l1>.012);np.maximum.at(pull,e[:,0],far);np.maximum.at(pull,e[:,1],far)
                for j,t,d in out_in(K,C,N_,Wp,vv,Wc,T,X,m,side_):
                    for q in T[t]:add[q]+=Wp[j]*d;tot[q]+=d;deep[q]=max(deep[q],d)
            on=tot>0;k_=np.zeros(len(i));k_[on]=np.clip(deep[on]/.01,.15,.5);k_=np.maximum(k_,.5*near(k_[:,None])[:,0]);A=add/np.maximum(tot,1e-9)[:,None];spread=near(add)/np.maximum(near(tot[:,None]),1e-9);A=np.where(on[:,None],A,spread);k_=np.where((near(tot[:,None])[:,0]>0)|on,k_,0)
            A20=A;W20=collapse(K,w);new=np.zeros_like(w);new[:,idx]=W20*(1-k_[:,None])+A20*k_[:,None];w=np.where(k_[:,None]>0,new,w);s=near(w);g=np.clip(k_*2,0,1)[:,None]*.5;w=w*(1-g)+s*g;pull=np.maximum(pull,near(pull[:,None])[:,0])[:,None]*.8
            for _ in range(3):w=w*(1-pull)+near(w)*pull
            w=four(w)
            if r>=3:p=np.minimum(push+np.minimum(deep,cap)*.5,cap);p=np.maximum(p,near(p[:,None])[:,0]*.9)
            if r>=3:
                for _ in range(6):p=np.where(cuff>0,np.maximum(p,near(p[:,None])[:,0]*(1-.02*(1-cuff))),p)
                push=np.where(push.max()+deep.max()>0,np.minimum(p,cap),push)
        fit[K.k+'_w']=w[inv]
        for b in K.co:v=fit[K.k+b][i];fit[K.k+b]=(v+vnorm(v,T)*push[:,None])[inv]
        bad=np.zeros(len(K.w))
        Wc=collapse(K,w)
        for b,v,C,N_,Wp,ids,m in sets:
            for X in POSE[K.k]:
                for j,t,d in out_in(K,C,N_,Wp,fit[K.k+b][i],Wc,T,X,np.full(len(C),.001),side_):
                    if ids[j]>=0:bad[ids[j]]=max(bad[ids[j]],d)
        left[K.k]=bad
    return left
_k=(np.arange(40)+.5)/40;_g=np.pi*(1+5**.5)*np.arange(40);SPH=np.stack([np.sqrt(1-_k*_k)*np.cos(_g),np.sqrt(1-_k*_k)*np.sin(_g),_k],1);SPH=SPH[SPH[:,2]>.15]
def seen(p,n,cloth,body):
    "how many ways a point can be looked at from outside, past the cloth and the rest of the body"
    a=np.cross(n,[1,0,0] if abs(n[0])<.7 else [0,1,0]);a/=np.linalg.norm(a);R=np.stack([a,np.cross(n,a),n]);c=0
    for d in SPH@R:
        if cloth.ray_cast(Vector(p+n*.0005),Vector(d),1.2)[0] is None and body.ray_cast(Vector(p+n*.004),Vector(d),1.2)[0] is None:c+=1
    return c
def cover2(me,fit,sp,left):
    i,inv=weld(me.v,me.t);T=inv[me.t];top_=(me.part<3).all();socks=(me.part==5).all();out=cover(me,fit,dict(sp,edge=dict(neck=.03,low=.03) if socks else dict(neck=.03,low=.05)))
    if not top_ and not socks:out=out*(np.minimum(M.co['Basis'][:,2],F.co['Basis'][:,2]+.07)<1.10)
    far=np.full(len(M.w),9.);und=np.ones(len(M.w),bool);poke=np.zeros(len(M.w))
    for K in(M,F):
        v=fit[K.k+'Basis'];A,B,pp=rims_at(me,v)
        if (me.part==1).any():A0=rims_at(me,me.v)[0];k=np.where(me.part[pp]==0,(A0[:,2]<1.34)|(np.abs(A0[:,0])<.165),me.zone[pp].max(1)>.5);A,B=A[k],B[k]   # not where sleeves are sewn on
        far=np.minimum(far,cKDTree(np.concatenate([A,B,(A+B)/2])).query(K.co['Basis'])[0]);C,_,_,ids=under_points(K,me,v[i],T,sp);u=np.zeros(len(M.w),bool);u[ids[ids>=0]]=True;und&=u;poke=np.maximum(poke,left[K.k])
    bad=(poke>.0015)&und&(far>.012);ring=np.zeros(len(M.w),bool);t=M.t[bad[M.t].any(1)];ring[t.ravel()]=True;bad=bad|(ring&und&(far>.02));out=np.where(bad,1,out)
    drop=np.zeros(len(M.w),bool);cand=np.nonzero((out>.5)&(far<.35)&((M.co["Basis"][:,2]>1.20) if top_ else True))[0]
    if socks:return out
    for K in(M,F):
        v=fit[K.k+'Basis'][i];Wc=collapse(K,fit[K.k+'_w'][i]);c=K.co['Basis'];n=normals(c,K.t);Wb=collapse(K,K.w);acts=list(PO['act'])
        hips=not top_
        for P in [None]+[acts.index(a) for a in('Free','Gather','Jump','Down','Layup','Fly')]:
            X=None if P is None else POSE[K.k][P];cv,(bv,bn)=(v,(c,n)) if X is None else (posed(K,v,Wc,X),posed(K,c,Wb,X,n));ct=BVHTree.FromPolygons(cv.tolist(),T.tolist());bt=BVHTree.FromPolygons(bv.tolist(),K.t.tolist())
            for q in cand:
                if drop[q]:continue
                if hips and M.co["Basis"][q,2]>.84:continue   # inside a fold at the hip, cloth looks better than skin
                if X is not None and (bad[q] or ct.ray_cast(Vector(bv[q]),Vector(bn[q]),.16)[0] is None):continue
                s=seen(bv[q],bn[q],ct,bt)
                if s>=(5 if bad[q] else 2 if X is None else 3):drop[q]=True
    out=np.where(drop,0,out)
    if (me.part==1).any():   # skin around the seam of a sleeve only ever shows through a crease, so it stays hidden
        c=M.co['Basis'];sa=M.bone['LeftArm'];d_=M.bone['LeftForeArm']-sa;L_=np.linalg.norm(d_);along=(c*[0,1,1]+np.abs(c*[1,0,0])-sa)@d_/L_;up=(c[:,2]>sa[2]-.40)&(np.abs(c[:,0])>.10);out=np.where((far>.045)&up&np.where(M.arm>.1,along<np.where(c[:,2]<sa[2]-.01,.10,.06),True)&(M.arm<2),1,out)
        # and so does any that comes out past the cloth in a pose, even where the sleeve is only just long enough
        q=np.nonzero(M.skin&(far>.018)&up&np.where(M.arm>.1,along<sp['sleeve']['len']-.02,True))[0];past=np.zeros(len(c),bool)
        for K in(M,F):
            Wc=collapse(K,fit[K.k+'_w'][i]);Wb=collapse(K,K.w)[q]
            for n_,X in enumerate(POSE[K.k]):
                for b in list(K.co)[n_%2::2]:
                    bv,bn=posed(K,K.co[b][q],Wb,X,normals(K.co[b],K.t)[q]);tr=BVHTree.FromPolygons(posed(K,fit[K.k+b][i],Wc,X).tolist(),T.tolist())
                    for g,(a,d) in enumerate(zip(bv,bn)):
                        if past[q[g]]:continue
                        a,d=Vector(a),Vector(d)
                        if tr.ray_cast(a+d*.0005,d,.16)[0] is None:h=tr.ray_cast(a+d*.0005,-d,.08);past[q[g]]=h[0] is not None and h[1].dot(d)>0
        t=M.t[past[M.t].any(1)];ring=np.zeros(len(c),bool);ring[t.ravel()]=True;out=np.where(past|(ring&(far>.03)),1,out)
        # along the arm the hidden part ends in one even line, with no scraps left behind it
        r_=c*[0,1,1]+np.abs(c*[1,0,0])-sa;ang=np.arctan2(r_[:,1],r_[:,2]);arm_=M.skin&(M.arm>.1)&(M.arm<2)&(along>0);n_=32;tip=sp['sleeve']['len']-(.02 if sp['sleeve']['len']<.2 else .08);edge=np.where(np.cos((np.arange(n_)+.5)/n_*2*np.pi-np.pi)<0,.11,min(sp['sleeve']['len']-.042,.128))
        for q_ in np.nonzero(arm_&(past|ring)&(along<tip))[0]:b_=int((ang[q_]+np.pi)/(2*np.pi)*n_)%n_;edge[b_]=max(edge[b_],along[q_]+.004)
        edge=nd.gaussian_filter1d(nd.maximum_filter1d(edge,3,mode='wrap'),1.2,mode='wrap');e_=np.interp(ang,(np.arange(-1,n_+1)+.5)/n_*2*np.pi-np.pi,np.r_[edge[-1],edge,edge[0]]);out=np.where(arm_,np.clip(.5+(e_-along)/.05,0,1),out)
    return out
def tuck(me,fit,K):
    "where bottoms go when a top hangs over them: against the skin"
    v=fit[K.k+'Basis'];tr=K.tree(f=K.arm[K.t].mean(1)<.3);d=np.zeros_like(v)
    for i,p in enumerate(v):
        a,n,_,_=tr.find_nearest(Vector(p))
        if a is not None:d[i]=np.array(a+n*.004)-p
    # over the hips it lies against their outline and does not follow the dip at the back
    hs={}
    for i,p in enumerate(v):
        up=p[2]+(.07 if K is F else 0);k=np.clip((up-.80)/.05,0,1)*np.clip((1.05-up)/.035,0,1)   # higher up even a tight top hides it, and follows the dip
        if k<=0:continue
        z=round(p[2]/.01)*.01
        if z not in hs:hs[z]=girth(K,z);hs[z]=(hs[z],np.array([0,(hs[z][:,1].min()+hs[z][:,1].max())/2]))
        h,o=hs[z];q=p[:2]-o;l=np.linalg.norm(q);f=reach(h,o,(q/l)[None])[0]+.004;d[i]=d[i]*(1-k)+np.array([*(q/l*min(f-l,0)),0])*k
    l=np.linalg.norm(d,axis=1)[:,None];return lap_scalar(d*np.minimum(1,.09/np.maximum(l,1e-6)),me.v,me.t,3)
SP={
'Basketball jersey':dict(bands=dict(neck=(.019,1),arm=(.018,1)),panels=[(-.098,.027,0,1.5)],hem=.968,loose_from=1.38,folds=.004,ease=.012,
  neckf=[(0,1.600),(.015,1.604),(.03,1.617),(.045,1.63),(.06,1.645),(.075,1.662),(.09,1.684),(.105,1.710),(.12,1.745),(.13,1.80)],
  neckb=[(0,1.690),(.045,1.696),(.06,1.701),(.075,1.708),(.09,1.716),(.105,1.732),(.12,1.76),(.13,1.80)],
  armf=[(1.3,.6),(1.452,.6),(1.458,.235),(1.47,.200),(1.48,.180),(1.51,.160),(1.54,.151),(1.57,.145),(1.60,.142),(1.63,.142),(1.66,.145),(1.69,.150),(1.72,.155),(1.8,.16)],
  armb=[(1.3,.6),(1.452,.6),(1.458,.235),(1.47,.205),(1.48,.19),(1.51,.165),(1.54,.153),(1.57,.146),(1.60,.142),(1.63,.142),(1.66,.145),(1.69,.150),(1.72,.155),(1.8,.16)]),
'Basketball shorts':dict(foot=.70,string=1.0,notch=(-.04,.05,.075),bands=dict(leg=(.014,1)),panels=[(-.064,-.018,.745,1.155)],copy=[('f',-.045,.045,1.03,1.17,.45,.6)],hem=.665,waist=1.20,crotch=.872,split=.06,gap=[(.66,.082),(.76,.062),(.86,.020)],folds=.022,ease=.01),
}

def side(y,bottom):
    "armhole outline, closed below `bottom`"
    return [(1.0,.6),(bottom-.006,.6)]+y
crew=[(0,1.675),(.03,1.68),(.06,1.690),(.075,1.70),(.09,1.719),(.105,1.745),(.12,1.80)];crewb=[(0,1.712),(.06,1.719),(.09,1.731),(.105,1.75),(.12,1.80)]
slv=side([(1.455,.225),(1.48,.213),(1.52,.21),(1.8,.21)],1.455)
SP.update({
'T-shirt':dict(hem=1.008,ease=.011,folds=.003,neckf=crew,neckb=crewb,armf=slv,armb=slv,sleeve=dict(len=.17,r=.073),bands=dict(neck=(.016,1),hem=(.016,0),cuff=(.014,0))),
'Sleeveless t-shirt':dict(hem=1.043,ease=.010,folds=.002,neckf=[(0,1.687),(.03,1.691),(.06,1.701),(.075,1.712),(.09,1.729),(.105,1.755),(.12,1.80)],neckb=[(0,1.718),(.06,1.724),(.09,1.736),(.105,1.755),(.12,1.80)],
  armf=side([(1.458,.225),(1.48,.204),(1.52,.196),(1.6,.203),(1.69,.2),(1.8,.2)],1.458),armb=side([(1.458,.225),(1.48,.208),(1.52,.2),(1.6,.206),(1.69,.203),(1.8,.203)],1.458),bands=dict(neck=(.016,1),arm=(.014,1),hem=(.020,1))),
'Tank top':dict(hem=1.04,tight=True,ease=.008,neckf=[(0,1.581),(.03,1.586),(.045,1.592),(.06,1.602),(.075,1.617),(.09,1.642),(.1,1.67),(.108,1.72),(.113,1.80)],neckb=[(0,1.671),(.045,1.677),(.06,1.682),(.09,1.700),(.1,1.715),(.108,1.74),(.113,1.80)],
  armf=side([(1.457,.235),(1.475,.196),(1.49,.176),(1.51,.160),(1.54,.151),(1.57,.145),(1.60,.142),(1.69,.139),(1.8,.139)],1.457),armb=side([(1.457,.235),(1.475,.2),(1.49,.184),(1.51,.165),(1.54,.152),(1.57,.145),(1.60,.142),(1.69,.139),(1.8,.139)],1.457),bands=dict(neck=(.013,1),arm=(.012,1),hem=(.020,1))),
'Loose tank top':dict(hem=.926,ease=.014,folds=.006,neckf=[(0,1.567),(.03,1.570),(.045,1.577),(.06,1.588),(.075,1.607),(.09,1.635),(.1,1.665),(.108,1.72),(.114,1.80)],neckb=[(0,1.68),(.045,1.684),(.075,1.696),(.09,1.706),(.108,1.735),(.114,1.80)],
  armf=side([(1.356,.24),(1.37,.212),(1.42,.19),(1.48,.171),(1.54,.156),(1.6,.149),(1.69,.147),(1.8,.147)],1.356),armb=side([(1.356,.24),(1.37,.212),(1.42,.187),(1.48,.166),(1.54,.153),(1.6,.148),(1.69,.147),(1.8,.147)],1.356),bands=dict(neck=(.017,1),arm=(.016,1),hem=(.020,1))),
'Muscle tank':dict(hem=.953,ease=.014,folds=.006,neckf=[(0,1.655),(.03,1.658),(.06,1.669),(.075,1.680),(.09,1.698),(.102,1.725),(.112,1.80)],neckb=[(0,1.706),(.045,1.711),(.075,1.720),(.09,1.729),(.102,1.745),(.112,1.80)],
  armf=side([(1.212,.25),(1.222,.22),(1.25,.198),(1.3,.179),(1.4,.158),(1.5,.147),(1.6,.145),(1.7,.15),(1.8,.15)],1.212),armb=side([(1.212,.25),(1.222,.22),(1.25,.2),(1.3,.184),(1.4,.166),(1.5,.154),(1.6,.148),(1.7,.15),(1.8,.15)],1.212),bands=dict(neck=(.014,1))),
'Football jersey':dict(hem=.905,ease=.018,folds=.006,clean=.62,neckf=[(0,1.628),(.03,1.655),(.06,1.690),(.075,1.707),(.09,1.728),(.105,1.755),(.12,1.80)],neckb=[(0,1.733),(.06,1.738),(.09,1.746),(.105,1.758),(.12,1.80)],armf=slv,armb=slv,sleeve=dict(len=.27,r=.1),stripes=[(.60,.68),(.76,.84)],bands=dict(neck=(.026,1),hem=(.022,1),cuff=(.020,1))),
'Number shirt':dict(hem=1.034,ease=.011,folds=.002,neckf=crew,neckb=[(0,1.716),(.06,1.722),(.09,1.733),(.105,1.75),(.12,1.80)],armf=slv,armb=slv,sleeve=dict(len=.165,r=.071),bands=dict(neck=(.022,1),hem=(.016,0),cuff=(.024,1)),copy=[('f',-.14,.14,1.37,1.60,.42,.72),('b',-.16,.16,1.34,1.625,.42,.72)]),
'Number tank':dict(hem=.945,ease=.013,folds=.005,neckf=[(0,1.602),(.03,1.609),(.06,1.628),(.075,1.645),(.09,1.669),(.1,1.692),(.11,1.735),(.117,1.80)],neckb=[(0,1.681),(.045,1.688),(.06,1.692),(.09,1.709),(.105,1.732),(.117,1.80)],
  armf=side([(1.428,.24),(1.445,.208),(1.48,.188),(1.52,.174),(1.56,.166),(1.6,.162),(1.69,.16),(1.8,.16)],1.428),armb=side([(1.428,.24),(1.445,.21),(1.48,.192),(1.52,.176),(1.56,.164),(1.6,.158),(1.69,.158),(1.8,.158)],1.428),bands=dict(neck=(.022,1),arm=(.019,1),hem=(.018,1)),copy=[('f',-.14,.14,1.325,1.555,.42,.72),('b',-.13,.13,1.31,1.58,.42,.72)]),
'Baggy shorts':dict(hem=.41,foot=.47,waist=1.21,crotch=.79,split=.09,snug=1,gap=[(.41,.128),(.60,.100),(.70,.072),(.77,.028)],wide=[(.45,.030),(.68,.022),(.88,0)],folds=.02,clean=.55,string=.98,bands=dict(leg=(.034,1)),rings=[(1.147,1.3)],outer=1,lines=[(lambda x,y,z:(x-np.interp(z,[.44,.75,.95,1.14],[.300,.250,.187,.150]))*.97,.012)],darker=[lambda x,y,z,o:np.clip((x-np.interp(z,[.44,.75,.95,1.14],[.300,.250,.187,.150]))/.004,0,1)*o*(z<1.147)],copy=[('f',-.05,.05,.95,1.147,.38,.5)]),
'Sweatpants':dict(hem=.145,waist=1.225,crotch=.88,ease=.01,smooth=1,clean=.55,split=.1,string=1.0,bands=dict(leg=(.052,1)),rings=[(1.158,1.3)],darker=[lambda x,y,z,o:np.clip(np.minimum(y+.086,.045-y)/.004,0,1)*o*(z<1.158)*0],copy=[('f',-.05,.05,1.0,1.158,.38,.5),('f',-.235,-.145,.985,1.13,.4,.52),('f',.145,.235,.985,1.13,.4,.52)]),
'Baggy sweatpants':dict(hem=.045,waist=1.235,crotch=.77,split=.09,snug=1,gap=[(.1,.050),(.60,.038),(.75,.012)],wide=[(.2,.0),(.45,.018),(.70,.018),(.88,0)],folds=.008,foot=.13,clean=.55,string=.7,rings=[(1.204,1.214)],copy=[('f',-.075,.075,1.0,1.14,.38,.5),('f',-.29,-.13,.88,1.1,.4,.52),('f',.13,.29,.88,1.1,.4,.52)]),
'Parachute pants':dict(hem=.138,waist=1.24,crotch=.80,snug=1,smooth=1,folds=.004,clean=.5,rings=[(.183,.196)],lines=[(lambda x,y,z:z-.668-.062*np.clip((x-.12)/.22,0,1),.012),(lambda x,y,z:z-.455-.068*np.clip((x-.12)/.22,0,1),.012)],copy=[('f',-.27,-.13,.94,1.13,.4,.52),('f',.13,.27,.94,1.13,.4,.52)]),
'Jeans':dict(hem=.06,waist=1.215,crotch=.875,foot=.12,ease=.01,smooth=1,clean=None,split=.1,bands=dict(leg=(.018,0))),
'Baggy jeans':dict(cuff=.032,hem=.04,waist=1.165,crotch=.79,split=.09,snug=1,gap=[(.1,.055),(.60,.040),(.76,.012)],wide=[(.2,.0),(.45,.015),(.70,.015),(.88,0)],foot=.11,smooth=.7,clean=None,white=.84),
'Cargo pants':dict(cuff=.022,hem=.09,waist=1.22,crotch=.80,snug=.6,smooth=1,clean=.52,rings=[(.122,.15)],panels=[(-.138,.06,.822,.893)],darker=[lambda x,y,z,o:np.clip(np.minimum(np.minimum(y+.132,.055-y),np.minimum(z-.662,.822-z))/.004,0,1)*o*.6],copy=[('f',-.26,-.13,.97,1.14,.4,.52),('f',.13,.26,.97,1.14,.4,.52)]),
'No-show socks':dict(top=.104,dip=.012),
'Crew socks':dict(top=.281,stripes=[(.217,.246)]),
'Calf socks':dict(top=.475,stripes=[(.409,.44),(.365,.389)]),
'Knee-high socks':dict(top=.567,stripes=[(.512,.534),(.483,.503),(.445,.465)]),
})
SP['Basketball jersey']['bands']['hem']=(.014,0)
def save(p,tex):
    a=np.zeros(tex.shape[:2]+(3,),'u1');a[...,:2]=(np.clip(tex[::-1],0,1)*255).round();Image.fromarray(a).save(p)
def make(key):
    kind='Tops' if 'neckf' in SP[key] else 'Socks' if 'top' in SP[key] else 'Bottoms';n=kind+'/'+key
    me={'Tops':top,'Bottoms':bottom,'Socks':sock}[kind](n,SP[key]);fit=refit(me);shod=intoshoe(me,fit) if kind=='Socks' else False
    part_legs(me,fit,SP[key])
    left=movefit(me,fit,SP[key],0 if kind=='Socks' else 14)
    if (me.part==1).any():
        i,inv=weld(me.v,me.t);T=inv[me.t];end=np.clip((me.zone[:,1:3].max(1)-.35)/.4,0,1)[:,None]
        for K in(M,F):
            fit[K.k+'_w']=four(evenseam(me,fit[K.k+'_w'],12,.07))
            for b in K.co:v=me.v+evenseam(me,fit[K.k+b]-me.v,4,.06);fit[K.k+b]=v+vnorm(v[i],T)[inv]*.010*end   # and the cuffs stand a little clear of the arm
        left=movefit(me,fit,SP[key],0)
    if kind=='Bottoms':smooth_fork(me,fit,SP[key])
    return n,me,fit,np.maximum(cover2(me,fit,SP[key],left),shod)
# ---------------------------------------------------------------- the game's file, read by Assets/Scripts/Sim/Garment.cs
COVER=512
def export(path,me,fit,cov,sp):
    import struct,zlib
    U=lambda p:np.stack([-p[:,0],p[:,2],-p[:,1]],1);n=len(me.v);_,inv=weld(me.v,me.t);names=[x for x in M.names];used=np.zeros(len(names),bool)
    for K in(M,F):used|=(fit[K.k+'_w']>0).any(0)
    ids=np.nonzero(used)[0];remap=np.zeros(len(names),int);remap[ids]=np.arange(len(ids));kind=0 if 'neckf' in sp else 2 if 'top' in sp else 1
    assert n<65536;o=[struct.pack('<BiiB',kind,n,me.t.size,len(ids))]
    for i in ids:q=names[i].encode();o.append(bytes([len(q)])+q)
    o+=[inv.astype('<u2').tobytes(),me.t[:,::-1].astype('<u2').tobytes(),(np.clip(me.uv,0,1)*65535).round().astype('<u2').tobytes()]
    z=me.zone if kind==0 else me.zone;o.append((np.clip(z,0,1)*255).round().astype('u1').tobytes())
    for K in(M,F):
        v=fit[K.k+'Basis'];hem=float(np.percentile(v[:,2],.5)) if kind==0 else 0;o.append(struct.pack('<f',hem))
        for b in('Basis','Build_Slim','Build_Buff','Build_Stocky'):
            d=U(fit[K.k+b]-(0 if b=='Basis' else v));o.append((d*1e4).round().astype('<i2').tobytes())
        if kind==1:o.append((U(tuck(me,fit,K))*1e4).round().astype('<i2').tobytes())
        w=fit[K.k+'_w'];ix=np.argsort(-w,1)[:,:4];q=np.take_along_axis(w,ix,1);q=q/q.sum(1,keepdims=True);b=np.floor(q*255).astype(int);b[:,0]+=255-b.sum(1)
        o+=[remap[ix].astype('u1').tobytes(),b.astype('u1').tobytes(),np.packbits(covermap(K,cov),axis=None,bitorder='little').tobytes()]
    c=zlib.compressobj(9,zlib.DEFLATED,-15);d=c.compress(b''.join(o))+c.flush();open(path,'wb').write(b'DHC2'+d)
_cm={}
def covermap(K,cov,size=COVER):
    "the hidden part of the body, drawn in the body's own texture layout, bottom row first"
    if K.k not in _cm:
        vid=np.full((size,size,3),-1);bar=np.zeros((size,size,3))
        for t,l in zip(K.t,K.tl):
            u=K.uv[l]*size-.5;lo=np.maximum(np.floor(u.min(0)).astype(int),0);hi=np.minimum(np.ceil(u.max(0)).astype(int)+1,size);x,y=np.meshgrid(np.arange(lo[0],hi[0]),np.arange(lo[1],hi[1]));e=np.array([u[1]-u[0],u[2]-u[0]]);dt=e[0,0]*e[1,1]-e[0,1]*e[1,0]
            if abs(dt)<1e-12:continue
            px,py=x-u[0,0],y-u[0,1];a=(px*e[1,1]-py*e[1,0])/dt;b=(py*e[0,0]-px*e[0,1])/dt;q=(a>=-.01)&(b>=-.01)&(a+b<=1.01)
            if q.any():vid[y[q],x[q]]=t;bar[y[q],x[q]]=np.stack([1-a-b,a,b],-1)[q]
        ok=vid[...,0]>=0;near=nd.distance_transform_edt(~ok,return_distances=False,return_indices=True);_cm[K.k]=(vid[tuple(near)],bar[tuple(near)])
    vid,bar=_cm[K.k];return (cov[vid]*bar).sum(-1)>.5
if __name__=='__main__':
    import time
    os.makedirs(OUT,exist_ok=True)
    for key in sys.argv[1:] or SP:
        t=time.time();n,me,fit,cov=make(key);tex,_=bake(n,me,SP[key]);name=key.replace(' ','_')
        export(os.path.join(OUT,name+'.bytes'),me,fit,cov,SP[key]);save(os.path.join(OUT,name+'_Map.png'),tex);print(key,len(me.v),'points',len(me.t),'triangles',round(time.time()-t,1),'s')
