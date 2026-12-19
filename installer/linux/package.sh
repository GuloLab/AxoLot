#!/bin/bash
# Fabrique le .deb, le .rpm et l'archive portable à partir du dossier publié. Appelé par installer/build-linux.ps1.
# Usage : package.sh <dossier publié> <version> <dossier de sortie>. Exige dpkg-deb et rpmbuild.
set -euo pipefail
published=$1 version=$2 out=$3
here=$(cd "$(dirname "$0")" && pwd) repo=$(cd "$(dirname "$0")/../.." && pwd)
# « ~ » classe la bêta avant la version finale, chez dpkg comme chez rpm.
package_version=${version/-/\~}
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
export SOURCE_DATE_EPOCH=$(git -c safe.directory='*' -C "$repo" log -1 --format=%ct 2>/dev/null || date +%s)

# --- Arborescence commune
tree=$work/tree lib=$work/tree/usr/lib/axolot
mkdir -p "$lib" "$tree/usr/bin" "$tree/usr/share/applications" "$tree/usr/share/icons/hicolor/256x256/apps" "$tree/usr/share/polkit-1/actions" "$tree/usr/share/doc/axolot"
cp -r "$published"/. "$lib"
find "$tree" -type d -exec chmod 755 {} +
find "$tree" -type f -exec chmod 644 {} +
for app in AxoLot AxoCare AxoPulse; do
    name=${app,,}
    chmod 755 "$lib/$app"
    ln -s ../lib/axolot/$app "$tree/usr/bin/$name"
    install -m 644 "$here/$name.desktop" "$tree/usr/share/applications/"
    install -m 644 "$repo/docs/brand/logos/$name-mark-256.png" "$tree/usr/share/icons/hicolor/256x256/apps/$name.png"
done
install -m 644 "$here/axolot.policy" "$tree/usr/share/polkit-1/actions/"
mkdir -p "$out"

# --- Archive portable
cp -r "$lib" "$work/AxoLot"
tar -C "$work" --owner=0 --group=0 --sort=name -czf "$out/AxoLot-$version-linux-x64.tar.gz" AxoLot

# --- rpm. Les bibliothèques de .NET restent privées : elles ne sont ni annoncées, ni retouchées.
mkdir -p "$work/rpm"
sed "s/@VERSION@/$package_version/; s#@TREE@#$tree#" "$here/axolot.spec" > "$work/axolot.spec"
rpmbuild -bb --quiet --target x86_64 --define "_topdir $work/rpm" --define "_rpmdir $work/rpm" "$work/axolot.spec"
cp "$work"/rpm/x86_64/*.rpm "$out/axolot-$version-1.x86_64.rpm" # GitHub remplacerait « ~ » dans le nom du fichier

# --- deb
mkdir "$tree/DEBIAN"
cp "$repo/docs/LICENCES.txt" "$tree/usr/share/doc/axolot/copyright"
chmod 644 "$tree/usr/share/doc/axolot/copyright"
sed "s/@VERSION@/$package_version/; s/@SIZE@/$(du -sk --exclude=DEBIAN "$tree" | cut -f1)/" "$here/control" > "$tree/DEBIAN/control"
install -m 755 "$here/prerm" "$tree/DEBIAN/prerm"
(cd "$tree" && find usr -type f -print0 | sort -z | xargs -0 md5sum > DEBIAN/md5sums)
chmod 644 "$tree/DEBIAN/control" "$tree/DEBIAN/md5sums"
dpkg-deb --root-owner-group -Zxz --build "$tree" "$out/axolot_${version}_amd64.deb" > /dev/null
