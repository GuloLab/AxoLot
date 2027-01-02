# Architecture : AxoLot

Version 1.0 · 17 décembre 2026 · Statut : à valider

## 1. Choix techniques

| Besoin | Choix | Raison |
|---|---|---|
| Langage | C# / .NET 10 LTS | Accès natif à Windows, capteurs disponibles en .NET, support jusqu'en novembre 2028 |
| Interface | Avalonia 12 (MIT) | Windows, Linux et macOS avec le même code. Remplace WPF, limité à Windows |
| Capteurs Windows | LibreHardwareMonitorLib 0.9.6 ou plus (MPL-2.0) | Bibliothèque ouverte, pilote PawnIO à la place de WinRing0 |
| Données | SQLite | Un fichier local, transactions, aucun serveur |
| Graphiques | Un contrôle maison d'environ 200 lignes | Une seule courbe par écran : une bibliothèque complète aurait ajouté du poids pour rien |
| Rendu | Logiciel, sans carte graphique | Fenêtre vide : 85 Mo de RAM au lieu de 152, et la puce dédiée peut rester en veille |
| Tests | xUnit v3 | Standard .NET |
| Installateur | Inno Setup | Un script, raccourcis et désinstallation inclus |

Les versions exactes sont figées au lot 0.

## 2. Vue d'ensemble

```text
 AxoLot.exe        AxoCare.exe        AxoPulse.exe      sans droits admin
      |    \            |                  |
      |     +-----------|-------+          |
      v                 v       v          v
   Accueil          Module Care      Module Pulse
                        |                  |
                        +--------+---------+
                                 v
                           AxoLot.Core
              moteur de sécurité, journal, données
                                 |
                                 v
                         AxoLot.Windows
              fichiers, registre, services, capteurs
                                 |
                     canal nommé (pipe) privé
 ================================|============== barrière UAC
                                 v
              même exe, lancé avec --elevated
            commandes typées, liste fermée, droits admin
                                 |
                                 v
                  Windows, PawnIO, outils Microsoft
```

## 3. Organisation du code

```text
src/
  AxoLot.Core/       modèles, moteur de sécurité, journal, SQLite ; aucun appel Windows
  AxoLot.Windows/    implémentation Windows et processus élevé
  AxoLot.Linux/      capteurs, quarantaine, paquets, journaux et processus élevé de Linux
  AxoLot.UI/         thème, fenêtre commune et textes
  AxoLot.Care/       écrans de maintenance communs
  AxoLot.Care.Windows/  AxoLot.Care.Linux/    écrans propres à chaque système
  AxoLot.Pulse/      écrans et logique de monitoring, réglages communs
  AxoLot.Home/       accueil du lanceur, chronologie, pannes, usure et carnet
  AxoLot.Home.Windows/  AxoLot.Home.Linux/  AxoLot.Home.Mac/    contrôles et sources propres à chaque système
  Apps/
    AxoLot/  AxoCare/  AxoPulse/    points d'entrée minimes
  AppsLinux/
    AxoLot/  AxoCare/  AxoPulse/    points d'entrée Linux
  AxoLot.Mac/  AppsMac/   capteurs, maintenance et points d'entrée macOS
rules/windows/  rules/linux/        règles de nettoyage en JSON
tests/AxoLot.Tests/  tests/AxoLot.Screens.Tests/ (vraie fenêtre, sans affichage)
tests/AxoLot.Linux.Tests/ (à lancer sous Linux)  tests/AxoLot.Mac.Tests/ (à lancer sous macOS)
installer/           construction, version portable et Inno Setup ; linux/ : deb, rpm et archive ; mac/ : application et image disque
```

Les trois exe partagent les mêmes bibliothèques. Les points d'entrée ne contiennent que le démarrage et le choix des modules.

