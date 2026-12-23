// SPDX-License-Identifier: MIT
using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
[assembly:System.Reflection.AssemblyVersion("0.1.0.0")]
[assembly:System.Reflection.AssemblyInformationalVersion("0.1.0-beta")]

namespace SkyDiveSpeechBox
{
    internal static class Policy
    {
        // Best effort only. Do not send secrets to the box.
        static readonly Regex Risk = new Regex(
            @"验证码|密码|口令|身份证|密钥|私钥|银行卡|https?://|[^\s@]+@[^\s@]+|\d{6,}|api[ _-]?key|bearer\s+|sk-[a-z0-9]",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static string Validate(string raw, out string text)
        {
            text = "";
            if (String.IsNullOrWhiteSpace(raw)) return "请输入文字。";
            if (raw.Length > 400) return "请分段提交，每次最多 400 个字符。";
            if (Risk.IsMatch(raw)) return "可能含敏感内容或网址，已跳过。";
            if (!Regex.IsMatch(raw, @"[\p{L}\p{N}]")) return "请输入文字或数字。";
            text = Regex.Replace(raw, @"\s+", " ").Trim();
            return null;
        }

        public static bool ParseKey(string[] args, out char key)
        {
            key = 'J';
            if (args.Length == 0) return true;
            if (args.Length != 2 || args[0] != "--key" || args[1].Length != 1) return false;
            key = Char.ToUpperInvariant(args[1][0]);
            return key >= 'A' && key <= 'Z';
        }

        public static string Rule(char key)
        {
            using (var reader = new System.IO.StreamReader(typeof(Policy).Assembly.GetManifestResourceStream("rule.txt")))
                return reader.ReadToEnd().Trim().Replace("{KEY}", key.ToString());
        }

        public static VoiceInfo[] Voices(SpeechSynthesizer synth)
        {
            return synth.GetInstalledVoices().Where(v => v.Enabled).Select(v => v.VoiceInfo)
                .OrderBy(v => v.Culture.Name == "zh-CN" ? 0 :
                    v.Culture.TwoLetterISOLanguageName == "zh" ? 1 : 2).ToArray();
        }
    }

    internal sealed class Box : Form
    {
        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        const int HotId = 621, HotMessage = 0x0312;
        const uint CtrlAltNoRepeat = 0x4003;
        readonly SpeechSynthesizer engine;
        readonly char letter;
        readonly TextBox input = new TextBox();
        readonly ComboBox voices = new ComboBox();
        readonly Label state = new Label(), shortcut = new Label();
        readonly CheckBox autoHide = new CheckBox();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        bool registered, summoned;
        bool reviewingRule;
        Prompt current;
        readonly bool diagnostic = Environment.GetEnvironmentVariable("SDSB_TEST") == "1";
        void TraceStep(string step)
        {
            if (!diagnostic) return;
            try
            {
                System.IO.File.AppendAllText(System.IO.Path.Combine(Application.StartupPath, "steps.log"),
                    DateTime.UtcNow.ToString("O") + " " + step + Environment.NewLine);
            }
            catch (System.IO.IOException) {}
            catch (UnauthorizedAccessException) {}
        }

