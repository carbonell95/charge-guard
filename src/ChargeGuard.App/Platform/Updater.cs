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
    private const string SetupAsset = "ChargeGuard-Setup.exe";
    private const string SetupHashAsset = "ChargeGuard-Setup.exe.sha256";

    /// <summary>ExeUrl/HashUrl point at the portable exe or at the installer, depending on how this copy was installed.</summary>
    public sealed record Release(Version Version, string Tag, string Notes, string ExeUrl, string HashUrl, string PageUrl, bool IsSetup);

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
        bool setup = InstallInfo.IsInstalled;
        string wantExe = setup ? SetupAsset : ExeAsset, wantHash = setup ? SetupHashAsset : HashAsset;
        string? exe = null, hash = null;
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            string name = a.GetProperty("name").GetString() ?? "";
            string url = a.GetProperty("browser_download_url").GetString() ?? "";
            if (name.Equals(wantExe, StringComparison.OrdinalIgnoreCase)) exe = url;
            if (name.Equals(wantHash, StringComparison.OrdinalIgnoreCase)) hash = url;
        }
        if (exe is null || hash is null || version <= CurrentVersion) return null;
        string notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        string page = root.GetProperty("html_url").GetString() ?? "";
        return new Release(version, tag, notes, exe, hash, page, setup);
    }

    /// <summary>Downloads, verifies and swaps the executable, then restarts. Throws on any failure.</summary>
    public static async Task InstallAsync(Release r, IProgress<ProgressStep>? progress = null)
    {
        if (r.IsSetup) { await RunSetupAsync(r, progress); return; }

        string current = Environment.ProcessPath ?? throw new InvalidOperationException("Unknown exe path");
        string dir = Path.GetDirectoryName(current)!;
        string incoming = Path.Combine(dir, "ChargeGuard.new.exe");
        string old = Path.Combine(dir, "ChargeGuard.old.exe");

        await DownloadVerifiedAsync(r, incoming, progress);

        progress?.Report(new("Replacing the program file…", 100));
        if (File.Exists(old)) File.Delete(old);
        File.Move(current, old);
        File.Move(incoming, current);
        Log.Write($"updated to {r.Tag}");

        progress?.Report(new($"Restarting ChargeGuard {r.Tag}…", 100));
        var psi = new ProcessStartInfo(current) { UseShellExecute = true, Arguments = "--after-update" };
        if (Admin.IsElevated) psi.Verb = "runas";
        Process.Start(psi);
    }

    /// <summary>Installed copy: download the installer and run it silently; it closes and restarts ChargeGuard.</summary>
    private static async Task RunSetupAsync(Release r, IProgress<ProgressStep>? progress)
    {
        string setup = Path.Combine(Path.GetTempPath(), $"ChargeGuard-Setup-{r.Tag}.exe");
        await DownloadVerifiedAsync(r, setup, progress);
        Log.Write($"running installer for {r.Tag}");
        progress?.Report(new("Starting the installer. Windows may ask for permission; ChargeGuard will close and reopen by itself.", 100));
        Process.Start(new ProcessStartInfo(setup, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS")
        {
            UseShellExecute = true, Verb = "runas",
        });
    }

    private static async Task DownloadVerifiedAsync(Release r, string target, IProgress<ProgressStep>? progress)
    {
        progress?.Report(new("Contacting GitHub…"));
        string expected = (await Http.GetStringAsync(r.HashUrl)).Trim().Split(' ', '\t', '\n')[0].ToLowerInvariant();
        string name = Path.GetFileName(new Uri(r.ExeUrl).LocalPath);
        using (var resp = await Http.GetAsync(r.ExeUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            long? total = resp.Content.Headers.ContentLength;
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(target);
            var buffer = new byte[81920];
            long done = 0;
            int n, lastPct = -1;
            while ((n = await src.ReadAsync(buffer)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n));
                done += n;
                int? pct = total > 0 ? (int)(done * 100 / total.Value) : null;
                if (pct != lastPct)
                {
                    lastPct = pct ?? -1;
                    string size = total > 0 ? $"{done / 1048576.0:0.0} of {total.Value / 1048576.0:0.0} MB" : $"{done / 1048576.0:0.0} MB";
                    progress?.Report(new($"Downloading {name} ({size})…", pct));
                }
            }
        }
        progress?.Report(new("Checking the download is intact (SHA-256)…", 100));

        string actual;
        await using (var f = File.OpenRead(target))
            actual = Convert.ToHexString(await SHA256.HashDataAsync(f)).ToLowerInvariant();
        if (actual != expected)
        {
            File.Delete(target);
            throw new InvalidDataException("Downloaded file is corrupted (SHA-256 mismatch). Update cancelled.");
        }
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
