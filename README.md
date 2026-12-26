# GPUDesk v1.8

在 Windows 上通过 SSH 同时查看多台 Linux 服务器的 NVIDIA 显卡、计算进程和磁盘余量。选好空闲显卡后，可以直接在内置终端进入对应服务器。远端无需安装常驻服务。

**[下载 Windows x64 程序](https://github.com/BiYing-bwcx/GPUDesk/releases/download/v1.8/GPUDesk-v1.8-Windows-x64.zip)** · [完整源码 ZIP](https://github.com/BiYing-bwcx/GPUDesk/releases/download/v1.8/GPUDesk-v1.8-Source.zip) · [SHA-256 校验值](https://github.com/BiYing-bwcx/GPUDesk/releases/download/v1.8/SHA256SUMS.txt) · [版本说明](https://github.com/BiYing-bwcx/GPUDesk/releases/tag/v1.8)

![GPUDesk v1.8 综合视图，展示两台演示主机的显卡、进程和磁盘余量](docs/overview.png)

本文截图均由程序的离线演示模式生成。首次启动时点击左下角 **查看演示** 就能试用，无需填写服务器信息。

## 安装与首次连接

1. 准备 64 位 Windows 10（1809 或更高版本）或 Windows 11，安装 .NET Framework 4.8 或更新的 4.x 版本。在 Windows「可选功能」中确认已安装 **OpenSSH 客户端**。内置终端还需要 Microsoft Edge WebView2 Runtime。
2. 下载并解压 **Windows x64 程序包** 到固定目录。程序未做代码签名，可在 PowerShell 中运行 `Get-FileHash .\GPUDesk-v1.8-Windows-x64.zip -Algorithm SHA256`，与发布页的校验值比对。双击 `GPUDesk.exe` 启动。
3. 确认远端 Linux 主机开放 SSH，当前账号可运行 `sh`、`awk`、`ps` 和 `df`。显卡信息需要可用的 `nvidia-smi`。安装 Python 3 有助于识别容器内的工作目录。
4. 退出演示，点击右上角 **添加服务器**。填写显示名称、主机名、IP 或 SSH 别名、用户名和端口（通常为 22）。使用密钥时可选择私钥文件。若使用密码，点击 **登录** 并按提示输入。
5. 首次连接请向管理员核对 SSH 主机指纹。登录成功后点击 **立即刷新**。重复添加即可同时监控多台服务器，左侧可按用户名和地址切换主机。

## 日常使用

| 想做什么 | 操作 |
| --- | --- |
| 找空闲显卡 | 在 **综合视图** 按「空闲卡数」排序，点击服务器旁的「展开」查看卡号、利用率、显存、温度和功耗。 |
| 减少页面内容 | 点击「全部收起」，再单独展开关心的服务器。点击「重置」恢复默认排序。 |
| 查显存占用者 | 在 **GPU 进程** 中搜索用户名、PID 或进程名。切换到 **系统进程** 查看其他进程。 |
| 找空间充足的磁盘 | 在 **磁盘空间** 按可用空间、总容量或使用率排序。再次点击同一列可切换顺序。使用率达到 90% 的挂载点会被突出显示。 |
| 打开远程终端 | 在 **SSH 终端** 选择主机并连接，点击终端区域输入命令。用 `Ctrl+Shift+C` 和 `Ctrl+Shift+V` 复制和粘贴。终端命令以远端登录账号的权限执行。 |
| 设置刷新频率 | 默认每小时采集一次。输入数值，选择小时或天，点击「应用」。支持最多两位小数，例如 0.5 小时。关闭「自动刷新」后仍可手动刷新。 |
| 留在后台 | 点击窗口右上角关闭按钮后，程序驻留系统托盘。双击托盘图标恢复窗口，右键选择「退出 GPUDesk」彻底退出。左下角可单独开启「开机自启」。 |

**空闲判定** 要求计算进程查询成功，卡上没有计算任务，利用率低于 5%，显存占用低于 256 MiB。监控数据是最近一次采样的结果，启动任务前建议手动刷新。

### 如何理解带星号的用户

![GPU 进程列表，按显卡显示用户、PID、进程名和占用显存](docs/gpu.png)

当 GPU 进程使用 `boot`、`user` 或 `root` 等共享账号时，GPUDesk 会根据该进程的 PID 查找工作目录，并尝试识别对应数据盘的一级目录。例如，工作目录为 `/data2/team-alpha/train` 时显示 **team-alpha \***。悬停可查看推断依据。星号表示目录推断，不能据此确认个人身份。权限不足或缺少可靠路径时保留系统账号。

### 跨服务器比较磁盘

![将不同服务器上的挂载点按总容量从大到小排列](docs/ranking.png)

## 配置与隐私

- 主机地址、账号、私钥路径和偏好设置保存在 `%LOCALAPPDATA%\GPUDesk\servers.json`。这些信息可直接读取，请勿公开配置目录。
- 成功验证后保存的密码由 Windows DPAPI 绑定到当前用户加密，保存在同一目录的 `credentials.dat`。再次启动时程序会尝试自动登录。不要将该文件、私钥、主机清单或真实监控截图提交到仓库。
- 在主机卡片中选择「编辑」或「移除」维护服务器。使用「管理密码」替换或忘记本地密码，远端账号密码不会随之修改。
- 完全退出或关闭终端会结束相应的 SSH 会话。长时间运行的任务请使用远端任务调度器或 `tmux` 管理。

## 常见问题

| 现象 | 排查方法 |
| --- | --- |
| 离线或待登录 | 先在 PowerShell 运行 `ssh -V`，再用相同的地址、端口和账号测试连接。网络恢复后可等待自动重试或立即刷新。主机指纹变更时，请先联系管理员确认。 |
| 在线但没有显卡数据 | 用同一账号在服务器执行 `nvidia-smi`，检查驱动、命令路径和设备访问权限。 |
| 磁盘查询失败或不完整 | 在远端执行 `df -h`，检查无权限访问或响应缓慢的挂载点。磁盘查询超时不会使已经取得的显卡数据失效。 |
| 终端无法打开 | 确认已安装 WebView2 Runtime，检查 Windows 自带的 OpenSSH 客户端能否独立连接。 |

## 从源码构建

解压完整源码包，在含有 `build.ps1` 的目录打开 PowerShell。构建脚本调用 64 位 .NET Framework 自带的 C# 编译器，依赖随源码提供。

```powershell
.\build.ps1
.\GPUDesk.exe
```

在带图形桌面的 Windows 环境运行测试。常规测试使用模拟数据，终端测试检查本地 SSH 客户端的启动与退出。

```powershell
.\build.ps1 -Test
.\test\Check.exe
.\test\Check.exe terminal
```

- `src/` 包含 WPF 界面、连接管理、采集脚本、终端页面和程序资源。
- `test/` 包含回归测试及可选的本机 SSH 回环测试。后者需要 Python、Paramiko 和 Git Bash。
- `vendor/` 包含构建所需的 WebView2 和 xterm.js 组件及其许可声明。
- `docs/` 包含演示截图。

## 许可证

GPUDesk 使用 [MIT 许可证](LICENSE)，允许商用、修改和再分发，请保留版权和许可声明。随附的第三方组件分别遵循 [WebView2](vendor/WebView2-LICENSE.txt)、[xterm.js](vendor/xterm-LICENSE.txt) 和 [Fit 插件](vendor/fit-LICENSE.txt) 的许可条款。

