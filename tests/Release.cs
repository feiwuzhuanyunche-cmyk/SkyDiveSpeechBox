// SPDX-License-Identifier: MIT
using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Speech.Synthesis;
using System.Windows.Forms;
using SkyDiveSpeechBox;

class ReleaseCheck
{
    static void Assert(bool ok,string step)
    {
        if(!ok) throw new Exception(step);
        Console.WriteLine("PASS "+step);
    }
    static void Reject(Action attempt)
    {
        try { attempt(); }
        catch(InvalidOperationException) { return; }
        throw new Exception("Expected rejection");
    }
    [STAThread]
    static void Main()
    {
        string root=Path.Combine(Application.StartupPath,"isolated-"+Guid.NewGuid().ToString("N"));
        string menu=Path.Combine(root,"Menu"), app=Path.Combine(root,"App");
        Directory.CreateDirectory(menu);
        string exe=Setup.Deploy(app,menu,false);
        Assert(File.ReadAllBytes(exe).SequenceEqual(File.ReadAllBytes("bin/SkyDiveSpeechBox.exe")),"embedded EXE");
        Assert(Directory.GetFiles(menu,"*.lnk").Length==1,"shortcut");
        Reject(delegate{Setup.Deploy(app,menu,false);});
        File.AppendAllText(exe,"x");
        Reject(delegate{Setup.Deploy(app,menu,true);});
        File.WriteAllBytes(exe,Setup.Payload());
        string other=Path.Combine(app,"preserve.txt");
        File.WriteAllText(other,"preserve");
        Setup.Deploy(app,menu,true);
        Assert(File.Exists(other)&&!File.Exists(exe)&&!Directory.EnumerateFileSystemEntries(menu).Any(),"remove and preserve unrelated file");
        File.Delete(other);
        Directory.Delete(app);
        Directory.Delete(menu);
        Directory.Delete(root);
        Application.EnableVisualStyles();
        using(var engine=new SpeechSynthesizer())
        using(var audio=new MemoryStream())
        using(var form=new Box(engine,'J'))
        {
            engine.SetOutputToWaveStream(audio);
            form.Opacity=0;
            form.ShowInTaskbar=false;
            form.StartPosition=FormStartPosition.Manual;
            form.Location=new Point(-30000,-30000);
            form.Show();
            Application.DoEvents();
            var input=(TextBox)form.Controls.OfType<Panel>().SelectMany(c=>c.Controls.Cast<Control>()).Single(c=>c is TextBox);
            input.Text="早上好！今天想从哪件小事开始？";
            using(var bmp=new Bitmap(form.Width,form.Height))
            {
                form.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));
                Rectangle client=new Rectangle((form.Width-form.ClientSize.Width)/2,form.Height-form.ClientSize.Height-(form.Width-form.ClientSize.Width)/2,form.ClientSize.Width,form.ClientSize.Height);
                using(var crop=bmp.Clone(client,bmp.PixelFormat))
                    crop.Save("bin/window.png",System.Drawing.Imaging.ImageFormat.Png);
            }
            var call=typeof(Box).GetMethod("Play",BindingFlags.NonPublic|BindingFlags.Instance);
            var current=typeof(Box).GetField("current",BindingFlags.NonPublic|BindingFlags.Instance);
            call.Invoke(form,new object[]{"测试声音",true});
            DateTime until=DateTime.UtcNow.AddSeconds(10);
            while(current.GetValue(form)!=null&&DateTime.UtcNow<until)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
            Assert(audio.Length>1024&&input.Text.StartsWith("早上好")&&current.GetValue(form)==null,"preview keeps draft");
        }
    }
}
