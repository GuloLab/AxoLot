# PRD : AxoLot

Version 1.0 · 17 décembre 2026 · Statut : à valider

## 1. Vision
**AxoLot entretient le PC, explique ce qui ne va pas et permet de revenir en arrière.**

Le nom joue sur deux mots : l'**axolotl**, qui régénère ses membres, et le **lot**, car la suite réunit plusieurs modules. Régénérer, c'est la promesse du produit. Les nettoyeurs classiques suppriment puis affichent un chiffre flatteur. AxoLot mesure, montre ses preuves et conserve de quoi annuler.

## 2. Produits

| Exe | Rôle |
|---|---|
| `AxoLot.exe` | Lanceur : vue d'ensemble, AxoCare et AxoPulse dans une même fenêtre |
| `AxoCare.exe` | Maintenance seule |
| `AxoPulse.exe` | Monitoring seul |

Chaque exe fonctionne sans les deux autres. En version portable, les trois sont livrés dans un même dossier, avec une copie commune de leurs bibliothèques.

## 3. Cible et périmètre

| Sujet | Décision |
|---|---|
| Utilisateur | Particulier gérant ses propres PC, fixes ou portables, toutes marques |
| Parc | Chaque PC est géré séparément |
| Systèmes | Windows 10 22H2 et Windows 11 x64, puis Linux, puis macOS |
| Distribution | Version portable et installateur |
| Automatisation | Analyses automatiques, actions validées à la main |
| Capteurs | Pilote PawnIO proposé, installé seulement après accord |
| Ventilateurs | Lecture seule |
| Interface | Sombre, moderne, vue simple et vue expert |
| Langue | Français d'abord, anglais avant la 1.0 |

**Hors périmètre de la 1.0 :** contrôle des ventilateurs, overclocking, gestion à distance, compte en ligne, antivirus maison, Windows ARM64, ancien matériel 32 bits.

## 4. Positionnement face à KUDU
Constat établi le 17 décembre 2026 à partir du README, de la documentation CLI et d'une lecture partielle du code de [KUDU](https://github.com/AdventDevInc/kudu). Ce n'est pas un audit exhaustif.

| Sujet | KUDU | AxoLot |
|---|---|---|
| Nettoyage, démarrage, disque, mises à jour | Oui, très complet | Oui, couverture plus petite au départ |
| Malware | Moteur YARA intégré | Pilotage de Microsoft Defender |
| Sauvegardes | Reçus, journal, sauvegardes du registre, points de restauration | Journal commun à toutes les actions, avec annulation par action |
| Température CPU sous Windows | Lue depuis un autre logiciel déjà lancé | Lecture directe de tous les capteurs |
| Enregistrement des performances | Sessions à la demande | Boîte noire continue, en option |
| Chronologie « Qu'est-ce qui a changé ? » | Non repérée | Oui |
| Traduction des BSOD | Non repérée | Oui |
| Tendances d'usure | Non repérée | Oui, après la 1.0 |

## 5. Exigences fonctionnelles
Priorités : **P0** indispensable à la 1.0 · **P1** prévu pour la 1.0, peut glisser · **P2** après la 1.0.

### Sécurité commune (SEC)
| ID | Exigence | Priorité |
|---|---|---|
| SEC-1 | Aperçu complet avant toute action : cible, taille, risque, réversibilité, source de la règle | P0 |
| SEC-2 | Quarantaine des fichiers, export des clés et de l'état des services avant modification | P0 |
| SEC-3 | Journal de toutes les actions, y compris celles qui échouent | P0 |
| SEC-4 | Annulation par action ou par session quand elle est possible | P0 |
| SEC-5 | Reprise propre après une coupure pendant une action | P0 |
| SEC-6 | Écran Quarantaine : remettre ou supprimer une partie des fichiers. Suppression proposée après 7 jours, jamais automatique | P0 |
| SEC-7 | Mode simulation permanent, activable dans les réglages | P1 |

> **Conséquence à connaître :** un fichier en quarantaine occupe toujours le disque. L'interface affiche donc « espace récupérable après purge » séparément de « espace libéré ». « Libérer maintenant » enchaîne quarantaine et purge après une seule confirmation, annoncée comme définitive, et seulement pour les caches sans risque.

