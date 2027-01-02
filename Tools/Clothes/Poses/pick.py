"""Chooses the 52 most different poses from M.txt and F.txt (see Program.cs) and writes poses.npz, which goes one folder up."""
import numpy as np
L={k:[l.split() for l in open(k+'.txt')] for k in 'MF'};act=np.array(['Fly' if l[0][:3]=='Fly' else l[0] for l in L['M']]);X={k:np.array([l[2:] for l in L[k]],float).reshape(len(L[k]),-1,7) for k in 'MF'};sc={k:np.array([float(l[1]) for l in L[k]]) for k in 'MF'}
print(X['M'].shape,X['F'].shape);X0=X['M'];n=min(len(X0),len(X['F']));print([l[0] for l in L['F']]==[l[0] for l in L['M']])
def R(q):
    x,y,z,w=q[...,0],q[...,1],q[...,2],q[...,3];return np.stack([1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w),2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w),2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)],-1).reshape(q.shape[:-1]+(3,3))
r=R(X0[...,3:]);rel=np.einsum('nji,nkjl->nkil',r[:,0],r)[:,1:20].reshape(len(r),-1)   # everything seen from the hips
def fps(ix,k):
    f=rel[ix];c=[int(np.argmin(((f-f.mean(0))**2).sum(1)))];d=((f-f[c[0]])**2).sum(1)
    while len(c)<k:
        j=int(np.argmax(d));c.append(j);d=np.minimum(d,((f-f[j])**2).sum(1))
    return ix[c]
out=[]
for a,k in(('Free',9),('Gather',4),('Jump',4),('Dunk',3),('Hang',2),('Layup',3),('Down',3),('GetUp',1),('Dribble',3),('Pass',2),('Steal',2),('Stagger',2),('Fly',14)):
    i=np.nonzero(act[:n]==a)[0];out+=[(a,j) for j in fps(i,k)]
ix=[j for _,j in out];d={'act':np.array([a for a,_ in out])}
for k in 'MF':
    P=X[k][ix].copy();P[...,:3]/=sc[k][ix][:,None,None];d[k]=P.astype('f4')
np.savez_compressed('poses.npz',**d);print(len(ix),d['M'][:,0,1].round(2))
