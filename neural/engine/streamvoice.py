import sys, os, queue, threading, time, io, re, ctypes
from pathlib import Path
control=sys.stdout
if __name__=="__main__":
    sys.stdout=sys.stderr=open(os.devnull,"w")
sys.path.insert(0,str(Path(__file__).resolve().parent))
from polyengine import Engine,split_text
import soundfile as sf
import numpy as np
import winsound
output_lock=threading.Lock()
def status(s):
    with output_lock:
        if control: print(s,file=control,flush=True)
def clean(t):
    t=re.sub(r'\x60+[^\x60]*\x60+', ' ',t)
    t=re.sub(r'\[([^\]]+)\]\([^\)]*\)', r'\1',t)
    t=re.sub(r'https?://[^\s，。！？]+','链接',t,flags=re.I)
    t=re.sub(r'[a-zA-Z0-9_.+-]+@[a-zA-Z0-9.-]+','邮箱地址',t)
    t=re.sub(r'\b(?:sk-|ghp_|eyJ)[a-zA-Z0-9._-]{10,}',' ',t)
    t=re.sub(r'\d{6,}','一串数字',t)
    t=re.sub("[^一-鿿ぁ-ヿA-Za-z0-9，。？！；：,.!?、…’' -]"," ",t)
    t=re.sub(r"\s+"," ",t.strip()).strip('，,')
    if not re.search('[一-鿿A-Za-zぁ-ヿ]',t):return ''
    return t[:596]+('。' if len(t)>596 else '')
def parse(t,mode):
    style=['日常','轻快','轻柔','活泼'][int(mode)]
    m=re.match(r'【(日常|轻快|轻柔|活泼|哼唱|简谱)】',t)
    if m:style=m[1];t=t[m.end():].strip()
    if style in ['简谱','哼唱']:return style,t
    return style,clean(t)
