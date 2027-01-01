# Audit : faut-il migrer AxoLot vers Rust ?

Fait le 1er janvier 2027 sur AxoLot 1.13.1 pour Windows. Aucun code du dépôt n'a été modifié.

**Suite :** le lot A est devenu le [lot 34](PLAN.md), fait le même jour. Il complète cet audit sur un point : après un redémarrage du PC, le premier programme ouvert est à peine plus rapide. Le lot B est devenu le [lot 35](PLAN.md) : les programmes sont natifs et aucun capteur n'est perdu. Les améliorations 2 à 4 de la partie 7 y sont faites.

**Marques.** [mesuré] : essai du jour. [code] : vu dans le dépôt. [source] : page officielle ou dépôt public. [hypothèse] : non prouvé.

## 1. Décision

**Non. Rester en .NET et changer la façon de publier AxoLot (option B).**

- **Raison :** compilé d'avance, .NET donne déjà presque tous les gains attendus de Rust. Le reste de la mémoire vient surtout des pilotes graphiques.
- **Coût :** un lot pour ouvrir AxoLot deux fois plus vite, programme déjà en cache, et diviser par deux sa taille installée. Un second lot, à l'essai, pour aller plus loin.
- **Confiance :** élevée contre la réécriture complète, moyenne sur le second lot : les relevés complets n'ont pas pu être essayés.
- **Ce qui ferait changer d'avis :** la fin du support de .NET sans remplaçant, l'abandon de LibreHardwareMonitor, ou une bibliothèque Rust couvrant autant de capteurs.

## 2. Problèmes réels

