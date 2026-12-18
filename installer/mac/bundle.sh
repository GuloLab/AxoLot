#!/bin/bash
# Fabrique AxoPulse.app et son image disque, sur un Mac. Usage : bundle.sh <arm64|x64>
# Signature « ad hoc » : elle suffit à lancer l'application, pas à éviter l'avertissement de macOS au premier lancement.
set -euo pipefail
cd "$(dirname "$0")/../.."
arch=$1
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/AppsMac/Directory.Build.props)
out=artifacts/mac; stage=$out/$arch; app=$stage/AxoPulse.app
rm -rf "$stage"; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
dotnet publish src/AppsMac/AxoPulse -c Release -r "osx-$arch" -o "$app/Contents/MacOS" -v quiet --nologo
cp docs/LICENCES.txt "$app/Contents/Resources/"

icons=$(mktemp -d)/AxoPulse.iconset; mkdir "$icons"
for size in 16 32 128 256 512; do
    sips -z $size $size docs/brand/logos/axopulse-mark.png --out "$icons/icon_${size}x$size.png" > /dev/null
    sips -z $((size * 2)) $((size * 2)) docs/brand/logos/axopulse-mark.png --out "$icons/icon_${size}x$size@2x.png" > /dev/null
done
iconutil -c icns "$icons" -o "$app/Contents/Resources/AxoPulse.icns"

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>AxoPulse</string>
<key>CFBundleDisplayName</key><string>AxoPulse</string>
<key>CFBundleIdentifier</key><string>axolot.axopulse</string>
<key>CFBundleExecutable</key><string>AxoPulse</string>
<key>CFBundleIconFile</key><string>AxoPulse</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>${version%%-*}</string>
<key>CFBundleVersion</key><string>${version%%-*}</string>
<key>CFBundleDevelopmentRegion</key><string>fr</string>
<key>CFBundleLocalizations</key><array><string>fr</string><string>en</string></array>
<key>LSMinimumSystemVersion</key><string>15.0</string>
<key>LSApplicationCategoryType</key><string>public.app-category.utilities</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
plutil -lint -s "$app/Contents/Info.plist"
for library in "$app"/Contents/MacOS/*.dylib; do codesign --force -s - "$library"; done
codesign --force -s - "$app"
codesign --verify --strict --verbose=1 "$app"

ln -s /Applications "$stage/Applications"
hdiutil create -quiet -ov -fs HFS+ -format UDZO -volname AxoPulse -srcfolder "$stage" "$out/AxoPulse-$version-macos-$arch.dmg"
