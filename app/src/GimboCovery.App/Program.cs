using System.Diagnostics;
using System.Runtime.CompilerServices;
using GimboCovery.Core.Util;

namespace GimboCovery.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Die Einzeldatei-EXE entpackt ihre DLLs sonst nach %TEMP%, wo jedes Programm des Kontos eine unterschieben könnte.
        // Darum einmal neu starten, bevor eine davon geladen ist, und in einen Ordner entpacken, den nur Administratoren ändern dürfen.
        bool singleFile = string.IsNullOrEmpty(typeof(Program).Assembly.Location);
        if (SafeFolder.NeedsRelaunch(singleFile, Environment.GetEnvironmentVariable(SafeFolder.ExtractVar)) && Environment.ProcessPath is { } exe)
        {
            Directory.CreateDirectory(SafeFolder.Runtime);
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            psi.Environment[SafeFolder.ExtractVar] = SafeFolder.Runtime;
            using var child = Process.Start(psi);
            child?.WaitForExit();
            return child?.ExitCode ?? 1;
        }
        return Run();
    }

    // eigene Methode: Main darf WPF nicht berühren, solange noch neu gestartet wird
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run()
    {
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
