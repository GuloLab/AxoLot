# Audit d'AxoLot 1.11.1 : faire de la place

Fait le 23 décembre 2026 sur un portable sous Windows 11, au commit `2c0f11c`. Analyses en lecture seule ; suppressions essayées seulement sur des fichiers factices. Suite de l'[audit 1.8.2](AUDIT.md), dont les défauts déjà corrigés ne sont pas repris.

**Échelles.** Gravité : critique, majeur, mineur, cosmétique. Effort : S (petit), M (moyen), L (gros). Les défauts E1 à E9 sont corrigés par le [lot 25](PLAN.md), et G1 par le lot 28.

## 1. Résumé

Le moteur de sécurité est fiable. Le point faible était l'écran : on ne pouvait ni choisir un fichier précis, ni voir ce qui occupait vraiment le disque.

**Cinq priorités**
1. Choisir par section, par source et par fichier, avec des cases à cocher (E1).
2. Libérer la place en une seule confirmation, sans perdre la quarantaine pour ceux qui la veulent (E2).
3. Remettre ou supprimer une partie de la quarantaine, au lieu de tout ou rien (E3).
4. Réunir au même endroit caches, anciens téléchargements, dossiers ajoutés, corbeille et ancienne version de Windows (E4, E5).
5. Ajouter les caches de développement documentés : 1,5 Go de plus sur ce PC (E6).

## 2. Défauts : faire de la place

| ID | Écran | Constat | Preuve | Gravité | Correction | Effort |
|---|---|---|---|---|---|---|
| E1 | Nettoyage | Une case par source seulement. Le détail montre les fichiers sans permettre d'en garder un | `CleaningView.cs`, lignes 180 et 215 à 219 : liste de textes | Majeur | Cases à trois états : section, source, fichier | M |
| E2 | Nettoyage | Deux fenêtres de confirmation pour libérer la place : quarantaine, puis suppression | `CleaningView.cs`, lignes 296 et 305 | Mineur | « Libérer maintenant », une confirmation annoncée comme définitive | S |
| E3 | Historique | La purge prend toute la quarantaine. Pour garder un fichier, il faut le retrouver dans le journal et l'annuler | `HistoryView.cs`, lignes 201 à 211 | Majeur | Écran Quarantaine, avec sélection | M |
| E4 | Téléchargements, Mes dossiers | Trois écrans séparés pour la même question : « que puis-je enlever ? » | Menu de la 1.11.1 | Mineur | Section « À vérifier » dans Nettoyage | M |
| E5 | Nettoyage | Le plus gros dossier de ce PC, `Windows.old` (61,6 Go), n'est signalé nulle part dans cet écran | Mesure ci-dessous | Majeur | Le signaler, le mesurer à la demande et ouvrir les réglages de Windows | S |
| E6 | Nettoyage | Les caches de npm, NuGet, Go et du nouveau Teams sont ignorés | 17 règles, 2 399 Mo trouvés | Mineur | Quatre règles, sources ci-dessous | S |
| E7 | Nettoyage | 47 Go de fichiers temporaires gardés, car récents, sans un mot | Seuil de 7 jours de la règle | Mineur | Écrire « Gardé, car trop récent », dès 100 Mo | S |
| E8 | Nettoyage | Un programme ouvert bloque sa règle. Après l'avoir fermé, il faut refaire toute l'analyse | `CleaningView.cs`, ligne 180 | Mineur | Bouton « Revérifier » sur la ligne | S |
| E9 | Moteur | Annulation et purge relisent le journal fichier par fichier | 5 000 fichiers remis en 3,8 s, purgés en 2,4 s | Mineur | Lecture groupée : 2,4 s et 1,1 s | S |

## 3. Défauts : le reste d'AxoLot

| ID | Sujet | Constat | Preuve | Gravité | Correction | Effort |
|---|---|---|---|---|---|---|
| G1 | Tests | Aucun test du dépôt n'ouvre un écran. Un défaut comme « la flèche bas décoche un fichier » passe inaperçu : il a été trouvé à la main pendant ce lot | Aucune référence à Avalonia.Headless dans `tests/` | Majeur | Ouvrir les 34 écrans hors affichage et rejouer Nettoyage et Quarantaine sur des dossiers factices | M |
| G2 | Compilation | La compilation en parallèle échoue parfois : le fichier d'une application est tenu par un autre processus. Relancer suffit | Plusieurs échecs, puis 6 réussites sur 6 sans rien changer. Jamais vu avec `-m:1` (5 essais) ni dans un autre dossier. Cause non trouvée | Mineur | Si cela revient, noter quel processus tient le fichier | S |
| G3 | Espace disque | On voit les plus gros fichiers sans pouvoir agir | Écran en lecture seule, par choix | Mineur | Quarantaine depuis cette liste, dossiers personnels seulement | M |
| G4 | Doublons | Aucune aide pour cocher vite, par exemple « garder la plus ancienne » | Rien de coché d'avance, par choix (CARE-12) | Mineur | Bouton d'aide par groupe, jamais automatique | S |
| G5 | Textes | Trois textes sans usage : `HomeRingLabel`, `HomeLive`, `HomeFindings` | Recherche dans tout le code | Cosmétique | Les retirer | S |