**Portage :** chaque système a son projet. `AxoLot.Pulse` ne connaît ni Windows ni Linux : le point d'entrée lui donne un `PulsePlatform` (dossier de données, SQLite, identité du PC, lecture des capteurs, et s'ils existent relevés complets et réglages d'alimentation : sans ces derniers, les écrans Audit et Alimentation n'apparaissent pas). `AxoLot.Care` fait de même avec un `CarePlatform` (règles, démarrage, moteur de sécurité, simulation, et s'ils existent fichiers personnels anciens et ancienne version du système), et `AxoLot.Home` avec un `HomePlatform` (journaux, disques, batterie, contrôles). Les trois systèmes ont les trois applications.

**Capteurs macOS :** compteurs Mach, `sysctl` et registre IOKit, en lecture seule, sans outil lancé. `SensorCollector` (Core) calcule les débits pour Linux et macOS.

**Maintenance macOS :** sans processus admin. `UnixQuarantine` (Core) sert à Linux et macOS ; `MacFile` ouvre sans suivre de lien et déplace sans écraser (`renameatx_np`). Les baux du noyau étant réservés à Apple, les fichiers ouverts sont relevés avec libproc, comme `lsof`. Le démarrage passe par `launchctl enable` et `disable`.

**Accueil macOS :** lecture seule, sans mot de passe. Coupures : `getutxent_wtmp`, comme `last`. Plantages : rapports JSON de `DiagnosticReports`. Installations : `InstallHistory.plist` et inventaire des applications. Les constats lancent des outils d'Apple par leur chemin complet (`softwareupdate --no-scan`, `diskutil`, `tmutil`, `csrutil`, `spctl`, `fdesetup`), avec une limite de 60 s.

**Essais macOS :** `.github/workflows/macos.yml` teste, construit, ouvre et photographie les trois applications sur un Mac de GitHub, seulement sur la branche `macos`, car chaque minute compte dans le crédit du compte.

**Capteurs Linux :** lecture de `/proc` et `/sys`, et de la bibliothèque NVML du pilote NVIDIA si elle est présente. Aucun outil lancé, aucune écriture. Une sonde en défaut ou débranchée donne « non disponible ».

**Chronologie Linux :** `/var/log/apt/history.log` ou `dnf5 history`, puis le journal de systemd par `journalctl`. Les faits sont reconnus par leur identifiant de message, jamais par une phrase traduite. Un démarrage qui s'achève sans trace d'arrêt est un arrêt brutal. Un compte sans accès au journal passe par le processus élevé, en lecture seule ; s'il est occupé, la collecte suivante reprend à la même date.

**Programmes Windows (lot 35) :** trois programmes natifs (Native AOT) dans un seul dossier, avec deux bibliothèques communes pour le dessin et le texte. Chaque programme s'ouvre sans les deux autres, mais pas hors de son dossier. Conséquences pour le code, contrôlées à la compilation : pas de `dynamic`, JSON par un contexte généré, XAML rattaché à une classe. Les services de Windows sont appelés par leur nom avec `ComObject`, WMI compris.

**Paquets Linux :** un seul dossier `/usr/lib/axolot` pour les trois programmes et une seule copie de .NET. Le fichier polkit change la phrase de la demande, pas les droits. Remplacer ou retirer AxoLot est refusé tant qu'il est ouvert. Les données restent après le retrait.

## 4. Moteur de sécurité

Toute modification est une **action** décrite par ces données :

| Champ | Exemple |
|---|---|
| Type et cible | Mise en quarantaine de `%TEMP%\abc.tmp` |
| Risque | Faible, moyen, élevé |
| Réversibilité | Réversible, partielle, irréversible |
| Source | Règle et lien de référence |
| État précédent | Empreinte, valeur du registre, état du service |

### Cycle de vie

```text
Proposée > Confirmée > Préparée > Exécutée > Vérifiée
                          |           |
                          v           v
                       Abandonnée   Échec > Restauration

Vérifiée > Annulée
```

1. La cible est revérifiée : elle a pu changer depuis l'analyse.
2. L'intention et la sauvegarde sont écrites dans le journal **avant** l'action. Pour un fichier, la quarantaine est elle-même la sauvegarde, par un renommage indivisible.
3. L'action porte sur le fichier déjà ouvert et contrôlé, pas sur son chemin.
4. Le résultat est contrôlé puis journalisé.
5. Au démarrage suivant, toute action restée « Préparée » est comparée à l'état réel, puis marquée effectuée ou abandonnée dans le journal. Cette reprise ne modifie jamais le système ; l'utilisateur garde la possibilité d'annuler.

### Protection des chemins
- Zones autorisées définies par les règles ; tout le reste est refusé.
- Refus permanents : racines de disque, `Windows` hors zones précises, `Program Files`, Documents, Bureau, Images, dossiers synchronisés.
- Liens symboliques et jonctions jamais suivis. Le chemin final est résolu à partir du fichier ouvert, pour limiter les substitutions entre contrôle et action.
- Fichier verrouillé : ignoré et signalé, jamais forcé.

### Registre et broyeur
- **Orpheline** veut dire : Windows répond « introuvable » pour un fichier sur un disque interne présent. Disque absent, lien sur le chemin, accès refusé, dossier de Windows, commande ambiguë ou programme géré par Windows Installer : l'entrée n'est pas proposée.
- Cinq emplacements seulement : App Paths, Applications (« Ouvrir avec »), Run, Uninstall et SharedDLLs. L'orphelinat est vérifié à nouveau juste avant le retrait.
- Raccourcis : Bureau et menu Démarrer, du compte ou communs à tous. Le fichier .lnk est lu directement, sans l'Explorateur, donc sans rien ouvrir dans le processus admin. Tous les chemins qu'il contient doivent avoir disparu, et Windows ne doit plus connaître la cible sous un autre nom. Un raccourci sans chemin écrit (Store, Windows Installer, outils de Windows) n'est jamais proposé.
- Le broyeur écrit une seule passe de données aléatoires, jusqu'au bout du dernier bloc, puis renomme et supprime. Il refuse les fichiers compressés, chiffrés, en ligne ou à plusieurs noms, que cette méthode n'effacerait pas bien.
- Il n'atteint ni les copies faites ailleurs par un SSD, ni les points de restauration, ni les petites informations jointes au fichier (comme l'adresse de téléchargement).

