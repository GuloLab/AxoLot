# Construit le .deb, le .rpm et l'archive portable de Linux, depuis Windows.
# Exige le SDK .NET 10 et une distribution WSL avec dpkg-deb et rpmbuild (Ubuntu : apt install rpm).
param([string]$Distribution = 'AxoLot-Ubuntu')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$published = "$root\artifacts\linux\paquet"
[xml]$props = Get-Content "$root\src\AppsLinux\Directory.Build.props"
$version = "$($props.Project.PropertyGroup.Version)".Trim()

if (Test-Path $published) { Remove-Item $published -Recurse }
foreach ($app in 'AxoLot', 'AxoCare', 'AxoPulse') {
    # Un seul dossier, une seule copie de .NET pour les trois programmes.
    dotnet publish "$root\src\AppsLinux\$app\$app.csproj" -c Release -o $published -p:PublishSingleFile=false -v quiet --nologo
    if ($LASTEXITCODE) { throw "Publication de $app impossible" }
}

function ConvertTo-Wsl($path) { '/mnt/' + $path.Substring(0, 1).ToLower() + $path.Substring(2).Replace('\', '/') }
$out = "$root\artifacts\linux\livraison"
if (Test-Path $out) { Remove-Item $out -Recurse }
wsl -d $Distribution -- bash "$(ConvertTo-Wsl $PSScriptRoot)/linux/package.sh" (ConvertTo-Wsl $published) $version (ConvertTo-Wsl $out)
if ($LASTEXITCODE) { throw 'Paquets impossibles' }
Get-ChildItem $out -File | Select-Object Name, @{ n = 'Mo'; e = { [math]::Round($_.Length / 1MB, 1) } }
Get-ChildItem $out -File | Get-FileHash | ForEach-Object { "$($_.Hash.ToLower())  $(Split-Path $_.Path -Leaf)" } | Set-Content "$out\SHA256SUMS.txt" -Encoding ascii
