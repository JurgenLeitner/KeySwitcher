using System.Diagnostics;
using Microsoft.Win32;

namespace KeySwitcher;

internal sealed class TrayApp : ApplicationContext
{
    Settings _s;
    readonly NotifyIcon _tray;
    readonly KeyboardHook _hook = new();
    readonly Overlay _overlay = new();
    readonly System.Windows.Forms.Timer _poll = new() { Interval = 300 };
    readonly System.Windows.Forms.Timer _reloadDebounce = new() { Interval = 400 };
    FileSystemWatcher? _watcher;

    Icon? _icon;
    IntPtr _shownHkl = new(-1);
    bool _shownEnabled, _shownLangInIcon;
    long _pollPausedUntil, _ignoreWatcherUntil;

    ToolStripMenuItem _miEnabled = null!, _miOverlay = null!, _miTrayLang = null!, _miStartup = null!,
                      _miTrigRelease = null!, _miTrigPress = null!, _miDirect = null!, _miWinSpace = null!;

    public TrayApp(bool justUpdated = false)
    {
        _s = Settings.TryLoad(out string? error, out bool firstRun) ?? new Settings();

        _ = _overlay.Handle; // create the window now so BeginInvoke works from the hook

        _tray = new NotifyIcon { Text = "Key Switcher", ContextMenuStrip = BuildMenu(), Visible = true };
        _tray.MouseDoubleClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            _s.Enabled = !_s.Enabled;
            SaveAndApply();
            ShowBalloon("Key Switcher", _s.Enabled ? "Enabled" : "Paused", ToolTipIcon.None);
        };

        _hook.ChordTriggered += () => _overlay.BeginInvoke(new Action(OnChord));
        try { _hook.Install(); }
        catch (Exception ex)
        {
            Log.Error(ex, "hook install");
            ShowBalloon("Key Switcher", "Couldn't install the keyboard hook: " + ex.Message, ToolTipIcon.Error);
        }

        _poll.Tick += (_, _) => RefreshIcon(false);
        _poll.Start();

        _reloadDebounce.Tick += (_, _) => { _reloadDebounce.Stop(); ReloadSettings(); };
        StartWatcher();

        SystemEvents.SessionSwitch += OnSessionSwitch;

        ApplySettings();

