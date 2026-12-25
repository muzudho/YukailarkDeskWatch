using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StationeryUI.Canvas;
using StationeryUI.Controls;
using StationeryUI.MonoGame;
using StationeryUI.Platform;
using StationeryUI.Theming;
using YukailarkDeskWatch.Core;

namespace YukailarkDeskWatch.UI;

/// <summary>Portable DesktopGL screen. The Windows host supplies only OS services and font rasterization.</summary>
public partial class DeskWatchGame : Game
{
    public const int LogicalWidth = 1000, LogicalHeight = 740, RowsPerPage = 4;
    private readonly GraphicsDeviceManager graphics;
    private readonly IDesktopServices desktop;
    private readonly ITextRasterizer rasterizer;
    private readonly byte[]? windowIcon;
    private readonly ConcurrentQueue<Action> commands = new();
    private StationeryInput input = new();
    private readonly UiViewport viewport = new();
    private readonly List<WatchButton> buttons = [];
    private readonly StationeryTheme theme = StationeryTheme.Light;
    private SpriteBatch sprites = null!;
    private Texture2D pixel = null!;
    private RasterTextRenderer text = null!;
    private KeyboardState previousKeys;
    private bool startupEnabled, startupAvailable, hidden, allowExit, loaded, wasActive;
    private int page;
    public WatchSession Session { get; }
    public bool IsHidden => hidden;
    public bool NativeWindowVisible => loaded && SdlWindowVisibility.IsVisible(Window.Handle);
    public bool WindowIconApplied { get; private set; }
    public IReadOnlyList<WatchButton> Buttons => buttons;
    public event Action? FrameRendered;
    public event Action? Updated;
    public event Action? ActivatedExistingInstance;

    public DeskWatchGame(IDesktopServices desktop, ITextRasterizer rasterizer, WatchSession? session = null, bool background = false, byte[]? windowIcon = null)
    {
        this.desktop = desktop;
        this.rasterizer = rasterizer;
        this.windowIcon = windowIcon;
        Session = session ?? new();
        hidden = background;
        graphics = new(this)
        {
            PreferredBackBufferWidth = LogicalWidth, PreferredBackBufferHeight = LogicalHeight,
            SynchronizeWithVerticalRetrace = false
        };
        Window.Title = "Yukailark's Desk Watch";
        Window.AllowUserResizing = true;
        IsMouseVisible = true;
        TargetElapsedTime = TimeSpan.FromSeconds(1d / 30);
        InactiveSleepTime = TimeSpan.FromMilliseconds(50);
        Add("refresh", 30, 105, 164, 42, "今すぐ確認", () => Session.Refresh("button", DateTimeOffset.UtcNow));
        Add("logs", 210, 105, 232, 42, "ログフォルダーを開く", OpenLogs);
        Add("hide", 458, 105, 164, 42, "トレイに収納", HideWindow);
        Add("previous", 30, 506, 100, 34, "前へ", () => page = Math.Max(0, page - 1));
        Add("next", 148, 506, 100, 34, "次へ", () => page = Math.Min(PageCount - 1, page + 1));
        Add("startup", 30, 558, 940, 42, "サインイン時に自動起動する", ChangeStartup, true);
        Add("notifications", 30, 614, 940, 42, "空き容量が 10% 未満になったら通知する", () => Session.SetNotifications(!Session.Notifications), true);
        InitializeInvestigation();
        Session.LowSpace += NotifyLowSpace;
    }

    private int PageCount => Math.Max(1, (Session.Readings.Count + RowsPerPage - 1) / RowsPerPage);

