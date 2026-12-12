# TacticalPlacementGuide

A sleek, zero-bloat replacement for `Trajectory_Lines_When_Placing`.

## Preview

![TacticalPlacementGuide Wall Sentry Wedge](TacticalPlacementGuide.jpg)
![TacticalPlacementGuide Floor Sentry Wedge](TacticalPlacementGuide1.jpg)

## Features
- **Zero ugly debug wireframes**: Replaces `DebugDraw3D.DrawCone` with smooth, wall-occluded holographic `LineRenderer` guides.
- **Trip Mine Laser & Impact Ring**: Projects a crisp laser beam that stops flush at the opposite wall/door with a subtle target ring.
- **Dynamic Sentry Sightline & Detection Wedge**: Shows a center LOS beam plus a live wall-occluded horizontal detection cone so you can align doors, stairs, and corners accurately (also supports Bot Command placement).
- **Zero Combat Overhead**: Uses pooled renderers disabled completely whenever you are not holding a mine or sentry gun.
- **Fully Configurable**: Colors, beam width, ranges, cone angle, and toggles in `BepInEx/config/Local.TacticalPlacementGuide.cfg`.
