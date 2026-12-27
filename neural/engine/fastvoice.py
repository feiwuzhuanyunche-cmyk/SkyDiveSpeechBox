"""Single-stream GPT-SoVITS decoder for local conversation. Keep the original model as fallback."""
import torch
from torch.nn import functional as F

class Step:
    def __init__(self,model):
        self.model=model
        from types import SimpleNamespace
        self.blocks=[]
        for orig in model.t2s_transformer.blocks:
            fields={key:getattr(orig,key).half() for key in ('qkv_w','qkv_b','out_w','out_b','norm_w1','norm_w2','norm_b1','norm_b2')}
            fields['mlp']=SimpleNamespace(**{key:getattr(orig.mlp,key).half() for key in ('w1','w2','b1','b2')})
            self.blocks.append(SimpleNamespace(hidden_dim=orig.hidden_dim,num_heads=orig.num_heads,norm_eps1=orig.norm_eps1,norm_eps2=orig.norm_eps2,**fields))
        self.cap=768
        b=self.blocks[0]
        self.d=b.hidden_dim
        self.h=b.num_heads
        self.cache=torch.zeros(2,len(self.blocks),1,self.cap,self.d,device='cuda',dtype=b.qkv_w.dtype)
        self.x=self.cache.new_zeros(1,1,self.d)
        self.pos=torch.zeros(1,dtype=torch.long,device='cuda')
        self.cols=torch.arange(self.cap,device='cuda')
        self.buf=torch.zeros(1,self.cap,dtype=torch.long,device='cuda')
        self.seen=torch.zeros(1,model.EOS+1,dtype=torch.bool,device='cuda')
        self.idx=self.pos.clone()
        self.prefix=self.pos.clone()
        self.ends=torch.zeros(self.cap,dtype=torch.bool,device='cuda')
        self.temp=self.x.new_ones(1)
        self.pe=model.ar_audio_position.pe.to(device='cuda')
        stream=torch.cuda.Stream()
        stream.wait_stream(torch.cuda.current_stream())
        with torch.cuda.stream(stream):
            for _ in range(3): self.forward()
        torch.cuda.current_stream().wait_stream(stream)
        self.graph=torch.cuda.CUDAGraph()
        with torch.cuda.graph(self.graph,stream=stream):
            self.out=self.forward()
        self.original=model.infer_panel

    def forward(self):
        m=self.model
        t=self.buf.index_select(1,self.idx)
        emb=m.ar_audio_embedding(t)
        x=emb*m.ar_audio_position.x_scale+m.ar_audio_position.alpha*self.pe.index_select(1,self.idx)
        x=x.half()
        allowed=(self.cols<=self.pos).view(1,1,1,-1)
        for i,b in enumerate(self.blocks):
            q,k,v=F.linear(x,b.qkv_w,b.qkv_b).chunk(3,-1)
            keys=self.cache[0,i]
            values=self.cache[1,i]
            keys.index_copy_(1,self.pos,k)
            values.index_copy_(1,self.pos,v)
            q=q.view(1,1,self.h,-1).transpose(1,2)
            keys=keys.view(1,self.cap,self.h,-1).transpose(1,2)
            values=values.view(1,self.cap,self.h,-1).transpose(1,2)
            a=F.scaled_dot_product_attention(q,keys,values,allowed)
            x=x+F.linear(a.reshape(1,1,-1),b.out_w,b.out_b)
            x=F.layer_norm(x,[self.d],b.norm_w1,b.norm_b1,b.norm_eps1)
            m=b.mlp
            x=x+F.linear(F.relu(F.linear(x,m.w1,m.b1)),m.w2,m.b2)
            x=F.layer_norm(x,[self.d],b.norm_w2,b.norm_b2,b.norm_eps2)
        self.idx.add_(1)
        self.pos.add_(1)
        return self.sample(self.model.ar_predict_layer(x[:,-1].float()))

    def sample(self, logits):
        logits[:,-1].masked_fill_(self.idx-self.prefix<11,float('-inf'))
        logits=torch.where(self.seen,torch.where(logits<0,logits*1.35,logits/1.35),logits)
        best=logits.argmax(-1)
        logits=logits/self.temp
        cutoff=logits.topk(12).values[:,-1:]
        probs=logits.masked_fill(logits<cutoff,float('-inf')).softmax(-1)
        tok=(probs/torch.empty_like(probs).exponential_(1)).argmax(-1,keepdim=True)
        self.seen.scatter_(1,tok,True)
        self.buf.index_copy_(1,self.idx,tok)
        self.ends.index_copy_(0,self.idx,(best==self.model.EOS)|(tok[0]==self.model.EOS))
        return tok

    def infer(self,x,lens,codes,bert,**options):
        n=x.shape[1]+codes.shape[1]
        prefix=codes.shape[1]
        maxlen=options.get('early_stop_num',1500)
        if n+maxlen+8>=self.cap or maxlen+prefix+8>=self.pe.size(1):
            return self.original(x,lens,codes,bert,**options)
        m=self.model
        text=m.ar_text_position(m.ar_text_embedding(x)+m.bert_proj(bert.transpose(1,2)))
        audio=m.ar_audio_position(m.ar_audio_embedding(codes))
        pos=torch.cat((text,audio),1)
        mask=torch.ones(n,n,dtype=torch.bool,device=x.device).triu_(1)
        mask[:x.shape[1],:x.shape[1]]=False
        h,k,v=m.t2s_transformer.process_prompt(pos,mask[None,None].expand(1,m.num_head,n,n),None)
        torch.stack(k,out=self.cache[0,:,:,:n])
        torch.stack(v,out=self.cache[1,:,:,:n])
        self.buf[:,:prefix].copy_(codes)
        self.seen.zero_().scatter_(1,codes.long(),True)
        self.pos.fill_(n)
        self.prefix.fill_(prefix)
        self.idx.fill_(prefix)
        self.temp.fill_(options['temperature'])
        self.ends.zero_()
        self.sample(m.ar_predict_layer(h[:,-1]))
        for start in range(1,maxlen+1,6):
            for _ in range(6): self.graph.replay()
            flags=self.ends[prefix+start:prefix+start+6].tolist()
            if True in flags:
                size=min(maxlen,start+flags.index(True))
                return self.buf[:,:prefix+size].clone(),size
        return self.buf[:,:prefix+maxlen].clone(),maxlen

@torch.no_grad()
def install(engine):
    if engine.device!='cuda':return False
    runner=Step(engine.gpt)
    engine.gpt.infer_panel=runner.infer
    if torch.cuda.mem_get_info()[0]>2150*1024**2:
        encoder=engine.bert.bert
        encoder.encoder.layer=encoder.encoder.layer[:-2]
        encoder=encoder.eval().half().cuda()
        class Text:
            def __call__(self,output_hidden_states=True,**args):
                from types import SimpleNamespace
                y=encoder(**{k:v.cuda() for k,v in args.items()}).last_hidden_state
                return SimpleNamespace(hidden_states=(y.float().cpu(),None,None))
        engine.bert=Text()
    return True