    protected override void LoadContent()
    {
        sprites = new(GraphicsDevice);
        pixel = new(GraphicsDevice, 1, 1);
        pixel.SetData(new[] { Color.White });
        text = new(GraphicsDevice, sprites, rasterizer);
        loaded = true;
        if (windowIcon is not null)
        {
            try
            {
                using var stream = new MemoryStream(windowIcon, false);
                using var icon = Texture2D.FromStream(GraphicsDevice, stream);
                var pixels = new byte[checked(icon.Width * icon.Height * 4)];
                icon.GetData(pixels);
                SdlWindowVisibility.SetIcon(Window.Handle, icon.Width, icon.Height, pixels);
                WindowIconApplied = true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { AppLog.Error("WindowIconLoadFailed", ex); }
        }
        try { startupAvailable = desktop.StartupAvailable; startupEnabled = startupAvailable && desktop.StartupEnabled; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            startupAvailable = false;
            Session.ReportError("StartupSettingReadFailed", ex, "自動起動設定を読み取れませんでした。");
        }
        if (hidden) HideWindow();
        AppLog.Operation("StationeryScreenStarted", $"background={hidden}");
        base.LoadContent();
    }

    public void RequestShow() => commands.Enqueue(() =>
    {
        SdlWindowVisibility.Show(Window.Handle);
        hidden = false;
        TargetElapsedTime = TimeSpan.FromSeconds(1d / 30);
        AppLog.Operation("WindowOpened");
    });
    public void RequestHide() => commands.Enqueue(HideWindow);
    public void RequestRefresh() => commands.Enqueue(() => Session.Refresh("tray", DateTimeOffset.UtcNow));
    public void RequestOpenLogs() => commands.Enqueue(OpenLogs);
    public void RequestExit() => commands.Enqueue(() => { allowExit = true; AppLog.Operation("ExitRequested"); Exit(); });
    public void NotifyExistingInstance() => commands.Enqueue(() =>
    {
        AppLog.Operation("ExistingInstanceActivated");
        ActivatedExistingInstance?.Invoke();
        RequestShow();
    });

    private void HideWindow()
    {
        hidden = true;
        SdlWindowVisibility.Hide(Window.Handle);
        TargetElapsedTime = TimeSpan.FromMilliseconds(500);
        AppLog.Operation("WindowHiddenToTray");
    }

    protected override void OnExiting(object sender, ExitingEventArgs args)
    {
        if (!allowExit)
        {
            args.Cancel = true;
            HideWindow();
        }
        base.OnExiting(sender, args);
    }

    protected override void Update(GameTime gameTime)
    {
        // DesktopGL may show the native window after LoadContent/BeginRun.
        // Reapply background visibility when the actual run loop begins.
        if (hidden && SdlWindowVisibility.IsVisible(Window.Handle)) SdlWindowVisibility.Hide(Window.Handle);
        while (commands.TryDequeue(out var command)) command();
        Session.Tick(DateTimeOffset.UtcNow);
        UpdateInvestigation();
        page = Math.Clamp(page, 0, PageCount - 1);
        buttons[0].Model.IsEnabled = !Session.IsChecking;
        buttons[3].Model.IsEnabled = page > 0;
        buttons[4].Model.IsEnabled = page < PageCount - 1;
        buttons[5].Model.IsEnabled = startupAvailable;
        buttons[5].Model.IsSelected = startupEnabled;
        buttons[6].Model.IsSelected = Session.Notifications;
        var mouse = Mouse.GetState();
        var keys = Keyboard.GetState();
        bool active = IsActive && !hidden && folderPicker is null;
        UpdateViewport();
        input.Update(buttons.Where(button => button.IsVisible).ToArray(), active, viewport.ToLogical(new(mouse.X, mouse.Y)), mouse.LeftButton == ButtonState.Pressed, keys);
        if (active && wasActive && keys.IsKeyDown(Keys.Escape) && previousKeys.IsKeyUp(Keys.Escape)) HideWindow();
        previousKeys = keys;
        wasActive = active;
        if (hidden) SuppressDraw();
        Updated?.Invoke();
        base.Update(gameTime);
    }

    private void UpdateViewport()
    {
        viewport.Scale = Math.Max(0.05, Math.Min(GraphicsDevice.Viewport.Width / (double)LogicalWidth, GraphicsDevice.Viewport.Height / (double)LogicalHeight));
        viewport.Offset = new((GraphicsDevice.Viewport.Width - LogicalWidth * viewport.Scale) / 2,
            (GraphicsDevice.Viewport.Height - LogicalHeight * viewport.Scale) / 2);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(new Color(223, 224, 216));
        UpdateViewport();
        var transform = Matrix.CreateScale((float)viewport.Scale) * Matrix.CreateTranslation((float)viewport.Offset.X, (float)viewport.Offset.Y, 0);
        sprites.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: transform);
        Fill(new(0, 0, LogicalWidth, LogicalHeight), theme.Background);
        Fill(new(0, 0, 8, LogicalHeight), theme.Accent);
        Label("Yukailark's Desk Watch", new(30, 20, 600, 40), 30, true);
        if (investigationPage) DrawInvestigation();
        else
        {
            Label($"ドライブの空き容量を見守ります  /  {Session.Readings.Count} ドライブ", new(32, 65, 850, 26), 17);
            DrawDriveTable();
            Label($"{page + 1} / {PageCount} ページ", new(272, 506, 360, 34), 16);
        }
        foreach (var button in buttons.Where(button => button.IsVisible)) DrawButton(button);
        string status = Session.IsChecking ? "容量を確認しています…" : Session.LastChecked is { } last
            ? $"最終確認: {last.ToLocalTime():yyyy/MM/dd HH:mm:ss}  ／  5 分ごとに確認" : "確認を待っています…";
        Label(investigationPage ? InvestigationFooter : status, new(30, 674, 940, 24), 16);
        string? notice = Session.Notice ?? (AppLog.LastWriteError is null ? null : "ログの保存に失敗しています。保存先の権限・空き容量を確認してください。");
        if (notice is not null && !investigationPage) Label(notice, new(30, 705, 810, 24), 15, color: new(164, 68, 42));
        else Label(investigationPage ? "論理容量の合計です。圧縮・ハードリンク等によりドライブ使用量とは異なります。" : "× / Esc でトレイへ収納   ・   Tab と Enter / Space でも操作できます", new(30, 705, 810, 24), 14);
        string version = GetType().Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.4.0";
        Label("v" + version, new(875, 700, 100, 26), 15);
        sprites.End();
        text.EndFrame();
        FrameRendered?.Invoke();
        base.Draw(gameTime);
    }

