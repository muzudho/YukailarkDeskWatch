namespace YukailarkDeskWatch.Core;

/// <summary>Completed directory metadata, with ranked children and a top-three summary.
/// File names are not retained here.</summary>
public sealed class FolderNode
{
    private readonly List<FolderNode> top = [];
    private readonly List<FolderNode> folders = [];
    public string FullPath { get; }
    public string Name { get; }
    public IReadOnlyList<FolderNode> TopFolders => top;
    public IReadOnlyList<FolderNode> Folders => folders;
    public FolderNode? Parent { get; private set; }
    public long TotalBytes { get; private set; }
    public long TotalFileCount { get; private set; }
    public long SubfolderCount { get; private set; }
    public long DirectFileBytes { get; private set; }
    public long DirectFileCount { get; private set; }
    public long OtherFolderBytes { get; private set; }
    public long OtherFileCount { get; private set; }
    public long OtherFolderCount { get; private set; }
    public long ReadErrorCount { get; internal set; }
    public long SkippedLinkCount { get; internal set; }
    public bool IsPartial => ReadErrorCount > 0 || SkippedLinkCount > 0;

    internal FolderNode(string path, string name) { FullPath = path; Name = name; }

    internal void AddFile(long bytes)
    {
        checked { DirectFileBytes += bytes; TotalBytes += bytes; DirectFileCount++; TotalFileCount++; }
    }

    internal void AddChild(FolderNode child)
    {
        child.Parent = this;
        folders.Add(child);
        checked
        {
            TotalBytes += child.TotalBytes;
            TotalFileCount += child.TotalFileCount;
            SubfolderCount += child.SubfolderCount + 1;
            ReadErrorCount += child.ReadErrorCount;
            SkippedLinkCount += child.SkippedLinkCount;
        }
        top.Add(child);
        top.Sort(Compare);
        if (top.Count <= 3) return;
        var other = top[^1];
        top.RemoveAt(top.Count - 1);
        checked { OtherFolderBytes += other.TotalBytes; OtherFileCount += other.TotalFileCount; OtherFolderCount++; }
    }

    internal void Complete(Action checkpoint) => ScanSort.Sort(folders, Compare, checkpoint);
    private static int Compare(FolderNode left, FolderNode right)
    {
        int comparison = right.TotalBytes.CompareTo(left.TotalBytes);
        if (comparison == 0) comparison = StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
        return comparison != 0 ? comparison : StringComparer.Ordinal.Compare(left.Name, right.Name);
    }
}

public sealed record FolderScanProgress(long Files, long Folders, long Bytes, string CurrentFolder, TimeSpan Elapsed);
public sealed record FolderScanResult(FolderNode Root, TimeSpan Elapsed, DateTimeOffset CompletedAt)
{
    public IReadOnlyList<GeneratedFolderCandidate> GeneratedFolders { get; init; } = [];
    public IReadOnlyList<LargeFile> LargestFiles { get; init; } = [];
    public IReadOnlyList<FileTypeTotal> FileTypes { get; init; } = [];
}
