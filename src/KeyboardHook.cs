using System.ComponentModel;
using System.Runtime.InteropServices;
using static KeySwitcher.Native;

namespace KeySwitcher;

/// <summary>
/// Global low-level keyboard hook that detects the Left Shift + Right Shift chord.
/// The chord only counts if no other key was pressed while a shift was held,
/// so Shift+letter typing never triggers a switch. Key events are never swallowed.
/// </summary>
internal sealed class KeyboardHook : IDisposable
{
    readonly LowLevelKeyboardProc _proc; // kept as a field so the GC can't collect the delegate
    IntPtr _hook;
    bool _left, _right, _armed, _spoiled, _fired;

    public TriggerMode Mode { get; set; } = TriggerMode.Release;
    public event Action? ChordTriggered;

    public KeyboardHook() => _proc = Callback;

    public void Install()
    {
        Uninstall();
        Reset();
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public void Uninstall()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    public void Reset() => _left = _right = _armed = _spoiled = _fired = false;

    IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            try
            {
                var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                if ((k.flags & LLKHF_INJECTED) == 0) // ignore synthetic input (incl. our own Win+Space)
                    Process((int)k.vkCode, (int)wParam);
            }
            catch (Exception ex) { Log.Error(ex, "hook"); }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    void Process(int vk, int msg)
    {
        bool down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
        bool up = msg is WM_KEYUP or WM_SYSKEYUP;
        bool isShift = vk is VK_LSHIFT or VK_RSHIFT;

        if (down)
        {
            if (!isShift)
            {
                if (_left || _right) _spoiled = true; // Shift + other key = normal typing, not our chord
                return;
            }

            // Re-sync the other shift from the real key state, in case a key-up was missed
            // (e.g. it was released on the lock screen or inside an elevated window).
            if (vk == VK_LSHIFT) _right = IsPhysicallyDown(VK_RSHIFT);
            else _left = IsPhysicallyDown(VK_LSHIFT);

            if (!_left && !_right) _armed = _spoiled = _fired = false; // a fresh chord starts

            if (vk == VK_LSHIFT) _left = true; else _right = true;

            if (_left && _right && !_armed)
            {
                _armed = true;
                if (Mode == TriggerMode.Press && !_spoiled)
                {
                    _fired = true;
                    ChordTriggered?.Invoke();
                }
            }
        }
        else if (up && isShift)
        {
            if (vk == VK_LSHIFT) _left = false; else _right = false;
            if (!_left && !_right)
            {
                if (_armed && !_spoiled && !_fired && Mode == TriggerMode.Release)
                    ChordTriggered?.Invoke();
                _armed = false;
            }
        }
    }

    static bool IsPhysicallyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public void Dispose() => Uninstall();
}
