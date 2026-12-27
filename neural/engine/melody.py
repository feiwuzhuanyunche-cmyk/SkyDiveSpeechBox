import re
import numpy as np
SR=32000
def score(s):
    tokens=re.split(r'[\s,，、]+',s.strip())
    seq=[]
    for tok in tokens[:48]:
        m=re.fullmatch(r"([0-7])(['.]?)([-_]{0,2})",tok)
        if not m: raise ValueError('bad note')
        n=int(m[1]);duration=.32*(1+m[3].count('-'))*(.5**m[3].count('_'))
        key=63+[0,0,2,4,5,7,9,11][n]+{"'":12,'.':-12,'':0}[m[2]]
        seq.append((key if n else None,max(.12,duration)))
    return fit(seq)
def fit(seq):
    vals=[m for m,d in seq if m is not None]
    if not vals:raise ValueError('no tune')
    shift=round(68.5-np.median(vals))
    return [(max(59,min(77,m+shift)) if m is not None else None,d) for m,d in seq]