        if (error != null)
            ShowBalloon("Key Switcher – settings", error, ToolTipIcon.Warning);
        else if (justUpdated)
            ShowBalloon("Key Switcher updated", $"Now running v{AppInfo.VersionText}.", ToolTipIcon.Info);
        else if (firstRun)
            ShowBalloon("Key Switcher is running",
                "Press Left Shift + Right Shift to switch language.\nRight-click this icon for options.\n" +
                "Free under the MIT License, no warranty (see About).", ToolTipIcon.Info);
    }

    // ---- core -----------------------------------------------------------------------------------

    void OnChord()
    {
        if (!_s.Enabled) return;
        IntPtr fg = Native.GetForegroundWindow();
        IntPtr next;
        try { next = LayoutSwitcher.SwitchNext(_s); }
        catch (Exception ex) { Log.Error(ex, "switch"); return; }

        if (next == IntPtr.Zero) return; // Win+Space mode: Windows shows its own flyout

        _pollPausedUntil = Environment.TickCount64 + 500; // the switch lands asynchronously; avoid icon flicker
        UpdateIcon(next, false);

        if (_s.ShowOverlay)
        {
            var (code, name) = LayoutSwitcher.Describe(next);
            _overlay.ShowLayout(code, name, _s.OverlayPosition, _s.OverlayDurationMs, fg);
        }
    }

    void RefreshIcon(bool force)
    {
        if (!force && Environment.TickCount64 < _pollPausedUntil) return;
        IntPtr hkl = LayoutSwitcher.GetCurrent(out _);
        if (hkl == IntPtr.Zero && !force) return;
        UpdateIcon(hkl, force);
    }

    void UpdateIcon(IntPtr hkl, bool force)
    {
        if (!force && hkl == _shownHkl && _s.Enabled == _shownEnabled && _s.ShowLanguageInTrayIcon == _shownLangInIcon) return;
        _shownHkl = hkl;
        _shownEnabled = _s.Enabled;
        _shownLangInIcon = _s.ShowLanguageInTrayIcon;

        var (code, name) = LayoutSwitcher.Describe(hkl);
        var icon = IconFactory.Create(_s.ShowLanguageInTrayIcon ? code : "KS", _s.Enabled);
        _tray.Icon = icon;
        _icon?.Dispose();
        _icon = icon;

        string tip = $"Key Switcher{(_s.Enabled ? "" : " (paused)")}" + (name.Length > 0 ? $" – {name}" : "");
        _tray.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    // ---- settings -------------------------------------------------------------------------------

    void ApplySettings()
    {
        _hook.Mode = _s.Trigger;
        try { Startup.Apply(_s.StartWithWindows); }
        catch (Exception ex) { Log.Error(ex, "startup registry"); }
        RefreshIcon(true);
    }

    void SaveAndApply()
    {
        _ignoreWatcherUntil = Environment.TickCount64 + 1000;
        try { _s.Save(); }
        catch (Exception ex) { Log.Error(ex, "settings save"); ShowBalloon("Key Switcher", "Couldn't save settings: " + ex.Message, ToolTipIcon.Warning); }
        ApplySettings();
    }

    void ReloadSettings()
    {
        var loaded = Settings.TryLoad(out string? error, out _);
        if (loaded != null) { _s = loaded; ApplySettings(); }
        else if (error != null) ShowBalloon("Key Switcher – settings", error, ToolTipIcon.Warning);
    }

    void StartWatcher()
    {
        try
        {
            _watcher = new FileSystemWatcher(Settings.Folder, "settings.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                SynchronizingObject = _overlay,
            };
            FileSystemEventHandler onChange = (_, _) =>
            {
                if (Environment.TickCount64 < _ignoreWatcherUntil) return; // our own save
                _reloadDebounce.Stop();
                _reloadDebounce.Start();
            };
            _watcher.Changed += onChange;
            _watcher.Created += onChange;
            _watcher.Renamed += (s, e) => onChange(s, e);
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) { Log.Error(ex, "settings watcher"); }
    }

    void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        // Windows can silently drop low-level hooks (sleep, lock screen). Re-install after unlock.
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
        {
            _overlay.BeginInvoke(new Action(() =>
            {
                try { _hook.Install(); } catch (Exception ex) { Log.Error(ex, "hook reinstall"); }
            }));
        }
    }

    // ---- menu -----------------------------------------------------------------------------------

    ContextMenuStrip BuildMenu()
    {
        ToolStripMenuItem Item(string text, Action onClick) => new(text, null, (_, _) => { onClick(); SaveAndApply(); });

        var menu = new ContextMenuStrip();
        var header = new ToolStripMenuItem($"Key Switcher  v{AppInfo.VersionText}", null, (_, _) => ShowAbout())
        {
            Font = new Font(menu.Font, FontStyle.Bold),
        };

        _miEnabled = Item("Enabled  (Left Shift + Right Shift)", () => _s.Enabled = !_s.Enabled);
        _miOverlay = Item("Show language popup", () => _s.ShowOverlay = !_s.ShowOverlay);
        _miTrayLang = Item("Show language in tray icon", () => _s.ShowLanguageInTrayIcon = !_s.ShowLanguageInTrayIcon);

        var trigger = new ToolStripMenuItem("Switch when…");
        _miTrigRelease = Item("Both shifts are released (recommended)", () => _s.Trigger = TriggerMode.Release);
        _miTrigPress = Item("Second shift is pressed (faster)", () => _s.Trigger = TriggerMode.Press);
        trigger.DropDownItems.AddRange(new ToolStripItem[] { _miTrigRelease, _miTrigPress });

        var method = new ToolStripMenuItem("Switch method");
        _miDirect = Item("Direct (recommended, honours \"Layouts\")", () => _s.SwitchMethod = SwitchMethod.Direct);
        _miWinSpace = Item("Simulate Win+Space (compatibility)", () => _s.SwitchMethod = SwitchMethod.WinSpace);
        method.DropDownItems.AddRange(new ToolStripItem[] { _miDirect, _miWinSpace });

        _miStartup = Item("Start with Windows", () => _s.StartWithWindows = !_s.StartWithWindows);

        var openFolder = new ToolStripMenuItem("Open settings folder", null, (_, _) =>
            Process.Start(new ProcessStartInfo(Settings.Folder) { UseShellExecute = true }));
        var editSettings = new ToolStripMenuItem("Edit settings.json", null, (_, _) =>
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{Settings.FilePath}\"") { UseShellExecute = true }));
        var updates = new ToolStripMenuItem("Check for updates…", null, async (_, _) => await Updater.CheckAsync(_s.UpdateRepo, ExitThread));
        var about = new ToolStripMenuItem("About && license…", null, (_, _) => ShowAbout());
        var exit = new ToolStripMenuItem("Exit", null, (_, _) => ExitThread());

        menu.Items.AddRange(new ToolStripItem[]
        {
            header, new ToolStripSeparator(),
            _miEnabled, _miOverlay, _miTrayLang, trigger, method, _miStartup,
            new ToolStripSeparator(),
            openFolder, editSettings, updates, about,
            new ToolStripSeparator(),
            exit,
        });

        menu.Opening += (_, _) =>
        {
            _miEnabled.Checked = _s.Enabled;
            _miOverlay.Checked = _s.ShowOverlay;
            _miTrayLang.Checked = _s.ShowLanguageInTrayIcon;
            _miStartup.Checked = _s.StartWithWindows;
            _miTrigRelease.Checked = _s.Trigger == TriggerMode.Release;
            _miTrigPress.Checked = _s.Trigger == TriggerMode.Press;
            _miDirect.Checked = _s.SwitchMethod == SwitchMethod.Direct;
            _miWinSpace.Checked = _s.SwitchMethod == SwitchMethod.WinSpace;
        };
        return menu;
    }

    AboutForm? _about;

    void ShowAbout()
    {
        if (_about is { IsDisposed: false }) { _about.Activate(); return; }
        _about = new AboutForm();
        _about.FormClosed += (_, _) => _about = null;
        _about.Show();
        _about.Activate();
    }

    void ShowBalloon(string title, string text, ToolTipIcon icon) => _tray.ShowBalloonTip(3000, title, text, icon);

    protected override void ExitThreadCore()
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _hook.Dispose();
        _poll.Dispose();
        _reloadDebounce.Dispose();
        _watcher?.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _icon?.Dispose();
        _overlay.Dispose();
        base.ExitThreadCore();
    }
}
