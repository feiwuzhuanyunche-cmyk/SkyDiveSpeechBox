import sys,time,os,json,gc,random,math
from pathlib import Path
import argparse
from paths import environment, profile, read_config, write_config, GPT, VQ, DISC
environment()
import numpy as np,torch,soundfile as sf
from torch.nn import functional as F
from AR.models.t2s_model import Text2SemanticDecoder
from module.models import SynthesizerTrn,MultiPeriodDiscriminator
from module.mel_processing import mel_spectrogram_torch,spec_to_mel_torch
from module.losses import kl_loss,generator_loss,discriminator_loss,feature_loss
from module.commons import slice_segments
import warnings
warnings.filterwarnings("ignore",category=FutureWarning)
torch.set_num_threads(4)
ap=argparse.ArgumentParser()
ap.add_argument("name")
ap.add_argument("--gpt-epochs",type=int,default=5)
ap.add_argument("--sovits-epochs",type=int,default=3)
ap.add_argument("--continue-from-current",action="store_true")
args=ap.parse_args()
if min(args.gpt_epochs,args.sovits_epochs)<1:ap.error("epochs must be positive")
folder=profile(args.name)
cfg=read_config(folder)
ref_ids=cfg['refs']['日常']
rows=cfg["rows"]
train=[r['i'] for r in rows if r['kind']=='train']
valid=[r['i'] for r in rows if r['kind']=='val']
if len(train)<2 or not valid:ap.error("需要至少 2 条 train 和 1 条 val")
if not torch.cuda.is_available():ap.error("微调需要 CUDA 版 PyTorch 和可用的 NVIDIA GPU")
device="cuda"
print(torch.cuda.get_device_name(0),flush=True)
torch.backends.cuda.matmul.allow_tf32=True
torch.backends.cudnn.allow_tf32=True
torch.manual_seed(186);random.seed(186)
stage=folder/time.strftime('run-%Y%m%d-%H%M%S')
stage.mkdir(exist_ok=False)
parent=cfg["run"] if args.continue_from_current else None
if args.continue_from_current and (not parent or Path(parent).name!=parent or not parent.startswith("run-")):
 ap.error("请先选择已有训练结果")
def load(p):
 return torch.load(p,map_location='cpu',weights_only=True)
def gptmodel():
 b=load(GPT)
 model=Text2SemanticDecoder(config=b['config'],top_k=3)
 model.load_state_dict({k[6:]:v for k,v in b['weight'].items() if k.startswith('model.')})
 return model.to(device)
