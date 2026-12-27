using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;


static class Journal {
 static readonly object sync=new object();
 static readonly List<string> entries=new List<string>();
 static int next;
 public static int active=0;
 public static int Count{get{lock(sync)return entries.Count;}}
 public static int New(){return Interlocked.Increment(ref next);}
 public static void Add(int id,string message){
  lock(sync){
   entries.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"    "+(id==0?"":"#"+id+"    ")+message);
   if(entries.Count>40)entries.RemoveAt(40);
  }
 }
 public static string[] Lines(){lock(sync)return entries.ToArray();}
 public static string Latest(){lock(sync)return entries.Count==0?"还没有任务记录。":Regex.Replace(entries[0].Substring(8).Trim(),@"^#\d+\s*","");}
 public static void ShowLog(){
  using(var f=new Form{Text="任务回执 · 最近 40 条，仅本次运行",Width=670,Height=425,StartPosition=FormStartPosition.CenterScreen,TopMost=true}){
   var list=new ListBox{Dock=DockStyle.Fill,Font=new Font("Microsoft YaHei UI",10),HorizontalScrollbar=true};
   f.Controls.Add(list);
   using(var t=new System.Windows.Forms.Timer{Interval=600}){
    string previous=null;
    Action refresh=()=>{string[] lines=Lines();string now=String.Join("\n",lines);if(previous==now)return;previous=now;list.Items.Clear();list.Items.AddRange(lines);};
    refresh();t.Tick+=(o,e)=>refresh();t.Start();f.ShowDialog();
   }
  }
 }
}
public sealed class Notes {
 readonly string path;
 Dictionary<string,string> map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 public bool valid=true;
 public Notes(string file){
  path=file;
  try{
   if(File.Exists(path)){
    var bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
    foreach(string line in Encoding.UTF8.GetString(bytes).Split('\n')){
     if(line=="")continue;
     int i=line.IndexOf('=');
     map.Add(line.Substring(0,i),line.Substring(i+1));
    }
   }
  }catch{valid=false;}
 }
 public string Lookup(string key){string value;return map.TryGetValue(key,out value)?value:null;}
 public int Style(){
  int i=Array.IndexOf(new[]{"日常","轻快","轻柔","活泼"},Lookup("语气"));
  return i<0?Voice.mode:i;
 }
 public string Change(string key,string value){
  if(!valid)return "记忆无法解密，原文件保留。";
  if(!Regex.IsMatch(key,@"^[一-鿿a-zA-Z0-9_-]{1,16}$"))return "请给记忆一个简短的名字。";
  if(value==null&&Lookup(key)==null)return "没找到这一项。";
  if(value!=null){
   if(!Regex.IsMatch(value,@"^[一-鿿ぁ-ヿa-zA-Z0-9 ，。、！？,.!?_-]{1,60}$"))return "请用六十字以内的普通短句。";
   if(key=="语气"&&!Regex.IsMatch(value,"^(日常|轻快|轻柔|活泼)$"))return "可以选日常、轻快、轻柔或活泼。";
   if(map.Count>=50&&Lookup(key)==null)return "记忆已满，请先忘记一项。";
   if(Lookup(key)==value)return "这条我已经记住了。";
  }
  var copy=new Dictionary<string,string>(map,StringComparer.OrdinalIgnoreCase);
  if(value==null)copy.Remove(key);else copy[key]=value;
  string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   StringBuilder b=new StringBuilder();
   foreach(var item in copy)b.AppendLine(item.Key+"="+item.Value);
   var data=ProtectedData.Protect(Encoding.UTF8.GetBytes(b.ToString().Replace("\r","")),null,DataProtectionScope.CurrentUser);
   File.WriteAllBytes(tmp,data);
   if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
   map=copy;return value==null?"已忘记这一项。":"好，我记住了。";
  }catch{return "保存失败，原记忆没有变。";}
  finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
 }
 public string Recall(string key){
  if(!valid)return "记忆无法解密。";
  if(key=="")return map.Count==0?"还没有保存的偏好。":"记忆项目有"+String.Join("，",new List<string>(map.Keys).ToArray())+"。";
  string v=Lookup(key);return v==null?"没找到这一项。":key+"，"+v;
 }
 public void Manage(){
  using(var f=new Form{Text="本机记忆 · 仅保存明确要求记住的内容",Width=600,Height=370,TopMost=true,StartPosition=FormStartPosition.CenterScreen}){
   var list=new ListBox{Dock=DockStyle.Fill,Font=new Font("Microsoft YaHei UI",10),HorizontalScrollbar=true};
   var erase=new Button{Text="忘记选中项",Dock=DockStyle.Bottom,Height=44};
   Action reload=()=>{list.Items.Clear();foreach(var kv in map)list.Items.Add(kv.Key+" = "+kv.Value);erase.Enabled=map.Count>0;
      if(map.Count==0)list.Items.Add(valid?"暂无记忆。可在语音投递框输入【记住】语气=轻柔":"无法读取记忆文件。");};
   reload();
   erase.Click+=(o,e)=>{
    if(list.SelectedIndex<0)return;
    string key=list.SelectedItem.ToString().Split('=')[0].Trim();
    if(MessageBox.Show(f,"忘记「"+key+"」？","本地记忆",MessageBoxButtons.YesNo)==DialogResult.Yes){Voice.receipt=Change(key,null);reload();}
   };
   f.Controls.Add(list);f.Controls.Add(erase);f.ShowDialog();
  }
 }
}

public static class Voice {
 static readonly object gate=new object();
 static Process child;
 static DateTime last=DateTime.MinValue;
 static string state="待命";
 public static int mode=0;
 public static volatile bool paused=false,ending=false;

