using System.Text.Json;
using System.Text.Json.Serialization;
using GimboCovery.Core.Util;

namespace GimboCovery.Core.Settings;

public enum ThemeMode
{
    System,
    Light,
    Dark,
    Warm,
}

public enum UpdateMode
{
    Manual,
    /// <summary>Beim Start und alle 6 Stunden suchen, nur melden.</summary>
    Notify,
    /// <summary>Einspielen, sobald gerade nichts läuft.</summary>
    Automatic,
}

public sealed class WindowPlace
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }
}

public sealed class AppSettings
{
    /// <summary>Daran erkennt „Wiederherstellen“ eine Sicherung von Gimbo Covery.</summary>
    public string App { get; set; } = "Gimbo Covery";

    public UiLanguage Language { get; set; } = UiLanguage.Auto;
    public ThemeMode Theme { get; set; } = ThemeMode.System;
    public UpdateMode Updates { get; set; } = UpdateMode.Notify;
    public DateTime LastUpdateCheck { get; set; }

    public string LastTarget { get; set; } = "";
    public string LastImageFolder { get; set; } = "";
    /// <summary>Als leer gilt auch eine Datei aus lauter Nullen.</summary>
    public bool HideEmpty { get; set; } = true;

    /// <summary>Seitenleiste mit Beschriftung, sonst schmal mit Symbolen.</summary>
    public bool SidebarLabels { get; set; } = true;

    public bool ShowTrayIcon { get; set; } = true;
    public bool CloseToTray { get; set; }
    /// <summary>Hinweis, wenn etwas fertig ist und das Fenster nicht im Vordergrund.</summary>
    public bool NotifyDone { get; set; } = true;
    public bool NotifyUpdate { get; set; } = true;
    public bool PlaySound { get; set; } = true;

    public WindowPlace? Window { get; set; }

    public void Normalize()
    {
        LastTarget ??= "";
        LastImageFolder ??= "";
        if (!Enum.IsDefined(Updates)) Updates = UpdateMode.Notify;
        if (!Enum.IsDefined(Theme)) Theme = ThemeMode.System;
    }
}

/// <summary>settings.json in %APPDATA%\GimboCovery, mit Sicherung und Wiederherstellung.</summary>
public sealed class SettingsStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    public string Folder { get; }
    public string SettingsFile => Path.Combine(Folder, "settings.json");

    /// <summary>Erst beim nächsten Start übernommen, weil das laufende Programm beim Beenden noch einmal speichert.</summary>
    public string PendingRestoreFile => Path.Combine(Folder, "settings.wiederherstellen.json");
    public string BeforeRestoreFile => Path.Combine(Folder, "settings.vor-wiederherstellung.json");

    public string? LastSaveError { get; private set; }

    public SettingsStore(string? folder = null)
    {
        Folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GimboCovery");
        Directory.CreateDirectory(Folder);
    }

    /// <summary>Eine Verknüpfung statt des Ordners lenkte das Schreiben mit Adminrechten an einen fremden Ort.</summary>
    private bool Redirected => new DirectoryInfo(Folder).LinkTarget is not null;

    public AppSettings Load()
    {
        if (!Redirected) ApplyPendingRestore();
        foreach (var file in new[] { SettingsFile, SettingsFile + ".bak" })
        {
            try
            {
                if (!File.Exists(file)) continue;
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file), Json);
                if (s is null) continue;
                s.Normalize();
                return s;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or NullReferenceException or InvalidOperationException)
            {
                // kaputt oder gesperrt: die Sicherung daneben versuchen, sonst Standard
            }
        }
        return new AppSettings();
    }

    public bool TrySave(AppSettings s)
    {
        try
        {
            if (Redirected) throw new IOException(L.T("Der Ordner ist eine Verknüpfung: ", "The folder is a link: ") + Folder);
            var tmp = SettingsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s, Json));
            if (File.Exists(SettingsFile)) File.Copy(SettingsFile, SettingsFile + ".bak", overwrite: true);
            File.Move(tmp, SettingsFile, overwrite: true);
            LastSaveError = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastSaveError = ex.Message;
            return false;
        }
    }

    public static void Export(string file, AppSettings s) => File.WriteAllText(file, JsonSerializer.Serialize(s, Json));

    /// <summary>Prüft eine Sicherung und legt sie für den nächsten Start bereit. Wirft InvalidDataException bei fremden Dateien.</summary>
    public void PrepareRestore(string backup)
    {
        var text = File.ReadAllText(backup);
        AppSettings? s = null;
        try
        {
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(nameof(AppSettings.App), out var app)
                && app.ValueKind == JsonValueKind.String && app.GetString() == "Gimbo Covery")
                s = doc.RootElement.Deserialize<AppSettings>(Json);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
        }
        if (s is null)
            throw new InvalidDataException(L.T("Die Datei ist keine Sicherung der Einstellungen von Gimbo Covery.", "The file is not a backup of Gimbo Covery's settings."));
        if (Redirected) throw new IOException(L.T("Der Ordner ist eine Verknüpfung: ", "The folder is a link: ") + Folder);
        File.WriteAllText(PendingRestoreFile, text);
    }

    public void CancelRestore()
    {
        try { File.Delete(PendingRestoreFile); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void ApplyPendingRestore()
    {
        if (!File.Exists(PendingRestoreFile)) return;
        try
        {
            if (File.Exists(SettingsFile)) File.Copy(SettingsFile, BeforeRestoreFile, overwrite: true);
            File.Move(PendingRestoreFile, SettingsFile, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // bleibt liegen und klappt beim nächsten Start
        }
    }
}
