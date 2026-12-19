# TX Toolkit for AutoCAD 2027 (v2.1.0)

Managed C# (`.NET 10`, `x64`, WPF) AutoCAD 2027 (`R26.0`, full non-LT) plugin integrating TRILUX LiveLink DALI planning, zoning, auto-numbering/labelling, mounting-height-dependent sensor coverage, Excel (`.xlsx`), browser-compatible `.llp`, and single-layer wiring schematic export.

## Requirements
- **AutoCAD 2027** (`R26.0`), 64-bit Windows (full AutoCAD or vertical; AutoCAD LT / `ACLT` is excluded).
- **Microsoft Edge WebView2 Runtime** (preinstalled on Windows 11) for the embedded LiveLink Configurator window. All CAD, Load Scope, Excel, `.llp`, and Wiring export tools work even if WebView2 is absent.
- **No administrator rights required.**

## Installation (No Admin Rights)
1. Close AutoCAD 2027 if running.
2. Run `Install-TXToolkit.bat` (or copy the `TXToolkit.bundle` folder into `%APPDATA%\Autodesk\ApplicationPlugins\TXToolkit.bundle`).
3. Start AutoCAD 2027. The **TX Toolkit** ribbon tab appears automatically with panels `Clean`, `Design`, `Analytics` (coming soon), and `LiveLink`.

To uninstall, run `Uninstall-TXToolkit.bat` or delete `%APPDATA%\Autodesk\ApplicationPlugins\TXToolkit.bundle`.

## LiveLink Panel & Commands
| Button | Command | Purpose |
|---|---|---|
| Setup | `TXLL_SETUP` | Project parameters (zone/area level), hardware settings, default sensor mounting height, drawing unit check (`mm`). |
| References | `TXLL_REFS` | Right-dockable palette; auto-detects text/block refs (excluding grids), `ET/DALI`, qty, `DALI (DST)` default / `Standard` emergency toggle, per-row `DST`, inline `+ Add reference` below the last row, and drawing picker. Auto-recalculates and refreshes tags on close/OK. |
| Floors | `TXLL_FLOORS` | Right-dockable palette with `Mark on drawing`, `Adjust`, click-name-to-rename, gear settings (instant-apply, auto-hide on click-away), and delete icons; large 30%-transparent floor labels visible only in Floor/Zone modes. |
| Zones | `TXLL_ZONES` | Right-dockable palette with `+ New Zone` below the last zone and at the bottom; creation card has name on top and `Draw Rectangle` / `Draw Polyline` at the bottom (drawing starts immediately; `ESC` cancels); clicking a zone zooms to it; multi-boundary zones across floors, hardware routing display, and delete icon. |
| Manual Addr | `TXLL_MANADDR` | Right-dockable palette; selecting `DALI Gear` or `Emergency (DST)` immediately activates placement (`TXLL_MANADDR_PLACE`) using the next available address in the zone. |
| PB4 | `TXLL_PB4` | Continuous click-to-place rounded `200x200 mm` PB4 blocks (ACI `250`, white centered Arial, address offset `+120, -120 mm`). Automatically upgrades legacy `120x120 mm` PB4 block definitions. |
| Sensor coverage | `TXLL_SENSORCOV` | Generates mounting-height-dependent sensor coverage blocks (no outer trunking rect, `100 mm` `REF` text height; upgrades legacy `40 mm` blocks on label refresh). Select generated sensors first to edit height/type and regenerate labels. |
| Update Labels | `TXLL_LABEL` | Tags refresh automatically on LiveLink edits; click to manually recalculate and refresh all zone and device DALI labels after later drawing edits. |
| Configurator | `TXLL_CONFIG` | Large embedded LiveLink HTML configurator (header/footer and `01 Project parameters` removed; sections renumbered `01`–`03`; sensors included in BOM) synced bidirectionally with the drawing. |
| Excel export | `TXLL_EXCEL` | Generates the formatted `LiveLink Planner` `.xlsx` workbook via an isolated `AssemblyLoadContext` (preventing conflicts with AutoCAD's bundled `ClosedXML`/`OpenXml`), including conditional data bars and sensors in BOM. |
| Wiring diagram | `TXLL_WIRING` | Exports LiveLink Premium wiring schematic to `.dxf` or inserts it into the drawing on single layer `Lighting controls - TRILUX` preserving component colors. |
| Export .llp | `TXLL_LLP` | Exports the project in the exact `.llp` JSON format used by the browser HTML LiveLink Planner. |
| Coverage | `TXLL_TOGGLECOV` *(toggle)* | Shows or hides the `PIR coverage` layer. |
| AutoLock | *(toggle)* | Locks LiveLink layers whenever no LiveLink tool is active. |
| Load Scope | *(gauge)* | Appears while drawing/selecting zones; shows live Gears, Inputs, and `mA` load bars. |
| *(utility)* | `TXLL_RIBBON` | Rebuilds the `TX Toolkit` ribbon tab if dismissed by a workspace switch. |

## DWG Backward Compatibility
All metadata is stored exclusively with native AutoCAD entities, `NOD/TXTK_LIVELINK/PROJECT_JSON` (ASCII chunked `Xrecord`), and `RegApp("TXTK_LL")` `XData` (zero custom proxy objects). Drawings open and save cleanly in AutoCAD 2022-2026 and other CAD tools while retaining TX Toolkit metadata when reopened in AutoCAD 2027.

## Sensor Coverage Profiles
The 8 E-Line sensor coverage profiles match the official `TX Toolkit.html` `X7` interpolation table verbatim. Six additional LiveLink sensor types (`dual-hf`, `beg-pd4g`, `beg-pd4n`, `ir4360`, `sensotec-pir`, `sensotec-hf`) are marked `Estimated = true` in `Catalog.cs` because they are not in the E-Line table; always verify critical coverage against manufacturer datasheets.

## Building from Source
Requires `.NET 10 SDK` (`10.0.x`) and NuGet access (`AutoCAD.NET 26.0.0`, `ClosedXML 0.105.1`, `Microsoft.Web.WebView2 1.0.3240.44`):
- **Windows:** `.\build-bundle.ps1`