    private void DrawDriveTable()
    {
        Fill(new(30, 172, 940, 318), new(255, 253, 246));
        Fill(new(30, 172, 940, 40), new(225, 231, 218));
        Label("ドライブ", new(48, 177, 170, 30), 16, true);
        Label("使用量 / 総容量", new(230, 177, 330, 30), 16, true);
        Label("空き容量", new(600, 177, 220, 30), 16, true);
        Label("空き率", new(838, 177, 110, 30), 16, true);
        var rows = Session.Readings.Skip(page * RowsPerPage).Take(RowsPerPage).ToArray();
        for (int index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            int y = 217 + index * 66;
            Label(row.Name, new(48, y, 165, 35), 23, true);
            if (!row.IsAvailable)
            {
                Label(row.Error ?? "取得できません", new(230, y, 700, 35), 18, color: new(164, 68, 42));
                continue;
            }
            Label($"{WatchSession.FormatBytes(row.Total - row.Free)} / {WatchSession.FormatBytes(row.Total)}", new(230, y, 330, 35), 19);
            Label(WatchSession.FormatBytes(row.Free), new(600, y, 210, 35), 21, true);
            Label($"{row.FreePercent:F1}%", new(838, y, 110, 35), 21, true, row.FreePercent < 10 ? new(164, 68, 42) : theme.Accent);
            Fill(new(230, y + 42, 700, 5), new(226, 229, 218));
            Fill(new(230, y + 42, (int)(700 * Math.Clamp(1 - row.FreePercent / 100, 0, 1)), 5), row.FreePercent < 10 ? new(201, 126, 55) : theme.Accent);
        }
        if (rows.Length == 0) Label(Session.IsChecking ? "ドライブを確認しています…" : "監視対象の固定ドライブがありません。", new(48, 238, 860, 55), 20);
    }

    private void Add(string id, int x, int y, int width, int height, string label, Action click, bool checkbox = false) =>
        buttons.Add(new(id, new(new(x, y, width, height), label) { Theme = theme }, label, click, checkbox));

