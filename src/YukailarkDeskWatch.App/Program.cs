using Microsoft.Win32;
using StationeryUI.Windows;
using YukailarkDeskWatch.Core;
using YukailarkDeskWatch.UI;

namespace YukailarkDeskWatch.App;

internal static class Program
{
    private static int reportingFatalError;
    private static DeskWatchGame? runningGame;

    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            ReportFatalError("UiUnhandledException", e.Exception);
            runningGame?.RequestExit();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            AppLog.Error("RuntimeUnhandledException", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppLog.Error("UnobservedTaskException", e.Exception);
            e.SetObserved();
        };
        try
        {
            using var mutex = new Mutex(true, @"Local\YukailarkDeskWatch.Instance", out bool first);
            using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\YukailarkDeskWatch.Show");
            if (!first)
            {
                // The running instance logs the activation; avoid concurrent writes from this process.
                show.Set();
                return;
            }
            AppLog.Operation("ApplicationStarted", $"background={args.Contains("--background")}; executable={Environment.ProcessPath}; workingDirectory={Environment.CurrentDirectory}");
            ApplicationConfiguration.Initialize();
            using var desktop = new WindowsDesktopServices();
            using var game = new DeskWatchGame(desktop, new WindowsTextRasterizer("Meiryo"), background: args.Contains("--background"), windowIcon: AppAssets.LoadWindowIcon());
            runningGame = game;
            desktop.Attach(game);
            game.Updated += () => { if (show.WaitOne(0)) game.NotifyExistingInstance(); };
            SessionEndingEventHandler ending = (_, _) => game.RequestExit();
            SystemEvents.SessionEnding += ending;
            try { game.Run(); }
            finally { SystemEvents.SessionEnding -= ending; runningGame = null; }
            AppLog.Operation("ApplicationStopped");
            mutex.ReleaseMutex();
        }
        catch (Exception ex)
        {
            ReportFatalError("StartupOrMainLoopFailed", ex);
            Environment.ExitCode = 1;
        }
    }

    private static void ReportFatalError(string context, Exception exception)
    {
        AppLog.Error(context, exception);
        if (Interlocked.Exchange(ref reportingFatalError, 1) != 0) return;
        string logMessage = AppLog.LastWriteError is null
            ? "詳細をエラーログに保存しました。\n" + AppLog.DirectoryPath
            : "ログを保存できませんでした: " + AppLog.LastWriteError;
        MessageBox.Show("エラーが発生したため終了します。\n\n" + exception.Message + "\n\n" + logMessage,
            "Yukailark's Desk Watch", MessageBoxButtons.OK, MessageBoxIcon.Error);
        Environment.ExitCode = 1;
    }
}