import base64
def phrases(text):
    if re.search('[A-Za-zぁ-ヿ]',text):
        for p in re.findall('[^。！？!?.]+[。！？!?.]?',text):
            p=p.strip()
            while p:
                n=58 if not re.search('[一-鿿ぁ-ヿ]',p) else 30
                if len(p)>n:
                    cut=max(p.rfind(c,n//3,n) for c in ' ,，、')
                    if cut>0:n=cut+1
                bit=p[:n].strip()
                if re.search('[一-鿿A-Za-zぁ-ヿ]',bit):yield bit if bit[-1] in '.!?,，。！？' else bit+'.'
                p=p[n:].strip()
        return
    for part in split_text(text):
        # Only use existing punctuation so that names and numbers stay intact.
        while len(part)>15:
            cut=re.search(r'(?<=.)(?:[，,。！？!?])',part[4:19])
            if not cut:break
            j=4+cut.end()
            if len(part)-j<5 or not re.search('[一-鿿]',part[j:]):break
            yield part[:j]
            part=part[j:]
        yield part

def wav(y,part):
    strong=np.flatnonzero(np.abs(y)>.005)
    if len(strong):
        y=y[max(0,strong[0]-1120):strong[-1]+2080].copy()
        y[:96]*=np.linspace(0,1,96)
        y[-96:]*=np.linspace(1,0,96)
    pause=1280 if part[-1] in '，,' else 3680
    with io.BytesIO() as f:
        sf.write(f,np.pad(y,(0,pause)),32000,format='WAV',subtype='PCM_16')
        return f.getvalue()

def prepare():
    status('loading')
    engine=Engine()
    import torch
    fast=False
    if engine.device=='cuda':
        try:
            from fastvoice import install
            fast=install(engine)
        except Exception as exc:
            status('fallback '+type(exc).__name__)
            engine=Engine()
    with torch.no_grad():
        for n,line in enumerate(['好呀，我在听。','我们现在就试试看吧！','你今天过得怎么样？']):
            engine.segment(line,'日常',1.,7091+n)
            if engine.device!='cuda':break
    if engine.device=='cuda':torch.cuda.empty_cache()
    return engine,fast

def run():
    # One producer owns the GPU and a separate consumer owns the audio device.
    engine,fast=prepare()
    import torch
    jobs=queue.Queue()
    audio=queue.Queue(maxsize=2)
    done=threading.Event()
    generation=0
    simulate='--simulate' in sys.argv
    test='--test' in sys.argv
    from ear import Ear
    ear=Ear(status)
    from duck import play,Gate
    meter_level=0.
    serial=threading.Lock()
    # Only an explicit open can create a stream. A late part must never
    # inherit the new playback generation after a microphone interruption.
    active=None
    def interrupt(gen):
        nonlocal generation,active
        with serial:
            if gen!=generation:return
            generation+=1
            if active is not None:status('cut '+active)
            active=None
            status('barge')
            status('idle')
    def receive():
        nonlocal generation,meter_level,active
        try:
            for line in sys.stdin:
                line=line.strip()
                if line in ('listen-on','listen-off'):
                    if not (test or simulate):ear.enable(line=='listen-on')
                elif line.startswith('meter '):
                    if not (test or simulate):meter_level=float(line.split()[1])
                elif line.startswith('open '):
                    with serial:
                        generation+=1
                        active=line[5:]
                elif line.startswith('part '):
                    _,token,body=line.split(' ',2)
                    with serial:
                        if token==active:jobs.put((generation,body,True))
                elif line.startswith('end '):
                    with serial:
                        if line[4:]==active:
                            active=None
                            jobs.put((generation,None,True))
                elif line=='stop':
                    with serial:
                        generation+=1
                        active=None
                    if not (test or simulate):
                        try:winsound.PlaySound(None,0)
                        except RuntimeError:pass
                    status('idle')
                elif line:jobs.put((generation,line,False))
        finally:
            generation+=1
            ear.enable(False)
            done.set()
            jobs.put(None)
            if not (test or simulate):
                try:winsound.PlaySound(None,0)
                except RuntimeError:pass
    def playback():
        gate=None
        current=None
        while True:
            item=audio.get()
            if item is None:return
            gen,data=item
            if gen!=generation or done.is_set():continue
            if isinstance(data,str):
                gate=None
                status(data)
                continue
            status('audio '+str(len(data)))
            if test:continue
            ear.speaking=True
            try:
                if simulate:
                    deadline=time.monotonic()+(len(data)-44)/64000
                    while gen==generation and time.monotonic()<deadline and not done.wait(.01):pass
                elif gen==generation:
                    if gen!=current or gate is None:
                        current=gen
                        gate=Gate(meter_level)
                    if play(data,lambda:gen!=generation or done.is_set(),
                            lambda:meter_level>0 and not done.is_set(),status,lambda:meter_level,gate):
                        interrupt(gen)
                        gate=None
            except Exception:
                if gen==generation:status('error playback')
            finally:
                ear.until=time.monotonic()+.22
                ear.speaking=False
    player=threading.Thread(target=playback,daemon=True)
    player.start()
    threading.Thread(target=receive,daemon=True).start()
    status('ready '+('fast ' if fast else '')+engine.device)
    with torch.no_grad():
        while not done.is_set():
            item=jobs.get()
            if item is None:break
            gen,line,stream=item
            if gen!=generation:continue
            if line is None:
                audio.put((gen,'idle'))
                continue
            try:
                mode,raw=line.split(' ',1)
                style,text=parse(base64.b64decode(raw).decode('utf8'),mode)
                if style in ('哼唱','简谱'):
                    from melody import score
                    from hum import perform
                    from pitch import extract
                    status('synth')
                    try:
                        if style=='哼唱':
                            notes=extract(ear.sample())
                            if not ear.cancel or ear.cancel.is_set():raise ValueError('off')
                        else:notes=score(text)
                        y=perform(notes)
                        if gen==generation:
                            audio.put((gen,wav(y,'。')))
                            audio.put((gen,'idle'))
                            status('result tune') if gen==generation else None
                        continue
                    except ValueError:
                        status('result unclear')
                        text='没听清旋律，能再放一小段吗？' if style=='哼唱' else '这段简谱没看懂，请把每个音分开。'
                        if style=='哼唱' and (not ear.cancel or ear.cancel.is_set()):text='播放声暂存还没开启哦。'
                        style='轻柔'
                if re.search('[ぁ-ヿ]',text) and re.search('[一-鿿]',text):
                    status('result kana')
                    style,text='轻柔','日语请只用假名发给我哦。'
                if not text:
                    status('skip')
                    continue
                status('synth')
                for part in phrases(text):
                    if gen!=generation:break
                    y=engine.segment(part,style,1.0,int.from_bytes(os.urandom(3),'little'))
                    if gen!=generation:break
                    data=wav(y,part)
                    if simulate:status('generated '+str(len(data)))
                    audio.put((gen,data))
                if not stream:audio.put((gen,'idle'))
            except Exception as exc:
                audio.put((gen,'error '+type(exc).__name__))
    audio.put(None)
    player.join(1)

if __name__=='__main__':
    try:run()
    except Exception as exc:
        status('failed '+type(exc).__name__)
        if '--simulate' in sys.argv or '--test' in sys.argv:
            import traceback
            traceback.print_exc(file=control)
