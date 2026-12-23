// SPDX-License-Identifier: MIT
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

#if !RELEASECHECK
[assembly:AssemblyVersion("0.1.0.0")]
[assembly:AssemblyInformationalVersion("0.1.0-beta")]
#endif
internal static class Setup
{
    const string Name="SkyDiveSpeechBox";
    public static byte[] Payload()
    {
        using(var stream=typeof(Setup).Assembly.GetManifestResourceStream("app.exe"))
        using(var buffer=new MemoryStream())
        {
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
    }

    static void Require(bool value,string error)
    {
        if(!value) throw new InvalidOperationException(error);
    }

    static void CheckPath(string p)
    {
        if(File.Exists(p)||Directory.Exists(p))
            Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"路径中存在链接，已停止。");
    }

    public static string Deploy(string folder,string programs,bool remove)
    {
        string exe=Path.Combine(folder,Name+".exe");
        string link=Path.Combine(programs,Name+".lnk");
        byte[] app=Payload();
        CheckPath(folder);
        CheckPath(exe);
        CheckPath(link);
        Require(Directory.Exists(programs),"没有找到当前用户的开始菜单目录。");
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        if(remove)
        {
            Require(File.Exists(exe) && File.ReadAllBytes(exe).SequenceEqual(app),
                "文件版本不同或内容已改变，已取消。请用对应的安装程序卸载。");
            if(File.Exists(link))
            {
                dynamic shortcut=shell.CreateShortcut(link);
                Require(String.Equals(shortcut.TargetPath,exe,StringComparison.OrdinalIgnoreCase)
                    && shortcut.Description==Name+" 0.1.0-beta","快捷方式已改变，已取消。");
            }
            File.Delete(exe);
            if(File.Exists(link)) File.Delete(link);
            if(!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            return null;
        }
        Require(!File.Exists(exe) && !File.Exists(link),"目标文件已存在，未覆盖。");
        Directory.CreateDirectory(folder);
        CheckPath(folder);
        var created=false;
        try
        {
            using(var output=new FileStream(exe,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                created=true;
                output.Write(app,0,app.Length);
            }
            Require(File.ReadAllBytes(exe).SequenceEqual(app),"写入校验失败。");
            dynamic shortcut=shell.CreateShortcut(link);
            shortcut.TargetPath=exe;
            shortcut.Description=Name+" 0.1.0-beta";
            shortcut.WorkingDirectory=folder;
            shortcut.Save();
            Require(File.Exists(link),"未能创建开始菜单快捷方式。");
            return exe;
        }
        catch
        {
            if(created) File.Delete(exe);
            throw;
        }
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        try
        {
            string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string menu=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            Require(Path.IsPathRooted(local)&&Path.IsPathRooted(menu),"当前用户目录不可用。");
            string folder=Path.Combine(local,Name);
            bool remove=File.Exists(Path.Combine(folder,Name+".exe"));
            string prompt=remove ?
                "卸载此版本？请先退出语音投递。仅移除应用与开始菜单快捷方式。\n\n已添加的 Skydive 指令需自行撤销。":
                "安装到当前用户并启动？\n\n"+folder+"\n\n将添加开始菜单快捷方式。不会修改账户、设置开机启动或安装语音包。\n请保留本安装程序，卸载时再次打开。";
            if(MessageBox.Show(prompt,Name+"  0.1.0-beta",MessageBoxButtons.OKCancel,
                MessageBoxIcon.Information,remove?MessageBoxDefaultButton.Button2:MessageBoxDefaultButton.Button1)!=DialogResult.OK) return;
            var exe=Deploy(folder,menu,remove);
            if(remove) MessageBox.Show("卸载完成。",Name);
            else Process.Start(new ProcessStartInfo(exe){WorkingDirectory=folder,UseShellExecute=false});
        }
        catch(Exception ex){ MessageBox.Show(ex.Message+"\n可直接运行便携版。",Name); }
    }
}
