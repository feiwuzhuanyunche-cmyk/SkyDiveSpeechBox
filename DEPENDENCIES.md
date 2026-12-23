# 运行边界与第三方组件

| 所需能力 | 本项目的调用 | 如何获得 |
| --- | --- | --- |
| C# 编译 | .NET Framework x64 目录中的 csc.exe | 用户系统提供，仅构建时需要 |
| 窗口和托盘 | System.Windows.Forms、System.Drawing、桌面框架基础库 | Windows / .NET Framework，本仓库不分发 DLL |
| 快捷键 | [RegisterHotKey](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey) 与 UnregisterHotKey | Windows user32.dll |
| 文字转语音 | [SpeechSynthesizer](https://learn.microsoft.com/dotnet/api/system.speech.synthesis.speechsynthesizer?view=netframework-4.8.1) 和已启用的桌面语音 | 用户自行安装和选择 |

没有 NuGet 或 Python 依赖，也没有安装时下载。仓库不附带 Windows、框架、语音包、模型、录音、头像、品牌图标或外部助手。图标由 src/Brand.cs 在本地绘制。安装器使用 Windows Script Host 的 WScript.Shell 创建开始菜单快捷方式。该组件禁用时可用便携版。上述软件、语音服务与合成结果的使用范围应依各自条款判断，项目的 MIT 许可只覆盖本项目提供的代码和文档。

可选的 Skydive 操作示例仅用于说明互操作方式，与相关产品方没有隶属或背书关系。若日后加入其他语音引擎，请单独说明其依赖、网络行为、来源和分发条件。

可选的 tools/preferences.py 及模拟测试使用 [Python 3.10+ 标准库](https://docs.python.org/3/license.html)，由用户自行安装，不随包提供。进程检查使用 Windows tasklist.exe。该工具依赖非公开的本地偏好格式，写入会留下包含个人配置的本地备份。托盘复制方式与基础朗读均不需要 Python。
