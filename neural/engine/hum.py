"""Continuous pitch mapping over a sustained vowel supplied by the user. No note loops."""
from functools import lru_cache
import numpy as np
import soundfile as sf
from melody import SR
from paths import active_profile
@lru_cache(None)
def vowel(index):
    path=active_profile()/'hum.wav'
    if not path.is_file():raise ValueError('missing hum.wav')
    y,s=sf.read(path,always_2d=True)
    y=y.mean(axis=1)
    if s!=SR or not 3*s<=len(y)<=10*s or not np.isfinite(y).all() or np.max(np.abs(y))<.01:
        raise ValueError('invalid hum.wav')
    a,b=int(.20*s),len(y)-int(.20*s)
    centers=np.arange(a,b,128)
    f=[];amp=[]
    for j in centers:
        z=y[j-590:j+590];z=z-z.mean()
        r=np.correlate(z,z,'full')[len(z)-1:]
        k=70+np.argmax(r[70:400])
        sub=.5*(r[k-1]-r[k+1])/(r[k-1]+r[k+1]-2*r[k]+1e-14)
        f.append(s/(k+np.clip(sub,-.5,.5)))
        amp.append(np.sqrt(np.mean(z*z)))
    n=np.arange(a,b)
    env=np.interp(n,centers,amp)
    track=np.interp(n,centers,f)
    cycle=np.cumsum(track)/s
    return y[a:b]*.078/(.023+env**.83*.62),cycle
def perform(events):
    rng=np.random.default_rng(811)
    out=[];i=0;last=-1
    while i<len(events):
        if events[i][0] is None:
            out.append(np.zeros(round(SR*events[i][1])));i+=1;last=-1;continue
        # Choose a sustained vowel long enough for the phrase. Transpose by
        # continuous resampling of the source cycles, keeping breath and timbre.
        cost=0;end=i
        while end<len(events) and events[end][0]!=None:
            m,d=events[end]
            c=440*2**((m-69)/12)*d
            if end>i and cost+c>vowel(1)[1][-1]*.95:break
            cost+=c;end+=1
        which=0 if cost<vowel(0)[1][-1]*.96 and last!=0 else 1
        if cost<vowel(2)[1][-1]*.94 and last!=2:which=2
        src,cyc=vowel(which)
        last=which
        midi=[];env=[]
        for j in range(i,end):
            m,d=events[j]
            t=np.arange(round(SR*d))/SR
            delta=events[j-1][0]-m if j>i else -.65
            bend=delta*np.exp(-t/.022)
            cents=rng.normal(0,5)+12*np.sin(31*t+j*1.3)*np.minimum(1,t/.25)
            if j==end-1:cents-=27*(t/d)**5
            midi.append(m+bend+cents/100)
            env.append((.84+.15*rng.random())*(1-(.52 if j>i and delta==0 else .23)*np.exp(-t/.027))*(1-.11*(t/d)**4))
        pitch=np.concatenate(midi)
        n=len(pitch);t=np.arange(n)/SR
        phase=np.cumsum(440*2**((pitch-69)/12))/SR
        if phase[-1]>cyc[-1]:
            # Exceptionally long high notes get a second breath.
            m,d=events[i]
            out.append(perform([(m,d/2),(None,.014),(m,d/2)])[:round(d*SR)])
            i+=1;continue
        wave=np.interp(phase+max(0,cyc[-1]-phase[-1])*.25,cyc,src)
        fade=np.sin(np.minimum(1,t/.035)*np.pi/2)*np.sin(np.minimum(1,t[::-1]/.055)*np.pi/2)
        out.append(wave*fade*np.concatenate(env))
        i=end
    y=np.concatenate(out)
    return y*min(.86/(np.max(abs(y))+1e-6),.077/(np.mean(y*y)**.5+1e-6))