 public static volatile int messages=0,outputs=0;
 public static bool testing=false;
 public static volatile bool warm=true,ready=false,fast=false;
 public static volatile bool follow=false,skyActive=false;
 static DateTime lastActive=DateTime.UtcNow;
 public static volatile string ear="off";
 public static string receipt="";
 static bool listening;
 public static readonly string BufferOptIn=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\local\enable-loopback.flag");
 public static bool consent=File.Exists(BufferOptIn);
 static readonly string setting=Path.Combine(TalkBox.Home,"interrupt-level.txt");
 public static volatile string meter="off";
 public static int level=LoadLevel(),bars=0;
 static int sent=-1;
 static int LoadLevel(){
  try{int v=Int32.Parse(File.ReadAllText(setting));return v==4||v==7||v==14?v:0;}catch{return 0;}
 }
 public static bool SetLevel(int value){
  try{File.WriteAllText(setting,value.ToString());level=value;Sync();return true;}
  catch{return false;}
 }
 public static void Sync(){
  lock(gate){
   int target=skyActive&&!paused&&!ending&&!testing?level:0;
   if(ready&&sent!=target){
    try{child.StandardInput.WriteLine("meter "+(target/100.0).ToString(System.Globalization.CultureInfo.InvariantCulture));child.StandardInput.Flush();sent=target;}catch{}
   }

   bool requested=skyActive&&consent&&!paused&&!ending&&!testing;
   if(!ready||requested==listening)return;
   try{child.StandardInput.WriteLine(requested?"listen-on":"listen-off");child.StandardInput.Flush();listening=requested;}
   catch{ear="error";}
  }
 }
 public static void Observe(){
  bool running=false;
  foreach(var proc in Process.GetProcessesByName("Skydive")) using(proc){
   try{if(proc.SessionId==session)running=true;}catch{}
  }
  if(running)lastActive=DateTime.UtcNow;
  if(running&&(!skyActive||warm&&ready&&child!=null&&child.HasExited))Preload();
  skyActive=running;Sync();
 }
 static readonly int session=Process.GetCurrentProcess().SessionId;
 public static volatile int elapsed=-1;
 static DateTime dispatch;
 static bool waiting=false;
 public static void Preload(){
  ThreadPool.QueueUserWorkItem(_=>{if(warm&&!paused&&!ending)Start();});
 }
 public static string State{get{lock(gate)return state;}}
 public static void Start(){
  lock(gate){
   if(paused||ending||child!=null&&!child.HasExited)return;
   last=DateTime.Now;
   var root=Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')).FullName;
   var si=new ProcessStartInfo(Path.Combine(root,@".venv\Scripts\python.exe"),@"-X utf8 -u engine\streamvoice.py"+(testing?" --test":""));
   si.WorkingDirectory=root;si.CreateNoWindow=true;si.UseShellExecute=false;
   si.RedirectStandardInput=true;si.RedirectStandardOutput=true;
   si.EnvironmentVariables["PYTHONNOUSERSITE"]="1";
   si.EnvironmentVariables["HF_HUB_OFFLINE"]="1";
   si.EnvironmentVariables["TRANSFORMERS_OFFLINE"]="1";
   sent=-1;meter="off";listening=false;ear="off";ready=fast=false;state="预热模型中";
   try{
    child=new Process();child.StartInfo=si;
    child.OutputDataReceived+=(sender,e)=>{
     lock(gate){
      if(sender!=child)return;
      string s=e.Data??"failed";
      if(testing)Console.WriteLine(s);
      if(s.StartsWith("ready")){ready=true;fast=s.Contains("fast");state=fast?"快速对话已就绪":s.EndsWith("cuda")?"显卡已就绪":"CPU 已就绪";}
      if(s.StartsWith("ready"))Sync();
      if(s.StartsWith("ear "))ear=s.Substring(4);
      if(s.StartsWith("meter "))meter=s.Substring(6);
      if(s=="cut "+writing)writing=0;
      if(s=="barge"){bars++;receipt="已停播，继续说吧";waiting=false;}
      if(s=="result tune")Journal.Add(Journal.New(),"已生成短旋律");
      if(s=="result unclear")Journal.Add(Journal.New(),"旋律提取失败");
      if(s.StartsWith("error"))Journal.Add(Journal.New(),"语音播放或合成失败");
      if(s=="result tune")receipt="已生成短旋律";
      if(s=="result unclear")receipt="未提取到旋律，请检查暂存或重播";
      if(s=="result kana")receipt="日语需要假名";
      if(s.StartsWith("error"))receipt="语音失败，请换个短句";
      if(s=="synth")state="合成中";
      if(s.StartsWith("audio ")){outputs++;state="播放中";if(waiting){if(openedAt!=0){firstStreamMs=(int)((Stopwatch.GetTimestamp()-openedAt)*1000/Stopwatch.Frequency);openedAt=0;}elapsed=(int)(DateTime.UtcNow-dispatch).TotalMilliseconds;waiting=false;}}
      if(s=="idle")state=fast?"快速对话已就绪":"就绪";
      if(s.StartsWith("failed")){ear="off";ready=fast=false;waiting=false;}
      if(s=="skip")state="内容不支持";
      if(s.StartsWith("error")||s.StartsWith("failed"))state="配音异常，请重试";
     }
    };
    child.Start();child.BeginOutputReadLine();
   }catch{state="模型启动失败";child=null;}
  }
 }
 public static void Flush(){
  lock(gate){if(child!=null&&(!warm||follow&&!skyActive&&(DateTime.UtcNow-lastActive).TotalSeconds>115)&&(DateTime.Now-last).TotalSeconds>115&&state!="播放中"&&state!="合成中")Release();}
 }
 static int serial;
 public static volatile int writing;
 public static volatile int firstStreamMs=-1;
 static long openedAt;
 static bool Pipe(string line){
  try{
   child.StandardInput.WriteLine(line);child.StandardInput.Flush();last=DateTime.Now;return true;
  }catch{state="语音连接失败";writing=0;waiting=false;return false;}
 }
 public static int BeginSpeech(long opened){
  lock(gate){
   if(paused||ending)return 0;
   Start();
   int id=++serial;
   if(!Pipe("open "+id))return 0;
   writing=id;firstStreamMs=-1;openedAt=opened;
   dispatch=DateTime.UtcNow;waiting=true;messages++;return id;
  }
 }
 public static bool AppendSpeech(int id,int tone,string text){
  lock(gate){
   if(id==0||id!=writing||paused||ending)return false;
   return Pipe("part "+id+" "+tone+" "+Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));
  }
 }
 public static void EndSpeech(int id){
  lock(gate){
   if(id==0||id!=writing)return;
   Pipe("end "+id);writing=0;
  }
 }
 public static void Send(string s){
  lock(gate){
   if(paused||ending)return;
   Start();last=DateTime.Now;if(!waiting){waiting=true;dispatch=DateTime.UtcNow;}
   try{child.StandardInput.WriteLine((TalkBox.memory==null?mode:TalkBox.memory.Style())+" "+Convert.ToBase64String(Encoding.UTF8.GetBytes(s)));child.StandardInput.Flush();}
   catch{state="语音连接失败";}
  }
 }
 public static void Stop(){

  lock(gate){writing=0;openedAt=0;waiting=false;try{if(child!=null&&!child.HasExited){child.StandardInput.WriteLine("stop");child.StandardInput.Flush();}}catch{}}
 }
 public static void Release(){
  lock(gate){
   listening=false;ear="off";Stop();var p=child;child=null;ready=fast=false;state="待命";
   if(p!=null){try{p.StandardInput.Close();}catch{} ThreadPool.QueueUserWorkItem(_=>{try{p.WaitForExit(18000);p.Dispose();}catch{}});}
  }
 }
}
// Only accepts text intentionally submitted in this application's own edit box.
// Only explicitly marked, append-only speech may start before the final tag.
sealed class SentenceFeed {
 public const string Prefix="【流】";
 public int tone=-1;
 public string committed="";
 public bool closed=false;
 public int count;
 static readonly string[] styles={"【日常】","【轻快】","【轻柔】","【活泼】"};
 static readonly Regex letters=new Regex(@"[\u4e00-\u9fffA-Za-zぁ-ヿ]");
 static readonly Regex unsafeData=new Regex(@"[@＠]|(?:www\.|https?[:：]|[a-z]+://)|(?:[0-9０-９][\s-]*){6}",RegexOptions.IgnoreCase);
 public List<string> Feed(string raw,bool final,int fallback){
  var list=new List<string>();
  if(closed||!raw.StartsWith(Prefix,StringComparison.Ordinal))throw new FormatException();
  string text=raw.Substring(Prefix.Length);
  if(final&&text.EndsWith("【播】",StringComparison.Ordinal))text=text.Substring(0,text.Length-3);
  text=text.TrimStart();
  int selected=fallback;
  foreach(string tag in styles){
   if(text.StartsWith(tag,StringComparison.Ordinal)){
    selected=Array.IndexOf(styles,tag);
    text=text.Substring(tag.Length).TrimStart();break;
   }
   if(!final&&tag.StartsWith(text,StringComparison.Ordinal)&&count==0)return list;
  }
  int tagStart=text.IndexOf('【');
  if(tagStart>=0&&!final&&"【播】".StartsWith(text.Substring(tagStart),StringComparison.Ordinal))
   text=text.Substring(0,tagStart);
  if(text.Length>600||text.Contains("【")||text.Contains("】")||
     !text.StartsWith(committed,StringComparison.Ordinal)||TalkBox.IsSensitive(text)||
     unsafeData.IsMatch(text)||(tone!=-1&&tone!=selected))throw new FormatException();
  int from=committed.Length;
  for(int i=from;i<text.Length;i++){
   char ch=text[i];int len=i+1-from;
   bool strong="。！？!?；;".IndexOf(ch)>=0||
     (ch=='.'&&i+1<text.Length&&Char.IsWhiteSpace(text[i+1])&&len>4);
   bool soft=("，、,".IndexOf(ch)>=0&&len>=(count==0?7:13)
              &&i>0&&!Char.IsDigit(text[i-1]));
   if(!strong&&!soft)continue;
   string part=text.Substring(from,len).Trim();
   if(part.Length<4||!letters.IsMatch(part))continue;
   list.Add(part);tone=selected;count++;from=i+1;
  }
  if(final){
   string suffix=text.Substring(from).Trim();
   if(letters.IsMatch(suffix)){list.Add(suffix);tone=selected;count++;}
   if(count==0)throw new FormatException();
   closed=true;from=text.Length;
  }
  committed=text.Substring(0,from);
  return list;
 }
}

