# Third-party notices

The application's original code is MIT licensed. Dependencies retain their own licenses.

- StationeryUI UI subset, commit `2d188e041f8960c2ec04ab6e18a013cca0e04a39`, MIT. Copyright (c) 2026 むずでょ. Source and notices: [third_party/StationeryUI](third_party/StationeryUI/README.md). Earlier extraction provenance is preserved in UPSTREAM-NOTICES.md.
- MonoGame.Framework.DesktopGL 3.8.5.1, Microsoft Public License. Source: https://github.com/MonoGame/MonoGame/tree/5e9fe9b100ffa67026dff97cc8adffae1414534e
- MonoGame.Library.SDL 2.32.10.2 / SDL 2.32.10, zlib. Source/build: https://github.com/MonoGame/MonoGame.Library.SDL
- MonoGame.Library.OpenAL 1.24.3.4 / OpenAL Soft 1.24.3, LGPL. Source/build: https://github.com/MonoGame/MonoGame.Library.OpenAL/tree/4d08985956a3278adad0bd51486fc1b217b829d2 ; upstream: https://github.com/kcat/openal-soft/tree/1.24.3 . OpenAL is distributed as a separate, replaceable DLL; no linking or packaging into the application binary is performed.
- NVorbis 0.10.4, MIT. Source: https://github.com/NVorbis/NVorbis
- Microsoft .NET / Windows Desktop Runtime, MIT and included third-party notices. Source: https://github.com/dotnet/runtime and https://github.com/dotnet/windowsdesktop . The publish script copies license texts from the runtime version actually restored.

Dependency license texts are under `third_party/licenses` in the source and `licenses` in a packaged ZIP. The StationeryUI license and upstream notices are also included in the ZIP. Fonts use installed Windows system fonts and are not redistributed. No music, audio clips or character assets are included.
