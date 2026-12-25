using Microsoft.Xna.Framework;
using YukailarkDeskWatch.Core;

namespace YukailarkDeskWatch.UI;

public partial class DeskWatchGame
{
    private static readonly (string Id, string Label, InvestigationView View, int X, int Width)[] ResultTabs = [
        ("view-tree", "トップ3", InvestigationView.Tree, 30, 100),
        ("view-folders", "全フォルダー", InvestigationView.AllFolders, 138, 120),
        ("view-files", "ファイル20件", InvestigationView.LargeFiles, 266, 148),
        ("view-types", "種類別", InvestigationView.FileTypes, 422, 104),
        ("view-bin", "bin", InvestigationView.Bin, 534, 98),
        ("view-obj", "obj", InvestigationView.Obj, 640, 98),
        ("view-artifacts", "artifacts", InvestigationView.Artifacts, 746, 224)];

    private void InitializeResultViews()
    {
        foreach (var tab in ResultTabs)
        {
            var captured = tab.View;
            Add(tab.Id, tab.X, 234, tab.Width, 34, tab.Label, () =>
            {
                Results.SelectView(captured);
                ResultNavigationChanged();
            });
        }
        Add("result-back", 202, 614, 108, 38, "親へ", () => { Results.GoBack(); ResultNavigationChanged(); });
        Add("result-drill", 318, 614, 108, 38, "内訳", () =>
        {
            if (selectedItem?.Folder is not { } folder) return;
            Results.ShowFolders(folder); ResultNavigationChanged();
        });
        Add("result-open", 434, 614, 180, 38, "フォルダーを開く", OpenSelectedFolder);
        Add("result-copy", 622, 614, 132, 38, "パスをコピー", CopySelectedPath);
    }

    private string? ActionPath => selectedItem?.FullPath ?? (IsTreeView ? Investigation.Result?.Root.FullPath
        : Results.View == InvestigationView.AllFolders ? Results.Scope?.FullPath : null);
    private string? ActionDirectory => selectedItem?.IsFile == true && selectedItem.FullPath is { } file
        ? Path.GetDirectoryName(file) : ActionPath;

    private void ResultNavigationChanged()
    {
        selectedItem = null;
        resultActionNotice = null;
        treePage = 0;
        input = new();
        AppLog.Operation("InvestigationViewChanged", $"view={Results.View}; otherOnly={Results.OnlyOther}");
        UpdateInvestigationButtons();
    }

    private void UpdateResultButtons()
    {
        foreach (var tab in ResultTabs)
        {
            Button(tab.Id).Model.IsSelected = Results.View == tab.View;
            Button(tab.Id).Model.IsEnabled = Investigation.Result is not null;
        }
        Button("tree-collapse").IsVisible = investigationPage && IsTreeView;
        Button("tree-default").IsVisible = investigationPage && IsTreeView;
        Button("result-back").IsVisible = investigationPage && !IsTreeView;
        Button("result-drill").IsVisible = investigationPage && !IsTreeView;
        Button("result-back").Model.IsEnabled = Results.CanGoBack;
        Button("result-drill").Model.IsEnabled = selectedItem?.Folder is not null;
        Button("result-open").Model.IsEnabled = ActionDirectory is not null;
        Button("result-copy").Model.IsEnabled = ActionPath is not null && copyOperation is null;
    }

    private void OpenSelectedFolder()
    {
        if (ActionDirectory is not { } directory) return;
        AppLog.Operation("InvestigationFolderOpenRequested", "path=" + directory);
        try { desktop.OpenFolder(directory); resultActionNotice = "フォルダーを開きました。"; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { ResultActionFailed("InvestigationFolderOpenFailed", ex); }
    }

    private void CopySelectedPath()
    {
        if (ActionPath is not { } path || copyOperation is not null) return;
        AppLog.Operation("InvestigationPathCopyRequested", "path=" + path);
        try { copyOperation = desktop.CopyPathAsync(path); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { ResultActionFailed("InvestigationCopyFailed", ex); }
    }

    private void ResultActionFailed(string name, Exception exception)
    {
        AppLog.Error(name, exception);
        resultActionNotice = "操作できませんでした: " + exception.Message;
    }

    private string ResultTitle => IsTreeView ? "トップ3から枝を展開。［その他］を押すと4位以下も確認できます。"
        : $"{ViewName}  ／  {Results.Rows.Count:N0} 件・一覧合計 {ByteSize.Format(Results.TotalBytes)}";

    private string ViewName => Results.View switch
    {
        InvestigationView.AllFolders => Results.OnlyOther ? "その他のフォルダー（4位以下）" : "全フォルダー（表示中の階層）",
        InvestigationView.LargeFiles => "大きなファイル 上位20件", InvestigationView.FileTypes => "種類別（拡張子による分類）",
        InvestigationView.Bin => "bin 一覧（最上位のみ）", InvestigationView.Obj => "obj 一覧（最上位のみ）",
        InvestigationView.Artifacts => "artifacts 一覧（最上位のみ）", _ => "トップ3"
    };

    private string ResultsFooter
    {
        get
        {
            if (selectedItem?.FullPath is { } path) return "選択: " + ShortPath(path);
            if (Results.View == InvestigationView.AllFolders && Results.Scope is { } scope)
                return $"表示中: {ShortPath(scope.FullPath)}  ／  直下 {ByteSize.Format(scope.DirectFileBytes)}・{scope.DirectFileCount:N0} ファイル";
            if (Results.View is InvestigationView.Bin or InvestigationView.Obj or InvestigationView.Artifacts)
                return "名前が一致する候補です。再作成できるか、必要な成果物が残っていないかを確認するための一覧です。";
            if (Results.View == InvestigationView.LargeFiles)
                return "行を選んで［フォルダーを開く］で保存場所を確認できます。ファイル自体は実行しません。";
            if (Results.View == InvestigationView.FileTypes) return "拡張子から集計しています。ファイルの内容や用途を判定したものではありません。";
            if (Investigation.Result is { Root.IsPartial: true } result)
                return $"※ 読取失敗 {result.Root.ReadErrorCount:N0}・リンク除外 {result.Root.SkippedLinkCount:N0}。読み取れた範囲の順位です。";
            return "フォルダー行は展開・折り畳み。［その他］の中も、同じ調査結果から開けます。";
        }
    }

    private void DrawFindingRow(WatchButton button, Rectangle bounds)
    {
        int slot = int.Parse(button.Id.AsSpan("tree-row-".Length));
        int index = treePage * TreeRowsPerPage + slot;
        if (index >= Results.Rows.Count) return;
        var row = Results.Rows[index];
        string label = row.Label.Length <= 74 ? row.Label : row.Label[..20] + "…" + row.Label[^50..];
        if (row.IsPartial) label += " ※";
        text.Draw(label, new(bounds.X + 13, bounds.Y + 2, 530, bounds.Height - 4), Convert(theme.Text), 15);
        text.Draw(ByteSize.Format(row.Bytes), new(590, bounds.Y + 2, 148, bounds.Height - 4), Convert(theme.Text), 16);
        double percent = Investigation.Result is { Root.TotalBytes: > 0 } result ? 100d * row.Bytes / result.Root.TotalBytes : 0;
        text.Draw($"{percent:F1}%", new(765, bounds.Y + 2, 85, bounds.Height - 4), Convert(theme.Accent), 16);
        text.Draw($"{row.Files:N0}", new(865, bounds.Y + 2, 94, bounds.Height - 4), Convert(theme.Text), 16);
    }
}