**Contrôlé, sans défaut trouvé**
- Paquets : aucun n'a de faille connue de NuGet. Les seules versions plus récentes changent de version majeure.
- Suppressions et registre : chaque écriture dans le système est faite par un gestionnaire du moteur. Les autres `File.Delete` ne touchent qu'aux fichiers d'AxoLot. Contrôle fait par recherche de texte.
- Langues : 1 273 textes en français et en anglais, mêmes clés et mêmes paramètres.
- Raccourcis assumés dans le code : 14 commentaires `ponytail:`, tous avec leur limite.

## 4. Où est la place sur ce PC

| Source | Taille | Niveau | Retour possible | Droits | Décision |
|---|---|---|---|---|---|
| `Windows.old` | 61,6 Go | À décider par toi | Non, et on perd le retour à l'ancienne version | Admin | Signalé, laissé à Windows ([source](https://learn.microsoft.com/windows-hardware/manufacture/desktop/dism-uninstallos-command-line-options)) |
| Fichiers temporaires | 47,1 Go | Récents pour la plupart | Oui, quarantaine | Aucun | Règle existante, seuil de 7 jours gardé |
| `Windows\Installer` | 6,6 Go | Risqué | Non | Admin | Refusé |
| Téléchargements | 4,8 Go | À vérifier | Oui, quarantaine | Aucun | Lot 25, plus de 30 jours |
| Paquets NuGet (`global-packages`) | 2,3 Go | À vérifier | Retéléchargeable | Aucun | Lot 26 proposé ([source](https://learn.microsoft.com/nuget/consume-packages/managing-the-global-packages-and-cache-folders)) |
| Cache npm | 862 Mo | Sans risque | Retéléchargeable | Aucun | Lot 25 ([source](https://docs.npmjs.com/cli/v11/commands/npm-cache)) |
| Cache HTTP de NuGet | 620 Mo | Sans risque | Retéléchargeable | Aucun | Lot 25 (même source que ci-dessus) |
| Cache de Go | Absent ici | Sans risque | Recréé | Aucun | Lot 25 ([source](https://pkg.go.dev/cmd/go)) |
| Cache du nouveau Teams | Absent ici | Sans risque | Recréé | Aucun | Lot 25 ([source](https://learn.microsoft.com/troubleshoot/microsoftteams/teams-administration/clear-teams-cache)) |
| Magasin de composants (WinSxS) | Non mesuré | Sans risque avec l'outil de Windows | Non | Admin | Lot 27 ([source](https://learn.microsoft.com/windows-hardware/manufacture/desktop/clean-up-the-winsxs-folder)) |
| Optimisation de la distribution | Vide ici | Sans risque avec l'outil de Windows | Non | Admin | Lot 27 ([source](https://learn.microsoft.com/powershell/module/deliveryoptimization/delete-deliveryoptimizationcache)) |
| `Windows\Temp` | Illisible sans admin | Sans risque après 7 jours | Oui, quarantaine | Admin | Lot 27 ([source](https://learn.microsoft.com/windows-server/administration/windows-commands/cleanmgr)) |

**Écartés, et pourquoi**
- `Windows\Installer` et Package Cache (1,1 Go) : ils servent à réparer et à désinstaller les programmes.
- Magasin pnpm (675 Mo) : ses fichiers sont liés à ceux des projets. Les supprimer peut ne rien libérer. L'outil officiel est `pnpm store prune`.
- Playwright (701 Mo), puppeteer (512 Mo), `_npx` (449 Mo) : navigateurs et outils installés, pas de simples caches.
- uv, Yarn, Gradle, JetBrains : l'emplacement ou le vidage complet n'est pas assez documenté, ou des réglages y sont mêlés.
- Journaux CBS (418 Mo) : utiles pour comprendre une réparation de Windows.
- Adobe, Vivaldi, Opera, versions d'essai de Discord : page officielle non consultée. Pas de source, donc pas de règle.

## 5. Parcours

| Geste | 1.11.1 | Lot 25 |
|---|---|---|
| Libérer tous les caches sans risque | 5 clics, 2 confirmations | 3 clics, 1 confirmation |
| Garder un seul fichier d'une source | Impossible | Décocher sa ligne |
| Supprimer une partie de la quarantaine | Impossible | Cocher, supprimer, confirmer |
| Trouver ses anciens téléchargements | Autre écran | Même écran, plus bas |

## 6. Lots proposés

Les lots 25, 27 et 28 sont réalisés et décrits dans le [plan](PLAN.md). Les autres attendent ton choix.

- **Lot 26 : paquets de développement.** NuGet `global-packages`, puis Cargo, dans « À vérifier ». Validé quand un projet factice se recompile après nettoyage et que rien n'est coché d'avance.
- **Lot 27 : place tenue par Windows.** Magasin de composants, optimisation de la distribution et `Windows\Temp`, par des commandes admin typées. Validé quand chaque action a été essayée dans une VM et annoncée comme irréversible si elle l'est. Sans `/ResetBase`, qui empêche de désinstaller les mises à jour.
- **Lot 28 : écrans testés automatiquement** (G1). Validé quand un écran cassé exprès fait échouer les tests.
- **Lot 29 : agir depuis Espace disque et Doublons** (G3, G4). Validé quand un fichier hors des dossiers personnels est refusé.

**Ordre conseillé :** 26, puis 29.

## 7. Non vérifié

- Lecteur d'écran : les noms sont présents dans le code, aucun n'a été écouté.
- Écrans avec droits admin, version publiée, VM Windows, Windows 10.
- Un vrai Mac. Sous macOS, le code est seulement compilé.
- Go et Teams : règles essayées sur des dossiers factices, ces programmes n'ayant pas de cache sur ce PC.
