"""Run only isolated tests. Simulated peaks, real silent WinMM buffers."""
import sys,os,threading,queue,time,base64,io,wave,statistics
import numpy as np
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'engine'))
import duck,streamvoice as worker
sys.stdout=sys.stderr=worker.control
cases={
    "speech": [.12,.16,.14,.09,.039,.088,.105,.08,.1,.11,.06,.08,.1],
    "short words":[.11,.13,.12,.021,.03,.12,.14,.08,.03,.12,.11,.091],
    "tap":[.15]*3+[.003]*16,
    "two taps":[.12]*3+[.001]*6+[.17]*3+[.001]*20,
    "background":[.005,.013,.012,.008]*25,
    "long voice":[.12]*25,
    "quiet voice":[.055,.06,.048,.024,.075,.06,.063,.099,.044,.067,.071]*2,
    "one loud click":[1.]+[.01]*18
}
def trial(values,limit=.07,interval=.018):
    g=duck.Gate(limit)
    return next((round(i*interval*1000) for i,x in enumerate(values) if g.hit(x,at=1+i*interval)),None)
for k,v in cases.items():
    ms=trial(v)
    print(k,ms)
    assert (ms!=None)==(k in ['speech','short words','long voice','quiet voice'])
assert trial([.06]*60,.07)==None
assert trial([.06]*60,.04)!=None
assert trial([.10]*60,.14)==None
for dt in [.010,.012,.0156,.018,.020]:
    assert trial([.01]*15+[.7]*int(.06/dt)+[.01]*30,interval=dt)==None
    assert trial([.15]*25,interval=dt)<=150
    assert trial([.14 if i%4!=2 else .015 for i in range(25)],interval=dt)<=190
# No elapsed-time jump or stale decision across reply boundaries.
g=duck.Gate()
for t in [0,.012,.024,1.,1.012,1.024,1.036]:assert not g.hit(.12,at=t)
with io.BytesIO() as f:
    with wave.open(f,'wb') as w:
        w.setparams((1,2,32000,0,'NONE','none'))
        w.writeframes(bytes(64000))
    data=f.getvalue()
class Fake:
    hits=0
    def peak(self):Fake.hits+=1;return .18
    def close(self):pass
duck.Meter=Fake
times=[]
for _ in range(4):
    t=time.monotonic()
    assert duck.play(data,lambda:False,lambda:True,lambda s:None,lambda:.07)
    times.append(round(1000*(time.monotonic()-t)))
print('silent buffer reset ms',times)
assert max(times)<440
n=Fake.hits;t=time.monotonic()
assert not duck.play(data,lambda:time.monotonic()-t>.16,lambda:False,lambda s:None,lambda:.07)
assert n==Fake.hits
# Disable and re-enable while the same clip plays.
events=[];t=time.monotonic()
assert duck.play(data,lambda:False,lambda:not .03<time.monotonic()-t<.16,events.append,lambda:.07)
assert events==['meter active','meter off']*2,events
print('off and resume passed')
# Real production queue and cancellation, no GPU or microphone needed.
class Engine:
    device='cpu'
    def segment(self,*args):return np.zeros(20000,dtype='float32')
worker.prepare=lambda:(Engine(),False)
worker.phrases=lambda s: ['test']*(6 if 'first' in s else 1)
class Pipe:
    def __init__(self):self.q=queue.Queue()
    def __iter__(self):return iter(self.q.get,None)
pipe=Pipe();sys.stdin=pipe
output=queue.Queue()
worker.status=output.put
thread=threading.Thread(target=worker.run,daemon=True)
thread.start()
def waitfor(name):
    items=[]
    while True:
        item=output.get(timeout=15)
        items.append(item)
        if item.startswith(name):return items
def say(text):pipe.q.put('0 '+base64.b64encode(text.encode()).decode())
waitfor('ready')
pipe.q.put('meter 0.07')
say('first')
first=waitfor('idle')
assert first.count('barge')==1 and sum(x.startswith('audio ') for x in first)==1,first
pipe.q.put('meter 0')
say('next')
second=waitfor('idle')
assert 'barge' not in second and sum(x.startswith('audio ') for x in second)==1,second
def part(token,text):pipe.q.put('part '+token+' 0 '+base64.b64encode(text.encode()).decode())
pipe.q.put('meter 0.07')
pipe.q.put('open 44')
part('44','first')
part('44','second')
cut=waitfor('idle')
assert cut.count('cut 44')==1 and cut.count('barge')==1 and sum(x.startswith('audio ') for x in cut)==1,cut
pipe.q.put('meter 0')
part('44','late audio must not play')
pipe.q.put('end 44')
pipe.q.put('open 45')
part('44','stale')
part('45','next')
pipe.q.put('end 45')
resume=waitfor('idle')
assert sum(x.startswith('audio ') for x in resume)==1,resume
print('stream cut, late chunk rejection and new stream OK')
pipe.q.put(None)
thread.join(4)
assert not thread.is_alive()
print('queue passed: 1 of 6 dispatched before interrupt; next reply finished')
