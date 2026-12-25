using System.Reflection;
using YukailarkDeskWatch.App;

namespace YukailarkDeskWatch.SmokeTests;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Contains("--verify-folder-opening"))
        {
            FolderOpenTests.Run();
            return;
        }
        LogTests.Run();
        foreach (bool background in new[] { false, true })
        {
            using var signal = new EventWaitHandle(false, EventResetMode.AutoReset);
            using var form = new WatchForm(signal, background);
            form.Show();
            PumpUntil(() => background ? !form.Visible : form.Visible);
            Assert(form.Visible != background, "initial window visibility");
            signal.Set();
            PumpUntil(() => form.Visible);
            var grid = Descendants(form).OfType<DataGridView>().Single();
            PumpUntil(() => grid.Rows.Count > 0);
            Assert(grid.Rows.Count > 0, "drive capacity readings");
            form.Close();
            Assert(!form.IsDisposed && !form.Visible, "close hides to tray");
            signal.Set();
            PumpUntil(() => form.Visible);
            Assert(form.Visible, "activation restores window");
            var field = typeof(WatchForm).GetField("tray", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var tray = (NotifyIcon)field.GetValue(form)!;
            ((ToolStripMenuItem)tray.ContextMenuStrip!.Items[^1]).PerformClick();
            Assert(form.IsDisposed, "tray exit disposes application window");
            Console.WriteLine($"PASS: {(background ? "background" : "manual")} startup, capacity, hide, restore, exit");
        }
    }

    private static IEnumerable<Control> Descendants(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Descendants(child)));

    private static void PumpUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        do
        {
            Application.DoEvents();
            if (condition()) return;
            Thread.Sleep(20);
        } while (DateTime.UtcNow < deadline);
        throw new Exception("Timed out waiting for application state.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
    }
}
