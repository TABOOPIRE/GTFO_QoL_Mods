# Changelog

## 1.0.2

- Added GTFO's native Wwise ping placement audio feedback on custom pings (`AK.EVENTS.PING_PLACED_GENERIC` for world surfaces and `AK.EVENTS.PING_PLACED_SPECIFIC` for sleeping enemies), with a `PlayPingSound` config toggle (default `true`).

## 1.0.1

- Fixed critical ping lockout bug across expeditions / level restarts / checkpoints (`_nextCustomPingTime` previously used `Clock.Time`, which resets to `0` on a new run and froze pings until the old timer elapsed; now uses monotonic `Time.unscaledTime`).
- Fixed intermittent missed pings caused by invisible trigger volumes (bioscans, door triggers, fog volumes), teammates/bots near the crosshair, dead enemy corpses, or non-pingable enemies (awake, shadow, or sleepers beyond range) swallowing the raycast — now uses sorted `Physics.RaycastAll` with `QueryTriggerInteraction.Ignore` and cleanly passes through to the solid surface behind them.
- Expanded raycast mask to `MASK_BULLETWEAPON_RAY | MASK_WORLD | MASK_DEFAULT` and nudged wall ping positions `4cm` along surface normal to prevent wall clipping.
- Added native `enemy.RequireTagForDetection` shadow check and downed-player guard (`__instance.Alive`).

## 1.0.0

- Initial release.
- Non-destructive Prefix+Postfix on `LocalPlayerAgent.UpdateGlobalInput` (zero idle overhead, Communication Menu safe).
- Supports pinging any world geometry plus visible sleeping enemies within configurable range.
