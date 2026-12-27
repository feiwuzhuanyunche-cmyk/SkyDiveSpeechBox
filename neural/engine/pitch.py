"""Monophonic approximation. Input is a short 12 kHz mono render buffer."""
import numpy as np
from melody import fit
def extract(x):
    if x is None or len(x)<5400:raise ValueError('empty')
    x=np.nan_to_num(x)
    peak=np.max(abs(x))
    active=np.flatnonzero(abs(x)>max(.001,peak*.025))
    if not len(active):raise ValueError('quiet')
    x=x[max(active[0],active[-1]-78000):active[-1]+1]
    if len(x)<5400:raise ValueError('short')
    frames=np.lib.stride_tricks.sliding_window_view(x,960)[::360]
    energy=np.mean(frames**2,axis=1)**.5
    f=np.abs(np.fft.rfft((frames-frames.mean(axis=1,keepdims=True))*np.hanning(960),n=2048))
    midi=np.arange(45,86)
    hz=440*2**((midi-69)/12)
    def at(m):
        return f[:,np.rint(hz*m/12000*2048).astype(int)]
    peak=f[:,18:250].max(axis=1,keepdims=True)+1e-6
    a=at(1)
    score=(a+.55*at(2)+.33*at(3)+.18*at(4)-.37*at(.5))/peak
    score*=np.clip(a/peak*4,.1,1)
    valid=(energy>max(.0008,np.percentile(energy,90)*.055))&(score.max(axis=1)>.56)&(peak[:,0]>5*np.median(f[:,18:250],axis=1))
    if valid.mean()<.29 or valid.sum()<14:raise ValueError('no melody')
    score[~valid]=0
    dist=abs(midi[:,None]-midi)
    cost=np.minimum(1.32,.39+.115*dist)*(dist!=0)
    v=score[0];history=[]
    for row in score[1:]:
        routes=v[:,None]-cost
        history.append(routes.argmax(axis=0))
        v=routes.max(axis=0)+row
    path=[v.argmax()]
    for idx in reversed(history):path.append(idx[path[-1]])
    notes=midi[path[::-1]]
    notes[np.convolve(valid.astype(int),np.ones(5),mode='same')<=2]=-1
    runs=np.flatnonzero(np.r_[True,notes[:-1]!=notes[1:],True])
    seq=[]
    for i,j in zip(runs,runs[1:]):
        key=None if notes[i]<0 else int(notes[i])
        d=(j-i)*.03
        if seq and (d<.09 or seq[-1][0]==key):seq[-1]=(seq[-1][0],seq[-1][1]+d)
        elif d>=.09:seq.append((key,d))
    if len(set(k for k,d in seq if k is not None))<2:raise ValueError('no contour')
    return fit(seq)
