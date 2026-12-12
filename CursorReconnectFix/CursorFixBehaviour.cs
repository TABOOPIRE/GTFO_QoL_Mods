using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace CursorReconnectFix;

/// <summary>
/// Thin IL2CPP MonoBehaviour shim attached to BepInEx's persistent manager object.
/// All Win32 interop and state tracking lives in <see cref="CursorRecoveryEngine"/> so
/// Il2CppInterop only injects standard Unity lifecycle methods.
/// </summary>
public sealed class CursorFixBehaviour : MonoBehaviour
{
    public CursorFixBehaviour(IntPtr ptr) : base(ptr) { }

    private void Update() => CursorRecoveryEngine.OnUpdate();

    private void LateUpdate() => CursorRecoveryEngine.OnLateUpdate();

    private void OnApplicationFocus(bool hasFocus) => CursorRecoveryEngine.OnApplicationFocus(hasFocus);
}

/// <summary>
/// Fixes the Windows + Unity 2019.4 bug where unplugging/replugging a USB mouse, waking a wireless mouse,
/// or resetting a mouse hub causes Windows to re-show the OS arrow cursor pinned to the center of the screen
/// even while GTFO has Cursor.lockState == Locked and Cursor.visible == false.
/// </summary>
internal static class CursorRecoveryEngine
{
    private enum RecoveryPhase
    {
        Idle,
        PendingUnlockInLateUpdate,
        PendingRelockInLateUpdate,
        VerifyWin32,
    }

    private const uint CURSOR_SHOWING = 0x00000001;
    private const uint RIM_TYPEMOUSE = 0;
    private const uint WM_SETCURSOR = 0x0020;
    private const uint WM_MOUSEMOVE = 0x0200;
    private const uint HTCLIENT = 1;

    private const float PollIntervalSeconds = 0.25f;
    private const float DeviceWindowSeconds = 6.0f;
    private const float RecoveryCooldownSeconds = 1.0f;
    private const int CenterRadiusPixels = 48;
    private const int StationaryPixels = 4;

    private static RecoveryPhase _phase = RecoveryPhase.Idle;
    private static int _verifyWaitFrames;
    private static eFocusState _triggerFocusState;
    private static string _triggerReason = "";

    private static float _nextPollTime;
    private static float _deviceWindowUntil;
    private static float _focusGraceUntil;
    private static float _nextRecoveryAllowedTime;

    private static bool _hasMouseSignature;
    private static ulong _lastMouseSignature;
    private static int _lastMouseCount;
    private static RAWINPUTDEVICELIST[] _rawDeviceBuffer = Array.Empty<RAWINPUTDEVICELIST>();

    private static bool _hadStuckSample;
    private static POINT _lastCursorPos;
    private static bool _hasLastCameraForward;
    private static Vector3 _lastCameraForward;
    private static bool _mouseAxisUnavailable;
    private static bool _sawAimMovementSincePoll;

    private static IntPtr _gameHwnd = IntPtr.Zero;
    private static readonly uint OwnPid = GetCurrentProcessId();

