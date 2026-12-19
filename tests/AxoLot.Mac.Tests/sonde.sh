#!/bin/bash
# Relevé de ce qu'un Mac de test garde sur ses pannes et ses mises à jour. Temporaire : sert à écrire le lot 18.
limit() { perl -e 'alarm shift; exec @ARGV' "$@"; }
t() { echo; echo "=== $1"; shift; SECONDS=0; limit 60 "$@" 2>&1 < /dev/null | head -${LINES_MAX:-60}; echo "--- $SECONDS s"; }
t version sw_vers; t groupes id
work=$(mktemp -d); cd "$work"
mkdir -p Essai.app/Contents/MacOS
cat > e.c <<'C'
#include <stdlib.h>
#include <unistd.h>
int main(int c, char**v){ sleep(1); if (c > 1) *(volatile int*)8 = 1; abort(); }
C
cc e.c -o Essai.app/Contents/MacOS/Essai
printf '<?xml version="1.0"?><plist version="1.0"><dict><key>CFBundleExecutable</key><string>Essai</string><key>CFBundleIdentifier</key><string>axolot.essai</string><key>CFBundleShortVersionString</key><string>1.2</string><key>CFBundlePackageType</key><string>APPL</string></dict></plist>' > Essai.app/Contents/Info.plist
open Essai.app; sleep 3; Essai.app/Contents/MacOS/Essai x; sleep 12
t "rapports système" ls -la /Library/Logs/DiagnosticReports
t "rapports compte" ls -la ~/Library/Logs/DiagnosticReports
for f in ~/Library/Logs/DiagnosticReports/Essai*; do LINES_MAX=45 t "$f" cat "$f"; done
for f in $(ls /Library/Logs/DiagnosticReports/* | head -6); do LINES_MAX=12 t "$f" cut -c1-600 "$f"; done
LINES_MAX=90 t "historique d'installation" plutil -convert xml1 -o - /Library/Receipts/InstallHistory.plist
t "programmes cités" bash -c 'grep -A1 processName /Library/Receipts/InstallHistory.plist | grep string | sort | uniq -c; ls -l /Library/Receipts/InstallHistory.plist'
t last last -40
cat > u.c <<'C'
#include <utmpx.h>
#include <stdio.h>
#include <stddef.h>
int main(){ printf("taille %zu type %zu tv %zu sec %zu, BOOT %d SHUTDOWN %d\n", sizeof(struct utmpx), offsetof(struct utmpx, ut_type), offsetof(struct utmpx, ut_tv), sizeof(((struct utmpx*)0)->ut_tv.tv_sec), BOOT_TIME, SHUTDOWN_TIME);
 setutxent_wtmp(0); struct utmpx *u; int n = 0; while ((u = getutxent_wtmp()) && n++ < 40) printf("%d %ld %s\n", u->ut_type, (long)u->ut_tv.tv_sec, u->ut_line); endutxent_wtmp(); }
C
cc u.c -o u && t wtmp ./u
t kern.boottime sysctl kern.boottime kern.shutdownreason kern.bootreasoncode
t "manuel utmpx" bash -c 'man endutxent | col -b | grep -n -i -B1 -A4 wtmp | head -60'
t "manuel ReportCrash" bash -c 'man ReportCrash | col -b | head -60'
t "disque /" bash -c 'diskutil info -plist / | plutil -p -'
t "disque 0" bash -c 'diskutil info -plist disk0 | plutil -p -'
t nvme system_profiler SPNVMeDataType
t alimentation system_profiler SPPowerDataType
t "Time Machine" tmutil destinationinfo -X
t "dernière sauvegarde" tmutil latestbackup
t FileVault fdesetup status; t SIP csrutil status; t Gatekeeper spctl --status
t pare-feu /usr/libexec/ApplicationFirewall/socketfilterfw --getglobalstate
t "mises à jour" defaults read /Library/Preferences/com.apple.SoftwareUpdate
t volumes ls -la /Volumes; t montages mount
t applications ls /Applications
t "journal, cause d'arrêt" log show --last 7d --style compact --predicate 'process == "kernel" AND eventMessage CONTAINS[c] "shutdown cause"'
t pmset bash -c 'pmset -g log | grep -i -E "shutdown|start|boot" | tail -20'
t services bash -c 'launchctl print "gui/$(id -u)" | head -5'
open "x-apple.systempreferences:com.apple.Software-Update-Settings.extension"; sleep 6; limit 20 screencapture -x "$OLDPWD/artifacts/mac/captures/reglages.png"
true
