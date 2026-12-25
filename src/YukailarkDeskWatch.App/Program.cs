namespace YukailarkDeskWatch.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\YukailarkDeskWatch.Instance", out bool first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\YukailarkDeskWatch.Show");
        if (!first)
        {
            show.Set();
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new WatchForm(show, args.Contains("--background")));
        mutex.ReleaseMutex();
    }
}
