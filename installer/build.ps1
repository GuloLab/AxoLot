# Construit artifacts\AxoLot (les trois programmes, natifs), la version portable et, si Inno Setup est installé, l'installateur.
# Exige le SDK .NET 10 et les Build Tools Microsoft (outils C++ x64) pour les programmes et AxoLotAdmin.exe.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = "$root\artifacts\AxoLot"
[xml]$props = Get-Content "$root\Directory.Build.props"
$version = "$($props.Project.PropertyGroup.Version)".Trim()

if (Test-Path $out) { Remove-Item $out -Recurse }
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer" # .NET y cherche vswhere.exe pour trouver les outils C++
foreach ($app in 'AxoLot', 'AxoCare', 'AxoPulse') {
    dotnet publish "$root\src\Apps\$app\$app.csproj" -c Release -o $out -v quiet --nologo
    if ($LASTEXITCODE) { throw "Publication de $app impossible" }
}

$zip = "$root\artifacts\AxoLot-$version-portable.zip"
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($out, $zip, 'Optimal', $true)

$iscc = "$env:ProgramFiles\Inno Setup 7\ISCC.exe"
if (Test-Path $iscc) {
    & $iscc /Qp "/DVersion=$version" "$PSScriptRoot\AxoLot.iss"
    if ($LASTEXITCODE) { throw "Installateur impossible" }
} else { Write-Warning "Inno Setup 7 absent : installateur non construit." }
Get-ChildItem "$root\artifacts" -File | Select-Object Name, @{ n = 'Mo'; e = { [math]::Round($_.Length / 1MB, 1) } }
# Les empreintes, au format de sha256sum
Get-ChildItem "$root\artifacts" -File -Filter "AxoLot-$version-*" | Get-FileHash | ForEach-Object { "$($_.Hash.ToLower())  $(Split-Path $_.Path -Leaf)" } | Set-Content "$root\artifacts\SHA256SUMS.txt" -Encoding ascii