        public Box(SpeechSynthesizer synth, char key)
        {
            engine = synth;
            letter = key;
            var available = Policy.Voices(engine);
            if (available.Length == 0) throw new InvalidOperationException("未找到可用的桌面语音。");
            Text = "语音投递 · SkyDiveSpeechBox";
            Font = new Font("Microsoft YaHei UI", 10);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(588, 498);
            BackColor = Color.FromArgb(246,247,252);
            ForeColor = Color.FromArgb(31,34,61);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var header = new Panel { BackColor = Color.FromArgb(32,32,71) };
            Add(header,0,0,588,84);
            header.Paint += delegate(object sender, PaintEventArgs e) {
                float scale = header.Width / 588f;
                var g=e.Graphics;
                g.ScaleTransform(scale,scale);
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawIcon(Icon,new Rectangle(22,19,46,46));
                for(int i=0;i<23;i++) {
                    double h=2+Math.Abs(Math.Sin(i*0.73))*19*Math.Sin(i*Math.PI/23);
                    using(var pen=new Pen(Color.FromArgb(92,91,163),3))
                        g.DrawLine(pen,273+i*5,42-(float)h,273+i*5,42+(float)h);
                }
            };
            Caption(header,"SkyDiveSpeechBox",79,13,190,33,14,true,Color.White);
            Caption(header,"语音投递   /   Windows 本地朗读",80,45,202,24,9,false,Color.FromArgb(199,203,243));
            shortcut.TextAlign = ContentAlignment.MiddleCenter;
            shortcut.Font=new Font(Font.FontFamily,9,FontStyle.Bold);
            shortcut.BackColor=Color.FromArgb(53,54,98);
            shortcut.SetBounds(406,24,160,36);
            header.Controls.Add(shortcut);
            Caption(this,"朗读内容",24,101,130,26,11,true,ForeColor);
            var count=Caption(this,"0 / 400",433,101,130,26,9,false,Muted);
            count.TextAlign=ContentAlignment.MiddleRight;
            input.Multiline = true;
            input.TabIndex = 0;
            input.BorderStyle=BorderStyle.None;
            input.Font=new Font(Font.FontFamily,12);
            input.ForeColor=ForeColor;
            input.ScrollBars = ScrollBars.Vertical;
            input.AccessibleName = "输入要朗读的文字";
            input.TextChanged += delegate {
                count.Text = input.TextLength + " / 400";
                count.ForeColor=input.TextLength>400 ? Color.Firebrick : Muted;
            };
            input.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyData != Keys.Enter) return;
                e.SuppressKeyPress = true;
                Submit();
            };
            var card = new Panel { BackColor = Color.White, TabIndex=0 };
            Add(card,24,135,540,120);
            input.SetBounds(14,12,516,96);
            card.Controls.Add(input);
            card.Paint += delegate(object sender,PaintEventArgs e){
                using(var pen=new Pen(input.Focused ? Accent : Color.FromArgb(204,209,224),2))
                    e.Graphics.DrawRectangle(pen,1,1,card.Width-2,card.Height-2);
            };
            input.Enter+=delegate{card.Invalidate();};
            input.Leave+=delegate{card.Invalidate();};
            Caption(this,"Enter 朗读      Shift + Enter 换行      Esc 收起",24,258,510,24,9,false,Muted);
            Caption(this,"系统声音",24,295,140,26,10,true,ForeColor);
            Caption(this,"语速",410,295,120,26,10,true,ForeColor);
            voices.DropDownStyle = ComboBoxStyle.DropDownList;
            voices.AccessibleName = "系统声音";
            foreach (var v in available) voices.Items.Add(v.Culture.Name + "   " + v.Name);
            voices.SelectedIndex = 0;
            Add(voices,24,326,370,32);
            speed.DropDownStyle=ComboBoxStyle.DropDownList;
            speed.AccessibleName="语速";
            speed.Items.AddRange(new object[]{"慢速","稍慢","正常","稍快","快速"});
            speed.SelectedIndex=2;
            Add(speed,410,326,154,32);
            autoHide.Text = "快捷键投递后自动收起";
            autoHide.Checked = true;
            Add(autoHide,24,369,216,34);
            ButtonAt("接入 Skydive",429,367,135,ShowRule,false);
            ButtonAt("试听",24,414,91,delegate{ Play("你好，这是当前语音的试听效果。",true); },false);
            ButtonAt("停止",125,414,91,Stop,false);
            ButtonAt("收起",288,414,90,Dismiss,false);
            ButtonAt("朗读   Enter",388,414,176,Submit,true);
            state.ForeColor=Muted;
            state.Font=new Font(Font.FontFamily,9);
            state.Text = available[0].Culture.TwoLetterISOLanguageName == "zh" ?
                "已就绪  ·  请勿输入敏感信息" : "没有中文声音，请先安装中文桌面语音。";
            Add(state,24,465,540,26);
            menu.Items.Add("显示语音投递", null, delegate { Reveal(false); });
            menu.Items.Add("查看 Skydive 长期指令", null, delegate { ShowRule(); });
            menu.Items.Add("停止朗读", null, delegate { Stop(); });
            menu.Items.Add("退出", null, delegate { Close(); });
            tray.Icon = Icon;
            tray.Text = Text;
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { Reveal(false); };
            engine.SpeakCompleted += Finished;
            Shown += delegate {
                tray.Visible = true;
                input.Focus();
                TraceStep(registered ? "ready" : "conflict");
                if (diagnostic && registered) Dismiss();
            };
            Resize += delegate { if (WindowState == FormWindowState.Minimized) Dismiss(); };
        }

        void Add(Control item, int x, int y, int w, int h)
        {
            item.SetBounds(x, y, w, h);
            Controls.Add(item);
        }

        readonly ComboBox speed=new ComboBox();
        static readonly Color Muted=Color.FromArgb(88,96,123), Accent=Color.FromArgb(80,65,206);

        Label Caption(Control parent,string text,int x,int y,int w,int h,int size,bool bold,Color color)
        {
            var label=new Label { Text=text, ForeColor=color, TextAlign=ContentAlignment.MiddleLeft,
                Font=new Font(Font.FontFamily,size,bold?FontStyle.Bold:FontStyle.Regular) };
            label.SetBounds(x,y,w,h);
            parent.Controls.Add(label);
            return label;
        }

