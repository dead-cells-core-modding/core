# AnyAspectRatio

![Any Aspect Ratio preview](preview.png)

A sample mod that lets the game fill a window of any aspect ratio, ported to the
DCCM framework from the patch logic of DEAD-CELLS-Any-Aspect-Ratio by TLin-Y.

## Source

- Original mod README:
  <https://github.com/TLin-Y/SteamAnyAspectRatioMods/blob/main/Dead%20Cells/README.md>
- Original implementation:
  [deadcells_ARFix.cpp](https://github.com/TLin-Y/SteamAnyAspectRatioMods/blob/main/Dead%20Cells/deadcells_ARFix.cpp)
- License: MIT

The preview image uses screenshots from the original project.

## What it does

- Removes the two stage size clamps inside `Main.onResize`, so wider screens show
  more to the sides and taller screens show more above and below.
- Optionally changes the view scale. `1.0` is the game's normal view.
- Optionally locks `sdl.Window.set_displayMode` with a hook, so the game cannot
  change the window mode while the mod manages the window.
- Optionally makes the game window borderless and sets its size and position.
- Adds a settings page under **Options → Core Modding → Any Aspect Ratio**.

The stage clamps and view scale are edited with a bytecode mixin that only
changes the affected instructions inside `Main.onResize`; the rest of the method
is left alone. The display mode setter is locked with a hook rather than a
bytecode edit.

## Configuration

The configuration is written to `coremod/config/AnyAspectRatio.json` on the
first launch.

| Key | Default | Description |
| --- | --- | --- |
| `Enabled` | `true` | Master switch for all features. |
| `FillWindow` | `true` | Remove the stage size clamps. |
| `Fov` | `1.0` | View scale multiplier, allowed range `0.25` to `4.0`. |
| `ManageWindow` | `true` | Control the window's border, size and position. |
| `LockDisplayMode` | `true` | Lock the game's display mode setter while `ManageWindow` is enabled. |
| `Borderless` | `true` | Remove the window border. |
| `Width` | `1280` | Window client width in pixels. `0` uses the monitor width. |
| `Height` | `800` | Window client height in pixels. `0` uses the monitor height. |

Set both `Width` and `Height` to `0` to use the full monitor resolution. While
`ManageWindow` is enabled, the in-game Window Mode option has no effect; set
`ManageWindow` to `false` to control the window with the game's own options.

## Menu

The in-game page exposes the same settings:

- Enable Any Aspect Ratio
- Remove stage size clamps
- View scale slider
- Manage game window
- Borderless window
- Window size (click to cycle through presets, including Full monitor)
- Lock display mode

The master switch, the stage clamp option and the view scale are read when the
game starts because they change game bytecode; restart the game after changing
them. The window options and the display mode lock are applied immediately.

## Localization

The `.po` sources and compiled `.mo` translations for English and Chinese live
in `assets/lang`. They are packed into `res.pak` under the `AnyAspectRatio`
namespace, registered with `GetText.Instance.RegisterMod`, and loaded by the
game's language system. Other languages fall back to English.

## Steam Workshop

- Suggested item title: `[DCCM] Any Aspect Ratio`
- Preview image: `preview.png`
- Ready-to-paste bilingual description: `workshop-description.txt`

## Notes

- The patch targets the current game bytecode. If a game update changes the
  instructions in `Main.onResize`, the mod logs a warning and leaves the
  affected part unchanged instead of guessing.
- Window management uses SDL and currently targets the `sdl.Window` backend used
  by the game. If the window cannot be found or controlled, the mod logs a
  warning and the bytecode patches still apply.
- Build this sample from the repository root:

  ```powershell
  dotnet build sample/AnyAspectRatio/AnyAspectRatio.csproj
  ```

  The build requires the DCCM MDK; see the repository documentation for setup.
