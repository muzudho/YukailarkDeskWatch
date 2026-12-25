using YukailarkDeskWatch.Core;

namespace YukailarkDeskWatch.UI;

public enum FolderTreeRowKind { Folder, OtherFolders, DirectFiles }
public sealed record FolderTreeRow(FolderTreeRowKind Kind, FolderNode Folder, int Depth, string Label, long Bytes, long Files, long ParentBytes)
{
    public double Percent => ParentBytes > 0 ? 100d * Bytes / ParentBytes : 0;
}

/// <summary>A cached projection, independent of drawing. Expansion never performs disk IO.</summary>
public sealed class FolderTreeView
{
    private readonly HashSet<FolderNode> expanded = [];
    private FolderNode? root;
    public IReadOnlyList<FolderTreeRow> Rows { get; private set; } = [];
    public bool IsExpanded(FolderNode folder) => expanded.Contains(folder);

    public void SetResult(FolderScanResult? result)
    {
        root = result?.Root;
        ShowThreeLevels();
    }

    public void ShowThreeLevels()
    {
        expanded.Clear();
        if (root is not null)
        {
            expanded.Add(root);
            foreach (var child in root.TopFolders) expanded.Add(child);
        }
        Rebuild();
    }

    public void Collapse()
    {
        expanded.Clear();
        Rebuild();
    }

    public void Toggle(FolderNode folder)
    {
        if (!expanded.Add(folder)) expanded.Remove(folder);
        Rebuild();
    }

    private void Rebuild()
    {
        var rows = new List<FolderTreeRow>();
        if (root is null) { Rows = rows; return; }
        var pending = new Stack<FolderTreeRow>();
        pending.Push(new(FolderTreeRowKind.Folder, root, 0, root.Name, root.TotalBytes, root.TotalFileCount, root.TotalBytes));
        while (pending.TryPop(out var row))
        {
            rows.Add(row);
            if (row.Kind != FolderTreeRowKind.Folder || !expanded.Contains(row.Folder)) continue;
            var folder = row.Folder;
            // Push in reverse display order: top three, Other, then direct files.
            pending.Push(new(FolderTreeRowKind.DirectFiles, folder, row.Depth + 1, "直下のファイル", folder.DirectFileBytes, folder.DirectFileCount, folder.TotalBytes));
            if (folder.OtherFolderCount > 0)
                pending.Push(new(FolderTreeRowKind.OtherFolders, folder, row.Depth + 1,
                    $"その他（4位以下・{folder.OtherFolderCount:N0} フォルダー）", folder.OtherFolderBytes, folder.OtherFileCount, folder.TotalBytes));
            for (int index = folder.TopFolders.Count - 1; index >= 0; index--)
            {
                var child = folder.TopFolders[index];
                pending.Push(new(FolderTreeRowKind.Folder, child, row.Depth + 1, $"{index + 1}. {child.Name}", child.TotalBytes, child.TotalFileCount, folder.TotalBytes));
            }
        }
        Rows = rows;
    }
}
