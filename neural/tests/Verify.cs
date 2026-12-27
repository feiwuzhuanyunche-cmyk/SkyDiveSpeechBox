using System;
using System.Windows.Forms;
using System.Drawing;
using System.Threading;
using System.Diagnostics;
class VerifyStream {
 static void Assert(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("OK "+label);}
 static void Until(Func<bool> f,int ms){
  var t=Stopwatch.StartNew();
  while(!f()&&t.ElapsedMilliseconds<ms){Application.DoEvents();Thread.Sleep(5);}
  if(!f())throw new Exception("timeout");
 }
 [STAThread]static int Main(){
  Voice.testing=true;
  try{
   var parts=new SentenceFeed();
   string input="";
   int n=0;
   foreach(char c in "【流】【轻柔】今天好呀。明天见啦！【播】"){
    input+=c;if(input.Length<3)continue;n+=parts.Feed(input,input.EndsWith("【播】"),0).Count;
   }
   Assert(n==2&&parts.tone==2,"incremental marker + voice");
   foreach(var bad in new[]{"【流】验证码123456。","【流】https://example.com","【流】【记住】名=值","【流】user@example.com","【流】１２３４５６"}){
    try{new SentenceFeed().Feed(bad,true,0);return 8;}catch(FormatException){}
   }
   Assert(new SentenceFeed().Feed("【流】Hello there! Nice to see you.【播】",true,0).Count==2,"mixed punctuation");
   Voice.Start();Until(()=>Voice.ready,85000);
   using(var box=new TalkBox()){
    box.Opacity=0;box.Location=new Point(-29000,-29000);
    var entry=(TextBox)box.Controls[1];
    box.Prepare();Assert(!box.Visible,"warm without showing");
    box.OpenBox();Application.DoEvents();Assert(box.HasFocus,"focused");
    Assert(box.focusMs>=0&&box.paintMs>=box.focusMs&&box.bodyMs<0,"focus then paint");
    Console.WriteLine("focus="+box.focusMs+" paint="+box.paintMs);
    entry.Text="【流】【轻柔】";Application.DoEvents();
    Assert(box.Masked&&box.HasFocus&&entry.Visible,"marked text concealed in focused real field");
    Assert(box.editMs>=0&&box.bodyMs<0,"no false first word");
    entry.Text+="哈";Application.DoEvents();Assert(box.bodyMs>=box.editMs,"first actual letter");
    box.Dismiss();box.OpenBox();Application.DoEvents();
    Assert(!box.Masked&&box.bodyMs<0&&box.editMs<0,"fresh timing");
    entry.Text="【流】小猫在窗台";Application.DoEvents();
    Assert(Voice.messages==0,"no premature fragments");
    entry.Text+="上打盹。";Until(()=>Voice.outputs==1,6000);
    Assert(box.InProgress&&box.Visible&&box.sendMs==-1&&Voice.writing!=0,"audio before end");
    entry.Text+="小鸟飞过来了。它们成了朋友。【播】";
    Assert(box.ReceivingDone&&entry.Text.EndsWith("【播】")&&box.Masked,"retained receipt, hidden body");
    Until(()=>!box.Visible&&Voice.outputs==3,6500);
    Assert(!box.ReceivingDone&&entry.TextLength==0,"cleared after receipt");
    Assert(Voice.messages==1&&box.parts==3,"single stream, exactly three utterances");
    box.OpenBox();Application.DoEvents();entry.Text="【流】天空真蓝。";
    Until(()=>Voice.outputs==4,5000);Voice.Stop();
    entry.Text+="这句不能再播出来。【播】";Application.DoEvents();
    Assert(Voice.writing==0&&Voice.messages==2&&!box.Visible,"late input suppressed");
    box.OpenBox();Application.DoEvents();
    entry.Text="【流】晚安，祝你做个好梦。【播】";Until(()=>Voice.outputs==5&&!box.Visible,6000);
    Assert(Voice.messages==3&&!box.Visible,"whole paste");
    box.OpenBox();Application.DoEvents();entry.Text="欢迎回来。【播】";
    Until(()=>Voice.outputs==6,5000);
    Assert(box.quick==1&&Voice.messages==4,"quick fallback");
    box.OpenBox();entry.Text="【流】再见。【播】";
    Assert(box.ReceivingDone,"receipt during overlap");
    box.OpenBox();entry.Text="【流】新一轮";
    var sw=Stopwatch.StartNew();Until(()=>sw.ElapsedMilliseconds>1400,2200);
    Assert(!box.ReceivingDone&&box.Visible&&entry.Text=="【流】新一轮","late timer never clears new reply");box.Dismiss();
   }
   return 0;
  }catch(Exception ex){Console.WriteLine(ex);return 1;}finally{Voice.Release();}
 }
}
