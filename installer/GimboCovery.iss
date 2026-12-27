; Gimbo Covery Setup (Inno Setup 6): iscc /DAppVersion=X.Y.Z /DSourceDir=..\publish installer\GimboCovery.iss
; Nach "Programme" mit Adminrechten: die App läuft immer als Administrator und tauscht beim Update ihre EXE selbst aus.
; AppId nie ändern (Updates).

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish"
#endif
#define AppName "Gimbo Covery"
#define AppExe "Gimbo Covery.exe"
#define RepoUrl "https://github.com/Hiarni/Gimbo-Covery"
; Versionsinfo der Setup-EXE braucht Zahlen: Zusatz wie "-beta" abschneiden
#if Pos("-", AppVersion) > 0
  #define NumVersion Copy(AppVersion, 1, Pos("-", AppVersion) - 1)
#else
  #define NumVersion AppVersion
#endif

[Setup]
AppId={{75A89F7C-1CC6-4609-8A55-E4E414F1069E}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Hiarni
AppPublisherURL=https://github.com/Hiarni
AppSupportURL={#RepoUrl}/issues
AppUpdatesURL={#RepoUrl}/releases
AppCopyright=Copyright (c) 2026 Hiarni
VersionInfoVersion={#NumVersion}
VersionInfoProductVersion={#NumVersion}
VersionInfoProductTextVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} Setup
VersionInfoCompany=Hiarni
PrivilegesRequired=admin
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
WizardImageFile=installerWizard.bmp
WizardSmallImageFile=installerWizardSmall.bmp
SetupIconFile=..\app\src\GimboCovery.App\Assets\GimboCovery.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
LicenseFile=..\LICENSE
OutputDir=..\setup-out
OutputBaseFilename=Gimbo-Covery-Setup
Compression=lzma2/max
SolidCompression=yes
; Restart Manager schließt eine laufende Gimbo Covery (sie speichert dabei ihre Einstellungen)
CloseApplications=force
RestartApplications=no
ShowLanguageDialog=auto
LanguageDetectionMethod=uilanguage

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent runascurrentuser

[UninstallRun]
; ein laufender adb-Server sperrt seinen Ordner
Filename: "{commonpf64}\{#AppName}\platform-tools\adb.exe"; Parameters: "kill-server"; Flags: runhidden skipifdoesntexist; RunOnceId: "adb"

[Code]
{ im Infobereich laufend blieben EXE und Laufzeit gesperrt zurück }
function InitializeUninstall(): Boolean;
begin
  Result := True;
  while Result and CheckForMutexes('Local\GimboCovery.Instanz') do
    Result := SuppressibleMsgBox(FmtMessage(SetupMessage(msgUninstallAppRunningError), ['{#AppName}']), mbError, MB_OKCANCEL, IDCANCEL) = IDOK;
end;

[UninstallDelete]
; Reste eines Updates aus der App (AppUpdate.cs)
Type: files; Name: "{app}\{#AppExe}.old"
Type: files; Name: "{app}\{#AppExe}.new"
Type: files; Name: "{app}\.gimbo-update-*"
; entpackte DLLs (Program.cs) und adb (Adb.cs), auch bei Installation an anderem Ort
Type: filesandordirs; Name: "{commonpf64}\{#AppName}\Laufzeit"
Type: filesandordirs; Name: "{commonpf64}\{#AppName}\platform-tools"
Type: dirifempty; Name: "{commonpf64}\{#AppName}"
