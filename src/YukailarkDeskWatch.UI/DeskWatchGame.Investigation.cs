using Microsoft.Xna.Framework;
using StationeryUI.Controls;
using YukailarkDeskWatch.Core;

namespace YukailarkDeskWatch.UI;

public partial class DeskWatchGame
{
    private const int TreeRowsPerPage = 8;
    private bool investigationPage;
    private Task<string?>? folderPicker;
    private string? pickerError;
    private FolderScanResult? shownResult;
    private int treePage;
    private InvestigationItem? selectedItem;
    private Task? copyOperation;
    private string? resultActionNotice;
    public FolderInvestigation Investigation { get; } = new();
    public FolderTreeView FolderTree { get; } = new();
    public InvestigationResults Results { get; } = new();
    public bool IsInvestigationPage => investigationPage;
    private bool IsTreeView => Results.View == InvestigationView.Tree;
    private int VisibleResultCount => IsTreeView ? FolderTree.Rows.Count : Results.Rows.Count;
    private int TreePageCount => Math.Max(1, (VisibleResultCount + TreeRowsPerPage - 1) / TreeRowsPerPage);

    private void InitializeInvestigation()
    {
        Add("monitor-tab", 650, 25, 148, 40, "容量モニター", () => ChangeScreen(false));
        Add("investigate-tab", 814, 25, 156, 40, "フォルダー調査", () => ChangeScreen(true));
        Add("choose-folder", 30, 105, 164, 42, "フォルダーを選ぶ", ChooseFolder);
        Add("start-scan", 210, 105, 164, 42, "調査開始", StartInvestigation);
        Add("cancel-scan", 390, 105, 130, 42, "キャンセル", Investigation.Cancel);
        Add("tree-prev", 30, 614, 78, 38, "前へ", () => ChangeTreePage(-1));
        Add("tree-next", 116, 614, 78, 38, "次へ", () => ChangeTreePage(1));
        Add("tree-collapse", 202, 614, 108, 38, "畳む", () => { FolderTree.Collapse(); treePage = 0; UpdateTreeRows(); });
        Add("tree-default", 318, 614, 108, 38, "3 階層", () => { FolderTree.ShowThreeLevels(); treePage = 0; UpdateTreeRows(); });
        for (int slot = 0; slot < TreeRowsPerPage; slot++)
        {
            int captured = slot;
            Add("tree-row-" + slot, 30, 310 + slot * 37, 940, 34, "結果の行", () => ToggleTreeRow(captured));
        }
        InitializeResultViews();
        UpdateInvestigationButtons();
    }

    private WatchButton Button(string id) => buttons.Single(button => button.Id == id);

    private void ChangeScreen(bool investigate)
    {
        investigationPage = investigate;
        input = new();
        foreach (var button in buttons) { button.Model.ClearPointerState(); button.Model.IsFocused = false; }
        UpdateInvestigationButtons();
        AppLog.Operation("ScreenChanged", investigate ? "folder-investigation" : "drive-monitor");
    }

