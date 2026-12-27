using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GimboCovery.Core.Util;

/// <summary>Eingebettete Windows-Signatur (Authenticode) einer EXE oder DLL.</summary>
internal static unsafe class Signature
{
    /// <summary>Unverändert und von <paramref name="organization"/> signiert.</summary>
    public static bool IsFrom(string file, string organization)
    {
        if (!Intact(file)) return false;
        try
        {
#pragma warning disable SYSLIB0057 // X509CertificateLoader liest keine Signaturen aus EXE-Dateien
            using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(file));
            var embedded = new X509Certificate2Collection();
            embedded.Import(file);
#pragma warning restore SYSLIB0057
            if (!cert.SubjectName.EnumerateRelativeDistinguishedNames()
                .Any(n => !n.HasMultipleElements && n.GetSingleElementType().Value == "2.5.4.10" && n.GetSingleElementValue() == organization)) return false;
            // Stammzertifikate nur aus dem Speicher des Rechners: in den des Kontos kann jedes Programm ohne Adminrechte eines legen
            using var chain = new X509Chain(useMachineContext: true);
            chain.ChainPolicy.ExtraStore.AddRange(embedded);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.IgnoreNotTimeValid; // den Zeitstempel hat Intact schon geprüft
            return chain.Build(cert);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static bool Intact(string file)
    {
        fixed (char* path = Path.GetFullPath(file))
        {
            var info = new FileInfoW { Size = (uint)sizeof(FileInfoW), Path = path };
            var data = new TrustData { Size = (uint)sizeof(TrustData), UiChoice = 2, UnionChoice = 1, File = &info }; // ohne Fenster, Datei
            var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            return WinVerifyTrust(-1, &action, &data) == 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoW
    {
        public uint Size;
        public char* Path;
        public nint Handle;
        public Guid* KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public nint PolicyData, SipData;
        public uint UiChoice, Revocation, UnionChoice;
        public FileInfoW* File;
        public uint StateAction;
        public nint StateData, UrlReference;
        public uint Flags, UiContext;
        public nint SignatureSettings;
    }

    [DllImport("wintrust.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int WinVerifyTrust(nint window, Guid* action, TrustData* data);
}
