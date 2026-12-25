# StationeryUI UI subset

Source: https://github.com/muzudho/StationeryUI

Pinned upstream commit: `2d188e041f8960c2ec04ab6e18a013cca0e04a39` (local source inspected 2026-12-25).

MIT copyright and permission notice: [LICENSE](LICENSE). Upstream provenance: [UPSTREAM-NOTICES.md](UPSTREAM-NOTICES.md).

The user requested extracting usable UI parts from the unfinished framework. This directory contains only:

- ScreenPoint / ScreenRectangle from Canvas/GridViewport.cs; the grid class is omitted.
- Canvas/UiViewport.cs, Controls/IconButtonModel.cs, Controls/StationeryButtonRenderer.cs, Theming/StationeryTheme.cs.
- Platform/ITextRasterizer.cs and MonoGame/RasterTextRenderer.cs.
- Windows/WindowsTextRasterizer.cs, compiled only into the Windows host through a linked Compile item.

Except for the geometry extraction, the C# files are copied unchanged. No JSON layout engine, editor, inspector, media, fonts, sounds or application content is included. No absolute checkout reference is needed to build this repository.

Game Oasis (`KifuwarabeGo2026`) was consulted for its separation of portable GUI code and Windows infrastructure, persistent StationeryUI button models and cancellable Game.OnExiting handling. No Game Oasis application code was copied.

The subset references MonoGame.Framework.DesktopGL 3.8.5.1. Its runtime dependencies retain their licenses; see the package notices included when distributing binaries.
