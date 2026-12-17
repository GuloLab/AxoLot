; Inno Setup 7. Construit par build.ps1, qui fournit Version.
[Setup]
AppId={{BFAD5602-66B0-4612-B76B-C0E37A814C9F}
AppName=AxoKit
UninstallDisplayName=AxoKit
AppVersion={#Version}
VersionInfoVersion={#Version}
DefaultDirName={autopf}\AxoKit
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
OutputBaseFilename=AxoKit-{#Version}-installation
SetupIconFile=..\src\AxoKit.UI\Icons\AxoKit.ico
UninstallDisplayIcon={app}\AxoKit.exe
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

[Messages]
fr.ConfirmUninstall=Désinstaller %1 ?%n%nLes réglages, l'historique et les fichiers en quarantaine restent sur ce PC, dans AppData\Local\AxoKit et ProgramData\AxoKit. Pour récupérer ou purger des fichiers, réponds Non et ouvre d'abord l'historique d'AxoKit.

[Tasks]
Name: "desktop"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "AxoKit\*"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\AxoKit"; Filename: "{app}\AxoKit.exe"
Name: "{autoprograms}\AxoCare"; Filename: "{app}\AxoCare.exe"
Name: "{autoprograms}\AxoPulse"; Filename: "{app}\AxoPulse.exe"
Name: "{autodesktop}\AxoKit"; Filename: "{app}\AxoKit.exe"; Tasks: desktop

[Run]
Filename: "{app}\AxoKit.exe"; Description: "{cm:LaunchProgram,AxoKit}"; Flags: nowait postinstall skipifsilent runasoriginaluser