def vqmodel():
 b=load(VQ)
 c=b['config'];d=c['data'];c['model'].update(version='v2',semantic_frame_rate='25hz',freeze_quantizer=True)
 model=SynthesizerTrn(d['filter_length']//2+1,32,n_speakers=d['n_speakers'],**c['model'])
 model.load_state_dict(b['weight'])
 return model.to(device)
def length(x):return torch.tensor([x.size(-1)],device=device)
# Keep the dataset on CPU. Only the current clip is moved to the GPU.
from functools import lru_cache
@lru_cache(maxsize=96)
def cpu_data(i):
 return load(folder/'features'/f'{i}.pt')
class Bank:
 def __getitem__(self,i):
  return {k:v.to(device) for k,v in cpu_data(i).items()}
bank=Bank()
def save(name,model,epoch):
 torch.save(dict(epoch=epoch,state={k:v.detach().cpu() for k,v in model.state_dict().items()}),stage/(name+'.pt'))
def write(phase,epoch,stats):
 print(phase,epoch,stats,flush=True)
 with (stage/'training.jsonl').open('a') as f:f.write(json.dumps(dict(phase=phase,epoch=epoch,**stats))+'\n')
def mem():return round(torch.cuda.max_memory_allocated()/1024**3,2)
def gpt_loss(m,b):
 ids=b['ids'];codes=b['codes']
 xy,mask,targets=m.make_input_data(ids,length(ids),codes,length(codes),b['feat'])
 dec,_=m.h((xy,None),mask=mask)
 logits=m.ar_predict_layer(dec[:,ids.shape[1]-1:])
 return F.cross_entropy(logits.transpose(1,2),targets)
def fit_gpt():
 m=gptmodel()
 if parent:m.load_state_dict(load(folder/parent/'gpt.pt')['state'])
 opt=torch.optim.AdamW(m.parameters(),lr=6e-6,betas=(.9,.98),weight_decay=.01)
 best=1e9;steps=0
 for epoch in range(0,args.gpt_epochs+1):
  losses=[]
  if epoch:
   m.train();random.shuffle(train)
   for j in range(0,len(train),3):
    opt.zero_grad(set_to_none=True);batch=train[j:j+3]
    for i in batch:
     loss=gpt_loss(m,bank[i])
     (loss/len(batch)).backward();losses.append(loss.item())
    torch.nn.utils.clip_grad_norm_(m.parameters(),1.,error_if_nonfinite=True)
    opt.step();steps+=1
  m.eval()
  with torch.no_grad():val=float(np.mean([gpt_loss(m,bank[i]).item() for i in valid]))
  write('gpt',epoch,dict(train=float(np.mean(losses)) if losses else None,validation=val,steps=steps,gpuGB=mem()))
  if epoch==0:base=val
  if epoch and val<best:
   best=val;save('gpt',m,epoch)
def mel(y):return mel_spectrogram_torch(y.squeeze(1),2048,128,32000,640,2048,0,None)
@torch.no_grad()
def evaluate(m):
 m.eval();scores=[]
 with torch.random.fork_rng(devices=[0]):
  torch.manual_seed(1001)
  for i in valid:
   b=bank[i]
   pred=m.decode(b['codes'].unsqueeze(0),b['ids'],[bank[j]['spec'] for j in ref_ids],noise_scale=.40)
   scores.append(F.l1_loss(mel(pred),mel(b['wav'])).item())
 return float(np.mean(scores))
def fit_vq():
 m=vqmodel()
 if parent:m.load_state_dict(load(folder/parent/'sovits.pt')['state'])
 d=MultiPeriodDiscriminator(version='v2')
 d.load_state_dict(load(DISC)['weight'])
 d=d.to(device)
 for block in [m.ssl_proj,m.quantizer]:block.requires_grad_(False)
 slow,fast=[],[]
 for n,v in m.named_parameters():
  if v.requires_grad:(slow if n.startswith(('enc_p.text_embedding','enc_p.encoder_text','enc_p.mrte')) else fast).append(v)
 opt=torch.optim.AdamW([dict(params=fast),dict(params=slow,lr=6e-6)],lr=1.6e-5,betas=(.8,.99),eps=1e-9)
 od=torch.optim.AdamW(d.parameters(),lr=1.2e-5,betas=(.8,.99),eps=1e-9)
 best=1e9;steps=0
 write('sovits',0,dict(validation=evaluate(m),steps=0,gpuGB=mem()))
 for epoch in range(1,args.sovits_epochs+1):
  m.train();d.train();random.shuffle(train);losses=[]
  for j in range(0,len(train),2):
   if j%60==0:print("acoustic",epoch,j,"/",len(train),flush=True)
   batch=train[j:j+2];opt.zero_grad(set_to_none=True);od.zero_grad(set_to_none=True)
   for i in batch:
    b=bank[i];ids=b['ids'];s=b['spec']
    out,commit,offset,_,mask,(_,zp,mp,lp,mq,lq),_=m(b['ssl'],s,length(s),ids,length(ids))
    target=slice_segments(b['wav'],offset*640,20480)
    d.requires_grad_(True)
    yr,yf,_,_=d(target,out.detach())
    dl=discriminator_loss(yr,yf)[0];(dl/len(batch)).backward()
    d.requires_grad_(False)
    _,yf,fr,ff=d(target,out)
    mel_target=slice_segments(spec_to_mel_torch(s,2048,128,32000,0,None),offset,32)
    mae=F.l1_loss(mel(out),mel_target)
    kl=kl_loss(zp,lq,mp,lp,mask)
    gl=generator_loss(yf)[0]+feature_loss(fr,ff)+45*mae+kl+commit
    (gl/len(batch)).backward()
    losses.append((mae.item(),kl.item(),gl.item(),dl.item()))
   d.requires_grad_(True)
   torch.nn.utils.clip_grad_norm_(m.parameters(),200.,error_if_nonfinite=True)
   torch.nn.utils.clip_grad_norm_(d.parameters(),100.,error_if_nonfinite=True)
   opt.step();od.step();steps+=1
  val=evaluate(m)
  write('sovits',epoch,dict(train_mae=float(np.mean(losses,axis=0)[0]),validation=val,steps=steps,gpuGB=mem()))
  if val<best:
   best=val;save('sovits',m,epoch)

if __name__=='__main__':
 fit_gpt()
 gc.collect()
 torch.cuda.empty_cache()
 fit_vq()
 for name in ("gpt","sovits"):
  obj=load(stage/(name+".pt"))
  if not all(torch.isfinite(v).all() for v in obj["state"].values()):
   raise ValueError("Nonfinite model weights")
 cfg["run"]=stage.name
 write_config(folder,cfg)
 print("已保存",stage.name)
