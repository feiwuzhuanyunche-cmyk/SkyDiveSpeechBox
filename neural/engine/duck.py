"""Interruptible WinMM playback and optional endpoint meter (no input stream)."""
import ctypes as c,time,threading
from ear import P,U,call,guid
class Header(c.Structure):
    _fields_=[('data',P),('size',U),('recorded',U),('user',P),('flags',U),('loops',U),('next',P),('reserved',P)]
class Gate:
    """Count only time above threshold. Forget individual peaks immediately."""
    def __init__(self,threshold=.07):
        self.limit=threshold
        self.reset()
    def reset(self):
        from collections import deque
        self.votes=deque()
        self.last=None
        self.last_voice=None
        self.held=False
    def hit(self,value,at=None):
        t=time.monotonic() if at is None else at
        if self.last is not None and (t<self.last or t-self.last>.078):
            self.reset()
        dt=min(.023,t-self.last) if self.last is not None else 0.
        self.last=t
        if self.last_voice is None or t-self.last_voice>.064:
            self.held=False
        # After a clear onset, keep softer consonants. Do not keep raw levels.
        on=value>=self.limit*(.68 if self.held else 1.)
        cutoff=t-.190
        while self.votes and self.votes[0][0]<=cutoff:self.votes.popleft()
        if not on:return False
        self.last_voice=t
        self.held=True
        self.votes.append((t,dt))
        # Loud one-off clicks and two short taps should not stop a reply.
        return len(self.votes)>=7 and sum(min(span,end-cutoff) for end,span in self.votes)>=.104
class Meter:
    def __init__(self):
        self.refs=[];self.init=False
        ole=c.windll.ole32
        if ole.CoInitializeEx(None,0)<0:raise OSError()
        self.init=True
        try:
            enum,endpoint,meter=P(),P(),P()
            if ole.CoCreateInstance(guid('BCDE0395-E52F-467C-8E3D-C4579291692E'),None,1,guid('A95664D2-9614-4F35-A746-DE8DB63617E6'),c.byref(enum))<0:raise OSError()
            self.refs.append(enum)
            call(enum,4,U,U,P)(1,1,c.byref(endpoint))
            self.refs.append(endpoint)
            call(endpoint,3,P,U,P,P)(guid('C02216F6-8C67-4B5B-9D00-D008E73E0064'),1,None,c.byref(meter))
            self.refs.append(meter)
            self.read=call(meter,3,P)
        except Exception:
            self.close();raise
    def peak(self):
        val=c.c_float()
        self.read(c.byref(val))
        return val.value
    def close(self):
        for obj in reversed(self.refs):call(obj,2)()
        self.refs.clear()
        if self.init:c.windll.ole32.CoUninitialize();self.init=False
def play(data,cancelled,enabled,notify,threshold,gate=None):
    w=c.windll.winmm
    h=P()
    fmt=(c.c_ushort*9).from_buffer_copy(data[20:36]+b'\0\0')
    raw=c.create_string_buffer(data[44:])
    header=Header(c.addressof(raw),len(data)-44)
    ref=c.byref(header);size=c.sizeof(header)
    def check(n):
        if n:raise RuntimeError('audio device')
    check(w.waveOutOpen(c.byref(h),U(0xffffffff),c.byref(fmt),0,0,0))
    prepared=False;meter=None
    try:
        check(w.waveOutPrepareHeader(h,ref,size));prepared=True
        if cancelled():return False
        check(w.waveOutWrite(h,ref,size))
        timeout=time.monotonic()+len(data)/64000+3
        if gate is None:gate=Gate(threshold())
        retry=0.
        while not header.flags&1:
            if cancelled():return False
            if time.monotonic()>timeout:raise RuntimeError('timeout')
            if enabled():
                try:
                    if meter is None and time.monotonic()>=retry:
                        meter=Meter();notify('meter active')
                    if gate.limit!=threshold():
                        gate.reset();gate.limit=threshold()
                    if meter and not header.flags&1 and enabled() and not cancelled():
                        if gate.hit(meter.peak()):return True
                except Exception:
                    if meter:meter.close();meter=None
                    gate.reset();retry=time.monotonic()+.55
                    notify('meter unavailable')
            else:
                if meter:meter.close();meter=None;notify('meter off')
                gate.reset();retry=0.
            time.sleep(.012)
        return False
    finally:
        if prepared:
            w.waveOutReset(h)
            w.waveOutUnprepareHeader(h,ref,size)
        w.waveOutClose(h)
        if meter:meter.close();notify('meter off')
