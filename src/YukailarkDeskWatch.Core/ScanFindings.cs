namespace YukailarkDeskWatch.Core;

public enum GeneratedFolderKind { Bin, Obj, Artifacts }
public sealed record GeneratedFolderCandidate(GeneratedFolderKind Kind, FolderNode Folder);
public sealed record LargeFile(string FullPath, long Bytes);
public enum FileKind { Video, Images, Audio, Archives, Applications, DiskImages, SourceCode, Documents, NoExtension, Other }
public sealed record FileTypeTotal(FileKind Kind, long Bytes, long Files);

internal sealed class ScanFindings
{
    private readonly List<LargeFile> largest = [];
    private readonly List<GeneratedFolderCandidate> generated = [];
    private readonly Dictionary<FileKind, (long Bytes, long Files)> types = [];
    public void AddCandidate(GeneratedFolderKind kind, FolderNode node) => generated.Add(new(kind, node));

    public void AddFile(string path, string name, long bytes)
    {
        var kind = ClassifyFile(name);
        var total = types.GetValueOrDefault(kind);
        types[kind] = (checked(total.Bytes + bytes), checked(total.Files + 1));
        if (largest.Count == 20 && (bytes < largest[^1].Bytes ||
            (bytes == largest[^1].Bytes && ComparePath(path, largest[^1].FullPath) >= 0))) return;
        var file = new LargeFile(path, bytes);
        int index = largest.BinarySearch(file, Comparer<LargeFile>.Create(CompareFiles));
        largest.Insert(index < 0 ? ~index : index, file);
        if (largest.Count > 20) largest.RemoveAt(20);
    }

    public FolderScanResult Complete(FolderNode root, Func<TimeSpan> elapsed, Action checkpoint)
    {
        ScanSort.Sort(generated, (left, right) =>
        {
            int comparison = right.Folder.TotalBytes.CompareTo(left.Folder.TotalBytes);
            return comparison != 0 ? comparison : ComparePath(left.Folder.FullPath, right.Folder.FullPath);
        }, checkpoint);
        return new(root, elapsed(), DateTimeOffset.UtcNow)
        {
            GeneratedFolders = generated.AsReadOnly(), LargestFiles = largest.AsReadOnly(),
            FileTypes = types.Select(pair => new FileTypeTotal(pair.Key, pair.Value.Bytes, pair.Value.Files))
                .OrderByDescending(item => item.Bytes).ThenBy(item => item.Kind).ToArray()
        };
    }

    internal static GeneratedFolderKind? ClassifyFolder(string name) => name.ToLowerInvariant() switch
    {
        "bin" => GeneratedFolderKind.Bin, "obj" => GeneratedFolderKind.Obj,
        "artifacts" => GeneratedFolderKind.Artifacts, _ => null
    };

    internal static FileKind ClassifyFile(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".mp4" or ".mkv" or ".avi" or ".mov" or ".webm" or ".wmv" => FileKind.Video,
        ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" or ".tiff" or ".heic" or ".svg" => FileKind.Images,
        ".mp3" or ".wav" or ".flac" or ".ogg" or ".m4a" or ".aac" => FileKind.Audio,
        ".zip" or ".7z" or ".rar" or ".tar" or ".gz" or ".bz2" or ".xz" or ".nupkg" => FileKind.Archives,
        ".exe" or ".msi" or ".msix" or ".dll" or ".pdb" or ".so" or ".dylib" => FileKind.Applications,
        ".iso" or ".img" or ".vhd" or ".vhdx" or ".vmdk" or ".qcow2" => FileKind.DiskImages,
        ".cs" or ".cpp" or ".c" or ".h" or ".py" or ".js" or ".ts" or ".java" or ".rs" or ".go" => FileKind.SourceCode,
        ".txt" or ".md" or ".pdf" or ".docx" or ".xlsx" or ".pptx" or ".json" or ".xml" or ".yaml" or ".yml" or ".csv" => FileKind.Documents,
        "" => FileKind.NoExtension, _ => FileKind.Other
    };
    private static int CompareFiles(LargeFile left, LargeFile right)
    {
        int comparison = right.Bytes.CompareTo(left.Bytes);
        return comparison != 0 ? comparison : ComparePath(left.FullPath, right.FullPath);
    }
    private static int ComparePath(string left, string right)
    {
        int comparison = StringComparer.OrdinalIgnoreCase.Compare(left, right);
        return comparison != 0 ? comparison : StringComparer.Ordinal.Compare(left, right);
    }
}

internal static class ScanSort
{
    public static void Sort<T>(List<T> items, Comparison<T> compare, Action checkpoint)
    {
        int comparisons = 0;
        try
        {
            items.Sort((left, right) =>
            {
                if (++comparisons % 256 == 0) checkpoint();
                return compare(left, right);
            });
        }
        catch (InvalidOperationException error) when (error.InnerException is OperationCanceledException cancelled)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cancelled).Throw();
        }
    }
}
