using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GimboCovery.Core.Audio;
using GimboCovery.Core.Rename;
using GimboCovery.Core.Util;
using Wpf.Ui.Controls;

namespace GimboCovery.App.ViewModels;

/// <summary>Umbenennen und Konvertieren: jede Seite mit eigener Auswahl von Ordnern und Dateien (<see cref="FileSource"/>).</summary>
public sealed partial class MainViewModel
{
    public FileSource RenameSource { get; }
    public FileSource ConvertSource { get; }

    /// <summary>Nach Umbenennen oder Rückgängig: Pfade überall nachziehen (Bibliothek, beide Seiten).</summary>
    private void Moved(IReadOnlyCollection<RenameMove> moves, bool back)
    {
        var map = moves.ToDictionary(m => back ? m.To : m.From, m => back ? m.From : m.To, StringComparer.OrdinalIgnoreCase);
        foreach (var row in Tracks)
            if (map.TryGetValue(row.Info.Path, out var to)) row.Info = row.Info with { Path = to };
        RenameSource.Moved(map);
        ConvertSource.Moved(map);
    }

    // ---------- Umbenennen ----------

    public ObservableCollection<RenameRow> RenameRows { get; } = [];

    /// <summary>Liste der Umbenennungen, wahlweise ohne unveränderte Dateien.</summary>
    public System.ComponentModel.ICollectionView RenameView => _renameView ??= MakeRenameView();
    private System.ComponentModel.ICollectionView? _renameView;

    private System.ComponentModel.ICollectionView MakeRenameView()
    {
        var v = new System.Windows.Data.ListCollectionView(RenameRows);
        v.Filter = o => !HideUnchanged || o is RenameRow { Item.State: not RenameState.Unchanged };
        return v;
    }

    [ObservableProperty]
    private bool _hideUnchanged;

    partial void OnHideUnchangedChanged(bool value) => RenameView.Refresh();

    [ObservableProperty]
    private string _renamePattern;

    [ObservableProperty]
    private string _patternError = "";

    [ObservableProperty]
    private string _renameSummary = "";

    [ObservableProperty]
    private bool _canUndoRename;

    public bool CanRename => RenameRows.Any(r => r.Track.IsChecked && r.Item.State == RenameState.Ok);

    partial void OnRenamePatternChanged(string value)
    {
        Settings.RenamePattern = value;
        SaveSettings();
        NotifyTemplate();
        RefreshRename();
    }

    // ---------- Vorlagen ----------

    /// <summary>Mitgelieferte, dann eigene Vorlagen.</summary>
    public ObservableCollection<RenameTemplate> Templates { get; } = [];

    /// <summary>Die gewählte Vorlage; wer danach das Muster ändert, kann sie (wenn eigene) überschreiben oder als neue speichern.</summary>
    [ObservableProperty]
    private RenameTemplate? _currentTemplate;

    partial void OnCurrentTemplateChanged(RenameTemplate? value)
    {
        if (value is not null && value.Pattern != RenamePattern) RenamePattern = value.Pattern;
        NotifyTemplate();
    }

    public bool CurrentIsOwn => CurrentTemplate is { } t && Settings.RenameTemplates.Contains(t);
    public bool TemplateChanged => CurrentTemplate is { } t && t.Pattern != RenamePattern;
    public bool CanSaveTemplate => CurrentIsOwn && TemplateChanged;

    public string TemplateState => CurrentTemplate is null ? L.T("Eigenes Muster, nicht als Vorlage gespeichert", "Own pattern, not saved as a template")
        : TemplateChanged ? (CurrentIsOwn ? L.T("Geändert: „Speichern“ übernimmt es in die Vorlage", "Changed: “Save” puts it into the template")
                                          : L.T("Geändert: als neue Vorlage speichern, die mitgelieferte bleibt", "Changed: save as a new template, the built-in one stays"))
        : CurrentIsOwn ? L.T("Eigene Vorlage", "Own template") : L.T("Mitgelieferte Vorlage", "Built-in template");

