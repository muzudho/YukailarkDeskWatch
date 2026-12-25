using System.Diagnostics;
using System.Security;

namespace YukailarkDeskWatch.Core;

/// <summary>One metadata-only depth-first traversal. Uses an explicit stack, never
/// follows reparse points, and retains only twenty file names plus directory metadata.</summary>
public sealed class FolderScanner
{
    private readonly IFolderFileSystem fileSystem;
    public FolderScanner() : this(new DiskFolderFileSystem()) { }
    internal FolderScanner(IFolderFileSystem fileSystem) => this.fileSystem = fileSystem;

    public Task<FolderScanResult> ScanAsync(string rootPath, IProgress<FolderScanProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Task.Run(() => Scan(rootPath, progress, cancellationToken), cancellationToken);

    private FolderScanResult Scan(string rootPath, IProgress<FolderScanProgress>? progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var watch = Stopwatch.StartNew();
        var pacer = new ScanPacer();
        var findings = new ScanFindings();
        string path = Path.GetFullPath(rootPath);
        var attributes = fileSystem.Attributes(path);
        if ((attributes & FileAttributes.Directory) == 0) throw new IOException("調査対象はフォルダーを指定してください。");
        if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("リンクやジャンクションではなく、実体のフォルダーを指定してください。");
        var root = new FolderNode(path, new DirectoryInfo(path).Name);
        var stack = new Stack<Frame>();
        long files = 0, folders = 1, bytes = 0, nextReport = 0, loggedErrors = 0;
        string current = path;
        stack.Push(new(root));
        try
        {
            Report(true);
            while (stack.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                pacer.Checkpoint(token);
                var frame = stack.Peek();
                current = frame.Node.FullPath;
                Report();
                if (!frame.Opened)
                {
                    frame.Opened = true;
                    try
                    {
                        // Recheck before opening, in case an entry changed after enumeration.
                        if ((fileSystem.Attributes(current) & FileAttributes.ReparsePoint) != 0)
                        { frame.Node.SkippedLinkCount++; frame.SkippedLink = true; }
                        else frame.Entries = fileSystem.Enumerate(current).GetEnumerator();
                    }
                    catch (Exception ex) when (IsReadError(ex)) { Failed(frame.Node, ex, current); }
                }
                bool hasEntry = false;
                if (frame.Entries is not null)
                {
                    try { hasEntry = frame.Entries.MoveNext(); }
                    catch (Exception ex) when (IsReadError(ex)) { Failed(frame.Node, ex, current); }
                }
                if (!hasEntry)
                {
                    frame.Node.Complete(Checkpoint);
                    if (!frame.HasNamedAncestor && !frame.SkippedLink && frame.Kind is { } kind)
                        findings.AddCandidate(kind, frame.Node);
                    frame.Dispose();
                    stack.Pop();
                    if (stack.TryPeek(out var parent)) parent.Node.AddChild(frame.Node);
                    continue;
                }
                var entry = frame.Entries!.Current;
                token.ThrowIfCancellationRequested();
                if (entry.Error is not null) { Failed(frame.Node, entry.Error, entry.FullPath); continue; }
                if (entry.IsLink) { frame.Node.SkippedLinkCount++; continue; }
                if (entry.IsDirectory)
                {
                    folders++;
                    stack.Push(new(new FolderNode(entry.FullPath, entry.Name), frame.HasNamedAncestor || frame.Kind is not null));
                }
                else
                {
                    frame.Node.AddFile(entry.Length);
                    findings.AddFile(entry.FullPath, entry.Name, entry.Length);
                    checked { files++; bytes += entry.Length; }
                }
            }
            var result = findings.Complete(root, () => watch.Elapsed, Checkpoint);
            token.ThrowIfCancellationRequested();
            Report(true);
            return result;
        }
        finally
        {
            // Dispose every active enumerator on cancellation or failure.
            while (stack.TryPop(out var frame)) frame.Dispose();
        }

        void Failed(FolderNode node, Exception exception, string failedPath)
        {
            node.ReadErrorCount++;
            if (loggedErrors++ < 50) AppLog.Error("FolderScanReadFailed", exception, "path=" + failedPath);
        }
        void Report(bool force = false)
        {
            if (!force && watch.ElapsedMilliseconds < nextReport) return;
            nextReport = watch.ElapsedMilliseconds + 100;
            progress?.Report(new(files, folders, bytes, current, watch.Elapsed));
        }
        void Checkpoint() { token.ThrowIfCancellationRequested(); pacer.Checkpoint(token); Report(); }
    }

    internal static bool IsReadError(Exception exception) => exception is IOException or UnauthorizedAccessException or SecurityException;

    private sealed class Frame(FolderNode node, bool hasNamedAncestor = false) : IDisposable
    {
        public FolderNode Node { get; } = node;
        public bool HasNamedAncestor { get; } = hasNamedAncestor;
        public GeneratedFolderKind? Kind { get; } = ScanFindings.ClassifyFolder(node.Name);
        public bool SkippedLink;
        public bool Opened;
        public IEnumerator<FolderEntry>? Entries;
        public void Dispose()
        {
            try { Entries?.Dispose(); }
            catch (Exception ex) when (IsReadError(ex)) { AppLog.Error("FolderScanEnumeratorCloseFailed", ex); }
            Entries = null;
        }
    }
}

internal sealed class ScanPacer
{
    internal const int WorkMilliseconds = 20, RestMilliseconds = 180;
    private readonly Stopwatch slice = Stopwatch.StartNew();
    public void Checkpoint(CancellationToken token)
    {
        if (slice.ElapsedMilliseconds < WorkMilliseconds) return;
        // A timed wait yields the worker without burning CPU and wakes on cancellation.
        token.WaitHandle.WaitOne(RestMilliseconds);
        token.ThrowIfCancellationRequested();
        slice.Restart();
    }
}

internal sealed record FolderEntry(string FullPath, string Name, bool IsDirectory, bool IsLink, long Length = 0, Exception? Error = null);
internal interface IFolderFileSystem
{
    FileAttributes Attributes(string path);
    IEnumerable<FolderEntry> Enumerate(string path);
}

internal sealed class DiskFolderFileSystem : IFolderFileSystem
{
    public FileAttributes Attributes(string path) => File.GetAttributes(path);
    public IEnumerable<FolderEntry> Enumerate(string path)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = 0 };
        foreach (var info in new DirectoryInfo(path).EnumerateFileSystemInfos("*", options))
        {
            FolderEntry entry;
            try
            {
                var attributes = info.Attributes;
                bool directory = (attributes & FileAttributes.Directory) != 0;
                bool link = (attributes & FileAttributes.ReparsePoint) != 0;
                entry = new(info.FullName, info.Name, directory, link, directory || link ? 0 : ((FileInfo)info).Length);
            }
            catch (Exception ex) when (FolderScanner.IsReadError(ex)) { entry = new(info.FullName, info.Name, false, false, Error: ex); }
            yield return entry;
        }
    }
}
