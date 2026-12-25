using YukailarkDeskWatch.Core;

namespace YukailarkDeskWatch.UI;

public enum InvestigationView { Tree, AllFolders, LargeFiles, FileTypes, Bin, Obj, Artifacts }
public sealed record InvestigationItem(string Label, string? FullPath, long Bytes, long Files,
    FolderNode? Folder = null, bool IsFile = false, bool IsPartial = false);

/// <summary>Result-only navigation: no filesystem calls or file execution.</summary>
public sealed class InvestigationResults
{
    private FolderScanResult? result;
    private readonly Dictionary<InvestigationView, IReadOnlyList<InvestigationItem>> cached = [];
    public InvestigationView View { get; private set; }
    public FolderNode? Scope { get; private set; }
    public bool OnlyOther { get; private set; }
    public IReadOnlyList<InvestigationItem> Rows { get; private set; } = [];
    public long TotalBytes { get; private set; }
    public bool CanGoBack => View == InvestigationView.AllFolders && (OnlyOther || Scope?.Parent is not null);

    public void SetResult(FolderScanResult? value)
    {
        result = value;
        Scope = value?.Root;
        OnlyOther = false;
        cached.Clear();
        if (value is not null)
        {
            cached[InvestigationView.LargeFiles] = value.LargestFiles.Select(file =>
                new InvestigationItem(file.FullPath, file.FullPath, file.Bytes, 1, IsFile: true)).ToArray();
            cached[InvestigationView.FileTypes] = value.FileTypes.Select(type =>
                new InvestigationItem(TypeName(type.Kind), null, type.Bytes, type.Files)).ToArray();
            foreach (var (view, kind) in new[] { (InvestigationView.Bin, GeneratedFolderKind.Bin),
                (InvestigationView.Obj, GeneratedFolderKind.Obj), (InvestigationView.Artifacts, GeneratedFolderKind.Artifacts) })
                cached[view] = value.GeneratedFolders.Where(item => item.Kind == kind).Select(item => FromFolder(item.Folder, true)).ToArray();
        }
        SelectView(View);
    }

    public void SelectView(InvestigationView view)
    {
        View = view;
        if (view == InvestigationView.AllFolders) { Scope = result?.Root; OnlyOther = false; }
        Rebuild();
    }

    public void ShowFolders(FolderNode folder, bool onlyOther = false)
    {
        View = InvestigationView.AllFolders;
        Scope = folder;
        OnlyOther = onlyOther;
        Rebuild();
    }

    public void GoBack()
    {
        if (OnlyOther) OnlyOther = false;
        else if (Scope?.Parent is { } parent) Scope = parent;
        Rebuild();
    }

    private void Rebuild()
    {
        Rows = View == InvestigationView.AllFolders && Scope is not null
            ? Scope.Folders.Skip(OnlyOther ? 3 : 0).Select(folder => FromFolder(folder)).ToArray()
            : cached.GetValueOrDefault(View) ?? [];
        TotalBytes = Rows.Sum(item => item.Bytes);
    }

    public static InvestigationItem FromFolder(FolderNode folder, bool fullPathLabel = false) =>
        new(fullPathLabel ? folder.FullPath : folder.Name, folder.FullPath, folder.TotalBytes, folder.TotalFileCount, folder, IsPartial: folder.IsPartial);

    private static string TypeName(FileKind kind) => kind switch
    {
        FileKind.Video => "動画", FileKind.Images => "画像", FileKind.Audio => "音声",
        FileKind.Archives => "圧縮ファイル", FileKind.Applications => "アプリ・インストーラー・バイナリ",
        FileKind.DiskImages => "ディスクイメージ", FileKind.SourceCode => "ソースコード",
        FileKind.Documents => "文書・設定", FileKind.NoExtension => "拡張子なし", _ => "その他の種類"
    };
}
