namespace YukailarkDeskWatch.Core;

public sealed record DriveReading(string Name, long Total, long Free, string? Error = null)
{
    public bool IsAvailable => Error is null && Total > 0;
    public double FreePercent => IsAvailable ? (double)Free / Total * 100 : 0;
}

public static class DriveReader
{
    public static Task<IReadOnlyList<DriveReading>> ReadAsync() => Task.Run<IReadOnlyList<DriveReading>>(() =>
    {
        var rows = new List<DriveReading>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                rows.Add(new(drive.Name, drive.TotalSize, drive.AvailableFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                AppLog.Error("DriveReadFailed", ex, $"drive={drive.Name}");
                rows.Add(new(drive.Name, 0, 0, "取得できません"));
            }
        }
        return rows;
    });
}
