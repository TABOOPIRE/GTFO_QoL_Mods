# GTFO QoL Mods Collection

> **Official Website, Direct `.zip` Downloads & Feedback:** https://gtfomod-ctyg.soulnotes.workers.dev  
> **Bug Reports & Suggestions:** https://gtfomod-ctyg.soulnotes.workers.dev/#feedback

A collection of 5 lightweight, zero-extra-dependency client-side BepInEx 6 (IL2CPP) quality-of-life and bug-fix mods for **GTFO**. Every mod only requires `BepInExPack_GTFO` (`3.2.4+`) — no `LocaliaCore` or heavy runtime frameworks required.

## Included Mods

| Mod | Version | Description | Source & Docs |
| :--- | :---: | :--- | :--- |
| **CursorReconnectFix** | `1.0.1` | 100% automatic recovery for the Windows mouse cursor stuck in screen center after wireless mouse wake/battery swap or USB reconnect (zero default hotkeys, optional manual rescue key in `.cfg`). | [CursorReconnectFix/](CursorReconnectFix/) |
| **TacticalPlacementGuide** | `1.0.0` | Sleek, wall-occluded holographic laser beams, wall impact rings, and dynamic sentry detection wedges when placing trip mines and sentry guns (including Bot Menu). Zero overhead during combat. | [TacticalPlacementGuide/](TacticalPlacementGuide/) |
| **CleanPingEverything** | `1.0.1` | Lightweight client-side Middle-Mouse ping for any wall, floor, chokepoint, or close-range sleeping enemy (12m, excludes awake/shadow enemies). | [CleanPingEverything/](CleanPingEverything/) |
| **CleanSentryPlacement** | `1.0.0` | Place Sentry Guns cleanly on stairs, crates, ledges, walls, and uneven surfaces with expanded pickup reach so you can always retrieve them. Pairs natively with `TacticalPlacementGuide`. | [CleanSentryPlacement/](CleanSentryPlacement/) |
| **CleanResourceMarker** | `1.0.2` | Ultra-lightweight, event-driven resource markers with 13 holographic vector icons, accurate remaining uses (`X1`–`X6+`), Middle-Mouse ping boost, smooth ADS auto-fade, and zero closed-container X-ray. | [CleanResourceMarker/](CleanResourceMarker/) |

## In-Game Previews

### TacticalPlacementGuide & CleanSentryPlacement
![TacticalPlacementGuide & CleanSentryPlacement](TacticalPlacementGuide/TacticalPlacementGuide.jpg)
![TacticalPlacementGuide Floor Cone](TacticalPlacementGuide/TacticalPlacementGuide1.jpg)

### CleanPingEverything
![CleanPingEverything Ping Showcase](CleanPingEverything/CleanPingEverything2.jpg)

### CleanResourceMarker
![CleanResourceMarker In-Game Preview](CleanResourceMarker/CleanResourceMarker.jpg)

## Building Any Mod from Source

1. Install [.NET 6 SDK](https://dotnet.microsoft.com/download/dotnet/6.0).
2. Set the `GTFO_BEPINEX_PATH` environment variable (or pass `-p:GTFOBepInExPath="<path to your GTFO BepInEx folder>"`) pointing to a GTFO profile containing BepInEx 6 IL2CPP `core/` and `interop/` assemblies.
3. Build any mod folder independently:
   ```bash
   dotnet build CursorReconnectFix/CursorReconnectFix.csproj -c Release
   dotnet build TacticalPlacementGuide/TacticalPlacementGuide.csproj -c Release
   dotnet build CleanPingEverything/CleanPingEverything.csproj -c Release
   dotnet build CleanSentryPlacement/CleanSentryPlacement.csproj -c Release
   dotnet build CleanResourceMarker/CleanResourceMarker.csproj -c Release
   ```
4. Copy the compiled `.dll` from `<Mod>/bin/Release/net6.0/` into `BepInEx/plugins/` (for `CleanResourceMarker`, also copy its `icons/` folder beside the DLL).

## License
MIT License — see [LICENSE](LICENSE).
