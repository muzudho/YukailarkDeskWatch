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
    [DllImport("DeskWatch.SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SDL_CreateRGBSurfaceFrom(IntPtr pixels, int width, int height, int depth, int pitch, uint red, uint green, uint blue, uint alpha);
    [DllImport("DeskWatch.SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_SetWindowIcon(IntPtr window, IntPtr surface);
    [DllImport("DeskWatch.SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_FreeSurface(IntPtr surface);

    public static void SetIcon(IntPtr window, int width, int height, byte[] rgba)
    {
        var pinned = GCHandle.Alloc(rgba, GCHandleType.Pinned);
        try
        {
            bool little = BitConverter.IsLittleEndian;
            IntPtr surface = SDL_CreateRGBSurfaceFrom(pinned.AddrOfPinnedObject(), width, height, 32, checked(width * 4),
                little ? 0xffu : 0xff000000u, little ? 0xff00u : 0xff0000u,
                little ? 0xff0000u : 0xff00u, little ? 0xff000000u : 0xffu);
            if (surface == IntPtr.Zero) throw new InvalidOperationException("SDL のアイコン画像を作成できませんでした。");
            try { SDL_SetWindowIcon(window, surface); }
            finally { SDL_FreeSurface(surface); }
        }
        finally { pinned.Free(); }
    }

    public static void Hide(IntPtr window) => SDL_HideWindow(window);
    public static bool IsVisible(IntPtr window) => (SDL_GetWindowFlags(window) & 4) != 0;
    public static void Show(IntPtr window)
    {
        SDL_ShowWindow(window);
        SDL_RestoreWindow(window);
        SDL_RaiseWindow(window);
    }
}
