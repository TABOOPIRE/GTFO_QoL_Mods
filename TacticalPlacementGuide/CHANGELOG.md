# Changelog

## 1.2.1

- Added automatic 3-language localization (Traditional Chinese / Simplified Chinese / English) for the floating tactical readout matching GTFO's current client language (`Localization.Text.TextLocalizationService.CurrentLanguage`), plus an optional `Language` config override (`Auto`, `ZH-TW`, `ZH-CN`, `EN`).
- Migrated floating readout from IMGUI to a zero-overhead Screen-Space Overlay `TextMeshProUGUI` using GTFO's native CJK `TMP_FontAsset` for razor-sharp Traditional & Simplified Chinese rendering.

## 1.2.0

- **Nearby Deployed Sentry Crossfire Overlay**: While holding a Sentry Gun to place, faintly displays the detection cones of already-deployed nearby sentries (event-driven tracker, zero `FindObjectsOfType`) so teams can align crossfire and close blind spots effortlessly.
- **Distance Tick Rings & Full-Damage Inner Arc**: Adds concentric 10m distance rings plus an accented inner arc at each sentry's true full-damage falloff threshold (`ArchetypeDataBlock.DamageFalloff.x` — Sniper `30m`, Burst/Auto `10m`, Shotgun `4m`), reusing existing fan raycasts with zero extra physics cost.
- **Explosive vs C-Foam Trip Mine Upgrade + Weak Door Blast Warning**: Distinguishes C-Foam mines (ice-blue + splash coverage ring) from Explosive mines (forward blast cone), and automatically highlights Explosive mines in warning amber with `! WEAK DOOR` if placed on or aimed dangerously close to a destructible `LG_WeakDoor`.
- **Vertical Pitch Sightlines**: Adds subtle upper/lower vertical depression bounds on Sentry Guns for stairs, catwalks, and wall-mounted placements.
- **Compact Floating Tactical Readout**: Crisp visor pill showing sentry type, range, cone angle, full-damage distance, live LOS, or mine laser length / door warning (zero cost when idle; all features individually toggleable in config).

## 1.1.0

- Automatically reads each Sentry Gun's true `Sentry_DetectionMaxRange` and `Sentry_DetectionMaxAngle` directly from GTFO's `ArchetypeDataBlock` (Sniper Sentry: `50m / ±20°`, Burst & HEL Auto Sentry: `25m / ±30°`, Shotgun Sentry: `10m / ±40°`, plus automatic support for custom rundown modded sentries including 360° cones).
- Full detection wedge now extends to each sentry's real detection distance with independent per-ray obstacle occlusion (central pillars carve accurate cutouts instead of shrinking the entire fan).
- Supports reading the selected Bot's actual equipped Sentry Gun archetype when placing via the Bot Command menu.
- Added `UseTrueSentryStats` config option (default `true`) with manual fallback ranges.

## 1.0.0

- Initial release.
- Wall-occluded holographic laser beam + impact ring for Explosive and C-Foam Trip Mines.
- Center LOS sightline + dynamic wall-conforming horizontal detection wedge for Sentry Guns (player & Bot Menu).
- Zero-allocation pooled LineRenderers with automatic cleanup on unwield or mine depletion.