### Méthodes de retour arrière

| Action | Sauvegarde | Annulation |
|---|---|---|
| Fichier ou cache | Déplacement en quarantaine sur le même volume | Retour à l'emplacement d'origine, sans écraser un nouveau fichier |
| « Libérer maintenant » | Quarantaine, puis purge aussitôt, règles à risque faible seulement. Un fichier dont la mise en quarantaine échoue reste en place | Irréversible, annoncée avant confirmation |
| Paquets NuGet et Cargo | Quarantaine d'un dossier entier, par un seul renommage : Windows le refuse si un seul de ses fichiers est utilisé. Dossiers d'une liste fermée. Un paquet NuGet sans `.nupkg.metadata`, écrit en dernier par NuGet, n'est pas proposé | Retour à l'emplacement d'origine, refusé si l'outil l'a téléchargé à nouveau ou si sa purge a commencé |
| Copie en double | Quarantaine, comme un fichier. Seulement dans les dossiers personnels, et seulement si la copie gardée existe, n'est pas le même fichier sous un autre nom, et a un contenu identique octet par octet au moment du déplacement. Elle reste ouverte en lecture seule jusqu'au déplacement | Retour à l'emplacement d'origine |
| Registre | Valeurs exactes avant modification | Réécriture des valeurs |
| Entrée orpheline du registre | Clé entière ou valeur, avec ses types, dans le journal | Recréée à l'identique, sauf si le programme est revenu. Une clé aux droits particuliers est refusée |
| Raccourci cassé | Quarantaine, comme un fichier. Vérifié cassé juste avant le retrait | Comme un fichier |
| Dossier vide | Chemins des sous-dossiers vides dans le journal. Vérifié vide juste avant le retrait | Dossiers recréés |
| Ancien téléchargement, gros fichier personnel, dossier ajouté | Quarantaine, comme un fichier. Seulement dans les dossiers personnels et ceux que l'utilisateur a ajoutés. Un dossier personnel qui contiendrait tout le profil n'est pas retenu | Comme un fichier |
| Entrée du clic droit, durcissement | Valeurs exactes avant modification | Réécriture des valeurs |
| Application livrée avec Windows | Aucune | Irréversible depuis AxoLot, annoncée. Le Store permet souvent de la réinstaller |
| Version de Windows | Point de restauration de moins de 24 heures. Sans lui, rien n'est installé | Irréversible depuis AxoLot, annoncée. Windows permet le retour pendant 10 jours |
| Fichier broyé | Aucune, par nature | Irréversible, annoncée avant confirmation |
| Démarrage, service, tâche | État précédent | Restauration de l'état |
| Analyse planifiée | Définition précédente de la tâche | Remise en place ou suppression |
| Cache de Windows Update | Dossier renommé à côté de l'original | Remis en place, impossible dès qu'une purge a commencé |
| Désinstallation, mise à jour | Version notée | Irréversible, annoncée avant confirmation |
| Pilote de Windows Update | Copie du pilote actuel s'il a été ajouté à Windows, et point de restauration de moins de 24 heures. Sans l'un ou l'autre, rien n'est installé | Irréversible depuis AxoLot, annoncée ; le rapport indique comment revenir en arrière |
| Mise à jour d'AxoLot | Aucune : l'ancienne version se réinstalle à la main | Irréversible, annoncée avant confirmation |
| Dossier temporaire de Windows | Quarantaine des administrateurs, dans `ProgramData\AxoLot` | Remise en place exacte, impossible après purge |
| DISM, SFC, CHKDSK, TRIM, réseau, cache de l'optimisation de la distribution, purge | Aucune sauvegarde complète | Irréversible, annoncée avant confirmation |

