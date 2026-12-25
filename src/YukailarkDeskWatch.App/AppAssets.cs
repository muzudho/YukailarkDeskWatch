namespace YukailarkDeskWatch.App;

internal static class AppAssets
{
    public static Icon LoadTrayIcon()
    {
        using var stream = Resource("YukailarkDeskWatch.AppIcon.ico");
        using var icon = new Icon(stream, SystemInformation.SmallIconSize);
        return (Icon)icon.Clone();
    }

    public static byte[] LoadWindowIcon()
    {
        using var stream = Resource("YukailarkDeskWatch.AppIcon.png");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static Stream Resource(string name) => typeof(AppAssets).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException("アイコンの埋め込みリソースが見つかりません: " + name);
}
