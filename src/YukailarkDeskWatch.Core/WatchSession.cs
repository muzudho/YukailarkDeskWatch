namespace YukailarkDeskWatch.Core;

/// <summary>Single-thread-owned application state. Sampling runs in the background;
/// completed results and notification events are applied by Tick on the owner thread.</summary>
public sealed class WatchSession
{
    private readonly Func<Task<IReadOnlyList<DriveReading>>> reader;
    private readonly WatchSettingsStore settings;
    private readonly HashSet<string> warned = new(StringComparer.OrdinalIgnoreCase);
    private Task<IReadOnlyList<DriveReading>>? pending;
    private DateTimeOffset nextCheck = DateTimeOffset.MinValue;
    private string? noticeSource;
    public IReadOnlyList<DriveReading> Readings { get; private set; } = [];
    public bool IsChecking => pending is not null;
    public bool Notifications { get; private set; } = true;
    public DateTimeOffset? LastChecked { get; private set; }
    public string? Notice { get; private set; }
    public event Action<DriveReading>? LowSpace;

    public WatchSession(WatchSettingsStore? settings = null, Func<Task<IReadOnlyList<DriveReading>>>? reader = null)
    {
        this.settings = settings ?? new();
        this.reader = reader ?? DriveReader.ReadAsync;
        try { Notifications = this.settings.LoadNotifications(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            ReportError("SettingsLoadFailed", ex, "設定を読み込めなかったため、初期設定で起動しました。");
        }
    }

    public void Tick(DateTimeOffset now)
    {
        if (pending is { IsCompleted: true })
        {
            var completed = pending;
            pending = null;
            try
            {
                Readings = completed.GetAwaiter().GetResult();
                LastChecked = now;
                ClearNotice("DriveCheckFailed");
                foreach (var row in Readings.Where(row => row.IsAvailable))
                {
                    if (row.FreePercent >= 10) warned.Remove(row.Name);
                    else if (Notifications && warned.Add(row.Name)) LowSpace?.Invoke(row);
                }
                AppLog.Operation("DriveCheckCompleted", $"drives={Readings.Count}; failed={Readings.Count(row => !row.IsAvailable)}");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                ReportError("DriveCheckFailed", ex, "容量を取得できませんでした。次回の確認で再試行します。");
            }
        }
        if (pending is null && now >= nextCheck) Refresh("timer", now);
    }

    public void Refresh(string source, DateTimeOffset now)
    {
        if (pending is not null) return;
        nextCheck = now.AddMinutes(5);
        AppLog.Operation("DriveCheckStarted", $"source={source}");
        try { pending = reader(); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ReportError("DriveCheckFailed", ex, "容量を取得できませんでした。次回の確認で再試行します。");
        }
    }

    public void SetNotifications(bool enabled)
    {
        AppLog.Operation("NotificationSettingChangeRequested", $"enabled={enabled}");
        try
        {
            settings.SaveNotifications(enabled);
            Notifications = enabled;
            ClearNotice("SettingsSaveFailed");
            ClearNotice("SettingsLoadFailed");
            AppLog.Operation("NotificationSettingChanged", $"enabled={enabled}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportError("SettingsSaveFailed", ex, "設定を保存できませんでした。変更を取り消しました。");
        }
    }

    public void ReportError(string name, Exception exception, string message)
    {
        AppLog.Error(name, exception);
        Notice = message;
        noticeSource = name;
    }

    public void ClearNotice(string source)
    {
        if (noticeSource != source) return;
        Notice = null;
        noticeSource = null;
    }

    public static string FormatBytes(long bytes) => $"{bytes / (1024d * 1024 * 1024):N1} GiB";
}
