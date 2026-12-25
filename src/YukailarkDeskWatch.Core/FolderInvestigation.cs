using System.Diagnostics;

namespace YukailarkDeskWatch.Core;

public enum InvestigationState { Idle, Scanning, Cancelling, Completed, Cancelled, Failed }

/// <summary>Owner-thread lifecycle with a thread-safe latest-progress mailbox.</summary>
public sealed class FolderInvestigation : IDisposable
{
    private readonly Func<string, IProgress<FolderScanProgress>, CancellationToken, Task<FolderScanResult>> scan;
    private readonly LatestProgress progress = new();
    private CancellationTokenSource? cancellation;
    private Task<FolderScanResult>? pending;
    private readonly Stopwatch elapsed = new();
    public string? SelectedPath { get; private set; }
    public FolderScanResult? Result { get; private set; }
    public FolderScanProgress? Progress => Volatile.Read(ref progress.Value);
    public InvestigationState State { get; private set; }
    public string? Error { get; private set; }
    public bool IsRunning => pending is not null;
    public TimeSpan Elapsed => Result?.Elapsed ?? elapsed.Elapsed;

    public FolderInvestigation(Func<string, IProgress<FolderScanProgress>, CancellationToken, Task<FolderScanResult>>? scan = null)
    {
        var scanner = new FolderScanner();
        this.scan = scan ?? ((path, report, token) => scanner.ScanAsync(path, report, token));
    }

    public void Select(string path)
    {
        if (IsRunning) return;
        SelectedPath = Path.GetFullPath(path);
        Result = null;
        State = InvestigationState.Idle;
        progress.Value = null;
        elapsed.Reset();
        Error = null;
        AppLog.Operation("FolderScanTargetSelected", "path=" + SelectedPath);
    }

    public bool Start()
    {
        if (IsRunning || SelectedPath is null) return false;
        cancellation = new();
        Result = null;
        progress.Value = null;
        Error = null;
        State = InvestigationState.Scanning;
        elapsed.Restart();
        AppLog.Operation("FolderScanStarted", "path=" + SelectedPath);
        try { pending = scan(SelectedPath, progress, cancellation.Token); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            pending = Task.FromException<FolderScanResult>(ex);
        }
        return true;
    }

    public void Cancel()
    {
        if (!IsRunning || State == InvestigationState.Cancelling) return;
        AppLog.Operation("FolderScanCancelRequested");
        State = InvestigationState.Cancelling;
        cancellation!.Cancel();
    }

    public void Tick()
    {
        if (pending is not { IsCompleted: true }) return;
        try
        {
            var result = pending.GetAwaiter().GetResult();
            cancellation!.Token.ThrowIfCancellationRequested();
            Result = result;
            State = InvestigationState.Completed;
            AppLog.Operation("FolderScanCompleted", $"files={result.Root.TotalFileCount}; folders={result.Root.SubfolderCount + 1}; readErrors={result.Root.ReadErrorCount}; skippedLinks={result.Root.SkippedLinkCount}; elapsedMs={result.Elapsed.TotalMilliseconds:F0}");
        }
        catch (OperationCanceledException)
        {
            State = InvestigationState.Cancelled;
            AppLog.Operation("FolderScanCancelled");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            State = InvestigationState.Failed;
            Error = ex.Message;
            AppLog.Error("FolderScanFailed", ex);
        }
        finally { elapsed.Stop(); pending = null; cancellation!.Dispose(); cancellation = null; }
    }

    public void Dispose()
    {
        if (pending is null) return;
        Cancel();
        elapsed.Stop();
        var source = cancellation!;
        _ = pending.ContinueWith(task => { _ = task.Exception; source.Dispose(); }, CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        pending = null;
        cancellation = null;
    }

    private sealed class LatestProgress : IProgress<FolderScanProgress>
    {
        public FolderScanProgress? Value;
        public void Report(FolderScanProgress value) => Volatile.Write(ref Value, value);
    }
}
