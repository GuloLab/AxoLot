# Roadmap : AxoLot

Version 1.0 · 17 décembre 2026 · Statut : à valider

Aucune date n'est fixée : chaque version sort quand ses critères sont remplis. Le rythme dépendra surtout des essais en VM et sur du vrai matériel.

| Version | Nom | Contenu | Lots |
|---|---|---|---|
| **0.1** | Fondations | Moteur de sécurité, journal, annulation | 0 et 1 |
| **0.2** | Pulse | Monitoring complet, alertes, historique | 2 |
| **0.3** | Care | Nettoyage, démarrage, analyse du disque | 3 |
| **0.4** | Réunion | Lanceur, version portable, installateur | 4 |
| **0.4.1** | Visage | Interface organisée comme KUDU, mesures de HWMonitor | 4 bis |
| **0.5** | Atelier | Réparation, mises à jour, pilotes, confidentialité | 5 |
| **0.6** | Enquêteur | Chronologie, boîte noire, traducteur de pannes, carnet de santé | 6 |
| **1.0** | Axolotl | Windows 10 et 11, stabilisé et documenté | 7 |
| **1.1** | Jumeaux | Fichiers en double | 8 |
| **1.2** | Usure | Tendances d'usure du SSD, de la batterie et du refroidissement | 9 |
| **1.3** | Sur mesure | Règles de nettoyage pour tes applications | 10 |
| **1.4** | Sas | Lanceur natif qui vide l'environnement avant l'autorisation administrateur | 11 |
| **1.5** | Clé | Autorisation administrateur obligatoire, demandée une fois au lancement | 12 |
| **1.6** | Pilote | Pilotes depuis Windows Update, barre d'avancement | 13 bis |
| **1.7** | Menus | Barre latérale en menus déroulants, nouveaux logos | Demande |
| **1.8** | Outils | Registre, broyeur, autres fonctions de KUDU, passage à une version plus récente de Windows | Demande |
| **1.9** | Raccourci | Programmes gourmands, recherche Ctrl+K, corbeille, menus plus courts, sessions enregistrées | 19 à 21 |
| **2.0 alpha 1** | Pulse Linux | Monitoring sous Linux, sans droits root | 13 |
| **2.0 alpha 2** | Care Linux | Nettoyage, démarrage, paquets et journaux sous Linux | 14 |
| **2.0 bêta 1** | Linux | AxoLot complet, chronologie et pannes, paquets deb et rpm, guide | 15 |
| **2.0 bêta 2** | Usure Linux | Santé et usure des SSD NVMe sous Linux | 15 bis |
| **3.0 alpha 1** | Monitoring Mac | AxoPulse pour macOS 15 et plus, puce Apple et Intel | 16 |
| **3.0 alpha 2** | Maintenance Mac | AxoCare pour macOS : nettoyage, démarrage, quarantaine et annulation | 17 |
| **3.0 alpha 3** | Mac complet | AxoLot pour macOS : accueil, chronologie, pannes et guide | 18 |
| **2.0 bêta 4** et **3.0 alpha 5** | Rattrapage | Recherche au clavier, sessions, libération directe de l'espace et nouveaux titres sous Linux et macOS | 19 à 21 |
| **1.10** | Finitions de l'audit | Mémoire de la fenêtre, raccourcis cassés, TRIM des SSD, recherche d'une nouvelle version sur un clic | 22 |
| **1.11** | Mise à jour d'AxoLot | Téléchargement contrôlé et installation sur accord, vérification à l'ouverture en option | 23 |
| **2.0 bêta 5** et **3.0 alpha 6** | Nouvelle version | Recherche d'une nouvelle version d'AxoLot sous Linux et macOS, sur demande ou à l'ouverture en option | 22 et 23 |
| **2.0 bêta 6** et **3.0 alpha 7** | Assistance | Adresse d'assistance dans « À propos » et .NET 10.0.16 sous Linux et macOS | - |
| **2.0 bêta 7** | Mise à jour Linux | AxoLot installe sa nouvelle version sous Linux, sur accord, avec apt ou dnf | 24 |
| **1.12** | Place | Cases à cocher, libération directe, écran Quarantaine, caches et paquets de développement, place tenue par Windows, gros fichiers personnels et doublons | 25 à 29 |
| **1.13** | Audit et alimentation | Pourquoi le PC chauffe, souffle ou ralentit, avec preuves. Un objectif par source d'énergie, des réglages annulables, une comparaison avant et après | 30 à 32 |
| - | Ventilateurs | [Étude de risque](ETUDE-VENTILATEURS.md), sans code. Lecture seule conservée | 33 |
| **1.14** | Allègement | Une seule copie de .NET pour les trois programmes, moitié moins de place. [Étude d'un passage à Rust](AUDIT-RUST.md), non retenu | 34 |
| **1.15** | Programmes natifs | Ouverture environ cinq fois plus rapide, un quart de mémoire en moins, 8 fichiers au lieu de 256 | 35 |
| **1.15.1** | Licence | AxoLot sous GNU GPL v3 | - |
| **1.15.2** | Correction | Annuler la remise à zéro du cache de Windows Update passe tout de suite | - |
| **2.0 bêta 8** | Rattrapage Linux | Nettoyage à cocher fichier par fichier, libération directe et écran Quarantaine sous Linux. GNU GPL v3 | - |

Numéros alignés au lot 7 sur les versions réellement construites.

## Après la 1.0

### 1.x : Windows
Lancée le 17 décembre 2026, en lots 8 à 12 (voir le tableau et le PLAN).
- Windows ARM64 : pas de lot tant qu'aucun de tes PC ne l'exige

### 2.0 : Linux
Lancée le 18 décembre 2026, en trois lots : AxoPulse (13), AxoCare (14), AxoLot et paquets (15).
- Distributions essayées : Ubuntu 24.04, Fedora 44 et Debian 13, sans bureau complet. Linux Mint visée, pas encore essayée
- 2.0 finale : après des essais sur de vrais PC.
- Capteurs par les interfaces du noyau (`hwmon`)
- Paquets, journaux et services adaptés au système

### 3.0 : macOS, arrêtée
Retirée du projet le 2 janvier 2027, sans avoir pu être essayée sur un vrai Mac. Le code reste consultable à l'étiquette [`macos-3.0.0-alpha.7`](https://github.com/GuloLab/AxoLot/tree/macos-3.0.0-alpha.7).

## À décider plus tard

| Sujet | Déclencheur |
|---|---|
| Signature des programmes, vérification juridique du nom | Avant de faire connaître AxoLot. Plus pressant depuis les programmes natifs : Defender a bloqué l'installateur de la 1.15.0 pendant dix minutes, et le premier de la 1.15.1 jusqu'à sa reconstruction |
| Tableau de bord de plusieurs PC | Besoin réel après usage sur plusieurs machines |
| Puissance de la carte NVIDIA | Un PC dont la carte accepte ce réglage, pour l'essayer. Le portable actuel le refuse |
| Contrôle des ventilateurs | Lecture seule, décidé le 27 décembre 2026. À reprendre seulement avec un PC fixe à carte NVIDIA pour les essais ([étude](ETUDE-VENTILATEURS.md)) |

## Règle de priorité
En cas d'arbitrage : **sécurité des données, exactitude des mesures, clarté, puis nombre de fonctions.**
