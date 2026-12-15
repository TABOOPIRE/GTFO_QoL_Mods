# CursorReconnectFix

Fixes the Windows + Unity 2019.4 bug in GTFO where unplugging/replugging a USB mouse, waking a wireless mouse after battery swap/sleep, or resetting a USB mouse hub causes the Windows mouse arrow cursor to get stuck visibly in the middle of the screen while aiming.

## Features
- **Zero extra dependencies**: Only requires `BepInExPack_GTFO` (compatible with any GTFO modpack).
- **Automatic USB / Wireless / Hub Reconnect Detection**: Uses read-only Win32 `GetRawInputDeviceList` polling (never hooks `WndProc` or steals mouse input) to detect mouse disconnect/reconnect events and automatically re-hide the OS cursor.
- **Stuck-Center Cursor Guard**: Automatically catches a visible OS cursor pinned to the center of the game window while actively aiming, without interfering with Steam Overlay, Discord Overlay, or in-game menus/map/lobby.
- **Safe Two-Stage Recovery**:
  1. Forces a clean 1-frame Unity `Cursor.lockState` / `Cursor.visible` bounce (aborts immediately if you open a menu on that frame).
  2. If Windows drifted the thread `ShowCursor` display count above `-1` or left an active `HCURSOR`, normalizes `ShowCursor` to **exact `-1`** (so Pause/Map/Lobby menus always show the cursor normally), clears `SetCursor(NULL)`, and sends `WM_SETCURSOR`.
- **Purely Automatic by Default (Zero Hotkey Conflicts)**: Works 100% automatically in the background with `ManualFixHotkey` set to `None` by default (never clashes with `F10` in HUD or Bot Command mods); you can still bind an optional manual rescue key in `BepInEx/config/Local.CursorReconnectFix.cfg` if ever needed.
