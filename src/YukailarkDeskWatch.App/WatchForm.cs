using System.Text.Json;

namespace YukailarkDeskWatch.App;

internal sealed class WatchForm : Form
{
    private readonly EventWaitHandle showEvent;
    private readonly bool background;
    private readonly NotifyIcon tray;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 500 };
    private readonly DataGridView drives = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    };
    private readonly Label status = new() { AutoSize = true, Text = "起動しています…", Margin = new Padding(8) };
    private readonly CheckBox startup = new() { AutoSize = true, Text = "サインイン時に自動起動する" };
    private readonly CheckBox notifications = new() { AutoSize = true, Text = "空き容量が 10% 未満になったら通知する" };
    private readonly Button refresh = new() { Text = "今すぐ確認", AutoSize = true };
    private readonly HashSet<string> warned = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string DataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YukailarkDeskWatch");
    private static readonly string SettingsPath = Path.Combine(DataDirectory, "settings.json");
    private DateTime nextCheck = DateTime.MinValue;
    private bool checking;
    private bool exiting;
    private bool loading = true;
    private bool hideNoticeShown;

    public WatchForm(EventWaitHandle showEvent, bool background)
    {
        this.showEvent = showEvent;
        this.background = background;
        Text = "Yukailark's Desk Watch";
        Icon = SystemIcons.Application;
        ClientSize = new Size(800, 420);
        MinimumSize = new Size(650, 350);
        StartPosition = FormStartPosition.CenterScreen;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        drives.Columns.Add("Drive", "ドライブ");
        drives.Columns.Add("Total", "総容量");
        drives.Columns.Add("Used", "使用量");
        drives.Columns.Add("Free", "空き容量");
        drives.Columns.Add("Percent", "空き率");
        layout.Controls.Add(drives, 0, 0);
        layout.Controls.Add(status, 0, 1);
        var options = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown };
        options.Controls.Add(startup);
        options.Controls.Add(notifications);
        layout.Controls.Add(options, 0, 2);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        actions.Controls.Add(refresh);
        actions.Controls.Add(new Label { AutoSize = true, Text = "5 分ごとに確認 ／ × でトレイに収納", Margin = new Padding(10) });
        layout.Controls.Add(actions, 0, 3);
        Controls.Add(layout);

        var menu = new ContextMenuStrip();
        menu.Items.Add("画面を開く", null, (_, _) => OpenWindow());
        menu.Items.Add("今すぐ確認", null, async (_, _) => await CheckDrivesAsync());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("終了", null, (_, _) => { exiting = true; Close(); });
        tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "Yukailark's Desk Watch", ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => OpenWindow();
        LoadSettings();
        try { startup.Checked = StartupRegistration.Enabled; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            startup.Enabled = false;
            status.Text = "自動起動設定を読み取れません: " + ex.Message;
        }
        loading = false;
        startup.CheckedChanged += (_, _) => ChangeStartup();
        notifications.CheckedChanged += (_, _) => SaveSettings();
        refresh.Click += async (_, _) => await CheckDrivesAsync();
        timer.Tick += async (_, _) =>
        {
            if (showEvent.WaitOne(0)) OpenWindow();
            if (DateTime.UtcNow >= nextCheck) await CheckDrivesAsync();
        };
        timer.Start();
    }

    protected override void SetVisibleCore(bool value)
    {
        if (background && !IsHandleCreated)
        {
            CreateHandle();
            value = false;
        }
        base.SetVisibleCore(value);
    }

    private void OpenWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!exiting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!hideNoticeShown)
            {
                tray.ShowBalloonTip(3000, Text, "トレイで監視を続けています。完全に終了するにはトレイを右クリックして［終了］を選んでください。", ToolTipIcon.Info);
                hideNoticeShown = true;
            }
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
        }
        base.Dispose(disposing);
    }

    private async Task CheckDrivesAsync()
    {
        if (checking || exiting) return;
        checking = true;
        refresh.Enabled = false;
        nextCheck = DateTime.UtcNow.AddMinutes(5);
        try
        {
            var rows = await Task.Run(() =>
            {
                var result = new List<DriveReading>();
                foreach (var drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                        result.Add(new DriveReading(drive.Name, drive.TotalSize, drive.AvailableFreeSpace, null));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        result.Add(new DriveReading(drive.Name, 0, 0, "取得できません"));
                    }
                }
                return result;
            });
            if (IsDisposed || exiting) return;
            drives.Rows.Clear();
            foreach (var row in rows)
            {
                if (row.Error is not null || row.Total <= 0)
                {
                    drives.Rows.Add(row.Name, "—", "—", row.Error ?? "取得できません", "—");
                    continue;
                }
                double freePercent = (double)row.Free / row.Total * 100;
                drives.Rows.Add(row.Name, FormatBytes(row.Total), FormatBytes(row.Total - row.Free), FormatBytes(row.Free), $"{freePercent:F1}%");
                if (freePercent < 10)
                {
                    if (notifications.Checked && warned.Add(row.Name))
                        tray.ShowBalloonTip(5000, "ドライブの空き容量が少なくなっています", $"{row.Name} の空き容量: {FormatBytes(row.Free)} ({freePercent:F1}%)", ToolTipIcon.Warning);
                }
                else warned.Remove(row.Name);
            }
            status.Text = $"最終確認: {DateTime.Now:yyyy/MM/dd HH:mm:ss}　（内蔵・ローカル固定ドライブ）";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!IsDisposed) status.Text = "容量を取得できませんでした。次回の確認で再試行します: " + ex.Message;
        }
        finally
        {
            checking = false;
            if (!IsDisposed) refresh.Enabled = true;
        }
    }

    private static string FormatBytes(long bytes) => $"{bytes / (1024d * 1024 * 1024):N1} GiB";

    private void ChangeStartup()
    {
        if (loading) return;
        try { StartupRegistration.SetEnabled(startup.Checked); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            loading = true;
            startup.Checked = !startup.Checked;
            loading = false;
            MessageBox.Show(this, "自動起動の設定を変更できませんでした。\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void LoadSettings()
    {
        notifications.Checked = true;
        try
        {
            if (File.Exists(SettingsPath))
                notifications.Checked = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath))?.Notifications ?? true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            status.Text = "設定を読み込めなかったため、初期設定で起動しました。";
        }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            string temporary = SettingsPath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(new Settings(notifications.Checked)));
            File.Move(temporary, SettingsPath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "設定を保存できませんでした。\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private sealed record DriveReading(string Name, long Total, long Free, string? Error);
    private sealed record Settings(bool Notifications);
}