    private void NotifyTemplate()
    {
        OnPropertyChanged(nameof(CurrentIsOwn));
        OnPropertyChanged(nameof(TemplateChanged));
        OnPropertyChanged(nameof(CanSaveTemplate));
        OnPropertyChanged(nameof(TemplateState));
    }

    private void LoadTemplates(string? select = null)
    {
        var keep = RenamePattern;
        Templates.Clear();
        foreach (var t in Renamer.BuiltInTemplates.Concat(Settings.RenameTemplates)) Templates.Add(t);
        CurrentTemplate = Templates.FirstOrDefault(t => select is not null ? t.Name == select : t.Pattern == keep);
        if (RenamePattern != keep) RenamePattern = keep;
        NotifyTemplate();
    }

    [RelayCommand]
    private void SaveTemplate()
    {
        if (!CanSaveTemplate) return;
        var name = CurrentTemplate!.Name;
        Settings.RenameTemplates[Settings.RenameTemplates.IndexOf(CurrentTemplate)] = new RenameTemplate(name, RenamePattern);
        SaveSettings();
        LoadTemplates(name);
        Show(L.T($"Vorlage „{name}“ gespeichert.", $"Template “{name}” saved."), InfoBarSeverity.Success);
    }

    [RelayCommand]
    private async Task SaveTemplateAs()
    {
        var name = await Ask.TextAsync(L.T("Als neue Vorlage speichern", "Save as a new template"),
            L.T("Name der Vorlage (das aktuelle Muster wird gespeichert):", "Name of the template (the current pattern is saved):"),
            CurrentIsOwn ? CurrentTemplate!.Name : L.T("Meine Vorlage", "My template"), L.T("Speichern", "Save"));
        if (name is null || !await FreeName(name, null)) return;
        Settings.RenameTemplates.RemoveAll(t => t.Name == name);
        Settings.RenameTemplates.Add(new RenameTemplate(name, RenamePattern));
        SaveSettings();
        LoadTemplates(name);
        Show(L.T($"Vorlage „{name}“ gespeichert.", $"Template “{name}” saved."), InfoBarSeverity.Success);
    }

    [RelayCommand]
    private async Task RenameTemplate()
    {
        if (!CurrentIsOwn) return;
        var old = CurrentTemplate!;
        var name = await Ask.TextAsync(L.T("Vorlage umbenennen", "Rename template"), L.T("Neuer Name:", "New name:"), old.Name, L.T("Umbenennen", "Rename"));
        if (name is null || name == old.Name || !await FreeName(name, old)) return;
        Settings.RenameTemplates.RemoveAll(t => t.Name == name);
        Settings.RenameTemplates[Settings.RenameTemplates.IndexOf(old)] = old with { Name = name };
        SaveSettings();
        LoadTemplates(name);
    }

    [RelayCommand]
    private async Task DeleteTemplate()
    {
        if (!CurrentIsOwn) return;
        var t = CurrentTemplate!;
        if (!await Ask.YesAsync(L.T($"Vorlage „{t.Name}“ löschen?", $"Delete template “{t.Name}”?"),
                L.T($"Muster: {t.Pattern}\nDas Muster im Feld bleibt, bis du es änderst.", $"Pattern: {t.Pattern}\nThe pattern in the field stays until you change it."),
                L.T("Löschen", "Delete"))) return;
        Settings.RenameTemplates.Remove(t);
        SaveSettings();
        LoadTemplates();
        Show(L.T($"Vorlage „{t.Name}“ gelöscht.", $"Template “{t.Name}” deleted."), InfoBarSeverity.Success);
    }

    /// <summary>Namen der mitgelieferten sind tabu; eine andere eigene mit dem Namen wird nach Rückfrage ersetzt.</summary>
    private async Task<bool> FreeName(string name, RenameTemplate? self)
    {
        if (Renamer.BuiltInTemplates.Any(t => t.Name == name))
        {
            Show(L.T($"„{name}“ heißt schon eine mitgelieferte Vorlage. Bitte einen anderen Namen.", $"A built-in template is already called “{name}”. Please pick another name."), InfoBarSeverity.Warning);
            return false;
        }
        return Settings.RenameTemplates.FirstOrDefault(t => t.Name == name) is not { } other || other == self
               || await Ask.YesAsync(L.T($"Vorlage „{name}“ ersetzen?", $"Replace template “{name}”?"),
                   L.T($"Es gibt schon eine eigene Vorlage mit diesem Namen:\n{other.Pattern}", $"There is already an own template with this name:\n{other.Pattern}"), L.T("Ersetzen", "Replace"));
    }

