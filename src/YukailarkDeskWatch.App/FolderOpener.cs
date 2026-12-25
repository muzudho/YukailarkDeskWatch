using System.Diagnostics;

namespace YukailarkDeskWatch.App;

internal static class FolderOpener
{
    public static void Open(string directory)
    {
        Directory.CreateDirectory(directory);
        Launch(directory);
    }

    public static void OpenExisting(string directory)
    {
        if ((File.GetAttributes(directory) & FileAttributes.Directory) == 0)
            throw new IOException("フォルダーが存在しないか、フォルダーではありません。");
        Launch(directory);
    }

    private static void Launch(string directory)
    {
        // Launch Explorer directly: treating a directory as a ShellExecute target
        // can fail with access denied even when the directory itself is accessible.
        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            UseShellExecute = false,
            WorkingDirectory = Environment.SystemDirectory
        };
        start.ArgumentList.Add(Path.GetFullPath(directory));
        using var process = Process.Start(start);
        if (process is null) throw new IOException("Explorer を起動できませんでした。");
    }
}
