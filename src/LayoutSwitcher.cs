using System.Globalization;
using System.Runtime.InteropServices;
using static KeySwitcher.Native;

namespace KeySwitcher;

internal static class LayoutSwitcher
{
    static readonly IntPtr InjectMarker = new(0x4B53); // "KS"

    public static IntPtr[] GetInstalledLayouts()
    {
        int n = GetKeyboardLayoutList(0, null);
        var list = new IntPtr[n];
        GetKeyboardLayoutList(n, list);
        return list;
    }

    /// <summary>Layout of the foreground app; target = the focused control inside it (or the window itself).</summary>
    public static IntPtr GetCurrent(out IntPtr target)
    {
        IntPtr fg = GetForegroundWindow();
        uint tid = GetWindowThreadProcessId(fg, out _);
        target = fg;
        var gti = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (tid != 0 && GetGUIThreadInfo(tid, ref gti) && gti.hwndFocus != IntPtr.Zero)
            target = gti.hwndFocus;
        return GetKeyboardLayout(tid);
    }

    /// <summary>Switches to the next layout. Returns the new layout, or IntPtr.Zero if it isn't known (Win+Space mode).</summary>
    public static IntPtr SwitchNext(Settings s)
    {
        if (s.SwitchMethod == SwitchMethod.WinSpace)
        {
            SendWinSpace();
            return IntPtr.Zero;
        }

        IntPtr current = GetCurrent(out IntPtr target);
        IntPtr[] all = GetInstalledLayouts();
        IntPtr[] cycle = Filter(all, s.Layouts);
        if (cycle.Length == 0) cycle = all;
        if (cycle.Length == 0 || target == IntPtr.Zero) return IntPtr.Zero;

        int i = Array.IndexOf(cycle, current);           // -1 if current isn't in the list -> go to first
        IntPtr next = cycle[(i + 1) % cycle.Length];
        if (next == current) return current;

        if (!PostMessage(target, WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, next))
        {
            // Usually UIPI: the foreground app runs as administrator and we don't.
            Log.Info($"PostMessage failed (error {Marshal.GetLastWin32Error()}). Is the active app elevated?");
            return IntPtr.Zero;
        }
        return next;
    }

    static IntPtr[] Filter(IntPtr[] layouts, List<string> wanted)
    {
        if (wanted.Count == 0) return layouts;
        return layouts.Where(h =>
        {
            int langId = LangId(h);
            string name = "", two = "";
            try { var c = CultureInfo.GetCultureInfo(langId); name = c.Name; two = c.TwoLetterISOLanguageName; } catch { }
            return wanted.Any(w =>
                w.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                w.Equals(two, StringComparison.OrdinalIgnoreCase) ||
                w.Equals(langId.ToString("X4"), StringComparison.OrdinalIgnoreCase));
        }).ToArray();
    }

    static int LangId(IntPtr hkl) => (int)(hkl.ToInt64() & 0xFFFF);

    /// <summary>("EN", "English (United States)") for a layout handle.</summary>
    public static (string Code, string Name) Describe(IntPtr hkl)
    {
        if (hkl == IntPtr.Zero) return ("?", "");
        int langId = LangId(hkl);
        try
        {
            var c = CultureInfo.GetCultureInfo(langId);
            return (c.TwoLetterISOLanguageName.ToUpperInvariant(), c.NativeName);
        }
        catch
        {
            return (langId.ToString("X4"), "");
        }
    }

    static void SendWinSpace()
    {
        INPUT Key(int vk, bool up) => new()
        {
            type = INPUT_KEYBOARD,
            U = new InputUnion
            {
                ki = new KEYBDINPUT
                {
                    wVk = (ushort)vk,
                    dwFlags = (up ? KEYEVENTF_KEYUP : 0) | (vk == VK_LWIN ? KEYEVENTF_EXTENDEDKEY : 0),
                    dwExtraInfo = InjectMarker,
                },
            },
        };
        var inputs = new[] { Key(VK_LWIN, false), Key(VK_SPACE, false), Key(VK_SPACE, true), Key(VK_LWIN, true) };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }
}
