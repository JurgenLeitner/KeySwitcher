using System.Text.Json;
using System.Text.Json.Serialization;

namespace KeySwitcher;

public enum TriggerMode { Release, Press }
public enum SwitchMethod { Direct, WinSpace }
public enum OverlayPosition { Center, BottomCenter, Cursor }

public sealed class Settings
{
    /// <summary>Master on/off for the Shift+Shift hotkey.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Register in HKCU\...\Run so the app starts at sign-in.</summary>
    public bool StartWithWindows { get; set; } = true;

    /// <summary>Release: switch when both shifts are let go (safest). Press: switch the moment the 2nd shift goes down.</summary>
    public TriggerMode Trigger { get; set; } = TriggerMode.Release;

    /// <summary>Direct: tell the focused window to change layout (precise, respects Layouts). WinSpace: simulate Win+Space.</summary>
    public SwitchMethod SwitchMethod { get; set; } = SwitchMethod.Direct;

    /// <summary>Layouts to cycle through, e.g. ["en-US", "uk-UA"] or ["en", "uk"]. Empty = all installed layouts.</summary>
    public List<string> Layouts { get; set; } = new();

    public bool ShowOverlay { get; set; } = true;
    public int OverlayDurationMs { get; set; } = 700;
    public OverlayPosition OverlayPosition { get; set; } = OverlayPosition.Center;

    /// <summary>Draw the current language code (EN, UK, ...) as the tray icon.</summary>
    public bool ShowLanguageInTrayIcon { get; set; } = true;

    public const string DefaultUpdateRepo = "JurgenLeitner/KeySwitcher";

    /// <summary>GitHub repository used by "Check for updates", as "owner/repo". Empty = the official repo.</summary>
    public string UpdateRepo { get; set; } = DefaultUpdateRepo;

    // ---------------------------------------------------------------------------------------------

    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Portable mode if a settings.json sits next to the exe, otherwise %APPDATA%\KeySwitcher.</summary>
    public static string Folder { get; } = ResolveFolder();
    public static string FilePath => Path.Combine(Folder, "settings.json");

    static string ResolveFolder()
    {
        var exeDir = AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(exeDir, "settings.json"))) return exeDir;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeySwitcher");
    }

    /// <summary>
    /// Returns null when the file can't be used right now. error is set for problems the user must fix
    /// (bad JSON); it stays null for transient ones (file locked while an editor saves it).
    /// </summary>
    public static Settings? TryLoad(out string? error, out bool created)
    {
        error = null;
        created = false;
        try
        {
            Directory.CreateDirectory(Folder);
            if (!File.Exists(FilePath))
            {
                var defaults = new Settings();
                defaults.Save();
                created = true;
                return defaults;
            }
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Options) ?? new Settings();
            s.Normalize();
            return s;
        }
        catch (JsonException ex)
        {
            error = $"settings.json is invalid and was ignored:\n{ex.Message}";
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "settings load");
            error = ex.Message;
            return null;
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
    }

    void Normalize()
    {
        Layouts ??= new();
        if (string.IsNullOrWhiteSpace(UpdateRepo)) UpdateRepo = DefaultUpdateRepo;
        OverlayDurationMs = Math.Clamp(OverlayDurationMs, 150, 5000);
    }
}
