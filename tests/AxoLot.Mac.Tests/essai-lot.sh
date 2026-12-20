#!/bin/bash
# Accueil, chronologie et pannes dans l'application livrée, avec un faux plantage et une fausse coupure. Sur un Mac jetable seulement. Usage : essai-lot.sh <image.dmg> <dossier des captures>
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Mac jetable seulement"; exit 1; }
shots=$2; mkdir -p "$shots"; failed=0
here=$(cd "$(dirname "$0")" && pwd)
limit() { perl -e 'alarm shift; exec @ARGV' "$@"; } # macOS n'a pas « timeout »
shot() { limit 20 screencapture -x "$shots/$1.png"; }
page() {
    limit 60 osascript -l JavaScript "$here/clic.js" AxoLot "$1" > /tmp/clic.txt 2>&1; cat /tmp/clic.txt
    grep -q '^clic' /tmp/clic.txt || { shot "echec-$(echo "$1" | tr -dc 'A-Za-z')"; echo "ARRET : clic « $1 » impossible"; pkill -9 -x AxoLot; exit 1; }
}
base="$HOME/Library/Application Support/AxoLot/events.db"
check() { local n; n=$(sqlite3 "$base" "select count(*) from events where $2"); if [ "$n" -ge 1 ]; then echo "OK $1 ($n)"; else echo "ECHEC $1"; failed=1; fi; }

work=$(mktemp -d)
# Un programme qui plante, sans fenêtre d'alerte devant l'application.
defaults write com.apple.CrashReporter DialogType none
mkdir -p "$work/Essai.app/Contents/MacOS"
printf '#include <stdlib.h>\nint main() { abort(); }' > "$work/e.c"; cc "$work/e.c" -o "$work/Essai.app/Contents/MacOS/Essai"
printf '<?xml version="1.0"?><plist version="1.0"><dict><key>CFBundleExecutable</key><string>Essai</string><key>CFBundleIdentifier</key><string>axolot.essai</string><key>CFBundleShortVersionString</key><string>1.2</string><key>CFBundlePackageType</key><string>APPL</string></dict></plist>' > "$work/Essai.app/Contents/Info.plist"
open "$work/Essai.app"
# Un démarrage sans arrêt noté avant lui, une minute après le vrai, puis le rapport d'arrêt du noyau qui l'explique.
boot=$(($(sysctl -n kern.boottime | sed 's/.*{ sec = \([0-9]*\).*/\1/') + 60))
cat > "$work/u.c" <<'C'
#include <utmpx.h>
#include <stdlib.h>
#include <string.h>
int main(int c, char **v) { struct utmpx u; memset(&u, 0, sizeof u); u.ut_type = BOOT_TIME; u.ut_tv.tv_sec = atol(v[1]); return pututxline(&u) == NULL; }
C
cc "$work/u.c" -o "$work/u" && sudo -n "$work/u" $boot || echo "ECHEC faux démarrage"
last reboot | head -3
stamp=$(date -r $((boot + 20)) '+%Y-%m-%d %H:%M:%S.00 %z')
{ echo "{\"bug_type\":\"210\",\"timestamp\":\"$stamp\",\"os_version\":\"macOS\",\"incident_id\":\"essai\"}"
  printf '%s\n' '{"panicString":"panic(cpu 2 caller 0xfffffe0012345678): \"Arret simule\" @essai.c:1\nKernel Extensions in backtrace:\n   com.exemple.pilote(3.1)[CC]@0x5->0x6\n"}'; } | sudo -n tee /Library/Logs/DiagnosticReports/panic-full-essai.ips > /dev/null