    internal static void OnUpdate()
    {
        if (!Plugin.Enabled.Value)
        {
            _phase = RecoveryPhase.Idle;
            return;
        }

        if (_phase != RecoveryPhase.Idle) return;

        // Track in-game mouse axis movement only while a visible centered cursor is already under observation.
        if (_hadStuckSample && !_mouseAxisUnavailable)
        {
            try
            {
                if (Mathf.Abs(Input.GetAxisRaw("Mouse X")) > 0.001f || Mathf.Abs(Input.GetAxisRaw("Mouse Y")) > 0.001f)
                    _sawAimMovementSincePoll = true;
            }
            catch
            {
                _mouseAxisUnavailable = true;
            }
        }

        // Manual rescue hotkey (works immediately whenever GTFO wants the cursor locked & hidden).
        var hotkey = Plugin.ManualFixHotkey.Value;
        if (hotkey != KeyCode.None && Input.GetKeyDown(hotkey))
        {
            if (IsGameWantingHiddenCursor())
                BeginRecovery("manual hotkey");
            return;
        }

        float now = Time.unscaledTime;
        if (now < _nextPollTime) return;
        _nextPollTime = now + PollIntervalSeconds;

        bool aimMoved = _sawAimMovementSincePoll;
        _sawAimMovementSincePoll = false;

        // 1. Read-only check for USB/wireless/hub mouse connect/disconnect events.
        bool deviceJustChanged = false;
        if (Plugin.AutoFixOnDeviceChange.Value && PollMouseDevicesChanged(out int mouseCount))
        {
            deviceJustChanged = true;
            _deviceWindowUntil = now + DeviceWindowSeconds;
            if (Plugin.LogFixes.Value)
                Plugin.Logger.LogInfo($"Mouse device change detected (active mouse devices: {mouseCount}); watching OS cursor state.");
        }

        // Only act while GTFO is foreground, focused, and explicitly requesting a locked + hidden cursor.
        if (!IsGameWantingHiddenCursor())
        {
            ResetStuckSample();
            return;
        }

        if (now < _nextRecoveryAllowedTime) return;

        // 2. Ask Windows whether an actual visible OS cursor is currently drawn on screen.
        if (!TryGetVisibleOsCursor(out POINT cursorPos))
        {
            ResetStuckSample();
            return;
        }

        // Case A: Mouse device disconnected/reconnected recently (or window just regained focus) and OS cursor is visible.
        if (now <= _deviceWindowUntil)
        {
            BeginRecovery(deviceJustChanged ? "mouse device reconnected" : "post-reconnect OS cursor visible");
            return;
        }

        if (now <= _focusGraceUntil && IsNearWindowCenter(cursorPos))
        {
            BeginRecovery("window focus regained with centered OS cursor");
            return;
        }

        // Case B: General stuck-center OS cursor guard (e.g. mouse hub glitch or overlay leak).
        // Requires the OS cursor to stay pinned near the center of the game window while the player is aiming in-game
        // (verified by camera rotation or mouse axis delta), so it will never interfere with Steam/Discord overlays.
        if (!Plugin.AutoFixStuckCenterCursor.Value)
        {
            ResetStuckSample();
            return;
        }

        if (IsNearWindowCenter(cursorPos))
        {
            bool cameraTurned = PollCameraTurned();
            bool stationary = _hadStuckSample
                              && Math.Abs(cursorPos.X - _lastCursorPos.X) <= StationaryPixels
                              && Math.Abs(cursorPos.Y - _lastCursorPos.Y) <= StationaryPixels;
            _lastCursorPos = cursorPos;
            _hadStuckSample = true;

            if (stationary && (aimMoved || cameraTurned))
                BeginRecovery("OS cursor stuck at screen center while aiming");
        }
        else
        {
            ResetStuckSample();
        }
    }