### AxoCare (CARE)
| ID | Exigence | Priorité |
|---|---|---|
| CARE-1 | Nettoyage des fichiers temporaires et caches de navigateurs, applications, jeux et outils de développement, avec cases à cocher par section, source et fichier | P0 |
| CARE-2 | Programmes au démarrage : liste, éditeur, signature, désactivation réversible | P0 |
| CARE-3 | Analyse de l'espace disque et des gros fichiers. Ceux des dossiers personnels peuvent partir en quarantaine, cochés un par un | P0 |
| CARE-4 | Réparation : DISM, SFC, CHKDSK, réseau, cache Windows Update | P0 |
| CARE-5 | Mises à jour d'applications avec winget | P0 |
| CARE-6 | État de sécurité : Defender, pare-feu, BitLocker, Secure Boot, mises à jour | P0 |
| CARE-7 | Désinstallation et recherche de résidus | P1 |
| CARE-8 | Pilotes : inventaire, sauvegarde, périphériques en erreur, lien fabricant, installation depuis Windows Update seulement | P1 |
| CARE-9 | Services et tâches planifiées, en vue expert | P1 |
| CARE-10 | Réglages de confidentialité documentés et réversibles | P1 |
| CARE-11 | Planification des analyses, avec notification | P1 |
| CARE-12 | Recherche de doublons par contenu, aucune sélection automatique. Un bouton par groupe coche tout sauf la copie la plus ancienne | P2 |
| CARE-13 | Registre : seulement les entrées dont le fichier a disparu, dans cinq emplacements documentés, chacune annulable. Aucun gain de vitesse annoncé | P2 |
| CARE-14 | Broyeur de fichiers choisis un par un, qui dit quand l'effacement n'est pas garanti | P2 |
| CARE-15 | Dossiers vides, anciens téléchargements (30 jours) et dossiers ajoutés par l'utilisateur. Rien de coché d'avance | P2 |
| CARE-16 | Menu du clic droit : masquer une entrée, jamais la supprimer | P2 |
| CARE-17 | Durcissement : réglages documentés et réversibles. Analyse rapide lancée avec Microsoft Defender | P2 |
| CARE-18 | Pare-feu en lecture seule : programmes autorisés à recevoir des connexions, sans signature ou disparus | P2 |
| CARE-19 | Applications livrées avec Windows : retrait depuis une liste fermée, pour le compte de l'utilisateur | P2 |
| CARE-20 | Place prise par chaque programme, et évolution de la place libre | P2 |
| CARE-21 | Passage à une version plus récente de Windows (24H2 vers 26H2), seulement si Windows Update la propose | P1 |
| CARE-22 | Corbeille : taille, puis vidage annoncé comme définitif. Windows seulement | P2 |
| CARE-23 | Ancienne version de Windows (Windows.old) : mesurée à la demande, retrait laissé aux réglages de Windows | P2 |
| CARE-24 | Place tenue par Windows : dossier temporaire en quarantaine, cache de l'optimisation de la distribution et anciens composants retirés par les outils de Windows. Mesure à la demande, sans `/ResetBase` | P2 |
| CARE-25 | Paquets de développement (NuGet, Cargo) : à cocher, jamais d'avance, mis en quarantaine en un seul morceau. Windows seulement | P2 |

### AxoPulse (PULSE)
| ID | Exigence | Priorité |
|---|---|---|
| PULSE-1 | Températures, tensions, fréquences, charges, puissances, ventilateurs | P0 |
| PULSE-2 | CPU, GPU, RAM, carte mère, SSD/HDD et SMART, batterie, réseau | P0 |
| PULSE-3 | Valeur actuelle, min, max, moyenne et remise à zéro | P0 |
| PULSE-4 | Mode limité utilisable sans PawnIO, capteurs manquants clairement indiqués | P0 |
| PULSE-5 | Graphiques et historique local | P0 |
| PULSE-6 | Alertes réglables avec durée minimale, pour éviter les fausses alertes | P0 |
| PULSE-7 | Export CSV | P1 |
| PULSE-8 | Zone de notification et mini-fenêtre toujours visible | P1 |
| PULSE-9 | Correction manuelle (décalage) par capteur, car un capteur réel peut dériver | P1 |
| PULSE-10 | Programmes les plus gourmands : processeur, mémoire, lectures et écritures. Lecture seule, AxoLot n'en ferme aucun. Windows seulement | P1 |
| PULSE-11 | Session enregistrée pendant un jeu ou un rendu : minimum, moyenne, maximum et alertes. Les 20 dernières restent sur le PC | P2 |
| PULSE-12 | Audit : réglages d'alimentation, mesure au repos de deux minutes, dernière session. Chaque constat montre sa valeur, son origine, une explication, un niveau de confiance et sa source. Lecture seule, sans note globale. Windows seulement | P1 |
| PULSE-13 | Objectifs (performance, équilibre, silence, autonomie) et réglages d'alimentation proposés, ralentissement des programmes en arrière-plan compris : aperçu, accord, sauvegarde, vérification, annulation dans AxoPulse, mesure avant et après. Windows seulement | P1 |
| PULSE-14 | Puissance de la carte graphique NVIDIA, dans les bornes données par son pilote. Aucun overclocking, rien de réappliqué au démarrage. **En attente** : il faut une carte qui l'accepte pour l'essayer | P2 |
| PULSE-15 | Ventilateurs : lecture seule. Décision du 27 décembre 2026, après l'[étude de risque](ETUDE-VENTILATEURS.md) | P2 |

