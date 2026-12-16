using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GimboCovery.Core.Util;

/// <param name="Signed">Die Prüfsumme ist mit dem Gimbo-Schlüssel signiert; nur dann wird installiert.</param>
/// <param name="News">Hauptpunkte aus den Release-Notizen in der eingestellten Sprache.</param>
public sealed record AppRelease(Version Version, Uri ZipUrl, string? Sha256 = null, bool Signed = false, string[]? News = null)
{
    public string VersionText => Version.ToString(3);
}

/// <summary>Update aus den GitHub-Releases: ZIP laden, Prüfsumme und Version prüfen, EXE tauschen (aus Gimbo Converter, gekürzt).</summary>
public static partial class AppUpdate
{
    public const string Repo = "Hiarni/Gimbo-Covery";
    public const string ExeName = "Gimbo Covery.exe";
    public static readonly Uri LatestUrl = new($"https://api.github.com/repos/{Repo}/releases/latest");

    /// <summary>Öffentlicher Gimbo-Release-Schlüssel (ECDSA P-256), derselbe für alle Gimbo-Apps; der private bleibt am PC des Entwicklers.</summary>
    public const string ReleasePublicKey =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY17IkfehibhVpfmGC4h0kt1b6QXaCzVynZzdr0Ibz7iSvvnkT+8VSGMuR5zUBccxXTsyIMCxtP+lw90BXVDVWg==";

    [GeneratedRegex(@"v?(?<v>\d+\.\d+(?:\.\d+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex VersionRx();

    public static Version? ParseVersion(string? text)
    {
        var m = VersionRx().Match(text ?? "");
        return m.Success && Version.TryParse(m.Groups["v"].Value, out var v) ? Norm(v) : null;
    }

    public static Version Norm(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    public static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GimboCovery");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    public static async Task<AppRelease?> CheckAsync(HttpClient http, CancellationToken ct = default)
    {
        using var resp = await http.GetAsync(LatestUrl, ct).ConfigureAwait(false);
        if (resp.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException(L.T("Auf GitHub ist keine Version abrufbar (Seite nicht öffentlich oder noch kein Release).",
                                                    "No version can be fetched from GitHub (page not public or no release yet)."));
        resp.EnsureSuccessStatusCode();
        return Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
    }

    public static AppRelease? Parse(string json, string publicKey = ReleasePublicKey)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) return null;
        if (root.TryGetProperty("prerelease", out var p) && p.ValueKind == JsonValueKind.True) return null;
        var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        var notes = root.TryGetProperty("body", out var b) ? b.GetString() : null;
        var version = ParseVersion(tag);
        if (version is null || !root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var a in assets.EnumerateArray())
        {
            var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
            var url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) continue;
            var digest = a.TryGetProperty("digest", out var g) ? g.GetString() : null;
            var sha = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..].ToLowerInvariant() : null;
            // die Signatur zählt nur für ein Paket genau dieser Version (ein altes, signiertes Paket gilt nicht als neues)
            bool signed = sha is not null && name.Contains("-" + tag, StringComparison.OrdinalIgnoreCase) && IsSigned(notes, name, sha, publicKey);
            return new AppRelease(version, uri, sha, signed, Changelog.News(notes, L.German));
        }
        return null;
    }

    /// <summary>
    /// Die Release-Notizen enden mit einem unsichtbaren Block, je Paket „&lt;Name&gt; &lt;Signatur base64&gt;“,
    /// signiert über „&lt;Name&gt;\n&lt;sha256 klein&gt;“ (Werkzeug GitHub-Tools\release-signing, wie Gimbo Wall).
    /// </summary>
    internal static bool IsSigned(string? notes, string assetName, string sha256, string publicKey)
    {
        if (string.IsNullOrEmpty(notes)) return false;
        var m = Regex.Match(notes, $@"^{Regex.Escape(assetName)} ([A-Za-z0-9+/]+={{0,2}})\s*$", RegexOptions.Multiline);
        if (!m.Success) return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.VerifyData(System.Text.Encoding.UTF8.GetBytes($"{assetName}\n{sha256.ToLowerInvariant()}"),
                Convert.FromBase64String(m.Groups[1].Value), HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return false;
        }
    }