    internal static void OnLateUpdate()
    {
        if (!Plugin.Enabled.Value || _phase == RecoveryPhase.Idle) return;

        if (_phase == RecoveryPhase.PendingUnlockInLateUpdate)
        {
            if (!IsGameWantingHiddenCursor() || FocusStateManager.CurrentState != _triggerFocusState)
            {
                _phase = RecoveryPhase.Idle;
                return;
            }

            // Stage 1 (Frame N LateUpdate): Run after game Update() so Unity's end-of-frame cursor sync sees None + visible.
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _phase = RecoveryPhase.PendingRelockInLateUpdate;
            return;
        }

        if (_phase == RecoveryPhase.PendingRelockInLateUpdate)
        {
            // Abort if focus was lost or the game transitioned to a menu state during the 1-frame bounce.
            if (!Application.isFocused || FocusStateManager.CurrentState != _triggerFocusState)
            {
                _phase = RecoveryPhase.Idle;
                return;
            }

            // Stage 1 (Frame N+1 LateUpdate): Re-apply Locked + hidden so Unity flushes its internal cache to Win32.
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _verifyWaitFrames = 2;
            _phase = RecoveryPhase.VerifyWin32;
            return;
        }

        if (_phase == RecoveryPhase.VerifyWin32)
        {
            if (--_verifyWaitFrames > 0) return;

            _phase = RecoveryPhase.Idle;
            _nextRecoveryAllowedTime = Time.unscaledTime + RecoveryCooldownSeconds;

            if (!IsGameWantingHiddenCursor()) return;

            if (!TryGetVisibleOsCursor(out _))
            {
                if (Plugin.LogFixes.Value)
                    Plugin.Logger.LogInfo($"Cleared stuck OS cursor via Unity cursor resync ({_triggerReason}).");
                return;
            }

            // Stage 2: Windows ShowCursor display count drifted >= 0 or WM_SETCURSOR left an active cursor handle.
            // Normalize the thread's ShowCursor counter to EXACTLY -1 (never lower, so menus always show on first ShowCursor(true)),
            // clear the active HCURSOR, and nudge WM_SETCURSOR so win32k hides the hardware cursor sprite immediately.
            int finalCount = NormalizeShowCursorToMinusOne();
            SetCursor(IntPtr.Zero);
            IntPtr hwnd = ResolveGameWindow();
            if (hwnd != IntPtr.Zero)
                PostMessageW(hwnd, WM_SETCURSOR, hwnd, (IntPtr)((WM_MOUSEMOVE << 16) | HTCLIENT));

            if (Plugin.LogFixes.Value)
                Plugin.Logger.LogInfo($"Cleared stuck OS cursor via Win32 resync (ShowCursor={finalCount}; {_triggerReason}).");
        }
    }