Un point de restauration Windows est un filet supplémentaire : il peut être désactivé ou limité en fréquence par Windows, et n'est donc jamais la seule protection d'une action dite réversible.

### Version de Windows
- Le processus admin ne reçoit qu'un identifiant Windows Update et la version acceptée, comme « 26H2 ». Il retrouve lui-même la mise à jour et refuse si elle annonce une autre version. Un correctif mensuel, qui cite aussi une version, n'est jamais pris pour un passage de version.
- Refus si la version n'est pas plus récente, s'il reste moins de 20 Go, si un redémarrage est en attente, sur batterie, ou sans point de restauration.
- « Réussi » veut dire que Windows est prêt : le changement se termine au redémarrage, que l'utilisateur lance lui-même.

### Pilotes et avancement (version 1.6)
- Le processus admin ne reçoit qu'un identifiant Windows Update et un nom de matériel. Il retrouve lui-même la mise à jour, de type « pilote », et refuse si le matériel ne correspond pas. Les microprogrammes (BIOS…) sont toujours refusés.
- « Réussi » pour Windows Update ne suffit pas : AxoLot relit le périphérique, et une erreur donne l'état « À vérifier ».
- Le pourcentage vient de Windows Update ou de winget, jamais d'une estimation. Sans pourcentage, la barre défile.
- winget ne donne son avancement qu'à un écran : il est lancé dans une [pseudo-console](https://learn.microsoft.com/windows/console/creating-a-pseudoconsole-session) invisible.
- L'avancement ne retient jamais une action : un message que l'interface n'a pas lu est sauté. Fermer la fenêtre n'interrompt pas une installation commencée.

### Outils de Microsoft

Les outils de réparation forment une liste fermée : l'interface envoie un nom, jamais une ligne de commande. Chaque lancement écrit son rapport dans `ProgramData\AxoLot\reports`, ouvert depuis l'historique. Les pilotes sauvegardés vont dans `ProgramData\AxoLot\drivers`. Un outil coupé ou en erreur est marqué « À vérifier », sauf s'il ne modifie rien.

### Réglages d'alimentation

`ActionKind.SetPowerSetting` appartient surtout au moteur **utilisateur** : Windows accepte ces écritures sans droits admin.
- **Une exception** : le ralentissement des programmes en arrière-plan s'écrit dans `HKLM`, donc par le moteur admin. Chaque moteur refuse les réglages de l'autre.
- **Liste fermée** : mode, préférence énergétique, vitesses minimale et maximale, turbo, ralentissement en arrière-plan. `PowerHandler` revérifie la cible, les bornes et le nombre de sortes de cœurs, même si l'interface le demande.
- **Sauvegarde** : les valeurs elles-mêmes sont au journal, jamais « l'ancien plan ». Une valeur illisible, ou que Windows ne laisserait pas remettre, n'est pas modifiée.
- **Retour à l'origine** : un nouveau plan d'actions vers la première valeur trouvée, et non l'annulation du journal, qui refuse à raison une valeur changée depuis.

