# TacticalPlacementGuide

A sleek, zero-bloat holographic placement guide for GTFO Trip Mines and Sentry Guns (zero combat overhead, zero extra dependencies).

## Preview

![TacticalPlacementGuide Wall Sentry Wedge](TacticalPlacementGuide.jpg)
![TacticalPlacementGuide Floor Sentry Wedge](TacticalPlacementGuide1.jpg)

## Features (v1.2.0)
- **True Per-Sentry Range, Angle & Full-Damage Falloff**: Reads real GTFO `ArchetypeDataBlock` values live — Sniper (`50m / ±20°`, full damage `30m`), Burst & HEL Auto (`25m / ±30°`, full damage `10m`), Shotgun (`10m / ±40°`, full damage `4m`), plus custom rundown modded sentries & Bot Command menu.
- **Concentric Range Rings & Vertical Pitch Bounds**: Subtle 10m distance arcs inside the fan (zero extra raycasts) plus upper/lower vertical pitch sightlines for stairs, catwalks, and wall-mounted turrets.
- **Teammate / Deployed Sentry Crossfire Overlay**: While placing a new Sentry Gun, faintly overlays nearby already-deployed sentries' scan cones to eliminate blind spots (event-driven tracker; hides immediately on unwield).
- **Explosive vs C-Foam Trip Mines + Weak Door Safety**: Distinct ice-blue C-Foam mode (splash radius) vs Explosive mode (forward blast cone) with automatic amber `! WEAK DOOR` blast warning when placing near a destructible weak door.
- **Compact Floating Tactical Readout**: Crisp single-line visor readout showing sentry type, range, angle, full-damage range, and live LOS (or mine laser length & door warnings).
- **Zero Combat Overhead & Fully Configurable**: All pooled renderers and GUI disable completely when unwielded. Toggle every feature in `BepInEx/config/Local.TacticalPlacementGuide.cfg`.