        void ButtonAt(string label,int x,int y,int width,Action action,bool primary)
        {
            var button = new Button { Text=label, FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand,
                BackColor=primary?Accent:Color.White,ForeColor=primary?Color.White:Accent };
            button.FlatAppearance.BorderSize=primary?0:1;
            button.FlatAppearance.BorderColor=Color.FromArgb(209,212,235);
            button.Click += delegate { action(); };
            Add(button,x,y,width,y==367?35:42);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            registered = RegisterHotKey(Handle, HotId, CtrlAltNoRepeat, letter);
            shortcut.Text = registered ? "Ctrl + Alt + " + letter + "    已启用" :
                "快捷键冲突 · 请换键";
            shortcut.ForeColor = registered ? Color.FromArgb(131,250,217) : Color.LightSalmon;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (registered) UnregisterHotKey(Handle, HotId);
            registered = false;
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == HotMessage && m.WParam.ToInt32() == HotId)
            {
                if (reviewingRule) return;
                Reveal(true);
                TraceStep(input.Focused ? "hotkey-focus" : "hotkey-no-focus");
                return;
            }
            base.WndProc(ref m);
        }

        void Reveal(bool fromKey)
        {
            summoned = fromKey;
            WindowState = FormWindowState.Normal;
            Show();
            Activate();
            input.Focus();
            input.SelectAll();
        }

        void ShowRule()
        {
            if (!registered) { MessageBox.Show("请先解决快捷键冲突，再设置长期指令。"); return; }
            if (reviewingRule) return;
            using (var dialog = new Form { Text = "接入 Skydive", Font = Font, Icon=Icon,
                BackColor=BackColor, ForeColor=ForeColor, MaximizeBox=false, MinimizeBox=false,
                FormBorderStyle=FormBorderStyle.FixedDialog, Padding=new Padding(18),
                ClientSize = new Size(560, 390), StartPosition = FormStartPosition.CenterScreen })
            {
                var box = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
                    ScrollBars = ScrollBars.Vertical, Text = Policy.Rule(letter) };
                var copy = new Button { Text="复制长期指令", Dock=DockStyle.Bottom, Height=44,
                    FlatStyle=FlatStyle.Flat, BackColor=Accent, ForeColor=Color.White };
                copy.Click += delegate {
                    try { Clipboard.SetText(box.Text); copy.Text="已复制，请粘贴到 Skydive 自定义指令"; }
                    catch (ExternalException) { copy.Text="剪贴板忙，请重试"; }
                };
                dialog.Controls.Add(box);
                dialog.Controls.Add(copy);
                dialog.Controls.Add(new Label { Dock = DockStyle.Top, Height = 105, Padding = new Padding(8),
                    Text = "将下方内容复制到 Skydive 自定义指令，保存后从托盘退出并重开 Skydive。已有朗读规则时请勿叠加。自动操作会切换输入焦点，请先关闭敏感窗口。" });
                dialog.Shown += delegate { box.Focus(); box.SelectAll(); };
                reviewingRule=true;
                try { dialog.ShowDialog(); }
                finally { reviewingRule=false; }
            }
        }

        void Dismiss()
        {
            input.Clear();
            Hide();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys != Keys.Escape) return base.ProcessCmdKey(ref msg, keys);
            Dismiss();
            return true;
        }

        void Stop()
        {
            current = null;
            engine.SpeakAsyncCancelAll();
            state.Text = "已停止。";
        }

        void Submit()
        {
            string text;
            string error = Policy.Validate(input.Text, out text);
            if (error != null) { TraceStep("rejected"); state.Text = error; input.SelectAll(); return; }
            Play(text,false);
        }

        void Play(string text,bool preview)
        {
            if (current != null) { TraceStep("busy"); state.Text = "仍在播放，请等待或先按停止。"; return; }
            try
            {
                engine.Rate=(speed.SelectedIndex-2)*2;
                engine.SelectVoice(Policy.Voices(engine)[voices.SelectedIndex].Name);
                // Use plain text, never interpret submitted content as commands or SSML.
                current = engine.SpeakAsync(text);
                TraceStep(preview ? "preview" : summoned ? "submitted" : "manual");
                state.Text = "正在朗读…";
                if(preview) return;
                input.Clear();
                if (summoned && autoHide.Checked) Dismiss();
                else input.Focus();
            }
            catch (Exception) { TraceStep("start-error"); state.Text = "启动失败，请检查声音和输出设备。"; }
        }

        void Finished(object sender, SpeakCompletedEventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)delegate {
                    if (e.Prompt != current) return;
                    current = null;
                    TraceStep(e.Error != null ? "audio-error" : e.Cancelled ? "cancelled" : "completed");
                    state.Text = e.Error == null ? "朗读完成。" : "朗读失败，请检查音频设备。";
                    if (e.Error != null && !Visible) tray.ShowBalloonTip(3000, Text, state.Text, ToolTipIcon.Warning);
                });
            }
            catch (InvalidOperationException) { /* Window closed during playback. */ }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                engine.SpeakCompleted -= Finished;
                tray.Dispose();
                menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            char letter;
            if (!Policy.ParseKey(args, out letter))
            {
                MessageBox.Show("用法：SkyDiveSpeechBox.exe [--key A-Z]");
                return;
            }
            bool first;
            using (var instance = new Mutex(true, @"Local\SkyDiveSpeechBox_1", out first))
            {
                if (!first) { MessageBox.Show("请从任务栏托盘打开已运行的语音投递。"); return; }
                Application.EnableVisualStyles();
                try
                {
                    using (var synth = new SpeechSynthesizer())
                    using (var box = new Box(synth, letter)) Application.Run(box);
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "SkyDiveSpeechBox"); }
            }
        }
    }
}