### Simulation et analyse planifiée

Le mode simulation est un fichier vide, `AppData\Local\AxoLot\simulation`, relu à chaque action. Le moteur refuse alors d'exécuter, d'annuler et de purger, et l'interface n'envoie aucune action au processus élevé. L'analyse planifiée lance `AxoLot.exe --analyse` sans droits admin : elle lit, affiche un avis s'il y a lieu, et ne modifie rien.

### Protection CET désactivée

.NET active par défaut CET, une protection matérielle contre le détournement d'un programme. Elle empêche tout démarrage sur un Windows 10 sans mises à jour récentes, sans message visible. AxoLot la désactive avec l'[option de Microsoft](https://learn.microsoft.com/dotnet/core/compatibility/interop/9.0/cet-support), pour fonctionner aussi sur un PC mal tenu à jour. Ce choix retire une barrière de défense : il est à réexaminer lors de la revue de sécurité du lot 7. Depuis le lot 35, un programme natif démarre sur ce Windows même avec CET (essayé sur la 19045.2006) : la réactiver devient possible, après de nouveaux essais. CFG, l'autre protection de ce type, est activée dans les trois programmes : .NET natif ne le fait pas sans `ControlFlowGuard`.

## 5. Droits administrateur

L'autorisation administrateur est obligatoire (1.5) : elle est demandée une fois, au lancement, et un refus empêche l'ouverture. L'interface n'est jamais élevée elle-même : un deuxième processus, lancé avec l'UAC, garde les droits et sert toutes les demandes jusqu'à la fermeture.

- **Liste fermée** : par exemple `SetServiceStartMode` ou `RunSfc`, avec paramètres typés. Aucune commande libre.
- **Canal privé** : nom aléatoire, accès limité à l'utilisateur, une connexion, identité du processus client contrôlée.
- **Nouvelle validation** côté élevé. Les données de l'interface ne sont pas considérées comme fiables. Un nom contenant un caractère nul est refusé : Windows ne lirait que son début.
- **Dossier temporaire** : les outils lancés en administrateur utilisent `ProgramData\AxoLot\temp`, réservé aux administrateurs, jamais celui de l'utilisateur.
- **Recréation d'un dossier** à l'annulation : un niveau à la fois, le niveau supérieur tenu ouvert, pour qu'il ne soit ni déplacé ni supprimé. Vide, il peut encore devenir une jonction : l'étape suivante est alors refusée et aucun fichier n'y passe.
- **Jonctions** : le processus admin active [RedirectionGuard](https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-process-mitigation-redirection-trust-policy) avant de servir. Ni lui ni les outils qu'il lance ne suivent une jonction créée sans droits admin. C'est un second verrou : si Windows ne connaît pas cette protection, le contrôle de chaque chemin reste seul.
- **Outils système** lancés par chemin absolu, sans interpréteur de commandes.
- **Bibliothèques** : les deux bibliothèques natives sont livrées à côté de l'exe, jamais extraites dans un dossier temporaire modifiable. SQLite est celui de Windows (`winsqlite3`).
- **Limite connue** : un programme malveillant déjà actif dans la session peut viser l'interface ou, en version portable, remplacer l'exe ou une de ses bibliothèques avant la demande UAC. La version installée dans `Program Files` réduit ce risque.
- **Lanceur natif (1.4)** : .NET chargeait une bibliothèque nommée par `CORECLR_PROFILER`, `DOTNET_GCPath` et d'autres variables avant la première ligne de code. Les programmes natifs du lot 35 ignorent les trois variables essayées ; le lanceur reste, comme second verrou. L'UAC ne vise donc jamais l'exe lui-même mais `AxoLotAdmin.exe`, un petit programme C sans dépendance hors de Windows ([native/AxoLotAdmin.c](../native/AxoLotAdmin.c)). Il n'accepte que `<AxoLot|AxoCare|AxoPulse> --elevated <canal> <pid> <sid> <fr|en>`, lance l'exe voisin avec un environnement reconstruit de zéro (dossiers Windows calculés par l'API, aucune valeur héritée) et rend le numéro du processus lancé, que l'interface vérifie ensuite comme avant. Compilé par les Build Tools Microsoft avec ASLR, DEP, CFG et CET.
- **Durée de vie** : celle de l'interface, même fermée brutalement ; une action commencée se termine. Si le processus admin s'arrête avant, la demande suivante rouvre l'UAC.
- **Fermeture demandée par Windows ou l'installateur (1.5.1)** : une fenêtre jamais affichée reçoit la demande. Le processus admin accepte, sauf pendant une action.
- **Contrepartie de l'autorisation unique (1.5)** : un programme malveillant qui prendrait le contrôle de l'interface pourrait envoyer des commandes de la liste fermée sans nouvelle demande UAC, tant qu'AxoLot est ouvert. La confirmation d'AxoLot n'y change rien ; la liste fermée, la revalidation et les sauvegardes limitent les dégâts.
- **Exception** : l'analyse planifiée, en lecture seule, tourne sans droits admin et sans demande.

