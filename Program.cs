using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;
using Windows.ApplicationModel;
using Windows.Storage;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace GetSMSCode;

internal static class Program
{
    internal static bool IsReleasePackage { get; } = HasReleaseIdentity();

    private static bool HasReleaseIdentity()
    {
        try
        {
            return Package.Current.Id.Name == "GetSMSCode.Desktop";
        }
        catch (Exception ex) when (ex is InvalidOperationException || ex.HResult == unchecked((int)0x80073D54))
        {
            return false;
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        TrySetConsoleOutputEncoding();

        if (args.Contains("--self-test", StringComparer.OrdinalIgnoreCase))
        {
            return RunSelfTest();
        }

        if (args.Contains("--clipboard-test", StringComparer.OrdinalIgnoreCase))
        {
            return RunClipboardTest();
        }

        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) is false)
        {
            Console.Error.WriteLine("Windows 10 build 19041 or later is required.");
            return 1;
        }

        var listener = UserNotificationListener.Current;
        if (args.Contains("--request-access", StringComparer.OrdinalIgnoreCase))
        {
            var status = listener.RequestAccessAsync().AsTask().GetAwaiter().GetResult();
            Console.WriteLine($"Notification access status: {status}");
            return status == UserNotificationListenerAccessStatus.Allowed ? 0 : 2;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var singleInstance = AcquireSingleInstance(args);

        using var logger = new RollingLog();
        Application.ThreadException += (_, e) => logger.Error($"UI thread exception: {e.Exception}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => logger.Error($"Unhandled exception: {e.ExceptionObject}");

        try
        {
            using var context = new TrayApplicationContext(listener, logger, args);
            Application.Run(context);
        }
        catch (Exception ex)
        {
            logger.Error($"Fatal startup/runtime failure: {ex}");
            throw;
        }

        return 0;
    }

    private static void TrySetConsoleOutputEncoding()
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (IOException)
        {
            // WinExe starts without a console during normal tray launches.
        }
    }

    private static int RunClipboardTest()
    {
        const string testText = "GetSMSCodeClipboardTest";

        try
        {
            Clipboard.SetText(testText);
            return Clipboard.ContainsText() && Clipboard.GetText() == testText ? 0 : 1;
        }
        catch
        {
            return 2;
        }
    }

    private static Mutex AcquireSingleInstance(string[] args)
    {
        var name = IsReleasePackage ? @"Local\GetSMSCode.Desktop.Tray" : @"Local\GetSMSCode.Tray";
        var mutex = new Mutex(initiallyOwned: true, name, out var isFirstInstance);
        if (isFirstInstance)
        {
            return mutex;
        }

        var shouldRestart = args.Contains("--replace-existing", StringComparer.OrdinalIgnoreCase);
        if (!shouldRestart)
        {
            shouldRestart = MessageBox.Show(
                "GetSMSCode is already running. Restart it and create a fresh tray icon?",
                "GetSMSCode",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) == DialogResult.Yes;
        }

        if (!shouldRestart)
        {
            mutex.Dispose();
            Environment.Exit(0);
        }

        StopExistingInstances();
        try
        {
            if (mutex.WaitOne(TimeSpan.FromSeconds(5)))
            {
                return mutex;
            }
        }
        catch (AbandonedMutexException)
        {
            // Windows transfers ownership when the previous tray process exits abruptly.
            return mutex;
        }

        mutex.Dispose();
        throw new InvalidOperationException("Could not acquire the GetSMSCode single-instance lock.");
    }

