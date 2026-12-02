# GetSMSCode

[English](README.md) · [最新版本](https://github.com/EvanStrange27/GetSMSCode/releases/latest)

手机收到短信后，如果微软“手机连接”（Phone Link）的 Windows 通知里显示了验证码，GetSMSCode 会把它复制到剪贴板。切回登录界面，按 **Ctrl+V** 即可粘贴。工具常驻系统托盘，能识别中英文验证关键词前后的 4–8 位数字，并保留开头的零。

## 安装

需要 x64 版 Windows 10 2004（内部版本 19041）或更高版本、Windows 应用安装程序（App Installer）和 x64 版 .NET 桌面运行时。新电脑请选择 **.NET Desktop Runtime 10 → Windows x64**。先在“手机连接”中配对手机，允许消息通知，并打开正文预览。[下载桌面运行时](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0) · [手机连接设置说明](https://support.microsoft.com/en-us/topic/phone-link-requirements-and-setup-cd2a1ee7-75a7-66a6-9d4e-bf22e735f9e3)

1. 下载项目的公开签名证书，在下载目录打开**管理员 PowerShell**，执行下方命令。它会先核对证书的 SHA-256，再将证书加入本机的“受信任人”。同一张证书只需设置一次。[下载 GetSMSCode.cer](https://github.com/EvanStrange27/GetSMSCode/releases/latest/download/GetSMSCode.cer)

   ```powershell
   $cert = (Resolve-Path .\GetSMSCode.cer).Path
   if ((Get-FileHash $cert -Algorithm SHA256).Hash -ne '725F5EE4690148E68BB78FC9348E6B6978351B1F7C87506A215D7DE6331DF2A5') {
       throw '签名证书指纹不匹配'
   }
   Import-Certificate -FilePath $cert -CertStoreLocation Cert:\LocalMachine\TrustedPeople
   ```

2. 用平时的 Windows 账户下载并打开 **GetSMSCode.appinstaller**，点击“安装”，然后从开始菜单启动 **GetSMSCode**。[下载安装程序](https://github.com/EvanStrange27/GetSMSCode/releases/latest/download/GetSMSCode.appinstaller)
3. 第一次启动时允许访问通知。可以给自己发一条“示例验证码是 0123”，等“手机连接”的横幅显示正文，再到空白文本框粘贴，检查结果是否为 `0123`。

## 更新

通过上面的固定链接安装后，Windows 会在启动时及后台定期从 GitHub 检查新的签名包。想立即更新，可以在托盘菜单选择 **Exit**，再从同一链接下载并打开安装程序。每个发行版也提供 MSIX 离线包和 SHA-256 校验文件。[固定更新入口](https://github.com/EvanStrange27/GetSMSCode/releases/latest/download/GetSMSCode.appinstaller) · [校验文件](https://github.com/EvanStrange27/GetSMSCode/releases/latest/download/SHA256SUMS.txt)

## 托盘操作与隐私

| 菜单项 | 用法 |
| --- | --- |
| Last code | 将鼠标停在图标上可以查看最近的验证码。点击菜单项或双击图标可以再次复制。 |
| Auto-clear clipboard after 60s | 默认开启。收到验证码并复制后的第 60 秒，如果当前剪贴板文字仍等于该验证码，就清空它。Windows 的剪贴板历史和跨设备同步单独管理。 |
| Run at startup | 设置登录时启动。发行版也可以在 Windows 的“设置 → 应用 → 启动”中管理。 |
| Open log | 打开本地滚动日志。日志记录运行事件和错误，省略短信正文、发送人及验证码数字。 |

Windows 的通知授权覆盖多个应用。GetSMSCode 先筛选通知来源，再读取正文，所有识别均在本机完成。最近一次验证码会保留在托盘里，直到收到下一条或退出程序。若没有自动复制，先看**新到达**的“手机连接”通知是否显示了实际数字。普通启动会跳过已有通知。只显示“有新消息”的横幅无法提供验证码。

## 源码来源与致谢

现有开发记录从本项目的 C# 托盘程序开始，原始设计参考了微软的通知监听文档。可核实的历史中没有从其他短信工具复制源文件的记录。验证码规则、剪贴板处理和信封图标均在本项目中维护。[代码来源、具体版本与第三方声明](THIRD-PARTY-NOTICES.md)

| 上游 | 与本项目的关系 |
| --- | --- |
| .NET 与 Windows Forms | 可执行文件使用 .NET 应用宿主，系统安装的桌面框架提供托盘、菜单和剪贴板接口。[.NET Runtime](https://github.com/dotnet/runtime) · [Windows Forms](https://github.com/dotnet/winforms) |
| C#/WinRT 与 Windows SDK for .NET | 发行包包含互操作运行库及 Windows API 投影 DLL，供 C# 调用 Windows 通知接口。[C#/WinRT](https://github.com/microsoft/CsWinRT) · [Windows SDK 目标包](https://www.nuget.org/packages/Microsoft.Windows.SDK.NET.Ref/10.0.19041.56) |
| 微软“手机连接” | 将手机消息映射为 Windows 通知，由用户自行配对。[手机连接消息功能](https://support.microsoft.com/en-us/topic/setting-up-messages-in-the-phone-link-8fd55e28-1b8a-b77b-d23f-72b7a3ff2710) |

本项目自身的源码和图标公开供查看，权利人保留全部权利。随包第三方组件沿用各自的许可证。

## 从源码构建

在装有 .NET 8 SDK 的 Windows 电脑上，于仓库根目录运行构建和离线自测。

```powershell
dotnet build GetSMSCode.csproj -c Release
dotnet .\bin\Release\net8.0-windows10.0.19041.0\GetSMSCode.dll --self-test
```

要让源码构建版监听实际通知，请安装 Windows SDK，退出正在运行的开发版，再运行 `.\scripts\Install-PackageIdentity.ps1`。按提示完成一次性开发证书信任后，双击 `Start-GetSMSCode.vbs` 启动。维护者可用发布脚本生成签名包和更新清单。[版本发布说明](docs/releasing.md)