    // ---------- Ziel beim Umbenennen ----------

    public static List<Choice> RenameModeChoices { get; } =
        [new(L.T("Im Quellordner umbenennen", "Rename in the source folder"), (int)RenameMode.InPlace),
         new(L.T("In einen Zielordner verschieben", "Move into a target folder"), (int)RenameMode.Move),
         new(L.T("In einen Zielordner kopieren (Quelle bleibt)", "Copy into a target folder (source stays)"), (int)RenameMode.Copy)];

    public int RenameModeValue
    {
        get => (int)Settings.RenameMode;
        set
        {
            Settings.RenameMode = (RenameMode)value;
            SaveSettings();
            OnPropertyChanged();
            OnPropertyChanged(nameof(RenameToFolder));
            if (RenameToFolder && Settings.RenameTargetFolder.Length == 0) PickRenameTarget();
            RefreshRename();
        }
    }

    public bool RenameToFolder => Settings.RenameMode != RenameMode.InPlace;

    public string RenameTargetText => Settings.RenameTargetFolder.Length > 0 ? Settings.RenameTargetFolder : L.T("Noch kein Zielordner gewählt", "No target folder chosen yet");

    private string? RenameTargetDir => RenameToFolder && Settings.RenameTargetFolder.Length > 0 ? Settings.RenameTargetFolder : null;

    [RelayCommand]
    private void PickRenameTarget()
    {
        if (App.Demo is not null) return;
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Zielordner fürs Umbenennen", "Target folder for renaming") };
        if (Settings.RenameTargetFolder.Length > 0 && Directory.Exists(Settings.RenameTargetFolder)) dlg.InitialDirectory = Settings.RenameTargetFolder;
        if (dlg.ShowDialog() != true) return;
        Settings.RenameTargetFolder = dlg.FolderName;
        SaveSettings();
        OnPropertyChanged(nameof(RenameTargetText));
        RefreshRename();
    }

    public bool RenameFolders
    {
        get => Settings.RenameFolders;
        set
        {
            Settings.RenameFolders = value;
            SaveSettings();
            OnPropertyChanged();
            RefreshRename();
        }
    }

    public string RenameModeText
    {
        get
        {
            var under = RenameTargetDir ?? (RenameSource.Root.Length > 0 ? RenameSource.Root : L.T("dem gewählten Ordner", "the chosen folder"));
            var what = Settings.RenameMode switch
            {
                RenameMode.Copy => L.T(" Die Dateien werden kopiert, die Quellen bleiben unverändert.", " The files are copied, the sources stay unchanged."),
                RenameMode.Move => L.T(" Die Dateien werden dorthin verschoben.", " The files are moved there."),
                _ => "",
            };
            return (Settings.RenameFolders
                       ? L.T($"Ordner nach dem Muster entstehen unter {under}.", $"Folders from the pattern are created below {under}.")
                       : RenameTargetDir is not null
                           ? L.T($"Nur der Dateiname kommt aus dem Muster (der Teil nach dem letzten /), alle Dateien direkt nach {under}.", $"Only the file name comes from the pattern (the part after the last /), all files directly into {under}.")
                           : L.T("Nur die Dateinamen ändern sich (der Teil nach dem letzten /), jede Datei bleibt in ihrem Ordner.", "Only the file names change (the part after the last /), every file stays in its folder."))
                   + what;
        }
    }

    [RelayCommand]
    private void InsertToken(string token) => RenamePattern += token == "/" ? "/" : "{" + token + "}";

    [RelayCommand]
    private void ResetPattern() => RenamePattern = Renamer.Localize(Renamer.DefaultPattern);