    private static void StopExistingInstances()
    {
        var current = Environment.ProcessId;
        var currentPath = Environment.ProcessPath ?? Application.ExecutablePath;
        foreach (var process in Process.GetProcessesByName("GetSMSCode"))
        {
            using (process)
            {
                if (process.Id == current)
                {
                    continue;
                }

                try
                {
                    var path = process.MainModule?.FileName;
                    if (!string.Equals(path, currentPath, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    process.Kill();
                    process.WaitForExit(3000);
                }
                catch
                {
                    // If another integrity level owns the process, leave it alone.
                }
            }
        }
    }

    private static int RunSelfTest()
    {
        var extractor = new CodeExtractor();
        var samples = new Dictionary<string, string?>
        {
            ["示例服务：您的验证码是 112233。"] = "112233",
            ["Example verification code is 0123."] = "0123",
            ["Example OTP: 12345678"] = "12345678",
            ["246810 是您的登录验证码。"] = "246810",
            ["Example order number 123456789 has shipped."] = null,
            ["Code 123456789"] = null,
            ["123456789 is your verification code"] = null,
            ["Example card ending in 1234"] = null
        };

        foreach (var (text, expected) in samples)
        {
            var actual = extractor.TryExtract(text);
            if (actual == expected)
            {
                continue;
            }

            Console.Error.WriteLine($"Self-test failed. Expected={expected ?? "<null>"}, Actual={actual ?? "<null>"}, Text={text}");
            return 1;
        }

        if (!RunStartupCommandSelfTest())
        {
            return 1;
        }

        Console.WriteLine($"Self-test passed: extractor {samples.Count}/{samples.Count}, startup commands 6/6");
        return 0;
    }

    private static bool RunStartupCommandSelfTest()
    {
        var sampleRoot = Path.Combine(Path.GetTempPath(), "Example App", "示例");
        var exe = Path.Combine(sampleRoot, "GetSMSCode.exe");
        var launcher = Path.Combine(sampleRoot, "Start-GetSMSCode.vbs");
        string[] launchers = [launcher];
        var samples = new Dictionary<string, bool>
        {
            [$"\"{exe}\""] = true,
            [$"\"{exe}\" --replace-existing"] = true,
            [$"wscript.exe \"{launcher}\""] = true,
            [$"powershell.exe -Command \"Start-Process -FilePath '{exe}' -ArgumentList '--replace-existing'\""] = true,
            [StartupManager.BuildStartupScript(exe)] = true,
            [Path.Combine(Path.GetTempPath(), "Other App", "GetSMSCode.exe")] = false
        };

        foreach (var (command, expected) in samples)
        {
            var actual = StartupManager.IsStartupCommandForApp(command, exe, launchers);
            if (actual == expected)
            {
                continue;
            }

            Console.Error.WriteLine($"Startup self-test failed. Expected={expected}, Actual={actual}, Command={command}");
            return false;
        }

        return true;
    }
}

internal sealed class TrayApplicationContext : ApplicationContext
{
    private static readonly TimeSpan ClipboardTtl = TimeSpan.FromSeconds(60);

    private readonly UserNotificationListener listener;
    private readonly RollingLog log;
    private readonly PhoneLinkNotificationFilter filter = new();
    private readonly CodeExtractor extractor = new();
    private readonly ProcessedNotificationCache processed = new();
    private readonly CancellationTokenSource cancellation = new();
    private readonly TrayHostForm hostForm = new();
    private readonly System.Windows.Forms.Timer trayRefreshTimer = new();
    private readonly System.Windows.Forms.Timer statusResetTimer = new();
    private readonly TrayIconPalette iconPalette = new();
    private NotifyIcon? notifyIcon;
    private TrayIconState currentIconState = TrayIconState.Idle;
    private readonly ToolStripMenuItem autoStartItem;
    private readonly ToolStripMenuItem lastCodeItem;
    private readonly ToolStripMenuItem autoClearItem;
    private string? lastCode;
    private StartupTask? packagedStartupTask;
    private bool disposed;

    public TrayApplicationContext(UserNotificationListener listener, RollingLog log, string[] args)
    {
        this.listener = listener;
        this.log = log;
        MainForm = hostForm;
        hostForm.Shown += (_, _) => hostForm.HideFromDesktop();

        autoStartItem = new ToolStripMenuItem("Run at startup")
        {
            Enabled = !Program.IsReleasePackage
        };
        autoStartItem.Click += async (_, _) => await ToggleAutoStartAsync();

        lastCodeItem = new ToolStripMenuItem("Last code: none");
        lastCodeItem.Click += (_, _) => CopyLastCode();

        autoClearItem = new ToolStripMenuItem("Auto-clear clipboard after 60s")
        {
            CheckOnClick = true,
            Checked = AppSettings.AutoClearEnabled
        };
        autoClearItem.CheckedChanged += (_, _) =>
        {
            AppSettings.AutoClearEnabled = autoClearItem.Checked;
            log.Info($"Auto-clear clipboard set to {autoClearItem.Checked}.");
        };

        var openLogItem = new ToolStripMenuItem("Open log");
        openLogItem.Click += (_, _) => OpenLog();

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => ExitApplication();

        hostForm.HandleCreated += (_, _) =>
        {
            CreateTrayIcon(openLogItem, exitItem);
            trayRefreshTimer.Interval = 5000;
            trayRefreshTimer.Tick += (_, _) => RefreshTrayIcon();
            trayRefreshTimer.Start();
        };
        statusResetTimer.Tick += (_, _) =>
        {
            statusResetTimer.Stop();
            if (currentIconState == TrayIconState.Success)
            {
                SetTrayIconState(TrayIconState.Idle);
            }
        };

        log.Info("GetSMSCode tray application started.");
        if (Program.IsReleasePackage)
        {
            _ = InitializePackagedStartupAsync();
        }
        _ = InitializeNotificationListenerAsync(args);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (disposed)
            {
                base.Dispose(disposing);
                return;
            }

            disposed = true;
            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            listener.NotificationChanged -= OnNotificationChanged;
            trayRefreshTimer.Stop();
            trayRefreshTimer.Dispose();
            statusResetTimer.Stop();
            statusResetTimer.Dispose();
            if (notifyIcon is not null)
            {
                notifyIcon.Visible = false;
                notifyIcon.Dispose();
            }
            iconPalette.Dispose();
            hostForm.Dispose();
            cancellation.Dispose();
        }

        base.Dispose(disposing);
    }

    private async Task InitializeNotificationListenerAsync(string[] args)
    {
        var accessStatus = await listener.RequestAccessAsync();
        if (accessStatus != UserNotificationListenerAccessStatus.Allowed)
        {
            ReportUnexpectedError($"Notification access denied: {accessStatus}.");
            notifyIcon?.ShowBalloonTip(5000, "GetSMSCode", "Notification access is not allowed.", ToolTipIcon.Warning);
            return;
        }

        listener.NotificationChanged += OnNotificationChanged;
        if (args.Contains("--scan-existing", StringComparer.OrdinalIgnoreCase))
        {
            await ScanNotificationsAsync(cancellation.Token);
        }
        else
        {
            await MarkExistingNotificationsProcessedAsync(cancellation.Token);
        }

        notifyIcon?.ShowBalloonTip(2000, "GetSMSCode", "Listening for Phone Link verification codes.", ToolTipIcon.Info);
        log.Info("Notification listener initialized.");
    }

    private async void OnNotificationChanged(UserNotificationListener sender, UserNotificationChangedEventArgs args)
    {
        if (args.ChangeKind != UserNotificationChangedKind.Added)
        {
            return;
        }

        await ScanNotificationsAsync(cancellation.Token);
    }

    private async Task ScanNotificationsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<UserNotification> notifications;
        try
        {
            notifications = await listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            ReportUnexpectedError($"Failed to read notifications: {ex}");
            return;
        }

        foreach (var notification in notifications.OrderByDescending(static item => item.CreationTime))
        {
            if (processed.Contains(notification))
            {
                continue;
            }

            processed.Add(notification);
            HandleNotification(notification);
        }
    }

