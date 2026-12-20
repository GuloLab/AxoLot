#!/bin/bash
# « preparer » installe les outils et systemd ; sans argument, dans ce conteneur démarré par systemd, dont AxoLot a besoin :
# tests, mise à jour depuis la version publiée, ouverture des trois programmes et retrait. Dans un conteneur jetable seulement : voir .github/workflows/linux.yml.
set -uo pipefail
[ -d /depot ] && [ -e /.dockerenv ] || { echo "Conteneur jetable seulement"; exit 1; }
failed=0
check() { if [ "$2" = "$3" ]; then echo "OK $1"; else echo "ECHEC $1 : « $2 » au lieu de « $3 »"; failed=1; fi; }
. /etc/os-release; echo "== $PRETTY_NAME"

if command -v apt-get > /dev/null; then
    export DEBIAN_FRONTEND=noninteractive
    tools() { apt-get update -q && apt-get install -qy systemd systemd-sysv dbus polkitd pkexec libicu-dev xvfb xdotool openbox imagemagick procps; }
    install() { apt-get install -qy "$1"/*.deb; }
    remove() { apt-get remove -qy axolot; }
    version() { dpkg-query -W -f '${Version}' axolot; }
else
    tools() { dnf install -qy systemd dbus-broker polkit libicu xorg-x11-server-Xvfb xdotool openbox ImageMagick procps-ng util-linux; }
    install() { dnf install -qy "$1"/*.rpm; }
    remove() { dnf remove -qy axolot; }
    version() { rpm -q --qf '%{VERSION}' axolot; }
fi
if [ "${1:-}" = preparer ]; then tools > /tmp/outils.txt 2>&1 || { tail -20 /tmp/outils.txt; exit 1; }; exit 0; fi
timeout 60 systemctl is-system-running --wait; busctl status org.freedesktop.PolicyKit1 > /dev/null 2>&1 || systemctl start polkit
useradd -m essai; chown essai /captures
# Aucune fenêtre de mot de passe ici : l'autorisation est donnée d'avance à ce compte d'essai.
echo 'polkit.addRule(function(action, subject) { if (subject.user == "essai") return polkit.Result.YES; });' > /etc/polkit-1/rules.d/00-essai.rules
systemctl restart polkit; sleep 1
Xvfb :9 -screen 0 1400x1000x24 > /dev/null 2>&1 & sleep 2
export DISPLAY=:9
user() { runuser -u essai -- env HOME=/home/essai DISPLAY=:9 LANG=fr_FR.UTF-8 "$@"; }
user openbox > /dev/null 2>&1 & sleep 1
shot() { import -window root "/captures/$1.png"; }

# $1 : programme, $2 : nom de la fenêtre, $3 : capture. Laisse le programme ouvert.
launch() {
    user "$1" > "/captures/$3.txt" 2>&1 &
    window=$(timeout 40 xdotool search --sync --onlyvisible --name "^$2\$" | head -1)
    check "$2 ouvert ($3)" "$([ -n "$window" ] && echo oui)" oui
    sleep 6
}
about() { # Ctrl+K, « propos », Entrée
    xdotool windowactivate --sync "$window"; xdotool key ctrl+k; sleep 1; xdotool type propos; sleep 1; xdotool key Return; sleep 2
}
running() { for exe in /proc/[0-9]*/exe; do case "$(readlink "$exe" 2> /dev/null)" in */"$1") p=${exe#/proc/}; echo "${p%/exe}" ;; esac; done; }
close() { # fermeture normale, puis arrêt si le programme reste dans la zone de notification
    xdotool windowquit "$window" 2> /dev/null; sleep 2; kill $(running "$1") 2> /dev/null
    for i in $(seq 20); do [ -z "$(running "$1")" ] && return; sleep 0.5; done
    echo "ECHEC $1 encore ouvert"; failed=1; kill -9 $(running "$1")
}

install /depot/avant > /tmp/avant.txt 2>&1 || { tail -20 /tmp/avant.txt; exit 1; }
old=$(version); echo "version publiée : $old"
(cd /depot/tests/tests && user ./AxoLot.Linux.Tests > /captures/tests.txt 2>&1); check "tests" $? 0; tail -8 /captures/tests.txt

launch axolot AxoLot avant
install /depot/linux > /tmp/ouvert.txt 2>&1; check "mise à jour refusée, AxoLot ouvert" "$(version)" "$old"
close AxoLot
before=$(cd /home/essai && find . -path '*AxoLot*' -type f | sort)
install /depot/linux > /tmp/apres.txt 2>&1 || { tail -20 /tmp/apres.txt; failed=1; }
new=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' /depot/src/AppsLinux/Directory.Build.props)
check "version installée" "$(version)" "${new/-/\~}"
check "données gardées" "$(cd /home/essai && find . -path '*AxoLot*' -type f | sort)" "$before"

for name in AxoLot AxoCare AxoPulse; do
    launch "${name,,}" "$name" "$name"; shot "$name"
    about; shot "$name-a-propos"
    close "$name"
done

mkdir /tmp/archive; tar -xzf /depot/linux/*.tar.gz -C /tmp/archive
launch /tmp/archive/AxoLot/AxoLot AxoLot archive; shot archive; close AxoLot
remove > /tmp/retrait.txt 2>&1; check "retrait" "$(ls -d /usr/lib/axolot /usr/bin/axolot 2> /dev/null)" ""
exit $failed
