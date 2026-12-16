using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GimboCovery.Core.Util;

namespace GimboCovery.Core.Tests;

public class UpdateTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private static readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private static readonly string Pub = Convert.ToBase64String(Key.ExportSubjectPublicKeyInfo());

    private static string Sign(ECDsa key, string name, string sha) =>
        Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes($"{name}\n{sha}"), HashAlgorithmName.SHA256));

    /// <summary>Antwort wie /releases/latest: ein ZIP mit Prüfsumme von GitHub, Notizen mit Signaturblock.</summary>
    private static string Release(string asset, string digest, string? signatureLine) => JsonSerializer.Serialize(new
    {
        tag_name = "v1.1.0",
        draft = false,
        prerelease = false,
        body = "Neu: Signatur\n\n" + (signatureLine is null ? "" : $"<!-- gimbo-signature\n{signatureLine}\n-->\n"),
        assets = new[] { new { name = asset, browser_download_url = $"https://github.com/Hiarni/Gimbo-Covery/releases/download/v1.1.0/{asset}", digest = "sha256:" + digest } },
    });

    [Fact]
    public void Signed_release_is_accepted()
    {
        const string zip = "Gimbo-Covery-v1.1.0.zip";
        var r = AppUpdate.Parse(Release(zip, Sha, $"{zip} {Sign(Key, zip, Sha)}"), Pub);
        Assert.NotNull(r);
        Assert.True(r.Signed);
        Assert.Equal(Sha, r.Sha256);
    }

    [Fact]
    public void Missing_wrong_foreign_or_old_signature_is_refused()
    {
        const string zip = "Gimbo-Covery-v1.1.0.zip", old = "Gimbo-Covery-v1.0.0.zip";
        using var foreign = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var other = new string('f', 64);
        // keine Signatur
        Assert.False(AppUpdate.Parse(Release(zip, Sha, null), Pub)!.Signed);
        // Datei auf GitHub ausgetauscht: Prüfsumme passt nicht mehr zur Signatur
        Assert.False(AppUpdate.Parse(Release(zip, other, $"{zip} {Sign(Key, zip, Sha)}"), Pub)!.Signed);
        // mit einem fremden Schlüssel signiert
        Assert.False(AppUpdate.Parse(Release(zip, Sha, $"{zip} {Sign(foreign, zip, Sha)}"), Pub)!.Signed);
        // altes, echt signiertes Paket unter einem neuen Tag
        Assert.False(AppUpdate.Parse(Release(old, Sha, $"{old} {Sign(Key, old, Sha)}"), Pub)!.Signed);
        // kaputter Signaturtext
        Assert.False(AppUpdate.Parse(Release(zip, Sha, $"{zip} ###"), Pub)!.Signed);
    }

    [Fact]
    public async Task Unsigned_update_is_not_downloaded()
    {
        // die Adresse gibt es nicht: würde geladen, käme ein anderer Fehler als der zur Signatur
        var release = new AppRelease(new Version(1, 1, 0), new Uri("https://invalid.invalid/x.zip"), Sha, Signed: false);
        using var http = new HttpClient();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => AppUpdate.PrepareAsync(http, release, Path.Combine(Path.GetTempPath(), "x.exe")));
        Assert.Contains("signatur", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), "x.exe.new")));
    }

    [Fact]
    public void Built_in_key_is_a_valid_P256_key()
    {
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(AppUpdate.ReleasePublicKey), out _);
        Assert.Equal(256, key.KeySize);
    }
}
