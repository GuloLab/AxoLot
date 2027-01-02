# Compile AxoLotAdmin.exe avec les Build Tools de Microsoft (outils C++), trouvés par vswhere.
param([Parameter(Mandatory)][string]$Out, [Parameter(Mandatory)][version]$Version)
$ErrorActionPreference = 'Stop'
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = if (Test-Path $vswhere) { & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath }
if (-not $vs) { throw "Outils C++ de Microsoft introuvables : installer Microsoft.VisualStudio.BuildTools avec la charge VCTools." }
$obj = Join-Path (Split-Path $Out) 'AxoLotAdmin.obj'
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
# Nom, version et éditeur, lisibles dans les propriétés du fichier : ce programme demande les droits admin, il ne doit pas être anonyme.
$rc = Join-Path (Split-Path $Out) 'AxoLotAdmin.rc'
$number = "$($Version.Major),$($Version.Minor),$($Version.Build),0"
@"
1 VERSIONINFO FILEVERSION $number PRODUCTVERSION $number FILEOS 0x4 FILETYPE 0x1
{
  BLOCK "StringFileInfo" { BLOCK "000004B0" {
    VALUE "CompanyName", "GuloLab"
    VALUE "FileDescription", "AxoLot (administration)"
    VALUE "FileVersion", "$Version"
    VALUE "LegalCopyright", "GuloLab, GNU GPL v3"
    VALUE "OriginalFilename", "AxoLotAdmin.exe"
    VALUE "ProductName", "AxoLot"
    VALUE "ProductVersion", "$Version"
  } }
  BLOCK "VarFileInfo" { VALUE "Translation", 0, 1200 }
}
"@ | Set-Content $rc -Encoding ascii
# /MT : aucune bibliothèque C à charger depuis le dossier de l'exe. /guard:cf et /CETCOMPAT : protections contre le détournement du flot d'exécution.
$flags = "/nologo /W4 /WX /O2 /MT /GS /sdl /guard:cf /DUNICODE /D_UNICODE"
$link = "/SUBSYSTEM:WINDOWS /ENTRY:wmainCRTStartup /DYNAMICBASE /HIGHENTROPYVA /NXCOMPAT /CETCOMPAT /guard:cf shell32.lib ole32.lib"
cmd /c "`"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul && rc /nologo `"$rc`" && cl $flags `"$PSScriptRoot\AxoLotAdmin.c`" /Fo`"$obj`" /Fe`"$Out`" /link $link `"$([IO.Path]::ChangeExtension($rc, 'res'))`""
if ($LASTEXITCODE) { throw "Compilation d'AxoLotAdmin impossible" }
