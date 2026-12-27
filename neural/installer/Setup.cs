// SPDX-License-Identifier: MIT
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Drawing;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyVersion("0.2.0.0")]
[assembly: AssemblyInformationalVersion("0.2.0-beta")]
internal class Setup : Form {
    const string Product = "SkyDiveSpeechBox Neural";
    const string Bundle = "SkyDiveNeuralSetup.exe";
    const string Runtime = "https://github.com/astral-sh/python-build-standalone/releases/download/20261215/cpython-3.11.18%2B20261215-x86_64-pc-windows-msvc-install_only_stripped.tar.gz";
    const string Sha = "6D08094757F2F7A0DC7BD6F64BDBD4CAB2210C4BA203344CD496B1D506C0379E";
    static string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkyDiveSpeechBox","Neural-0.2.0");
    static string At(string file) { return Path.Combine(home,file); }
    static string App(string file) { return At(Path.Combine("neural",file)); }
    static string Python { get { return App(@".venv\Scripts\python.exe"); } }
    static string Backend { get { return App(@"local\backend.txt"); } }
    static string Profiles { get { return App(@"local\profiles"); } }
    static bool Ready { get { return File.Exists(Python) && File.Exists(Backend) && File.Exists(App(@"bin\SkyDiveNeural.exe")); } }
    static string Link { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Product+".lnk"); } }
    static readonly Color Accent = Color.FromArgb(0,103,96);

    // Pass individual arguments to CreateProcess. Never run a user string through cmd.
    static string Quote(string s) {
        if (s.IndexOfAny(new char[]{'"','\r','\n','\0'}) >= 0)
            throw new ArgumentException("请避免使用英文双引号或换行。");
        return "\""+s+new string('\\',s.Length-s.TrimEnd('\\').Length)+"\"";
    }
    static string Digest(string path) {
        using(var h=SHA256.Create()) using(var f=File.OpenRead(path))
            return BitConverter.ToString(h.ComputeHash(f)).Replace("-","");
    }
    static void Guard(string path) {
        if ((File.Exists(path)||Directory.Exists(path)) &&
            (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("安装路径包含链接，已停止。");
    }
    static void Check(string path) {
        if(!path.StartsWith(home+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException("路径越界");
        for(string p=path;p!=home;p=Path.GetDirectoryName(p)) Guard(p);
    }
    static void Extract() {
        Guard(Path.GetDirectoryName(home)); Guard(home);
        Directory.CreateDirectory(home);
        using(var payload=typeof(Setup).Assembly.GetManifestResourceStream("payload"))
        using(var archive=new ZipArchive(payload,ZipArchiveMode.Read)) {
            foreach(var file in archive.Entries) {
                string path=Path.GetFullPath(At(file.FullName));
                Check(path);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var data=file.Open()) using(var ms=new MemoryStream()) {
                    data.CopyTo(ms);
                    byte[] bytes=ms.ToArray();
                    if(File.Exists(path)) {
                        if(!File.ReadAllBytes(path).SequenceEqual(bytes))
                            throw new IOException("安装文件已修改，未覆盖。请移走后重试 "+path);
                    } else using(var output=new FileStream(path,FileMode.CreateNew))output.Write(bytes,0,bytes.Length);
                }
            }
        }
        Check(At(Bundle));
        if(!File.Exists(At(Bundle))) File.Copy(Application.ExecutablePath,At(Bundle));
        if(Digest(At(Bundle))!=Digest(Application.ExecutablePath))
            throw new IOException("已有其他版本的安装器，请先核对安装目录。");
    }
    static void Shortcut(string file) {
        Guard(file);
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link=shell.CreateShortcut(file);
        if(File.Exists(file) && !String.Equals(link.TargetPath,At(Bundle),StringComparison.OrdinalIgnoreCase))
            throw new IOException("同名快捷方式已存在。");
        link.TargetPath=At(Bundle);
        link.WorkingDirectory=home;
        link.Description=Product;
        link.Save();
    }
    void Run(string exe, params string[] args) {
        var si=new ProcessStartInfo(exe,String.Join(" ",args.Select(Quote)));
        si.UseShellExecute=false;
        si.WorkingDirectory=App("");
        si.CreateNoWindow=true;
        si.RedirectStandardOutput=si.RedirectStandardError=true;
        si.StandardOutputEncoding=si.StandardErrorEncoding=Encoding.UTF8;
        foreach(string key in si.EnvironmentVariables.Keys.Cast<string>().ToArray())
            if(key.StartsWith("SDSB_",StringComparison.OrdinalIgnoreCase) ||
               key.StartsWith("PYTHON",StringComparison.OrdinalIgnoreCase) ||
               key.EndsWith("_PROXY",StringComparison.OrdinalIgnoreCase))
                si.EnvironmentVariables.Remove(key);
        si.EnvironmentVariables["NO_PROXY"]="*";
        si.EnvironmentVariables["PYTHONUTF8"]="1";
        si.EnvironmentVariables["PYTHONNOUSERSITE"]="1";
        using(var p=new Process()) {
            p.StartInfo=si;
            p.OutputDataReceived+=(o,e)=>Log(e.Data);
            p.ErrorDataReceived+=(o,e)=>Log(e.Data);
            p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine(); p.WaitForExit();
            if(p.ExitCode!=0) throw new Exception("步骤未完成，请检查上方信息。退出码 "+p.ExitCode);
        }
    }
    void Install(string backend,string models) {
        Log("1/6  正在部署程序与独立 Python 3.11");
        Extract();
        Check(At(@"python\python.exe"));
        Check(Python); Check(App("local"));
        string py=At(@"python\python.exe");
        if(!File.Exists(py)) {
            if(!File.Exists(Path.Combine(Environment.SystemDirectory,"tar.exe")))throw new IOException("请先安装或修复 Windows 自带的 tar.exe。");
            string archive=At("runtime-"+Guid.NewGuid().ToString("N")+".tar.gz");
            string tmp=At("unpack-"+Guid.NewGuid().ToString("N"));
            try {
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                using(var client=new WebClient()) {
                    client.Proxy=null;
                    client.Headers["User-Agent"]="SkyDiveSpeechBox/0.2";
                    client.DownloadFile(Runtime,archive);
                }
                if(Digest(archive)!=Sha)throw new IOException("Python 校验失败，已停止。");
                Directory.CreateDirectory(tmp);
                Run(Path.Combine(Environment.SystemDirectory,"tar.exe"),"-xzf",archive,"-C",tmp);
                Directory.Move(Path.Combine(tmp,"python"),At("python"));
                if(!Directory.EnumerateFileSystemEntries(tmp).Any())Directory.Delete(tmp);
            } finally { if(File.Exists(archive)) File.Delete(archive); }
        }
        var args=new System.Collections.Generic.List<string>{"-I","-X","utf8","-u",@"installer\bootstrap.py",backend};
        if(models.Length>0) { args.Add("--models");args.Add(models); }
        Check(Backend);
        if(File.Exists(Backend))File.Delete(Backend);
        Run(py,args.ToArray());
        if(!Ready)throw new IOException("运行环境不完整。");
        try { Shortcut(Link); }
        catch(Exception e) { Log("无法创建开始菜单快捷方式。请双击 "+At(Bundle)+"\r\n"+e.Message); }
        Log("安装完成。打开「我的音色」选择录音。");
    }
    void Voice(params string[] args) {
        Run(Python,new[]{"-X","utf8","-u",@"engine\voice.py"}.Concat(args).ToArray());
    }

    readonly TabControl tabs=new TabControl();
    readonly TabPage setup=new TabPage("  安装环境  ");
    readonly TabPage studio=new TabPage("  我的音色  ");
    readonly TextBox output=new TextBox();
    readonly Label progress=new Label();
    readonly ProgressBar bar=new ProgressBar();
    readonly ComboBox names=new ComboBox();
    readonly ComboBox styles=new ComboBox();
    readonly ComboBox runs=new ComboBox();
    readonly TextBox speech=new TextBox();
    readonly TextBox csv=new TextBox();
    readonly TextBox models=new TextBox();
    readonly RadioButton gpu=new RadioButton();
    readonly NumericUpDown gpt=new NumericUpDown(), sovits=new NumericUpDown();
    bool working;

    void Log(string line) {
        if(String.IsNullOrWhiteSpace(line))return;
        if(InvokeRequired){ BeginInvoke(new Action<string>(Log),line);return; }
        if(output.TextLength>20000)output.Clear();
        output.AppendText(line.Trim()+"\r\n");
        if(Regex.IsMatch(line,@"^[1-6]/6 "))progress.Text=line;
    }
    void Work(string title,Action job,Action done) {
        if(working)return;
        working=true; tabs.Enabled=false; bar.Style=ProgressBarStyle.Marquee;
        progress.Text=title; output.Clear(); Log(title);
        var thread=new Thread(new ThreadStart(delegate{
            Exception error=null;
            try {job();} catch(Exception e){error=e;}
            BeginInvoke(new Action(delegate{
                working=false; tabs.Enabled=true;bar.Style=ProgressBarStyle.Blocks;
                try {
                    if(error!=null)throw error;
                    if(done!=null)done();
                    progress.Text="完成";
                } catch(Exception e){progress.Text="请检查以下信息"; Log(e.Message);}
            }));
        }));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }
    static T Put<T>(Control parent,T c,int x,int y,int w,int h) where T:Control {
        c.SetBounds(x,y,w,h);parent.Controls.Add(c);return c;
    }
    static Label TextAt(Control p,string s,int x,int y,int w,int h) {
        return Put(p,new Label{Text=s,ForeColor=Color.FromArgb(44,57,67)},x,y,w,h);
    }
    static Button Btn(Control p,string text,int x,int y,int w,Action click,bool main=false) {
        var b=Put(p,new Button{Text=text,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand},x,y,w,34);
        b.FlatAppearance.BorderColor=main?Accent:Color.FromArgb(197,208,215);
        b.BackColor=main?Accent:Color.White;
        b.ForeColor=main?Color.White:Color.FromArgb(20,64,71);
        b.Click+=delegate{try{click();}catch(Exception e){MessageBox.Show(e.Message,Product);}};
        return b;
    }
    void Reload(string selected) {
        names.Items.Clear();
        if(Directory.Exists(Profiles))
            foreach(string d in Directory.GetDirectories(Profiles))
                if(File.Exists(Path.Combine(d,"profile.json"))&&!Path.GetFileName(d).StartsWith("."))names.Items.Add(Path.GetFileName(d));
        names.Text=String.IsNullOrEmpty(selected)?"me":selected;
        RefreshRuns();
    }
    string Profile() {
        string s=names.Text.Trim();
        if(!Regex.IsMatch(s,@"^[\w-]{1,48}$")||Regex.IsMatch(s,@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)$",RegexOptions.IgnoreCase))
            throw new ArgumentException("请输入新的音色名或从下拉框选择已有音色。");
        return s;
    }
    void RefreshRuns() {
        runs.Items.Clear();runs.Items.Add("base");runs.SelectedIndex=0;
        if(!Regex.IsMatch(names.Text,@"^[\w-]{1,48}$"))return;
        string dir=Path.Combine(Profiles,names.Text);
        if(!Directory.Exists(dir))return;
        foreach(string r in Directory.GetDirectories(dir,"run-*"))
            if(File.Exists(Path.Combine(r,"gpt.pt"))&&File.Exists(Path.Combine(r,"sovits.pt")))runs.Items.Add(Path.GetFileName(r));
        string cfg=Path.Combine(dir,"profile.json");
        if(File.Exists(cfg)) {
            var m=Regex.Match(File.ReadAllText(cfg),"\"run\"\\s*:\\s*\"(run-[0-9-]+)\"");
            if(m.Success&&runs.Items.Contains(m.Groups[1].Value))runs.SelectedItem=m.Groups[1].Value;
        }
    }

    void Edit() {
        using(var open=new OpenFileDialog{Filter="WAV 音频|*.wav",Multiselect=true,Title="选择同一目录中的录音"}) {
            if(open.ShowDialog()!=DialogResult.OK)return;
            using(var editor=new Form{Text="给录音标注台词",ClientSize=new Size(820,475),StartPosition=FormStartPosition.CenterParent,Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false}) {
                TextAt(editor,"填写每条录音的普通话原文。微调至少需要 2 条 train 和 1 条 val。验证行不设语气。",15,12,790,30);
                var grid=Put(editor,new DataGridView{AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,BackgroundColor=Color.White},15,45,790,360);
                grid.Columns.Add("file","录音");grid.Columns[0].ReadOnly=true;grid.Columns[0].Width=180;
                grid.Columns.Add("text","实际台词");grid.Columns[1].Width=370;
                var split=new DataGridViewComboBoxColumn{HeaderText="用途",Width=90};
                split.Items.AddRange("train","val");grid.Columns.Add(split);
                var style=new DataGridViewComboBoxColumn{HeaderText="语气",Width=100};
                style.Items.AddRange("","日常","轻快","轻柔","活泼");grid.Columns.Add(style);
                foreach(string f in open.FileNames) {
                    bool valid=open.FileNames.Length>=3&&grid.Rows.Count==open.FileNames.Length-1;
                    grid.Rows.Add(Path.GetFileName(f),"",valid?"val":"train",valid?"":"日常");
                }
                Btn(editor,"保存标注并选用",627,419,175,delegate{
                    grid.EndEdit();
                    var sb=new StringBuilder("file,text,split,style\r\n");
                    foreach(DataGridViewRow row in grid.Rows) {
                        string line=Convert.ToString(row.Cells[1].Value).Trim();
                        string role=Convert.ToString(row.Cells[2].Value);
                        if(!Regex.IsMatch(line,"[一-鿿]")||line.Length>150||Regex.IsMatch(line,"[a-zA-Zぁ-ヿ]"))
                            throw new ArgumentException("请核对第 "+(row.Index+1)+" 条的普通话台词。");
                        string[] fields={Convert.ToString(row.Cells[0].Value),line,role,role=="val"?"":Convert.ToString(row.Cells[3].Value)};
                        sb.AppendLine(String.Join(",",fields.Select(s=>"\""+s.Replace("\"","\"\"")+"\"")));
                    }
                    string path=Path.Combine(Path.GetDirectoryName(open.FileNames[0]),"clips-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv");
                    using(var file=new FileStream(path,FileMode.CreateNew))
                    using(var w=new StreamWriter(file,new UTF8Encoding(true)))w.Write(sb.ToString());
                    csv.Text=path;editor.Close();
                },true);
                editor.ShowDialog(this);
            }
        }
    }
    void InstallTab() {
        TextAt(setup,"选择计算设备",20,21,400,26).Font=new Font(Font,FontStyle.Bold);
        gpu.Text="NVIDIA 显卡 · 合成和训练";
        Put(setup,gpu,20,52,282,29);
        var cpu=Put(setup,new RadioButton{Text="CPU · 合成和试听"},316,52,260,29);
        gpu.Checked=File.Exists(Backend)?File.ReadAllText(Backend)=="cuda":File.Exists(Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe"));
        cpu.Checked=!gpu.Checked;
        TextAt(setup,"安装位置    "+home,20,94,641,45);
        TextAt(setup,"可选的本地模型目录   ·   包含中文 HuBERT、RoBERTa 和 v2 权重的文件夹",20,139,640,25);
        Put(setup,models,20,169,489,28);
        Btn(setup,"浏览…",520,165,125,delegate{
            using(var d=new FolderBrowserDialog{Description="选择包含 models.json 所列三个子目录的模型目录"}) {
                if(d.ShowDialog()==DialogResult.OK)models.Text=d.SelectedPath;
            }
        });
        TextAt(setup,"首次安装联网下载数 GB，建议预留 15 GB。安装器绕过应用代理，系统级 VPN 或 TUN 仍可能接管流量。选定本地模型后只从该目录导入模型，其余依赖仍需联网。",20,214,628,63);
        Btn(setup,"打开安装目录",20,290,145,delegate{
            if(Directory.Exists(home))Process.Start(home);else Log("开始安装后将创建此目录。");
        });
        Btn(setup,"安装与训练指南",182,290,157,delegate{Process.Start("https://github.com/feiwuzhuanyunche-cmyk/SkyDiveSpeechBox/blob/main/neural/installer/README.md");});
        Btn(setup,Ready?"校验并重新安装":"一键安装",455,290,190,delegate{
            string backend=gpu.Checked?"cuda":"cpu";
            string path=models.Text.Trim();
            if(path.Length>0)path=Path.GetFullPath(path);
            if(path.Length>0&&!Directory.Exists(path))throw new IOException("请选择存在的模型文件夹。");
            if(Ready&&MessageBox.Show("请先退出语音托盘。重新安装会检查依赖和模型，保留已有音色。继续吗？",Product,MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            Work("准备安装",()=>Install(backend,path),delegate{tabs.SelectedTab=studio;Reload("me");});
        },true);
    }
    void StudioTab() {
        TextAt(studio,"音色名",18,20,80,25);
        Put(studio,names,98,16,222,30);
        names.TextChanged+=delegate{RefreshRuns();};
        TextAt(studio,"版本",340,20,58,26);
        runs.DropDownStyle=ComboBoxStyle.DropDownList;
        Put(studio,runs,394,16,176,30);
        Btn(studio,"应用",581,12,70,delegate{
            string n=Profile(), r=runs.Text;
            Work("切换版本",delegate{Voice("select",n,r);Voice("use",n);},()=>Reload(n));
        });
        TextAt(studio,"仅用自己或获授权的声音。每条 WAV 长 1–12 秒，至少 16 kHz。新音色请换名。",18,57,641,26);
        Put(studio,csv,18,87,351,29);
        Btn(studio,"选择 CSV",380,83,112,delegate{
            using(var d=new OpenFileDialog{Filter="标注文件|*.csv"})if(d.ShowDialog()==DialogResult.OK)csv.Text=d.FileName;
        });
        Btn(studio,"从 WAV 建表",502,83,149,Edit);
        Btn(studio,"生成新音色",18,128,152,delegate{
            string n=Profile(), path=csv.Text.Trim();
            if(!File.Exists(path))throw new IOException("请先选择标注文件或从 WAV 建表。");
            Work("提取参考音色",()=>Voice("prepare",n,path),()=>Reload(n));
        },true);
        TextAt(studio,"至少一条 train 即可直接试听。训练前请先退出语音托盘。",190,134,470,30);
        Put(studio,speech,18,181,365,30);speech.Text="今天阳光很好，要不要一起出去走走？";
        styles.DropDownStyle=ComboBoxStyle.DropDownList;styles.Items.AddRange(new object[]{"日常","轻快","轻柔","活泼"});styles.SelectedIndex=0;
        Put(studio,styles,394,181,98,30);
        Btn(studio,"合成并试听",502,177,149,delegate{
            string n=Profile(), t=speech.Text.Trim(), style=styles.Text;
            Work("正在合成",()=>Voice("speak",n,t,"--style",style),delegate{
                using(var p=new System.Media.SoundPlayer(Path.Combine(Profiles,n,"preview.wav"))){p.Load();p.Play();}
            });
        });
        TextAt(studio,"GPT 轮数",18,240,87,26);TextAt(studio,"SoVITS 轮数",198,240,108,27);
        Put(studio,gpt,110,236,65,28);Put(studio,sovits,309,236,65,28);
        gpt.Minimum=sovits.Minimum=1;gpt.Value=5;sovits.Value=3;
        Btn(studio,"开始微调",395,232,115,delegate{
            string n=Profile(),g=gpt.Value.ToString(),s=sovits.Value.ToString();
            if(File.ReadAllText(Backend)!="cuda")throw new InvalidOperationException("微调需要 NVIDIA 显卡，请先安装 CUDA 模式。");
            Work("从基础模型微调，完成后自动选中本次结果",delegate{
                Run(Python,"-X","utf8","-u",@"engine\finetune.py",n,"--gpt-epochs",g,"--sovits-epochs",s);
                Voice("use",n);
            },()=>Reload(n));
        });
        Btn(studio,"打开目录",520,232,131,delegate{Process.Start(Path.Combine(Profiles,Profile()));});
        TextAt(studio,"启动后在托盘复制接入指令。切换版本后请重启托盘。",18,296,461,33);
        Btn(studio,"启动语音托盘",477,289,174,delegate{
            string n=Profile();
            Work("正在切换音色",()=>Voice("use",n),delegate{Process.Start(App(@"bin\SkyDiveNeural.exe"));});
        },true);
    }
    Setup() {
        Text=Product+"  ·  0.2.0-beta";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font=new Font("Microsoft YaHei UI",10);
        AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(720,623);MaximizeBox=false;FormBorderStyle=FormBorderStyle.FixedDialog;
        BackColor=Color.FromArgb(243,247,248);StartPosition=FormStartPosition.CenterScreen;
        var title=TextAt(this,"SkyDiveSpeechBox    /    本地语音工作台",22,16,670,39);
        title.Font=new Font("Microsoft YaHei UI",15,FontStyle.Bold);title.ForeColor=Accent;
        Put(this,tabs,20,64,680,377);
        tabs.TabPages.Add(setup);tabs.TabPages.Add(studio);setup.BackColor=studio.BackColor=Color.White;
        tabs.Selecting+=(o,e)=>{if(e.TabPage==studio&&!Ready){e.Cancel=true;Log("请先安装运行环境。");}};
        InstallTab();StudioTab();
        Put(this,progress,23,452,511,26);progress.Text=Ready?"环境已就绪":"等待安装";
        Put(this,bar,539,454,159,17);bar.MarqueeAnimationSpeed=30;
        Put(this,output,22,482,676,121);output.Multiline=true;output.ReadOnly=true;output.ScrollBars=ScrollBars.Vertical;
        output.BackColor=Color.White;output.Font=new Font("Microsoft YaHei UI",9);
        if(Ready){tabs.SelectedTab=studio;string p=App(@"local\active.txt");Reload(File.Exists(p)?File.ReadAllText(p).Trim():"me");}
        Log("本机处理录音和训练数据。安装不会自动修改 Skydive 账户或启用麦克风。");
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(working&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Log("任务进行中，请等待完成。");}};
    }
    [STAThread] static int Main(string[] args) {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==1&&args[0]=="--self-test")return Verify();
        bool created;
        using(var guard=new Mutex(true,@"Local\SkyDiveSpeechBox_NeuralSetup_020",out created)){
            if(!created){MessageBox.Show("请切换到已打开的语音工作台。");return 1;}
            try { Application.Run(new Setup());return 0; }
            catch(Exception e){MessageBox.Show(e.Message,Product);return 1;}
        }
    }
    static int Verify() {
        home=Path.Combine(Path.GetTempPath(),"SDSB 测试 "+Guid.NewGuid().ToString("N"));
        try {
            Extract();Extract();
            if(Ready||!File.Exists(App(@"bin\SkyDiveNeural.exe"))||!File.Exists(App(@"installer\bootstrap.py")))return 2;
            Shortcut(At("test.lnk"));
            using(var form=new Setup()){
                form.CreateControl();
                form.Run(Path.Combine(Environment.SystemDirectory,"where.exe"),"tar.exe");
                Directory.CreateDirectory(App("local"));
                File.WriteAllText(Backend,"cpu");
                Directory.CreateDirectory(Path.GetDirectoryName(Python)); File.WriteAllText(Python,"");
                form.tabs.SelectedTab=form.studio; form.Reload("me");
                if(form.Profile()!="me"||form.runs.Text!="base"||!Ready)return 3;
            }
            return 0;
        } catch(Exception e){File.WriteAllText(At("error.txt"),e.ToString());return 1;}
        finally {if(Directory.Exists(home)&&!File.Exists(At("error.txt")))Directory.Delete(home,true);}
    }
}