    private async Task MarkExistingNotificationsProcessedAsync(CancellationToken cancellationToken)
    {
        try
        {
            var notifications = await listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask(cancellationToken);
            foreach (var notification in notifications)
            {
                processed.Add(notification);
            }

            log.Info($"Marked {notifications.Count} existing notifications as already processed.");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ReportUnexpectedError($"Failed to initialize notification cache: {ex}");
        }
    }

    private void HandleNotification(UserNotification notification)
    {
        try
        {
            var appName = notification.AppInfo.DisplayInfo.DisplayName;
            var appUserModelId = notification.AppInfo.AppUserModelId;
            if (!filter.IsPhoneLink(appName, appUserModelId))
            {
                return;
            }

            var text = NotificationTextReader.ReadText(notification.Notification);
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            var code = extractor.TryExtract(text);
            if (code is null)
            {
                return;
            }

            PostToUi(() => AcceptCode(code));
        }
        catch (Exception ex)
        {
            ReportUnexpectedError($"Failed to handle notification: {ex}");
        }
    }

    private void AcceptCode(string code)
    {
        lastCode = code;
        UpdateLastCodeUi();
        SetClipboardText(code, "notification");

        if (autoClearItem.Checked)
        {
            _ = ClearClipboardLaterIfUnchangedAsync(code);
        }
    }

