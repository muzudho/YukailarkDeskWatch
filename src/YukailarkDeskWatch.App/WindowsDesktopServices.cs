using System.ComponentModel;
using YukailarkDeskWatch.Core;
using YukailarkDeskWatch.UI;

namespace YukailarkDeskWatch.App;

/// <summary>Windows-only tray and OS integration. No application screen is a Form.</summary>
internal sealed class WindowsDesktopServices : IDesktopServices, IDisposable
{
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Thread? thread;
    private SynchronizationContext? context;
    private NotifyIcon? tray;
    private int disposed;
    public bool StartupAvailable => true;
    public bool StartupEnabled => StartupRegistration.Enabled;
    public void SetStartup(bool enabled) => StartupRegistration.SetEnabled(enabled);
    public void OpenLogFolder() => FolderOpener.Open(AppLog.DirectoryPath);
    public void OpenFolder(string path) => FolderOpener.OpenExisting(path);
    public Task CopyPathAsync(string path)
    {
        if (context is null) throw new InvalidOperationException("Windows ホストが起動していません。");
        var copied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Post(_ =>
        {
            try { Clipboard.SetText(path); copied.TrySetResult(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { copied.TrySetException(ex); }
        }, null);
        return copied.Task;
    }

    public Task<string?> ChooseFolderAsync(string? initialPath)
    {
        if (context is null) throw new InvalidOperationException("Windows ホストが起動していません。");
        var selected = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Post(_ =>
        {
            try
            {
                using var dialog = new FolderBrowserDialog
                {
                    Description = "容量を調べるフォルダーを選択してください",
                    UseDescriptionForTitle = true, ShowNewFolderButton = false,
                    SelectedPath = initialPath ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                };
                selected.TrySetResult(dialog.ShowDialog() == DialogResult.OK ? dialog.SelectedPath : null);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { selected.TrySetException(ex); }
        }, null);
        return selected.Task;
    }

    public void Attach(DeskWatchGame game)
    {
        thread = new Thread(() =>
        {
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (_, e) => { AppLog.Error("TrayThreadException", e.Exception); game.RequestExit(); };
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                context = SynchronizationContext.Current!;
                using var menu = new ContextMenuStrip();
                menu.Items.Add("画面を開く", null, (_, _) => game.RequestShow());
                menu.Items.Add("今すぐ確認", null, (_, _) => game.RequestRefresh());
                menu.Items.Add("ログフォルダーを開く", null, (_, _) => game.RequestOpenLogs());
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("終了", null, (_, _) => game.RequestExit());
                using var icon = AppAssets.LoadTrayIcon();
                using var notify = new NotifyIcon { Icon = icon, Text = "Yukailark's Desk Watch", ContextMenuStrip = menu, Visible = true };
                tray = notify;
                notify.DoubleClick += (_, _) => game.RequestShow();
                AppLog.Operation("TrayMonitoringStarted");
                ready.TrySetResult();
                Application.Run();
                notify.Visible = false;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                AppLog.Error("TrayThreadFailed", ex);
                ready.TrySetException(ex);
                game.RequestExit();
            }
            finally { tray = null; }
        }) { IsBackground = true, Name = "Desk Watch Windows tray" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!ready.Task.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("トレイの起動がタイムアウトしました。");
        ready.Task.GetAwaiter().GetResult();
    }

    public void NotifyLowSpace(DriveReading reading) => context?.Post(_ =>
    {
        try
        {
            tray?.ShowBalloonTip(5000, "ドライブの空き容量が少なくなっています",
                $"{reading.Name} の空き容量: {WatchSession.FormatBytes(reading.Free)} ({reading.FreePercent:F1}%)", ToolTipIcon.Warning);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Error("LowSpaceNotificationFailed", ex); }
    }, null);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0 || context is null) return;
        try
        {
            context.Post(_ => Application.ExitThread(), null);
            if (thread is { IsAlive: true } && !thread.Join(TimeSpan.FromSeconds(3))) AppLog.Operation("TrayShutdownTimedOut");
        }
        catch (Exception ex) when (ex is InvalidAsynchronousStateException or InvalidOperationException)
        {
            AppLog.Error("TrayShutdownFailed", ex);
        }
    }
}
