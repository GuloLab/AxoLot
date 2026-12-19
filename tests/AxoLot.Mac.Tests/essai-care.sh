#!/bin/bash
# Nettoyage, annulation et démarrage dans l'application livrée, avec de faux caches. Sur un Mac jetable seulement. Usage : essai-care.sh <image.dmg> <dossier des captures>
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Mac jetable seulement"; exit 1; }
shots=$2; mkdir -p "$shots"; failed=0
here=$(cd "$(dirname "$0")" && pwd)
limit() { perl -e 'alarm shift; exec @ARGV' "$@"; } # macOS n'a pas « timeout »
shot() { limit 20 screencapture -x "$shots/$1.png"; }
# Un clic perdu fausse toute la suite : on garde l'écran, la pile de l'application, et on s'arrête là.
click() {
    SECONDS=0; limit 60 osascript -l JavaScript "$here/clic.js" AxoCare "$1" > /tmp/clic.txt 2>&1; cat /tmp/clic.txt; echo "  ($SECONDS s)"
    grep -q '^clic' /tmp/clic.txt && return
    shot "echec-$(echo "$1" | tr -dc 'A-Za-z')"; limit 30 sample AxoCare 2 -file "$shots/pile.txt" > /dev/null 2>&1
    echo "ARRET : clic « $1 » impossible"; pkill -9 -x AxoCare; exit 1
}
check() { if [ "$2" = "$3" ]; then echo "OK $1"; else echo "ECHEC $1 : « $2 » au lieu de « $3 »"; failed=1; fi; }
caches="$HOME/Library/Caches" support="$HOME/Library/Application Support"
prints() { find "$caches/Google/Chrome/Essai" "$support/discord" -type f -exec md5 -q {} \; -exec stat -f '%N %m %Lp' {} \; | md5; }
hidden() { find "$caches/Google/Chrome/Essai" "$support/discord" -type f | wc -l | tr -d ' '; }
disabled() { launchctl print-disabled "gui/$(id -u)" | grep axolot.essai.ecran | sed 's/.*=> //'; }

mkdir -p "$caches/Google/Chrome/Essai/Cache/Cache_Data" "$caches/Google/Chrome/Essai/Code Cache/js" "$support/discord/Cache/Cache_Data" ~/Library/LaunchAgents
for i in $(seq 60); do head -c $((i * 5000)) /dev/urandom > "$caches/Google/Chrome/Essai/Cache/Cache_Data/f_$i"; done
for i in $(seq 20); do head -c 3000 /dev/urandom > "$caches/Google/Chrome/Essai/Code Cache/js/é $i"; head -c 9000 /dev/urandom > "$support/discord/Cache/Cache_Data/$i"; done
echo secret > "$support/discord/Cookies"
cat > ~/Library/LaunchAgents/axolot.essai.ecran.plist <<PLIST
<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>Label</key><string>axolot.essai.ecran</string><key>ProgramArguments</key><array><string>/usr/bin/true</string></array></dict></plist>
PLIST
before=$(prints)

defaults write -g AppleLanguages -array fr-FR en-US; defaults write -g AppleLocale fr_FR
rm -rf /Applications/AxoCare.app
hdiutil attach -quiet "$1"; cp -R /Volumes/AxoCare/AxoCare.app /Applications/; hdiutil detach -quiet /Volumes/AxoCare
env -u LANG -u LC_ALL open /Applications/AxoCare.app; sleep 5
shot 1-ouverture
limit 20 osascript -e 'tell application "System Events" to tell process "AxoCare" to get {position, size} of window 1'
# L'analyse a déjà démarré seule à l'ouverture.
click "Analyser à nouveau"; sleep 3; shot 2-analyse
click "Mettre en quarantaine"; sleep 2; shot 3-question
check "rien avant l'accord" "$(prints)" "$before"
click Confirmer; sleep 4; shot 4-nettoye
check "caches partis, cookies gardés" "$(hidden)" 1
click "Garder en quarantaine"; sleep 1
click Historique; sleep 1; shot 5-historique
click "Annuler toutes les actions"; click Confirmer; sleep 4; shot 6-annule
check "caches remis à l'identique" "$(prints)" "$before"
click Démarrage; sleep 1; shot 7-demarrage
click "Lancer axolot.essai.ecran"; shot 8-question; click Confirmer; sleep 1; shot 9-desactive
check "programme désactivé" "$(disabled)" disabled
click Historique; click "Annuler : "; click Confirmer; sleep 1
check "programme réactivé" "$(disabled)" enabled
ps -axo pid,rss,%cpu,comm | grep "[A]xoCare"
limit 20 osascript -e 'quit app "AxoCare"' 2> /dev/null; sleep 3; pgrep -x AxoCare && { echo "ENCORE OUVERT"; failed=1; }
exit $failed
