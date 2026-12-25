using System.Text.Json;
using YukailarkDeskWatch.Core;

namespace YukailarkDeskWatch.Core.Tests;

internal static class LogTests
{
    public static void Run()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "log-tests", Guid.NewGuid().ToString("N"));
        string bounded = Path.Combine(root, "bounded");
        var log = new RotatingFileLog(bounded, maximumFileBytes: 2048);
        Exception failure;
        try { throw new FileNotFoundException("Test missing path", "example-missing-file.txt"); }
        catch (FileNotFoundException ex) { failure = ex; }
        log.Write(true, "PathReadFailed", exception: failure);
        using (var entry = JsonDocument.Parse(File.ReadAllText(Path.Combine(bounded, "errors-0.jsonl"))))
        {
            string text = entry.RootElement.GetProperty("exception").GetString()!;
            Assert(text.Contains("example-missing-file.txt") && text.Contains(nameof(Run)), "exception path and stack trace");
            Assert(entry.RootElement.GetProperty("level").GetString() == "Error", "error level");
        }
        Parallel.For(0, 100, index =>
        {
            log.Write(false, "Operation", new string('操', 1000));
            log.Write(true, "Failure", exception: failure);
        });
        foreach (string category in new[] { "operations", "errors" })
        {
            var files = new DirectoryInfo(bounded).GetFiles(category + "-*.jsonl");
            Assert(files.Length == RotatingFileLog.FilesPerStream, "rotation keeps bounded file count");
            Assert(files.All(file => file.Length <= 2048), "UTF-8 byte limit");
            foreach (var file in files)
                foreach (string line in File.ReadLines(file.FullName))
                    using (JsonDocument.Parse(line)) { }
        }
        Assert(new DirectoryInfo(bounded).GetFiles().Sum(file => file.Length) <= 2048 * 10, "total size bound");
        Assert(log.LastWriteError is null, "concurrent and oversized writes succeed");

        string retention = Path.Combine(root, "retention");
        Directory.CreateDirectory(retention);
        var now = DateTimeOffset.UtcNow;
        string expired = Path.Combine(retention, "errors-3.jsonl");
        string previousDay = Path.Combine(retention, "operations-0.jsonl");
        string retained = Path.Combine(retention, "errors-2.jsonl");
        string unrelated = Path.Combine(retention, "personal-file.txt");
        string similar = Path.Combine(retention, "errors-99.jsonl");
        foreach (string file in new[] { expired, previousDay, retained, unrelated, similar }) File.WriteAllText(file, "sentinel");
        foreach (string file in new[] { expired, unrelated, similar }) File.SetLastWriteTimeUtc(file, now.UtcDateTime.AddDays(-8));
        File.SetLastWriteTimeUtc(previousDay, now.UtcDateTime.Date.AddDays(-1));
        File.SetLastWriteTimeUtc(retained, now.UtcDateTime.Date.AddDays(-6));
        new RotatingFileLog(retention, () => now).Write(false, "NextDay");
        Assert(!File.Exists(expired), "expired errors cleaned by operation write");
        Assert(File.Exists(retained), "seventh calendar day retained");
        Assert(File.ReadAllText(Path.Combine(retention, "operations-1.jsonl")) == "sentinel", "daily rotation");
        Assert(File.Exists(unrelated) && File.Exists(similar), "unrelated files untouched");

        string blocked = Path.Combine(root, "blocked");
        File.WriteAllText(blocked, "not a directory");
        var unavailable = new RotatingFileLog(blocked);
        unavailable.Write(false, "CannotWrite");
        Assert(unavailable.LastWriteError is not null, "logging failure is reported without throwing");
        File.Move(blocked, blocked + ".saved");
        unavailable.Write(false, "Recovered");
        Assert(unavailable.LastWriteError is null && File.Exists(Path.Combine(blocked, "operations-0.jsonl")), "logging recovers when storage is available");

        string locked = Path.Combine(root, "locked");
        Directory.CreateDirectory(locked);
        var lockedLog = new RotatingFileLog(locked);
        using (File.Open(Path.Combine(locked, "operations-0.jsonl"), FileMode.Create, FileAccess.Write, FileShare.None))
        {
            lockedLog.Write(false, "Locked");
            Assert(lockedLog.LastWriteError is not null, "locked log does not throw");
        }
        lockedLog.Write(false, "Unlocked");
        Assert(lockedLog.LastWriteError is null, "write retries after lock is released");
        Console.WriteLine("PASS: log separation, exception details, byte/count limits, concurrency, daily rotation, retention, unrelated files, write failure and recovery");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
    }
}
