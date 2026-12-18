using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace KeySwitcher;

internal static class AppInfo
{
    public static Version Version { get; } = Normalize(Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0));
    public static string VersionText => Version.ToString(3);
    public static string RepoUrl => $"https://github.com/{Settings.DefaultUpdateRepo}";
    public static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
}

internal static class Log
{
    static string FilePath => Path.Combine(Settings.Folder, "log.txt");

    public static void Info(string message) => Write("INFO ", message);
    public static void Error(Exception? ex, string context) => Write("ERROR", $"{context}: {ex}");

    static void Write(string level, string message)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            var fi = new FileInfo(FilePath);
            if (fi.Exists && fi.Length > 512 * 1024) fi.Delete(); // keep it small
            File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}");
        }
        catch { /* logging must never crash the app */ }
    }
}

/// <summary>Start-with-Windows via HKCU\Software\Microsoft\Windows\CurrentVersion\Run (no admin needed).</summary>
internal static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "KeySwitcher";

    public static void Apply(bool enable)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
        if (enable)
        {
            // Re-written whenever the exe path changes (e.g. the app was moved).
            string value = $"\"{Environment.ProcessPath}\"";
            if (!string.Equals(key.GetValue(ValueName) as string, value, StringComparison.OrdinalIgnoreCase))
                key.SetValue(ValueName, value);
        }
        else if (key.GetValue(ValueName) != null)
        {
            key.DeleteValue(ValueName, false);
        }
    }
}

internal static class IconFactory
{
    /// <summary>Draws a rounded badge with a short text (language code) as a tray icon.</summary>
    public static Icon Create(string text, bool enabled)
    {
        int sz = Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var bg = new SolidBrush(enabled ? Color.FromArgb(0, 103, 192) : Color.FromArgb(118, 118, 118));
            using var path = Overlay.RoundedRect(new RectangleF(0, 0, sz - 0.5f, sz - 0.5f), sz * 0.2f);
            g.FillPath(bg, path);

            float px = text.Length <= 2 ? sz * 0.56f : sz * 0.40f;
            using var font = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(text, font, Brushes.White, new RectangleF(0, sz * 0.03f, sz, sz), sf);
        }

        IntPtr h = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(h);
            return (Icon)tmp.Clone();
        }
        finally
        {
            Native.DestroyIcon(h);
        }
    }
}

/// <summary>Manual update check against the latest GitHub release of Settings.UpdateRepo.</summary>
internal static class Updater
{
    const string Title = "Key Switcher – Updates";
    static bool _busy;