    private async Task ClearClipboardLaterIfUnchangedAsync(string expectedCode)
    {
        try
        {
            await Task.Delay(ClipboardTtl, cancellation.Token);
            PostToUi(() =>
            {
                if (!autoClearItem.Checked)
                {
                    return;
                }

                if (Clipboard.ContainsText() && Clipboard.GetText() == expectedCode)
                {
                    Clipboard.Clear();
                    log.Info("Captured code cleared from clipboard.");
                }
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ReportUnexpectedError($"Failed to clear clipboard: {ex}");
        }
    }

    private void CopyLastCode()
    {
        if (string.IsNullOrWhiteSpace(lastCode))
        {
            notifyIcon?.ShowBalloonTip(2000, "GetSMSCode", "No verification code captured yet.", ToolTipIcon.Info);
            return;
        }

        SetClipboardText(lastCode, "tray menu");
    }

    private async Task InitializePackagedStartupAsync()
    {
        try
        {
            packagedStartupTask = await StartupTask.GetAsync("GetSMSCodeStartup");
            UpdateAutoStartUi();
            autoStartItem.Enabled = true;
        }
        catch (Exception ex)
        {
            ReportUnexpectedError($"Unable to read the Windows startup task: {ex.Message}");
        }
    }

    private async Task ToggleAutoStartAsync()
    {
        var enabled = !autoStartItem.Checked;
        autoStartItem.Enabled = false;
        try
        {
            if (packagedStartupTask is { } task)
            {
                if (enabled)
                {
                    await task.RequestEnableAsync();
                }
                else
                {
                    task.Disable();
                }
            }
            else
            {
                StartupManager.SetEnabled(enabled);
            }
            UpdateAutoStartUi();
            if (autoStartItem.Checked != enabled)
            {
                throw new InvalidOperationException("Check GetSMSCode in Windows Settings > Apps > Startup.");
            }

            log.Info($"Run at startup set to {enabled}.");
        }
        catch (Exception ex)
        {
            ReportUnexpectedError($"Failed to update startup setting: {ex}");
            notifyIcon?.ShowBalloonTip(4000, "GetSMSCode", ex.Message, ToolTipIcon.Warning);
        }
        finally
        {
            autoStartItem.Enabled = true;
        }
    }

    private void OpenLog()
    {
        try
        {
            Process.Start(new ProcessStartInfo(log.CurrentPath)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ReportUnexpectedError($"Failed to open log file: {ex}");
            notifyIcon?.ShowBalloonTip(4000, "GetSMSCode", "Failed to open log file.", ToolTipIcon.Error);
        }
    }

    private void ExitApplication()
    {
        log.Info("GetSMSCode tray application exiting.");
        if (notifyIcon is not null)
        {
            notifyIcon.Visible = false;
        }
        ExitThread();
    }

    private void SetClipboardText(string text, string source)
    {
        const int attempts = 5;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                log.Info($"Verification code copied from {source}.");
                SetCodeCapturedIconState();
                return;
            }
            catch (Exception ex)
            {
                if (attempt == attempts)
                {
                    ReportUnexpectedError($"Clipboard write failed from {source}: {ex.Message}");
                    notifyIcon?.ShowBalloonTip(4000, "GetSMSCode", "Failed to write to the clipboard.", ToolTipIcon.Error);
                    return;
                }
                ReportUnexpectedError($"Clipboard write attempt {attempt} failed from {source}: {ex.Message}");
                Thread.Sleep(80);
            }
        }
    }

    private void ReportUnexpectedError(string message)
    {
        log.Error(message);
        SetTrayIconState(TrayIconState.Error);
    }

    private void SetCodeCapturedIconState()
    {
        SetTrayIconState(TrayIconState.Success);
        statusResetTimer.Stop();
        statusResetTimer.Interval = autoClearItem.Checked
            ? (int)ClipboardTtl.TotalMilliseconds
            : 30000;
        statusResetTimer.Start();
    }

    private void SetTrayIconState(TrayIconState state)
    {
        if (notifyIcon is null)
        {
            return;
        }

        currentIconState = state;
        notifyIcon.Icon = iconPalette.GetIcon(state);
    }

    private void CreateTrayIcon(ToolStripMenuItem openLogItem, ToolStripMenuItem exitItem)
    {
        if (notifyIcon is not null)
        {
            return;
        }

        notifyIcon = new NotifyIcon
        {
            Icon = iconPalette.GetIcon(TrayIconState.Idle),
            Text = "GetSMSCode - no code yet",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip()
        };
        notifyIcon.ContextMenuStrip.Items.AddRange(
        [
            autoStartItem,
            lastCodeItem,
            autoClearItem,
            openLogItem,
            new ToolStripSeparator(),
            exitItem
        ]);
        notifyIcon.DoubleClick += (_, _) => CopyLastCode();
        RefreshTrayIcon();
        log.Info("Tray icon created and made visible.");
    }

    private void RefreshTrayIcon()
    {
        if (notifyIcon is null)
        {
            return;
        }

        notifyIcon.Visible = false;
        notifyIcon.Visible = true;
        UpdateAutoStartUi();
        UpdateLastCodeUi();
    }

    private void UpdateAutoStartUi()
    {
        autoStartItem.Checked = Program.IsReleasePackage
            ? packagedStartupTask?.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy
            : StartupManager.IsEnabled();
    }

    private void PostToUi(Action action)
    {
        if (hostForm.IsDisposed)
        {
            return;
        }

        hostForm.BeginInvoke(action);
    }

    private void UpdateLastCodeUi()
    {
        var text = string.IsNullOrWhiteSpace(lastCode) ? "Last code: none" : $"Last code: {lastCode}";
        lastCodeItem.Text = text;
        if (notifyIcon is not null)
        {
            notifyIcon.Text = TruncateTooltip(string.IsNullOrWhiteSpace(lastCode)
                ? "GetSMSCode - no code yet"
                : $"GetSMSCode - last code: {lastCode}");
        }
    }

    private static string TruncateTooltip(string value)
    {
        return value.Length <= 63 ? value : value[..63];
    }
}

internal enum TrayIconState
{
    Idle,
    Success,
    Error
}

internal sealed class TrayIconPalette : IDisposable
{
    private readonly Icon idle = CreateIcon(Color.FromArgb(32, 110, 220));
    private readonly Icon success = CreateIcon(Color.FromArgb(40, 170, 85));
    private readonly Icon error = CreateIcon(Color.FromArgb(210, 55, 55));

