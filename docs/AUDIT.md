# Audit d'AxoLot 1.8.2 pour Windows

Fait le 19 décembre 2026, en lecture seule, sur un portable i7-13700HX sous Windows 11 26H2. Aucun code ni réglage du PC n'a été modifié.

Comparé à [KUDU 3.17.0](https://github.com/AdventDevInc/kudu) (code lu au commit `29f2d67`, programme non lancé) et à [HWMonitor](https://www.cpuid.com/softwares/hwmonitor.html) (page officielle).

**Échelles.** Gravité : critique, majeur, mineur, cosmétique. Intérêt : de 1 à 5. Effort : S (petit), M (moyen), L (gros). « Hypothèse » signale ce qui n'est pas prouvé.

## 1. Résumé

AxoLot est solide : ses 41 écrans s'ouvrent sans erreur, et aucun défaut critique n'a été trouvé.

**Points forts**
1. Chaque action s'annule une par une quand c'est possible, et chaque constat montre sa preuve.
2. Les pannes sont expliquées en français, avec une chronologie et une boîte noire.
3. Les textes courants sont bien contrastés, et chaque bouton ou interrupteur a un nom pour les lecteurs d'écran.

**Cinq priorités**
1. Le nettoyage ne libère pas l'espace : il faut encore vider la quarantaine dans un autre écran (D1).
2. Des protections éteintes sont décrites comme si elles étaient actives (D2).
3. Rien ne dit quel programme ralentit le PC (F1).
4. Les erreurs matérielles et surchauffes répétées n'apparaissent pas à l'accueil (D3).
5. Avec 41 écrans et aucune recherche, une fonction est difficile à trouver (F2).

**Verdict :** finir les gestes existants et rendre les textes exacts avant d'ajouter des fonctions.

## 2. Défauts

| ID | Écran | Constat | Preuve | Gravité | Correction proposée | Effort |
|---|---|---|---|---|---|---|
| D1 | Nettoyage | Après « Nettoyer », aucun espace n'est libéré. Un texte renvoie vers Historique, sans bouton. Il faut 8 clics en tout | Texte `CleanDone`, [Strings.resx:155](../src/AxoLot.UI/Strings.resx#L155). L'accueil n'en parle qu'après 7 jours : [Checks.cs:108](../src/AxoLot.Home/Checks.cs#L108) | Majeur | Garder la quarantaine et proposer aussitôt « Libérer 2,27 Go », annoncé comme définitif | S |
| D2 | Confidentialité, Durcissement | Interrupteur éteint, le texte affirme quand même « Windows n'apprend plus de ce que tu tapes ». On peut se croire protégé. Une phrase en haut d'écran explique le sens de l'interrupteur, mais pas l'état de chaque ligne | Même texte dans les deux états : [ProtectionViews.cs:78](../src/AxoLot.Care.Windows/ProtectionViews.cs#L78), [Strings.resx:507](../src/AxoLot.UI/Strings.resx#L507) | Majeur | Écrire l'état (« Protégé » ou « Non protégé »), puis l'effet au conditionnel | S |
| D3 | Accueil | 62 erreurs corrigées du contrôleur NVMe, 50 de la carte NVIDIA et des surchauffes à 100 °C sont dans Pannes ou Chronologie. L'accueil n'en dit rien | L'accueil ne lit que les arrêts brutaux : [Checks.cs:33](../src/AxoLot.Home/Checks.cs#L33), [Facts.cs:13](../src/AxoLot.Home/Facts.cs#L13) | Mineur : des erreurs corrigées ne prouvent pas une panne | Un « Conseil » au-delà d'un seuil écrit et sourcé, avec un lien vers Pannes | S |
| D4 | AxoPulse | L'objectif de mémoire n'est pas atteint. Déjà noté dans le [plan](PLAN.md) | Relevé du jour, fenêtre ouverte : 132 + 144 Mo. Objectif : 150 Mo | Mineur | Mesurer ce qui pèse dans le processus de lecture avant de toucher au code | M |
| D5 | Écrans avec recherche | Le texte d'aide des champs est trop sombre | Contraste mesuré sur capture : 2,77. Minimum AA : [4,5, texte d'aide compris](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html) | Mineur | Retirer l'atténuation, sans doute celle du thème (hypothèse) : la couleur choisie est la bonne | S |
| D6 | Capteurs | À 1000 points de large, dix noms sont coupés. « Cœur performant 1 » à « 8 » deviennent identiques | Quatre colonnes fixes de 490 points : [SensorsView.cs:20](../src/AxoLot.Pulse/SensorsView.cs#L20). Rien de coupé à 800, 1240 et 1920 | Mineur | Réduire les colonnes de chiffres | S |
| D7 | Historique | « Échec, rien n'a changé » est suivi de « Le résultat n'a pas pu être confirmé » | Les deux textes sont posés ensemble : [SafetyEngine.cs:165](../src/AxoLot.Core/SafetyEngine.cs#L165) et [175](../src/AxoLot.Core/SafetyEngine.cs#L175) | Mineur | Dire « La commande s'est terminée, mais la version n'a pas changé » | S |
| D8 | Presque tous | Le menu et le titre diffèrent : « Historique » ouvre « Machine à remonter », « Durcissement » ouvre « Fermer des portes rarement utiles » | Textes `HistoryTitle`, `HardenTitle`, `TimelineTitle`, `RecoveryTitle` | Mineur | Reprendre le nom du menu en titre, et la formule en sous-titre | S |
| D9 | 12 écrans | L'écran s'ouvre presque vide et attend un clic, même pour une simple lecture | Captures de Nettoyage, Registre, Dossiers vides, Téléchargements, etc. | Mineur | Lancer seules les analyses locales courtes. Garder à la demande le réseau, les analyses longues et le Broyeur | M |
| D10 | Espace par programme | L'écran dit d'aller dans Désinstaller, sans bouton pour y aller | [Strings.resx:1178](../src/AxoLot.UI/Strings.resx#L1178) | Cosmétique | Ajouter « Désinstaller » sur chaque ligne | S |
| D11 | Démarrage, Tâches planifiées | Des noms techniques sont affichés tels quels : `MicrosoftEdgeAutoLaunch_0D25…` | Captures, [SystemView.cs:84](../src/AxoLot.Care.Windows/SystemView.cs#L84) | Mineur | Afficher le nom du programme lu dans le fichier. Garder le nom technique en petit | S |
| D12 | Accueil | À 800 points, une tuile seule occupe une rangée, deux fois. « À faire en premier » descend d'autant | Capture à 800 points | Cosmétique | Passer à deux tuiles par rangée | S |
| D13 | Plusieurs | Quatre verbes pour le même geste : Analyser, Rechercher, Chercher, Mesurer | [Strings.resx:135](../src/AxoLot.UI/Strings.resx#L135), [209](../src/AxoLot.UI/Strings.resx#L209), [376](../src/AxoLot.UI/Strings.resx#L376) et [819](../src/AxoLot.UI/Strings.resx#L819) | Cosmétique | « Analyser » partout. « Rechercher » pour les champs | S |
| D14 | Tous | Pluriels écrits « 1 point(s) » | 56 lignes de Strings.resx, 48 en anglais | Cosmétique | Deux textes, singulier et pluriel, pour les phrases les plus vues | M |
| D15 | Usure, version anglaise | « cycles : 15 Une batterie récente… » sans point. En anglais, la tuile affiche « Memory » deux fois | [WearView.cs:121](../src/AxoLot.Home/WearView.cs#L121), [SensorNames.resx:43](../src/AxoLot.Pulse/SensorNames.resx#L43) | Cosmétique | Ajouter le point. Écrire « Usage » en anglais | S |

## 3. Fonctions manquantes

Chaque absence a été vérifiée dans le code d'AxoLot.

| ID | Fonction | Utilité concrète | Présente chez | Source officielle | Intérêt | Effort | Risque |
|---|---|---|---|---|---|---|---|
| F1 | Programmes les plus gourmands (processeur, mémoire, disque) | Savoir ce qui ralentit le PC. Lecture seule, sans fermer de programme. Déjà noté « non repris » dans le [plan](PLAN.md) | KUDU | [Temps processeur](https://learn.microsoft.com/dotnet/api/system.diagnostics.process.totalprocessortime), [mémoire](https://learn.microsoft.com/dotnet/api/system.diagnostics.process.workingset64), [lectures et écritures](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-getprocessiocounters) | 5 | M | Nul |
| F2 | Recherche d'un écran ou d'une fonction, avec Ctrl+K | Trouver « pilotes » ou « batterie » sans ouvrir huit menus | Non vérifié | Sans objet | 4 | S | Nul |
| F3 | Corbeille : taille, puis vidage | Geste courant, absent aujourd'hui. Le vidage est irréversible et doit être annoncé | KUDU | [Taille](https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shqueryrecyclebinw), [vidage](https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shemptyrecyclebinw) | 4 | S | Moyen |
| F4 | Enregistrer une session (un jeu, un rendu) | Voir après coup minimum, moyenne, maximum et alertes. L'historique et Avant/après en font déjà une partie | KUDU | Sans objet : mesures d'AxoPulse | 3 | M | Nul |
| F5 | Accueil au premier lancement | Trois phrases : ce que fait AxoLot, ce qu'il ne fait pas, par où commencer | Non vérifié | Sans objet | 3 | S | Nul |
| F6 | Vérifier s'il existe une nouvelle version d'AxoLot, sur demande | Aujourd'hui, rien ne l'indique | KUDU, avec installation automatique | À définir : il faut d'abord un lieu de publication | 3 | S | Faible |
| F7 | État du TRIM des SSD | Savoir si l'entretien est fait. Lecture d'abord, lancement ensuite | KUDU | [Optimize-Volume](https://learn.microsoft.com/powershell/module/storage/optimize-volume) | 2 | M | Faible |
| F8 | Raccourcis cassés | Retirer les raccourcis vers un programme disparu, avec quarantaine | KUDU | À trouver avant de coder | 2 | S | Faible |

Par rapport à HWMonitor, AxoLot couvre déjà les mêmes familles : tensions, températures, puissances, courants, ventilateurs, disques et batterie. La surveillance à distance de la version PRO n'est pas retenue.

## 4. Interface, écran par écran

### Nombre de clics par tâche

Compté dans le code, fenêtre large, depuis l'accueil.

| Tâche | Clics | Verdict |
|---|---|---|
| Première ouverture : connaître l'état du PC | 0 | Bon, mais rien n'explique AxoLot |
| Libérer de l'espace | 8 | Trop long. 5 avec D1 |
| Comprendre pourquoi le PC est lent | Impossible | F1 |
| Comprendre un plantage | 2 | Bon : le dernier plantage est déjà ouvert |
| Surveiller une température pendant un jeu | 3 | Bon : mini-fenêtre et alerte |
| Annuler une action | 4 | Bon |

### Nettoyage, après l'action

```text
Avant   19 474 fichiers en quarantaine, soit 2,27 Go.
        Pour libérer l'espace, purge la quarantaine dans Historique.

Après   2,27 Go mis de côté. Rien n'est encore supprimé.
        [ Libérer 2,27 Go maintenant ]   [ Garder, je vérifie d'abord ]
        Libérer est définitif : ces fichiers ne pourront plus être remis en place.
```

### Confidentialité et Durcissement

```text
Avant   Saisie et écriture                                        (éteint)
        Windows n'apprend plus de ce que tu tapes ou écris.

Après   Saisie et écriture                    Non protégé         (éteint)
        Si tu l'actives, Windows n'apprendra plus de ce que tu tapes.
        Les suggestions seront moins personnelles.
```

### Performance

```text
Avant   Processeur 92 %     Mémoire 81 %     Disque 100 %
        (aucun programme nommé)

Après   Processeur 92 %     Mémoire 81 %     Disque 100 %
        Ce qui occupe ton PC en ce moment
        Programme A      processeur 61 %    1,8 Go    2 Mo/s
        Programme B      processeur 12 %    0,4 Go    95 Mo/s
        Lecture seule. [ Ouvrir le Gestionnaire des tâches ]
```

Les valeurs du dernier schéma sont des exemples.

### Autres écrans à changer

- **Accueil :** conseil sur les erreurs matérielles répétées (D3) et deux tuiles par rangée en fenêtre étroite (D12).
- **Capteurs :** noms entiers à 1000 points (D6).
- **Historique :** un seul message par échec (D7).
- **Démarrage et Tâches planifiées :** nom du programme en premier (D11).

## 5. À simplifier, fusionner ou retirer

Cible : passer de 41 à environ 34 écrans, sans perdre de fonction.

| Aujourd'hui | Proposition | Raison |
|---|---|---|
| Espace disque + Gros fichiers | Un écran, deux onglets | Même code et même longue mesure, lancée deux fois : [CareWindows.cs:26](../src/AxoLot.Care.Windows/CareWindows.cs#L26) |
| Réparation + Réseau + Entretien du disque | Un écran « Réparation », trois parties | Même vue. Réseau et Entretien n'ont que deux lignes chacun |
| Antivirus | Dans Sécurité | Deux lignes seulement |
| Place libre | Dans Espace disque | Même sujet |
| Analyse planifiée | Dans Préférences | Un écran entier pour une seule liste déroulante |
| Espace par programme | Colonne de tri dans Désinstaller | L'écran renvoie déjà vers Désinstaller |
| « Créer un point de restauration », présent deux fois | Le garder dans Récupération, avec un lien depuis Réparation | Doublon |

## 6. Écarté, et pourquoi

| Idée | Raison |
|---|---|
| Mode jeu de KUDU | Ferme des programmes, change des services et promet de la performance : contraire aux règles |
| Moteur antivirus YARA | Microsoft Defender est déjà piloté, choix du [PRD](PRD.md) |
| Fuites de mots de passe, Cloud, failles connues | Compte en ligne ou envoi de données : contraire au « 100 % local » |
| Optimisation de bases de données, nettoyage du PATH | Risque réel pour un gain faible |
| Mise à jour automatique d'AxoLot | Aucune modification sans accord. Seule la vérification à la demande est gardée (F6) |
| Historique d'accès à la caméra et au micro | Utile, mais la page de Microsoft consultée ne documente pas cette donnée. À revoir si une source est trouvée |
| Thème clair | Aucun besoin exprimé |
| Noms de matériel coupés dans Performance | Le nom complet s'affiche au survol des jauges : [PerformanceView.cs:130](../src/AxoLot.Pulse/PerformanceView.cs#L130) |
| Boutons inactifs peu contrastés (3,15) | La norme WCAG ne l'exige pas pour un bouton inactif |

## 7. Plan proposé

### Lot 19 : dire vrai et finir le geste (recommandé en premier)
Contenu : D1, D2, D3, D5, D6, D7, D10, D12, D15.

**Validé quand :** libérer de l'espace prend 5 clics ; aucun texte d'une protection éteinte ne la dit active ; aucun nom de capteur n'est coupé aux quatre largeurs ; le texte d'aide atteint 4,5 ; la libération est essayée sur des dossiers factices puis en VM.

### Lot 20 : « Pourquoi mon PC est lent ? »
Contenu : F1, F2, F3.

**Validé quand :** un programme de test qui charge le processeur sort premier de la liste ; les valeurs concordent avec le Gestionnaire des tâches ; chaque écran se trouve au clavier ; la corbeille est essayée en VM ; la charge d'AxoPulse réduit reste sous 1 %.

### Lot 21 : menus plus courts
Contenu : partie 5, D8, D9, D11, D13, F4, F5. D14 si le temps le permet.

**Validé quand :** aucune fonction n'a disparu, liste comparée avant et après ; chaque titre reprend le nom du menu ; les écrans s'ouvrent sans erreur en français et en anglais.

**Plus tard :** D4, F6, F7 et F8. Faits au lot 22, voir le [plan](PLAN.md).

## 8. Ce que je n'ai pas pu vérifier

- **Clavier et Narrateur :** les noms des boutons ont été contrôlés par programme, sans parcours réel au clavier ni écoute.
- **Échelles de Windows à 100, 150 et 200 % :** non essayées. Seules les largeurs 800, 1000, 1240 et 1920 l'ont été.
- **Écrans :** affichés hors de l'écran, sans droits administrateur. Les capteurs complets et les actions n'ont pas été rejoués.
- **Temps d'ouverture :** ma mesure inclut l'attente de l'accord de Windows, elle est inutilisable. Le [plan](PLAN.md) donne 0,8 à 1,3 s pour une version précédente.
- **Processeur :** AxoPulse a pris 0,27 % au total pendant 20 s, fenêtre ouverte. Non mesuré en fenêtre réduite.
- **Mémoire :** les deux processus partagent une partie de leurs 276 Mo, donc le total réel est plus bas.
- **Alerte pendant un jeu en plein écran :** non essayée.
- **KUDU :** code lu, programme non lancé. **HWMonitor :** page officielle lue.
- **Matériel :** un seul portable. Ni PC fixe, ni vrai PC Linux, ni vrai Mac. Les versions Linux et macOS sont hors de cet audit.
