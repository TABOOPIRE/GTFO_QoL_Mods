# Changelog

## 1.0.1

- Changed default `ManualFixHotkey` from `F10` to `None` so the mod runs 100% automatically with zero hotkey conflicts against `GTFO 2017HUD`, `HoloBotCommand`, or other mods using `F10` (users can still bind an optional manual key in `BepInEx/config/Local.CursorReconnectFix.cfg`).

## 1.0.0

- Initial release.
- Automatic detection of USB/wireless/hub mouse reconnects via read-only `GetRawInputDeviceList`.
- Automatic detection of OS cursor stuck at screen center while aiming in FPS mode (Steam/Discord overlay safe).
- Two-stage Unity + Win32 `ShowCursor` normalization (exact `-1`) recovery.
- Configurable `F10` manual rescue hotkey and logging options in `BepInEx/config/Local.CursorReconnectFix.cfg`.