public sealed class TalkBox : Form {
 [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
 [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
 const int Hot=0x5D09;
 public static int opens=0,blocked=0;
 public bool shortcut=false,pinned=false;
 public string KeyName="";
 public string Rule { get {return Prompt;} }
 public static string Prompt {
  get { using(var r = new StreamReader(typeof(TalkBox).Assembly.GetManifestResourceStream("rule.txt"),Encoding.UTF8))
   return r.ReadToEnd().Trim(); }
 }
 readonly TextBox input=new TextBox();
 readonly Label title=new Label(),tip=new Label();
 readonly Button speak=new Button();
 readonly Color ink=Color.FromArgb(29,47,55),accent=Color.FromArgb(4,108,95);
 public TalkBox(){
  AutoScaleMode=AutoScaleMode.Dpi; AutoScaleDimensions=new SizeF(96,96);
  FormBorderStyle=FormBorderStyle.FixedToolWindow;StartPosition=FormStartPosition.Manual;
  Text="语音投递";ShowInTaskbar=false;TopMost=true;
  Font=new Font("Microsoft YaHei UI",10f);ForeColor=ink;BackColor=Color.FromArgb(245,248,246);
  ClientSize=new Size(410,123);
  title.SetBounds(13,8,383,25);title.Font=new Font(Font,FontStyle.Bold);title.ForeColor=accent;
  ShowFocus();
  input.SetBounds(16,41,286,32);input.Font=new Font("Microsoft YaHei UI",12f);input.MaxLength=612;
  input.AccessibleName="语音投递";input.TabIndex=0;input.ImeMode=ImeMode.NoControl;
  speak.SetBounds(311,39,83,33);speak.Text="朗读";speak.FlatStyle=FlatStyle.Flat;
  speak.BackColor=accent;speak.ForeColor=Color.White;speak.FlatAppearance.BorderSize=0;
  tip.SetBounds(13,83,388,27);tip.ForeColor=Color.FromArgb(71,93,102);
  Controls.AddRange(new Control[]{title,input,speak,tip});
  AcceptButton=speak;speak.Click+=(o,e)=>Submit();
  KeyPreview=true;
  KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;Dismiss();}};
  FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Dismiss();}};
  settle.Tick+=(o,e)=>FinishReceipt();
  Disposed+=(o,e)=>settle.Dispose();
  input.TextChanged+=(o,e)=>Edited();
  input.GotFocus+=(o,e)=>ShowFocus();
  Activated+=(o,e)=>ShowFocus();
  Deactivate+=(o,e)=>ShowFocus();
  input.LostFocus+=(o,e)=>ShowFocus();
  ActiveControl=input;
  var area=Screen.PrimaryScreen.WorkingArea;Location=new Point(area.Right-Width-24,area.Bottom-Height-32);
  RefreshInfo();
 }
 // Build the native controls before the first hotkey, without showing the form.
 public void Prepare(){
  var formHandle=Handle;
  foreach(Control c in Controls){var childHandle=c.Handle;}
  ActiveControl=input;
  PerformLayout();
 }
 public void Register(){
  if(shortcut)return;
  KeyName="";
  foreach(char key in "L"){
   if(RegisterHotKey(Handle,Hot,0x4003,key)){shortcut=true;KeyName=key.ToString();break;}
  }
 }
 public void Disconnect(){
  if(shortcut){UnregisterHotKey(Handle,Hot);shortcut=false;}
  Dismiss();
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x0312 && m.WParam.ToInt32()==Hot){opens++;OpenBox();return;}
  base.WndProc(ref m);
 }
 public void OpenBox(){
  if(Voice.paused)return;
  settle.Stop();if(feed!=null){ResetStream(true);input.Clear();}
  origin=Stopwatch.GetTimestamp();flight.Restart();firstPart=-1;parts=0;
  focusMs=paintMs=bodyMs=editMs=sendMs=-1;
  revision++;Voice.Stop();RefreshInfo();
  ActiveControl=input;
  if(!Visible)Show();
  if(!HasFocus){Activate();if(!ContainsFocus)SetForegroundWindow(Handle);input.Focus();}
  input.SelectAll();ShowFocus();
  // Make the focused state visible in the very first rendered frame.
  Refresh();
  if(HasFocus)paintMs=flight.ElapsedMilliseconds;
 }
 public void RefreshInfo(){
  tip.Text=Voice.State+"    ·    回车朗读    ·    Esc 隐藏";
 }
 public void Dismiss(){settle.Stop();ResetStream(true);revision++;flight.Stop();input.Clear();Hide();}
 static readonly Regex secret=new Regex(@"(验证码|密码|口令|密钥|私钥|身份证|银行卡|手机号|安全码|password|passcode|token|secret|api[ _-]?key|sk-[a-z0-9]|https?://|[0-9]{6,}|[^\s@]+@[^\s@]+)",RegexOptions.IgnoreCase);
 public static readonly string Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\local");
 public static Notes memory;
 int clockId;
 public void CancelClock(){
  if(deadline.HasValue)Journal.Add(clockId,"倒计时已取消");
  deadline=null;
 }
 public bool Assistant(string s){
  Match m=Regex.Match(s,@"^【(记住|回忆|忘记|任务开始|进展|受阻|失败|完成|已取消|任务状态)】(.*)$");
  if(!m.Success)return false;
  string op=m.Groups[1].Value,body=m.Groups[2].Value.Trim();
  if(op=="记住"){
   int cut=body.IndexOf('=');
   if(cut<=0||cut==body.Length-1){Report("请用名称等于内容的格式。");return true;}
   Report(memory.Change(body.Substring(0,cut).Trim(),body.Substring(cut+1).Trim()));return true;
  }
  if(op=="忘记"){Report(memory.Change(body,null));return true;}
  if(op=="回忆"){Report(memory.Recall(body));return true;}
  if(op=="任务状态"){
   if(deadline.HasValue){HandleCommand("【剩余】");return true;}
   Report(Journal.Latest());return true;
  }
  if(body.Length==0||body.Length>64||body.Contains("【")||body.Contains("】")){Report("任务回执需要一句简短说明。");return true;}
  if(op=="任务开始"&&Journal.active!=0){Report("还有进行中的任务，请先核对进度。");return true;}
  if(Journal.active==0)Journal.active=Journal.New();
  string line="助手报告"+op+"，"+body;
  Journal.Add(Journal.active,line);
  if(op=="失败"||op=="完成"||op=="已取消")Journal.active=0;
  Voice.receipt=line;if(!Voice.testing)Voice.Send(body);return true;
 }
 public static bool CheckNotes(){
  string file=Path.Combine(Home,Guid.NewGuid().ToString("N")+".selftest");
  try{
   var a=new Notes(file);
   a.Change("语气","轻柔");a.Change("饮料","乌龙茶");
   var b=new Notes(file);
   if(b.Lookup("饮料")!="乌龙茶"||b.Style()!=2||Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("乌龙茶"))return false;
   b.Change("饮料",null);
   if(new Notes(file).Lookup("饮料")!=null)return false;
   Console.WriteLine("encrypted memory reload, style, deletion passed");return true;
  }finally{if(File.Exists(file))File.Delete(file);}
 }
 public DateTime? deadline { get; set; }
 public void CheckClock(){
  if(!deadline.HasValue||Voice.paused||Voice.ending||DateTime.UtcNow<deadline.Value)return;
  Journal.Add(clockId,"倒计时结束");deadline=null;Voice.receipt="倒计时结束";Voice.Send("【轻快】时间到啦！");
 }
 public void Report(string result){
  Voice.receipt=result;if(!Voice.testing)Voice.Send(result);
 }
 public bool HandleCommand(string s){
  if(Assistant(s))return true;
  if(s=="【停止】"){Voice.Stop();Voice.receipt="已停止播音";return true;}
  if(s=="【取消计时】"){Report(deadline.HasValue?"已取消倒计时。":"现在没有倒计时。");CancelClock();return true;}
  if(s=="【剩余】"){
   Report(deadline.HasValue?"还剩"+Math.Max(0,(int)Math.Ceiling((deadline.Value-DateTime.UtcNow).TotalSeconds))+"秒。":"现在没有倒计时。");return true;
  }
  if(!s.StartsWith("【计时】"))return false;
  int seconds;
  if(!Int32.TryParse(s.Substring(4).Trim(),out seconds)||seconds<1||seconds>86400){Report("计时需要一秒到一天之间的整数秒。");return true;}
  if(deadline.HasValue){Report("已有计时，要先取消吗？");return true;}
  deadline=DateTime.UtcNow.AddSeconds(seconds);clockId=Journal.New();Journal.Add(clockId,"开始倒计时，"+seconds+"秒");
  Report("已开始"+(seconds%60==0?(seconds/60)+"分钟":seconds+"秒")+"倒计时。");return true;
 }
 public bool Deliver(string text){
  if(Voice.paused||Voice.ending)return false;
  string s=Regex.Replace(text,@"\s+"," ").Trim();
  if(s.Length>600||secret.IsMatch(s)||!Regex.IsMatch(s,@"[\u4e00-\u9fffA-Za-zぁ-ヿ]")){
   blocked++;tip.Text="请用简短句子，避免敏感信息或网址。";return false;
  }
  Voice.messages++;if(!Voice.testing)Voice.Stop();if(HandleCommand(s))return true;Voice.Send(s);return true;
 }
 public static bool IsSensitive(string s){return secret.IsMatch(s);}
 SentenceFeed feed;
 int streamId;
 bool discard;
 public int started,parts,firstPart=-1;
 long origin;
 public bool InProgress {get{return feed!=null&&!ReceivingDone;}}
 void ResetStream(bool abort){
  if(abort&&streamId!=0&&Voice.writing==streamId)Voice.Stop();
  streamId=0;feed=null;discard=false;
 }
 void StreamEdit(string raw,bool manual=false){
  bool final=manual||raw.EndsWith(PlayTag,StringComparison.Ordinal);
  if(feed==null){
   feed=new SentenceFeed();
   firstPart=-1;parts=0;
   if(!flight.IsRunning){flight.Restart();origin=Stopwatch.GetTimestamp();editMs=0;}
  }
  if(streamId!=0&&Voice.writing!=streamId)discard=true;
  if(!discard){
   try{
    int style=memory==null?Voice.mode:memory.Style();
    var chunks=feed.Feed(raw,final,style);
    foreach(string part in chunks){
     if(streamId==0){
      firstPart=(int)flight.ElapsedMilliseconds;
      streamId=Voice.BeginSpeech(origin);
      if(streamId==0){discard=true;break;}
      started++;
     }
     if(!Voice.AppendSpeech(streamId,feed.tone,part)){discard=true;break;}
     parts++;
    }
   }catch(FormatException){
    if(streamId!=0&&Voice.writing==streamId)Voice.Stop();
    blocked++;discard=true;
   }
  }
  tip.Text=discard?"已停止此条，Esc 关闭":parts>0?"正在分句播报    ·    Esc 停止":"等待第一句    ·    Esc 取消";
  if(!final)return;
  if(!discard)Voice.EndSpeech(streamId);
  sendMs=flight.ElapsedMilliseconds;flight.Stop();
  // Let the sender finish its edit transaction. Audio is already queued.
  if(!discard&&!manual&&parts>0){
   tip.Text="已接收";
   settle.Start();
  }else{
   int version=revision;
   BeginInvoke((MethodInvoker)delegate{if(version==revision)FinishReceipt();});
  }
 }
 readonly System.Windows.Forms.Timer settle=new System.Windows.Forms.Timer{Interval=1250};
 public bool ReceivingDone {get{return settle.Enabled;}}
 void FinishReceipt(){
  settle.Stop();
  if(!Visible||feed==null)return;
  ResetStream(false);
  input.Clear();
  if(!pinned)Hide();else RefreshInfo();
 }
 const string PlayTag="【播】";
 readonly Stopwatch flight=new Stopwatch();
 public long editMs=-1,sendMs=-1,focusMs=-1,paintMs=-1,bodyMs=-1;
 static readonly Regex bodyStart=new Regex(@"^(?:【流】)?(?:【(?:轻快|轻柔|活泼|日常)】)?[\s“‘「『""'（(]*[\p{L}\p{N}]");
 public int quick;
 int revision;
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 public bool HasFocus {get{return Visible&&input.Focused&&ContainsFocus&&(Voice.testing||GetForegroundWindow()==Handle);}}
 public bool hideSpeech=true;
 public bool Masked {get{return input.ForeColor==input.BackColor;}}
 void MaskSpeech(bool on){
  // Keep the actual edit HWND in place, including its caret and hit area.
  Color target=on?input.BackColor:SystemColors.WindowText;
  if(input.ForeColor!=target)input.ForeColor=target;
 }
 void ShowFocus(){
  if(HasFocus&&flight.IsRunning&&focusMs<0)focusMs=flight.ElapsedMilliseconds;
  title.Text=HasFocus?"语音投递  ·  输入框已聚焦":"语音投递  ·  请点击下方输入框";
  title.BackColor=HasFocus?accent:BackColor;
  title.ForeColor=HasFocus?Color.White:ink;
  title.TextAlign=ContentAlignment.MiddleCenter;
 }
 static bool Unwrap(string text,out string body){
  body=text.Trim();
  if(!body.EndsWith(PlayTag,StringComparison.Ordinal))return false;
  body=body.Substring(0,body.Length-PlayTag.Length).Trim();
  if(body.Length<1||body.Length>600||body.Contains(PlayTag))return false;
  // Only speech and its optional tone tag are allowed to auto-submit.
  string words=Regex.Replace(body,@"^【(日常|轻快|轻柔|活泼)】","").Trim();
  if(words.Contains("【")||words.Contains("】")||secret.IsMatch(body))return false;
  return Regex.IsMatch(words,@"[\u4e00-\u9fffA-Za-zぁ-ヿ]");
 }
 void Edited(){
  if(ReceivingDone)return;
  int version=++revision;
  MaskSpeech(hideSpeech&&input.Text.TrimStart().StartsWith(SentenceFeed.Prefix,StringComparison.Ordinal));
  if(input.TextLength==0){if(feed!=null)ResetStream(true);return;}
  if(flight.IsRunning&&editMs<0)editMs=flight.ElapsedMilliseconds;
  if(flight.IsRunning&&bodyMs<0&&HasFocus&&bodyStart.IsMatch(input.Text.TrimStart()))
   bodyMs=flight.ElapsedMilliseconds;
  if(feed!=null||input.Text.TrimStart().StartsWith(SentenceFeed.Prefix,StringComparison.Ordinal)){
   if(HasFocus&&!Voice.paused&&!Voice.ending)StreamEdit(input.Text.Trim());
   else if(feed!=null){discard=true;if(streamId!=0&&Voice.writing==streamId)Voice.Stop();}
   return;
  }
  tip.Text="回车朗读    ·    以【播】结尾自动朗读";
  string body;
  if(!Unwrap(input.Text,out body)||!HasFocus||Voice.paused||Voice.ending)return;
  // Let the edit control finish processing this change before closing it.
  BeginInvoke((MethodInvoker)delegate {
   if(version!=revision||!HasFocus||Voice.paused||Voice.ending)return;
   Submit();
  });
 }
 void Submit(){
  if(ReceivingDone)return;
  string raw=input.Text.Trim(),body=raw;
  if(feed!=null||raw.StartsWith(SentenceFeed.Prefix,StringComparison.Ordinal)){
   if(feed==null||!feed.closed)StreamEdit(raw,true);
   return;
  }
  bool automatic=raw.Contains(PlayTag);
  if(automatic&&!Unwrap(raw,out body)){
   tip.Text="请检查内容。功能指令请去掉【播】后按回车。";
   blocked++;return;
  }
  if(body.Length==0)return;
  long at=flight.IsRunning?flight.ElapsedMilliseconds:-1;
  if(!Deliver(body)){input.Clear();return;}
  if(automatic)quick++;
  sendMs=at;flight.Stop();
  input.Clear();
  if(!pinned)Hide();else{tip.Text="已投递    ·    "+Voice.messages+" 条";input.Focus();}
 }
 public bool SelfTest(){
  if(Deliver("验证码 123456")||Deliver("  "))return false;
  if(!HandleCommand("【计时】60")||!deadline.HasValue)return false;
  var old=deadline;
  if(!HandleCommand("【计时】120")||old!=deadline)return false;
  if(!HandleCommand("【取消计时】")||deadline.HasValue)return false;
  if(!HandleCommand("【计时】0")||deadline.HasValue)return false;
  Console.WriteLine("timer tests passed");
  if(!HandleCommand("【任务开始】测试任务")||Journal.active==0)return false;
  if(!HandleCommand("【进展】进行中")||!HandleCommand("【完成】完毕")||Journal.active!=0||!Journal.Latest().Contains("完毕"))return false;
  Console.WriteLine("task events passed");
  string body;
  if(Unwrap("小熊喜欢晴天。",out body)||Unwrap("小熊【播",out body))return false;
  if(Unwrap("【计时】30【播】",out body)||Unwrap("【忘记】饮料【播】",out body))return false;
  if(Unwrap("验证码123456【播】",out body)||Unwrap("一【播】二【播】",out body))return false;
  if(Unwrap("【轻柔】【播】",out body)||Unwrap("【播】",out body))return false;
  if(!Unwrap("【轻柔】Hello!【播】",out body)||body!="【轻柔】Hello!")return false;
  if(!Unwrap("今日は【播】",out body)||body!="今日は")return false;
  if(Unwrap(new string('a',601)+"【播】",out body))return false;
  input.Text="未结束的输入【播";Application.DoEvents();
  if(Voice.messages!=0)return false;
  input.Text="小熊喜欢晴天。【播】";Submit();Submit();
  Console.WriteLine("tag, commands, secrets, manual fallback and duplicate checks passed");
  return input.TextLength==0&&Voice.messages==1&&quick==1;
 }
}
// Temporary non-activating, non-sensitive receipts for the user and the desktop assistant.
sealed class Receipt:Form{
 readonly Label label=new Label();
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=6500};
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}}
 public Receipt(){
  StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;TopMost=true;FormBorderStyle=FormBorderStyle.None;
  ClientSize=new Size(420,96);BackColor=Color.FromArgb(22,55,57);
  label.Dock=DockStyle.Fill;label.TextAlign=ContentAlignment.MiddleCenter;label.ForeColor=Color.White;
  label.Font=new Font("Microsoft YaHei UI",10f);Controls.Add(label);
  timer.Tick+=(o,e)=>{timer.Stop();Hide();};
 }
 public void Flash(string text){
  var a=Screen.PrimaryScreen.WorkingArea;Location=new Point(a.Right-Width-24,a.Bottom-Height-189);
  label.Text="本地语音   ·   "+text;timer.Stop();if(!Visible)Show();timer.Start();
 }
}
public static class Program{
 static Receipt panel;
 static MenuItem buffer,clock;
 static TalkBox box;
 static NotifyIcon icon;
 static System.IO.MemoryMappedFiles.MemoryMappedFile mm;
 static string lastInfo="";
 const string Stats=@"Local\SkyDiveSpeechBoxNeuralStatus";
 static void report(){
   string info=String.Format("direct=True hotkey={0} paused={1} opens={2} blocked={3} replies={4} audio={5} visible={6}",box.shortcut,Voice.paused,TalkBox.opens,TalkBox.blocked,Voice.messages,Voice.outputs,box.Visible);
   info+=" follow="+Voice.follow+" skydive="+Voice.skyActive;
   info+=" key="+box.KeyName+" ready="+Voice.ready+" fast="+Voice.fast+" first_ms="+Voice.elapsed;
   info+=" meter="+Voice.meter+" level="+Voice.level+" interrupts="+Voice.bars+" events="+Journal.Count;
   info+=" ear="+Voice.ear+" buffer="+Voice.consent+" timer="+box.deadline.HasValue;
   info+=" focused="+box.HasFocus+" edit_ms="+box.editMs+" submit_ms="+box.sendMs+" quick="+box.quick;
   info+=" streams="+box.started+" parts="+box.parts+" first_part_ms="+box.firstPart+" stream_audio_ms="+Voice.firstStreamMs+" pending="+box.InProgress;
   info+=" focus_ms="+box.focusMs+" paint_ms="+box.paintMs+" body_ms="+box.bodyMs;
   info+=" masked="+box.Masked+" received="+box.ReceivingDone;
   if(info==lastInfo)return;
   lastInfo=info;
   using(var w=new BinaryWriter(mm.CreateViewStream()))w.Write(info);
 }
 static MenuItem status,counts,pause,timing;
 static void update(){
  box.CheckClock();
  clock.Enabled=box.deadline.HasValue;
  buffer.Text="最近 15 秒系统播放声 · "+(Voice.ear=="on"?"暂存中":Voice.ear=="error"?"设备不可用":Voice.consent?"等待启动":"已关闭");
  string receipt=Interlocked.Exchange(ref Voice.receipt,"");
  if(receipt!=""&&!Voice.paused)panel.Flash(receipt);
  Voice.Flush();report();
  string s=Voice.paused?"已暂停":box.shortcut?"投递 Ctrl+Alt+"+box.KeyName:"快捷键不可用";
  status.Text=s+" · "+Voice.State+(Voice.elapsed>=0?" · 上次首段 "+Voice.elapsed+" ms":"");
  counts.Text="投递 "+Voice.messages+"　音频 "+Voice.outputs+"　拦截 "+TalkBox.blocked;
  string measure=box.bodyMs>=0?"正文 "+box.bodyMs+" ms":box.editMs>=0?"正在输入":"等待输入";
  timing.Text=box.focusMs<0?"等待投递":"聚焦 "+box.focusMs+" ms · "+measure;
  icon.Text="SkyDiveSpeechBox Neural · "+status.Text;
 }
 static int test(){
  Voice.testing=true;
  Directory.CreateDirectory(TalkBox.Home);
  if(!TalkBox.CheckNotes())return 7;
  Voice.Start();
  for(int i=0;i<450&&!Voice.ready;i++)Thread.Sleep(150);
  if(!Voice.ready)return 6;
  var bench=Stopwatch.StartNew();
  using(var testBox=new TalkBox()){if(!testBox.SelfTest())return 3;}
  for(int i=0;i<400&&Voice.outputs==0;i++)Thread.Sleep(10);
  Console.WriteLine("first_ms="+Voice.elapsed+" including_settle_ms="+bench.ElapsedMilliseconds);
  Console.WriteLine(Voice.State+" replies="+Voice.messages+" audios="+Voice.outputs);
  Voice.Release();
  return Voice.outputs==1&&Voice.messages==1?0:4;
 }
 [STAThread]static int Main(string[] args){

  return Run(args);
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static int Run(string[] args){

  if(args.Length>0&&args[0]=="--test")return test();
  if(args.Length>0&&args[0]=="--status"){
    try{using(var block=System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(Stats,System.IO.MemoryMappedFiles.MemoryMappedFileRights.Read))
     using(var r=new BinaryReader(block.CreateViewStream(0,0,System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read)))Console.WriteLine(r.ReadString());return 0;}
    catch{Console.WriteLine("offline");return 1;}
  }
  bool created;
  using(var quit=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\SkyDiveSpeechBoxNeural_Stop",out created)){
   if(args.Length>0&&args[0]=="--stop"){quit.Set();return 0;}
   using(var alone=new Mutex(true,@"Local\SkyDiveSpeechBoxNeural",out created)){
    Voice.follow=args.Length==1&&args[0]=="--follow";
    if(!created){if(Voice.follow)return 0;MessageBox.Show("语音助手已在运行。请在任务栏右侧找到蓝色信息图标。","SkyDiveSpeechBox Neural");return 0;}
    mm=System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(Stats,1024);
    Directory.CreateDirectory(TalkBox.Home);
    Application.EnableVisualStyles();
    TalkBox.memory=new Notes(Path.Combine(TalkBox.Home,"memory.dpapi"));panel=new Receipt();box=new TalkBox();box.Prepare();box.Register();
    var menu=new ContextMenu();
    status=menu.MenuItems.Add("启动中");status.Enabled=false;
    counts=menu.MenuItems.Add("等待");counts.Enabled=false;
    timing=menu.MenuItems.Add("等待投递");timing.Enabled=false;
    menu.MenuItems.Add("-");
    var open=menu.MenuItems.Add("语音投递",(o,e)=>box.OpenBox());
    menu.Popup+=(o,e)=>{open.Text=box.shortcut?"语音投递    Ctrl + Alt + "+box.KeyName:"语音投递";};
    menu.MenuItems.Add("重试快捷键 Ctrl + Alt + L",(o,e)=>{
     if(!Voice.paused){box.Disconnect();box.Register();if(box.pinned)box.OpenBox();
      icon.ShowBalloonTip(3500,"语音投递",box.shortcut?"当前快捷键 Ctrl + Alt + "+box.KeyName:"快捷键不可用，可固定显示输入框。",ToolTipIcon.Info);}
    });
    var mask=menu.MenuItems.Add("流式播报时隐藏正文");
    mask.Checked=box.hideSpeech;
    mask.Click+=(o,e)=>{box.hideSpeech=!box.hideSpeech;mask.Checked=box.hideSpeech;};
    var pin=menu.MenuItems.Add("固定显示输入框");
    pin.Click+=(o,e)=>{box.pinned=!box.pinned;pin.Checked=box.pinned;if(box.pinned)box.OpenBox();else box.Dismiss();};
    menu.MenuItems.Add("复制 Skydive 自定义指令",(o,e)=>{
     try{Clipboard.SetText(box.Rule);icon.ShowBalloonTip(2500,"指令已复制","请在 Skydive 设置中追加到自定义指令。",ToolTipIcon.Info);}
     catch{MessageBox.Show(box.Rule,"Skydive 自定义指令");}
    });
    menu.MenuItems.Add("-");
    menu.MenuItems.Add("本机记忆 · 查看与忘记",(o,e)=>TalkBox.memory.Manage());
    menu.MenuItems.Add("任务回执 · 最近 40 条",(o,e)=>Journal.ShowLog());
    var sensitivity=new MenuItem("说话打断 · 仅在播音时检测");
    menu.MenuItems.Add(sensitivity);
    int[] levels={0,4,7,14};
    foreach(string label in new[]{"关闭","灵敏 · 耳机","标准","低敏 · 环境较吵"}){
     var opt=sensitivity.MenuItems.Add(label);opt.RadioCheck=true;opt.Checked=Voice.level==levels[opt.Index];
     opt.Click+=(o,e)=>{
      if(Voice.SetLevel(levels[opt.Index]))foreach(MenuItem x in sensitivity.MenuItems)x.Checked=x==opt;
      else Voice.receipt="设置保存失败";
     };
    }
    buffer=menu.MenuItems.Add("暂存最近 15 秒系统播放声");
    buffer.Checked=Voice.consent;
    buffer.Click+=(o,e)=>{
      try{
       if(!Voice.consent)File.WriteAllText(Voice.BufferOptIn,"on");
       else if(File.Exists(Voice.BufferOptIn))File.Delete(Voice.BufferOptIn);
       buffer.Checked=Voice.consent=!Voice.consent;
       Voice.Sync();
       if(Voice.consent&&Voice.skyActive)Voice.Preload();
      }catch{Voice.receipt="未能保存开关，请暂停接收。";}
    };
    menu.MenuItems.Add("哼刚才的旋律",(o,e)=>{if(!Voice.paused)box.Deliver("【哼唱】");});
    menu.MenuItems.Add("试听英文",(o,e)=>{if(!Voice.paused)box.Deliver("【轻快】Hello, how are you today?");});
    clock=menu.MenuItems.Add("取消本地倒计时",(o,e)=>{if(!Voice.paused)box.Deliver("【取消计时】");});
    var styles=new MenuItem("语气");menu.MenuItems.Add(styles);
    foreach(string name in new[]{"日常","轻快","轻柔","活泼"}){
     var opt=styles.MenuItems.Add(name);opt.RadioCheck=true;opt.Checked=opt.Index==0;
     opt.Click+=(o,e)=>{Voice.mode=opt.Index;foreach(MenuItem m in styles.MenuItems)m.Checked=m==opt;};
    }
    menu.MenuItems.Add("试听音色",(o,e)=>{
     if(!Voice.paused)Voice.Send("你好，很高兴见到你。今天想聊点什么？");
    });
    var probe=menu.MenuItems.Add("实时合成测试（报时）",(o,e)=>{
     if(!Voice.paused){var now=DateTime.Now;Voice.Send("现在是"+now.Hour+"点"+now.Minute+"分。你听得到吗？");}
    });
    var warm=menu.MenuItems.Add("保持模型预热");warm.Checked=true;
    warm.Click+=(o,e)=>{Voice.warm=!Voice.warm;warm.Checked=Voice.warm;if(Voice.warm)Voice.Preload();else Voice.Release();};
    menu.MenuItems.Add("停止朗读",(o,e)=>Voice.Stop());
    pause=menu.MenuItems.Add("暂停接收",(o,e)=>{Voice.paused=!Voice.paused;pin.Enabled=probe.Enabled=open.Enabled=!Voice.paused;if(Voice.paused){box.CancelClock();panel.Hide();box.Disconnect();Voice.Release();}else{box.Register();Voice.Preload();if(box.pinned)box.OpenBox();}pause.Text=Voice.paused?"继续接收":"暂停接收";});
    menu.MenuItems.Add("退出并释放模型",(o,e)=>Application.Exit());
    icon=new NotifyIcon{Icon=SystemIcons.Information,Text="SkyDiveSpeechBox Neural",Visible=true,ContextMenu=menu};
    icon.DoubleClick+=(o,e)=>MessageBox.Show(status.Text+"\n"+counts.Text+"\n右键图标可以试听、暂停或退出。","SkyDiveSpeechBox Neural");
    if(!box.shortcut)icon.ShowBalloonTip(5000,"Ctrl + Alt + L 已被占用","语音助手会自动重试。请检查其他程序的快捷键。",ToolTipIcon.Warning);
    if(!Voice.follow)Voice.Preload();
    Voice.Observe();
    int retry=0;
    var observer=new System.Windows.Forms.Timer{Interval=650};
    observer.Tick+=(o,e)=>{
     Voice.Observe();
     if(!Voice.paused&&!box.shortcut&&++retry%6==0)box.Register();
    };observer.Start();
    var timer=new System.Windows.Forms.Timer{Interval=150};
    timer.Tick+=(o,e)=>{if(quit.WaitOne(0)){Application.Exit();return;}update();};timer.Start();
    try{Application.Run();}finally{Voice.ending=true;box.Disconnect();box.Dispose();panel.Dispose();icon.Visible=false;icon.Dispose();Voice.Release();}
    return 0;
   }
  }
 }
}