### Fonctions signature (SIG)
| ID | Fonction | Résultat attendu | Priorité |
|---|---|---|---|
| SIG-1 | **Machine à remonter** | Frise de toutes les actions AxoLot, avec bouton d'annulation | P0 |
| SIG-2 | **Qu'est-ce qui a changé ?** | Chronologie croisant installations, pilotes, mises à jour, plantages et températures. Corrélation indiquée, jamais présentée comme une preuve | P0 |
| SIG-3 | **Carnet de santé** | Rapport HTML autonome, avec option de masquage des données personnelles | P1 |
| SIG-4 | **Boîte noire** | Dernières minutes de capteurs retrouvées après un crash. Activation volontaire | P1 |
| SIG-5 | **Traducteur de pannes** | BSOD et erreurs Windows en français clair, avec preuves et niveau de confiance | P1 |
| SIG-6 | **Avant/après** | Comparaison de mesures réelles : démarrage, espace, températures à charge comparable | P1 |
| SIG-7 | **Tendances d'usure** | SSD, batterie et refroidissement. Aucun pronostic sans historique suffisant | P2 |

### Lanceur (APP)
| ID | Exigence | Priorité |
|---|---|---|
| APP-1 | Accueil : état du PC, problèmes classés par gravité, prochaine action conseillée | P0 |
| APP-2 | Accès aux deux modules sans ouvrir une autre fenêtre | P0 |
| APP-3 | Pas de score de santé opaque : chaque constat affiche sa preuve | P0 |
| APP-4 | Recherche d'un écran au clavier (Ctrl+K), par son nom ou un mot courant | P2 |
| APP-5 | Présentation en trois phrases au premier lancement, masquée une fois lue | P2 |

## 6. Exigences non fonctionnelles
Les valeurs chiffrées sont des **objectifs à mesurer**, pas des résultats.

| Domaine | Objectif |
|---|---|
| Intégrité | Zéro fichier touché hors des zones autorisées dans les tests |
| Vie privée | Aucune donnée envoyée, aucun compte, aucune télémétrie |
| Charge d'AxoPulse réduit | Moins de 1 % de CPU en moyenne, moins de 150 Mo de RAM |
| Lancement | Fenêtre utilisable en moins de 3 s sur SSD |
| Accessibilité | Clavier complet, contraste AA, jamais la couleur seule |
| Robustesse | Un capteur ou une règle en erreur ne bloque pas le reste |

## 7. Sources autorisées