    private void ChooseFolder()
    {
        if (Investigation.IsRunning || folderPicker is not null) return;
        pickerError = null;
        AppLog.Operation("FolderPickerRequested");
        try { folderPicker = desktop.ChooseFolderAsync(Investigation.SelectedPath); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { FolderPickerFailed(ex); }
    }

    private void FolderPickerFailed(Exception exception)
    {
        AppLog.Error("FolderPickerFailed", exception);
        pickerError = "フォルダーを選択できませんでした: " + exception.Message;
    }

    private void StartInvestigation()
    {
        if (folderPicker is not null || !Investigation.Start()) return;
        pickerError = null;
        FolderTree.SetResult(null);
        Results.SetResult(null);
        selectedItem = null;
        resultActionNotice = null;
        shownResult = null;
        treePage = 0;
        UpdateInvestigationButtons();
    }

    private void UpdateInvestigation()
    {
        if (folderPicker is { IsCompleted: true })
        {
            try
            {
                string? selected = folderPicker.GetAwaiter().GetResult();
                if (selected is not null) Investigation.Select(selected);
                else AppLog.Operation("FolderPickerCancelled");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { FolderPickerFailed(ex); }
            finally { folderPicker = null; }
        }
        Investigation.Tick();
        if (copyOperation is { IsCompleted: true })
        {
            try { copyOperation.GetAwaiter().GetResult(); resultActionNotice = "フルパスをコピーしました。"; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { ResultActionFailed("InvestigationCopyFailed", ex); }
            finally { copyOperation = null; }
        }
        if (!hidden) TargetElapsedTime = TimeSpan.FromSeconds(1d / (Investigation.IsRunning ? 10 : 30));
        if (!ReferenceEquals(shownResult, Investigation.Result))
        {
            shownResult = Investigation.Result;
            FolderTree.SetResult(shownResult);
            Results.SetResult(shownResult);
            selectedItem = null;
            treePage = 0;
        }
        UpdateInvestigationButtons();
    }

    private void UpdateInvestigationButtons()
    {
        foreach (var button in buttons)
        {
            button.IsVisible = button.Id switch
            {
                "monitor-tab" or "investigate-tab" or "hide" => true,
                "refresh" or "logs" or "previous" or "next" or "startup" or "notifications" => !investigationPage,
                _ => investigationPage
            };
        }
        Button("hide").Model.Bounds = investigationPage ? new(806, 105, 164, 42) : new(458, 105, 164, 42);
        Button("monitor-tab").Model.IsSelected = !investigationPage;
        Button("investigate-tab").Model.IsSelected = investigationPage;
        Button("choose-folder").Model.IsEnabled = !Investigation.IsRunning && folderPicker is null;
        Button("start-scan").Model.IsEnabled = !Investigation.IsRunning && folderPicker is null && Investigation.SelectedPath is not null;
        Button("cancel-scan").Model.IsEnabled = Investigation.IsRunning && Investigation.State != InvestigationState.Cancelling;
        Button("tree-collapse").Model.IsEnabled = Investigation.Result is not null;
        Button("tree-default").Model.IsEnabled = Investigation.Result is not null;
        UpdateResultButtons();
        UpdateTreeRows();
    }

    private void ChangeTreePage(int delta)
    {
        treePage = Math.Clamp(treePage + delta, 0, TreePageCount - 1);
        input = new();
        UpdateTreeRows();
    }

    private void ToggleTreeRow(int slot)
    {
        int index = treePage * TreeRowsPerPage + slot;
        if (index >= VisibleResultCount) return;
        if (!IsTreeView) { selectedItem = Results.Rows[index]; resultActionNotice = null; UpdateResultButtons(); UpdateTreeRows(); return; }
        var row = FolderTree.Rows[index];
        selectedItem = InvestigationResults.FromFolder(row.Folder);
        resultActionNotice = null;
        if (row.Kind == FolderTreeRowKind.OtherFolders)
        {
            Results.ShowFolders(row.Folder, true);
            ResultNavigationChanged();
            return;
        }
        if (row.Kind == FolderTreeRowKind.Folder)
        {
            FolderTree.Toggle(row.Folder);
            AppLog.Operation("FolderTreeExpansionChanged", $"expanded={FolderTree.IsExpanded(row.Folder)}; path={row.Folder.FullPath}");
        }
        UpdateTreeRows();
    }

    private void UpdateTreeRows()
    {
        treePage = Math.Clamp(treePage, 0, TreePageCount - 1);
        Button("tree-prev").Model.IsEnabled = treePage > 0;
        Button("tree-next").Model.IsEnabled = treePage < TreePageCount - 1;
        for (int slot = 0; slot < TreeRowsPerPage; slot++)
        {
            var button = Button("tree-row-" + slot);
            int index = treePage * TreeRowsPerPage + slot;
            button.IsVisible = investigationPage && index < VisibleResultCount;
            button.Model.IsEnabled = index < VisibleResultCount && (IsTreeView || Results.Rows[index].FullPath is not null);
            if (index < VisibleResultCount)
            {
                button.Label = IsTreeView ? FolderTree.Rows[index].Label : Results.Rows[index].Label;
                button.Model.IsSelected = !IsTreeView && selectedItem == Results.Rows[index];
            }
        }
    }

    private string InvestigationFooter => pickerError ?? resultActionNotice ?? Investigation.Error ??
        (Investigation.State == InvestigationState.Completed ? ResultsFooter : Investigation.State switch
    {
        InvestigationState.Scanning => "低負荷で集計中: " + ShortPath(Investigation.Progress?.CurrentFolder ?? Investigation.SelectedPath ?? ""),
        InvestigationState.Cancelling => "キャンセルを待っています。現在の読み取りが終わり次第、中止します。",
        InvestigationState.Cancelled => "調査をキャンセルしました。途中の結果は表示していません。",
        _ => "フォルダーを選び［調査開始］で1回だけ集計します。常駐中の自動全探索は行いません。"
    });

    private void DrawInvestigation()
    {
        Label(ResultTitle, new(32, 65, 900, 26), 17);
        Label("対象: " + ShortPath(Investigation.SelectedPath ?? "フォルダーが選択されていません"), new(30, 163, 940, 28), 17);
        var progress = Investigation.Progress;
        string duration = $"{(long)Investigation.Elapsed.TotalMinutes:N0} 分 {Investigation.Elapsed.Seconds:00} 秒";
        string state = folderPicker is not null ? "フォルダーを選択中…" : Investigation.State switch
        {
            InvestigationState.Scanning or InvestigationState.Cancelling => $"経過 {duration}  ／  {progress?.Folders ?? 0:N0} フォルダー・{progress?.Files ?? 0:N0} ファイル  ／  {ByteSize.Format(progress?.Bytes ?? 0)}",
            InvestigationState.Completed => $"調査完了  ／  {duration}  ／  合計 {ByteSize.Format(Investigation.Result!.Root.TotalBytes)}・{Investigation.Result.Root.TotalFileCount:N0} ファイル" + (Investigation.Result.Root.IsPartial ? "  ※ 一部未集計" : ""),
            InvestigationState.Cancelled => $"キャンセル  ／  経過 {duration}",
            InvestigationState.Failed => $"調査に失敗しました  ／  経過 {duration}",
            _ => "調査開始前です。休憩を挟みながら、ファイル内容を読まずにサイズを調べます。"
        };
        Label(state, new(30, 198, 940, 27), 17);
        Fill(new(30, 278, 940, 331), new(255, 253, 246));
        Fill(new(30, 278, 940, 28), new(225, 231, 218));
        Label(IsTreeView ? "フォルダー / 内訳（その他もクリックできます）" : "種類 / フォルダー・ファイルのパス（行を選択）", new(43, 278, 530, 28), 15, true);
        Label("容量", new(590, 278, 150, 28), 15, true);
        Label(IsTreeView ? "親に対する割合" : "対象全体の割合", new(748, 278, 112, 28), 14, true);
        Label("ファイル数", new(865, 278, 94, 28), 15, true);
        if (VisibleResultCount == 0)
            Label(Investigation.IsRunning ? "集計中です。終わるまで画面を閉じてトレイで待つこともできます。" : Investigation.Result is not null ? "この一覧に該当する項目はありません。" : "まだ結果はありません。ファイルの削除・移動は行いません。", new(50, 330, 900, 50), 18);
        Label($"{treePage + 1} / {TreePageCount} ページ", new(770, 614, 200, 38), 16);
    }

    private void DrawFolderRow(WatchButton button, Rectangle bounds, ButtonColor ignoredColor)
    {
        if (!IsTreeView) { DrawFindingRow(button, bounds); return; }
        int slot = int.Parse(button.Id.AsSpan("tree-row-".Length));
        int index = treePage * TreeRowsPerPage + slot;
        if (index >= FolderTree.Rows.Count) return;
        var row = FolderTree.Rows[index];
        int indent = Math.Min(row.Depth, 7) * 16;
        string prefix = row.Kind == FolderTreeRowKind.Folder ? (FolderTree.IsExpanded(row.Folder) ? "− " : "+ ") : "  ";
        string label = prefix + (row.Depth > 7 ? "… " : "") + row.Label;
        if (row.Kind == FolderTreeRowKind.Folder && row.Folder.IsPartial) label += " ※";
        if (label.Length > 65) label = label[..62] + "…";
        text.Draw(label, new(bounds.X + 13 + indent, bounds.Y + 2, 530 - indent, bounds.Height - 4), Convert(theme.Text), 16);
        text.Draw(ByteSize.Format(row.Bytes), new(590, bounds.Y + 2, 148, bounds.Height - 4), Convert(theme.Text), 16);
        text.Draw($"{row.Percent:F1}%", new(765, bounds.Y + 2, 85, bounds.Height - 4), Convert(theme.Accent), 16);
        text.Draw($"{row.Files:N0}", new(865, bounds.Y + 2, 94, bounds.Height - 4), Convert(theme.Text), 16);
    }

    private static string ShortPath(string value) => value.Length <= 105 ? value : value[..25] + "…" + value[^75..];
}
