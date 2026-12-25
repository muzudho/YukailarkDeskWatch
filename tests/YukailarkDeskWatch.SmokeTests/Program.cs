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
        using (var icon = AppAssets.LoadTrayIcon())
            Assert(icon.Width > 0 && icon.Height > 0, "embedded tray icon loads");
        TestMissingFolderTarget();
        if (args.Contains("--verify-native-folder-picker")) { RunNativeFolderPicker(); return; }
        RunScreen(false);
        RunScreen(true);
        RunWindowsTray();
        RunInvestigation();
        RunFindings();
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
        using var game = new DeskWatchGame(desktop, new WindowsTextRasterizer("Meiryo"), session, windowIcon: AppAssets.LoadWindowIcon());
        desktop.Attach(game);
        var context = (SynchronizationContext)typeof(WindowsDesktopServices).GetField("context", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(desktop)!;
        var tray = (NotifyIcon)typeof(WindowsDesktopServices).GetField("tray", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(desktop)!;
        var deadline = DateTime.UtcNow.AddSeconds(20);
        game.Updated += () =>
        {
            if (DateTime.UtcNow > deadline) throw new Exception("Windows tray integration timed out.");
            if (stage == 0 && session.Readings.Count == 1)
            {
                Assert(game.WindowIconApplied, "custom SDL window icon applied");
                game.Exit(); stage = 1;
            }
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
        Console.WriteLine("PASS: custom tray/window icons, real Windows tray show, refresh, exit and thread cleanup");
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
    private static void TestMissingFolderTarget()
    {
        string missing = Path.Combine(AppContext.BaseDirectory, "missing-target-" + Guid.NewGuid().ToString("N"));
        try { FolderOpener.OpenExisting(missing); throw new Exception("Expected missing-folder error"); }
        catch (IOException) { }
        Assert(!Directory.Exists(missing), "opening a stale result does not recreate the folder");
        Console.WriteLine("PASS: missing result folder is not recreated");
    }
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

    private static void RunFindings()
    {
        string output = Path.Combine(AppContext.BaseDirectory, "findings-ui-tests", Guid.NewGuid().ToString("N"));
        string root = Path.Combine(output, "data");
        Write("project/bin/app.dll", 400); Write("project/bin/nested/obj/cache", 50);
        Write("project/artifacts/release.zip", 800); Write("project/artifacts/tools/bin/tool.exe", 100);
        Write("another/obj/cache", 300); Write("media/video.mp4", 2000);
        Write("small-one/f.txt", 30); Write("small-two/f.txt", 20);
        var desktop = new TestDesktop { FolderChoice = root };
        var monitor = new WatchSession(new(Path.Combine(output, "settings")), () => Task.FromResult<IReadOnlyList<DriveReading>>([]));
        using var game = new DeskWatchGame(desktop, new WindowsTextRasterizer("Meiryo"), monitor);
        int stage = 0;
        var deadline = DateTime.UtcNow.AddSeconds(90);
        FolderScanResult? result = null;
        game.Updated += () =>
        {
            if (DateTime.UtcNow > deadline) throw new Exception("Findings UI integration timed out.");
            if (stage == 0) { Click("investigate-tab"); Click("choose-folder"); stage = 1; }
            else if (stage == 1 && game.Investigation.SelectedPath is not null) { Click("start-scan"); stage = 2; }
            else if (stage == 2 && game.Investigation.Result is { } completed)
            {
                result = completed;
                Assert(result.GeneratedFolders.Count == 3, "three topmost candidate roots");
                Click("view-bin"); Assert(game.Results.Rows.Count == 1, "bin listing");
                stage = 3;
            }
            else if (stage == 4)
            {
                Click("tree-row-0"); Click("result-open"); Click("result-copy");
                Assert(desktop.LastOpenedFolder == game.Results.Rows[0].FullPath && desktop.LastCopiedPath == game.Results.Rows[0].FullPath, "folder open and full-path copy dispatch");
                Click("result-drill"); Assert(game.Results.Scope?.Name == "bin", "candidate drill down");
                Click("result-back"); Assert(game.Results.Scope?.Name == "project", "cached parent navigation");
                Click("view-artifacts"); Assert(game.Results.Rows.Count == 1 && game.Results.Rows[0].Bytes == 900, "artifacts outer aggregate");
                Click("view-obj"); Assert(game.Results.Rows.Count == 1, "obj listing");
                stage = 5;
            }
            else if (stage == 5)
            {
                Click("view-files"); Click("tree-row-0"); Click("result-open"); Click("result-copy");
                Assert(desktop.LastOpenedFolder == Path.GetDirectoryName(result!.LargestFiles[0].FullPath), "large-file action opens its containing folder");
                Assert(desktop.LastCopiedPath == result.LargestFiles[0].FullPath, "large-file copy preserves full filename");
                stage = 6;
            }
            else if (stage == 6)
            {
                Click("view-types");
                Assert(game.Results.TotalBytes == result!.Root.TotalBytes, "type totals match root");
                Assert(!game.Buttons.Single(button => button.Id == "result-open").Model.IsEnabled, "type rows cannot open or execute files");
                Click("view-folders"); Assert(game.Results.Rows.Count == result.Root.Folders.Count, "all root children listed");
                Click("view-tree"); Click("tree-collapse"); Click("tree-row-0");
                int other = game.FolderTree.Rows.Select((row, index) => (row, index)).First(item => item.row.Kind == FolderTreeRowKind.OtherFolders).index;
                Assert(other < 8, "Other visible after root-only expansion");
                Click("tree-row-" + other);
                Assert(game.Results.OnlyOther && game.Results.TotalBytes == result.Root.OtherFolderBytes, "Other opens fourth-and-lower cached list");
                Assert(ReferenceEquals(result, game.Investigation.Result), "all result views reuse the same scan");
                game.RequestExit(); stage = 7;
            }
        };
        game.FrameRendered += () =>
        {
            if (stage != 3) return;
            game.SaveScreenshot(Path.Combine(output, "bin-list.png")); stage = 4;
        };
        game.Run();
        Assert(stage == 7, "findings UI completed");
        Console.WriteLine("PASS: bin/obj/artifacts lists, cached Other/all folders, large files, type totals, folder-only open and full-path copy dispatch");
        Console.WriteLine("Screenshot: " + Path.Combine(output, "bin-list.png"));
        void Click(string id) => game.Buttons.Single(button => button.Id == id).Click();
        void Write(string relative, int length)
        {
            string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[length]);
        }
    }

    private sealed class TestDesktop : IDesktopServices
    {
        public bool StartupAvailable => false;
        public bool StartupEnabled => false;
        public int OpenedLogs, Notifications;
        public string? FolderChoice;
        public string? LastOpenedFolder, LastCopiedPath;
        public void SetStartup(bool enabled) => throw new NotSupportedException();
        public void OpenLogFolder() => OpenedLogs++;
        public void NotifyLowSpace(DriveReading reading) => Notifications++;
        public Task<string?> ChooseFolderAsync(string? initialPath) => Task.FromResult(FolderChoice);
        public void OpenFolder(string path) => LastOpenedFolder = path;
        public Task CopyPathAsync(string path) { LastCopiedPath = path; return Task.CompletedTask; }
    }
}