sudo -n chown root:_analyticsusers /Library/Logs/DiagnosticReports/panic-full-essai.ips; sudo -n chmod 660 /Library/Logs/DiagnosticReports/panic-full-essai.ips
head -15 $(ls /Library/Logs/DiagnosticReports/*.gpuRestart | head -1)

defaults write -g AppleLanguages -array fr-FR en-US; defaults write -g AppleLocale fr_FR
rm -rf /Applications/AxoLot.app
hdiutil attach -quiet "$1"; cp -R /Volumes/AxoLot/AxoLot.app /Applications/; hdiutil detach -quiet /Volumes/AxoLot
# Vérification activée, réponse du jour déjà connue : le bandeau doit s'afficher sans réseau.
mkdir -p "$(dirname "$base")"; printf '%s 99.0.0' "$(date +%Y-%m-%d)" > "$(dirname "$base")/update-check"
env -u LANG -u LC_ALL open /Applications/AxoLot.app; sleep 14
shot 1-accueil
page Voir; sleep 1; shot 0-nouvelle-version
# GitHub limite les requêtes anonymes par adresse, et ses Mac en partagent : un refus (403) n'accuse AxoLot que s'il reste des requêtes.
limit 20 curl -s -D - -o /dev/null https://api.github.com/repos/GuloLab/AxoLot/releases | grep -iE '^HTTP|^x-ratelimit-(limit|remaining|used)'
page "Chercher une nouvelle version"; sleep 6; shot 0-recherche-github
page "Vérifier à l’ouverture"; sleep 1; [ -e "$(dirname "$base")/update-check" ] && { echo "ECHEC vérification coupée"; failed=1; } || echo "OK vérification coupée"
page Accueil; sleep 1
page Compris; sleep 1; shot 1-accueil-lu
grep -q '"welcomed":true' "$HOME/Library/Application Support/AxoLot/pulse.json" && echo "OK présentation lue" || { echo "ECHEC présentation lue"; failed=1; }
# ⌘K, un mot courant, Entrée : le titre « Pannes » doit suivre.
limit 30 osascript -e 'tell application "System Events"' -e 'keystroke "k" using command down' -e 'delay 1' -e 'keystroke "plantage"' -e 'delay 1' -e 'end tell'; shot 1-recherche
limit 20 osascript -e 'tell application "System Events" to key code 36'; sleep 2; shot 1-recherche-ouverte
page Accueil; sleep 2
scroll() { limit 20 osascript -l JavaScript -e "ObjC.import('CoreGraphics'); $.CGEventPost($.kCGHIDEventTap, $.CGEventCreateMouseEvent(null, $.kCGEventMouseMoved, {x: 620, y: 560}, 0)); delay(0.3); for (let i = 0; i < 20; i++) { $.CGEventPost($.kCGHIDEventTap, $.CGEventCreateScrollWheelEvent2(null, 1, 1, $1, 0, 0)); delay(0.03) }"; sleep 1; }
scroll -3; shot 1-accueil-suite; scroll -10; shot 1-accueil-fin
page "Activité et pannes"; page Chronologie; sleep 3; shot 2-chronologie
page Pannes; sleep 2; shot 3-pannes
scroll -10; shot 3-pannes-suite
page "Avant/après"; sleep 2; shot 4-avant-apres
page "Carnet de santé"; shot 5-carnet
page Stockage; page Usure; sleep 1; shot 6-usure
page "Place libre"; sleep 1; shot 7-espace
check "plantage" "kind='AppCrash' and json like '%\"Essai\"%'"
check "arrêt du noyau rattaché au démarrage" "kind='Crash' and key='boot|$boot' and json like '%com.exemple.pilote%'"
check "mise à jour de macOS" "kind='Update' and json like '%macOS%'"
check "carte graphique relancée" "kind='Display'"
sqlite3 "$base" "select name, version from programs" | head -8
ps -axo pid,rss,%cpu,comm | grep "[A]xoLot.app"
limit 20 osascript -e 'quit app "AxoLot"' 2> /dev/null; sleep 3; pgrep -x AxoLot && { echo "ENCORE OUVERT"; failed=1; }
# Version Intel, par la traduction Rosetta.
intel=$(ls "$(dirname "$1")"/AxoLot-*-x64.dmg)
rm -rf /Applications/AxoLot.app
hdiutil attach -quiet "$intel"; cp -R /Volumes/AxoLot/AxoLot.app /Applications/; hdiutil detach -quiet /Volumes/AxoLot
lipo -archs /Applications/AxoLot.app/Contents/MacOS/AxoLot
env -u LANG -u LC_ALL open /Applications/AxoLot.app; sleep 20; shot 8-intel
pgrep -x AxoLot > /dev/null && echo "OK version Intel ouverte" || { echo "ECHEC version Intel"; failed=1; }
pkill -x AxoLot
exit $failed
