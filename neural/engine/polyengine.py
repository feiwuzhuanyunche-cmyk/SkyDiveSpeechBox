import sys,os,re,random,unicodedata
from paths import active_profile, read_config, environment, STYLES, GPT, VQ, BERT

def split_text(text):
 text=unicodedata.normalize('NFKC',text).strip()
 for k,v in [('Skydive','斯凯戴夫'),('Codex','扣得克斯'),('ChatGPT','恰特吉皮提'),('Windows','温多斯'),('AI','诶爱')]:
  text=re.sub(r'(?<![a-zA-Z])'+k+r'(?![a-zA-Z])',v,text,flags=re.I)
 if re.search('[a-zA-Z]',text):raise ValueError('请把英文换成中文或谐音，再试一次。')
 text=re.sub(r'[\r\n]+','。',text)
 text=re.sub(r'[、；;：:—…]+','，',text)
 text=re.sub(r'(?<!\d)\.|\.(?!\d)','。',text)
 text=re.sub(r'[。？！?!，,]+',lambda m:m[0][0],text)
 if not re.search('[一-鿿0-9]',text):raise ValueError('请先输入中文台词。')
 if len(text)>600:raise ValueError('这段超过 600 字，请分几次生成。')
 parts=[]
 for bit in re.findall('[^。！？!?]+[。！？!?]?',text):
  bit=bit.strip(' ，,')
  if not re.search('[一-鿿0-9]',bit):continue
  while len(bit)>37:
   n=max(bit.rfind(',',10,36),bit.rfind('，',10,36),bit.rfind(' ',10,36))
   if n<10:n=32
   parts.append(bit[:n]+'，');bit=bit[n:].lstrip(' ，,')
  if bit:parts.append(bit if bit[-1] in '。！？!?' else bit+'。')
 joined=[]
 for p in parts:
  if joined and (len(joined[-1])<7 or len(p)<5) and len(joined[-1]+p)<=30:joined[-1]+=p
  else:joined.append(p)
 if not joined:raise ValueError('请先输入中文台词。')
 return joined
