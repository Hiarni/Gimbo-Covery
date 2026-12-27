using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;

namespace GimboCovery.Core.Android;

/// <summary>Zeile aus „adb devices -l“; freigegeben nur bei State „device“.</summary>
public sealed record PhoneDevice(string Serial, string State, string Model)
{
    public bool Ready => State == "device";
}

public static class Adb
{
    public const string ToolsUrl = "https://dl.google.com/android/repository/platform-tools-latest-windows.zip";

    // adb läuft mit den Adminrechten der App: nur aus dem Ordner unter „Programme“, nie aus PATH oder dem Benutzerprofil
    public static string Home => SafeFolder.Root;
    public static string BundledAdb => Path.Combine(Home, "platform-tools", "adb.exe");

    public static string? Find() => File.Exists(BundledAdb) ? BundledAdb : null;

    /// <summary>Bis 1.2.1 lag adb im Benutzerprofil.</summary>
    public static void RemoveOldDownload()
    {
        var own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GimboCovery");
        var old = Path.Combine(own, "platform-tools");
        try
        {
            // mit Adminrechten nie einer Verknüpfung im Benutzerprofil folgen
            if (Directory.Exists(old) && new DirectoryInfo(own).LinkTarget is null) Directory.Delete(old, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static async Task<string> DownloadAsync(HttpClient http, IProgress<double>? p, CancellationToken ct)
    {
        Directory.CreateDirectory(Home);
        var zip = Path.Combine(Home, "platform-tools.zip.tmp");
        var tmp = Path.Combine(Home, "platform-tools.tmp");
        try
        {
            using (var r = await http.GetAsync(ToolsUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                r.EnsureSuccessStatusCode();
                long total = r.Content.Headers.ContentLength ?? 0;
                await using var src = await r.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(zip);
                await Download.CopyAsync(src, dst, done => { if (total > 0) p?.Report((double)done / total); }, ct);
            }
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            ZipFile.ExtractToDirectory(zip, tmp);
            var fresh = Path.Combine(tmp, "platform-tools");
            await Task.Run(() => CheckTools(fresh), ct);
            StopServer(); // sonst ist die alte adb.exe gesperrt
            var target = Path.Combine(Home, "platform-tools");
            if (Directory.Exists(target)) Directory.Delete(target, true);
            Directory.Move(fresh, target);
            return BundledAdb;
        }
        finally
        {
            try { File.Delete(zip); } catch (IOException) { }
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch (IOException) { }
        }
    }

    /// <summary>adb läuft mit Adminrechten: nur übernehmen, was Google signiert hat, auch wenn ein Proxy die Verbindung aufbricht.</summary>
    internal static void CheckTools(string dir, string signer = "Google LLC")
    {
        if (!File.Exists(Path.Combine(dir, "adb.exe"))) throw new InvalidDataException(L.T("adb.exe fehlt im Download.", "adb.exe is missing from the download."));
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            if (Path.GetExtension(f).ToLowerInvariant() is ".exe" or ".dll" && !Signature.IsFrom(f, signer))
                throw new InvalidDataException(L.T($"{Path.GetFileName(f)} ist nicht von Google signiert.", $"{Path.GetFileName(f)} is not signed by Google."));
        }
    }

    private static bool _serverUp;
    /// <summary>adb, dessen Server diese App gestartet hat; einen schon laufenden (Android Studio) lässt sie in Ruhe.</summary>
    private static string? _ownServer;

    /// <summary>Server ohne umgeleitete Ausgabe starten: erbt er die Pipes, wartet jeder spätere Aufruf vergeblich auf ihr Ende.</summary>
    private static void EnsureServer(string adb)
    {
        bool up = Listening();
        if (_serverUp && up) return;
        if (!up) _ownServer = adb;
        using var p = Process.Start(new ProcessStartInfo(adb, "start-server") { UseShellExecute = false, CreateNoWindow = true })!;
        if (p.WaitForExit(30_000)) _serverUp = p.ExitCode == 0;
        else Kill(p);
    }

    private static bool Listening()
    {
        try { return System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == 5037); }
        catch (System.Net.NetworkInformation.NetworkInformationException) { return true; }
    }

    /// <summary>Beim Beenden: der Server liefe sonst mit Adminrechten weiter und sperrte seinen Ordner.</summary>
    public static void StopServer()
    {
        _serverUp = false;
        if (_ownServer is not { } adb) return;
        _ownServer = null;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(adb, "kill-server") { UseShellExecute = false, CreateNoWindow = true })!;
            if (!p.WaitForExit(3000)) Kill(p);
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
    }

    /// <summary>stdout und stderr gleichzeitig lesen, damit kein voller Puffer adb blockiert.</summary>
    public static (int Code, string Out, string Err) Run(string adb, IEnumerable<string> args, TimeSpan timeout, CancellationToken ct = default)
    {
        EnsureServer(adb);
        var psi = new ProcessStartInfo(adb)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var e = p.StandardError.ReadToEndAsync(CancellationToken.None);
        using (ct.Register(() => Kill(p)))
        {
            if (!p.WaitForExit(timeout))
            {
                Kill(p);
                throw new TimeoutException(L.T("Das Handy antwortet nicht.", "The phone does not respond."));
            }
        }
        ct.ThrowIfCancellationRequested();
        // endet der Server genau jetzt, startet dieser Aufruf ihn neu und der erbt die Ausgabe: ihr Ende käme nie
        if (!Task.WaitAll([o, e], 5000, ct))
        {
            _serverUp = false;
            throw new TimeoutException(L.T("Die Verbindung zum Handy wurde neu gestartet. Bitte noch einmal versuchen.", "The connection to the phone was restarted. Please try again."));
        }
        return (p.ExitCode, o.Result, e.Result);
    }

    private static void Kill(Process p)
    {
        try { p.Kill(true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    public static List<PhoneDevice> Devices(string adb, CancellationToken ct = default) =>
        ParseDevices(Run(adb, ["devices", "-l"], TimeSpan.FromSeconds(20), ct).Out);

    internal static List<PhoneDevice> ParseDevices(string output)
    {
        var list = new List<PhoneDevice>();
        foreach (var line in output.Split('\n'))
        {
            var parts = line.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || line.StartsWith("List of", StringComparison.Ordinal) || line.StartsWith('*')) continue;
            var model = parts.Skip(2).FirstOrDefault(x => x.StartsWith("model:", StringComparison.Ordinal))?[6..].Replace('_', ' ') ?? "";
            list.Add(new PhoneDevice(parts[0], parts[1], model));
        }
        return list;
    }

    /// <summary>WLAN-Debugging per Kopplungscode (ab Android 11).</summary>
    public static (bool Ok, string Message) Pair(string adb, string hostPort, string code, CancellationToken ct = default)
    {
        var r = Run(adb, ["pair", hostPort, code], TimeSpan.FromSeconds(30), ct);
        var msg = (r.Out + r.Err).Trim();
        return (msg.Contains("Successfully paired", StringComparison.OrdinalIgnoreCase), msg);
    }

    public static (bool Ok, string Message) Connect(string adb, string hostPort, CancellationToken ct = default)
    {
        var r = Run(adb, ["connect", hostPort], TimeSpan.FromSeconds(30), ct);
        var msg = (r.Out + r.Err).Trim();
        return (msg.StartsWith("connected", StringComparison.OrdinalIgnoreCase) || msg.StartsWith("already connected", StringComparison.OrdinalIgnoreCase), msg);
    }

    /// <summary>Für die Shell am Handy in einfache Anführungszeichen setzen ('a'\''b' für ein ' im Namen).</summary>
    public static string Quote(string s) => "'" + s.Replace("'", "'\\''") + "'";

    /// <summary>Was ohne Root zu retten ist: Papierkörbe (Android, Hersteller), Vorschaubilder, Messenger-Medien; intern und SD-Karte.</summary>
    public static void Scan(string adb, string serial, ScanContext ctx)
    {
        ctx.Report(0, L.T("Durchsucht das Handy", "Searching the phone"));
        var r = Run(adb, ["-s", serial, "shell", FindCommand], TimeSpan.FromMinutes(10), ctx.Token);
        foreach (var f in ParseFind(r.Out, path => () => OpenFile(adb, serial, path))) ctx.Add(f);
        if (!IsWhole(r.Out))
            throw new IOException(L.T("Die Verbindung zum Handy ist abgerissen, die Suche ist unvollständig. ", "The connection to the phone was lost; the search is incomplete. ") + r.Err.Trim());
        ctx.Report(1, L.T("Fertig", "Done"));
    }

    // toybox find: /sdcard/ mit Schrägstrich, damit der Verweis aufgelöst wird; /storage/XXXX-XXXX ist die SD-Karte
    private const string EndMark = "GIMBO-ENDE";

    /// <summary>find meldet über den Rückgabewert auch gesperrte Ordner; nur die Marke am Ende zeigt, ob das Handy bis zuletzt da war.</summary>
    internal static bool IsWhole(string output) => output.TrimEnd().EndsWith(EndMark, StringComparison.Ordinal);

    internal const string FindCommand =
        "find /sdcard/ /storage/????-????/ -type f \\( -name '.trashed-*'"
        + " -o -ipath '*/.trash*/*' -o -ipath '*/.recycle*/*' -o -ipath '*/.gallery2/recycle/*' -o -ipath '*/.filemanagerrecycler/*'"
        + " -o -ipath '*/dcim/.thumbnails/*' -o -path '*/WhatsApp/Media/*' -o -path '*/WhatsApp Business/Media/*' -o -path '*/Telegram/*' \\)"
        + " ! -name '.nomedia' -exec stat -c '%s|%Y|%n' {} + 2>/dev/null; echo " + EndMark;

    /// <summary>Zeilen „Größe|Unixzeit|Pfad“ in Funde; der Pfad darf Leerzeichen und „|“ enthalten.</summary>
    internal static List<FoundFile> ParseFind(string output, Func<string, Func<Stream>> open)
    {
        var list = new List<FoundFile>();
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            int a = line.IndexOf('|'), b = a < 0 ? -1 : line.IndexOf('|', a + 1);
            if (b < 0 || !long.TryParse(line.AsSpan(0, a), out long size) || !long.TryParse(line.AsSpan(a + 1, b - a - 1), out long unix)) continue;
            string path = line[(b + 1)..];
            if (!path.StartsWith('/')) continue;
            string rel = path.StartsWith("/sdcard/", StringComparison.Ordinal) ? path[8..]
                : path.StartsWith("/storage/", StringComparison.Ordinal) ? L.T("SD-Karte", "SD card") + "/" + path[(path.IndexOf('/', 9) + 1)..]
                : path.TrimStart('/');
            string name = rel[(rel.LastIndexOf('/') + 1)..];
            string folder = rel.Contains('/') ? rel[..rel.LastIndexOf('/')].Replace('/', '\\') : "";
            string note;
            if (Trashed(name) is { } t)
            {
                name = t.Name;
                note = t.Expires is { } e ? L.T($"Papierkorb, läuft ab am {e:d}", $"Recycle bin, expires on {e:d}") : L.T("Papierkorb", "Recycle bin");
            }
            else if (path.Contains("/.thumbnails/", StringComparison.OrdinalIgnoreCase)) note = L.T("Vorschaubild", "Thumbnail");
            else if (path.Contains("/WhatsApp", StringComparison.Ordinal)) note = "WhatsApp";
            else if (path.Contains("/Telegram/", StringComparison.Ordinal)) note = "Telegram";
            else note = L.T("Papierkorb des Herstellers", "Manufacturer's recycle bin");
            list.Add(new FoundFile
            {
                Name = name,
                Folder = folder,
                Size = size,
                Modified = DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime,
                Origin = Origin.Phone,
                Chance = Chance.Good,
                Note = note,
                Open = open(path),
            });
        }
        return list;
    }

    /// <summary>Android 11+ legt Gelöschtes als „.trashed-&lt;Ablauf in Unixzeit&gt;-&lt;Name&gt;“ ab (30 Tage).</summary>
    internal static (string Name, DateTime? Expires)? Trashed(string name)
    {
        if (!name.StartsWith(".trashed-", StringComparison.Ordinal)) return null;
        var rest = name[9..];
        int dash = rest.IndexOf('-');
        if (dash > 0 && long.TryParse(rest.AsSpan(0, dash), out long exp) && dash + 1 < rest.Length)
            return (rest[(dash + 1)..], exp is > 0 and < 32503680000 ? DateTimeOffset.FromUnixTimeSeconds(exp).LocalDateTime : null);
        return (rest, null);
    }

    /// <summary>Über adb exec-out cat (binär sauber); Schließen beendet adb.</summary>
    public static Stream OpenFile(string adb, string serial, string path)
    {
        EnsureServer(adb);
        var psi = new ProcessStartInfo(adb) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "-s", serial, "exec-out", "cat " + Quote(path) }) psi.ArgumentList.Add(a);
        var p = Process.Start(psi)!;
        _ = p.StandardError.ReadToEndAsync();
        return new ProcessStream(p);
    }

    private sealed class ProcessStream(Process p) : Stream
    {
        private readonly Stream _s = p.StandardOutput.BaseStream;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => _s.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer) => _s.Read(buffer);
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Kill(p);
                _s.Dispose();
                p.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
