"""Exercise the real local model without playback, loopback or mic access."""
import queue,time,threading,subprocess,base64,sys
from pathlib import Path
p=subprocess.Popen([sys.executable,'-X','utf8','-u',str(Path(__file__).resolve().parents[1]/'engine/streamvoice.py'),'--test'],stdin=subprocess.PIPE,stdout=subprocess.PIPE,text=True)
q=queue.Queue()
def read():
    for line in p.stdout:q.put((time.perf_counter(),line.strip()))
    q.put((time.perf_counter(),'exit'))
threading.Thread(target=read,daemon=True).start()
def send(s):
    p.stdin.write(s+'\n');p.stdin.flush()
def collect(expected):
    log=[]
    while True:
        ts,line=q.get(timeout=70)
        if line.startswith(('exit','failed','error','skip')):raise ValueError(line)
        log.append((ts,line))
        if line.startswith(expected):return log
def enc(s):return '0 '+base64.b64encode(s.encode()).decode()
def run(stream,idx,delay):
    lines=['小猫推开了窗户。','窗外有一只蓝色的小鸟。','它们约好明天再见。']
    tag=str(idx)
    start=time.perf_counter()
    if stream:
        send('open '+tag)
        for i,s in enumerate(lines):
            if i:time.sleep(delay/2)
            send('part '+tag+' '+enc(s))
        sent=time.perf_counter()
        send('end '+tag)
    else:
        time.sleep(delay)
        sent=time.perf_counter()
        send(enc(''.join(lines)))
    result=collect('idle')
    audio=[t for t,s in result if s.startswith('audio ')]
    assert len(audio)==3,(audio,result)
    ms=round((audio[0]-start)*1000)
    print('stream',stream,'typing_ms',round((sent-start)*1000),'first_ms',ms,'before_end',audio[0]<sent,'clips',len(audio),flush=True)
    return ms
try:
    print(collect('ready')[-1][1],flush=True)
    a=run(False,1,1.10)
    b=run(True,2,1.10)
    c=run(True,3,0.)
    send('open 4')
    send('part 4 '+enc('这里是一句测试。'))
    send('stop')
    collect('idle')
    send('part 4 '+enc('这句不应该被播放。'))
    send('end 4')
    send('open 5')
    send('part 5 '+enc('欢迎回来。'))
    send('end 5')
    out=collect('idle')
    assert sum(x.startswith('audio ') for _,x in out)==1,out
    print('stale parts discarded, normal reply resumed. delta_ms',a-b)
finally:
    p.stdin.close()
    p.wait(timeout=18)