| Problème | Preuve | Origine | Rust le règle ? | .NET le règle ? |
|---|---|---|---|---|
| Mémoire d'AxoPulse au-dessus de 150 Mo, partage compris | [PLAN, lot 22](PLAN.md) : 47 Mo pour la fenêtre, 70 pour le lecteur, dont 48 de pilotes [code] | Pilotes, puis .NET | En partie | En partie, et presque autant (partie 3) |
| Trois programmes, trois copies de .NET : 296 Mo installés | [mesuré] | Choix de publication | Oui | Oui : 142 Mo avec un dossier commun [mesuré] |
| Des variables d'environnement font charger du code dans .NET avant AxoLot | `DOTNET_GCName` piégé arrête la version actuelle [mesuré]. Contourné par [AxoLotAdmin.c](../native/AxoLotAdmin.c) [code] | .NET | Oui | Oui en Native AOT : les trois variables essayées sont ignorées [mesuré] |
| Protection CET désactivée, pour démarrer sur un Windows 10 ancien | [Directory.Build.props](../Directory.Build.props) [code] | .NET | Oui [hypothèse] | À essayer en VM : AOT a son propre réglage [[source](https://learn.microsoft.com/dotnet/core/deploying/native-aot/security)] |
| Windows 10 22H2 absent de la liste de .NET 10 | [[source](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md)] | Microsoft | Oui : Rust annonce « Windows 10+ » [[source](https://doc.rust-lang.org/nightly/rustc/platform-support.html)] | Non |
| Une structure Windows déclarée à la main avait une taille fausse. Corrigé | [PLAN, ligne 275](PLAN.md) [code] | Conception | Oui, types fournis par Microsoft | Oui, types générés par [CsWin32](https://github.com/microsoft/CsWin32) |

Le processeur n'est pas un problème : 0,01 à 0,03 % en fenêtre réduite, relevés limités [mesuré], pour un objectif de 1 %. L'ouverture non plus : environ une seconde [mesuré], pour un objectif de 3 s.

## 3. Mesures

**Conditions.** Portable i7-13700HX, 64 Go, Windows 11 26H2. Copie du dépôt dans un dossier temporaire, modifiée pour le banc : pas de demande UAC, données à part, fenêtre hors écran, chronomètre. Ouverture : médiane de 10 essais après un premier écarté, jusqu'à la première image, donc programme déjà en cache. Mémoire : médiane de 3 essais, 60 s après l'ouverture, fenêtre réduite, relevés limités.

| AxoPulse | Actuel | B1 : dossier commun et ReadyToRun | B2 : Native AOT | Objectif du PRD |
|---|---|---|---|---|
| Ouverture | 923 ms | 475 ms | 74 ms | 3 s |
| Ouverture d'AxoLot | 1 000 ms | 534 ms | 117 ms | 3 s |
| Mémoire propre | 82 Mo | 82 Mo | 73 Mo | - |
| Mémoire, partage compris | 184 Mo | 185 Mo | 133 Mo | 150 Mo |
| Processeur | 0,02 % | 0,02 % | 0,01 % | 1 % |
| Installé, les trois programmes | 296 Mo | 142 Mo | 105 Mo | - |
| Version portable (zip) | 127 Mo | 62 Mo | 42 Mo | - |
| Compression proche de l'installateur | 35 Mo | 43 Mo | 22 Mo | - |
| 14 lectures du système | 14 sur 14 | 14 sur 14 | 9 sur 14, et des pertes cachées | 14 |
| Capteurs limités lus | 105 valeurs | Non mesuré | 105 valeurs | 105 |

Tout le tableau est [mesuré], sauf les objectifs.

**Lecteur de capteurs seul, relevés limités :** 62 Mo de mémoire propre aujourd'hui, 50 Mo en AOT [mesuré, un seul essai]. Rust n'aurait à gagner que sur ce qui reste hors des pilotes, soit quelques Mo [hypothèse, d'après les 48 Mo du PLAN].

**Essais écartés**
- **ReadyToRun sans dossier commun :** 357 ms, mais 458 Mo installés et 74 Mo compressés [mesuré].
- **Élagage ajouté à ReadyToRun :** pas plus rapide que ReadyToRun seul. WMI ne répond plus et l'accueil d'AxoLot s'arrête net sur une erreur mémoire [mesuré].

**Le piège de l'AOT.** Tel quel, AxoPulse ne démarre pas. Il a fallu, dans la copie, générer le JSON à la compilation (une vingtaine de lignes) et conserver les ressources d'AxoLot.UI. AxoLot s'ouvre alors, mais **son accueil n'affiche plus le conseil sur les 11 erreurs du contrôleur NVMe**, sans message d'erreur. Il indique 8 contrôles non vérifiés au lieu de 3. Résultat identique à deux reprises [mesuré]. Publier cette version serait contraire à la priorité « exactitude des mesures ».

## 4. Comparaison des options

| | A. Ne rien changer | B. Optimiser .NET | C. Rust ciblé | D. Tout réécrire |
|---|---|---|---|---|
| Sécurité | Inchangée | Injection fermée si AOT | Injection fermée, mais deux langages à relire | Code éprouvé perdu |
| Exactitude | Inchangée | Inchangée en B1. À prouver en B2 | Capteurs perdus | Capteurs perdus |
| Mémoire | 184 Mo | 185, puis 133 Mo | Proche de B2 [hypothèse] | Proche de B2, selon l'interface [hypothèse] |
| Taille installée | 296 Mo | 142, puis 105 Mo | Plus que B : .NET reste | La plus petite [hypothèse] |
| Ouverture | 0,9 s | 0,5, puis 0,1 s | Inchangée : l'interface reste en .NET | Comparable à B2 [hypothèse] |
| Coût [hypothèse] | 0 | 1 lot, puis 2 à 3 | 6 à 12 lots | 25 à 40 lots |
| Risque | Nul | Faible, puis moyen | Élevé | Très élevé |
| Retour arrière | - | Deux réglages et l'installateur | Garder les deux versions | Aucun en pratique |

**Base du coût de D :** le PLAN compte 33 lots et trois systèmes. Il faudrait refaire environ 20 900 lignes, et les 254 méthodes de test, avant de retrouver les fonctions actuelles. Linux et macOS, encore en préversion, seraient gelés pendant ce temps.

**Option C, partie par partie**

| Partie | Verdict |
|---|---|
| Lanceur admin | Aucun gain. Le programme C fait 113 lignes et 139 Ko, sans dépendance [code] |
| Lecteur de capteurs | Perte de capteurs, pour quelques Mo (partie 5) |
| Processus élevé | À refuser. L'aperçu de l'interface utilise les mêmes actions que le processus admin ([WindowsSafety.cs:62](../src/AxoLot.Windows/WindowsSafety.cs#L62)) : il faudrait les écrire deux fois, et un écart fausserait l'aperçu |
| Moteur de sécurité | À refuser. Partagé par les trois systèmes, et son risque est dans la logique, pas dans la mémoire |

**Ce que Rust changerait à la sécurité**
- **Supprimé :** l'injection par les variables de .NET. L'AOT le fait aussi.
- **Inchangé :** jonctions, chemins, fichiers changés entre l'aperçu et l'action, liste fermée, programme hostile dans la session.
- **Ajouté :** des blocs `unsafe` autour des appels à Windows, de nouvelles dépendances, et la réécriture de protections déjà essayées en VM. C# protège déjà la mémoire hors de ces appels.

## 5. Faisabilité par brique

Versions relevées sur crates.io et GitHub le 1er janvier 2027.

| Brique | Équivalent Rust | État | Manque | Verdict |
|---|---|---|---|---|
| Capteurs du processeur | [pawnio-rs](https://github.com/latence-labs/pawnio-rs) 0.1.0 | Publié le 24 décembre 2026, 91 téléchargements | Recul, AMD avant la famille 17h | Partiel |
| Carte mère et ventilateurs | pawnio-rs | Une douzaine de puces Nuvoton et ITE | [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) en déclare plus de 60. Aucun contrôleur embarqué annoncé, or les portables en dépendent souvent [hypothèse] | **Bloquant** |
| Carte NVIDIA | nvml-wrapper 0.13.0 | Actif | Mesures propres à NvAPI | Partiel |
| Cartes AMD et Intel, santé des SSD, barrettes | Aucun équivalent complet trouvé | - | À écrire | **Bloquant** |
| Interface | Slint 1.19.1 | Rendu logiciel et accessibilité présents | Mention obligatoire de Slint. Menus surgissants « assez basiques » selon [ses auteurs](https://slint.dev/blog/making-slint-desktop-ready) | Partiel |
| Interface | egui 0.38.1 | Accessibilité présente | Rendu logiciel non annoncé, ruptures à chaque version | Partiel |
| Interface | iced 0.14.0 | Rendu logiciel présent | « Expérimental », accessibilité non annoncée | Bloquant |
| Interface | Tauri 2.13.1 | Actif | Un moteur web entier (WebView2), contraire au but | Bloquant |
| COM, services, pare-feu, tâches, Windows Update, console | windows 0.101.0, par Microsoft | Modules présents | - | Prêt |
| WMI | wmi 0.18.4 | Actif | - | Prêt |
| SQLite | rusqlite 0.44.0 | Actif | Option pour le SQLite de Windows non trouvée : il faudrait en livrer un | Partiel |
| Tests des 37 écrans | Variable selon l'interface | Non essayé | Tout à réécrire | Partiel |

**Le même sujet en .NET avance :** LibreHardwareMonitor a intégré la compatibilité AOT [le 7 avril 2026](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/pull/2280), après la 0.9.6 du 14 février. Seules des préversions 0.9.7 la contiennent. La 0.9.6 a tout de même lu les mêmes 105 valeurs en AOT, relevés limités [mesuré].

## 6. Plan recommandé

### Lot A : un seul dossier et ReadyToRun
- **Contenu :** publier les trois programmes dans un dossier commun, comme sous Linux, avec `PublishSingleFile=false` et `PublishReadyToRun=true`. Adapter l'installateur, la mise à jour intégrée et la version portable. Compter 255 fichiers au lieu de 9.
- **Validé quand :** ouverture sous 600 ms sur ce PC ; moins de 150 Mo installés ; tous les tests verts ; installation, mise à jour depuis la 1.13.1 et désinstallation essayées en VM Windows 10 et 11 ; aucun ancien fichier laissé en place.
- **À relire :** le processus admin charge alors des bibliothèques du dossier. En version portable, ce dossier est modifiable, comme l'exe aujourd'hui.
- **Retour arrière :** rétablir les deux réglages et le script d'installation.
- **Arrêt :** si la mise à jour depuis la 1.13.1 échoue en VM.

### Lot B : essai de Native AOT, sur une branche
- **Contenu :** JSON généré à la compilation partout ; COM typé à la place de `dynamic` ; WMI remplacé dans quatre fichiers. Six fichiers d'AxoLot.Windows, soit environ 1 080 lignes, portent 9 avertissements AOT sur 10 : pilotes, tâches, pare-feu, version de Windows, sécurité et démarrage [mesuré].
- **Validé quand :** aucun avertissement AOT dans le code d'AxoLot ; 14 lectures sur 14 avec les mêmes valeurs ; accueil identique à la version actuelle ; **relevés complets identiques, capteur par capteur** ; actions du processus admin rejouées en VM ; démarrage sur un Windows 10 ancien.
- **Retour arrière :** abandonner la branche. Le JSON et le COM typé peuvent rester : ils fonctionnent aussi sans AOT.
- **Arrêt :** un seul capteur perdu, ou plus de trois lots de travail.

Aucun lot Rust n'est proposé.

## 7. Améliorations sans migration

| Ordre | Amélioration | Fichiers | Gain | Effort |
|---|---|---|---|---|
| 1 | Dossier commun et ReadyToRun (lot A) | `src/Apps/Directory.Build.props`, `installer/` | Ouverture divisée par 2, taille par 2 [mesuré] | M |
| 2 | Retirer `av_libglesv2.dll`, inutile au rendu logiciel | `src/Apps/Directory.Build.props` | 5,4 Mo. AxoPulse s'ouvre sans elle [mesuré]. À essayer sur les autres écrans | S |
| 3 | Ajouter les 14 lectures du système à l'outil de test | [Harness](../tests/AxoLot.Harness/Program.cs) | Une publication défectueuse se voit en quelques secondes | S |
| 4 | JSON généré à la compilation | `AxoLot.Core`, `AxoLot.Pulse`, `AxoLot.Windows` | Prépare le lot B | S |
| 5 | Générer les structures Windows avec CsWin32, au fil des modifications | `AxoLot.Windows` (106 déclarations) | Évite les tailles fausses | M |

## 8. Contre-épreuve et points non vérifiés

**Le meilleur argument contre cette décision :** le support de .NET 10 s'arrête en novembre 2028 ([architecture](ARCHITECTURE.md)) et ne couvre déjà plus Windows 10 22H2, le PC qui a le plus besoin d'AxoLot. Rust lèverait ces deux limites. **La décision tient** : AxoLot a été essayé sur Windows 10 en VM et y fonctionne, passer à un .NET plus récent coûte bien moins qu'une réécriture, et perdre des capteurs toucherait tous les utilisateurs.

**Non vérifié**
- **Relevés complets en AOT :** non essayés pendant l'audit. Faits au lot 35 : 233 capteurs sur 233.
- **Rust :** non installé, donc aucune mesure. Ses gains sont des hypothèses, bornées par l'AOT.
- **Mémoire du processus admin réel :** chiffres du PLAN, lot 22.
- **Ouverture à froid,** juste après le démarrage du PC : non mesurée ici. Voir le lot 34.
- **CET en AOT** sur un Windows 10 sans mises à jour : non essayé pendant l'audit. Essayé au lot 35 sur la 19045.2006 : un programme natif y démarre, avec ou sans CET.
- **Linux et macOS :** aucune mesure. AOT est annoncé pour les deux [[source](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)].
- **Matériel :** un seul portable, Intel et NVIDIA. Ni AMD, ni PC fixe.
- **Lecteurs d'écran** avec Slint et egui : non essayés.
