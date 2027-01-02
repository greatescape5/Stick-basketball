"""Makes the 20 faces in the game from the pictures in Pictures/.

    python build_faces.py          everything, about 4 minutes
    python build_faces.py 02 11    only those pictures' skin, not the shapes

Needs bpy 5 (pip install bpy), numpy, scipy and Pillow. Faces 01 to 10 are men and 11 to 20 are women. Each picture shows a bald head from the
front, at an angle and from the side. landmarks.npz holds 478 points found on each front and side view, and on a front view of our own two
heads, with MediaPipe Face Mesh. For each face this

  1. finds where each point is on our head, and where the pictures say it should be,
  2. bends the head smoothly from one to the other, with the eyelids kept on the eyeballs and nothing moved below the neck,
  3. paints the front picture onto the head, with its soft shadows evened out, as a multiple of the skin tone so the tone can still be picked,
  4. writes Assets/Resources/Faces/Face_<n>.jpg, and for each body Heads_<M or F>.bytes (the bends) and Edge_<M or F>.png (where the face fades out).

Assets/Scripts/Sim/Faces.cs reads the .bytes file, so change export() and that class together.
Blender axes here: x is the wearer's left, -y is forward, z is up.
"""
import sys,os,zlib,struct,bpy
import numpy as np
from PIL import Image,ImageDraw
from scipy import ndimage as nd
from scipy.ndimage import gaussian_filter as gf
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components as cc
from scipy.spatial import cKDTree,ConvexHull
from mathutils import Vector
from mathutils.bvhtree import BVHTree
HERE=os.path.dirname(os.path.abspath(__file__));ROOT=os.path.dirname(os.path.dirname(HERE));OUT=os.path.join(ROOT,'Assets','Resources','Faces');BODIES=os.path.join(ROOT,'Assets','Art','Characters','Base','Resources')
LM=np.load(os.path.join(HERE,'landmarks.npz'))
def pic(k):return np.asarray(Image.open(os.path.join(HERE,'Pictures',f'Face_{k}.jpg')).convert('RGB'),float)/255
def readbody(k):
    bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=os.path.join(BODIES,f'DH_Body_{k}.fbx'));out=[]
    for l in range(3):
        o=bpy.data.objects[f'DH_Body_{k}_LOD{l}'];m=o.data;W=o.matrix_world;v=np.array([W@p.co for p in m.shape_keys.key_blocks[0].data]);m.calc_loop_triangles()
        g={i.index:i.name.split(':')[-1] for i in o.vertex_groups};head=np.zeros(len(v));eye=np.zeros(len(v),int)
        for p in m.vertices:
            for q in p.groups:
                n=g[q.group]
                if n in('Head','Jaw'):head[p.index]+=q.weight
                if n in('LeftEye','RightEye') and q.weight>.5:eye[p.index]=1 if n=='LeftEye' else -1
        T=m.loop_triangles;out.append(dict(v=v,t=np.array([x.vertices for x in T]),tl=np.array([x.loops for x in T]),mat=np.array([x.material_index for x in T]),uv=np.array([u.uv for u in m.uv_layers[0].data]),head=head,eye=eye))
    return out
def lin(c):return np.where(c<=.04045,c/12.92,((c+.055)/1.055)**2.4)
def srgb(c):c=np.clip(c,0,1);return np.where(c<=.0031308,c*12.92,1.055*c**(1/2.4)-.055)
def smooth(t):t=np.clip(t,0,1);return t*t*(3-2*t)
RINGR=[33,160,158,133,153,144,161,159,157,173,7,163,145,154,155,246];RINGL=[263,387,385,362,380,373,388,386,384,398,249,390,374,381,382,466]
def HULL(v):
    # widest outline of the head by height
    h=v[v[:,2]>v[:,2].max()-.11][:,[0,2]];h=h[ConvexHull(h).vertices];h=h[h[:,0]>=0];h=h[np.argsort(h[:,1])];return np.c_[h[:,0],h[:,0]*0,h[:,1]]
