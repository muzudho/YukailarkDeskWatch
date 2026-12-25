using Microsoft.Xna.Framework.Input;
using StationeryUI.Canvas;
using StationeryUI.Controls;
using YukailarkDeskWatch.UI;

namespace YukailarkDeskWatch.Core.Tests;

internal static class Program
{
    private static void Main()
    {
        LogTests.Run();
        TestSession();
        TestInput();
        FolderScanTests.Run();
        FindingsTests.Run();
    }

    private static void TestSession()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "session-tests", Guid.NewGuid().ToString("N"));
        var completion = new TaskCompletionSource<IReadOnlyList<DriveReading>>();
        int reads = 0, warnings = 0;
        var session = new WatchSession(new(root), () => { reads++; return completion.Task; });
        session.LowSpace += _ => warnings++;
        var now = DateTimeOffset.UtcNow;
        session.Tick(now);
        session.Refresh("test", now);
        Assert(reads == 1 && session.IsChecking, "no overlapping samples");
        completion.SetResult([new("C:", 100, 5), new("offline", 0, 0, "unavailable")]);
        session.Tick(now);
        Assert(warnings == 1 && session.Readings.Count == 2, "sample and low-space handling");
        session.Tick(now.AddMinutes(4));
        Assert(reads == 1, "five-minute interval");
        session.Refresh("test", now);
        session.Tick(now);
        Assert(warnings == 1, "low-space warning deduplication");
        completion = new(); completion.SetResult([new("C:", 100, 50)]);
        session.Refresh("test", now); session.Tick(now);
        completion = new(); completion.SetResult([new("C:", 100, 5)]);
        session.Refresh("test", now); session.Tick(now);
        Assert(warnings == 2, "notification rearmed after recovery");
        session.SetNotifications(false);
        Assert(!new WatchSession(new(root)).Notifications, "compatible settings persisted");
        completion = new(); completion.SetException(new IOException("Test inaccessible path"));
        session.Refresh("test", now); session.Tick(now);
        Assert(session.Notice is not null && !session.IsChecking, "sample error retains application state");
        completion = new(); completion.SetResult([new("C:", 100, 80)]);
        session.Tick(now.AddMinutes(6)); session.Tick(now.AddMinutes(6));
        Assert(session.Readings[0].Free == 80 && session.Notice is null, "sampling recovers on next interval and clears stale error");
        string blocked = Path.Combine(root, "blocked");
        File.WriteAllText(blocked, "not a directory");
        var denied = new WatchSession(new(blocked));
        denied.SetNotifications(false);
        Assert(denied.Notifications && denied.Notice is not null, "failed save keeps previous setting");
        string malformed = Path.Combine(root, "malformed");
        Directory.CreateDirectory(malformed);
        File.WriteAllText(Path.Combine(malformed, "settings.json"), "{invalid");
        var recovered = new WatchSession(new(malformed));
        Assert(recovered.Notifications && recovered.Notice is not null, "invalid settings fall back without crashing");
        recovered.SetNotifications(false);
        Assert(!recovered.Notifications && recovered.Notice is null, "successful save repairs invalid settings");
        var actual = DriveReader.ReadAsync().GetAwaiter().GetResult();
        Assert(actual.All(row => !string.IsNullOrWhiteSpace(row.Name)), "real drive names");
        if (OperatingSystem.IsWindows()) Assert(actual.Any(row => row.IsAvailable), "real fixed-drive capacity sampling");
        Console.WriteLine("PASS: portable monitoring, scheduling, error recovery, notification episodes and settings compatibility");
    }

    private static void TestInput()
    {
        int clicks = 0;
        var input = new StationeryInput();
        var model = new IconButtonModel(new(20, 20, 80, 40), "test");
        WatchButton[] buttons = [new("test", model, "test", () => clicks++)];
        var pointer = new ScreenPoint(30, 30);
        input.Update(buttons, true, pointer, false, new());
        input.Update(buttons, true, pointer, true, new());
        input.Update(buttons, false, pointer, false, new());
        input.Update(buttons, true, pointer, false, new());
        Assert(clicks == 0 && !model.IsPressed, "deactivation cancels press");
        input.Update(buttons, true, pointer, true, new());
        input.Update(buttons, true, pointer, false, new());
        Assert(clicks == 1, "normal pointer click");
        input.Update(buttons, false, pointer, true, new(Keys.Enter));
        input.Update(buttons, true, pointer, true, new(Keys.Enter));
        input.Update(buttons, true, pointer, false, new());
        Assert(clicks == 1, "reactivation does not replay held input");
        input.Update(buttons, true, pointer, false, new(Keys.Tab));
        input.Update(buttons, true, pointer, false, new(Keys.Enter));
        Assert(clicks == 2, "keyboard action");
        model.IsEnabled = false;
        input.Update(buttons, true, pointer, true, new());
        input.Update(buttons, true, pointer, false, new(Keys.Space));
        Assert(clicks == 2, "disabled button ignores pointer and keyboard");
        var viewport = new UiViewport { Scale = 1.5, Offset = new(50, 20) };
        Assert(model.Contains(viewport.ToLogical(new(95, 65))), "scaled drawing and hit coordinates agree");
        var reverse = new StationeryInput();
        int reverseChoice = 0;
        WatchButton[] choices = [
            new("first", new(new(0, 0, 10, 10), "first"), "first", () => reverseChoice = 1),
            new("last", new(new(20, 0, 10, 10), "last"), "last", () => reverseChoice = 2)];
        reverse.Update(choices, true, new(-1, -1), false, new());
        reverse.Update(choices, true, new(-1, -1), false, new(Keys.LeftShift, Keys.Tab));
        reverse.Update(choices, true, new(-1, -1), false, new(Keys.Enter));
        Assert(reverseChoice == 2, "initial reverse tab selects final control");
        Console.WriteLine("PASS: StationeryUI inactive/activation input suppression, pointer, keyboard, disabled controls and scaling");
    }

    private static void Assert(bool condition, string message) { if (!condition) throw new Exception("FAIL: " + message); }
}
