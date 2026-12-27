# Windows 一键安装和音色训练

[下载安装器](https://github.com/feiwuzhuanyunche-cmyk/SkyDiveSpeechBox/releases/download/v0.2.0-beta/SkyDiveSpeechBox-Neural-v0.2.0-beta-Windows-x64.exe) · [发布页与校验文件](https://github.com/feiwuzhuanyunche-cmyk/SkyDiveSpeechBox/releases/tag/v0.2.0-beta) · [进阶命令和隐私说明](../README.md)

## 第一次安装

1. 使用 Windows 10 1803 或更高版本 / Windows 11 x64，需要 .NET Framework 4.8 和系统自带的 tar.exe。建议预留至少 15 GB。请在 Releases 的 Assets 里选择文件名以 Windows-x64.exe 结束的安装器。该文件未做商业代码签名。可在下载目录执行下方命令并对照 SHA256SUMS.txt，校验不符请勿运行。
2. 双击安装器。能使用 CUDA 12.4 的 NVIDIA 显卡可选「NVIDIA 显卡」，其他电脑选「CPU」。选 CPU 也能用参考录音创建音色、试听和播报，微调需要 CUDA。显卡设置可在安装页更改后重新安装。
3. 点击「一键安装」，等待六步检查完成。安装器自动配置独立 Python、GPT-SoVITS、PyTorch 和模型。下次从开始菜单打开 **SkyDiveSpeechBox Neural**，也可以再次双击同一安装程序。无需手动安装 Python 或 Git，无需修改系统 PATH。

~~~powershell
Get-FileHash .\SkyDiveSpeechBox-Neural-v0.2.0-beta-Windows-x64.exe -Algorithm SHA256
~~~

**下载前注意网络。** 这是联网安装器。首次将访问 GitHub、PyTorch、PyPI 和 Hugging Face。CUDA 版仅 PyTorch 约 2.53 GB，CPU 版约 207 MB，模型约 1.2 GB，另有依赖与缓存。安装器为自己的下载禁用应用层代理，无法绕过系统路由、透明代理或 VPN 的 TUN 模式。若不希望大文件经过 VPN，请先确认网络路由再开始。直连失败时请检查访问条件。安装器不自动改用代理，也不修改系统网络设置。

**复用本地模型。** 若已有 [清单](../models.json) 中全部文件，选中同时含 chinese-hubert-base、chinese-roberta-wwm-ext-large、gsv-v2final-pretrained 的父目录。安装器校验并复制缺少的模型，导入失败不会转联网下载模型。其他依赖仍需联网。已安装的模型校验通过后会直接复用。

## 制作第一个音色

只使用自己的录音或获明确授权的素材。无需提交给作者。先准备几条单人普通话 WAV，每条 1–12 秒，采样率至少 16 kHz，无背景音乐。建议每条一句，录音电平和环境一致。

1. 在「我的音色」输入新名字，例如「晴天」。点「从 WAV 建表」，一次选中同一个目录中的录音。逐条填入实际说出的台词，可选日常、轻快、轻柔、活泼。点「保存标注并选用」后，会在录音所在目录创建带时间的 CSV。已有 [CSV 标注](../clips.example.csv) 可以直接选择。
2. 先点击「生成新音色」，然后输入一条没录过的句子，点「合成并试听」。此时使用基础模型加参考录音，一条 train 也能用。试听文件会写入该音色目录的 preview.wav，再次合成会替换它。
3. 想进一步训练时，建议用几十条不同句式，留出一部分独立验证句。至少要有两条 train 和一条 val。建表时选够三条会默认把最后一条设为 val，验证行不作音色参考。若已建好音色又改动了素材或标注，请换新音色名重新生成。
4. 先退出语音托盘释放显存，确认选中对应音色。第一次可以把 GPT 和 SoVITS 都设为 1 轮检查流程，再按需调整，点击「开始微调」。本次训练从基础模型开始，完成后自动选择此次训练结果。再次试听，对比自然度、断句和漏字。下拉「版本」可选历史 run 或 base，再点「应用」。切换后重启托盘。

## 连接 Skydive

点「启动语音托盘」。先手动按 Ctrl + Alt + L，在独立白框输入测试短句，按回车试听。右键托盘复制指令，按[接入步骤](../README.md#接入助手)保存到 Skydive。没有设置入口时可选用[本地配置工具](../README.md#可选的本地配置工具)。默认不会修改账户。旧版规则先撤销，避免两套指令同时运行。

联动需要实际电脑操作权限，请在空桌面先测试。焦点错误请立即停止并检查草稿。自然打断默认关闭，在「说话打断」中选「标准」，开启 Skydive 麦克风，用耳机测试。可选的系统播放声暂存另有开关，默认关闭。

## 排查和移除

- 安装中断后再次运行。首选查看窗口底部日志。如果依赖或模型下载失败，请检查直连、磁盘空间和剩余流量。若 CUDA 验证失败，检查显卡驱动或换 CPU。缺少运行库时请使用 [Microsoft 官方 x64 运行库](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist)。
- 通过「打开安装目录」访问 `%LOCALAPPDATA%\SkyDiveSpeechBox\Neural-0.2.0`。命令行说明中的 neural 目录就在这里。修改过的程序文件不会被自动覆盖。
- 录音、CSV、特征、模型、试听文件和偏好属于私人数据，不要上传到公开仓库。卸载前先撤销 Skydive 指令，退出工作台和托盘，备份 neural\local\profiles 中需要的音色，然后移除该版本目录和开始菜单快捷方式。原始录音、录音目录中的 CSV、可选偏好备份和 pip 缓存不会自动删除。

## 源码构建与验证范围

安装器源代码是 v0.2.0-beta 标签创建后的增补。请从发布页获取带 installer 的源码附件，或检出包含本目录的提交。Windows x64 下从仓库根目录运行以下命令，构建仅使用本地编译器和白名单文件，产物在 dist。

~~~powershell
py -3.11 -B neural\installer\package.py --test
py -3.11 -B -m unittest discover -s neural\installer -v
~~~

运行时下载 [Python 3.11.18 独立发行版](https://github.com/astral-sh/python-build-standalone/releases/tag/20261215)，校验归档 SHA-256 后解压。GPT-SoVITS 按 [上游文件清单](upstream.json) 提取并校验，保留上游 LICENSE。其余组件见[依赖说明](../../DEPENDENCIES.md)。安装包不内置 Python、模型、个人声音或训练集。

测试覆盖 Windows 解包、快捷方式、界面、重复导入、校验失败处理及复用本地依赖的参考音色准备、两阶段 GPU 微调和生成 WAV。尚未在全新系统完整下载并测试所有在线依赖。
