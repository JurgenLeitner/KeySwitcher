# Key Switcher

A tiny Windows tray app (~200 KB). Press **Left Shift + Right Shift** to switch the keyboard language.

**Download:** get `KeySwitcher.exe` from [Releases](https://github.com/JurgenLeitner/KeySwitcher/releases) and run it. You need the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

## Features
- **Shift + Shift hotkey.** It only counts when you press nothing else while holding Shift, so typing capitals never switches the language. It never blocks or changes your keystrokes.
- **Tray icon shows the current language** (EN, UK, …). It turns grey when paused. Double-click the icon to pause or resume.
- **Small popup** with the new language. The popup never takes focus and clicks pass through it.
- **Starts with Windows** through `HKCU\...\Run`, with no admin rights needed. If you move the exe, the path is updated the next time the app starts.
- **Settings folder** at `%APPDATA%\KeySwitcher` holds `settings.json` and `log.txt`. Changes to the file take effect as soon as you save it.
  For a portable copy, put a `settings.json` next to the exe and the app uses that folder instead.
- **Manual update check** (tray menu → *Check for updates…*). It compares the app version with the latest GitHub release.
- Only one copy runs at a time. After sleep or unlocking the PC, the app reinstalls its keyboard hook.

## settings.json
| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | Turns the hotkey on or off |
| `StartWithWindows` | `true` | Start the app when you sign in |
| `Trigger` | `"Release"` | `Release` switches when both Shifts are let go (safest). `Press` switches as soon as the second Shift goes down |
| `SwitchMethod` | `"Direct"` | `Direct` asks the active window to change layout. `WinSpace` simulates Win+Space |
| `Layouts` | `[]` | Languages to cycle through, e.g. `["en-US","uk-UA"]` or `["en","uk"]`. Empty means all installed layouts |
| `ShowOverlay` | `true` | Show the popup when the language changes |
| `OverlayDurationMs` | `700` | How long the popup stays on screen |
| `OverlayPosition` | `"Center"` | `Center`, `BottomCenter` or `Cursor` |
| `ShowLanguageInTrayIcon` | `true` | Show the language code as the tray icon |
| `UpdateRepo` | `"JurgenLeitner/KeySwitcher"` | GitHub `owner/repo` used by the update check. Leave it empty to use this repo |

## Build
```powershell
.\build.ps1                  # -> publish\KeySwitcher.exe, needs the .NET 10 Desktop Runtime
.\build.ps1 -SelfContained   # bundles the runtime, ~70 MB, runs on any PC
```

## Releasing an update
1. Raise `<Version>` in `KeySwitcher.csproj`, for example to `1.0.1`, and run `.\build.ps1`.
2. On GitHub, create a release tagged `v1.0.1` and attach `KeySwitcher.exe`.
3. Users who choose *Check for updates…* are offered that release page.

## Known limits
- **Apps running as administrator:** Windows blocks a normal app from sending keys or messages to them. To switch inside them too, run Key Switcher as administrator.
- **Windows Settings → Apps → Startup** can turn off the autostart entry. If the app stops starting with Windows, check that it is still on there.

## License
MIT. See [LICENSE](LICENSE). The software is provided "as is", without warranty of any kind, and the authors accept no liability for its use.
The full license text is built into the app: right-click the tray icon → **About & license…**.