class Base:
    def __init__(s,k):
        s.k=k;s.lods=readbody(k);d=s.lods[0];s.v,s.t,s.tl,s.mat,s.uv,s.head,s.eye=(d[n] for n in('v','t','tl','mat','uv','head','eye'))
        s.top=s.v[:,2].max();s.skin=s.t[s.mat==0];s.tr=BVHTree.FromPolygons(s.v.tolist(),s.skin.tolist())
        s.neck=(s.top-.290,s.top-.238)
        # where each landmark is on our own head
        l=LM['head_'+k];cz=s.top-.18+.018;x=(l[:,0]-400)/800*.36;z=cz-(l[:,1]-400)/800*.36;P=np.full((478,3),np.nan)
        whole=BVHTree.FromPolygons(s.v.tolist(),s.t.tolist())   # with the eyeballs, or points on the lids would fall through into the socket
        for i in range(478):
            h=whole.ray_cast(Vector((x[i],-1,z[i])),Vector((0,1,0)))
            if h[0] is None or h[0][1]>.0:
                a=s.tr.find_nearest(Vector((x[i],-.06,z[i])));P[i]=a[0]
            else:P[i]=h[0]
        P[:468,1]=np.where(P[:468,1]>.02,.0,P[:468,1]);s.P=P;s.chin=P[152,2]
def outline(g,x0,x1):
    bg=np.median(g[:6,x0:x1].reshape(-1,3),0);m=(np.abs(gf(g,(1,1,0))-bg).max(-1)>.07);m[:,:x0]=0;m[:,x1:]=0;m=nd.binary_opening(m,iterations=2);l,n=nd.label(m);m=l==1+np.argmax(nd.sum(m,l,range(1,n+1)));return nd.binary_fill_holes(m)
