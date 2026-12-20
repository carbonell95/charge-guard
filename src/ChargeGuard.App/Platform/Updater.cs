using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace ChargeGuard.App.Platform;

/// <summary>
/// Self-update from GitHub Releases. The release must contain ChargeGuard.exe and
/// ChargeGuard.exe.sha256; the download is rejected if the hash does not match.
/// A running .exe cannot be overwritten on Windows but it can be renamed, so the update
/// renames the current file to ChargeGuard.old.exe, writes the new one, and restarts.
/// </summary>
internal static class Updater
{
    public const string Repo = "carbonell95/charge-guard";
    private const string ExeAsset = "ChargeGuard.exe";
    private const string HashAsset = "ChargeGuard.exe.sha256";

    public sealed record Release(Version Version, string Tag, string Notes, string ExeUrl, string HashUrl, string PageUrl);

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ChargeGuard", CurrentVersion.ToString()));
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return c;
    }

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    /// <summary>Returns the latest release if it is newer than this build, else null.</summary>
    public static async Task<Release?> CheckAsync()
    {
        using var resp = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
        if (!resp.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        string tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version)) return null;
        string? exe = null, hash = null;
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            string name = a.GetProperty("name").GetString() ?? "";
            string url = a.GetProperty("browser_download_url").GetString() ?? "";
            if (name.Equals(ExeAsset, StringComparison.OrdinalIgnoreCase)) exe = url;
            if (name.Equals(HashAsset, StringComparison.OrdinalIgnoreCase)) hash = url;
        }
        if (exe is null || hash is null || version <= CurrentVersion) return null;
        string notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        string page = root.GetProperty("html_url").GetString() ?? "";
        return new Release(version, tag, notes, exe, hash, page);
    }

    /// <summary>Downloads, verifies and swaps the executable, then restarts. Throws on any failure.</summary>
    public static async Task InstallAsync(Release r)
    {
        string current = Environment.ProcessPath ?? throw new InvalidOperationException("Unknown exe path");
        string dir = Path.GetDirectoryName(current)!;
        string incoming = Path.Combine(dir, "ChargeGuard.new.exe");
        string old = Path.Combine(dir, "ChargeGuard.old.exe");

        string expected = (await Http.GetStringAsync(r.HashUrl)).Trim().Split(' ', '\t', '\n')[0].ToLowerInvariant();
        await using (var src = await Http.GetStreamAsync(r.ExeUrl))
        await using (var dst = File.Create(incoming))
            await src.CopyToAsync(dst);

        string actual;
        await using (var f = File.OpenRead(incoming))
            actual = Convert.ToHexString(await SHA256.HashDataAsync(f)).ToLowerInvariant();
        if (actual != expected)
        {
            File.Delete(incoming);
            throw new InvalidDataException("Downloaded file is corrupted (SHA-256 mismatch). Update cancelled.");
        }

        if (File.Exists(old)) File.Delete(old);
        File.Move(current, old);
        File.Move(incoming, current);
        Log.Write($"updated to {r.Tag}");

        var psi = new ProcessStartInfo(current) { UseShellExecute = true, Arguments = "--after-update" };
        if (Admin.IsElevated) psi.Verb = "runas";
        Process.Start(psi);
    }

    /// <summary>Removes the previous version left behind by an update.</summary>
    public static void CleanupOld()
    {
        try
        {
            string old = Path.Combine(AppContext.BaseDirectory, "ChargeGuard.old.exe");
            for (int i = 0; i < 10 && File.Exists(old); i++)
            {
                try { File.Delete(old); } catch (IOException) { Thread.Sleep(500); }
            }
        }
        catch { }
    }
}
