using System.Diagnostics;
using YukailarkDeskWatch.UI;

namespace YukailarkDeskWatch.Core.Tests;

internal static class FolderScanTests
{
    public static void Run()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "folder-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Write("root-one.bin", 90); Write("root-two.bin", 10);
        Write("A/direct.bin", 10); Write("A/largest/f.bin", 600); Write("A/second/f.bin", 250);
        Write("A/third/f.bin", 100); Write("A/fourth/f.bin", 50);
        Write("B/f.bin", 800);
        for (int i = 0; i < 30; i++) Write($"C/small-{i}.bin", 10);
        Write("D/f.bin", 200); Write("E/f.bin", 100);
        var originals = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, path => (Content: Convert.ToHexString(File.ReadAllBytes(path)), Written: File.GetLastWriteTimeUtc(path)));
        var source = new CountingDisk();
        var progress = new Capture();
        var result = new FolderScanner(source).ScanAsync(root, progress).GetAwaiter().GetResult();
        Assert(result.Root.TotalBytes == 2510 && result.Root.TotalFileCount == 40, "recursive byte and file totals");
        Assert(result.Root.TopFolders.Select(node => node.Name).SequenceEqual(new[] { "A", "B", "C" }), "exact top three");
        Assert(result.Root.OtherFolderBytes == 300 && result.Root.OtherFolderCount == 2 && result.Root.OtherFileCount == 2, "fourth-and-lower aggregation");
        Assert(result.Root.DirectFileBytes == 100 && result.Root.DirectFileCount == 2, "direct files are separate");
        Assert(result.Root.TopFolders[0].OtherFolderBytes == 50, "recursive Other aggregation");
        Assert(source.Counts.Count == 10 && source.Counts.Values.All(count => count == 1), "each directory enumerated exactly once");
        Assert(progress.Last is { Files: 40, Folders: 10, Bytes: 2510 }, "final progress matches result");
        var nodes = new Stack<FolderNode>(); nodes.Push(result.Root);
        while (nodes.TryPop(out var node))
        {
            Assert(node.TotalBytes == node.TopFolders.Sum(child => child.TotalBytes) + node.OtherFolderBytes + node.DirectFileBytes, "byte partition identity");
            Assert(node.TotalFileCount == node.TopFolders.Sum(child => child.TotalFileCount) + node.OtherFileCount + node.DirectFileCount, "file-count partition identity");
            foreach (var child in node.TopFolders) nodes.Push(child);
        }
        var tree = new FolderTreeView(); tree.SetResult(result);
        Assert(tree.Rows.Any(row => row.Kind == FolderTreeRowKind.OtherFolders && row.Bytes == 300), "Other row visible");
        Assert(tree.Rows.Any(row => row.Kind == FolderTreeRowKind.DirectFiles && row.Bytes == 100 && row.Folder == result.Root), "direct-file row visible");
        var firstChild = tree.Rows.First(row => row.Folder.Name == "A" && row.Kind == FolderTreeRowKind.Folder);
        Assert(Math.Abs(firstChild.Percent - 100d * 1010 / 2510) < 0.001, "percentage relative to parent");
        int before = source.Counts.Values.Sum();
        tree.Collapse(); Assert(tree.Rows.Count == 1, "collapse");
        tree.Toggle(result.Root); tree.Toggle(result.Root.TopFolders[0]); tree.ShowThreeLevels();
        Assert(source.Counts.Values.Sum() == before, "expansion uses cached result with no IO");
        foreach (var (path, original) in originals)
            Assert(File.GetLastWriteTimeUtc(path) == original.Written && Convert.ToHexString(File.ReadAllBytes(path)) == original.Content, "scan is read only");
        TestFailuresAndLinks(root);
        TestCancellation(root);
        TestDeepTraversal(root);
        TestLifecycle(root, result);
        TestPacing();
        string empty = Path.Combine(root, "empty"); Directory.CreateDirectory(empty);
        var emptyResult = new FolderScanner().ScanAsync(empty).GetAwaiter().GetResult();
        tree.SetResult(emptyResult);
        Assert(emptyResult.Root.TotalBytes == 0 && tree.Rows.All(row => row.Percent == 0), "empty folder and zero denominator");
        Expect<IOException>(() => new FolderScanner().ScanAsync(Path.Combine(root, "root-one.bin")).GetAwaiter().GetResult());
        Expect<IOException>(() => new FolderScanner().ScanAsync(Path.Combine(root, "does-not-exist")).GetAwaiter().GetResult());
        Assert(ByteSize.Format(1).EndsWith(" B") && ByteSize.Format(1024).EndsWith(" KiB"), "small-file sizes remain readable");
        Console.WriteLine("PASS: one-pass folder totals, recursive top-three/Other/direct files, long tail, read-only scan, cached tree, partial results, links, cancellation, deep traversal, lifecycle, pacing and empty folders");

        void Write(string relative, int length)
        {
            string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[length]);
        }
    }

    private static void TestFailuresAndLinks(string root)
    {
        var source = new FakeSource(path => path == root ? [
            new(Path.Combine(root, "file"), "file", false, false, 20),
            new(Path.Combine(root, "blocked"), "blocked", true, false),
            new(Path.Combine(root, "unstable"), "unstable", true, false),
            new(Path.Combine(root, "loop"), "loop", true, true),
            new(Path.Combine(root, "missing"), "missing", false, false, Error: new FileNotFoundException("test missing file"))]
            : path.EndsWith("blocked") ? throw new UnauthorizedAccessException("test denied") : Broken(path));
        var result = new FolderScanner(source).ScanAsync(root).GetAwaiter().GetResult();
        Assert(result.Root.TotalBytes == 25 && result.Root.ReadErrorCount == 3 && result.Root.SkippedLinkCount == 1 && result.Root.IsPartial, "partial failures propagated");
        Assert(!source.Visited.Any(path => path.EndsWith("loop")), "reparse point never followed");
        var linkedRoot = new FakeSource(_ => []) { RootAttributes = FileAttributes.Directory | FileAttributes.ReparsePoint };
        Expect<IOException>(() => new FolderScanner(linkedRoot).ScanAsync(root).GetAwaiter().GetResult());
        Assert(linkedRoot.Visited.Count == 0, "linked root rejected");
        var ties = new FakeSource(path => path == root
            ? new[] { "z", "b", "a", "d" }.Select(name => new FolderEntry(Path.Combine(root, name), name, true, false))
            : [new(Path.Combine(path, "f"), "f", false, false, 1)]);
        var tieResult = new FolderScanner(ties).ScanAsync(root).GetAwaiter().GetResult();
        Assert(tieResult.Root.TopFolders.Select(node => node.Name).SequenceEqual(new[] { "a", "b", "d" }), "stable tie order");

        static IEnumerable<FolderEntry> Broken(string path)
        {
            yield return new(Path.Combine(path, "known"), "known", false, false, 5);
            throw new IOException("test interrupted enumeration");
        }
    }

    private static void TestCancellation(string root)
    {
        using var cancel = new CancellationTokenSource();
        bool disposed = false;
        IEnumerable<FolderEntry> Entries()
        {
            try
            {
                for (int i = 0; i < 100; i++)
                {
                    if (i == 5) cancel.Cancel();
                    yield return new(Path.Combine(root, "file" + i), "file" + i, false, false, 1);
                }
            }
            finally { disposed = true; }
        }
        var source = new FakeSource(_ => Entries());
        Expect<OperationCanceledException>(() => new FolderScanner(source).ScanAsync(root, cancellationToken: cancel.Token).GetAwaiter().GetResult());
        Assert(disposed, "active enumerator disposed on cancellation");
        var untouched = new FakeSource(_ => []);
        Expect<OperationCanceledException>(() => new FolderScanner(untouched).ScanAsync(root, cancellationToken: cancel.Token).GetAwaiter().GetResult());
        Assert(untouched.Visited.Count == 0, "pre-cancelled scan does not enumerate");
    }

    private static void TestDeepTraversal(string root)
    {
        const int depth = 5000;
        var source = new FakeSource(path =>
        {
            int index = path == root ? -1 : int.Parse(Path.GetFileName(path));
            return index < depth ? [new FolderEntry(Path.Combine(root, (index + 1).ToString()), "level " + index, true, false)]
                : [new FolderEntry(Path.Combine(root, "end"), "end", false, false, 7)];
        });
        var result = new FolderScanner(source).ScanAsync(root).GetAwaiter().GetResult();
        Assert(result.Root.TotalBytes == 7 && result.Root.SubfolderCount == depth + 1, "deep tree uses explicit stack");
    }

    private static void TestLifecycle(string root, FolderScanResult result)
    {
        var completion = new TaskCompletionSource<FolderScanResult>();
        int started = 0;
        using var investigation = new FolderInvestigation((_, _, _) => { started++; return completion.Task; });
        investigation.Select(root);
        Assert(investigation.Start() && !investigation.Start() && started == 1, "one investigation at a time");
        investigation.Cancel();
        completion.SetResult(result); investigation.Tick();
        Assert(investigation.State == InvestigationState.Cancelled && investigation.Result is null, "cancellation wins a completion race");
        completion = new(); completion.SetResult(result);
        Assert(investigation.Start(), "restart after cancellation"); investigation.Tick();
        Assert(investigation.State == InvestigationState.Completed && investigation.Result == result, "completed result published");
        investigation.Select(root);
        Assert(investigation.Result is null && investigation.State == InvestigationState.Idle, "selection clears old result");
        completion = new(); completion.SetException(new IOException("test scan failure"));
        investigation.Start(); investigation.Tick();
        Assert(investigation.State == InvestigationState.Failed && investigation.Error is not null, "failed task observed");
    }

    private static void TestPacing()
    {
        var pacer = new ScanPacer();
        Thread.Sleep(30);
        var watch = Stopwatch.StartNew();
        pacer.Checkpoint(CancellationToken.None);
        Assert(watch.ElapsedMilliseconds >= 150, "work burst followed by idle wait");
        Thread.Sleep(30);
        using var cancel = new CancellationTokenSource(); cancel.CancelAfter(20);
        watch.Restart();
        Expect<OperationCanceledException>(() => pacer.Checkpoint(cancel.Token));
        Assert(watch.Elapsed < TimeSpan.FromSeconds(2), "idle wait responds to cancellation");
    }

    private sealed class Capture : IProgress<FolderScanProgress>
    {
        public FolderScanProgress? Last;
        public void Report(FolderScanProgress value) => Last = value;
    }
    private sealed class CountingDisk : IFolderFileSystem
    {
        private readonly DiskFolderFileSystem disk = new();
        public readonly Dictionary<string, int> Counts = new();
        public FileAttributes Attributes(string path) => disk.Attributes(path);
        public IEnumerable<FolderEntry> Enumerate(string path)
        {
            Counts[path] = Counts.GetValueOrDefault(path) + 1;
            return disk.Enumerate(path);
        }
    }
    private sealed class FakeSource(Func<string, IEnumerable<FolderEntry>> enumerate) : IFolderFileSystem
    {
        public FileAttributes RootAttributes = FileAttributes.Directory;
        public readonly List<string> Visited = [];
        public FileAttributes Attributes(string path) => RootAttributes;
        public IEnumerable<FolderEntry> Enumerate(string path) { Visited.Add(path); return enumerate(path); }
    }
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception("FAIL: " + message); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
}
