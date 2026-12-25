using StationeryUI.Windows;
using System.Reflection;
using YukailarkDeskWatch.App;
using YukailarkDeskWatch.Core;
using YukailarkDeskWatch.UI;

namespace YukailarkDeskWatch.SmokeTests;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--verify-folder-opening")) { FolderOpenTests.Run(); return; }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Contains("--verify-native-folder-picker")) { RunNativeFolderPicker(); return; }
        RunScreen(false);
        RunScreen(true);
        RunWindowsTray();
        RunInvestigation();
    }

    private static void RunWindowsTray()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "tray-tests", Guid.NewGuid().ToString("N"));
        int samples = 0, stage = 0;
        var session = new WatchSession(new(root), () =>
        {
            samples++;
            return Task.FromResult<IReadOnlyList<DriveReading>>([new("Test", 100, 50)]);
        });
        using var desktop = new WindowsDesktopServices();
        using var game = new DeskWatchGame(desktop, new WindowsTextRasterizer("Meiryo"), session);
        desktop.Attach(game);
        var context = (SynchronizationContext)typeof(WindowsDesktopServices).GetField("context", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(desktop)!;
        var tray = (NotifyIcon)typeof(WindowsDesktopServices).GetField("tray", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(desktop)!;
        var deadline = DateTime.UtcNow.AddSeconds(20);
        game.Updated += () =>
        {
            if (DateTime.UtcNow > deadline) throw new Exception("Windows tray integration timed out.");
            if (stage == 0 && session.Readings.Count == 1) { game.Exit(); stage = 1; }
            else if (stage == 1 && game.IsHidden)
            {
                context.Post(_ => ((ToolStripMenuItem)tray.ContextMenuStrip!.Items[0]).PerformClick(), null);
                stage = 2;
            }
            else if (stage == 2 && game.NativeWindowVisible)
            {
                context.Post(_ => ((ToolStripMenuItem)tray.ContextMenuStrip!.Items[1]).PerformClick(), null);
                stage = 3;
            }
            else if (stage == 3 && samples >= 2 && !session.IsChecking)
            {
                context.Post(_ => ((ToolStripMenuItem)tray.ContextMenuStrip!.Items[^1]).PerformClick(), null);
                stage = 4;
            }
        };
        game.Run();
        Assert(stage == 4, "real tray exit completes");
        desktop.Dispose();
        var thread = (Thread)typeof(WindowsDesktopServices).GetField("thread", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(desktop)!;
        Assert(!thread.IsAlive, "tray thread terminates");
        Console.WriteLine("PASS: real Windows tray show, refresh, exit and thread cleanup");
    }

    private static void RunNativeFolderPicker()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "native-picker-test", "選択テスト");
        Directory.CreateDirectory(root);
        var monitor = new WatchSession(new(Path.Combine(root, "settings")), () => Task.FromResult<IReadOnlyList<DriveReading>>([]));
        using var desktop = new WindowsDesktopServices();
        using var game = new DeskWatchGame(desktop, new WindowsTextRasterizer("Meiryo"), monitor);
        desktop.Attach(game);
        Task<string?> selected = desktop.ChooseFolderAsync(root);
        var deadline = DateTime.UtcNow.AddMinutes(3);
        bool complete = false;
        game.Updated += () =>
        {
            if (DateTime.UtcNow > deadline) throw new Exception("Native folder picker timed out.");
            if (complete || !selected.IsCompleted) return;
            Assert(string.Equals(selected.GetAwaiter().GetResult(), root, StringComparison.OrdinalIgnoreCase), "native picker returns selected test folder");
            complete = true;
            game.RequestExit();
        };
        game.Run();
        Assert(complete, "native folder selection completed");
        Console.WriteLine("PASS: native Windows folder picker returns selected Japanese test path");
    }

    private static void RunScreen(bool background)
    {
        var desktop = new TestDesktop();
        var directory = Path.Combine(AppContext.BaseDirectory, "ui-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        IReadOnlyList<DriveReading> rows = Enumerable.Range(1, 9).Select(index => new DriveReading($"Drive {index}", 100L << 30, (index == 1 ? 5L : 50L) << 30)).ToArray();
        var session = new WatchSession(new(directory), () => Task.FromResult(rows));
        using var game = new DeskWatchGame(desktop, new WindowsTextRasterizer("Meiryo"), session, background);
        int stage = 0, frames = 0;
        var deadline = DateTime.UtcNow.AddSeconds(25);
        game.Updated += () =>
        {
            if (DateTime.UtcNow > deadline) throw new Exception("UI integration timed out.");
            if (stage == 0 && session.Readings.Count == 9)
            {
                Assert(game.IsHidden == background && game.NativeWindowVisible != background, "initial window visibility");
                Assert(desktop.Notifications == 1, "low space notification");
                game.RequestShow(); stage = 1;
            }
            else if (stage == 1 && game.NativeWindowVisible)
            {
                Assert(game.Buttons.Single(button => button.Id == "next").Model.IsEnabled, "drive pagination");
                game.Buttons.Single(button => button.Id == "next").Click();
                game.RequestOpenLogs(); stage = 2;
            }
            else if (stage == 3)
            {
                // SDL's close button also requests Game.Exit; OnExiting must cancel it.
                game.Exit(); stage = 4;
            }
            else if (stage == 4 && game.IsHidden)
            {
                Assert(!game.NativeWindowVisible, "close hides native SDL window");
                game.RequestShow(); stage = 5;
            }
            else if (stage == 5 && game.NativeWindowVisible)
            {
                Assert(desktop.OpenedLogs == 1, "log-folder action dispatched");
                game.RequestExit(); stage = 6;
            }
        };
        game.FrameRendered += () =>
        {
            if (stage != 2 || ++frames < 3) return;
            game.SaveScreenshot(Path.Combine(directory, "stationery-screen.png"));
            stage = 3;
        };
        game.Run();
        Assert(stage == 6, "explicit exit completes");
        Console.WriteLine($"PASS: {(background ? "background" : "manual")} StationeryUI rendering, pagination, notification, logs action, close-to-tray, restore, exit");
        Console.WriteLine("Screenshot: " + Path.Combine(directory, "stationery-screen.png"));
    }

    private static void Assert(bool condition, string message) { if (!condition) throw new Exception("FAIL: " + message); }
    private static void RunInvestigation()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "investigation-ui-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        for (int index = 1; index <= 5; index++)
        {
            string directory = Path.Combine(root, "フォルダー " + index);
            Directory.CreateDirectory(directory);
            using var file = File.Create(Path.Combine(directory, "sample.bin"));
            file.SetLength(index * 1024L);
        }
        File.WriteAllBytes(Path.Combine(root, "direct.bin"), new byte[100]);
        var desktop = new TestDesktop { FolderChoice = root };
        var monitor = new WatchSession(new(Path.Combine(root, "settings-outside-scan")), () => Task.FromResult<IReadOnlyList<DriveReading>>([]));
        using var game = new DeskWatchGame(desktop, new WindowsTextRasterizer("Meiryo"), monitor);
        int stage = 0, renders = 0;
        var deadline = DateTime.UtcNow.AddSeconds(30);
        game.Updated += () =>
        {
            if (DateTime.UtcNow > deadline) throw new Exception("Investigation UI integration timed out.");
            if (stage == 0)
            {
                Assert(!game.Investigation.IsRunning, "opening screen never starts full scan");
                Click("investigate-tab"); Click("choose-folder"); stage = 1;
            }
            else if (stage == 1 && game.Investigation.SelectedPath is not null)
            {
                Assert(game.IsInvestigationPage && game.Buttons.Single(button => button.Id == "start-scan").Model.IsEnabled, "selected folder ready for explicit start");
                Click("start-scan"); stage = 2;
            }
            else if (stage == 2 && game.Investigation.Result is { } result)
            {
                Assert(result.Root.TotalBytes == 15460 && result.Root.OtherFolderBytes == 3072 && result.Root.DirectFileBytes == 100, "rendered investigation totals");
                Assert(game.FolderTree.Rows.Any(row => row.Kind == FolderTreeRowKind.OtherFolders), "Other rows available");
                stage = 3;
            }
            else if (stage == 4)
            {
                Click("tree-collapse");
                Assert(game.FolderTree.Rows.Count == 1, "collapse results without rescanning");
                Click("tree-row-0");
                Assert(game.FolderTree.Rows.Count > 1, "expand cached root");
                Click("tree-default");
                Click("start-scan"); Click("cancel-scan"); stage = 5;
            }
            else if (stage == 5 && game.Investigation.State == InvestigationState.Cancelled)
            {
                Assert(game.Investigation.Result is null && !game.Investigation.IsRunning, "cancelled scan does not publish partial result");
                game.RequestExit(); stage = 6;
            }
        };
        game.FrameRendered += () =>
        {
            if (stage != 3 || ++renders < 2) return;
            game.SaveScreenshot(Path.Combine(root, "investigation-screen.png")); stage = 4;
        };
        game.Run();
        Assert(stage == 6, "investigation UI completes");
        Console.WriteLine("PASS: folder picker dispatch, manual start, top-three/Other/direct-file display, cached expansion, cancellation and elapsed-time UI");
        Console.WriteLine("Screenshot: " + Path.Combine(root, "investigation-screen.png"));
        void Click(string id) => game.Buttons.Single(button => button.Id == id).Click();
    }

    private sealed class TestDesktop : IDesktopServices
    {
        public bool StartupAvailable => false;
        public bool StartupEnabled => false;
        public int OpenedLogs, Notifications;
        public string? FolderChoice;
        public void SetStartup(bool enabled) => throw new NotSupportedException();
        public void OpenLogFolder() => OpenedLogs++;
        public void NotifyLowSpace(DriveReading reading) => Notifications++;
        public Task<string?> ChooseFolderAsync(string? initialPath) => Task.FromResult(FolderChoice);
    }
}