    /// <param name="exitApp">Called after the new version has been started, so this copy can close.</param>
    public static async Task CheckAsync(string repo, Action exitApp)
    {
        if (_busy) return;
        repo = (repo ?? "").Trim();
        if (!Regex.IsMatch(repo, @"^[\w.-]+/[\w.-]+$"))
        {
            MessageBox.Show(
                "No update source is configured yet.\n\n" +
                "Set \"UpdateRepo\" in settings.json to a GitHub repository, e.g. \"yourname/KeySwitcher\".\n" +
                "Publish releases there with tags like v1.0.1.",
                Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _busy = true;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"KeySwitcher/{AppInfo.VersionText}");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

            using var resp = await http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest");
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                MessageBox.Show($"No published release found for {repo}.", Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            resp.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            string page = root.TryGetProperty("html_url", out var u) ? u.GetString() ?? "" : "";
            string notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            if (notes.Length > 600) notes = notes[..600] + "…";

            if (!TryParseVersion(tag, out var latest))
            {
                MessageBox.Show($"Couldn't read a version from release tag \"{tag}\".", Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (latest <= AppInfo.Version)
            {
                MessageBox.Show($"You're up to date (v{AppInfo.VersionText}).", Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string header = $"A new version is available: v{latest.ToString(3)}  (you have v{AppInfo.VersionText})\n\n" +
                            (notes.Length > 0 ? notes + "\n\n" : "");

            var asset = FindExeAsset(root);
            if (asset is null)
            {
                // Release has no exe attached: fall back to the release page.
                if (MessageBox.Show(header + "Open the download page?", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes
                    && page.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                    Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
                return;
            }

            if (MessageBox.Show(header + "Download and install it now? Key Switcher will restart.",
                    Title, MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
                return;

            byte[] exe = await DownloadAsync(http, asset.Value.Url, asset.Value.Digest);
            Install(exe, latest, exitApp);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "update check");
            MessageBox.Show($"Update check failed:\n{ex.Message}", Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _busy = false;
        }
    }

    const string UpdatedArg = "--updated";
    public static bool WasJustUpdated(string[] args) => args.Contains(UpdatedArg, StringComparer.OrdinalIgnoreCase);

    static (string Url, string? Digest)? FindExeAsset(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        (string, string?)? fallback = null;
        foreach (var a in assets.EnumerateArray())
        {
            string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            string url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
            string? digest = a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                !url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) continue;
            if (name.Equals("KeySwitcher.exe", StringComparison.OrdinalIgnoreCase)) return (url, digest);
            fallback ??= (url, digest);
        }
        return fallback;
    }

    static async Task<byte[]> DownloadAsync(HttpClient http, string url, string? digest)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Accept.ParseAdd("application/octet-stream");
        using var dl = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        dl.DefaultRequestHeaders.UserAgent.ParseAdd($"KeySwitcher/{AppInfo.VersionText}");
        using var resp = await dl.SendAsync(req);
        resp.EnsureSuccessStatusCode();
        byte[] bytes = await resp.Content.ReadAsByteArrayAsync();

        if (bytes.Length < 4096 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
            throw new InvalidDataException("The downloaded file is not a valid Windows program.");

        // GitHub publishes a SHA-256 for every release asset; refuse anything that doesn't match.
        if (digest != null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            string actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
            if (!actual.Equals(digest[7..], StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The download is corrupted (checksum mismatch). Nothing was changed.");
        }
        return bytes;
    }

    /// <summary>
    /// Windows lets a running exe be renamed (not overwritten), so: rename current -> .old.exe,
    /// put the new file in its place, start it, exit. The new copy deletes .old.exe on startup.
    /// If the folder isn't writable, the update is saved to Downloads instead.
    /// </summary>
    static void Install(byte[] exe, Version latest, Action exitApp)
    {
        string current = Environment.ProcessPath ?? throw new InvalidOperationException("Unknown exe path.");
        string dir = Path.GetDirectoryName(current)!;
        string name = Path.GetFileNameWithoutExtension(current);
        string newPath = Path.Combine(dir, name + ".new.exe");
        string oldPath = Path.Combine(dir, name + ".old.exe");

        try
        {
            File.WriteAllBytes(newPath, exe);
            if (File.Exists(oldPath)) File.Delete(oldPath);
            File.Move(current, oldPath);
            try
            {
                File.Move(newPath, current);
            }
            catch
            {
                File.Move(oldPath, current); // roll back
                throw;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            Log.Error(ex, "update install");
            TryDelete(newPath);
            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            Directory.CreateDirectory(downloads);
            string saved = Path.Combine(downloads, $"KeySwitcher-v{latest.ToString(3)}.exe");
            File.WriteAllBytes(saved, exe);
            MessageBox.Show(
                $"Key Switcher couldn't replace itself in\n{dir}\n(the folder may need administrator rights).\n\n" +
                $"The new version was saved to:\n{saved}\n\nClose Key Switcher and replace the old exe with it.",
                Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Process.Start("explorer.exe", $"/select,\"{saved}\"");
            return;
        }

        Log.Info($"Updated {AppInfo.VersionText} -> {latest.ToString(3)}; restarting.");
        Process.Start(new ProcessStartInfo(current, UpdatedArg) { UseShellExecute = false, WorkingDirectory = dir });
        exitApp();
    }

    /// <summary>Removes the previous version left behind by an update.</summary>
    public static void CleanupAfterUpdate()
    {
        string? current = Environment.ProcessPath;
        if (current == null) return;
        string dir = Path.GetDirectoryName(current)!;
        string name = Path.GetFileNameWithoutExtension(current);
        // The old process may still be closing; retry for a few seconds in the background.
        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 20; i++)
            {
                if (TryDelete(Path.Combine(dir, name + ".old.exe"))) break;
                await Task.Delay(500);
            }
            TryDelete(Path.Combine(dir, name + ".new.exe"));
        });
    }

    static bool TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); return true; }
        catch { return false; }
    }

    static bool TryParseVersion(string tag, out Version version)
    {
        var s = tag.Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut >= 0) s = s[..cut];
        if (!s.Contains('.')) s += ".0";
        if (Version.TryParse(s, out var v)) { version = AppInfo.Normalize(v); return true; }
        version = new Version(0, 0, 0);
        return false;
    }
}
