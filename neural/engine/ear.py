"""WASAPI shared-mode render loopback. No microphone path or file output."""
from ctypes import (c_void_p as P,c_uint32 as U,c_int64 as I,c_long,POINTER,WINFUNCTYPE,
                    cast,byref,string_at,windll,create_string_buffer)
import uuid,time,threading,collections,struct
import numpy as np
def guid(s):return create_string_buffer(uuid.UUID(s).bytes_le)
def call(obj,index,*types):
    v=cast(obj,POINTER(POINTER(P))).contents
    method=WINFUNCTYPE(c_long,P,*types)(v[index])
    def run(*args):
        ret=method(obj,*args)
        if ret<0:raise OSError(hex(ret&0xffffffff))
        return ret
    return run
class Ear:
    def __init__(self,status):
        self.status=status
        self.lock=threading.Lock()
        self.q=collections.deque()
        self.speaking=False
        self.until=0
        self.cancel=None
        self.thread=None
    def enable(self,on):
        if not on:
            if self.cancel:self.cancel.set()
            with self.lock:self.q.clear()
            self.status('ear off')
            return
        if self.cancel and not self.cancel.is_set():return
        self.cancel=threading.Event()
        self.thread=threading.Thread(target=self.worker,args=(self.cancel,),daemon=True)
        self.thread.start()
    def trim(self,now):
        while self.q and self.q[0][0]<=now-15:self.q.popleft()
    def sample(self):
        with self.lock:
            self.trim(time.monotonic())
            if not self.q:return None
            return np.concatenate([x for _,x in self.q])[-180000:]
    def worker(self,stop):
        ole=windll.ole32
        if ole.CoInitializeEx(None,0)<0:self.status('ear error');return
        try:
            while not stop.is_set():
                try:self.capture(stop,ole)
                except Exception:
                    if stop.is_set():break
                    with self.lock:self.q.clear()
                    self.status('ear error')
                    stop.wait(4)
        finally:ole.CoUninitialize()
    def capture(self,stop,ole):
        enum,endpoint,client,fmt,cap=P(),P(),P(),P(),P()
        started=False
        try:
            if ole.CoCreateInstance(guid('BCDE0395-E52F-467C-8E3D-C4579291692E'),None,1,guid('A95664D2-9614-4F35-A746-DE8DB63617E6'),byref(enum))<0:raise OSError()
            call(enum,4,U,U,P)(0,1,byref(endpoint)) # eRender, eMultimedia
            call(endpoint,3,P,U,P,P)(guid('1CB9AD4C-DBFA-4C32-B178-C2F568A703B2'),1,None,byref(client))
            call(client,8,P)(byref(fmt))
            tag,ch,sr,_,align,bits,extra=struct.unpack('<HHIIHHH',string_at(fmt,18))
            if tag==65534 and extra>=22:tag=struct.unpack_from('<I',string_at(fmt,40),24)[0]
            dtype={(3,32):'<f4',(1,16):'<i2',(1,32):'<i4'}.get((tag,bits))
            if not dtype or align!=ch*(bits//8) or not 1<=ch<=32:raise ValueError()
            call(client,3,U,U,I,I,P,P)(0,0x20000,1500000,0,fmt,None)
            call(client,14,P,P)(guid('C8ADBD64-E71E-48A0-A4DE-185C395CD317'),byref(cap))
            size=call(cap,5,P);read=call(cap,3,P,P,P,P,P);release=call(cap,4,U)
            if stop.is_set():return
            call(client,10)();started=True
            n,buf,flags=U(),P(),U()
            self.status('ear on')
            while not stop.wait(.014):
                with self.lock:self.trim(time.monotonic())
                while not stop.is_set():
                    size(byref(n))
                    if not n.value:break
                    read(byref(buf),byref(n),byref(flags),None,None)
                    try:
                        now=time.monotonic()
                        if self.speaking or now<self.until or not n.value:continue
                        if flags.value&2:y=np.zeros(n.value,np.float32)
                        else:
                            x=np.frombuffer(string_at(buf,n.value*align),dtype=dtype)
                            y=x.reshape(-1,ch).mean(axis=1,dtype=np.float32)
                            if tag==1:y/=2**(bits-1)
                        out=np.interp(np.arange(0,len(y),sr/12000),np.arange(len(y)),y).astype('float32')
                        with self.lock:
                            if not stop.is_set():self.q.append((now-len(y)/sr,out))
                        del y,out
                        x=None
                    finally:release(n.value)
        finally:
            if started:
                try:call(client,11)()
                except OSError:pass
            if fmt:ole.CoTaskMemFree(fmt)
            for obj in (cap,client,endpoint,enum):
                if obj:call(obj,2)()
