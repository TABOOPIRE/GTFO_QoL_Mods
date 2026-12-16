# GTFO QoL Mods Collection (BepInEx 6 IL2CPP · Zero Extra Dependencies)

[![GTFO BepInEx 6 IL2CPP](https://img.shields.io/badge/GTFO-BepInEx%206%20IL2CPP-1af2c7?style=for-the-badge)](https://gtfomod-ctyg.soulnotes.workers.dev/qol-mods)
[![Direct Downloads](https://img.shields.io/badge/Direct%20Downloads-Official%20Site-3ed5e8?style=for-the-badge)](https://gtfomod-ctyg.soulnotes.workers.dev/qol-mods)
[![Releases](https://img.shields.io/badge/GitHub-Releases-ea8e2e?style=for-the-badge)](https://github.com/TABOOPIRE/GTFO_QoL_Mods/releases)

> **Dedicated QoL Suite Download Page:** https://gtfomod-ctyg.soulnotes.workers.dev/qol-mods  
> **Official Website (All CTYG GTFO Mods & 6-in-1 Pack):** https://gtfomod-ctyg.soulnotes.workers.dev  
> **Visual Install Guide (7-Step Walkthrough):** https://gtfomod-ctyg.soulnotes.workers.dev/install  
> **Bug Reports & Suggestions (No Login Required):** https://gtfomod-ctyg.soulnotes.workers.dev/feedback

A collection of **8 lightweight, zero-extra-dependency BepInEx 6 (IL2CPP)** quality-of-life and bug-fix mods for **GTFO**. Every mod only requires `BepInExPack_GTFO` (`3.2.4+`) — no `LocaliaCore` or heavy runtime frameworks required, and 100% compatible with **[CTYG L4D2HUD](https://github.com/TABOOPIRE/CTYG_L4D2HUD)**, **[GTFO 2017HUD](https://github.com/TABOOPIRE/GTFO_2017HUD)**, **[WARDEN HOLO HUD](https://gtfomod-ctyg.soulnotes.workers.dev/warden-holohud)**, and **[HoloBotCommand](https://gtfomod-ctyg.soulnotes.workers.dev/holo-bot-command)**.

## Included Mods (8 Total)

| Mod | Version | Description | Download / Docs |
| :--- | :---: | :--- | :--- |
| **CarryItemSafeDropFix** | `1.0.0` | Fixes and prevents carried items from falling into the floor and getting stuck, with related bug fixes. | [GitHub Release (.zip)](https://github.com/TABOOPIRE/GTFO_QoL_Mods/releases/tag/CarryItemSafeDropFix-v1.0.0) |
| **HoloTerminalQoL** | `1.2.0` | Pure Client-Side terminal efficiency suite: smart cycling Tab autocomplete (current-zone priority), shared cross-terminal `↑ / ↓` command history within the expedition, and 10 customizable `Alt + 1 ~ Alt + 0` macros (auto `{ZONE}` & smart `{MISSION}`). | [GitHub Release (.zip)](https://github.com/TABOOPIRE/GTFO_QoL_Mods/releases/tag/HoloTerminalQoL-v1.2.0) |
| **ComfortControlsQoL** | `1.1.0` | Tap `[E]` once instead of holding down `[E]` for timed interactions (revives, resource boxes, security doors, cell inserts & sentry pickup) while keeping exact 100% vanilla hold duration (hold-`[E]` only; does not affect L4D-style resource giving). | [GitHub Release (.zip)](https://github.com/TABOOPIRE/GTFO_QoL_Mods/releases/tag/ComfortControlsQoL-v1.1.0) |
| **TacticalPlacementGuide** | `1.2.1` | Sleek, wall-occluded holographic laser beams, true per-sentry range/cone & full-damage inner arcs, 10m range rings, deployed crossfire overlays, Explosive vs C-Foam mines with weak-door warnings & trilingual readout. | [TacticalPlacementGuide/](TacticalPlacementGuide/) |
| **CleanSentryPlacement** | `1.0.0` | Place Sentry Guns cleanly on stairs, crates, ledges, walls, and uneven surfaces with expanded pickup reach so you can always retrieve them. Pairs natively with `TacticalPlacementGuide`. | [CleanSentryPlacement/](CleanSentryPlacement/) |
| **CleanPingEverything** | `1.0.2` | Lightweight client-side Middle-Mouse ping for any wall, floor, chokepoint, or close-range sleeping enemy (12m, excludes awake/shadow enemies) with native GTFO ping audio. | [CleanPingEverything/](CleanPingEverything/) |
| **CleanResourceMarker** | `1.0.2` | Ultra-lightweight, event-driven resource markers with 13 holographic vector icons, accurate remaining uses (`X1`–`X6+`), Middle-Mouse ping boost, smooth ADS auto-fade, and zero closed-container X-ray. | [CleanResourceMarker/](CleanResourceMarker/) |
| **CursorReconnectFix** | `1.0.1` | 100% automatic recovery for the Windows mouse cursor stuck in screen center after wireless mouse wake/battery swap or USB reconnect (zero default hotkeys, optional manual rescue key in `.cfg`). | [CursorReconnectFix/](CursorReconnectFix/) |

## Quick Installation (Thunderstore / r2modman)

1. Install `BepInExPack_GTFO` (`3.2.4+`).
2. Download any mod `.zip` from **[Releases](https://github.com/TABOOPIRE/GTFO_QoL_Mods/releases)** or the **[Official Website](https://gtfomod-ctyg.soulnotes.workers.dev/qol-mods)**.
3. In Thunderstore Mod Manager / r2modman: **Settings → Profile → Import local mod** → select the `.zip` and launch **Modded**.

## In-Game Previews

### TacticalPlacementGuide & CleanSentryPlacement
![TacticalPlacementGuide & CleanSentryPlacement](TacticalPlacementGuide/TacticalPlacementGuide.jpg)
![TacticalPlacementGuide Floor Cone](TacticalPlacementGuide/TacticalPlacementGuide1.jpg)

### CleanPingEverything
![CleanPingEverything Ping Showcase](CleanPingEverything/CleanPingEverything2.jpg)

### CleanResourceMarker
![CleanResourceMarker In-Game Preview](CleanResourceMarker/CleanResourceMarker.jpg)

## Building Open-Source Modules from Source

1. Install [.NET 6 SDK](https://dotnet.microsoft.com/download/dotnet/6.0).
2. Set the `GTFO_BEPINEX_PATH` environment variable (or pass `-p:GTFOBepInExPath="<path to your GTFO BepInEx folder>"`) pointing to a GTFO profile containing BepInEx 6 IL2CPP `core/` and `interop/` assemblies.
3. Build any open-source mod folder independently:
   ```bash
   dotnet build CursorReconnectFix/CursorReconnectFix.csproj -c Release
   dotnet build TacticalPlacementGuide/TacticalPlacementGuide.csproj -c Release
   dotnet build CleanPingEverything/CleanPingEverything.csproj -c Release
   dotnet build CleanSentryPlacement/CleanSentryPlacement.csproj -c Release
   dotnet build CleanResourceMarker/CleanResourceMarker.csproj -c Release
   ```
4. Copy the compiled `.dll` from `<Mod>/bin/Release/net6.0/` into `BepInEx/plugins/` (for `CleanResourceMarker`, also copy its `icons/` folder beside the DLL).