| Besoin | Source |
|---|---|
| Réparation, réglages, codes d'erreur | Microsoft Learn et support Microsoft |
| Mises à jour système et pilotes | Windows Update, site du fabricant |
| Applications | Source officielle `winget` |
| Version de Windows | Windows Update. Sinon, lien vers la [page de Microsoft](https://www.microsoft.com/software-download/windows11), sans téléchargement par AxoLot |
| Applications de Windows | [Remove-AppxPackage](https://learn.microsoft.com/powershell/module/appx/remove-appxpackage) |
| Clic droit | [Valeur `ProgrammaticAccessOnly`](https://learn.microsoft.com/windows/win32/shell/context-menu-handlers). Pour les extensions, clé `Shell Extensions\Blocked` : **aucune page de Microsoft trouvée**, comportement et retour vérifiés en VM |
| Réglages d'alimentation | [Fonctions d'alimentation](https://learn.microsoft.com/windows/win32/api/powersetting/), [modes d'alimentation](https://learn.microsoft.com/windows-hardware/customize/desktop/customize-power-slider), [préférence énergétique](https://learn.microsoft.com/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfenergypreference), [vitesse minimale](https://learn.microsoft.com/windows-hardware/customize/power-settings/options-for-perf-state-engine-minperformance), [vitesse maximale](https://learn.microsoft.com/windows-hardware/customize/power-settings/options-for-perf-state-engine-maxperformance), [turbo](https://learn.microsoft.com/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfboostmode), [ralentissement en arrière-plan](https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-power), valeurs relues dans `Power.admx`, livré avec Windows. Mode choisi pour chaque source d'énergie sous Windows 11 : [fonctions de Microsoft](https://learn.microsoft.com/windows/win32/api/powrprof/nf-powrprof-powersetuserconfiguredacpowermode). Sous Windows 10, lu dans le registre et jamais modifié : **aucune page de Microsoft trouvée**. De même pour la liste des réglages qu'un mode remplace. Sommeil de la carte graphique : [état d'alimentation des périphériques](https://learn.microsoft.com/windows-hardware/drivers/install/devpkey-device-powerdata). Effet du mode sur les ventilateurs : [guide Lenovo du P16 Gen 1](https://download.lenovo.com/pccbbs/pubs/tp_p16_gen1/ug/html_en/en/Intelligent_cooling.html), aucune page trouvée pour le Gen 2 |
| Pare-feu | [Interface du pare-feu de Windows](https://learn.microsoft.com/windows/win32/api/netfw/nn-netfw-inetfwpolicy2), en lecture |
| Corbeille | [SHQueryRecycleBin](https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shqueryrecyclebinw) et [SHEmptyRecycleBin](https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shemptyrecyclebinw) |
| Place tenue par Windows | [Magasin de composants](https://learn.microsoft.com/windows-hardware/manufacture/desktop/clean-up-the-winsxs-folder) et [sa taille réelle](https://learn.microsoft.com/windows-hardware/manufacture/desktop/determine-the-actual-size-of-the-winsxs-folder), [optimisation de la distribution](https://learn.microsoft.com/powershell/module/deliveryoptimization/delete-deliveryoptimizationcache), [fichiers temporaires de plus d'une semaine](https://learn.microsoft.com/windows-server/administration/windows-commands/cleanmgr). **Cette dernière page ne nomme pas `Windows\Temp`** : c'est le Nettoyage de disque, relevé sur un PC, qui y applique 7 jours |
| Paquets de développement | [Dossiers de NuGet](https://learn.microsoft.com/nuget/consume-packages/managing-the-global-packages-and-cache-folders) et [dossier de Cargo](https://doc.rust-lang.org/cargo/guide/cargo-home.html) |
| Raccourcis | Spécification Microsoft [MS-SHLLINK](https://learn.microsoft.com/openspecs/windows_protocols/ms-shllink/16cb4ca1-9339-4d0c-a68d-bf1d6cc0f943) |
| TRIM des SSD | [DEVICE_TRIM_DESCRIPTOR](https://learn.microsoft.com/windows/win32/api/winioctl/ns-winioctl-device_trim_descriptor), [fsutil behavior](https://learn.microsoft.com/windows-server/administration/windows-commands/fsutil-behavior) et [defrag /L](https://learn.microsoft.com/windows-server/administration/windows-commands/defrag) |
| Nouvelle version d'AxoLot | [Versions publiées sur GitHub](https://docs.github.com/en/rest/releases/releases), sur un clic, ou à l'ouverture et au plus une fois par jour si l'utilisateur l'a activé. GitHub voit alors l'adresse Internet ; la version installée n'est pas envoyée. Installateur pris au même endroit, sur accord, après contrôle de l'empreinte calculée par GitHub |
| Activité des programmes | [Compteurs de performance de Windows](https://learn.microsoft.com/windows/win32/api/pdh/nf-pdh-pdhgetrawcounterarrayw). **Aucune page ne décrit chaque compteur** : valeurs comparées au Gestionnaire des tâches en VM |
| Effacement de fichiers | [NIST SP 800-88r2](https://csrc.nist.gov/pubs/sp/800/88/r2/final) |
| Capteurs | [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), [PawnIO](https://pawnio.eu). Usure des SSD : norme NVM Express (journal de santé, page 02h). Batterie : rapport `powercfg /batteryreport` de Windows |
| Usure des SSD Linux | Norme NVM Express (page 02h), par [l'interface NVMe du noyau](https://github.com/torvalds/linux/blob/master/include/uapi/linux/nvme_ioctl.h) |
| Capteurs Linux | [Documentation du noyau](https://docs.kernel.org/hwmon/sysfs-interface.html) et [NVML](https://docs.nvidia.com/deploy/nvml-api/) de NVIDIA |
| Maintenance macOS | [Dossiers de macOS](https://developer.apple.com/library/archive/documentation/FileManagement/Conceptual/FileSystemProgrammingGuide/FileSystemOverview/FileSystemOverview.html), [launchd](https://developer.apple.com/library/archive/documentation/MacOSX/Conceptual/BPSystemStartup/Chapters/CreatingLaunchdJobs.html), [libproc](https://github.com/apple-oss-distributions/xnu/blob/main/bsd/sys/proc_info.h) |
| Accueil macOS | Apple : [rapports de plantage](https://developer.apple.com/documentation/xcode/interpreting-the-json-format-of-a-crash-report), [arrêt du noyau](https://support.apple.com/guide/mac-help/if-your-mac-restarts-and-a-message-appears-mchlp2890/mac), pages de manuel `ReportCrash(8)`, `endutxent_wtmp(3)`, `softwareupdate(8)`, `diskutil(8)`, `tmutil(8)`, `csrutil(8)`, `spctl(8)` et `fdesetup(8)` |
| Capteurs macOS | Documentation Apple : [IOKit](https://developer.apple.com/documentation/iokit) et [Mach](https://developer.apple.com/documentation/kernel/mach) |
| Maintenance Linux | Dépôts configurés par la distribution, documentation d'[apt](https://manpages.debian.org/stable/apt/apt-get.8.en.html), [dnf 5](https://dnf5.readthedocs.io/) et [systemd](https://www.freedesktop.org/software/systemd/man/latest/journalctl.html), [normes freedesktop.org](https://specifications.freedesktop.org/autostart-spec/latest/) |
| Accueil Linux | [Journal de systemd](https://www.freedesktop.org/software/systemd/man/latest/journalctl.html), historiques d'apt et de dnf, fin de support donnée par la distribution (`SUPPORT_END`, `distro-info-data`), [batterie](https://docs.kernel.org/power/power_supply_class.html) par le noyau |
| Règles de nettoyage | Documentation des éditeurs. Règles KUDU (MIT) réutilisables après relecture, avec attribution |

Signature ou empreinte vérifiée avant l'exécution de tout fichier téléchargé.

## 8. Critères de sortie de la 1.0
- Les trois exe fonctionnent séparément sur un PC sans .NET installé.
- Toutes les exigences P0 sont livrées et testées.
- Une session complète de nettoyage et de désactivation au démarrage est annulée sans perte.
- Une coupure brutale pendant une action ne laisse aucun élément perdu ou non journalisé.
- Essais réalisés sur au moins un fixe et un portable, en Windows 11, et sur une VM Windows 10.

## 9. Risques

| Risque | Réponse |
|---|---|
| « Ne rien casser » n'est pas garantissable à 100 % | Zones autorisées, sauvegarde, annulation, tests. DISM, SFC, CHKDSK et la purge restent irréversibles et sont annoncés ainsi |
| Windows 10 22H2 n'est plus dans la [liste officielle de .NET 10](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md), hors éditions longue durée | Compatibilité testée mais sans garantie de Microsoft. Avertissement affiché |
| Capteurs variables selon la carte mère | « Non disponible », correction manuelle, export d'un diagnostic |
| PawnIO absent ou bloqué | Mode limité |
| Exe non signé bloqué par SmartScreen, ou pris à tort pour un virus (vu une fois au [lot 35](PLAN.md)) | Acceptable pour un usage personnel. Certificat nécessaire avant diffusion publique |
| Nom déjà utilisé | Aucun utilitaire PC nommé AxoLot trouvé lors d'une recherche rapide, mais le nom est proche du mot « axolotl » et « Axolot » sert déjà ailleurs : Axolot Data (tableurs), Axolot (comptabilité en Suisse). Vérifier marques et domaines avant publication |
