# 运行边界与第三方组件

## Neural 本地模型版

项目的 MIT 许可适用于仓库自有代码与文档。第三方代码、预训练模型、语音数据及其输出各有使用条件，请在下载、训练或分发前分别核对。

| 来源 | 用途及获取方式 |
| --- | --- |
| [GPT-SoVITS 固定版本](https://github.com/RVC-Boss/GPT-SoVITS/tree/6d51ffceafbf240145619af4c92408a6e54b7924) | setup.cmd 用 Git 检出到 neural/local。使用 v2 语义模型、声学模型、文本处理和发音词典等代码与资源，依该版本及其所含第三方组件的许可使用。 |
| [lj1995/GPT-SoVITS](https://huggingface.co/lj1995/GPT-SoVITS/tree/8f8857563c040d542de108a2c18b0425abd6c9c5) | 中文 HuBERT、RoBERTa 和 GPT-SoVITS v2 基础权重。在线安装根据 [models.json](neural/models.json) 校验 SHA-256，仓库只提供清单。 |
| [Python 3.11](https://www.python.org/) · [PyTorch](https://pytorch.org/) · [其他依赖](neural/requirements.txt) | 用户安装 Python 和 Git。setup.cmd 使用 pip 在独立环境中安装 torch 与 torchaudio 2.6.0，及文本处理、音频和训练相关依赖。版本范围内的依赖可能更新。 |
| Windows API 和 .NET Framework | WinForms 托盘与输入框、WinMM 播放、DPAPI 本机偏好。可选使用 Core Audio 峰值检测和 WASAPI 播放声暂存。 |

安装会联网，模型版的录音准备、微调、合成和播放在本机执行。Skydive 客户端有自己的权限和联网行为。存储范围、可选开关和卸载步骤见[模型版指南](neural/README.md#数据与卸载)。

## 系统语音版

| 所需能力 | 本项目的调用 | 如何获得 |
| --- | --- | --- |
| C# 编译 | .NET Framework x64 目录中的 csc.exe | 用户系统提供，仅构建时需要 |
| 窗口和托盘 | System.Windows.Forms、System.Drawing、桌面框架基础库 | Windows / .NET Framework，本仓库不分发 DLL |
| 快捷键 | [RegisterHotKey](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey) 与 UnregisterHotKey | Windows user32.dll |
| 文字转语音 | [SpeechSynthesizer](https://learn.microsoft.com/dotnet/api/system.speech.synthesis.speechsynthesizer?view=netframework-4.8.1) 和已启用的桌面语音 | 用户自行安装和选择 |

没有 NuGet 或 Python 依赖，也没有安装时下载。仓库不附带 Windows、框架、语音包、模型、录音、头像、品牌图标或外部助手。图标由 src/Brand.cs 在本地绘制。安装器使用 Windows Script Host 的 WScript.Shell 创建开始菜单快捷方式。该组件禁用时可用便携版。上述软件、语音服务与合成结果的使用范围应依各自条款判断，项目的 MIT 许可只覆盖本项目提供的代码和文档。

可选的 Skydive 操作示例仅用于说明互操作方式，与相关产品方没有隶属或背书关系。

可选的 tools/preferences.py 及模拟测试使用 [Python 3.10+ 标准库](https://docs.python.org/3/license.html)，由用户自行安装，不随包提供。进程检查使用 Windows tasklist.exe。该工具依赖非公开的本地偏好格式，写入会留下包含个人配置的本地备份。托盘复制方式与基础朗读均不需要 Python。
