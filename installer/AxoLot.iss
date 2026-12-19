; Inno Setup 7. Construit par build.ps1, qui fournit Version.
[Setup]
AppId={{BFAD5602-66B0-4612-B76B-C0E37A814C9F}
AppName=AxoLot
UninstallDisplayName=AxoLot
AppVersion={#Version}
VersionInfoVersion={#Version}
DefaultDirName={autopf}\AxoLot
; Dossier imposé : Program Files n'est modifiable que par un administrateur, ce qui protège l'exe lancé avec l'UAC.
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
SourceDir=..\artifacts
OutputDir=.
OutputBaseFilename=AxoLot-{#Version}-installation
SetupIconFile=..\src\AxoLot.UI\Icons\AxoLot.ico
UninstallDisplayIcon={app}\AxoLot.exe
; Les trois exe contiennent le même .NET : un dictionnaire plus grand qu'un exe ne le stocke qu'une fois.
SolidCompression=yes
Compression=lzma2/max
LZMADictionarySize=131072
LZMAUseSeparateProcess=yes
WizardStyle=modern dark
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Messages]
fr.ConfirmUninstall=Désinstaller %1 ?%n%nLes réglages, l'historique et les fichiers en quarantaine restent sur ce PC, dans AppData\Local\AxoLot et ProgramData\AxoLot. Pour récupérer ou purger des fichiers, réponds Non et ouvre d'abord l'historique d'AxoLot.
en.ConfirmUninstall=Uninstall %1?%n%nSettings, history and quarantined files stay on this PC, in AppData\Local\AxoLot and ProgramData\AxoLot. To recover or purge files, answer No and open AxoLot's history first.

[Tasks]
Name: "desktop"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "AxoLot\*"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; Livrées jusqu'à la 0.6, inutiles sous Windows.
Type: files; Name: "{app}\MonoPosixHelper.dll"
Type: files; Name: "{app}\libMonoPosixHelper.dll"

[Icons]
Name: "{autoprograms}\AxoLot"; Filename: "{app}\AxoLot.exe"
Name: "{autoprograms}\AxoCare"; Filename: "{app}\AxoCare.exe"
Name: "{autoprograms}\AxoPulse"; Filename: "{app}\AxoPulse.exe"
Name: "{autodesktop}\AxoLot"; Filename: "{app}\AxoLot.exe"; Tasks: desktop

[Run]
Filename: "{app}\AxoLot.exe"; Description: "{cm:LaunchProgram,AxoLot}"; Flags: nowait postinstall skipifsilent runasoriginaluser
; Mise à jour lancée depuis AxoLot : il se rouvre, sans droits.
Filename: "{app}\{param:reopen|AxoLot}.exe"; Flags: nowait runasoriginaluser; Check: Reopens

[UninstallRun]
; L'analyse planifiée lancerait un exe disparu.
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""AxoLot - analyse"" /F"; Flags: runhidden; RunOnceId: "Analyse"

[Code]
function Reopens: Boolean;
var
  App: String;
begin
  App := ExpandConstant('{param:reopen|}');
  Result := WizardSilent and ((App = 'AxoLot') or (App = 'AxoCare'));
end;