    public static Version? ExeVersion(string exe)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exe);
            return ParseVersion(info.ProductVersion) ?? ParseVersion(info.FileVersion);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Lädt das Update und legt die neue EXE als „…exe.new“ neben die laufende. Nichts wird ersetzt, wenn etwas nicht stimmt.</summary>
    public static async Task<string> PrepareAsync(HttpClient http, AppRelease release, string exePath, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        // ohne Gimbo-Signatur nichts laden: ein übernommenes GitHub-Konto allein darf kein Update verteilen können
        if (!release.Signed)
            throw new InvalidOperationException(L.T("Dieses Update hat keine gültige Gimbo-Signatur und wird darum nicht installiert. Es wurde nichts geändert.",
                                                    "This update has no valid Gimbo signature and is therefore not installed. Nothing was changed."));
        var dir = Path.GetDirectoryName(exePath)!;
        var newExe = exePath + ".new";
        var download = Path.Combine(dir, $".gimbo-update-{Guid.NewGuid().ToString("N")[..6]}.zip");
        try
        {
            using (var resp = await http.GetAsync(release.ZipUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                var total = resp.Content.Headers.ContentLength ?? -1;
                await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var dst = File.Create(download);
                var buf = new byte[81920];
                long got = 0;
                int n;
                while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                    got += n;
                    if (total > 0) progress?.Report(0.9 * got / total);
                }
            }
            // ohne Prüfsumme von GitHub kein Update: lieber gar nicht als eine unbekannte Datei
            if (release.Sha256 is not { Length: 64 } expected)
                throw new InvalidOperationException(L.T("GitHub liefert für dieses Update keine Prüfsumme. Es wurde nichts geändert.", "GitHub gives no checksum for this update. Nothing was changed."));
            {
                string actual;
                await using (var fs = File.OpenRead(download)) actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false)).ToLowerInvariant();
                if (actual != expected)
                    throw new InvalidOperationException(L.T("Das heruntergeladene Update ist beschädigt (Prüfsumme stimmt nicht). Es wurde nichts geändert.",
                                                            "The downloaded update is damaged (checksum mismatch). Nothing was changed."));
            }
            DeleteFile(newExe);
            using (var zip = ZipFile.OpenRead(download))
            {
                var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals(ExeName, StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidOperationException(L.T("Im Update fehlt das Programm.", "The update does not contain the program."));
                entry.ExtractToFile(newExe);
            }
            var fi = new FileInfo(newExe);
            if (fi.Length < 1_000_000) throw new InvalidOperationException(L.T("Das Update ist unvollständig.", "The update is incomplete."));
            var v = ExeVersion(newExe);
            if (v is null || v < Norm(release.Version))
                throw new InvalidOperationException(L.T($"Das Update hat nicht die erwartete Version {release.VersionText}. Es wurde nichts geändert.",
                                                        $"The update does not have the expected version {release.VersionText}. Nothing was changed."));
            progress?.Report(1);
            return newExe;
        }
        catch
        {
            try { DeleteFile(newExe); } catch { }
            throw;
        }
        finally
        {
            try { DeleteFile(download); } catch { }
        }
    }

    /// <summary>Tauscht die laufende EXE gegen die neue (Windows erlaubt das Umbenennen einer laufenden EXE).</summary>
    public static void Swap(string exePath, string newExe)
    {
        var old = exePath + ".old";
        DeleteFile(old);
        File.Move(exePath, old);
        try
        {
            File.Move(newExe, exePath);
        }
        catch
        {
            File.Move(old, exePath);
            throw;
        }
    }

    public static void CleanupOld(string exePath)
    {
        foreach (var f in new[] { exePath + ".old", exePath + ".new" })
        {
            try { DeleteFile(f); } catch { }
        }
        try
        {
            if (Path.GetDirectoryName(exePath) is { Length: > 0 } dir && Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir, ".gimbo-update-*"))
                {
                    try { DeleteFile(f); } catch { }
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void DeleteFile(string file)
    {
        if (!File.Exists(file)) return;
        var a = File.GetAttributes(file);
        if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(file, a & ~FileAttributes.ReadOnly);
        File.Delete(file);
    }
}
