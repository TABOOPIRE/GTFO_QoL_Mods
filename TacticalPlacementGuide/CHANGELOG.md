# Changelog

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