    public Icon GetIcon(TrayIconState state)
    {
        return state switch
        {
            TrayIconState.Success => success,
            TrayIconState.Error => error,
            _ => idle
        };
    }

    public void Dispose()
    {
        idle.Dispose();
        success.Dispose();
        error.Dispose();
    }

    private static Icon CreateIcon(Color color)
    {
        using var bitmap = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        using var background = new SolidBrush(color);
        graphics.FillEllipse(background, 1, 1, 30, 30);

        using var envelopeFill = new SolidBrush(Color.White);
        using var envelopePen = new Pen(Color.White, 2);
        using var flapPen = new Pen(color, 2);

        var envelope = new Rectangle(7, 10, 18, 13);
        graphics.FillRectangle(envelopeFill, envelope);
        graphics.DrawRectangle(envelopePen, envelope);
        graphics.DrawLine(flapPen, 8, 11, 16, 17);
        graphics.DrawLine(flapPen, 24, 11, 16, 17);
        graphics.DrawLine(flapPen, 8, 22, 14, 16);
        graphics.DrawLine(flapPen, 24, 22, 18, 16);

        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}

internal sealed class TrayHostForm : Form
{
    public TrayHostForm()
    {
        Text = "GetSMSCode";
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        Size = new System.Drawing.Size(1, 1);
        Location = new System.Drawing.Point(-32000, -32000);
        Opacity = 0;
    }

