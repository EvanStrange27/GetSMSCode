# GetSMSCode

[简体中文](README.zh-CN.md) · [Latest release](https://github.com/EvanStrange27/GetSMSCode/releases/latest)

When an SMS code appears in a Microsoft Phone Link notification on Windows, GetSMSCode copies it to your clipboard. Paste it into the sign-in field with **Ctrl+V**. The app runs in the notification area and recognizes 4–8 digit codes next to English or Chinese verification keywords.

## Install on Windows

You need x64 Windows 10 version 2004 (build 19041) or later, Windows App Installer, and the x64 .NET Desktop Runtime. On a new PC, choose **.NET Desktop Runtime 10, Windows x64**. Pair your phone in Phone Link and enable message notifications with visible previews. [Desktop Runtime download](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) · [Phone Link setup](https://support.microsoft.com/en-us/topic/phone-link-requirements-and-setup-cd2a1ee7-75a7-66a6-9d4e-bf22e735f9e3)

1. Download the project's public signing certificate. From its download folder, run the following in an **administrator PowerShell**. The command checks the certificate's SHA-256 fingerprint before trusting it on this PC. You do this once for this certificate. [GetSMSCode.cer](https://github.com/EvanStrange27/GetSMSCode/releases/latest/download/GetSMSCode.cer)

   ```powershell
   $cert = (Resolve-Path .\GetSMSCode.cer).Path
   if ((Get-FileHash $cert -Algorithm SHA256).Hash -ne '725F5EE4690148E68BB78FC9348E6B6978351B1F7C87506A215D7DE6331DF2A5') {
       throw 'Unexpected signing certificate'
   }
   Import-Certificate -FilePath $cert -CertStoreLocation Cert:\LocalMachine\TrustedPeople
   ```

2. Download and open the small **GetSMSCode.appinstaller** file as your usual Windows user. Choose **Install**, then launch **GetSMSCode** from Start. [Download the installer](https://github.com/EvanStrange27/GetSMSCode/releases/latest/download/GetSMSCode.appinstaller)
3. Allow notification access when Windows asks. Send yourself a message such as `Example verification code is 0123`. Once its Phone Link banner appears, paste into a blank text field. The leading zero is preserved.

## Get updates

Keep the installer link above. Installing through it lets Windows check GitHub for a newer signed package on launch and periodically in the background. To update manually, choose **Exit** in the tray menu and open a fresh download from the same link. Each release also publishes the MSIX and its SHA-256 checksum. [Stable installer](https://github.com/EvanStrange27/GetSMSCode/releases/latest/download/GetSMSCode.appinstaller) · [Checksums](https://github.com/EvanStrange27/GetSMSCode/releases/latest/download/SHA256SUMS.txt)

## Tray controls and privacy

| In the tray | What it does |
| --- | --- |
| Last code | Hover to see the most recent code. Click the menu item or double-click the icon to copy it again. |
| Auto-clear clipboard after 60s | Enabled by default. After an incoming code is copied, the app clears the current clipboard if its text still matches. Windows clipboard history and sync have separate settings. |
| Run at startup | Starts GetSMSCode at sign-in. You can also manage the packaged app in Windows **Settings → Apps → Startup**. |
| Open log | Opens local rolling logs. These record events and errors and omit message bodies, senders and code digits. |

Windows grants notification access across apps. GetSMSCode filters by the notification source before reading its text. Code matching takes place on your PC. The most recent code stays visible in the tray until another code arrives or you exit. If copying fails, first check that a **new** Phone Link banner shows the actual code. Older notifications are skipped on normal startup. A banner that only says “New message” gives the app no digits to copy.

## Source and credits

The recorded project history starts with the C# tray app and cites Microsoft’s notification-listener guide. It identifies no source files copied from another SMS utility. The project maintains its own matching rules, clipboard handling and envelope icon. [Source lineage and third-party notices](THIRD-PARTY-NOTICES.md)

| Upstream | Relationship |
| --- | --- |
| .NET and Windows Forms | The executable uses the .NET app host. The installed desktop framework supplies the tray icon, menus and clipboard. [Runtime](https://github.com/dotnet/runtime) · [Windows Forms](https://github.com/dotnet/winforms) |
| C#/WinRT and Windows SDK for .NET | The release ships the interop runtime and Windows API projection DLLs used to read notifications. [C#/WinRT](https://github.com/microsoft/CsWinRT) · [Targeting pack](https://www.nuget.org/packages/Microsoft.Windows.SDK.NET.Ref/10.0.19041.56) |
| Microsoft Phone Link | Mirrors the phone notification into Windows. [Phone Link messaging](https://support.microsoft.com/en-us/topic/setting-up-messages-in-the-phone-link-8fd55e28-1b8a-b77b-d23f-72b7a3ff2710) |

The project's own source and artwork are public for inspection. Their rights holders reserve all rights. Bundled third-party components retain their respective licenses.

## Build from source

On Windows with the .NET 8 SDK, run the build and offline self-test from the repository root.

```powershell
dotnet build GetSMSCode.csproj -c Release
dotnet .\bin\Release\net8.0-windows10.0.19041.0\GetSMSCode.dll --self-test
```

To listen to real notifications from a source build, install the Windows SDK, exit any running development copy, and run `.\scripts\Install-PackageIdentity.ps1`. Follow its one-time development certificate instructions, then open `Start-GetSMSCode.vbs`. Use the packaging script to produce a signed release and its update feed. [Release instructions](docs/releasing.md)
