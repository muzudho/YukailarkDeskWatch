using YukailarkDeskWatch.Core;

namespace YukailarkDeskWatch.UI;

/// <summary>OS integration supplied by a host. No WinForms or Win32 types cross this boundary.</summary>
public interface IDesktopServices
{
    bool StartupAvailable { get; }
    bool StartupEnabled { get; }
    void SetStartup(bool enabled);
    void OpenLogFolder();
    void NotifyLowSpace(DriveReading reading);
    Task<string?> ChooseFolderAsync(string? initialPath);
    void OpenFolder(string path);
    Task CopyPathAsync(string path);
}