class Engine:
 def __init__(self):
  global torch,np,sf,chinese,cleaned_text_to_sequence
  environment()
  import torch,numpy as np,soundfile as sf
  import jieba,jieba.posseg
  sys.modules['jieba_fast']=jieba;sys.modules['jieba_fast.posseg']=jieba.posseg
  from transformers import BertForMaskedLM,BertTokenizerFast
  from AR.models.t2s_model import Text2SemanticDecoder
  from module.models import SynthesizerTrn
  from text import chinese,cleaned_text_to_sequence
  torch.set_num_threads(4)
  torch.backends.cuda.matmul.allow_tf32=True
  torch.backends.cudnn.allow_tf32=True
  self.device='cuda' if torch.cuda.is_available() and torch.cuda.mem_get_info()[0]>1950*1024**2 else 'cpu'
  def read(p):return torch.load(p,map_location='cpu',weights_only=True)
  r=BERT
  self.tok=BertTokenizerFast(tokenizer_file=str(r/'tokenizer.json'))
  self.bert=BertForMaskedLM.from_pretrained(r,local_files_only=True).eval()
  folder=active_profile()
  cfg=read_config(folder)
  self.presets={name:(idx[0],idx,float(cfg["temperature"])) for name,idx in cfg["refs"].items()}
  self.speed=float(cfg["speed"])
  if set(self.presets)!=set(STYLES) or not .65<=self.speed<=1.5 or not .1<=float(cfg["temperature"])<=1.5:
   raise ValueError("Invalid voice configuration")
  run=cfg["run"]
  if run and not re.fullmatch(r"[a-zA-Z0-9_-]+",run): raise ValueError("Invalid run")
  g=read(GPT)
  self.gpt=Text2SemanticDecoder(config=g['config'],top_k=3)
  self.gpt.load_state_dict(read(folder/run/'gpt.pt')['state'] if run else {k[6:]:v for k,v in g['weight'].items() if k.startswith('model.')})
  self.gpt.eval().to(self.device);del g
  b=read(VQ);c=b['config'];d=c['data']
  c['model'].update(version='v2',semantic_frame_rate='25hz',freeze_quantizer=True)
  self.vq=SynthesizerTrn(d['filter_length']//2+1,32,n_speakers=d['n_speakers'],**c['model'])
  self.vq.load_state_dict(read(folder/run/'sovits.pt')['state'] if run else b['weight'])
  del self.vq.enc_q
  self.vq.eval().to(self.device);del b
  self.bank={}
  for _,refs,_ in self.presets.values():
   for i in refs:
    if i in self.bank:continue
    featuredir=folder/'features'
    self.bank[i]={k:v.to(self.device) for k,v in read(featuredir/f'{int(i)}.pt').items() if k in ('spec','codes','ids','feat')}
 def zh(self,line):
  t=chinese.text_normalize(line)
  try:
   ph,num=chinese.g2p(t)
   ids=torch.LongTensor(cleaned_text_to_sequence(ph,'v2')).to(self.device)[None]
  except (AssertionError,KeyError,ValueError) as e:raise ValueError('有生僻字或符号无法读出，请换一种写法。') from e
  if ids.shape[-1]<=1:raise ValueError('这句话没有可朗读的汉字。')
  f=self.bert(**self.tok(t,return_tensors='pt'),output_hidden_states=True).hidden_states[-3][0,1:-1]
  feat=torch.repeat_interleave(f,torch.tensor(num),dim=0).T[None].to(self.device)
  return ids,feat
 def segment(self,line,mode,speed,seed):
  ref,refs,temp=self.presets[mode];b=self.bank[ref]
  if re.search('[A-Za-zぁ-ヿ]',line):
   from lingua import parts
   pieces=[]
   for ph,zh in parts(line):
    if zh:pieces.append(self.zh(zh))
    elif ph:pieces.append((torch.LongTensor(cleaned_text_to_sequence(ph,'v2')).to(self.device)[None],torch.zeros(1,1024,len(ph),device=self.device)))
   if not pieces:raise ValueError('no speech')
   ids=torch.cat([x for x,y in pieces],1)
   feat=torch.cat([y for x,y in pieces],2)
   t='x'*max(4,ids.shape[-1]//2)
  else:
   ids,feat=self.zh(line)
   t=chinese.text_normalize(line)
  phones=torch.cat([b['ids'],ids],1)
  bert=torch.cat([b['feat'],feat],2)
  codes=b['codes'];lens=torch.tensor([phones.size(-1)],device=self.device)
  for n in range(2):
   torch.manual_seed(seed+n)
   limit=max(105,min(495,14*len(t)+45))
   sem,_=self.gpt.infer_panel(phones,lens,codes,bert,top_k=12,top_p=1.,temperature=temp,early_stop_num=limit)
   seq=sem[:,codes.size(1):]
   if max(8,len(t)*2)<seq.size(1)<limit:break
  else:raise ValueError('这一句生成不完整，请加上逗号分开，或换个语气重试。')
  x=self.vq.decode(seq.unsqueeze(0),ids,[self.bank[j]['spec'] for j in refs],noise_scale=.39,speed=speed*self.speed)[0,0].cpu().numpy()
  level=np.sqrt(np.mean(x[:len(x)//320*320].reshape(-1,320)**2,axis=1))
  idx=np.flatnonzero(level>max(.0005,level.max()*.055))
  if not idx.size or not np.all(np.isfinite(x)):raise ValueError('未能合成，请换一版。')
  x=x[max(0,idx[0]-13)*320:(idx[-1]+14)*320].copy()
  x[:160]*=np.linspace(0,1,160);x[-200:]*=np.linspace(1,0,200)
  return x*min(.92/abs(x).max(),.084/(np.mean(x*x)**.5))
 def render(self,text,mode,speed,path,seed=None,progress=lambda i,n:None):
  chunks=split_text(text)
  if seed is None:seed=random.randrange(1000000)
  with torch.no_grad():
   y=[np.zeros(2400)]
   for j,line in enumerate(chunks):
    progress(j+1,len(chunks))
    y.extend([self.segment(line,mode,speed,seed+j),np.zeros(4480 if line.endswith('，') else 7840)])
   x=np.concatenate(y)
   sf.write(str(path),x,32000,subtype='PCM_16')
  return len(x)/32000
