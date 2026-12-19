#!/bin/bash
# Ouvre l'application livrée sur un Mac de test et photographie ses écrans. Usage : essai.sh <image.dmg> <dossier des captures>
set -uo pipefail
shots=$2; mkdir -p "$shots"
click() { osascript -l JavaScript -e "ObjC.import('CoreGraphics'); for (const t of [$.kCGEventLeftMouseDown, $.kCGEventLeftMouseUp]) { $.CGEventPost($.kCGHIDEventTap, $.CGEventCreateMouseEvent(null, t, {x: $1, y: $2}, 0)); delay(0.05) }"; sleep "${3:-2}"; }
limit() { perl -e 'alarm shift; exec @ARGV' "$@"; } # macOS n'a pas « timeout »
page() { limit 60 osascript -l JavaScript "$(dirname "$0")/clic.js" AxoPulse "$1" || echo "ECHEC clic $1"; }
shot() { screencapture -x "$shots/$1.png"; }
defaults write -g AppleLanguages -array fr-FR en-US; defaults write -g AppleLocale fr_FR
rm -rf /Applications/AxoPulse.app
hdiutil attach -quiet "$1"; cp -R /Volumes/AxoPulse/AxoPulse.app /Applications/; hdiutil detach -quiet /Volumes/AxoPulse
# « open » transmet la langue du terminal ; le Finder, lui, n'en transmet pas.
click 500 12 # souris hors de la fenêtre : une infobulle passerait pour la fenêtre principale
echo "LANG=${LANG:-} LC_ALL=${LC_ALL:-}"
env -u LANG -u LC_ALL open /Applications/AxoPulse.app; sleep 12
lipo -archs /Applications/AxoPulse.app/Contents/MacOS/AxoPulse
osascript -e 'tell application "System Events" to tell process "AxoPulse" to get {position, size} of window 1' -e 'tell application "System Events" to get name of menu bar items of menu bar 1 of process "AxoPulse"'
shot 1-performance
page "Enregistrer une session"; sleep 8; page "Arrêter la session"; sleep 1; shot 1-session
grep -q '"sessions":\[{' ~/Library/Application\ Support/AxoLot/pulse.json && echo "OK session enregistrée" || echo "ECHEC session"
osascript -e 'tell application "System Events" to get name of first process whose frontmost is true'
page Capteurs; shot 2-capteurs
page Réglages; page Préférences; shot 3-reglages
ps -axo pid,rss,%cpu,comm | grep "[A]xoPulse"
ls -la ~/Library/Application\ Support/AxoLot
limit 20 osascript -e 'quit app "AxoPulse"'; sleep 3; pgrep -x AxoPulse && echo "ENCORE OUVERT"; true