### Linux (depuis la 2.0 alpha 2)
- **Autorisation** : une fois au lancement, par `pkexec`. L'interface lancée en root est refusée.
- **Canal** : l'entrée et la sortie du processus élevé, que seul son parent possède. Mêmes commandes typées que sous Windows, boucle commune dans `Elevated.cs`.
- **Liste fermée** : recherche et mise à jour de paquets (nom et version exacts, revérifiés), cache d'apt ou de dnf, journaux de plus de 30 jours, lecture du journal depuis une date, journal de santé des SSD NVMe (page 02h, seule commande envoyée au disque). Outils lancés par chemin absolu, sans interpréteur.
- **Durée de vie** : celle de l'interface ; une installation commencée se termine, même si la fenêtre est tuée ou le disque plein.
- **Données admin** : `/var/lib/axolot`, modifiable par root seul, lisible par tous pour l'historique. Limite : un autre compte peut y tenir un verrou de lecture et faire échouer une action.
- **Quarantaine** : sans droits admin. `openat2` refuse tout lien, un bail du noyau repère un fichier ouvert, `renameat2` n'écrase rien ; même disque et même propriétaire exigés.
- **Démarrage** : une copie `Hidden=true` dans `~/.config/autostart`, jamais de changement dans `/etc`.

### Capteurs
La lecture complète exige des droits élevés. Deux modes :

| Mode | Fonctionnement |
|---|---|
| Limité | Aucun droit ni pilote ; données fournies par Windows et les API accessibles |
| Complet | Automatique à l'ouverture si PawnIO est installé, avec l'autorisation du lancement |

**Abandonné au lot 7 :** une tâche planifiée élevée à l'ouverture de session, qui aurait évité la demande UAC. Avec la limite ci-dessus, elle donnerait les droits admin sans aucun accord à un programme malveillant.

- **Processus de lecture** : il envoie un relevé toutes les 2 s et n'accepte aucune commande. Il s'arrête avec l'interface.
- **Valeurs impossibles** : écartées à la lecture et affichées « Non disponible ». Exemple réel : le pilote NVIDIA annonce 593 W au réveil d'une puce limitée à 130 W. Le plafond retenu est le double de la limite donnée par le pilote.
- **Carte graphique dédiée** : si le PC en a une intégrée, elle n'est pas interrogée sur batterie, ni quand Windows dit qu'elle dort, car chaque lecture la réveillerait.
- **PawnIO** : installé par `winget` au travers du moteur de sécurité, limité à ce seul paquet, et désinstallable depuis l'historique.

Un même processus élevé sert deux canaux : les actions, et les relevés, qui n'acceptent aucune commande. Celui d'AxoPulse n'accepte qu'une action, le ralentissement des programmes en arrière-plan (`CreatePowerEngine`), et refuse les commandes `reports` et `space`. La limite est fixée par le programme lancé, jamais par une demande de l'interface.

## 6. Données

| Contenu | Emplacement, version installée ou portable |
|---|---|
| Réglages, historique, journal utilisateur | `%LOCALAPPDATA%\AxoLot` |
| Journal et sauvegardes des actions admin | `%ProgramData%\AxoLot` |
| Quarantaine | Dossier `quarantine` à côté du journal concerné |

Changement du lot 4 : la version portable n'a pas de dossier `data`. Sur une clé USB passée d'un PC à l'autre, le journal du premier aurait été comparé à l'état du second, et la quarantaine aurait changé de volume. Les données restent donc sur le PC concerné.