def rbf(C,D,c=.010,lam=1e-4):
    n=len(C);K=np.sqrt(((C[:,None]-C[None])**2).sum(-1)+c*c);A=np.concatenate([np.ones((n,1)),C-C.mean(0)],1);M=np.block([[K-lam*np.eye(n),A],[A.T,np.zeros((4,4))]]);s=np.linalg.solve(M,np.concatenate([D,np.zeros((4,D.shape[1]))]))
    return lambda p:np.concatenate([np.sqrt(((q[:,None]-C[None])**2).sum(-1)+c*c)@s[:n]+np.concatenate([np.ones((len(q),1)),q-C.mean(0)],1)@s[n:] for q in np.array_split(p,max(1,len(p)//4000))]),s
class Face:
    def __init__(f,B,k):
        f.k=k
        g=pic(k);f.g=g;f.B=B;f.L=L=LM[k+'f'];Ls=LM[k+'s'];f.mf=mf=outline(g,0,int(min(620,L[:,0].max()+130)));f.ms=ms=outline(g,1150,1860)
        rows=np.nonzero(mf.any(1))[0];crown=rows[0];chin=L[152,1]+4;f.S=S=(chin-crown)/(B.top-B.chin+.001);f.cx=cx=(L[10,0]+L[152,0]+L[168,0])/3
        f.z=lambda r:B.top-(r-crown)/S;f.r=lambda z:crown+(B.top-z)*S;P=B.P;n=468
        T=P.copy();T[:,0]=(L[:,0]-cx)/S;T[:,2]=f.z(L[:,1]);mid=np.abs(P[:,0])<.007;mid[n:]=False
        # the side picture: how far forward the profile is at each height
        front=np.array([np.nonzero(r)[0].min() if r.any() else 9999 for r in ms],float);back=np.array([np.nonzero(r)[0].max() if r.any() else 0 for r in ms],float)
        rb=int(L[168,1]);ce=B.v[(B.head>.8)];pf=B.P[168,1];bz=np.abs(ce[:,2]-f.z(rb))<.03;pb=ce[bz][:,1].max();f.y0=y0=((front[rb]/S-pf)+(back[rb-40:rb+40].max()/S-pb))/2
        f.y=lambda x:x/S-y0
        prof=gf(front,1.5);C=[];D=[]
        lips={0,11,12,13,14,15,16,17,37,267,38,268,82,312,87,317,86,316,85,315,84,314}
        for i in np.nonzero(mid)[0]:
            if i in(13,14,12,15,2,94,19,141,370):continue
            r=f.r(T[i,2]);x=np.interp(r,np.arange(len(prof)),prof);x=prof[int(r)-30:int(r)+1].min()+{152:.011,175:.005,199:0}[i]*S if i in(152,175,199) else x;C.append(P[i]);D.append(f.y(x)-P[i,1])   # just under the chin the outline jumps back to the neck
        # near eye, from the side picture, nudged by how far off that reading is at the profile
        off=f.y(Ls[168,0])-(D[[j for j,q in enumerate([i for i in np.nonzero(mid)[0] if i not in(13,14,12,15,2,94,19,141,370)]) if q==168][0]]+P[168,1]) if mid[168] else 0
        for a,b in((263,33),(386,159),(374,145),(362,133)):
            d=np.clip(f.y(Ls[a,0])-off-P[a,1],-.008,.008)
            for i in(a,b):C.append(P[i]);D.append(d*.6)
        sk=B.v[(B.head>.5)&(B.v[:,1]>-.02)];
        for z in np.linspace(B.P[168,2]-.03,B.top-.02,7):
            q=sk[np.abs(sk[:,2]-z)<.02];j=q[np.argmax(q[:,1])];C.append(j*[0,1,1]);D.append(np.clip(f.y(back[int(f.r(z))])-j[1],-.02,.02))
        zero=B.v[(B.v[:,2]>B.neck[0]-.05)&(B.v[:,2]<B.neck[0])&(np.abs(B.v[:,0])<.12)][::9]
        for p in zero:C.append(p);D.append(0)
        C=np.array(C);D=np.array(D)[:,None];dy,_=rbf(C,D,lam=2e-3);T[:,1]=P[:,1]+dy(P)[:,0]
        keep=np.ones(478,bool);keep[468:]=False;keep[[13,14,12,15,234,454,127,356,93,323,227,447,137,366,177,401]]=False;f.eyes=[]
        for s_,ring,outer in((1,RINGL,(263,362)),(-1,RINGR,(33,133))):
            i=B.eye==s_;c0=B.v[i].mean(0);R=np.linalg.norm(B.v[i]-c0,axis=1).max();a,b=P[ring].mean(0),T[ring].mean(0);d=b-a;c1=c0+d;sc=float(np.clip(abs(T[outer[0],0]-T[outer[1],0])/abs(P[outer[0],0]-P[outer[1],0]),.92,1.08));f.eyes.append((s_,c0,d,sc,R))
            for j in ring:
                r=max(np.linalg.norm(P[j]-c0),R+.0006)*sc;h=r*r-((T[j]-c1)[[0,2]]**2).sum();T[j,1]=c1[1]-np.sqrt(h) if h>1e-6 else T[j,1]
        Cc=[P[keep]];Dd=[(T-P)[keep]]
        # skull width, and ears, from the front outline
        left=np.array([np.nonzero(r)[0].min() if r.any() else np.nan for r in mf]);right=np.array([np.nonzero(r)[0].max() if r.any() else np.nan for r in mf])
        al=B.v[(B.head>.5)];zs=np.linspace(B.P[10,2]-.012,B.top-.012,9);rt=[]
        for z in zs:
            q=al[np.abs(al[:,2]-z)<.012];r=int(f.r(z));rt.append(np.clip((right[r]-left[r])/2/S/np.interp(z,*(lambda u:(u[:,2],u[:,0]))(HULL(al))),.85,1.2))
        rt=gf(np.array(rt),1);q=al[(al[:,2]>zs[0])][::7];Cc.append(q);Dd.append(np.c_[q[:,0]*(np.interp(q[:,2],zs,rt)-1),dy(q)[:,0],q[:,0]*0])
        e=int(L[168,1]);w=6;dl=left[w:]-left[:-w];dr=right[w:]-right[:-w];et=e-90+np.nanargmin(dl[e-90:e+90]);eb=e+40+np.nanargmax(dl[e+40:e+240]);f.ear=(et,eb)
        ev=B.v[(np.abs(B.v[:,0])>np.abs(B.P[:,0]).max()+.004)&(B.head>.9)&(B.v[:,2]<B.P[10,2])&(B.v[:,2]>B.chin)];zt,zb=ev[:,2].max(),ev[:,2].min();xm=ev[:,0].max();f.ev=(zt,zb)
        ew=(np.nanmax(right[et:eb])-np.nanmin(left[et:eb]))/2/S
        half=lambda z:(right[int(f.r(z))]-left[int(f.r(z))])/2/S
        for p in ev[::3]:
            t=(p[2]-zb)/(zt-zb);nz=f.z(eb)+t*(f.z(et)-f.z(eb));near=ev[np.abs(ev[:,2]-p[2])<.004];xo=np.abs(near[:,0]).max();Cc.append(p[None]);Dd.append(np.array([[np.sign(p[0])*np.clip(half(nz+(.001 if t<.5 else -.001))-xo,-.014,.014),0,np.clip(nz-p[2],-.016,.016)]]))
        q=sk[::12];q=q[(np.abs(q[:,0])<.05)&(q[:,2]<B.P[10,2]-.02)];Cc.append(q);Dd.append(np.concatenate([q[:,:1]*0,dy(q),q[:,:1]*0],1))
        Cc.append(zero);Dd.append(zero*0);Cc,Dd=np.concatenate(Cc),np.concatenate(Dd);_,i=np.unique(np.round(Cc/.0012),axis=0,return_index=True);f.C,f.D=Cc[i],Dd[i];f.fn,f.sol=rbf(f.C,f.D,lam=1e-3);f.T=T
    def warp(f,p):
        k=smooth((p[:,2]-f.B.neck[0])/(f.B.neck[1]-f.B.neck[0]))[:,None];o=p.copy();m=k[:,0]>0;o[m]+=f.fn(p[m])*k[m];return o
    def move(f,p,eye=None):
        """p: points of the plain head; eye: 0 skin, +1/-1 the eyeballs"""
        eye=np.zeros(len(p),int) if eye is None else eye;o=p.copy();h=p[:,2]>f.B.neck[0];o[h]=f.warp(p[h])
        for s_,c0,d,sc,R in f.eyes:
            e=eye==s_;o[e]=c0+(p[e]-c0)*sc+d;c1=c0+d
            r0=np.linalg.norm(p-c0,axis=1);n=(eye==0)&(r0<R+.007)&(r0>R*.97)&(p[:,1]<c0[1]);q=o[n]-c1;r=np.linalg.norm(q,axis=1);want=np.maximum(r,np.minimum(r0[n],R+.0012)*sc+.0002);o[n]=c1+q*(want/r)[:,None]
        return o
U0,V0,UW,VH=.640,.005,.356,.820;TW,TH=1024,2048
def isle(B):
    tl=B.tl[B.mat==0];uv=np.round(B.uv[tl.ravel()],5);_,inv=np.unique(np.c_[uv,B.skin.ravel()],axis=0,return_inverse=True);T=inv.reshape(-1,3);n=T.max()+1;_,l=cc(coo_matrix((np.ones(len(T)*2),(T[:,[0,1]].ravel(),T[:,[1,2]].ravel())),shape=(n,n)),directed=False)
    lt=l[T[:,0]];c=B.uv[tl].mean(1);k=np.bincount(lt[(c[:,0]>.8)&(c[:,1]>.3)]).argmax();k2=np.bincount(lt[(c[:,0]>.755)&(c[:,1]<.137)]).argmax();m=(lt==k)|(lt==k2);t=B.skin[m];h=t;e=np.sort(np.concatenate([h[:,[0,1]],h[:,[1,2]],h[:,[2,0]]]),1);u,c=np.unique(e,axis=0,return_counts=True);e=u[c==1]
    return t,tl[m],np.unique(e)
def spread(B,V):
    """the place, the normal and the place on the plain head for every pixel of the face map"""
    t,tl,edge=isle(B);n=np.cross(V[t[:,1]]-V[t[:,0]],V[t[:,2]]-V[t[:,0]]);N=np.zeros_like(V)
    for k in range(3):np.add.at(N,t[:,k],n)
    N/=np.linalg.norm(N,axis=1)[:,None]+1e-12;uv=(B.uv-[U0,V0])/[UW,VH]*[TW,TH]-.5;pos=np.zeros((TH,TW,3));nr=pos.copy();bs=pos.copy();cov=np.zeros((TH,TW),bool)
    for a,l in zip(t,tl):
        u=uv[l];lo=np.maximum(np.floor(u.min(0)).astype(int),0);hi=np.minimum(np.ceil(u.max(0)).astype(int)+1,(TW,TH))
        if (hi<=lo).any():continue
        x,y=np.meshgrid(np.arange(lo[0],hi[0]),np.arange(lo[1],hi[1]));d=np.array([u[1]-u[0],u[2]-u[0]]);dt=d[0,0]*d[1,1]-d[0,1]*d[1,0]
        if abs(dt)<1e-9:continue
        px,py=x-u[0,0],y-u[0,1];p=(px*d[1,1]-py*d[1,0])/dt;q=(py*d[0,0]-px*d[0,1])/dt;m=(p>=-.01)&(q>=-.01)&(p+q<=1.01)
        if not m.any():continue
        w=np.stack([1-p-q,p,q],-1)[m];yy,xx=y[m],x[m];pos[yy,xx]=w@V[a];nr[yy,xx]=w@N[a];bs[yy,xx]=w@B.v[a];cov[yy,xx]=True
    P,n,b=pos[cov],nr[cov],bs[cov];return cov,P,n/(np.linalg.norm(n,axis=1)[:,None]+1e-9),b
def paint(f,V):
    B=f.B;cov,P,n,b=spread(B,V);g=lin(f.g)
    L=f.L;Ls=LM[f.k+'s']
    def blobs(shape,l,groups):
        im=Image.new('L',(shape[1],shape[0]));d=ImageDraw.Draw(im)
        for g_,gr in groups:
            p=l[gr][:,:2];p=p[ConvexHull(p).vertices];q=Image.new('L',im.size);ImageDraw.Draw(q).polygon([tuple(x) for x in p],fill=255);q=nd.binary_dilation(np.asarray(q)>0,iterations=g_);im=Image.fromarray(np.maximum(np.asarray(im),q*255).astype('u1'))
        return np.asarray(im)>0
    BR=[[70,63,105,66,107,55,65,52,53,46],[300,293,334,296,336,285,295,282,283,276]];EY=[[33,160,158,133,153,144,246,161,159,157,173,7,163,145,154,155],[263,387,385,362,380,373,466,388,386,384,398,249,390,374,381,382]];LP=[[61,40,37,0,267,270,291,321,314,17,84,91]];NS=[[98,97,2,326,327,19,64,294]]
    # soft shadows in the pictures are evened out, because the game lights the face itself; brows, eyes, lips and nostrils are left alone
    def flat(m,ft,s=30,k=.85):
        m=nd.binary_erosion(m,iterations=7);ix=nd.distance_transform_edt(~m,return_distances=False,return_indices=True);h=g[tuple(ix)];bl=np.stack([gf(h[...,c],8) for c in range(3)],-1);e_=smooth(nd.distance_transform_edt(~m)/10)[...,None];h=h*(1-e_)+bl*e_;u=~ft;w=gf(u*1.,s)+1e-4;lo=np.stack([gf(h[...,c]*u,s)/w for c in range(3)],-1);return h,lo
    FT=blobs(f.mf.shape,L,[(9,x) for x in BR]+[(9,x) for x in EY]+[(6,x) for x in LP]+[(8,x) for x in NS]);OV=[10,338,297,332,284,251,389,356,454,323,361,288,397,365,379,378,400,377,152,148,176,149,150,136,172,58,132,93,234,127,162,21,54,103,67,109];ov=nd.binary_erosion(blobs(f.mf.shape,L,[(1,OV)]),iterations=8);ov[:int(L[168,1])]=True;hf,lf=flat(f.mf&ov,FT)
    u=slice(int(L[10,1])+15,int(L[151,1])),slice(int(L[109,0]),int(L[338,0]));ck=lambda i:np.median(hf[int(L[i,1])-20:int(L[i,1])+20,int(L[i,0])-15:int(L[i,0])+15].reshape(-1,3),0);tone=.5*np.median(hf[u].reshape(-1,3),0)+.25*(ck(50)+ck(280));f.tone=tone
    ms=f.ms.copy();et,eb=f.ear;ex=int(Ls[454,0]);yy,xx=np.mgrid[:ms.shape[0],:ms.shape[1]];ear=(yy>et-25)&(yy<eb+22)&(xx>ex-22)&(xx<ex+150);ms&=~ear;ms&=~((xx<Ls[263,0]+45)&(yy<Ls[291,1]+60)&(yy>Ls[300,1]-60));ms&=xx<9999
    hs,ls=flat(ms,ms*False)
    S_=f.S;hf=hf*(tone/np.maximum(lf,.004))**.85;hs=hs*(tone/np.maximum(ls,.004))**.85;hs=np.stack([gf(hs[...,c],7) for c in range(3)],-1)
    samp=lambda h,r,x:np.stack([nd.map_coordinates(h[...,c],[r,x],order=1,mode='nearest') for c in range(3)],-1)
    r=f.r(P[:,2]);cf=samp(hf,r,f.cx+P[:,0]*S_);cs=samp(hs,r,(P[:,1]+f.y0)*S_)
    wf=smooth((-n[:,1]-.30)/.35)*smooth((n[:,2]+.75)/.35);wf=np.maximum(wf,smooth((.058-np.abs(b[:,0]))/.012)*smooth((.5-n[:,1])/.3)*(b[:,1]<-.07));side=smooth((np.abs(n[:,0])-.25)/.35);bk=np.broadcast_to(tone,cs.shape);side=side*.25;back=cs*side[:,None]+bk*(1-side[:,None]);c=cf*wf[:,None]+back*(1-wf[:,None])
    # even out what is left of the shading across the whole map
    ftw=gf(FT*1.,3);ft=nd.map_coordinates(ftw,[r,f.cx+P[:,0]*S_],order=1,mode='nearest')*(wf>.5);W=np.zeros((TH,TW));W[cov]=1-ft;I=np.zeros((TH,TW,3));I[cov]=c;q_=8;ds=lambda a:a.reshape(TH//q_,q_,TW//q_,q_).mean((1,3));w_=gf(ds(W),5)+1e-3;lo=np.stack([nd.zoom(gf(ds(I[...,j]*W),5)/w_,q_,order=1) for j in range(3)],-1)[cov];c=c*(tone/np.maximum(lo,.004))**.95
    zt,zb=f.ev;ea=smooth((np.abs(b[:,0])-(np.abs(B.P[:,0]).max()-.003))/.004)*((b[:,2]<zt+.004)&(b[:,2]>zb-.004));c=c*(1-ea[:,None])+tone*ea[:,None]
    # close to the neck it takes the body's own plain shade, or a line shows under the chin
    near=smooth(seam(B,b)/.032)[:,None];c=c/tone;c=.86*(1-near)+c*near
    # hair is brown or black whatever the skin: as a share of a dark skin's colour it would come out blue
    dark=smooth((.62-c@[.3,.59,.11])/.25)[:,None]*smooth((.5-n[:,1:2])/.3);warm=np.minimum(c,c[:,:1]*[1,.97,.94]);c=c*(1-dark)+warm*dark
    im=np.zeros((TH,TW,3));im[cov]=srgb(c*.5);ix=nd.distance_transform_edt(~cov,return_distances=False,return_indices=True);return im[tuple(ix)]
def seam(B,P):
    """how far each place on the plain head is from where the face's part of the texture meets the neck's"""
    t=isle(B)[0];ky={tuple(x) for x in t.tolist()};oth=np.unique(np.array([x for x in B.skin.tolist() if tuple(x) not in ky]))
    low=B.v[np.intersect1d(np.unique(t),oth)];return cKDTree(low[low[:,2]<B.P[168,2]-.03]).query(P)[0]
def fade(B):
    """how much of the face's own skin shows at each place: none near the seam with the neck, or inside the mouth"""
    cov,P,n=spread(B,B.v)[:3];k=smooth((seam(B,P)-.002)/.02)
    yy,xx=np.nonzero(cov);m=(yy+.5)/TH*VH+V0<.137;hit=lambda p:B.tr.ray_cast(Vector((p[0],-1,p[2])),Vector((0,1,0)))[0]
    dep=np.array([0 if h is None else p[1]-h[1] for p,h in((p,hit(p)) for p in P[m])]);k[m]*=1-smooth((dep-.0015)/.002)
    im=np.zeros((TH,TW));im[cov]=k;d,ix=nd.distance_transform_edt(~cov,return_indices=True);return np.where(d<6,im[tuple(ix)],0)
def normals(v,t):
    a=np.cross(v[t[:,1]]-v[t[:,0]],v[t[:,2]]-v[t[:,0]]);n=np.zeros_like(v)
    for k in range(3):np.add.at(n,t[:,k],a)
    return n/(np.linalg.norm(n,axis=1)[:,None]+1e-15)
def export(B,faces):
    """every head point of all three detail levels, then how far each face moves it and turns its normal. In the game's axes, in 0.01 mm."""
    game=lambda v:np.c_[-v[:,0],v[:,2],-v[:,1]];P=[];D=[[] for _ in faces];N=[[] for _ in faces];o=np.array([0,B.top-.15,.06])
    for l in B.lods:
        h=l['v'][:,2]>B.neck[0];n0=normals(l['v'],l['t']);P.append(game(l['v'])[h]-o)
        for i,f in enumerate(faces):
            v=f.move(l['v'],l['eye']);D[i].append(game(v-l['v'])[h]);N[i].append(game(normals(v,l['t'])-n0)[h])
    q=lambda a,u,t:np.clip(np.round(np.concatenate(a)*u),-32767 if t=='<i2' else -127,32767 if t=='<i2' else 127).astype(t).T.tobytes()
    raw=struct.pack('<iifff',sum(map(len,P)),len(faces),*o)+q(P,1e5,'<i2')+b''.join(q(d,1e5,'<i2')+q(n,63,'i1') for d,n in zip(D,N));z=zlib.compressobj(9,zlib.DEFLATED,-15)
    open(os.path.join(OUT,f'Heads_{B.k}.bytes'),'wb').write(b'DHF1'+z.compress(raw)+z.flush());print('Heads_'+B.k,sum(map(len,P)),'points, moves up to',round(max(np.abs(np.concatenate(d)).max() for d in D)*1000,1),'mm')
if __name__=='__main__':
    os.makedirs(OUT,exist_ok=True);want=sys.argv[1:]
    for body,ks in(('M',range(1,11)),('F',range(11,21))):
        ks=[f'{k:02}' for k in ks];mine=[k for k in ks if not want or k in want]
        if not mine:continue
        B=Base(body);faces=[Face(B,k) for k in mine]
        if not want:export(B,faces);Image.fromarray((fade(B)[::-1]*255).round().astype('u1')).resize((TW//2,TH//2),Image.BOX).save(os.path.join(OUT,f'Edge_{body}.png'),optimize=True)
        for f in faces:Image.fromarray((paint(f,f.move(B.v,B.eye))[::-1]*255).round().astype('u1')).save(os.path.join(OUT,f'Face_{f.k}.jpg'),quality=92,subsampling=0);print('Face',f.k,'skin #'+''.join(f'{int(round(c*255)):02X}' for c in srgb(f.tone)),flush=True)
