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
    public FolderInvestigation Investigation { get; } = new();
    public FolderTreeView FolderTree { get; } = new();
    public bool IsInvestigationPage => investigationPage;
    private int TreePageCount => Math.Max(1, (FolderTree.Rows.Count + TreeRowsPerPage - 1) / TreeRowsPerPage);

    private void InitializeInvestigation()
    {
        Add("monitor-tab", 650, 25, 148, 40, "容量モニター", () => ChangeScreen(false));
        Add("investigate-tab", 814, 25, 156, 40, "フォルダー調査", () => ChangeScreen(true));
        Add("choose-folder", 30, 105, 164, 42, "フォルダーを選ぶ", ChooseFolder);
        Add("start-scan", 210, 105, 164, 42, "調査開始", StartInvestigation);
        Add("cancel-scan", 390, 105, 130, 42, "キャンセル", Investigation.Cancel);
        Add("tree-prev", 30, 614, 100, 38, "前へ", () => ChangeTreePage(-1));
        Add("tree-next", 146, 614, 100, 38, "次へ", () => ChangeTreePage(1));
        Add("tree-collapse", 275, 614, 150, 38, "すべて畳む", () => { FolderTree.Collapse(); treePage = 0; UpdateTreeRows(); });
        Add("tree-default", 441, 614, 170, 38, "3 階層へ戻す", () => { FolderTree.ShowThreeLevels(); treePage = 0; UpdateTreeRows(); });
        for (int slot = 0; slot < TreeRowsPerPage; slot++)
        {
            int captured = slot;
            Add("tree-row-" + slot, 30, 300 + slot * 37, 940, 34, "フォルダー行", () => ToggleTreeRow(captured));
        }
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
        if (!hidden) TargetElapsedTime = TimeSpan.FromSeconds(1d / (Investigation.IsRunning ? 10 : 30));
        if (!ReferenceEquals(shownResult, Investigation.Result))
        {
            shownResult = Investigation.Result;
            FolderTree.SetResult(shownResult);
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
        if (index >= FolderTree.Rows.Count) return;
        var row = FolderTree.Rows[index];
        if (row.Kind != FolderTreeRowKind.Folder) return;
        FolderTree.Toggle(row.Folder);
        AppLog.Operation("FolderTreeExpansionChanged", $"expanded={FolderTree.IsExpanded(row.Folder)}; path={row.Folder.FullPath}");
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
            button.IsVisible = investigationPage && index < FolderTree.Rows.Count;
            button.Model.IsEnabled = index < FolderTree.Rows.Count && FolderTree.Rows[index].Kind == FolderTreeRowKind.Folder;
            if (index < FolderTree.Rows.Count) button.Label = FolderTree.Rows[index].Label;
        }
    }

    private string InvestigationFooter => pickerError ?? Investigation.Error ?? (Investigation.State switch
    {
        InvestigationState.Scanning => "低負荷で集計中。休憩を入れながら調べています。全体件数が未確定のため残り時間は未表示です。",
        InvestigationState.Cancelling => "キャンセルを待っています。現在の読み取りが終わり次第、中止します。",
        InvestigationState.Cancelled => "調査をキャンセルしました。途中の結果は表示していません。",
        InvestigationState.Completed => "各階層は容量トップ3・その他・直下のファイルで構成。割合は親フォルダーに対する値です。",
        _ => "フォルダーを選び［調査開始］で1回だけ集計します。常駐中の自動全探索は行いません。"
    });

    private void DrawInvestigation()
    {
        Label("容量の多いフォルダーを、各階層のトップ3からたどります", new(32, 65, 900, 26), 17);
        Label("対象: " + ShortPath(Investigation.SelectedPath ?? "フォルダーが選択されていません"), new(30, 163, 940, 28), 17);
        var progress = Investigation.Progress;
        string duration = $"{(long)Investigation.Elapsed.TotalMinutes:N0} 分 {Investigation.Elapsed.Seconds:00} 秒";
        string state = folderPicker is not null ? "フォルダーを選択中…" : Investigation.State switch
        {
            InvestigationState.Scanning or InvestigationState.Cancelling => $"経過 {duration}  ／  {progress?.Folders ?? 0:N0} フォルダー・{progress?.Files ?? 0:N0} ファイル  ／  {ByteSize.Format(progress?.Bytes ?? 0)}",
            InvestigationState.Completed => $"調査完了  ／  所要時間 {duration}  ／  集計結果はこの調査時点のものです",
            InvestigationState.Cancelled => $"キャンセル  ／  経過 {duration}",
            InvestigationState.Failed => $"調査に失敗しました  ／  経過 {duration}",
            _ => "調査開始前です。休憩を挟みながら、ファイル内容を読まずにサイズを調べます。"
        };
        Label(state, new(30, 198, 940, 27), 17);
        if (Investigation.Result is { } result)
        {
            var root = result.Root;
            string summary = $"合計 {ByteSize.Format(root.TotalBytes)}  ／  {root.TotalFileCount:N0} ファイル";
            if (root.IsPartial) summary += $"  ※ 一部未集計（読取失敗 {root.ReadErrorCount:N0}・リンク除外 {root.SkippedLinkCount:N0}）";
            Label(summary, new(30, 233, 940, 26), 17, true, root.IsPartial ? new(164, 68, 42) : null);
        }
        else if (Investigation.IsRunning && progress is not null)
            Label("現在: " + ShortPath(progress.CurrentFolder), new(30, 233, 940, 26), 15);
        Fill(new(30, 268, 940, 331), new(255, 253, 246));
        Fill(new(30, 268, 940, 28), new(225, 231, 218));
        Label("フォルダー / 内訳（クリックで展開・折り畳み）", new(43, 268, 520, 28), 15, true);
        Label("容量", new(590, 268, 150, 28), 15, true);
        Label("親に対する割合", new(748, 268, 112, 28), 14, true);
        Label("ファイル数", new(865, 268, 94, 28), 15, true);
        if (FolderTree.Rows.Count == 0)
            Label(Investigation.IsRunning ? "集計中です。終わるまで画面を閉じてトレイで待つこともできます。" : "まだ結果はありません。ファイルの削除・移動は行いません。", new(50, 330, 900, 50), 18);
        Label($"{treePage + 1} / {TreePageCount} ページ", new(650, 614, 310, 38), 16);
    }

    private void DrawFolderRow(WatchButton button, Rectangle bounds, ButtonColor ignoredColor)
    {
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
