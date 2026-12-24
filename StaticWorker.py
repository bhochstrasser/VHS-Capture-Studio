"""Cache original audio features only. All times relative to the first audio sample."""
import sys, subprocess, os, tempfile
import numpy as np
from numpy.lib.stride_tricks import sliding_window_view

def analyze(ff, path):
    blocks=[]
    with subprocess.Popen([ff,'-nostdin','-v','error','-xerror','-i',path,'-map','0:a:0',
                           '-ac','1','-ar','16000','-f','f32le','pipe:1'],stdout=subprocess.PIPE) as proc:
        try:
            while data:=proc.stdout.read(800*4*200):
                x=np.frombuffer(data,'<f4')
                x=x[:len(x)//800*800].reshape(-1,800)
                if not len(x): break
                x=x-x.mean(axis=1,keepdims=True)
                level=10*np.log10((x*x).mean(axis=1)+1e-12)
                p=abs(np.fft.rfft(x*np.hanning(800)))[:,10:370]**2+1e-15
                bands=p.reshape(-1,18,20).mean(axis=2)
                flat=np.exp(np.log(bands).mean(axis=1))/bands.mean(axis=1)
                high=bands[:,8:].sum(axis=1)/bands.sum(axis=1)
                blocks.append(np.column_stack((level,flat,high)))
                print('P',len(blocks)*10,flush=True)
        finally:
            proc.stdout.close()
        if proc.wait() or not blocks: raise RuntimeError('Audio scan failed')
    return np.round(np.vstack(blocks),4)

def detect(x,sensitivity=1,minimum=1000):
    if len(x)<10: return
    d,b,h=x.T
    w=lambda a:sliding_window_view(a,10)
    level=w(d).mean(1)
    spread=w(d).std(1)
    flat=w(b).mean(1)
    delta=[.035,0,-.035][sensitivity]
    narrow=(spread<1.25)&(flat>.38+delta)&(w(h).mean(1)<.19)&(w(b).std(1)<.065)&((level<-35)|(spread<.75))
    broad=(flat>.60+delta)&(spread<1.5)&(level>-55)
    ids=np.flatnonzero(np.convolve(narrow|broad,np.ones(10)))
    for group in np.split(ids,np.flatnonzero(np.diff(ids)>6)+1):
        if len(group)*50>=minimum:
            yield int(group[0])*50,int(group[-1]+1)*50

if __name__=='__main__':
    ff,path,cache,force,sensitivity,minimum=sys.argv[1:]
    try:
        if int(force): raise ValueError()
        x=np.load(cache,allow_pickle=False)
        if x.ndim!=2 or x.shape[1]!=3: raise ValueError()
        print('Cached')
    except (ValueError,OSError,EOFError):
        x=analyze(ff,path)
        os.makedirs(os.path.dirname(cache),exist_ok=True)
        with tempfile.NamedTemporaryFile(dir=os.path.dirname(cache),delete=False) as tmp:
            np.save(tmp,x)
        os.replace(tmp.name,cache)
    for start,end in detect(x,int(sensitivity),int(minimum)): print('Hit',start,end)