    private void DrawButton(WatchButton button) => StationeryButtonRenderer.Draw(button.Model, Fill, Outline, (bounds, color) =>
    {
        var rectangle = Rect(bounds);
        if (button.Id.StartsWith("tree-row-", StringComparison.Ordinal))
        {
            DrawFolderRow(button, rectangle, color);
            return;
        }
        if (button.IsCheckbox)
        {
            var check = new ScreenRectangle(bounds.X + 13, bounds.Y + 10, 22, 22);
            Outline(check, 2, color);
            if (button.Model.IsSelected)
            {
                Fill(check with { X = check.X + 5, Y = check.Y + 5, Width = 12, Height = 12 }, theme.Accent);
            }
            rectangle = new(rectangle.X + 49, rectangle.Y + 2, rectangle.Width - 60, rectangle.Height - 4);
        }
        else rectangle = new(rectangle.X + 12, rectangle.Y + 2, rectangle.Width - 24, rectangle.Height - 4);
        text.Draw(button.Label, rectangle, Convert(color), 18);
    }, theme);

    private void Fill(ScreenRectangle bounds, ButtonColor color)
    {
        if (bounds.Width > 0 && bounds.Height > 0) sprites.Draw(pixel, Rect(bounds), Convert(color));
    }
    private void Outline(ScreenRectangle bounds, double thickness, ButtonColor color)
    {
        Fill(bounds with { Height = thickness }, color);
        Fill(bounds with { Y = bounds.Y + bounds.Height - thickness, Height = thickness }, color);
        Fill(bounds with { Width = thickness }, color);
        Fill(bounds with { X = bounds.X + bounds.Width - thickness, Width = thickness }, color);
    }
    private void Label(string value, Rectangle bounds, int size, bool bold = false, ButtonColor? color = null) =>
        text.Draw(value, bounds, Convert(color ?? theme.Text), size, bold);
    private static Rectangle Rect(ScreenRectangle rectangle) => new((int)rectangle.X, (int)rectangle.Y, (int)rectangle.Width, (int)rectangle.Height);
    private static Color Convert(ButtonColor color) => Color.FromNonPremultiplied(color.R, color.G, color.B, color.A);

    private void OpenLogs()
    {
        AppLog.Operation("LogFolderOpenRequested");
        try { desktop.OpenLogFolder(); Session.ClearNotice("LogFolderOpenFailed"); AppLog.Operation("LogFolderOpened"); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Session.ReportError("LogFolderOpenFailed", ex, "ログフォルダーを開けませんでした: " + ex.Message);
        }
    }
    private void ChangeStartup()
    {
        AppLog.Operation("StartupSettingChangeRequested", $"enabled={!startupEnabled}");
        try { desktop.SetStartup(!startupEnabled); startupEnabled = !startupEnabled; Session.ClearNotice("StartupSettingChangeFailed"); AppLog.Operation("StartupSettingChanged", $"enabled={startupEnabled}"); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Session.ReportError("StartupSettingChangeFailed", ex, "自動起動の設定を変更できませんでした: " + ex.Message);
        }
    }
    private void NotifyLowSpace(DriveReading row)
    {
        AppLog.Operation("LowSpaceNotificationRequested", $"drive={row.Name}");
        try { desktop.NotifyLowSpace(row); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Session.ReportError("LowSpaceNotificationFailed", ex, "容量低下の通知を表示できませんでした。");
        }
    }

    /// <summary>Call from FrameRendered, before the frame is presented.</summary>
    public void SaveScreenshot(string path)
    {
        int width = GraphicsDevice.PresentationParameters.BackBufferWidth;
        int height = GraphicsDevice.PresentationParameters.BackBufferHeight;
        var data = new Color[width * height];
        GraphicsDevice.GetBackBufferData(data);
        using var texture = new Texture2D(GraphicsDevice, width, height);
        texture.SetData(data);
        using var file = File.Create(path);
        texture.SaveAsPng(file, width, height);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Session.LowSpace -= NotifyLowSpace;
            Investigation.Dispose();
            text?.Dispose(); pixel?.Dispose(); sprites?.Dispose();
        }
        base.Dispose(disposing);
    }
}
