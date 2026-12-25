using System.Runtime.InteropServices;

namespace YukailarkDeskWatch.UI;

// DesktopGL's GameWindow.Handle is an SDL_Window pointer on every desktop OS.
internal static class SdlWindowVisibility
{
    static SdlWindowVisibility() => NativeLibrary.SetDllImportResolver(typeof(SdlWindowVisibility).Assembly, (name, assembly, searchPath) =>
    {
        if (name != "DeskWatch.SDL2") return IntPtr.Zero;
        string library = OperatingSystem.IsWindows() ? "SDL2.dll" : OperatingSystem.IsMacOS()
            ? "libSDL2-2.0.0.dylib" : "libSDL2-2.0.so.0";
        return NativeLibrary.Load(library, assembly, searchPath);
    });

    [DllImport("DeskWatch.SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_HideWindow(IntPtr window);
    [DllImport("DeskWatch.SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_ShowWindow(IntPtr window);
    [DllImport("DeskWatch.SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_RaiseWindow(IntPtr window);
    [DllImport("DeskWatch.SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_RestoreWindow(IntPtr window);
    [DllImport("DeskWatch.SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint SDL_GetWindowFlags(IntPtr window);

    public static void Hide(IntPtr window) => SDL_HideWindow(window);
    public static bool IsVisible(IntPtr window) => (SDL_GetWindowFlags(window) & 4) != 0;
    public static void Show(IntPtr window)
    {
        SDL_ShowWindow(window);
        SDL_RestoreWindow(window);
        SDL_RaiseWindow(window);
    }
}