    public void HideFromDesktop()
    {
        Show();
        Hide();
    }
}

internal static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "GetSMSCode";
    private const string StartupArgument = "--replace-existing";
    private const string LauncherScriptName = "Start-GetSMSCode.vbs";
    private const string StartupScriptName = "GetSMSCode.vbs";

    public static bool IsEnabled()
    {
        if (StartupScriptReferencesApp(GetStartupScriptPath(), GetExecutablePath()))
        {
            return true;
        }

        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        var value = key?.GetValue(ValueName)?.ToString();
        return IsStartupCommandForApp(value, GetExecutablePath(), GetLauncherScriptPathCandidates());
    }

    public static void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            WriteStartupScript(GetStartupScriptPath(), GetExecutablePath());
            TryDeleteLegacyRunValue();
        }
        else
        {
            TryDeleteStartupScript(GetStartupScriptPath());
            TryDeleteLegacyRunValue();
        }
    }

    internal static bool IsStartupCommandForApp(
        string? command,
        string executablePath,
        IEnumerable<string>? launcherScriptPaths = null)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return false;
        }

        if (CommandReferencesPath(command, executablePath))
        {
            return true;
        }

        return launcherScriptPaths?.Any(path => CommandReferencesPath(command, path)) is true;
    }

    private static string GetStartupScriptPath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            StartupScriptName);
    }

    private static bool StartupScriptReferencesApp(string scriptPath, string executablePath)
    {
        if (!File.Exists(scriptPath))
        {
            return false;
        }

        try
        {
            return IsStartupCommandForApp(File.ReadAllText(scriptPath), executablePath);
        }
        catch
        {
            return false;
        }
    }

    private static void WriteStartupScript(string scriptPath, string executablePath)
    {
        var directory = Path.GetDirectoryName(scriptPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(scriptPath, BuildStartupScript(executablePath), Encoding.Unicode);
    }

    internal static string BuildStartupScript(string executablePath)
    {
        return string.Join(Environment.NewLine,
        [
            "Option Explicit",
            "Dim shell",
            "Set shell = CreateObject(\"WScript.Shell\")",
            $"shell.Run \"\"\"{EscapeVbsString(executablePath)}\"\" {StartupArgument}\", 0, False",
            string.Empty
        ]);
    }

    private static string EscapeVbsString(string value)
    {
        return value.Replace("\"", "\"\"");
    }

    private static void TryDeleteStartupScript(string scriptPath)
    {
        try
        {
            if (File.Exists(scriptPath))
            {
                File.Delete(scriptPath);
            }
        }
        catch
        {
        }
    }

    private static void TryDeleteLegacyRunValue()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch
        {
        }
    }

    private static string GetExecutablePath()
    {
        return Environment.ProcessPath ?? Application.ExecutablePath;
    }

    private static IEnumerable<string> GetLauncherScriptPathCandidates()
    {
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddDirectory(AppContext.BaseDirectory);
        AddDirectory(Path.GetDirectoryName(GetExecutablePath()));

        foreach (var directory in directories.ToArray())
        {
            var parent = Directory.GetParent(directory);
            for (var depth = 0; parent is not null && depth < 5; depth++)
            {
                AddDirectory(parent.FullName);
                parent = parent.Parent;
            }
        }

        foreach (var directory in directories)
        {
            yield return Path.Combine(directory, LauncherScriptName);
        }

        void AddDirectory(string? directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                return;
            }

            try
            {
                directories.Add(Path.GetFullPath(directory));
            }
            catch
            {
                directories.Add(directory);
            }
        }
    }

    private static bool CommandReferencesPath(string command, string path)
    {
        var normalizedPath = NormalizePathForComparison(path);
        if (string.IsNullOrWhiteSpace(normalizedPath))
        {
            return false;
        }

        foreach (var commandPath in ExtractCommandPaths(command))
        {
            if (string.Equals(
                NormalizePathForComparison(commandPath),
                normalizedPath,
                StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return NormalizeCommandForComparison(command)
            .Contains(normalizedPath, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> ExtractCommandPaths(string command)
    {
        const string extensions = "exe|vbs|cmd|bat|ps1";
        foreach (Match match in Regex.Matches(
            command,
            $@"[""'](?<path>[A-Za-z]:\\[^""']+\.({extensions}))[""']",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            yield return match.Groups["path"].Value;
        }

        foreach (Match match in Regex.Matches(
            command,
            $@"(?<path>[A-Za-z]:\\[^\s""']+\.({extensions}))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            yield return match.Groups["path"].Value;
        }
    }

    private static string NormalizePathForComparison(string path)
    {
        var trimmed = path.Trim().Trim('"', '\'');
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return string.Empty;
        }

        try
        {
            return Path.GetFullPath(trimmed).TrimEnd('\\');
        }
        catch
        {
            return trimmed.TrimEnd('\\');
        }
    }

    private static string NormalizeCommandForComparison(string command)
    {
        return command.Trim().Trim('"', '\'');
    }
}

internal static class AppSettings
{
    private const string SettingsKeyPath = @"Software\GetSMSCode";
    private const string AutoClearValueName = "AutoClearClipboard";

    public static bool AutoClearEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsKeyPath, writable: false);
            var value = key?.GetValue(AutoClearValueName);
            return value is null || Convert.ToInt32(value) != 0;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath, writable: true);
            key.SetValue(AutoClearValueName, value ? 1 : 0, RegistryValueKind.DWord);
        }
    }
}

internal sealed class RollingLog : IDisposable
{
    private const long MaxBytes = 1024 * 1024;
    private readonly object sync = new();
    private readonly string logDirectory;

    public RollingLog()
    {
        logDirectory = Path.Combine(
            Program.IsReleasePackage ? ApplicationData.Current.LocalFolder.Path : AppContext.BaseDirectory,
            "logs");
        Directory.CreateDirectory(logDirectory);
        Info("Logger initialized.");
    }

    public string CurrentPath => Path.Combine(logDirectory, "GetSMSCode.log");

    public void Info(string message)
    {
        Write("INFO", message);
    }

    public void Error(string message)
    {
        Write("ERROR", message);
    }

    public void Dispose()
    {
        Info("Logger disposed.");
    }

    private void Write(string level, string message)
    {
        lock (sync)
        {
            RollIfNeeded();
            var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] {message}{Environment.NewLine}";
            File.AppendAllText(CurrentPath, line, Encoding.UTF8);
        }
    }

    private void RollIfNeeded()
    {
        var current = CurrentPath;
        if (!File.Exists(current) || new FileInfo(current).Length < MaxBytes)
        {
            return;
        }

        var oldest = Path.Combine(logDirectory, "GetSMSCode.2.log");
        var middle = Path.Combine(logDirectory, "GetSMSCode.1.log");

        if (File.Exists(oldest))
        {
            File.Delete(oldest);
        }

        if (File.Exists(middle))
        {
            File.Move(middle, oldest);
        }

        File.Move(current, middle);
    }
}

