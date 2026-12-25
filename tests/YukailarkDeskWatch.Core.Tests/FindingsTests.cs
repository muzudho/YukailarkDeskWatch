using YukailarkDeskWatch.UI;

namespace YukailarkDeskWatch.Core.Tests;

internal static class FindingsTests
{
    public static void Run()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "findings-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Write("big-one/data", 1000); Write("big-two/data", 900); Write("big-three/data", 800);
        Write("hidden/project/bin/app.dll", 100);
        Write("hidden/project/bin/nested/obj/cache", 30);
        Write("hidden/project/obj/build.pdb", 80);
        Write("hidden/project/artifacts/release.zip", 200);
        Write("hidden/project/artifacts/tools/bin/tool.exe", 40);
        Write("hidden/project/artifacts/tools/obj/temp", 20);
        Write("another/BIN/UPPER.DLL", 60);
        Write("unrelated/binary/file", 3); Write("unrelated/myobj/file", 2);
        Write("direct.MP4", 70); Write("document.txt", 10);
        for (int i = 0; i < 35; i++) Write($"small/file-{i:00}.png", 1);
        var source = new CountingDisk();
        var result = new FolderScanner(source).ScanAsync(root).GetAwaiter().GetResult();
        Assert(!result.Root.TopFolders.Any(folder => folder.Name == "hidden"), "candidates outside top three are still found");
        var bin = result.GeneratedFolders.Where(item => item.Kind == GeneratedFolderKind.Bin).ToArray();
        var obj = result.GeneratedFolders.Where(item => item.Kind == GeneratedFolderKind.Obj).ToArray();
        var artifacts = result.GeneratedFolders.Where(item => item.Kind == GeneratedFolderKind.Artifacts).ToArray();
        Assert(bin.Length == 2 && bin[0].Folder.TotalBytes == 130 && bin[1].Folder.TotalBytes == 60, "case-insensitive bin roots ranked by capacity");
        Assert(obj.Length == 1 && obj[0].Folder.TotalBytes == 80, "nested obj excluded across all candidate kinds");
        Assert(artifacts.Length == 1 && artifacts[0].Folder.TotalBytes == 260, "artifacts includes nested bin and obj only in outer total");
        Assert(result.GeneratedFolders.Count == 4 && result.GeneratedFolders.Sum(item => item.Folder.TotalBytes) == 530, "combined candidates have no double counting");
        Assert(result.LargestFiles.Count == 20 && result.LargestFiles[0].Bytes == 1000, "bounded largest twenty files");
        Assert(result.LargestFiles.Zip(result.LargestFiles.Skip(1)).All(pair => pair.First.Bytes >= pair.Second.Bytes), "largest files sorted");
        Assert(result.FileTypes.Sum(type => type.Bytes) == result.Root.TotalBytes &&
            result.FileTypes.Sum(type => type.Files) == result.Root.TotalFileCount, "file-type partition matches complete scan");
        Assert(result.FileTypes.Single(type => type.Kind == FileKind.Video).Bytes == 70, "extension classification is case insensitive");
        Assert(result.FileTypes.Single(type => type.Kind == FileKind.Images).Files == 35, "small-file long tail retained in type totals");
        Assert(source.Counts.Values.All(count => count == 1), "one scan feeds every view");

        var views = new InvestigationResults(); views.SetResult(result);
        views.SelectView(InvestigationView.Bin);
        Assert(views.Rows.Count == 2 && views.Rows[0].FullPath == bin[0].Folder.FullPath, "candidate full paths preserved");
        views.SelectView(InvestigationView.FileTypes);
        Assert(views.Rows.All(row => row.FullPath is null), "type groups are not executable paths");
        views.SelectView(InvestigationView.LargeFiles);
        Assert(views.Rows.Count == 20 && views.Rows.All(row => row.IsFile), "file rows distinguish files from directories");
        views.ShowFolders(result.Root, true);
        Assert(views.Rows.Count == result.Root.Folders.Count - 3 && views.TotalBytes == result.Root.OtherFolderBytes, "Other expands fourth and lower folders");
        var hidden = views.Rows.Single(row => row.Folder?.Name == "hidden").Folder!;
        views.ShowFolders(hidden);
        Assert(views.Scope == hidden && views.CanGoBack, "drill down within cached full tree");
        views.GoBack(); Assert(views.Scope == result.Root, "parent navigation");
        views.SelectView(InvestigationView.AllFolders);
        Assert(views.Rows.Count == result.Root.Folders.Count, "all immediate children, including fourth and lower");
        Assert(source.Counts.Values.All(count => count == 1), "view changes do not rescan");

        var rootBin = new FolderScanner().ScanAsync(Path.Combine(root, "hidden/project/bin")).GetAwaiter().GetResult();
        Assert(rootBin.GeneratedFolders.Count == 1 && rootBin.GeneratedFolders[0].Kind == GeneratedFolderKind.Bin, "selected named root suppresses descendants");
        using var cancel = new CancellationTokenSource();
        var sortable = Enumerable.Range(0, 3000).Reverse().ToList();
        cancel.Cancel();
        try
        {
            ScanSort.Sort(sortable, (a, b) => a.CompareTo(b), () => cancel.Token.ThrowIfCancellationRequested());
            throw new Exception("Expected sorting cancellation");
        }
        catch (OperationCanceledException) { }
        TestPartialCandidate(root);
        Console.WriteLine("PASS: disjoint topmost bin/obj/artifacts candidates, hidden branches, named root, largest twenty, type totals, Other/all navigation, no rescans and cancellable sorting");

        void Write(string relative, int bytes)
        {
            string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[bytes]);
        }
    }

    private static void TestPartialCandidate(string root)
    {
        var result = new FolderScanner(new PartialSource(root)).ScanAsync(root).GetAwaiter().GetResult();
        Assert(result.GeneratedFolders.Count == 1 && result.GeneratedFolders[0].Folder.IsPartial, "unreadable candidate is marked partial");
        Assert(!result.GeneratedFolders.Any(item => item.Kind == GeneratedFolderKind.Artifacts), "linked candidate is excluded");
        Assert(result.FileTypes.Sum(type => type.Bytes) == result.Root.TotalBytes, "partial scan type totals still match known bytes");
    }

    private sealed class PartialSource(string root) : IFolderFileSystem
    {
        public FileAttributes Attributes(string path) => FileAttributes.Directory;
        public IEnumerable<FolderEntry> Enumerate(string path) => path == root
            ? [new(Path.Combine(root, "bin"), "bin", true, false), new(Path.Combine(root, "artifacts"), "artifacts", true, true)]
            : throw new UnauthorizedAccessException("test denied candidate");
    }
    private sealed class CountingDisk : IFolderFileSystem
    {
        private readonly DiskFolderFileSystem disk = new();
        public readonly Dictionary<string, int> Counts = [];
        public FileAttributes Attributes(string path) => disk.Attributes(path);
        public IEnumerable<FolderEntry> Enumerate(string path)
        {
            Counts[path] = Counts.GetValueOrDefault(path) + 1;
            return disk.Enumerate(path);
        }
    }
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception("FAIL: " + message); }
}
