# CleanSentryPlacement

A lightweight, zero-dependency replacement for `Localia-SentryGunEverywhere` (with no ugly `DebugDraw3D` wireframes).

## Preview

![CleanSentryPlacement Wall Placement](TacticalPlacementGuide.jpg)

## Features
- **Any-Surface Sentry Placement**: Place sentries smoothly on stairs, crates, ledges, pillars, walls, and ceilings (or cap by `MaxSurfaceAngle` in config).
- **Easy Retrieval**: Expands the placed sentry's pickup hitbox (`PickupHitboxScale`, default `1.6x`) so wall- or ledge-mounted sentries are always easy to pick back up.
- **Seamless Mod Compatibility**: Keeps vanilla `PlaceOnGround` spawn flow intact (fully compatible with `SentryAmmoGuard`, `SentryAmmoPercentageScreen`, and `TacticalPlacementGuide`'s 3D holographic detection wedge).
- **Zero Extra Dependencies**: Only requires `BepInExPack_GTFO`.