internal sealed class PhoneLinkNotificationFilter
{
    private static readonly string[] NameHints =
    [
        "Phone Link",
        "\u624b\u673a\u8fde\u63a5",
        "Your Phone",
        "Link to Windows",
        "\u8fde\u63a5\u81f3 Windows"
    ];

    private static readonly string[] AppIdHints =
    [
        "Microsoft.YourPhone",
        "MicrosoftWindows.Client.CBS"
    ];

    public bool IsPhoneLink(string? displayName, string? appUserModelId)
    {
        return ContainsAny(displayName, NameHints) || ContainsAny(appUserModelId, AppIdHints);
    }

    private static bool ContainsAny(string? value, IEnumerable<string> hints)
    {
        return !string.IsNullOrWhiteSpace(value)
            && hints.Any(hint => value.Contains(hint, StringComparison.OrdinalIgnoreCase));
    }
}

internal sealed partial class CodeExtractor
{
    private static readonly Regex KeywordBeforeCode = KeywordBeforeCodeRegex();
    private static readonly Regex CodeBeforeKeyword = CodeBeforeKeywordRegex();

    public string? TryExtract(string text)
    {
        var match = KeywordBeforeCode.Match(text);
        if (match.Success)
        {
            return match.Groups["code"].Value;
        }

        match = CodeBeforeKeyword.Match(text);
        return match.Success ? match.Groups["code"].Value : null;
    }

