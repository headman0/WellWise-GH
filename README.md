# WellWise (GameHelper port)

WellWise is a GameHelper plugin for Path of Exile 2's Well of Souls. It reads the three revealed Well choices, identifies the item being modified, and draws compact tier/range badges above each choice row.
All credits goes to devklex for the Exilecore2 Plugin (https://github.com/devklex/WellWise)

This is a port of the ExileCore2 plugin of the same name. It targets the GameHelper fork (`Gamehelper/GameHelper.csproj`) and uses only GameHelper APIs.

## What It Shows

- Current roll tier for each visible Well choice.
- Prefix or suffix side for matched choices.
- Current tier range, including multi-value and hybrid stats.
- Best tier/range available for the current item class and item level.
- Higher item-level T1 requirement when the current item cannot roll the absolute top tier.
- Adjacent overlapping tiers when an exact boundary value belongs to more than one tier.
- `Tier unknown` when the option text or item context cannot be matched safely.

Example labels:

```text
Prefix  T8  +19 (15-24)
Suffix  T1  11% (10-15%)
Prefix  T4  24% / +17 (21-26% / 17-20)
Item max T1 39-42% / +33-39
```

```text
Prefix  T2/T3  100% (87-100% / 100-119%)
Suffix  T3  +31 (31-35)
Item max T2 +36-40% | T1 needs ilvl 82 +41-45%
```

## Feature List

- Controller-friendly overlay for Well of Souls choices.
- Uses actual Well choice rows, not unrelated tooltip or chat text.
- Uses the item shown in the Well window for class and item level.
- Handles flat, percent, damage-range, and hybrid modifiers.
- Handles regular jewel choices, jewel desecrated choices, and Heart of the Well jewel choices.
- Handles Breach/Otherworldly accessory choices from Altered Collarbone.
- Shows whether a matched choice is a prefix or suffix.
- Shows exact overlapping tier boundaries, for example `T2/T3  100% (87-100% / 100-119%)`.
- Handles item-level locked top tiers.
- Clears stale choice overlays after a choice is confirmed or the Well returns to the reveal prompt.
- Includes local Well of Souls tier data only; no valuation, price checking, build-demand data, or trade API logic.
- Throttled UI scanning with cached roots first and broad fallback scanning only occasionally.
- Partial Well reads are retried with backoff and cooldown so a stuck UI path cannot hammer the render loop.
- Diagnostic report export for troubleshooting missed or partial Well reads.

## Build And Install

From the `Gamehelper` repository root:

```powershell
dotnet build Plugins\WellWise\WellWise.csproj -c Debug
```

The build copies `WellWise.dll`, `WellWise.pdb` and `data\well_of_souls_tiers.json` to:

```text
GameHelper\bin\<Configuration>\net10.0-windows\win-x64\Plugins\WellWise
```

The plugin is also part of `GameOverlay.sln`, so a whole-solution build deploys it as well. Close GameHelper before rebuilding, otherwise the deployed DLL is locked.

## GitHub Release / GameHelper Plugin Updater

The project declares its updater repository in `WellWise.csproj`:

```xml
<PluginRepository>https://github.com/headman0/WellWise-GH</PluginRepository>
<PluginGameHelperMin>3.0.11</PluginGameHelperMin>
```

Because of that, a `Release` build also runs GameHelper's `--pack-plugin` step and writes the
two files required by the plugin updater to `bin\PluginRelease\`:

```text
bin\PluginRelease\plugin.json
bin\PluginRelease\WellWise.zip
```

To make the repository importable via **Settings → Plugins → Add from GitHub**, publish both
files as assets of a GitHub release whose tag is `v<Version>` (for example `v1.0.0`). The tag,
`plugin.json` version, DLL assembly version and release ZIP name must all match. The ZIP must
contain `plugin.json`, `WellWise.dll` and `data\well_of_souls_tiers.json` at its root; the
build step already produces that layout.

The updater only supports the GitHub-release (DLL) path in Release builds. The optional Git
checkout integration is compiled into Debug builds only and additionally refuses to take over
a `Plugins\WellWise` folder that is not a Git clone of the same repository.

## Compatibility / Differences From The ExileCore2 Version

- GameHelper does not expose the typed Well window API that ExileCore2 provided (typed Well window state, typed option list, typed item tooltip context). The plugin therefore always uses the generic UI tree scan (`GameUi`, `LeftPanel`, `RightPanel`) to find the Well window, choice rows, option text and item context.
- UI elements are read through a small `UiNode` wrapper (`UiNode.cs`) that reads labels, visibility, rectangles and children directly from game memory via GameHelper's `UiElementBase`, `PluginUiElementReflection` and `UiElementBaseOffset` helpers.
- Overlay drawing uses `ImGui.GetBackgroundDrawList()`.
- The tier data matches Path of Exile 2 1.0 (game data of 14 December 2026), including the Tower Shield, Crest Shield and Targe item classes that replaced Shield.

## Settings

Settings are stored in `Plugins\WellWise\config\settings.txt` (JSON).

- `Enable`: turns the plugin on/off.
- `ShowOptionText`: optionally includes the Well option text inside the small overlay badge for debugging. Off by default because the game already shows the option text.
- `ShowAreaDebugOverlay`: draws a small area-detection label showing whether WellWise thinks you are in The Well of Souls.
- `DebugMode`: logs throttled scan errors to the GameHelper console, and one line per badge whenever the shown badges change (item, choice text, tier, range and rule).
- `RecordDiagnosticScan`: writes a scan log every 0.5s while in The Well of Souls (and every 2s elsewhere) to `Plugins\WellWise\diagnostics\`.
- `Reload tier data` button: reloads `data/well_of_souls_tiers.json` without restarting GameHelper.
- `Export diagnostic report` button: writes a timestamped report to `Plugins\WellWise\diagnostics\` with area info, visible Well roots, option text, UI paths, item context, and tier-match details.
- `LastStatus`, `LastContext`, `LastOptions`, `LastDiagnosticCapture`: read-only status fields for quick troubleshooting.

## Tests

The tier resolver regression tests live in `tests\WellWise.Tests`:

```powershell
dotnet run --project Plugins\WellWise\tests\WellWise.Tests -c Release
```

## Edge Cases To Watch

- If GGG changes the Well UI tree, WellWise may show no labels until the UI paths are updated.
- If only one or two choices are found, WellWise backs off and cools down instead of retrying every frame.
- If the Well item class or item level cannot be read, WellWise intentionally refuses to guess a confident tier.
- Some modifier families have overlapping numeric ranges. Exact overlaps are shown with multiple tiers, while non-exact fallback matches still choose the closest/best tier.
- Hybrid stats need per-component formatting. A flat component should stay flat, for example `+17-20`, not `+17-20%`.
- Added-damage rolls use multiple numbers and can overlap between adjacent tiers; exact boundaries should be checked with screenshots if something looks surprising.
- Jewel options use a separate raw data domain from normal equipment, so screenshots and debug dumps are useful if a jewel still shows `Tier unknown`.
- `Tier unknown` is safer than a fake tier. It usually means missing item context, unsupported option text, or a data coverage gap.
- The data file may need regeneration after large PoE2 balance patches.
