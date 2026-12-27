import re,unicodedata
from phon import lexicon,predict
from text.symbols2 import symbols
abc="EY1|B IY1|S IY1|D IY1|IY1|EH1 F|JH IY1|EY1 CH|AY1|JH EY1|K EY1|EH1 L|EH1 M|EH1 N|OW1|P IY1|K Y UW1|AA1 R|EH1 S|T IY1|Y UW1|V IY1|D AH1 B AH0 L Y UW0|EH1 K S|W AY1|Z IY1".split('|')
special={'SKYDIVE':'S K AY1 D AY2 V','CHATGPT':'CH AE1 T JH IY1 P IY1 T IY1','OPENAI':'OW1 P AH0 N EY1 AY1','CODEX':'K OW1 D EH0 K S','HELLO':'HH AH0 L OW1','I':'AY1'}
def english(s):
    ph=[]
    for w in re.findall("[A-Za-z]+(?:'[A-Za-z]+)*|[0-9]|[!?,.-]",s):
        if w in '!?,.-':ph.append(w);continue
        if w.isdigit():w='zero one two three four five six seven eight nine'.split()[int(w)]
        u=w.upper()
        if u in special:p=special[u].split()
        elif w.isupper() and len(w)<=4 and u not in {'THE','YOU','OK','AND'}:p=[]
        else:p=lexicon().get(u) or predict(u)
        if not p or not all(i in symbols for i in p):p=[i for c in u if c.isalpha() for i in abc[ord(c)-65].split()]
        ph.extend(p)
    return ph
kana={'ん':'N','っ':'cl','を':'o','ゔ':'v u','わ':'w a','や':'y a','ゆ':'y u','よ':'y o'}
for c,chars in zip(['','k','g','s','z','t','d','n','h','b','p','m','r'],['あいうえお','かきくけこ','がぎぐげご','さしすせそ','ざじずぜぞ','たちつてと','だぢづでど','なにぬねの','はひふへほ','ばびぶべぼ','ぱぴぷぺぽ','まみむめも','らりるれろ']):
    for key,v in zip(chars,'aiueo'):kana[key]=(c+' '+v).strip()
kana.update(dict(zip('しじちぢつづふ',['sh i','j i','ch i','j i','ts u','z u','f u'])))
def japanese(s):
    out=[]
    for ch in s.replace('きょうは','きょうわ').replace('こんにちは','こんにちわ').replace('こんばんは','こんばんわ'):
        if 'ァ'<=ch<='ヶ':ch=chr(ord(ch)-96)
        if ch in kana:out+=kana[ch].split()
        elif ch=='ー' and out and out[-1] in 'aiueo':out.append(out[-1])
        elif ch in 'ゃゅょぁぃぅぇぉ':
            if out and out[-1] in 'aiueo':out.pop()
            if ch in 'ゃゅょ':
                if out and out[-1] in ('k','g','n','h','b','p','m','r','d'):out[-1]+='y'
                elif not out or out[-1] not in ('j','sh','ch'):out.append('y')
            out.append('auoaiueo'['ゃゅょぁぃぅぇぉ'.index(ch)])
        elif ch in '!?,.':out.append(ch)
    return out
def parts(s):
    s=unicodedata.normalize('NFKC',s).replace('’',"'").replace('。','.').replace('、',',')
    if re.search('[ぁ-ヿ]',s) and re.search('[一-鿿]',s):raise ValueError('Use kana for Japanese')
    for m in re.finditer(r"[A-Za-z][A-Za-z'0-9 ,.!?-]*|[ぁ-ヿ][ぁ-ヿ ,.!?-]*|[一-鿿0-9][一-鿿0-9 ,.!?-]*",s):
        t=m[0].strip()
        if t[0].isascii() and t[0].isalpha():yield english(t),None
        elif 'ぁ'<=t[0]<='ヿ':yield japanese(t),None
        else:yield None,t
