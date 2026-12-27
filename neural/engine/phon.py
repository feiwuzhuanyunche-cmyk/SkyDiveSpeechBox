import re,random,time
from pathlib import Path
import torch,torch.nn as nn
from functools import lru_cache
from paths import DATA as D, GSV
alphabet=" ABCDEFGHIJKLMNOPQRSTUVWXYZ'-"
@lru_cache(None)
def lexicon():
    out={}
    for line in (GSV/'GPT_SoVITS/text/cmudict-fast.rep').read_text('latin1').splitlines():
        if not line.strip():continue
        w,*ph=line.split()
        if ph and re.fullmatch("[A-Z][A-Z'-]*",w):out.setdefault(w,ph)
    return out
class G2P(nn.Module):
    def __init__(self,k):
        super().__init__()
        self.emb=nn.Embedding(len(alphabet),64,padding_idx=0)
        self.gru=nn.GRU(64,128,2,batch_first=True,bidirectional=True,dropout=.12)
        self.out=nn.Linear(256,k*2)
    def forward(self,x):
        y,_=self.gru(self.emb(x))
        return self.out(y).reshape(len(x),x.size(1)*2,-1)
def enc(w):return [alphabet.index(c) for c in w]+[0]*max(0,23-len(w))
@lru_cache(None)
def trained():
    data=torch.load(D/'english-g2p.pt',weights_only=True,map_location='cpu')
    net=G2P(len(data['vocab']));net.load_state_dict(data['model']);return net.eval(),data['vocab']
def predict(w):
    if len(w)>22 or not (D/'english-g2p.pt').is_file():return []
    net,voc=trained()
    with torch.no_grad():
        idx=net(torch.tensor([enc(w)]))[0].argmax(-1)[:len(w)*2].unique_consecutive()
    return [voc[i] for i in idx.tolist() if i]
def train():
    start=time.time()
    torch.set_num_threads(3);torch.manual_seed(82);random.seed(82)
    vocab=['_']+sorted({i for a in lexicon().values() for i in a})
    words=[w for w,p in lexicon().items() if 2<=len(w)<=22 and len(p)<=len(w)*2]
    random.shuffle(words);n=len(words)
    print(n,vocab,flush=True)
    x=torch.tensor([enc(w) for w in words],device='cuda')
    ts=[[vocab.index(p) for p in lexicon()[w]] for w in words]
    y=nn.utils.rnn.pad_sequence([torch.tensor(a) for a in ts],batch_first=True).cuda()
    xl=torch.tensor([2*len(w) for w in words])
    yl=torch.tensor(list(map(len,ts)))
    net=G2P(len(vocab)).cuda()
    opt=torch.optim.AdamW(net.parameters(),lr=.003,fused=True)
    lossf=nn.CTCLoss(zero_infinity=True)
    best=1e8
    for ep in range(1,13):
        if ep==9:opt.param_groups[0]['lr']=.001
        net.train()
        for step,ii in enumerate((torch.randperm(n-1600)+1600).split(512)):
            jj=ii.cuda()
            opt.zero_grad(set_to_none=True)
            o=net(x[jj]).log_softmax(-1).transpose(0,1)
            loss=lossf(o,y[jj],xl[ii],yl[ii])
            loss.backward()
            nn.utils.clip_grad_norm_(net.parameters(),2.)
            opt.step()
        net.eval()
        with torch.no_grad():
            p=net(x[:1600]).argmax(-1).cpu()
            good=sum([v for v in row[:xl[i]].unique_consecutive().tolist() if v]==ts[i] for i,row in enumerate(p))
        print(ep,round(time.time()-start,1),round(loss.item(),4),good,flush=True)
        if 1600-good<best:
            torch.save({'model':net.state_dict(),'vocab':vocab,'epoch':ep,'valid':good},D/'english-g2p-new.pt')
            (D/'english-g2p-new.pt').replace(D/'english-g2p.pt')
            best=1600-good
if __name__=='__main__':train()
