namespace YukailarkDeskWatch.App;

internal static class Program
{
    private static int reportingFatalError;

    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            ReportFatalError("UiUnhandledException", e.Exception);
            Application.Exit();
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
            using var form = new WatchForm(show, args.Contains("--background"));
            Application.Run(form);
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