    [GeneratedRegex(@"(?i)(\u9a8c\u8bc1\u7801|\u6821\u9a8c\u7801|\u52a8\u6001\u7801|verification\s*code|otp|code)[^\d]{0,20}(?<code>\d{4,8})(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex KeywordBeforeCodeRegex();

    [GeneratedRegex(@"(?i)(?<!\d)(?<code>\d{4,8})(?!\d)[^\n]{0,20}(\u9a8c\u8bc1\u7801|\u6821\u9a8c\u7801|\u52a8\u6001\u7801|verification\s*code|otp)", RegexOptions.CultureInvariant)]
    private static partial Regex CodeBeforeKeywordRegex();
}

internal static class NotificationTextReader
{
    public static string ReadText(Notification notification)
    {
        var binding = notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
        if (binding is null)
        {
            return string.Empty;
        }

        return string.Join(Environment.NewLine, binding.GetTextElements().Select(static item => item.Text));
    }
}

internal sealed class ProcessedNotificationCache
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> processed = new();

    public bool Contains(UserNotification notification)
    {
        Prune();
        return processed.ContainsKey(GetKey(notification));
    }

    public void Add(UserNotification notification)
    {
        processed[GetKey(notification)] = DateTimeOffset.Now;
    }

    private static string GetKey(UserNotification notification)
    {
        return $"{notification.Id}:{notification.CreationTime:O}";
    }

    private void Prune()
    {
        var threshold = DateTimeOffset.Now.AddMinutes(-10);
        foreach (var item in processed.Where(item => item.Value < threshold))
        {
            processed.TryRemove(item.Key, out _);
        }
    }
}