    public void RefreshRename()
    {
        RenameRows.Clear();
        PatternError = "";
        OnPropertyChanged(nameof(RenameModeText));
        var root = RenameSource.Root;
        if (root.Length == 0 || RenameSource.IsEmpty || (RenameToFolder && RenameTargetDir is null))
        {
            RenameSummary = RenameToFolder && RenameTargetDir is null && !RenameSource.IsEmpty
                ? L.T("Erst oben einen Zielordner wählen.", "Choose a target folder above first.")
                : L.T("Erst oben Ordner oder Dateien wählen.", "Choose folders or files above first.");
            OnPropertyChanged(nameof(CanRename));
            return;
        }
        try
        {
            var rowOf = RenameSource.Rows.ToDictionary(r => r.Info.Path, StringComparer.OrdinalIgnoreCase);
            var target = RenameTargetDir;
            foreach (var item in Renamer.Plan(rowOf.Values.Select(r => r.Info), root, RenamePattern, App.Demo is null ? null : _ => false, Settings.RenameFolders, target))
                RenameRows.Add(new RenameRow(item, root, rowOf[item.Old], target));
        }
        catch (FormatException ex)
        {
            PatternError = ex.Message;
        }
        UpdateRenameSummary();
    }

    /// <summary>Zahlen unten, nach jedem Haken neu (ohne die Liste neu aufzubauen, damit sie nicht nach oben springt).</summary>
    private void UpdateRenameSummary()
    {
        if (RenameSource.IsEmpty) return;
        var on = RenameRows.Where(r => r.Track.IsChecked).ToList();
        int ok = on.Count(r => r.Item.State == RenameState.Ok), conflict = on.Count(r => r.Item.State == RenameState.Conflict), off = RenameRows.Count - on.Count;
        RenameSummary = L.T($"{ok} Änderungen · {conflict} Konflikte · {on.Count - ok - conflict} unverändert", $"{ok} changes · {conflict} conflicts · {on.Count - ok - conflict} unchanged")
                        + (off > 0 ? L.T($" · {off} nicht markiert", $" · {off} not marked") : "");
        OnPropertyChanged(nameof(CanRename));
    }

