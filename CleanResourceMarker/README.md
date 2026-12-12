# CleanResourceMarker

An ultra-lightweight, event-driven resource marker mod for **GTFO** with crisp holographic vector icons, accurate remaining uses (`X1`–`X6+`), zero `Physics.SphereCastAll` overhead, and zero extra dependencies (no `LocaliaCore` required).

## Preview / 遊戲實景預覽

![CleanResourceMarker In-Game Preview](CleanResourceMarker.jpg)
![CleanResourceMarker Small Box & Flashlight](CleanResourceMarker1.jpg)

> *In-game examples showing clean tactical vector icons with accurate synchronized pack counts (`TOOL X2`, `MELTER X3`, `FLASHLIGHT`), small-box & locker line-of-sight visibility, and zero closed-container X-ray.*

## Features / 主要功能

- **Event-Driven Item Registry (Zero Frame-Spam)**: Hooks item spawn, container open, pickup/drop, and ammo sync directly — never spams `Physics.SphereCastAll` or `GetComponentInParent` every frame.
- **No Closed-Locker X-Ray**: Items inside unopened lockers/boxes remain hidden until the container is opened and visible in line-of-sight.
- **Accurate Synchronized Pack Uses**: Displays exact remaining uses (`X1`–`X6+`), compatible with `ResourceStack`, modded pack sizes, and `Warden HoloHUD`.
- **13 Crisp Holographic Vector Icons**: Full coverage for Ammo, Med, Tool, and Disinfection Packs (long range), plus C-Foam Grenades, C-Foam & Explosive Trip Mines, Fog Repellers, Lock Melters, Syringes, Flashlights, and Glow Sticks (close range).
- **Middle-Mouse Ping Boost**: Pinging near discovered resources temporarily boosts their display range across the map for the whole team.
- **Smooth ADS Auto-Fade**: Gently fades markers while aiming down sights (`AdsFadeFactor` in config) so your sightlines stay unobstructed.
- **Checkpoint & Multi-Run Clean**: Automatically clears and rebuilds cleanly across checkpoints and consecutive expeditions.

## Configuration / 設定檔

After launching the game once, customize ranges, fade strength, and labels in:
`BepInEx/config/Local.CleanResourceMarker.cfg`

You can also replace any of the 13 PNG icons inside `BepInEx/plugins/.../CleanResourceMarker/icons/` with your own custom artwork.

## Compatibility / 相容性

- **BepInExPack_GTFO** (`3.2.4+`) — only required dependency.
- Pairs seamlessly with **Warden HoloHUD**, **ResourceStack**, and vanilla GTFO HUD.
- Designed as a clean, drop-in lightweight alternative to `ResourceHelper` (do not run both at the same time).
