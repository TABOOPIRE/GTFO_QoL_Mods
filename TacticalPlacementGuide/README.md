# TacticalPlacementGuide

A sleek, zero-bloat replacement for `Trajectory_Lines_When_Placing`.

## Preview

![TacticalPlacementGuide Wall Sentry Wedge](TacticalPlacementGuide.jpg)
![TacticalPlacementGuide Floor Sentry Wedge](TacticalPlacementGuide1.jpg)

## Features
- **Zero ugly debug wireframes**: Replaces `DebugDraw3D.DrawCone` with smooth, wall-occluded holographic `LineRenderer` guides.
- **Trip Mine Laser & Impact Ring**: Projects a crisp laser beam that stops flush at the opposite wall/door with a subtle target ring.
- **True Per-Sentry Range & Detection Cone (v1.1.0)**: Automatically reads each Sentry Gun's real `Sentry_DetectionMaxRange` and `Sentry_DetectionMaxAngle` from GTFO's `ArchetypeDataBlock` — Sniper Sentry (`50m / ±20°`), Burst & HEL Auto (`25m / ±30°`), Shotgun Sentry (`10m / ±40°`), and custom rundown sentries — with independent per-ray wall occlusion and Bot Command menu support.
- **Zero Combat Overhead**: Uses pooled renderers disabled completely whenever you are not holding a mine or sentry gun.
- **Fully Configurable**: Colors, beam width, ranges, cone angle, and toggles in `BepInEx/config/Local.TacticalPlacementGuide.cfg`.
