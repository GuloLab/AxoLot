# Construit artifacts\AxoKit (les trois exe), la version portable et, si Inno Setup est installé, l'installateur.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = "$root\artifacts\AxoKit"
[xml]$props = Get-Content "$root\Directory.Build.props"
$version = "$($props.Project.PropertyGroup.Version)".Trim()

if (Test-Path $out) { Remove-Item $out -Recurse }
foreach ($app in 'AxoKit', 'AxoCare', 'AxoPulse') {
    dotnet publish "$root\src\Apps\$app\$app.csproj" -c Release -o $out -v quiet --nologo
    if ($LASTEXITCODE) { throw "Publication de $app impossible" }
}

$zip = "$root\artifacts\AxoKit-$version-portable.zip"
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($out, $zip, 'Optimal', $true)

$iscc = "$env:ProgramFiles\Inno Setup 7\ISCC.exe"
if (Test-Path $iscc) {
    & $iscc /Qp "/DVersion=$version" "$PSScriptRoot\AxoKit.iss"
    if ($LASTEXITCODE) { throw "Installateur impossible" }
} else { Write-Warning "Inno Setup 7 absent : installateur non construit." }
Get-ChildItem "$root\artifacts" -File | Select-Object Name, @{ n = 'Mo'; e = { [math]::Round($_.Length / 1MB, 1) } }
