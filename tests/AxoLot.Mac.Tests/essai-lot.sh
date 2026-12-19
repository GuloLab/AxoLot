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
env -u LANG -u LC_ALL open /Applications/AxoLot.app; sleep 14
shot 1-accueil
page Chronologie; sleep 3; shot 2-chronologie
page Pannes; sleep 2; shot 3-pannes
page "Avant/après"; sleep 2; shot 4-avant-apres
page "Carnet de santé"; shot 5-carnet
page Stockage; page Usure; sleep 1; shot 6-usure
page "Historique de l"; sleep 1; shot 7-espace
check "plantage" "kind='AppCrash' and json like '%\"Essai\"%'"
check "arrêt du noyau rattaché au démarrage" "kind='Crash' and key='boot|$boot' and json like '%com.exemple.pilote%'"
check "mise à jour de macOS" "kind='Update' and json like '%macOS%'"
check "carte graphique relancée" "kind='Display'"
sqlite3 "$base" "select name, version from programs" | head -8
ps -axo pid,rss,%cpu,comm | grep "[A]xoLot.app"
limit 20 osascript -e 'quit app "AxoLot"' 2> /dev/null; sleep 3; pgrep -x AxoLot && { echo "ENCORE OUVERT"; failed=1; }
exit $failed
