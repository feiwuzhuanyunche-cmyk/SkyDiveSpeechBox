# SkyDiveSpeechBox Neural · v0.2.0-beta

**推荐图形界面**　[Windows 一键安装与音色工作台](installer/README.md)自动准备环境，可直接选择 WAV 并填写台词。下文是手动部署和高级用法。

在 Windows 上用自己的录音生成语音，接入 Skydive 后按句播报，开口就能打断。**可以先试听，再决定要不要训练。** 只想用系统声音，请看[轻量版](../README.md#快速开始)。

| 目标 | 路径 |
| --- | --- |
| 第一次听到自己的音色 | [安装](#安装) → [录音和试听](#录音和试听) |
| 让 Skydive 自动说话 | [接入助手](#接入助手) → [开启自然打断](#开启自然打断) |
| 进一步定制音色 | [训练与对比](#训练与对比) → [切换和回退](#切换和回退) |

**先了解联动方式**　Skydive 负责理解和回答，本项目负责本地合成与播放。它通过快捷键和实际输入框接收文字，能在完整回复输入结束前按句合成。它没有接入 Skydive 内部的逐字输出，也不读取桌面气泡、聊天记录或剪贴板。首句前还要等助手思考、打开窗口和输入，无法保证固定时延。可单独运行本地试听，无需登录。

## 安装

1. 准备 Windows 10/11 x64、.NET Framework 4.8、Git for Windows 和带 py 启动器的 Python 3.11 x64。建议使用有充足空间的本地磁盘，避开云同步文件夹。微调需要 NVIDIA GPU 与兼容 CUDA 12.4 的驱动。CPU 版可试听和推理，会慢一些。
2. 从仓库 **Code → Download ZIP** 完整解压，或使用下面的 Git 命令。请保留上层目录中的 tools。旧版 Setup.exe 只安装系统语音版。
3. 在 **neural 文件夹**打开 PowerShell。第一次安装会访问 GitHub、PyTorch、PyPI 和 Hugging Face。基础权重合计约 1.2 GB，环境、缓存和训练结果另需数 GB。请先确认下载网络及流量。脚本不会切换 VPN，也不会上传录音。

~~~powershell
git clone https://github.com/feiwuzhuanyunche-cmyk/SkyDiveSpeechBox.git
cd SkyDiveSpeechBox\neural
.\setup.cmd cuda
.\voice.cmd verify
~~~

已经解压并进入 neural 时跳过前两行。无 NVIDIA 显卡时将第三行换成 **.\setup.cmd cpu**。安装脚本创建独立 .venv，检出固定版本 GPT-SoVITS，安装依赖，校验 [9 个模型文件](models.json)，编译托盘程序。在线安装中断后可重跑。校验不符时请先移走相应文件，别跳过检查。仅手动补模型可用 `.\voice.cmd download`。依赖来源见[第三方说明](../DEPENDENCIES.md)。

## 录音和试听

只用自己的声音或已获得相应授权的录音。不要在公开仓库、Issue 或日志里上传样本、训练特征、权重和个人配置。

~~~powershell
New-Item -ItemType Directory -Path .\data
Copy-Item .\clips.example.csv .\data\clips.csv
~~~

按 [clips.example.csv](clips.example.csv) 的五行示例录制相应句子，分别保存为 data\01.wav 到 data\05.wav。也可改写标注并删除没有录的行。最少一行 train 就能试听。**文件名和实际说的话必须与标注逐条对应。**

~~~csv
file,text,split,style
01.wav,早上好，今天有什么安排？,train,日常
02.wav,等等我，咱们一起出发吧！,train,轻快
03.wav,窗外的树枝上停着两只小鸟。,val,
~~~

- WAV 每条 1–12 秒，采样率至少 16 kHz，建议 32 kHz、单声道、PCM。每条一人一句，不带伴奏、混响或长时间静音。尽量保持麦克风位置和响度稳定。
- CSV 保存为 UTF-8，四列用英文逗号分隔。路径相对 CSV 所在目录，标注用准确的普通话汉字，最多 150 字。数字按读音写。不要在训练和验证两边重复同一录音。
- train 的 style 可留空，或选 日常、轻快、轻柔、活泼。每种语气最多取前三条标记样本作参考，缺少时回退到日常，再回退到第一条训练录音。val 留作验证，最后一列必须留空，保留末尾逗号。

~~~powershell
.\voice.cmd prepare me .\data\clips.csv
.\voice.cmd speak me "今天阳光很好，要不要一起出去走走？" --style 轻快
Invoke-Item .\local\profiles\me\preview.wav
~~~

prepare 在本机提取特征并激活新音色 me，同名目录不会被覆盖。speak 每次覆盖这个音色下的 preview.wav。想做对比可先把它另存。**到这里已经可以接入助手。**

## 接入助手

1. 先停用旧版或其他朗读规则，避免同一个问题播两次。按旧版[接入说明](../docs/assistant.md)撤销旧规则。运行 `.\start.cmd`，在当前 Windows 交互桌面等待托盘预热，右键「试听音色」。可用 `.\start.cmd --follow` 让空闲托盘随 Skydive 启动预热。
2. 按 **Ctrl + Alt + L**。确认独立的「语音投递」窗口出现，在白框输入「你好，今天是晴天。」并回车。先验证这一环，再接入 Skydive。
3. 阅读 [rule.txt](rule.txt)。托盘右键「复制 Skydive 自定义指令」会覆盖剪贴板。把规则追加到当前账户自定义指令，保存并彻底退出、重开 Skydive。需客户端允许电脑操作。若无设置入口，参见下方可选工具。
4. 第一次测试请先收起其他可编辑窗口，问「用三句话介绍春天」。正常情况下投递窗会短暂出现，显示已接收后收起。普通回复使用 `【流】【轻快】春天到了。花开了。【播】` 这样的格式，语气可省略。工具仅在本机按句播放，无法强制关闭 Skydive 自己的字幕或画布。

**焦点风险**　自动输入需要真实可见的窗口。托盘只在自己的输入框里处理文字，无法阻止外部助手输错窗口。白框聚焦后收到流式标记才遮住正文，这仅改变显示。输入期间不要切换窗口，不要投递密码或隐私。若焦点错误，请立即停止助手、检查草稿，勿按回车。不要让自动化在付款、终端或发信窗口前运行。Ctrl + Alt + L 被占用时先解决冲突，再在托盘重试注册。

### 可选的本地配置工具

只在没有设置入口且能唯一识别本机账户时使用。依赖非公开的 Windows 偏好格式，未来可能失效。先完全退出 ChatGPT、Codex 和 Skydive。预览无写入，检查内容后将第二条命令中的 CODE 换为本次输出的 12 位确认码。

~~~powershell
.\.venv\Scripts\python.exe connect.py install
.\.venv\Scripts\python.exe connect.py install --apply CODE
~~~

撤销时将两条命令的 install 都换成 remove，使用新预览码。多份配置、规则已变更或有冲突时工具会停止，不会猜测账户。手动粘贴的规则也请手动移除。工具会把完整的原偏好备份到 `%LOCALAPPDATA%\SkyDiveSpeechBox\backups`，请妥善保管，勿分享。

## 开启自然打断

右键托盘 → **说话打断 · 仅在播音时检测 → 标准**。默认关闭。打开 Skydive 的麦克风，戴上耳机，让它「用五句短句讲一个旅行故事」，第二句时说「等一下」，安静三秒。应停止当前音频并丢弃这条回复的剩余片段。再问一个新问题，确认可以播报。

检测依据是播放期间 Windows 默认麦克风的音量峰值，不识别关键词，不保存麦克风音频。仅在同一 Windows 会话有 Skydive 进程时启用。若说话无效，先核对默认输入与蓝牙耳机、确认麦克风正在使用，再改「灵敏」。外放或噪声会误触，可选「低敏」或关闭。它只停止本地播音，不会取消助手正在执行的桌面任务。

## 训练与对比

1. 建议先准备几十条语速、语气和句式有变化的清晰录音，另留一部分未参与训练的句子做验证。程序下限是 2 条 train、1 条 val，仅够检查流程。改了 WAV 或标注后请换新名字重新 prepare。
2. 退出托盘释放显存，关闭其他 GPU 占用大的程序。第一次可把两个轮数都改成 1，确认能跑通。默认从基础权重开始。

~~~powershell
Copy-Item .\local\profiles\me\preview.wav .\data\before.wav
.\train.cmd me --gpt-epochs 5 --sovits-epochs 3
.\voice.cmd list
.\voice.cmd speak me "今天阳光很好，要不要一起出去走走？" --style 轻快
Invoke-Item .\local\profiles\me\preview.wav
~~~

第一阶段微调 GPT 语义模型，第二阶段微调 SoVITS 声学模型。每次在 `local\profiles\me\run-日期-时间` 下保留 training.jsonl、gpt.pt 和 sovits.pt。各阶段按验证损失选轮次，两个阶段都完成并通过权重有限值检查才更新配置。验证损失低不能保证声音更好。用相同的未见句子和语气试听，留意漏字、齿音、音高漂移和断句。若变差可切回基础模型或减少轮数。

~~~powershell
.\train.cmd me --continue-from-current --gpt-epochs 1 --sovits-epochs 1
~~~

此命令从当前选中的微调权重再训练，优化器重新初始化。训练中断不会自动续跑。显存不足时释放显存并换用较短、干净的样本，或先使用免训练的参考音色。

## 切换和回退

~~~powershell
.\voice.cmd list
.\voice.cmd tune me --speed 1.05 --temperature 0.8
.\voice.cmd select me base
.\voice.cmd use me
.\start.cmd
~~~

- speed 取 0.65–1.5，temperature 取 0.1–1.5。语速越高说得越快，温度调低通常更稳定。要回到某次训练，把 base 换成 list 输出的完整 run 名。
- 可为不同录音建立多个 profile。切换、重新训练或调参后退出并重开托盘。默认参考音色也依赖本机录音特征。
- 英语和日语假名属于实验性推理，训练入口使用普通话标注。英文优先查发音词典。可选运行 `.\.venv\Scripts\python.exe engine\phon.py` 在 CUDA 上训练本机英文拼读模型。日语请按发音输入假名。

## 数据与卸载

| 功能 | 数据和范围 |
| --- | --- |
| 本机记忆 | 明确要求后可记住非敏感偏好。保存在 local\memory.dpapi，受当前 Windows 用户保护。同一安装下切换助手账户仍共用，可在托盘查看、忘记。 |
| 任务回执和计时 | 托盘保留最近 40 条事件供本次运行查看。进度来自助手报告。支持一个本地倒计时，暂停或退出会取消。 |
| 系统播放声 | 「暂存最近 15 秒系统播放声」默认关闭。主动勾选后，Skydive 运行期间可能暂存所有应用的声音，包括通话，缓冲在内存中。设置会保留，使用后请关闭。实验性哼唱仅用于你有权使用的音频，需自行提供 32 kHz、3–10 秒稳定元音 local\profiles\me\hum.wav。 |
| 本机资料 | local\profiles 包含文字、可还原语音的特征、预览和权重。请按原始录音的敏感度保管。仅加载可信来源的模型。Skydive 自己的联网和屏幕权限由其客户端管理。 |

卸载时先撤销指令，退出托盘，备份要保留的录音和训练结果，再移除本地副本。可选配置工具的备份在项目目录之外。发布自己的分支前请检查 Git 暂存清单，不要强制添加本机数据。

## 排查与开发测试

- **只有文字**　先看托盘开窗和投递计数。没有开窗时检查进程、快捷键、账户规则和电脑操作权限。窗口打开但无正文时看焦点，勿反复尝试自动输入。已接收后无音频时用 speak 排查模型，再检查默认输出设备。
- **偶尔慢**　先等预热结束。托盘计时从本地开窗开始，无法计入之前的网络、模型思考和耳机缓冲时间。
- **依赖出错**　运行 `.\.venv\Scripts\python.exe -m pip check` 和 `.\voice.cmd verify`。在干净的 Python 3.11 x64 环境重试，确保目录可写。
- **本地验证**　从 neural 目录执行以下命令。第一项只测标注与模拟配置。后两项需要 Windows、完整环境和已准备的音色。先退出托盘，保持桌面空闲，窗口测试会短暂取得焦点。模拟音量和静音缓冲区测试不能代替真实耳机联调。

~~~powershell
py -3.11 -B -m unittest discover -s tests -v
.\build.cmd test
.\.venv\Scripts\python.exe tests\stream_barge_test.py
~~~