    [RelayCommand]
    private async Task Rename()
    {
        if (!CanRename || App.Demo is not null || Waiting()) return;
        var errors = new List<string>();
        var items = RenameRows.Where(r => r.Track.IsChecked).Select(r => r.Item).ToList();
        var count = items.Count(i => i.State == RenameState.Ok);
        var mode = Settings.RenameMode;
        var target = RenameTargetDir;
        var (title, verb, done) = mode switch
        {
            RenameMode.Copy => (L.T($"{count} Dateien kopieren?", $"Copy {count} files?"), L.T("Kopieren", "Copy"), L.T("kopiert", "copied")),
            RenameMode.Move => (L.T($"{count} Dateien verschieben?", $"Move {count} files?"), L.T("Verschieben", "Move"), L.T("verschoben", "moved")),
            _ => (L.T($"{count} Dateien umbenennen?", $"Rename {count} files?"), L.T("Umbenennen", "Rename"), L.T("umbenannt", "renamed")),
        };
        if (!await Ask.YesAsync(title,
                L.T("Die Dateien bekommen die Namen aus der Spalte „Neu“. ", "The files get the names from the “New” column. ") + RenameModeText
                + L.T("\nKonflikte und nicht markierte bleiben, wie sie sind. „Rückgängig“ stellt alles wieder her (Kopien werden gelöscht), auch nach einem Neustart.",
                      "\nConflicts and unmarked files stay as they are. “Undo” restores everything (copies are deleted), even after a restart."),
                verb)) return;
        var root = RenameSource.Root;
        var copy = mode == RenameMode.Copy;
        var job = StartJob(title.TrimEnd('?'), SymbolRegular.Rename24);
        List<RenameMove> moves;
        try { moves = await Task.Run(() => Renamer.Apply(items, root, errors, copy, JobProgress(job))); }
        finally { job.End(); }
        if (!copy) Moved(moves, back: false);
        // ein Lauf ganz ohne Erfolg lässt das Rückgängig des vorigen stehen
        if (moves.Count > 0)
        {
            Renamer.SaveJournal(Store.RenameJournal, new Renamer.Journal(root, moves, target ?? "", copy));
            CanUndoRename = true;
        }
        RefreshRename();
        var n = moves.Count(m => Codecs.IsAudio(m.To));
        Show(errors.Count == 0
                ? L.T($"{n} Dateien {done}", $"{n} files {done}") + (target is null ? "." : L.T($" nach {target}.", $" to {target}."))
                : L.T($"Nur teilweise {done}: ", $"Only partly {done}: ") + string.Join("; ", errors.Take(3)),
            errors.Count == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
    }

    /// <summary>Stand aus einem Hintergrund-Thread („3 von 12“, Dateiname) auf die Karte bringen.</summary>
    private static IProgress<(int Done, int Total, string Name)> JobProgress(Job job) =>
        new Progress<(int Done, int Total, string Name)>(p => job.Update((double)p.Done / Math.Max(1, p.Total), L.T($"{p.Done} von {p.Total}", $"{p.Done} of {p.Total}"), p.Name));

    [RelayCommand]
    private async Task UndoRename()
    {
        if (Waiting() || Renamer.LoadJournal(Store.RenameJournal) is not { } j) return;
        var files = j.Moves.Count(m => Codecs.IsAudio(m.To));
        if (!await Ask.YesAsync(L.T("Letztes Umbenennen rückgängig machen?", "Undo the last rename?"),
                j.Copy ? L.T($"Die {files} Kopien in {j.Target} werden gelöscht, die Quellen bleiben.", $"The {files} copies in {j.Target} are deleted, the sources stay.")
                       : L.T($"{files} Dateien bekommen ihre alten Namen und Ordner zurück.", $"{files} files get their old names and folders back."),
                L.T("Rückgängig machen", "Undo"))) return;
        var errors = new List<string>();
        var job = StartJob(L.T("Mache das Umbenennen rückgängig", "Undoing the rename"), SymbolRegular.ArrowUndo24);
        List<RenameMove> left;
        try { left = await Task.Run(() => Renamer.Undo(j.Moves, j.CleanRoot, errors, j.Copy, JobProgress(job))); }
        finally { job.End(); }
        var n = j.Moves.Count(m => Codecs.IsAudio(m.To)) - left.Count(m => Codecs.IsAudio(m.To));
        if (!j.Copy) Moved([.. j.Moves.Except(left)], back: true);
        // was nicht zurückging (z. B. im Player offen), bleibt gemerkt und lässt sich nochmal rückgängig machen
        if (left.Count > 0) Renamer.SaveJournal(Store.RenameJournal, j with { Moves = left });
        else try { File.Delete(Store.RenameJournal); } catch (IOException) { }
        CanUndoRename = left.Count > 0;
        RefreshRename();
        Show(errors.Count == 0 ? L.T($"Rückgängig: {n} Dateien zurück.", $"Undone: {n} files back.")
                : L.T($"{n} zurück, nicht alles: ", $"{n} back, not all: ") + string.Join("; ", errors.Take(3)),
            errors.Count == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
    }

    // ---------- Konvertieren ----------

    public ObservableCollection<ConvertRow> ConvertRows { get; } = [];

    [ObservableProperty]
    private ConvertTarget _target;

    [ObservableProperty]
    private string _convertSummary = "";

    [ObservableProperty]
    private bool _converting;

    private CancellationTokenSource? _convertCts;

    public string TargetHint => Target switch
    {
        ConvertTarget.Opus => L.T($"Opus {Settings.OpusKbps} kbit/s: am kleinsten bei sehr guter Qualität, ideal fürs Handy.", $"Opus {Settings.OpusKbps} kbit/s: smallest at very good quality, ideal for phones."),
        ConvertTarget.Aac => L.T($"AAC {Settings.AacKbps} kbit/s in .m4a: läuft überall, auch auf Apple-Geräten.", $"AAC {Settings.AacKbps} kbit/s in .m4a: plays everywhere, Apple devices too."),
        ConvertTarget.Mp3 => (Settings.Mp3Kbps > 0 ? $"MP3 {Settings.Mp3Kbps} kbit/s" : $"MP3 V{Settings.Mp3Vbr}") + L.T(": für alte Geräte und Autoradios.", ": for old devices and car stereos."),
        ConvertTarget.Flac => L.T("FLAC: verlustfrei, etwa halb so groß wie WAV.", "FLAC: lossless, about half the size of WAV."),
        _ => L.T("WAV: unkomprimiert, für Schnittprogramme.", "WAV: uncompressed, for editing software."),
    };

    public string OutputText => Settings.OutputMode switch
    {
        OutputMode.SameFolder => L.T("Neben der Quelle, die Quelle bleibt erhalten.", "Next to the source, the source is kept."),
        OutputMode.Replace => L.T("Neben der Quelle; ist eine Datei fertig, wandert die alte in den Papierkorb (bei Fehlern bleibt sie). Auf USB-Sticks und Netzlaufwerken gibt es keinen Papierkorb: dort wird sie endgültig gelöscht.",
                                  "Next to the source; once a file is done, the old one goes to the recycle bin (on errors it stays). USB sticks and network drives have no recycle bin: there it is deleted permanently."),
        OutputMode.Folder when Settings.OutputFolder.Length > 0 => L.T($"In {Settings.OutputFolder}, mit denselben Unterordnern wie die Quelle. Die Quelle bleibt erhalten.",
                                                                        $"Into {Settings.OutputFolder}, with the same subfolders as the source. The source is kept."),
        OutputMode.Folder => L.T("Noch kein Zielordner gewählt.", "No target folder chosen yet."),
        _ => L.T($"Neben der Quelle im Unterordner „{Converter.Label(Target)}“, die Quelle bleibt erhalten.", $"Next to the source in the subfolder “{Converter.Label(Target)}”, the source is kept."),
    };

    partial void OnTargetChanged(ConvertTarget value)
    {
        Settings.Target = value;
        SaveSettings();
        RefreshConvert();
    }

    public void RefreshConvert()
    {
        if (Converting) return;
        ConvertRows.Clear();
        OnPropertyChanged(nameof(TargetHint));
        OnPropertyChanged(nameof(OutputText));
        var root = ConvertSource.Root;
        // zwei Quellen mit demselben Ziel (Song.flac und Song.wav): nur die erste wird umgewandelt, die zweite heißt „Ziel vorhanden“
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Func<string, bool> onDisk = App.Demo is null ? File.Exists : _ => false;
        foreach (var r in ConvertSource.Rows)
        {
            var plan = Converter.Plan(r.Info, Target, Settings, root.Length > 0 ? root : null, p => taken.Contains(Path.GetFullPath(p)) || onDisk(p));
            if (plan.Action != ConvertAction.Skip) taken.Add(Path.GetFullPath(plan.Target));
            ConvertRows.Add(new ConvertRow(plan, r));
        }
        UpdateConvertSummary();
    }

    private void UpdateConvertSummary()
    {
        var on = ConvertRows.Where(r => r.Track.IsChecked).ToList();
        int work = on.Count(r => r.Plan.Action != ConvertAction.Skip), off = ConvertRows.Count - on.Count;
        var todo = on.Where(r => r.Plan.Action != ConvertAction.Skip).ToList();
        long src = todo.Sum(r => r.Plan.Source.Size), est = todo.Sum(r => Converter.EstimateBytes(r.Plan, Settings));
        ConvertSummary = ConvertSource.IsEmpty ? L.T("Erst oben Ordner oder Dateien wählen.", "Choose folders or files above first.")
            : L.T($"{work} werden umgewandelt · {on.Count - work} übersprungen", $"{work} will be converted · {on.Count - work} skipped")
              + (off > 0 ? L.T($" · {off} nicht markiert", $" · {off} not marked") : "")
              + (src > 0 && est > 0 ? L.T($" · etwa {Fmt(src)} → {Fmt(est)}", $" · about {Fmt(src)} → {Fmt(est)}") : "");
        StartConvertCommand.NotifyCanExecuteChanged();
    }

    private bool CanStartConvert() => !Converting && ConvertRows.Any(r => r.Track.IsChecked && r.Plan.Action != ConvertAction.Skip);

    [RelayCommand(CanExecute = nameof(CanStartConvert))]
    private async Task StartConvert()
    {
        if (App.Demo is not null || Waiting()) return;
        var jobs = ConvertRows.Where(r => r.Track.IsChecked && r.Plan.Action != ConvertAction.Skip).ToList();
        var replace = Settings.OutputMode == OutputMode.Replace;
        if (Settings.OutputMode == OutputMode.Folder && Settings.OutputFolder.Length == 0)
        {
            Show(L.T("Erst einen Zielordner wählen.", "Choose a target folder first."), InfoBarSeverity.Warning);
            return;
        }
        // USB-Sticks und Netzlaufwerke haben keinen Papierkorb: Windows löscht dort endgültig, das muss vorher klar sein
        var noBin = replace ? jobs.Count(r => !HasRecycleBin(r.Plan.Source.Path)) : 0;
        if (!await Ask.YesAsync(L.T($"{jobs.Count} Dateien umwandeln?", $"Convert {jobs.Count} files?"),
                TargetHint + "\n" + L.T("Ziel: ", "Target: ") + OutputText + L.T("\nEine schon vorhandene Zieldatei wird nicht überschrieben.", "\nAn existing target file is not overwritten.")
                + (noBin > 0 ? L.T($"\n\nAchtung: {noBin} Quellen liegen auf einem Laufwerk ohne Papierkorb (USB-Stick, Netzlaufwerk). Sie werden nach dem Umwandeln ENDGÜLTIG gelöscht.",
                                   $"\n\nCaution: {noBin} sources are on a drive without a recycle bin (USB stick, network drive). They are deleted PERMANENTLY after converting.") : ""),
                noBin > 0 ? L.T("Umwandeln und endgültig löschen", "Convert and delete permanently")
                : replace ? L.T("Umwandeln und ersetzen", "Convert and replace") : L.T("Umwandeln", "Convert"))) return;
        _convertCts = new CancellationTokenSource();
        var ct = _convertCts.Token;
        Converting = true;
        StartConvertCommand.NotifyCanExecuteChanged();
        int done = 0, failed = 0;
        long before = 0, after = 0;
        var target = Target;
        var gate = new SemaphoreSlim(Settings.Parallel);
        // Fortschritt nach Spieldauer (lange Titel dauern länger), dazu Zeiten, Tempo und was gerade läuft; jede Sekunde neu.
        double Weight(ConvertRow r) => Math.Max(1, r.Plan.Source.Duration.TotalSeconds);
        var total = jobs.Sum(Weight);
        double doneSec = 0;
        var eta = new Eta();
        var running = new ConcurrentDictionary<ConvertRow, byte>();
        var job = StartJob(L.T($"Wandle {jobs.Count} Dateien nach {Converter.Label(target)} um", $"Converting {jobs.Count} files to {Converter.Label(target)}"), SymbolRegular.ArrowSwap24, _convertCts.Cancel);
        var replaced = new ConcurrentBag<(ConvertRow Row, string Old, string New)>();
        void Tick()
        {
            var secs = (DateTime.Now - eta.Start).TotalSeconds;
            job.SetExtra(L.T("Tempo", "Speed"), secs > 1 && doneSec > 0 ? L.T($"{doneSec / secs:0.#}× Echtzeit", $"{doneSec / secs:0.#}× real time") : "…");
            job.Update(doneSec / total, L.T($"{done} von {jobs.Count}", $"{done} of {jobs.Count}") + (failed > 0 ? L.T($" · {failed} Fehler", $" · {failed} errors") : ""),
                string.Join(", ", running.Keys.Select(r => r.Name)));
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Tick();
        timer.Start();
        Tick();
        try
        {
            await Task.WhenAll(jobs.Select(async row =>
            {
                await gate.WaitAsync(ct);
                try
                {
                    row.State = L.T("läuft …", "running …");
                    row.Tone = "Info";
                    running[row] = 0;
                    Tick();
                    var r = await Converter.RunAsync(row.Plan, target, Settings, ct);
                    running.TryRemove(row, out _);
                    Interlocked.Increment(ref done);
                    doneSec += Weight(row);
                    if (r.Ok && replace && r.Error is null) replaced.Add((row, row.Plan.Source.Path, row.Plan.Target));
                    if (r.Ok)
                    {
                        Interlocked.Add(ref before, r.SizeBefore);
                        Interlocked.Add(ref after, r.SizeAfter);
                        row.State = (r.SizeBefore > 0 ? $"{(r.SizeAfter - r.SizeBefore) * 100 / r.SizeBefore:+0;−0} %" : L.T("fertig", "done")) + (r.Error is null ? "" : " · " + r.Error);
                        row.Tone = r.Error is null ? "Ok" : "Warn";
                    }
                    else
                    {
                        Interlocked.Increment(ref failed);
                        row.State = L.T("Fehler: ", "Error: ") + r.Error;
                        row.Tone = "Error";
                    }
                    Tick();
                }
                finally
                {
                    gate.Release();
                }
            }));
            var gone = Replace(replaced);
            Show(L.T($"Fertig: {done - failed} umgewandelt", $"Done: {done - failed} converted")
                 + (failed > 0 ? L.T($", {failed} Fehler", $", {failed} errors") : "")
                 + (before > 0 ? $", {Fmt(before)} → {Fmt(after)}" : "")
                 + (before > after && after > 0 ? L.T($" ({Fmt(before - after)} gespart)", $" ({Fmt(before - after)} saved)") : "")
                 + L.T($" in {Eta.Clock(DateTime.Now - eta.Start)}", $" in {Eta.Clock(DateTime.Now - eta.Start)}")
                 + (replace ? L.T($". {gone} alte Dateien entfernt", $". {gone} old files removed") + (noBin > 0 ? L.T($" ({noBin} davon endgültig).", $" ({noBin} of them permanently).") : L.T(" (Papierkorb).", " (recycle bin).")) : "."),
                failed > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success);
        }
        catch (OperationCanceledException)
        {
            foreach (var row in jobs.Where(r => r.Tone is "Info" or "Neutral" or "Accent"))
            {
                row.State = L.T("abgebrochen", "cancelled");
                row.Tone = "Neutral";
            }
            var gone = Replace(replaced);
            Show(L.T($"Abgebrochen nach {done} Dateien.", $"Cancelled after {done} files.") + (replace ? L.T($" {gone} alte Dateien entfernt.", $" {gone} old files removed.") : ""), InfoBarSeverity.Warning);
        }
        finally
        {
            timer.Stop();
            job.End();
            Converting = false;
            StartConvertCommand.NotifyCanExecuteChanged();
            InstallIfAutomatic();
        }
    }

    [RelayCommand]
    private void CancelConvert() => _convertCts?.Cancel();

    /// <summary>Nur feste Laufwerke haben einen Papierkorb; Wechseldatenträger, Netzlaufwerke und UNC-Pfade nicht.</summary>
    internal static bool HasRecycleBin(string path)
    {
        try { return Path.GetPathRoot(Path.GetFullPath(path)) is { Length: > 0 } root && !root.StartsWith(@"\\") && new DriveInfo(root).DriveType == DriveType.Fixed; }
        catch (Exception ex) when (ex is ArgumentException or IOException) { return false; }
    }

    /// <summary>„Quelle ersetzen“: alte Dateien in den Papierkorb, überall die neue Datei zeigen. Gibt zurück, wie viele weg sind.</summary>
    private int Replace(IEnumerable<(ConvertRow Row, string Old, string New)> replaced)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (row, old, neu) in replaced)
        {
            try
            {
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(old, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                row.State += L.T(" · alte Datei blieb: ", " · old file stayed: ") + ex.Message;
                row.Tone = "Warn";
                continue;
            }
            map[old] = neu;
            Refresh(row.Track, neu);
            row.State += L.T(" · ersetzt", " · replaced");
        }
        RenameSource.Moved(map);
        ConvertSource.Moved(map);
        return map.Count;
    }
}
