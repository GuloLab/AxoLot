# Compile AxoLotAdmin.exe avec les Build Tools de Microsoft (outils C++), trouvés par vswhere.
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = if (Test-Path $vswhere) { & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath }
if (-not $vs) { throw "Outils C++ de Microsoft introuvables : installer Microsoft.VisualStudio.BuildTools avec la charge VCTools." }
$obj = Join-Path (Split-Path $Out) 'AxoLotAdmin.obj'
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
# /MT : aucune bibliothèque C à charger depuis le dossier de l'exe. /guard:cf et /CETCOMPAT : protections contre le détournement du flot d'exécution.
$flags = "/nologo /W4 /WX /O2 /MT /GS /sdl /guard:cf /DUNICODE /D_UNICODE"
$link = "/SUBSYSTEM:WINDOWS /ENTRY:wmainCRTStartup /DYNAMICBASE /HIGHENTROPYVA /NXCOMPAT /CETCOMPAT /guard:cf shell32.lib ole32.lib"
cmd /c "`"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul && cl $flags `"$PSScriptRoot\AxoLotAdmin.c`" /Fo`"$obj`" /Fe`"$Out`" /link $link"
if ($LASTEXITCODE) { throw "Compilation d'AxoLotAdmin impossible" }
