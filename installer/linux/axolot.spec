%global __os_install_post %{nil}
%global debug_package %{nil}
%global _build_id_links none
# Sans cela, rpmbuild inscrit le nom du PC dans le paquet public.
%global _buildhost axolot
%global _binary_payload w19.zstdio

Name:           axolot
Version:        @VERSION@
Release:        1
Summary:        PC maintenance and monitoring, undoable and local
License:        GPL-3.0-only AND MIT AND MPL-2.0 AND Apache-2.0
AutoReqProv:    no
Requires:       glibc >= 2.31, libgcc, libstdc++, openssl-libs, libicu, sqlite-libs, libX11, libICE, libSM, fontconfig, polkit
Recommends:     gtk3

%description
AxoLot gathers two modules, also available on their own: AxoCare for
maintenance (cleaning, startup, updates) and AxoPulse for monitoring.
Every change is previewed, confirmed, backed up when possible and logged.
Nothing is sent anywhere.

%install
cp -a @TREE@/. %{buildroot}/

# Même précaution que le prerm de Debian : ne rien remplacer sous un programme ouvert, sauf l'AxoLot qui installe sa mise à jour.
%global check allowed=" $(cat /run/axolot-update 2>/dev/null) "; for exe in /proc/[0-9]*/exe; do pid=${exe#/proc/}; pid=${pid%%/exe}; case "$allowed" in *" $pid "*) continue ;; esac; case "$(readlink "$exe" 2>/dev/null)" in /usr/lib/axolot/*) echo "AxoLot est ouvert : ferme AxoLot, AxoCare et AxoPulse, puis recommence. / AxoLot is running: close it, then try again." >&2; exit 1 ;; esac; done

%pre
%{check}

%preun
if [ "$1" = 0 ]; then %{check}; fi

%files
%defattr(-,root,root,-)
/usr/lib/axolot
/usr/bin/axolot
/usr/bin/axocare
/usr/bin/axopulse
/usr/share/applications/axolot.desktop
/usr/share/applications/axocare.desktop
/usr/share/applications/axopulse.desktop
/usr/share/icons/hicolor/256x256/apps/axolot.png
/usr/share/icons/hicolor/256x256/apps/axocare.png
/usr/share/icons/hicolor/256x256/apps/axopulse.png
/usr/share/polkit-1/actions/axolot.policy