    internal static void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus)
        {
            _focusGraceUntil = Time.unscaledTime + 1.5f;
            ResetStuckSample();
        }
    }

    private static void ResetStuckSample()
    {
        _hadStuckSample = false;
        _hasLastCameraForward = false;
        _sawAimMovementSincePoll = false;
    }

    private static bool PollCameraTurned()
    {
        var cam = Camera.main;
        if (cam == null || cam.WasCollected)
        {
            _hasLastCameraForward = false;
            return false;
        }

        Vector3 forward = cam.transform.forward;
        if (!_hasLastCameraForward)
        {
            _hasLastCameraForward = true;
            _lastCameraForward = forward;
            return false;
        }

        bool turned = Vector3.Dot(forward, _lastCameraForward) < 0.99999f;
        _lastCameraForward = forward;
        return turned;
    }

    private static void BeginRecovery(string reason)
    {
        _triggerReason = reason;
        _triggerFocusState = FocusStateManager.CurrentState;
        ResetStuckSample();
        _phase = RecoveryPhase.PendingUnlockInLateUpdate;
    }

    private static bool IsGameWantingHiddenCursor()
    {
        if (!Application.isFocused) return false;
        if (Cursor.visible || Cursor.lockState != CursorLockMode.Locked) return false;
        IntPtr hwnd = ResolveGameWindow();
        if (hwnd == IntPtr.Zero) return false;
        return GetForegroundWindow() == hwnd;
    }

    private static IntPtr ResolveGameWindow()
    {
        if (_gameHwnd != IntPtr.Zero && IsWindow(_gameHwnd))
            return _gameHwnd;

        IntPtr fg = GetForegroundWindow();
        if (fg != IntPtr.Zero)
        {
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid == OwnPid)
            {
                _gameHwnd = fg;
                return _gameHwnd;
            }
        }

        IntPtr active = GetActiveWindow();
        if (active != IntPtr.Zero)
        {
            GetWindowThreadProcessId(active, out uint pid);
            if (pid == OwnPid)
            {
                _gameHwnd = active;
                return _gameHwnd;
            }
        }

        return IntPtr.Zero;
    }

    private static bool IsNearWindowCenter(POINT screenPos)
    {
        IntPtr hwnd = ResolveGameWindow();
        if (hwnd == IntPtr.Zero || !GetClientRect(hwnd, out RECT rect)) return false;
        var center = new POINT
        {
            X = (rect.Left + rect.Right) / 2,
            Y = (rect.Top + rect.Bottom) / 2,
        };
        if (!ClientToScreen(hwnd, ref center)) return false;
        return Math.Abs(screenPos.X - center.X) <= CenterRadiusPixels
               && Math.Abs(screenPos.Y - center.Y) <= CenterRadiusPixels;
    }

    private static bool TryGetVisibleOsCursor(out POINT pos)
    {
        var info = new CURSORINFO { cbSize = (uint)Marshal.SizeOf<CURSORINFO>() };
        if (GetCursorInfo(ref info) && (info.flags & CURSOR_SHOWING) != 0 && info.hCursor != IntPtr.Zero)
        {
            pos = info.ptScreenPos;
            return true;
        }
        pos = default;
        return false;
    }

    /// <summary>
    /// Adjusts the calling thread's Win32 ShowCursor display counter so it lands at EXACTLY -1:
    /// hidden right now, and immediately visible again on the next single ShowCursor(true) call when a menu opens.
    /// </summary>
    private static int NormalizeShowCursorToMinusOne()
    {
        int count = ShowCursor(false);
        if (count < -1)
        {
            // Counter was already <= -1; undo our probe decrement.
            count = ShowCursor(true);
        }
        else
        {
            int safety = 0;
            while (count >= 0 && ++safety < 16)
                count = ShowCursor(false);
        }
        return count;
    }

    /// <summary>
    /// Read-only query of connected HID mouse handles via GetRawInputDeviceList.
    /// Never registers raw input sinks or subclasses Unity's WndProc, so it cannot steal input or conflict with overlays.
    /// </summary>
    private static bool PollMouseDevicesChanged(out int mouseCount)
    {
        mouseCount = _lastMouseCount;
        uint structSize = (uint)Marshal.SizeOf<RAWINPUTDEVICELIST>();
        uint numDevices = 0;
        if (GetRawInputDeviceList(null, ref numDevices, structSize) != 0 || numDevices == 0)
            return false;

        if (_rawDeviceBuffer.Length < numDevices)
            _rawDeviceBuffer = new RAWINPUTDEVICELIST[Math.Max((int)numDevices, 16)];

        uint capacity = (uint)_rawDeviceBuffer.Length;
        uint retrieved = GetRawInputDeviceList(_rawDeviceBuffer, ref capacity, structSize);
        if (retrieved == uint.MaxValue) return false;

        // Order-independent XOR/sum signature of all active RIM_TYPEMOUSE device handles.
        int count = 0;
        ulong xorHash = 0;
        ulong sumHash = 0;
        for (int i = 0; i < retrieved; i++)
        {
            if (_rawDeviceBuffer[i].dwType != RIM_TYPEMOUSE) continue;
            count++;
            ulong h = (ulong)_rawDeviceBuffer[i].hDevice.ToInt64();
            ulong mixed = (h ^ (h >> 30)) * 0xbf58476d1ce4e5b9UL;
            xorHash ^= mixed;
            sumHash += mixed;
        }

        ulong signature = xorHash ^ (sumHash * 0x94d049bb133111ebUL) ^ (ulong)count;
        mouseCount = count;

        if (!_hasMouseSignature)
        {
            _hasMouseSignature = true;
            _lastMouseSignature = signature;
            _lastMouseCount = count;
            return false;
        }

        if (signature != _lastMouseSignature || count != _lastMouseCount)
        {
            _lastMouseSignature = signature;
            _lastMouseCount = count;
            return true;
        }

        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CURSORINFO
    {
        public uint cbSize;
        public uint flags;
        public IntPtr hCursor;
        public POINT ptScreenPos;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICELIST
    {
        public IntPtr hDevice;
        public uint dwType;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorInfo(ref CURSORINFO pci);

    [DllImport("user32.dll")]
    private static extern int ShowCursor([MarshalAs(UnmanagedType.Bool)] bool bShow);

    [DllImport("user32.dll")]
    private static extern IntPtr SetCursor(IntPtr hCursor);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceList([Out] RAWINPUTDEVICELIST[]? pRawInputDeviceList, ref uint puiNumDevices, uint cbSize);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentProcessId();
}