Les réglages sont relus, modifiés puis enregistrés sous un verrou commun : deux fenêtres ouvertes ne s'écrasent pas. Chaque fenêtre suit les changements des autres.

Les sauvegardes admin ne sont modifiables que par un administrateur. Sinon, un programme malveillant pourrait remplacer une sauvegarde puis la faire restaurer dans une zone système. La version portable laisse donc des traces ; l'écran Réglages l'indique. La désinstallation conserve aussi ces dossiers, et le dit avant de commencer.

### Tables principales
- `sessions`, `actions`, `backups` : sécurité et annulation
- `sensors`, `raw`, `minute` : mesures et agrégats, dans `pulse.db`
- `events`, `programs`, `meta` : faits datés gardés deux ans et dernier inventaire des programmes, dans `events.db`
- `blackbox` : dix minutes de relevés avant un arrêt brutal, gardées 90 jours, dans `pulse.db`
- `wear` : un relevé d'usure par jour et par mesure (SSD, batterie), gardé sans limite, dans `wear.db`
- `alerts`, `settings`

### Conservation par défaut
- Mesure toutes les 2 s, gardée 24 h
- Min, max et moyenne par minute, gardés 90 jours
- Détail par cœur et par moteur graphique : 10 minutes en mémoire, jamais écrit
- Écriture groupée toutes les 30 s, par une seule fenêtre à la fois
- Boîte noire : écriture durable toutes les 5 s, donc jusqu'à environ 5 s perdues lors d'une coupure

Volume écrit mesuré au lot 2 : 56 Ko par minute, soit environ 80 Mo par jour d'utilisation continue. C'est négligeable pour un SSD, l'intervalle est conservé.

## 7. Sources de « Qu'est-ce qui a changé ? »

| Information | Source Windows |
|---|---|
| Applications | Inventaires successifs du registre de désinstallation |
| Pilotes | Journal Kernel-PnP 400, daté par la copie du fichier .inf |
| Matériel | WHEA-Logger, erreurs de disque et NTFS, relance de l'affichage 4101 |
| Durée de démarrage | Diagnostics-Performance 100, droits administrateur |
| Mises à jour | Historique Windows Update |
| Plantages | Kernel-Power 41, EventLog 6008, BugCheck 1001, Application Error 1000, minidumps |
| Températures | Historique AxoPulse |
| Actions AxoLot | Journal interne |

Le moteur repère une proximité dans le temps. Le niveau de confiance augmente seulement avec des preuves directes, comme un pilote nommé dans un rapport de crash. Les événements antérieurs à l'installation d'AxoLot dépendent de ce que Windows a conservé.

### Pannes (lot 6)
- Les événements 41, 6008 et 1001 d'un même redémarrage sont fusionnés. Le code d'arrêt donne une famille de cause, d'après sa [page officielle](https://learn.microsoft.com/windows-hardware/drivers/debugger/bug-check-code-reference2).
- Le processus élevé a une commande de plus, `reports` : sans paramètre et en lecture seule. Elle lit les vidages et les durées de démarrage, rien d'autre.
- Un vidage est traité comme un fichier douteux. Seuls l'en-tête et la liste des pilotes sont lus, avec contrôle de chaque position. Ce format n'est pas documenté en entier par Microsoft : les positions ont été vérifiées sur de vrais rapports de Windows 10 et 11.
- Un pilote n'est nommé que si la page du code dit quel paramètre contient l'adresse fautive. Si l'adresse tombe dans un composant de Microsoft, aucun coupable n'est désigné.
- Boîte noire : SQLite en `synchronous=FULL`, écriture toutes les 5 s. La marque `user_version` retrouvée à 1 à l'ouverture signale un arrêt brutal.

## 8. Règles de nettoyage
Fichiers JSON embarqués dans l'exe, non modifiables depuis l'interface. Chaque règle contient : identifiant, nom, chemins autorisés, exclusions, âge minimal, processus à fermer, risque, source et licence d'origine. Une règle incomplète ou trop large est refusée au chargement et fait échouer les tests.

