using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace WhoDidThat.Ui;

record Release(Version Version, Uri Setup, string Sha256, Uri Page);

/// <summary>Looks for a newer version on GitHub. Nothing about the user or the PC is sent, only the request itself.</summary>
class Updates(HttpClient http, string api)
{
    public const string Repo = "Alizx123/who-did-that", File = "WhoDidThat-Setup.exe";
    public static readonly Version Mine = Trim(typeof(Updates).Assembly.GetName().Version);
    static Version Trim(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    public static Updates OnGitHub()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(10) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("WhoDidThat"); h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return new Updates(h, "https://api.github.com");
    }

    /// <summary>
    /// Null when this is the newest one, or there is no release yet. A release without a checksum is not offered.
    /// Test versions are offered only to people who already have one, which is anything before 1.0.
    /// </summary>
    public async Task<Release> Newer(CancellationToken stop = default)
    {
        using var r = await http.GetAsync($"{api}/repos/{Repo}/releases?per_page=20", stop);
        if (r.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        r.EnsureSuccessStatusCode();
        using var j = JsonDocument.Parse(await r.Content.ReadAsStringAsync(stop)); Release best = null;
        foreach (var one in j.RootElement.EnumerateArray())
        {
            if (one.GetProperty("draft").GetBoolean() || (one.GetProperty("prerelease").GetBoolean() && Mine.Major > 0)) continue;
            if (!Version.TryParse(one.GetProperty("tag_name").GetString()?.TrimStart('v'), out var v) || Trim(v) <= (best?.Version ?? Mine)) continue;
            foreach (var a in one.GetProperty("assets").EnumerateArray())
                if (a.GetProperty("name").GetString() == File && a.TryGetProperty("digest", out var d) && d.GetString() is { } s && s.StartsWith("sha256:"))
                    best = new(Trim(v), new Uri(a.GetProperty("browser_download_url").GetString()), s[7..], new Uri(one.GetProperty("html_url").GetString()));
        }
        return best;
    }

    /// <summary>Downloads and checks the installer. The file stays open for reading, so nobody can swap it before it starts.</summary>
    public async Task<FileStream> Download(Release r, string folder, Action<double> progress, CancellationToken stop = default)
    {
        Directory.CreateDirectory(folder); var path = Path.Combine(folder, File);
        using (var a = await http.GetAsync(r.Setup, HttpCompletionOption.ResponseHeadersRead, stop))
        {
            a.EnsureSuccessStatusCode(); long all = a.Content.Headers.ContentLength ?? 0, done = 0; var b = new byte[1 << 17];
            using var from = await a.Content.ReadAsStreamAsync(stop); using var to = System.IO.File.Create(path);
            for (int n; (n = await from.ReadAsync(b, stop)) > 0;) { await to.WriteAsync(b.AsMemory(0, n), stop); done += n; if (all > 0) progress((double)done / all); }
        }
        var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (Convert.ToHexString(await SHA256.HashDataAsync(f, stop)).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) return f;
        f.Dispose(); System.IO.File.Delete(path); throw new InvalidDataException("The downloaded file does not match its checksum.");
    }

    public static void Start(string setup) { using var p = Process.Start(new ProcessStartInfo(setup, "/silent /open") { UseShellExecute = true, Verb = "runas" }); }
}
