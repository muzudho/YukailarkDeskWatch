using System.Diagnostics;
using System.Reflection;
using System.Text.Json;

namespace YukailarkDeskWatch.App;

internal static class AppLog
{
    public static string DirectoryPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YukailarkDeskWatch", "logs");
    private static readonly RotatingFileLog Log = new(DirectoryPath);

    public static void Operation(string name, string? detail = null) => Log.Write(false, name, detail);
    public static void Error(string name, Exception exception, string? detail = null) => Log.Write(true, name, detail, exception);
    public static string? LastWriteError => Log.LastWriteError;
}

// Only the ten explicitly named application log files are ever moved or deleted.
internal sealed class RotatingFileLog
{
    internal const int FilesPerStream = 5;
    internal const int MaximumFileBytes = 1024 * 1024;
    private readonly object gate = new();
    private readonly string directory;
    private readonly Func<DateTimeOffset> clock;
    private readonly int maximumFileBytes;
    private static readonly string Version = typeof(AppLog).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    public string? LastWriteError { get; private set; }

    public RotatingFileLog(string directory, Func<DateTimeOffset>? clock = null, int maximumFileBytes = MaximumFileBytes)
    {
        if (maximumFileBytes < 1024) throw new ArgumentOutOfRangeException(nameof(maximumFileBytes));
        this.directory = directory;
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        this.maximumFileBytes = maximumFileBytes;
    }

    public void Write(bool error, string name, string? detail = null, Exception? exception = null)
    {
        lock (gate)
        {
            try
            {
                var now = clock();
                Directory.CreateDirectory(directory);
                // UTC calendar days: today and the previous six days, at most seven days.
                var cutoff = now.UtcDateTime.Date.AddDays(-6);
                foreach (var stream in new[] { "operations", "errors" })
                {
                    for (int index = 0; index < FilesPerStream; index++)
                    {
                        string path = FilePath(stream, index);
                        if (File.Exists(path) && File.GetLastWriteTimeUtc(path) < cutoff) File.Delete(path);
                    }
                }

                byte[] record = Serialize(now, error, name, detail, exception);
                string category = error ? "errors" : "operations";
                string current = FilePath(category, 0);
                if (File.Exists(current) &&
                    (new FileInfo(current).Length + record.Length > maximumFileBytes ||
                     File.GetLastWriteTimeUtc(current).Date != now.UtcDateTime.Date))
                {
                    File.Delete(FilePath(category, FilesPerStream - 1));
                    for (int index = FilesPerStream - 2; index >= 0; index--)
                    {
                        string source = FilePath(category, index);
                        if (File.Exists(source)) File.Move(source, FilePath(category, index + 1), true);
                    }
                }

                using (var file = new FileStream(current, FileMode.Append, FileAccess.Write, FileShare.Read))
                    file.Write(record);
                LastWriteError = null;
            }
            catch (Exception ex)
            {
                // Logging failures (full disk, denied access, missing folder) must not crash the app.
                LastWriteError = ex.Message;
                Debug.WriteLine($"Desk Watch logging failed: {ex}");
            }
        }
    }

    private string FilePath(string stream, int index) => Path.Combine(directory, $"{stream}-{index}.jsonl");

    private byte[] Serialize(DateTimeOffset now, bool error, string name, string? detail, Exception? exception)
    {
        string? exceptionText = exception?.ToString();
        int limit = 16384;
        while (true)
        {
            string json = JsonSerializer.Serialize(new
            {
                timestamp = now, level = error ? "Error" : "Information", version = Version,
                processId = Environment.ProcessId, @event = Clip(name, Math.Min(limit, 256)),
                detail = Clip(detail, limit), exception = Clip(exceptionText, limit)
            });
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json + "\n");
            if (bytes.Length <= maximumFileBytes) return bytes;
            limit /= 2;
        }
    }

    private static string? Clip(string? value, int limit) =>
        value is null || value.Length <= limit ? value : value[..limit] + "…[truncated]";
}