- Les règles ne visent que des sous-dossiers nommés de `%LOCALAPPDATA%` et `%APPDATA%`. Les mêmes chemins servent de zones autorisées au moteur de sécurité.
- Âge minimal : un seul fichier récent protège tout le dossier qui le contient. La date de création compte autant que celle de modification.
- Un fichier ouvert, ou un programme chargé en mémoire, n'est jamais déplacé.
- Un navigateur ou une application en cours bloque sa règle, à l'analyse puis juste avant l'action.

### Usure (lot 9)
- **SSD NVMe** : journal de santé de la norme NVM Express (page 02h), demandé par `IOCTL_STORAGE_QUERY_PROPERTY` sur un disque ouvert sans aucun droit. Fonctionne sans droits admin ; un SSD SATA n'est pas couvert
- **Batterie** : `powercfg /batteryreport /xml`, écrit dans `%LOCALAPPDATA%\AxoLot\temp` puis effacé. Windows y garde une capacité par semaine, ce qui donne un historique dès la première ouverture
- **Refroidissement** : température moyenne par tranche de charge dans l'historique d'AxoPulse, premier mois face au dernier
- **Tendance** : droite des moindres carrés, seulement à partir de 60 jours et 4 relevés. Seuls les signaux de la norme NVMe (avertissement critique, réserve sous le seuil, usure à 100 %) produisent un avertissement : la batterie n'a pas de seuil reconnu, elle est seulement décrite

## 9. Licences
- **PawnIO** (GPL-2.0 avec exception) : non inclus dans AxoLot. Installé depuis winget après accord.
- **LibreHardwareMonitor** (MPL-2.0) : utilisé sans modification, mention requise.
- **Règles KUDU** (MIT) : attribution obligatoire.
- **Autres composants** : liste et textes complets dans `docs/LICENCES.txt`, livré à côté des exe et ouvert depuis « À propos ». `MonoPosixHelper`, qui ne sert à LibreHardwareMonitor que sous Linux, n'est plus livré.
- **Licence d'AxoLot** : GNU GPL v3 seule (`GPL-3.0-only`), dans le fichier `LICENSE`. Les versions publiées jusqu'au 2 janvier 2027 restent sous MIT. Les composants ci-dessus gardent la leur, compatible avec la GPL v3 : à vérifier avant d'en ajouter un. Une contribution extérieure reste la propriété de son auteur : la licence ne pourrait plus changer sans son accord.

## 9 bis. Langues
Français et anglais. Les textes sont dans `Strings.resx` (interface) et `Messages.resx` (moteur et Windows), avec leur version `.en.resx`. Un test vérifie que les deux langues ont les mêmes clés et les mêmes paramètres.

- **Choix** : réglage « Langue », sinon la langue d'affichage de Windows. Toute autre langue que le français donne l'anglais.
- **Formats** : ceux de Windows si leur langue est celle choisie, sinon `fr-FR` ou `en-US`. L'export CSV et le décodage des outils système gardent toujours les formats régionaux de Windows.
- **Processus élevé** : il reçoit la langue de l'interface en argument, contrôlé (`fr` ou `en`), et ne lit pas le réglage de l'utilisateur.
- **Noms des capteurs** : traduits en français, laissés tels que fournis par le matériel en anglais.
- **Historique** : chaque action garde le texte de sa langue d'origine.
- **Guide d'utilisation** : en français seulement.

## 10. Stratégie de test

| Niveau | Contenu |
|---|---|
| Unitaires | Chemins piégés, jonctions, règles, agrégats, alertes |
| Intégration | Quarantaine et annulation sur dossiers factices, registre dans une clé de test |
| Écrans | Les 37 écrans ouverts sans affichage : erreur, lecture ratée, bouton sans nom ou coupé à 720 points de large. Nettoyage, Quarantaine, Place de Windows, Espace disque et Doublons joués à la souris et au clavier sur un dossier jetable, Alimentation sur des réglages factices |
| Coupure | Processus tué à chaque étape d'une action, puis reprise |
| Processus élevé | Commandes inconnues, paramètres invalides, client non autorisé |
| VM Windows 10 et 11 | Réparation, services, installateur, désinstallation |
| Matériel réel | Comparaison des capteurs avec HWMonitor ou HWiNFO |
