# WellWise (GameHelper port)

WellWise marks the three Well of Souls choices with tier badges. This folder is the
source snapshot of the GameHelper plugin (`Gamehelper\Plugins\WellWise`).

## Layout

- `WellWiseCore.cs` – plugin entry, Well window scanning, badge drawing, diagnostics.
- `UiNode.cs` – raw UI element wrapper (text, rect, visibility, children, parent).
- `ItemMemoryProbe.cs` – reads item entities behind UI slots (Base component, Mods component item level at `+0x240`).
- `LabelText.cs` – strips game label markup (`[Cold]` → `Cold`, `[Attack|Attacks]` → `Attacks`).
- `WellOfSoulsTierResolver.cs`, `ItemClassMatcher.cs`, `ItemSnapshot.cs` – tier lookup by item class, item level and option text.
- `data/well_of_souls_tiers.json` – tier database.
- `tests/WellWise.Tests` – regression tests (no game required).

## Build

The plugin references the GameHelper project. In this workspace the GameHelper fork lives at
`..\Gamehelper` relative to the snapshot's original location; adjust the `ProjectReference`
in `WellWise.csproj` if you build from a separate checkout.

```
dotnet build WellWise.csproj -c Release
dotnet run --project tests\WellWise.Tests -c Release
```

Build with GameHelper closed so the deployed DLL is not locked.
