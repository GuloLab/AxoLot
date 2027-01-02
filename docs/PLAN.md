# Plan de réalisation : AxoLot

Version 1.0 · 17 décembre 2026 · Statut : à valider

Chaque lot se termine par une démonstration et ta validation. Le lot suivant ne commence pas avant.

## Dépendances

```text
Lot 0 Préparation
  > Lot 1 Socle de sécurité
      > Lot 2 AxoPulse
      > Lot 3 AxoCare essentiel
          > Lot 4 Lanceur (nécessite 2 et 3)
              > Lot 4 bis Interface
              > Lot 5 AxoCare avancé
                  > Lot 6 Fonctions signature
                      > Lot 7 Finition et sortie 1.0
                          > Lot 8 Doublons (1.1)
                          > Lot 9 Tendances d'usure (1.2)
                          > Lot 10 Règles de nettoyage sur mesure (1.3)
```

## Lot 0 : Préparation
- [x] Installer le SDK .NET 10 depuis Microsoft
- [x] Initialiser Git, la solution et les projets
- [x] Figer les versions des dépendances
- [x] Créer les trois fenêtres vides et les publier en exe autonomes
- [x] Vérifier leur taille et leur lancement
- [x] Confirmer le lancement sur une machine sans .NET installé (VM du lot 3)

**Validé quand :** les trois exe s'ouvrent.

**Mesures du 17 décembre 2026, fenêtres vides :** environ 100 Mo par exe, ouverture en 0,6 à 0,7 s, environ 150 Mo de RAM. Aucun composant du .NET installé n'est chargé.

Les projets `AxoLot.Core` et `AxoLot.Windows` sont créés au lot 1, avec leur premier code.

## Lot 1 : Socle de sécurité (SEC-1 à SEC-6, SIG-1)
- [x] Modèle d'action et journal SQLite
- [x] Contrôle des chemins
- [x] Quarantaine, purge et annulation
- [x] Sauvegarde du registre et de l'état des services
- [x] Processus élevé et canal privé, sans bibliothèque native extraite dans un dossier modifiable par l'utilisateur
- [x] Reprise après coupure
- [x] Écran « Machine à remonter »

**Validé quand :** les tests de chemins piégés passent, et chaque étape survit à un arrêt brutal sans perte.

**Vérifié le 17 décembre 2026 :** tests automatisés, dont sept arrêts brutaux d'un vrai processus ; parcours complet dans l'exe publié ; quarantaine et annulation réelles avec droits admin.

**Reste à vérifier ou à compléter :**
- [x] Modification réelle d'un service, en VM : trois services désactivés puis rétablis
- [x] Coupure de courant simulée, en VM : arrêt électrique de la machine en plein nettoyage
- [x] Bouton d'essai retiré au lot 3

## Lot 2 : AxoPulse (PULSE-1 à PULSE-9)
- [x] Mode limité
- [x] Détection de PawnIO et installation avec accord
- [x] Lecture des capteurs et valeurs min, max, moyenne
- [x] Vue simple et vue expert, devenues les pages Performance et Capteurs au lot 4 bis
- [x] Historique, graphiques, alertes
- [x] Export, zone de notification, mini-fenêtre, correction par capteur
- [x] Mesure du CPU, de la RAM et du volume écrit
- [x] Réduire la RAM : fenêtre vide passée de 152 à 85 Mo

**Validé quand :** les valeurs sont cohérentes avec un outil de référence sur ton PC, et les objectifs de charge sont mesurés.

**Mesures du 17 décembre 2026, sur un portable i7-13700HX :**

| Mesure | Résultat | Objectif |
|---|---|---|
| CPU de l'interface réduite, sur 60 s | 0,003 % | Moins de 1 % |
| Volume écrit | 56 Ko par minute | Négligeable |
| RAM, relevés limités | 158 Mo | Moins de 150 Mo : **non atteint** |
| RAM, relevés complets dès le démarrage | 128 Mo, plus 131 Mo pour le processus de lecture | Moins de 150 Mo : **non atteint** |

Le reste de la RAM vient surtout des bibliothèques des pilotes NVIDIA et Intel. Une partie est comptée deux fois, car les deux processus la partagent.

**Vérifié :** 51 tests automatisés ; dans l'exe publié : relevés complets avec autorisation réelle, alerte, export, réglages relus, verrou entre deux fenêtres, réduction. HWMonitor concorde pour le disque SK Hynix (heures, santé, occupation) et la fréquence de la puce Intel.

**Reste à vérifier :**
- [x] Processeur comparé à HWMonitor côte à côte, le 19 décembre 2026. Températures au repos relevées sur capture : minimums à 2 °C près. Le reste jugé bon par l'utilisateur, sans valeurs notées
- [ ] CPU du processus de lecture sur la durée ; 0,03 % dans un essai isolé
- [ ] Pause de la carte graphique sur batterie
- [x] Installation de PawnIO depuis AxoPulse et retrait depuis l'historique, en VM
- [ ] Ventilateurs, sur un PC qui les communique. Celui-ci ne le fait pas
- [ ] Puces AMD, qui n'ont pas pu être testées

## Lot 3 : AxoCare essentiel (CARE-1 à CARE-3)
- [x] Format et validation des règles
- [x] Premières règles : Windows, navigateurs, applications et jeux courants
- [x] Analyse, aperçu, nettoyage et rapport
- [x] Gestion du démarrage
- [x] Analyse du disque
- [x] Nettoyage complet puis annulation dans une VM Windows 11

**Validé quand :** un nettoyage complet dans une VM est annulé à l'identique.

**Vérifié :** 73 tests automatisés, dont 700 fichiers factices nettoyés puis rendus à l'identique (contenu et dates). Sur le PC de l'utilisateur : analyse seule, liste du démarrage et mesure du disque, sans aucune modification.

**Essais en VM le 17 décembre 2026 (Windows 11 Entreprise 26H2, compte administrateur avec UAC, sans .NET) :**

| Essai | Résultat |
|---|---|
| Nettoyage de 8 110 fichiers par l'interface | 5 s ; les 50 fichiers factices à protéger sont restés en place |
| Annulation | 8 155 fichiers sur 8 155 identiques : contenu, dates, attributs |
| Coupure électrique à 4 000 fichiers sur 38 110 | Tous retrouvés, puis 38 155 sur 38 155 identiques après annulation |
| Démarrage, un compte et tous les comptes | Désactivé : ne se lance plus après redémarrage. Annulé : se relance, registre d'origine |
| Purge de 38 110 fichiers | Quarantaine vide |

Les données étaient factices. Aucun vrai navigateur n'a été nettoyé puis rouvert. L'accord UAC était automatique dans la VM.

**Reporté :**
- `Windows\Temp` au lot 5, avec les réparations : sa lecture exige déjà des droits admin
- Quarantaine sur d'autres lecteurs : inutile tant que toutes les règles visent le profil de l'utilisateur
- Applications du Microsoft Store et tâches planifiées au démarrage : lot 5, avec CARE-9

## Lot 4 : Lanceur (APP-1 à APP-3)
- [x] Accueil et constats classés
- [x] Intégration des deux modules
- [x] Réglages communs
- [x] Première version portable et premier installateur

**Validé quand :** les trois exe fonctionnent séparément et partagent leurs données sans conflit.

**Construire :** `installer/build.ps1` produit les trois exe, la version portable et, si Inno Setup 7 est installé, l'installateur.

**Constats de l'accueil :** espace disque, fin de support de Windows, programmes au démarrage, journal et quarantaine, fichiers inutiles, températures et usure des disques. Chacun affiche sa mesure et son seuil. Un contrôle impossible va dans « Non vérifié », jamais dans « rien à signaler ».

**Vérifié le 17 décembre 2026 :** 90 tests automatisés, puis en VM Windows 11 avec les trois exe ouverts ensemble :

| Essai | Résultat |
|---|---|
| Réglage changé dans AxoPulse, puis dans AxoLot | Suivi par l'autre fenêtre, aucun réglage perdu |
| Nettoyage dans AxoCare, annulation dans AxoLot | 8 155 fichiers factices identiques, deux fois de suite |
| Fermeture de la fenêtre qui enregistre les mesures | L'autre prend le relais en 31 s |
| Installation | `Program Files`, trois raccourcis, dossier non modifiable sans droits admin |
| Mise à jour avec AxoCare et AxoPulse ouverts | Fenêtres fermées, une seule entrée dans Windows |
| Désinstallation | Programme et raccourcis retirés, journal et quarantaine conservés |
| Version portable | S'ouvre sans installation ni .NET |

**Mesures du lanceur sur le PC réel :** fenêtre en 1 s environ, 186 à 198 Mo de RAM, 0,11 % du processeur avec l'accueil affiché.

**Reste à vérifier :**
- [ ] Installation avec une vraie demande UAC, et mise à jour pendant les relevés complets
- [x] Windows 10, y compris le constat de fin de support : fait au lot 5
- [ ] Dates de fin de support à relire à chaque version d'AxoLot : elles sont inscrites dans le code

Le 17 décembre 2026, la suite AxoKit est renommée **AxoLot** : applis, code, dossiers de données, installateur et charte. Les essais antérieurs ont été faits sous l'ancien nom.

## Lot 4 bis : Interface (demandé le 17 décembre 2026)
Objectif : des écrans organisés comme KUDU, pour la maintenance comme pour le monitoring, avec les informations de HWMonitor. Les couleurs et les logos restent ceux de la [charte](BRAND.md).

- [x] Barre latérale commune aux trois exe, réduite à ses icônes en fenêtre étroite
- [x] Accueil : contrôles passés, mesures en direct, constats, accès rapides, activité et stockage
- [x] Nettoyage par catégories, démarrage avec interrupteurs, espace disque et historique
- [x] Performance : identité du PC, jauges, courbes et cartes par composant
- [x] Capteurs : toutes les mesures par composant et par grandeur, avec recherche, minimum, moyenne et maximum
- [x] Mesures ajoutées : activité fine des disques, liens PCIe, limites de la carte NVIDIA, zones thermiques, usure de la batterie

**Validé quand :** l'utilisateur retrouve l'organisation de KUDU, et chaque mesure de HWMonitor est soit affichée, soit listée ci-dessous avec la raison de son absence.

**Comparaison avec HWMonitor 1.6.8 sur le PC réel :**

| Mesures | Dans AxoLot |
|---|---|
| Processeur : températures, charges, fréquences et tensions par cœur, puissances | Oui, relevés complets |
| Cartes graphiques : température, charge, fréquences, puissance et sa limite, mémoire, tension, causes de bridage, lien PCIe | Oui |
| Disques : températures, usure, espace, activité, débits, opérations par seconde, latence, lien PCIe | Oui, températures et usure avec les relevés complets |
| Mémoire : occupation, température des barrettes | Oui |
| Batterie, réseau, zone thermique ACPI | Oui |
| Ventilateurs | Si le PC les communique : ce n'est pas le cas du ThinkPad P16 Gen 2, ni dans HWMonitor |
| Tensions, intensités et puissances internes des barrettes de mémoire | Non : exige des échanges directs avec leur puce d'alimentation, risqués et non couverts par la bibliothèque de capteurs |
| Intensités du régulateur du processeur, limites PL1, PL2 et PL4, fréquences de l'anneau et du contrôleur mémoire, décalages de tension | Non : absents de la bibliothèque de capteurs, et leur lecture dépend de registres propres à chaque génération |
| Intensités par rail et température de la mémoire NVIDIA | Non : interface NVIDIA non documentée |

**Non repris de KUDU :** la note de santé (APP-3 interdit une note opaque, l'anneau compte les contrôles passés), le graphique d'impact au démarrage et la liste des processus, qui n'ont pas encore de mesure dans AxoLot.

**Sources des nouvelles mesures :** `IOCTL_DISK_PERFORMANCE`, propriétés PCIe du Gestionnaire de périphériques et compteur `Thermal Zone Information` de Windows ; bibliothèque NVML de NVIDIA.

**Vérifié le 17 décembre 2026 :** 92 tests automatisés, puis :

| Essai | Résultat |
|---|---|
| Débit et opérations d'un disque sous charge | 394 et 420 Mo/s sur deux relevés, 379 Mo/s en moyenne pour les compteurs de Windows |
| Liens PCIe | Mêmes valeurs que HWMonitor pour le disque relevé et la carte NVIDIA |
| Passage des relevés limités aux complets sur le PC réel | 178 puis 230 capteurs, aucun composant en double |
| Nettoyage, refus, accord puis annulation, en VM Windows 11 | 8 110 fichiers déplacés puis remis, 8 155 fichiers comparés, aucune différence |
| Interrupteur de démarrage, en VM | Le refus ne change rien, l'accord désactive, puis réactive |

**Consommation sur le PC réel, relevés limités :** 0,17 % du processeur au plus, 189 à 207 Mo de RAM. Avec les relevés complets : 241 Mo pour la fenêtre et 144 Mo pour le lecteur de capteurs.

**Reste à vérifier :**
- [ ] Lecture réelle par un lecteur d'écran : seuls les noms et l'usage au clavier ont été contrôlés
- [ ] Carte AMD, plusieurs cartes NVIDIA, deux disques du même modèle
- [ ] Causes de bridage de la carte NVIDIA en situation réelle

## Lot 5 : AxoCare avancé (CARE-4 à CARE-11, SEC-7)
- [x] État de sécurité, en lecture seule
- [x] Réparation Windows et réseau
- [x] Mises à jour winget
- [x] Désinstallation et résidus
- [x] Pilotes, services et tâches
- [x] Confidentialité
- [x] Analyses planifiées et mode simulation

**Validé quand :** chaque action est testée en VM et sa réversibilité affichée correspond à la réalité.

**Vérifié le 17 décembre 2026 :** 124 tests automatisés, puis actions réelles dans deux VM : Windows 11 Entreprise, et Windows 10 22H2 avant puis après ses mises à jour (19045.2006 et 19045.6456).

| Action | Réversibilité affichée | Windows 11 | Windows 10 |
|---|---|---|---|
| Neuf réglages de confidentialité | Réversible | Activés puis annulés, état d'origine | Idem |
| Service et tâche planifiée | Réversible | Changés puis annulés ; Defender et tâches de Windows refusés | Idem |
| Cache de Windows Update | Réversible jusqu'à la purge | Annulé avec son fichier témoin ; gardé, puis recherche de mises à jour réussie, puis purgé | Annulé |
| Analyse planifiée | Réversible | Créée sans droits admin, avis affiché, annulée | Créée, avis affiché, retirée |
| Dossiers restants | Réversible | Deux fichiers factices mis en quarantaine, puis revenus | Non essayé |
| Point de restauration | Irréversible | Refus expliqué quand la protection est coupée. Création réelle, mais annoncée à tort en échec : corrigé | Créé et confirmé |
| DISM | Irréversible | Réussi, 12 min | Non essayé |
| SFC, CHKDSK, export des pilotes, Winsock | Irréversible | Réussis, réseau fonctionnel après redémarrage | Réussis ; SFC a réparé des fichiers |
| CHKDSK au redémarrage | Irréversible | Exécuté par Windows au démarrage | Exécuté |
| TCP/IP | Irréversible | Windows refuse une partie des réglages : marqué « À vérifier », réseau fonctionnel | Idem |
| Mise à jour winget | Irréversible | 7-Zip 24.09 vers 26.06 | Idem |
| Désinstallation | Irréversible | 7-Zip, par l'interface | Non essayé |

**Installateur 0.5.0 :** installé puis retiré sous Windows 10 et 11, les trois exe s'ouvrent. Une mise à jour garde l'analyse planifiée, une désinstallation la retire.

**Défauts trouvés en VM et corrigés :**
- Les exe ne démarraient pas sur un Windows 10 sans mises à jour récentes : .NET y refuse la protection CET. Elle est désactivée, voir l'[architecture](ARCHITECTURE.md)
- La purge du cache de Windows Update échouait sur des fichiers appartenant à Windows
- Une annulation restait possible après une purge partielle
- La vérification du disque au démarrage sautait une partie du contrôle
- Un point de restauration créé était annoncé en échec
- Les accents des rapports étaient illisibles, et l'avis de l'analyse planifiée mal placé

**Écarts avec ce qui était prévu :**
- Une mise à jour et une désinstallation sont annoncées irréversibles, et non « partielles » : AxoLot ne sait pas revenir en arrière. Le point de restauration est un outil séparé, proposé avant de réparer
- Les restes sont cherchés dans le profil seulement, par nom exact. Le registre n'est pas fouillé
- `Windows\Temp` n'est pas nettoyé : sa lecture exige des droits admin
- Les applications du Store au démarrage ne sont pas listées : leur emplacement n'est pas documenté par Microsoft

**Reste à vérifier :**
- [ ] Désinstalleurs autres que Windows Installer, dont les copies temporaires de NSIS et Inno Setup
- [ ] Réinstallation réelle des pilotes sauvegardés
- [ ] CHKDSK sur un disque réellement endommagé
- [ ] Effet des réglages de confidentialité sur les données envoyées : seule la valeur du réglage est contrôlée. Microsoft documente certains d'entre eux pour les éditions Entreprise
- [ ] Vraie demande UAC : l'accord était automatique dans les VM
- [ ] Avis de l'analyse planifiée à l'heure prévue : la tâche a été lancée à la main

**Corrections 0.5.1, après essai par l'utilisateur sur son PC (126 tests automatisés) :**
- Chaque disque pouvait apparaître deux fois en passant aux relevés complets : un dernier relevé limité arrivait après la bascule
- La page Sécurité montre la fin de support de Windows, et précise que la dernière installation compte les pilotes et les définitions
- Le constat de fin de support signale une stratégie `TargetReleaseVersion` qui retient le PC sur une version
- Installateur 0.5.1 non construit

## Lot 6 : Fonctions signature (SIG-2 à SIG-6)
- [x] Collecte des événements et chronologie
- [x] Boîte noire
- [x] Traducteur de pannes
- [x] Avant/après
- [x] Carnet de santé

**Validé quand :** un crash simulé en VM est retrouvé, daté et expliqué avec ses preuves.

**Résultats du 17 décembre 2026, version 0.6.0 (137 tests automatisés) :**
- Écran bleu réel provoqué avec NotMyFault, l'outil de Microsoft, dans les VM Windows 11 (26300) et Windows 10 (19045) : code 0xD1 traduit, heure exacte, pilote `myfault.sys` nommé, confiance élevée
- Coupure de courant dans la VM Windows 10 à 20:01:08 : datée entre 20:01:03 et le redémarrage, confiance faible annoncée, aucun coupable désigné
- Boîte noire : dernier relevé 1 s avant l'écran bleu et 5 s avant la coupure
- Carnet enregistré dans les deux VM. Dans celui de Windows 11, ni le nom du compte, ni celui du PC, ni le dossier personnel n'apparaissent
- Durées de démarrage lues dans les deux VM avec la même autorisation que les rapports
- Installateur 0.6.0 construit et installé dans la VM Windows 11, les trois applications s'ouvrent

**Défauts trouvés en essayant et corrigés :**
- L'application se fermait en ouvrant Pannes quand Windows protège la clé d'un périphérique. Un refus de lecture ne ferme plus aucun écran de maintenance
- La taille d'une ligne de la liste des pilotes était fausse. Le bon pilote sortait par chance sous Windows 11, pas sous Windows 10
- La dernière trace de Windows (6008) peut dater de plusieurs minutes. L'heure s'appuie aussi sur les relevés d'AxoLot, et un intervalle s'affiche sans rapport

**Écarts avec ce qui était prévu :**
- Les quatre écrans sont dans AxoLot seulement : ils croisent les deux modules. Le réglage de la boîte noire est aussi dans AxoPulse
- L'avant/après ne demande pas de prendre une mesure à l'avance : il compare l'historique autour d'un changement choisi
- Le nom du pilote et les durées de démarrage demandent une autorisation administrateur, en lecture seule

**Reste à vérifier :**
- [ ] Boîte noire avec de vraies températures : les VM n'ont pas de capteur
- [ ] Températures à charge comparable sur plusieurs jours, et espace libre avant et après : l'historique vient de commencer
- [ ] Codes d'arrêt autres que 0xD1, testés seulement par des tests automatisés
- [ ] Appui long sur le bouton d'alimentation et panne pendant la veille
- [ ] Vraie demande UAC : l'accord était automatique dans les VM

## Lot 7 : Sortie 1.0
- [x] Revue de sécurité du processus élevé
- [x] Traduction de l'interface en anglais
- [x] Accessibilité et relecture des textes
- [ ] Essais sur un fixe, un portable et des VM Windows 10 et 11 : le fixe manque
- [x] Guide utilisateur et mentions de licences
- [x] Construction finale, empreintes SHA-256

**Validé quand :** tous les critères de sortie du PRD sont remplis.

**Résultats du 17 décembre 2026, version 1.0.0 (140 tests automatisés) :**

| Critère du PRD | État |
|---|---|
| Trois exe sans .NET installé | Rempli : VM Windows 11 et 10, sans .NET |
| Exigences P0 livrées et testées | Rempli, lots 1 à 6 |
| Session de nettoyage et de démarrage annulée sans perte | Rempli : 1 311 fichiers et 2 programmes de démarrage, dont un pour tous les comptes, sous Windows 10 en anglais ; 9 319 et 2 sous Windows 11 en français. Empreintes identiques avant et après, zéro écart |
| Coupure brutale pendant une action | Rempli : courant coupé dans la VM Windows 11 après 2 800 fichiers sur 9 319. Après redémarrage, chaque fichier est en place ou en quarantaine avec son action, et l'annulation rend les 9 643 fichiers témoins intacts. Windows 10 : 111 actions interrompues vérifiées au redémarrage |
| Fixe et portable en Windows 11, VM Windows 10 | En partie : portable (ThinkPad P16 Gen 2) et VM. **Aucun PC fixe essayé** |

**Mesures :**
- Ouverture jusqu'à la fenêtre utilisable, sur SSD : AxoLot 1,2 à 1,3 s, AxoCare 1,0 s, AxoPulse 0,8 à 1,0 s. Objectif < 3 s
- AxoPulse réduit, pendant 60 s : 0,08 % du processeur. Objectif < 1 %
- AxoPulse réduit : 103 Mo de mémoire privée, 175 Mo en mémoire de travail, qui compte les bibliothèques partagées avec Windows. Objectif < 150 Mo, rempli selon la mesure retenue
- Contraste des textes sur les fonds de la charte : 5,5:1 au minimum. Le gris « atténué » (4,0:1) ne sert qu'à une bordure

**Revue de sécurité du processus élevé :** faite par un agent indépendant, qui a relu le code et tenté des essais sans droits admin.
- Corrigé : un nom de service suivi d'un caractère nul passait la liste des services protégés. Windows Update pouvait ainsi être désactivé par un programme ayant pris la main sur l'interface. Le moteur refuse désormais tout caractère nul
- Corrigé : DISM et les autres outils administrateur utilisaient le dossier temporaire de l'utilisateur. Ils utilisent maintenant `ProgramData\AxoLot\temp` (vérifié dans le journal de DISM)
- Corrigé : en recréant un dossier à l'annulation, un lien posé au bon moment pouvait faire créer un dossier vide ailleurs
- Corrigé : n'importe quel compte pouvait bloquer les actions admin en tenant ouvert `engine.lock`
- Corrigé : le chemin de l'exe client est lu auprès du noyau, plus dans la mémoire du client ; le Planificateur de tâches est ouvert par son identifiant fixe
- **Limite connue :** des variables d'environnement font charger une bibliothèque par .NET avant tout contrôle. AxoLot refuse de demander l'UAC quand elles existent (vérifié en VM), mais un programme hostile peut les poser juste après. Voir ARCHITECTURE §5. Fermée en 1.4 par le lanceur natif (lot 11)

**Traduction :** 752 textes d'interface et 101 messages du moteur, en français et en anglais. Un test vérifie que les clés et les paramètres correspondent, qu'aucun accent ni mot français ne reste en anglais, et qu'aucune apostrophe droite ne reste en français. Les dates, nombres et unités suivent la langue. Les noms des capteurs restent ceux du matériel en anglais.

**Accessibilité :** les 18 écrans ont été parcourus en anglais avec l'automatisation de Windows. Trois champs de recherche n'avaient pas de nom pour un lecteur d'écran et le texte indicatif était trop pâle : corrigé.

**Écarts avec ce qui était prévu :**
- La tâche élevée à l'ouverture de session, prévue pour éviter l'UAC des capteurs, est abandonnée : elle donnerait les droits admin sans accord à un programme malveillant
- Le guide d'utilisation existe en français seulement
- `MonoPosixHelper`, inutile sous Windows, n'est plus livré ; l'installateur le retire lors d'une mise à jour
- La version 1.0.0 porte les icônes de la charte v3.0

**Reste à vérifier :**
- [ ] Un PC fixe sous Windows 11 : je n'en ai pas à disposition
- [ ] Relevés complets avec une vraie demande UAC, après le retrait de `MonoPosixHelper`
- [ ] Lecture par un vrai lecteur d'écran (Narrateur) : seuls les noms exposés ont été contrôlés
- [ ] Relecture de l'anglais par une personne de langue maternelle anglaise
- [ ] Points restants des lots 5 et 6, inchangés

## Lot 8 : Doublons (CARE-12), version 1.1
- [x] Recherche dans les dossiers personnels : taille, puis début du fichier, puis SHA-256 complet
- [x] Ni lien physique, ni fichier resté dans le cloud, ni dossier d'outil (`.git`, `node_modules`, `venv`…)
- [x] Rien de coché d'office, et la dernière copie d'un groupe ne peut pas être cochée
- [x] Quarantaine après comparaison octet par octet avec la copie gardée, au moment du déplacement

**Validé quand :** des doublons factices sont trouvés, mis en quarantaine puis rendus sans perte, et aucune sélection ne peut faire partir toutes les copies d'un fichier.

**Résultats du 17 décembre 2026, version 1.1.0 (145 tests automatisés) :**
- Tests sur dossiers factices : seules les vraies copies sont groupées (fichiers de même taille et même début écartés), lien physique et dossiers d'outils ignorés, mise en quarantaine puis annulation, refus sans copie, refus d'une copie modifiée après l'aperçu sans changement de date, deux choix croisés qui gardent une copie
- Sur ton PC, avec un dossier factice `Documents\AxoLot-essai-doublons` créé pour l'essai puis supprimé : 3 copies sur 5 fichiers mises en quarantaine depuis l'écran, 2 originaux gardés, cases des derniers exemplaires refusées. Après annulation depuis l'historique, les 5 fichiers sont revenus avec la même empreinte SHA-256
- Recherche sur tes dossiers personnels, en lecture seule, en environ une seconde : 4 groupes, 35,6 Mo, une fois les fichiers Python écartés. Écran vérifié en français et en anglais

**Défaut trouvé en essayant et corrigé :** des fichiers d'environnement Python (`venv\bin\python`) étaient proposés. Les dossiers d'outils de développement sont maintenant ignorés.

**Écarts avec ce qui était prévu :**
- Seulement les dossiers personnels du volume de Windows, car la quarantaine est un renommage sur le même volume. Un disque D: demandera une quarantaine par volume
- Fichiers d'au moins 1 Mo : en dessous, peu de place à gagner pour beaucoup de lectures
- Les 200 groupes les plus lourds sont affichés

**Reste à vérifier :**
- [ ] Recherche sur un dossier personnel très rempli (plusieurs centaines de Go)
- [ ] Dossier OneDrive avec des fichiers restés en ligne : ignorés par leurs attributs, pas encore essayé avec un vrai compte
- [ ] L'essai de l'annulation a laissé trois lignes « Annulée » dans ton historique

## Lot 9 : Tendances d'usure (SIG-7), version 1.2
- [x] Relevé quotidien : usure, réserve et données écrites des SSD NVMe, capacité de la batterie face à sa capacité d'origine
- [x] Température du processeur et de la carte graphique à charge comparable, premier mois de l'historique face au dernier
- [x] Tendance calculée seulement avec assez d'historique, sinon la date à partir de laquelle elle le sera
- [x] Contrôle dans l'accueil, écran « Usure » et section dans le carnet de santé

**Validé quand :** une tendance est calculée sur un historique simulé dans les tests, et le vrai PC affiche honnêtement ce qui manque.

**Résultats du 18 décembre 2026, version 1.2.0 (152 tests automatisés) :**
- Tests sur historiques simulés : aucune tendance avant 60 jours et 4 relevés ; batterie qui perd 6 points par an retrouvée entre 5,7 et 6,3 malgré le bruit ; hausse de 4 °C en 80 jours retrouvée à charge égale ; journal d'un relevé par jour ; lecture du journal NVMe et du rapport batterie ; seuls les signaux de la norme NVMe alertent
- Sur ton PC, sans droits admin : deux SSD NVMe lus (0 % d'usure, 6,5 et 5,0 To écrits, 422 et 560 h), mêmes valeurs que LibreHardwareMonitor en relevés complets. Batterie à 107 % de sa capacité d'origine, 15 cycles, avec 15 semaines d'historique de Windows
- Tendances annoncées : batterie vers le 10 janvier 2027, SSD vers le 16 février 2027, températures vers le 15 février 2027
- Accueil : trois contrôles de plus. Carnet de santé : section « Usure » sans numéro de série ni nom de compte. Écran vérifié en français et en anglais

**Écarts avec ce qui était prévu :**
- Les données d'usure des SSD passent par le journal NVMe que Windows donne sans droits admin, au lieu des relevés complets de LibreHardwareMonitor : la tendance n'a donc pas besoin de l'accord admin
- La batterie part de l'historique hebdomadaire de Windows : sa tendance arrive plus tôt que celle des SSD
- Aucun seuil pour la batterie : aucune source vérifiée n'en fixe un. Elle est décrite, jamais signalée comme un problème
- Les températures dépendent de l'historique d'AxoPulse, gardé 90 jours et seulement quand une fenêtre l'enregistre en relevés complets

**Reste à vérifier :**
- [ ] SSD SATA et disque dur : affichés « non disponible » ; pas de matériel pour l'essayer
- [ ] PC sans batterie : testé seulement par un rapport simulé
- [ ] Vraies tendances : premiers résultats en janvier et février 2027
- [ ] SSD qui signale réellement un défaut : seulement en test

## Lot 10 : Règles de nettoyage sur mesure, version 1.3
- [x] Liste des applications installées dont les caches ne sont couverts par aucune règle
- [x] Nouvelles règles écrites d'après la documentation de chaque éditeur, avec leur source

**Validé quand :** chaque nouvelle règle cite sa source et a été essayée en VM.

**Inventaire du 18 décembre 2026 sur ton PC, en lecture seule :** Antigravity IDE (≈ 180 Mo), uv (136 Mo), WhatsApp (≈ 105 Mo), Claude (45 Mo), pip (44 Mo), DeepL (195 Mo), autopsy (88 Mo). Faute de liste de ta part, les règles suivent cet inventaire.

| Règle | Dossiers | Source |
|---|---|---|
| Antigravity IDE | `Cache\Cache_Data`, `Code Cache`, `GPUCache` sous `%APPDATA%\Antigravity IDE` | [Electron, `app.getPath`](https://www.electronjs.org/docs/latest/api/app) : le cache disque est dans `sessionData`, par défaut le dossier de l'application |
| Claude, application de bureau | les mêmes, sous `%APPDATA%\Claude` | Même source |
| WhatsApp | `Cache\Cache_Data` et `Code Cache` de son dossier WebView2 | [Microsoft Learn, dossier de données WebView2](https://learn.microsoft.com/microsoft-edge/webview2/concepts/user-data-folder) : effaçable une fois l'application fermée |
| Cache de pip | `%LOCALAPPDATA%\pip\Cache` | [Documentation de pip](https://pip.pypa.io/en/stable/topics/caching/) : emplacement, et `pip cache purge` le vide entièrement |

**Écartés :**
- **uv** : sa documentation dit qu'il n'est jamais sûr de toucher son cache directement. La commande `uv cache clean` est la seule voie
- **DeepL et autopsy** : aucune documentation de l'éditeur sur leur cache
- **Dossiers « Service Worker » et `CachedExtensionVSIXs`** : données d'application ou extensions, pas du cache documenté

**Résultats, version 1.3.0 (156 tests automatisés) :**
- Un test par règle, sur un profil factice où chaque application a son cache et ses vraies données (réglages, conversations, base de messages, `pip.ini`) : seul le cache est pris
- VM Windows 11, avec ces dossiers recréés à leur vrai emplacement : 9 fichiers de cache mis en quarantaine depuis l'écran, 7 fichiers de données intacts, annulation depuis l'historique sans aucun écart sur les 16 fichiers

**Écart :** l'annulation en VM a aussi annulé deux anciennes actions « analyse planifiée » du lot 5, restées dans l'historique de la VM.

**Reste à vérifier :**
- [ ] Les applications elles-mêmes après nettoyage : elles ne sont pas installées dans la VM, seuls leurs dossiers y ont été reproduits
- [ ] Ta liste d'applications prioritaires, si d'autres te manquent

## Lot 11 : Lanceur natif, version 1.4
- [x] `AxoLotAdmin.exe` en C : seul programme visé par l'UAC, arguments vérifiés un par un, environnement reconstruit de zéro
- [x] Compilé par la construction normale (`dotnet build`, `installer\build.ps1`) et livré à côté des trois exe
- [x] L'interface lance ce programme au lieu de son propre exe ; l'ancienne vérification des variables disparaît

**Validé quand :** une variable qui fait charger une bibliothèque par .NET n'atteint plus le processus élevé.

**Résultats, version 1.4.0 (155 tests automatisés) :**
- Binaire : dépend seulement de `kernel32`, `shell32` et `ole32` ; ASLR haute entropie, DEP, CFG et CET actifs
- Sur ton PC, avec un faux AxoLot qui note ce qu'il reçoit : `DOTNET_GCPath`, `CORECLR_PROFILER_PATH`, `COMPlus_GCName`, un `Path`, un `SystemRoot` et un `TEMP` piégés sont absents ou remplacés par les vraies valeurs ; dossier courant `System32`. 7 appels malformés (application inconnue, drapeau, espace, guillemet, langue, argument en trop, chemin) refusés sans rien lancer
- VM Windows 11, avec `DOTNET_GCPath` piégé : AxoLot lancé directement plante dans .NET (« GC initialization failed ») ; lancé par `AxoLotAdmin.exe`, il exécute son propre code et refuse proprement le canal factice (code 1)
- VM Windows 11, parcours réel : « Lire les rapports de Windows » depuis Pannes, autorisation et lecture en 1 s ; sans `AxoLotAdmin.exe`, message clair et rien n'est lancé

**Reste à vérifier :**
- [ ] Une vraie demande UAC sur ton PC (relevés complets ou rapports de Windows)
- [ ] Les relevés complets d'AxoPulse par le lanceur : PawnIO n'est pas installé dans la VM
- [ ] L'installateur 1.4 : Inno Setup n'existe que dans la VM
- [ ] Windows ARM64 : le lanceur est compilé pour x64 seulement

## Lot 12 : Autorisation administrateur obligatoire, version 1.5
- [x] Une seule demande UAC, au lancement d'AxoLot, AxoCare ou AxoPulse ; un refus affiche un message avec « Réessayer » et l'application ne s'ouvre pas
- [x] Un processus admin unique sert actions, rapports et relevés jusqu'à la fermeture, sans autre demande
- [x] Relevés complets automatiques si PawnIO est installé ; l'option « à chaque démarrage », devenue inutile, est retirée
- [x] L'interface reste sans droits admin (règle 6)

**Validé quand :** aucune fenêtre principale ne s'ouvre sans autorisation, et aucune deuxième demande n'apparaît pour une action d'AxoLot.

**Résultats, version 1.5.0 (157 tests automatisés), en VM Windows 11 :**
- Deux lectures des rapports et une vérification CHKDSK (10 s) sans nouveau lancement du processus admin
- Vrai refus (demande laissée sans réponse, fermée par Windows après 2 min) : message affiché, aucun processus admin, « Réessayer » ouvre l'application
- Fermeture normale ou forcée : le processus admin s'arrête. AxoPulse et AxoCare : même comportement. Analyse planifiée : aucune demande

**Corrigé pendant l'essai :** si la demande UAC était interrompue autrement que par un refus, AxoLot se fermait sans message.

**Contreparties :** un compte sans mot de passe administrateur ne peut plus ouvrir AxoLot. Voir aussi ARCHITECTURE §5 pour l'autorisation qui reste active.

**Reste à vérifier :**
- [ ] Une vraie demande UAC sur ton PC
- [ ] Les relevés complets automatiques avec PawnIO : il n'est pas installé dans la VM
- [ ] Un compte standard qui saisit le mot de passe d'un autre compte administrateur
- [x] L'installateur 1.5 : essayé en 1.5.1, voir ci-dessous

**Installateur, version 1.5.1 (158 tests automatisés), en VM Windows 11 :**
- Défaut trouvé en 1.5.0 : mise à jour impossible (code 5) avec AxoLot ouvert, car Windows ne pouvait pas fermer le processus admin, sans fenêtre. Corrigé par une fenêtre invisible qui accepte la fermeture, sauf pendant une action
- Mise à jour de la 1.3 ouverte vers la 1.5.0 : code 0, données inchangées. Réinstallation de la 1.5.1 ouverte : code 0, application fermée
- Installation lancée pendant CHKDSK : refusée (code 5), CHKDSK terminé et noté « Effectuée ». L'interface, elle, a été fermée
- Désinstallation : code 0, dossier et raccourcis retirés, données gardées
- Essais en mode silencieux seulement : les écrans de l'assistant n'ont pas été rejoués

## Lot 13 : AxoPulse pour Linux, version 2.0.0-alpha.1
- [x] Relevés par les interfaces du noyau : processeur, mémoire, disques, réseau, batterie, ventilateurs, tensions et cartes graphiques AMD, Intel et NVIDIA
- [x] Aucun droit root, aucune autorisation demandée : AxoPulse ne fait que lire. La règle « admin obligatoire » concerne Windows ; elle reviendra avec AxoCare
- [x] Même interface, mêmes réglages, historique et alertes que sous Windows
- [x] Archive portable `AxoPulse-2.0.0-alpha.1-linux-x64.tar.gz`

**Validé quand :** AxoPulse s'ouvre avec un compte ordinaire et ses valeurs correspondent à celles du système.

**Résultats (164 tests automatisés), sur Ubuntu 24.04 et Fedora 44 sous WSL :**
- Ouverture en moins de 2 s, environ 75 Mo de mémoire propre et 1 % d'un cœur
- 85 capteurs lus. Température et puissance de la carte NVIDIA cohérentes avec `nvidia-smi`
- Interface en français (Ubuntu) et en anglais (Fedora), mini-fenêtre, historique et réglages vérifiés
- AxoPulse pour Windows relancé sans droits admin après la refonte : écrans Performance et Réglages inchangés

**Corrigé pendant l'essai :**
- Sans `xdg-open`, « Ouvrir le dossier » fermait AxoPulse. Un message s'affiche maintenant
- GNOME n'a pas de zone de notification : une fenêtre réduite y serait devenue introuvable. Cette option est réservée à Windows
- Rendu logiciel, comme sous Windows, pour laisser la carte graphique en veille

**Reste à vérifier, WSL ne donnant pas accès au matériel :**
- [ ] Températures du processeur, ventilateurs, tensions, SSD, cartes AMD et Intel : testés seulement sur des fichiers factices
- [ ] Consommation du processeur : réservée à root par le noyau, donc « non disponible » pour un compte ordinaire
- [ ] Debian, vrais bureaux GNOME et KDE (réduction de la fenêtre comprise), ARM64

**Bibliothèques requises :** libX11, libICE, libSM, fontconfig, ICU et SQLite. Les paquets du lot 15 les déclareront.

## Lot 13 bis : Pilotes Windows et avancement, version 1.6 (demandé le 18 décembre 2026)
- [x] Recherche commune : programmes par winget, pilotes par Windows Update
- [x] Installation d'un pilote ou de tous, après copie de l'ancien et point de restauration
- [x] Pilote plus ancien que l'actuel : signalé, et exclu de « Tout installer »
- [x] Barre d'avancement comme KUDU : étape, numéro, pourcentage réel et nom, pour les programmes et les pilotes
- [x] BIOS et microprogrammes écartés ; réglage « pas de pilotes par Windows Update » respecté

**Validé quand :** un pilote s'installe depuis AxoCare avec ses sauvegardes, et la barre suit le vrai téléchargement.

**Résultats (173 tests automatisés), en VM Windows 11 avec de faux périphériques et de vrais pilotes de Microsoft :**
- Trois pilotes Intel installés ensemble en 17 s, relus et notés « Effectuée »
- Quatre pilotes (BenQ, Dell, Lenovo, Realtek) installés sur un matériel absent : erreur détectée, « À vérifier » dans l'historique
- Copie d'un pilote ajouté, création et réutilisation d'un point de restauration vérifiées. Protection du système coupée : refus, rien n'est installé
- Git 2.45 vers 2.56 : téléchargement suivi de 1 à 91 %, puis installation
- Fenêtre fermée pendant la mise à jour de 7-Zip : elle se termine quand même

**Limites :**
- L'installeur d'un programme ne dit pas où il en est : la barre défile pendant cette étape
- Les petits pilotes passent trop vite pour afficher un pourcentage

**Reste à vérifier :**
- [ ] Un pilote sur du vrai matériel : Windows Update n'en propose aucun pour ton PC aujourd'hui
- [ ] Un pilote graphique (coupure de l'écran), un pilote qui exige un redémarrage, Windows 10

## Lot 14 : AxoCare pour Linux, version 2.0.0-alpha.2
- [x] Caches, paquets (apt, dnf), journaux systemd et démarrage, avec le moteur de sécurité
- [x] Autorisation administrateur unique au lancement par `pkexec` (avancée du lot 15)
- [x] Barre d'avancement réelle pour apt et dnf
- [x] Essais sur dossiers factices et machines de test
- [x] Archive portable `AxoCare-2.0.0-alpha.2-linux-x64.tar.gz`

**Validé quand :** nettoyage, démarrage et mises à jour fonctionnent sur Ubuntu et Fedora, et chaque action réversible s'annule.

**Résultats (174 tests sous Windows, 22 sous Linux), sur Ubuntu 24.04 et Fedora 44 dans WSL :**
- 11 fichiers factices mis en quarantaine, puis tous remis (Ubuntu) ou purgés (Fedora)
- Programme de démarrage du système désactivé puis rétabli, sans toucher à `/etc`
- 168 paquets mis à jour avec apt, 150 avec dnf. Fenêtre tuée pendant dnf : l'installation se termine et l'historique l'indique
- Caches d'apt et de dnf vidés, ancien journal retiré, mode simulation et anglais vérifiés
- Relecture de sécurité : aucune élévation de droits trouvée. Corrigés : disque plein pendant une installation, dépôt dnf manquant passé sous silence, annonce de mise à jour trop rassurante, annulation du démarrage après la disparition du fichier du système
- Windows : les 20 pages s'ouvrent après la séparation du code, sans droits admin. Les actions sont couvertes par les tests, pas rejouées à la main

**Limites :**
- Une mise à jour peut entraîner des paquets liés : ils sont annoncés en général, et listés seulement dans le rapport
- Pas de flatpak, snap ni dnf 4 (RHEL et dérivés). Les services systemd ne sont pas dans la liste de démarrage
- Pages Espace disque et Doublons réservées à Windows pour l'instant
- Un autre compte du même PC peut bloquer l'écriture du journal admin, donc faire échouer une action ; il ne peut rien modifier

**Reste à vérifier :**
- [ ] Vraie fenêtre de mot de passe : les essais utilisaient une règle polkit sans mot de passe
- [ ] Debian, vrais bureaux GNOME et KDE, ouverture d'un rapport, ARM64
- [ ] Mise à jour d'un noyau ou d'un pilote NVIDIA sur du vrai matériel

## Lot 15 : AxoLot pour Linux, version 2.0.0-beta.1
- [x] Lanceur : accueil, entretien, mesures, chronologie, pannes, avant/après, usure et carnet
- [x] Chronologie depuis l'historique d'apt ou de dnf et le journal de systemd ; arrêts brutaux, plantages, erreurs de disque, de matériel et de pilote graphique
- [x] Contrôles propres à Linux : fin de support, services en échec, redémarrage en attente
- [x] Paquets deb et rpm, archive portable, demande polkit en français et en anglais
- [x] Guide pour Linux, ouvert depuis « À propos »

**Validé quand :** les paquets s'installent, se lancent et se retirent sur Ubuntu et Fedora, et un arrêt brutal est retrouvé dans le journal.

**Résultats (174 tests sous Windows, 28 sous Linux), sur Ubuntu 24.04 et Fedora 44 dans WSL :**
- Installation, lancement par les commandes `axolot`, `axocare` et `axopulse`, remplacement et retrait réussis. Remplacement ou retrait refusés tant qu'AxoLot est ouvert
- Faux journal sur Ubuntu : deux coupures sur deux trouvées, dont une en veille, l'arrêt normal ignoré, et les erreurs de disque, de mémoire et de pilote affichées
- Carnet de santé enregistré sans nom de compte ni nom de PC
- Autorisation refusée ou mauvais mot de passe : AxoLot ne s'ouvre pas et l'explique
- Windows inchangé : ses 20 pages s'ouvrent après la séparation de l'accueil

**Non testé :**
- Vrai PC sous Linux : températures, vraie coupure, vraie batterie, mise à jour du noyau ou de NVIDIA
- Menu des applications et fenêtre de mot de passe de GNOME ou KDE, avec le bon mot de passe : WSL n'a pas de session de bureau
- Debian, Linux Mint, ARM64

**Limites :**
- Analyse planifiée absente sous Linux. Usure des SSD ajoutée au lot 15 bis
- Paquets non signés. L'adresse du mainteneur est fictive : à régler avant une diffusion publique

## Lot 15 bis : usure des SSD sous Linux, version 2.0.0-beta.2 (demandé le 18 décembre 2026)
- [x] Journal de santé NVMe lu par le processus admin, avec une commande sans paramètre et en lecture seule
- [x] Mêmes constats, tendances et alertes que sous Windows

**Validé quand :** AxoLot lit un SSD NVMe sous Linux et signale un défaut annoncé par le disque.

**Résultats :** le programme livré, lancé dans une machine QEMU avec le noyau d'Ubuntu 6.8, lit deux SSD NVMe émulés. Le volume écrit est exact, et l'avertissement critique simulé est remonté.

**Non testé :** un vrai SSD, et l'affichage d'un SSD dans la fenêtre Linux (elle partage son code avec Windows).

**Limite :** SSD NVMe seulement. L'usure des disques SATA dépend du fabricant et n'est pas lue, comme sous Windows.

**Constat sur Fedora :** retirer AxoLot pendant qu'il est ouvert le laisse en place, mais dnf enlève quand même ses dépendances devenues inutiles. Il faut le fermer et relancer le retrait, comme le dit le guide.

## Lot 16 : AxoPulse pour macOS, version 3.0.0-alpha.1
- [x] Processeur par cœur, mémoire, puce graphique, disques, batterie et réseau, par les interfaces publiques du noyau et IOKit, sans mot de passe
- [x] Application et image disque pour puce Apple et pour Intel
- [x] Essais automatiques sur un Mac de GitHub, à chaque envoi de la branche `macos`

**Validé quand :** AxoPulse s'installe depuis l'image disque, s'ouvre et affiche de vraies mesures sur macOS.

**Résultats, sur une machine virtuelle macOS 15.8.3 (puce M2 Pro virtuelle) :**
- 5 tests sur 5. Processeur, mémoire, disque et réseau mesurés ; historique écrit avec le SQLite de macOS
- Version Apple, et version Intel par la traduction Rosetta : installées, ouvertes en français, Performance, Capteurs et Réglages affichés au clic, puis fermées sans plantage
- Mémoire : 219 à 258 Mo relevés par `ps`
- Après la mise en commun du code des capteurs : 174 tests sous Windows, 28 sur Ubuntu et 28 sur Fedora

**Non testé :**
- Un vrai Mac : batterie, charge de la puce graphique (la machine virtuelle ne la donne pas), disques externes, veille
- Un vrai Mac Intel, macOS 26 et 27
- L'avertissement de macOS au premier lancement, et la mini-fenêtre

**Limites :**
- Ni température du processeur ni ventilateurs : Apple ne documente pas leur lecture
- Application non notarisée par Apple : au premier lancement, l'autoriser dans Réglages Système, Confidentialité et sécurité. La notarisation demande un compte développeur Apple payant
- Pas de réduction dans la barre des menus, ni de guide pour Mac
- La machine virtuelle a montré une fois une seconde carte graphique « Unknown Unknown », sans valeur

## Lot 17 : AxoCare pour macOS, version 3.0.0-alpha.2
- [x] Nettoyage : 13 règles sourcées (rapports de plantage, navigateurs, applications, pip, Homebrew, Steam), en quarantaine et annulable
- [x] Démarrage : programmes lancés par launchd à l'ouverture de session, désactivés puis réactivés sans toucher leur fichier
- [x] Historique et annulation. Aucune action ne demande de mot de passe
- [x] Quarantaine commune à Linux et macOS, avec les mêmes tests
- [x] Essais automatiques bornés dans le temps, avec journal et captures

**Validé quand :** AxoCare nettoie, annule et règle le démarrage sur macOS, sans rien perdre.

**Résultats, sur une machine virtuelle macOS 15 (puce M2 Pro virtuelle) :**
- 14 tests sur 14
- Application livrée, au clic : 115 fichiers mis en quarantaine, cookies gardés, puis fichiers remis à l'identique ; programme désactivé puis réactivé
- 194 tests sous Windows, 28 sur Ubuntu et 28 sur Fedora

**Non testé :**
- Un vrai Mac, un vrai Mac Intel, macOS 26 et 27
- Les vrais caches de chaque application : les essais utilisent de faux fichiers
- AxoCare pour Intel : image disque construite, jamais ouverte
- Les essais se figeaient parfois sur le Mac de GitHub. Le dernier passe, sans le vrai Chrome ; la cause n'est pas prouvée
- L'avertissement de macOS au premier lancement, le clavier et VoiceOver

**Limites :**
- Ni Safari ni les applications isolées : macOS protège leurs dossiers. Les éléments d'ouverture se règlent dans Réglages Système
- Un fichier ouvert est repéré comme le fait `lsof`, parmi les programmes du compte. Un fichier ouvert juste après ce contrôle, ou seulement projeté en mémoire, peut être déplacé : son programme garde son accès et l'annulation le remet
- Pas de mises à jour, de désinstallation ni de réparation : elles restent à Apple

## Lot 18 : AxoLot pour macOS, version 3.0.0-alpha.3
- [x] Accueil : constats propres au Mac (mises à jour Apple en attente, état du disque, Time Machine, intégrité du système, Gatekeeper, FileVault), lus sans mot de passe ni Internet
- [x] Chronologie : installations et mises à jour, applications ajoutées, mises à jour ou retirées, plantages, relances de la carte graphique
- [x] Pannes : un démarrage sans arrêt noté avant lui est une coupure. Le rapport d'arrêt du noyau lui est rattaché, avec l'extension citée et les conseils d'Apple
- [x] Avant/après, usure de la batterie, place libre et carnet de santé, avec les dossiers `/Users` masqués
- [x] Guide pour Mac, livré dans les trois applications
- [x] Tous systèmes : l'infobulle d'un menu ne couvre plus l'entrée suivante, et « Historique de l'espace » devient « Place libre », car le nom était coupé
- [x] Windows 1.8.2 : ces deux corrections, et une barre latérale élargie (276 points au lieu de 228), car « Applications préinstallées », « Espace par programme » et « Version de Windows » y étaient coupés

**Validé quand :** AxoLot s'ouvre sur un Mac, montre son état et explique une coupure simulée.

**Résultats, sur une machine virtuelle macOS 15 (puce M2 Pro virtuelle) :**
- 19 tests sur 19
- Application livrée, au clic : écrans ouverts un par un, plantage provoqué daté, coupure et rapport d'arrêt du noyau simulés, réunis en une seule panne
- AxoLot Intel ouvert par la traduction Rosetta
- 194 tests sous Windows, 28 sur Ubuntu et 28 sur Fedora

**Non testé :**
- Un vrai Mac, un vrai Mac Intel, macOS 26 et 27
- Un vrai arrêt du noyau : le rapport était écrit à la main, au format d'Apple
- Une vraie batterie, un disque qui annonce son état, un disque Time Machine réglé, un programme figé
- Un compte sans droits d'administrateur, l'enregistrement du carnet de santé depuis l'application
- Le clavier, VoiceOver et l'avertissement de macOS au premier lancement

**Limites :**
- Ni durée de démarrage, ni usure du disque, ni date de la dernière sauvegarde : macOS ne les donne pas sans outil non documenté ou accès complet au disque
- Une application copiée à la main n'a pas de date : AxoLot ne la suit qu'à partir de sa première ouverture
- Les erreurs de disque et de matériel ne sont pas relevées : elles sont dans le journal unifié, long à parcourir. Il a fallu 19 s pour une seule recherche
- Seul le disque de démarrage est suivi

## Finitions : Linux 2.0.0-beta.3 et macOS 3.0.0-alpha.4 (demandé le 19 décembre 2026)
- [x] Barre latérale élargie dans les paquets Linux et macOS
- [x] macOS : les textes disent « Mac » et non « PC ». Le remplacement se fait à la lecture des textes, un test contrôle les deux langues
- [x] Linux : le paquet deb recommande `distro-info-data`. Sans lui, un Debian minimal ne donne pas sa date de fin de support

**Résultats :**
- Windows 10 22H2 avec la 1.8.2, en anglais : installation, mise à jour depuis la 1.8.1 et désinstallation ; les 40 écrans des menus s'ouvrent
- Debian 13 dans WSL : 28 tests sur 28, paquet installé et retiré, fichiers factices mis en quarantaine puis remis, 47 mises à jour installées depuis AxoLot
- Ubuntu et Fedora : 28 tests sur 28, mise à jour depuis la bêta 2, ouverture
- Mac virtuel de GitHub : 19 tests sur 19, AxoLot et AxoCare au clic, versions Intel ouvertes
- 196 tests sous Windows

**Non testé :** Debian avec un vrai bureau GNOME ou KDE, sa vraie fenêtre de mot de passe et de vrais capteurs.

## Lots suivants pour macOS
Aucun : macOS est [retiré du projet](#retrait-de-macos-demandé-le-2-janvier-2027).

## Menus déroulants, version 1.7 (demandé le 19 décembre 2026)
- [x] Barre latérale rangée comme KUDU : Accueil, Nettoyer, Protection, Monitoring, puis « Gérer » avec Logiciels, Stockage, Activité et pannes
- [x] Logiciels et pilotes séparés, et nouveaux écrans : Pilotes, Gros fichiers, Entretien du disque, Réseau, Services, Tâches planifiées, Récupération, Analyse planifiée, À propos. Menu « Système » propre à AxoLot : KUDU met les services dans Performance et le réseau dans Nettoyage
- [x] Un seul menu ouvert à la fois ; celui de l'écran affiché s'ouvre seul. Fenêtre étroite : menu volant à côté de l'icône
- [x] Un menu qui n'aurait qu'un écran laisse place à cet écran (Historique dans AxoCare)

**Résultats :** sous Windows, les 20 écrans s'ouvrent dans le bon menu, fenêtre large et étroite ; 174 tests.

## Registre et broyeur (demandé le 19 décembre 2026)
- [x] Registre : recherche des entrées orphelines, choix une par une, retrait annulable
- [x] Broyeur : fichiers choisis un par un, case « J'ai compris » puis confirmation, type de disque affiché
- [x] Essai en VM du retrait pour tous les comptes : trois entrées retirées, puis remises à l'identique
- [x] Essai en VM du broyeur, en lisant le disque brut : trois tailles de fichier, contenu trouvé avant, plus rien après

**Résultats :** 180 tests, sur une clé et des dossiers factices. Sur le PC réel, en lecture seule : une seule entrée proposée, contrôlée à la main et juste.

**Limites :** aucun essai sur un vrai disque dur, les disques de ce PC sont des SSD. Le journal interne de NTFS, que Windows ne laisse pas lire, n'a pas pu être contrôlé : il peut garder un temps un morceau d'un très petit fichier.

## Autres fonctions de KUDU et version de Windows, version 1.8 (demandé le 19 décembre 2026)
- [x] Nettoyer : Dossiers vides, Mes dossiers, Clic droit
- [x] Protection : Antivirus (Defender), Durcissement, Pare-feu en lecture seule
- [x] Logiciels : Version de Windows, Applications préinstallées
- [x] Stockage : Téléchargements, Espace par programme, Historique de l'espace

**Résultats :** 194 tests. En VM Windows 11 24H2 : deux applications retirées ; réglages de durcissement, entrée du clic droit et dossier vide modifiés puis remis ; analyse Defender terminée en 140 s. Sur le PC réel, en lecture seule : les écrans s'affichent, fenêtre large et étroite.

**Non testé :**
- **Le vrai passage de 24H2 à 25H2 ou 26H2.** La VM a une édition d'évaluation, et Windows Update ne lui propose aucune version plus récente. Seul le même chemin d'installation a été essayé, avec un correctif .NET
- Le titre exact que Windows Update donne à ces versions : AxoLot s'appuie sur les titres publiés par Microsoft et sur la catégorie « Upgrades »
- Une vraie menace trouvée par Defender, les nouveaux écrans au clavier et avec un lecteur d'écran

**Non repris de KUDU, volontairement :**
- Cloud : contraire au « 100 % local »
- Fuites de mots de passe : l'adresse serait envoyée à un service extérieur
- Mode jeu : promesse de FPS
- Antivirus maison et listes de blocage téléchargées : Defender fait ce travail
- Failles connues des programmes : les mises à jour winget y répondent

## Lot 19 : dire vrai et finir le geste (audit du 19 décembre 2026)
Constats dans [l'audit](AUDIT.md). Les lots 20 et 21 y sont décrits aussi.
- [x] Nettoyage : « Libérer » proposé aussitôt, annoncé comme définitif. Le refus est le choix par défaut et garde la quarantaine
- [x] Confidentialité et Durcissement : état écrit sur chaque ligne. Un réglage éteint n'est plus décrit comme actif, ni dans la liste, ni dans la confirmation
- [x] Accueil : erreurs matérielles répétées, erreurs non corrigées et surchauffes répétées. Quatre tuiles par rangée dès 800 points
- [x] Texte d'aide des champs lisible, noms de capteurs entiers à 1000 points
- [x] Historique : une commande sans effet dit « rien n'a changé », sans se contredire
- [x] Espace par programme : « Désinstaller » sur chaque ligne
- [x] Ponctuation de la batterie, « Usage » pour la mémoire en anglais

**Seuils choisis par AxoLot, faute de source :** 10 erreurs corrigées par composant, ou 3 surchauffes, en 7 jours. Ils sont écrits dans la preuve.

**Choix :** les fichiers personnels (Téléchargements, Doublons, Mes dossiers) restent en quarantaine, sans proposition de les supprimer aussitôt.

**Résultats :** 199 tests sous Windows, 28 sur 28 sous Ubuntu, Fedora et Debian. 41 écrans rouverts en français et en anglais, aucun capteur coupé aux quatre largeurs. Contraste du texte d'aide : 8,4, contre 2,8 avant. En VM Windows 11, depuis l'accueil : 5 clics, 9 941 fichiers libérés, quarantaine vide.

**Non testé :** les nouveaux textes avec le Narrateur, les nouveautés communes sur Mac, une vraie erreur matérielle non corrigée.

## Lot 20 : « Pourquoi mon PC est lent ? »
- [x] Performance : ce qui sature, et les cinq programmes qui occupent le plus, triés par processeur, mémoire ou lectures et écritures. Programmes du système compris, sans droits admin
- [x] Recherche d'un écran avec Ctrl+K (⌘K sur Mac), par nom ou par mot courant, sur les trois systèmes
- [x] Nettoyage : corbeille avec sa taille, vidage annoncé comme définitif, vérifié et inscrit au journal

**Seuils choisis par AxoLot, faute de source :** processeur à 80 %, mémoire ou disque à 90 %. Ils sont écrits sous la liste.

**Choix :**
- AxoLot ne ferme aucun programme : il ouvre le Gestionnaire des tâches.
- « Lu et écrit » additionne disque et réseau, car Windows ne les sépare pas dans ce compteur.
- Un processus du système dont le fichier reste illisible garde son nom, avec une explication tirée de ce nom.
- Programmes gourmands et corbeille n'existent que sous Windows.

**Résultats :** 209 tests sous Windows, 28 sur 28 sous Ubuntu, Fedora et Debian. Un programme d'essai chargeant la moitié du processeur sort premier à 49,7 %, contre 50,0 % dans le Gestionnaire des tâches (VM). Mémoire identique au dixième de Mo pour les cinq programmes comparés. 41 écrans sur 41 ouverts au clavier, en français et en anglais. Corbeille vidée deux fois en VM, 30 puis 12 fichiers factices, et annulation sans effet. Charge d'AxoLot : 0,11 % fenêtre réduite, 0,30 % visible, sans les relevés complets.

**Non testé :** la recherche sur un vrai Mac et sous Linux à l'écran, le Narrateur, la charge avec les relevés complets, une corbeille que Windows refuse de lire, un PC vraiment saturé en mémoire ou en disque.

## Lot 21 : menus plus courts
- [x] Windows passe de 41 à 34 écrans, sans perdre une fonction
- [x] Le titre de chaque écran reprend le nom du menu
- [x] Nettoyage, Registre, Dossiers vides, Téléchargements et Applications préinstallées s'analysent à l'ouverture. Ces lectures ont pris moins de 0,3 s chacune sur le portable. Les analyses longues ou par Internet restent à la demande
- [x] Un seul verbe, « Analyser », à la place de Rechercher, Chercher et Mesurer
- [x] Démarrage et Tâches planifiées : nom lu dans le fichier du programme, nom technique en petit
- [x] Performance : session enregistrée pendant un jeu ou un rendu
- [x] Accueil : présentation en trois phrases, masquée une fois lue
- [x] Accords selon le nombre : « 1 fichier », « 2 fichiers »

**Où sont passés les écrans retirés :**

| Avant | Maintenant |
|---|---|
| Gros fichiers, Place libre | Onglets d'Espace disque |
| Espace par programme | Désinstaller, tri « Par place prise » |
| Antivirus | Bas de Sécurité |
| Entretien du disque, Réseau | Réparation |
| Analyse planifiée | Préférences |

**Choix :**
- Les anciens noms restent trouvables avec Ctrl+K.
- Le point de restauration reste dans Récupération. Réparation y mène par un bouton.
- Un outil fourni par Windows garde son nom technique : « Processus hôte Windows » ne dirait pas ce qui se lance.
- Une session s'arrête et se garde à la fermeture d'AxoLot. Un plantage la perd.
- Sous Linux et macOS, Place libre reste un écran : ces versions n'ont pas Espace disque.

**Résultats :** 220 tests sous Windows, 28 sur 28 sous Ubuntu, Fedora et Debian. Les boutons, cases, listes et champs des écrans ont été relevés avant et après : chacun se retrouve, parfois sous son nouveau nom. 34 écrans ouverts en français et en anglais, titres identiques au menu, aucun texte coupé aux quatre largeurs, sauf des noms de composants déjà abrégés avant dans Performance. 34 sur 34 trouvés au clavier. Session de 12 s enregistrée fenêtre réduite, affichée, puis retirée. Sous Ubuntu, cinq recherches au clavier à l'écran : quatre ouvraient l'écran attendu, « session » menait à Démarrage au lieu de Performance, corrigé depuis.

**Non testé :** le lot sur un vrai Mac, le Narrateur, une session pendant un vrai jeu ou avec les relevés complets, l'analyse antivirus et les réparations rejouées depuis leur nouvel emplacement (leur code d'action n'a pas changé).

## Version Windows 1.9.0
Réunit les lots 19 à 21.

**Corrigé pendant l'essai en VM :**
- La 1.8.2 ne s'ouvre plus si l'historique contient une action ajoutée par une version plus récente. La 1.9.0 montrera une telle action sans permettre de l'annuler, au lieu de planter.
- Fermer la fenêtre pendant une réparation, puis en lancer une autre, affichait un refus technique en anglais. Le message dit maintenant qu'une autre fenêtre travaille.

**Limite :** revenir de la 1.9.0 à la 1.8.2 reste risqué. Si la corbeille a été vidée avec la 1.9.0, la 1.8.2 ne s'ouvre plus. Il faut alors réinstaller la 1.9.0.

**Résultats en VM Windows 11 :** installation neuve, puis mise à jour depuis la 1.8.2, d'abord fermée puis ouverte. Les 34 écrans s'ouvrent dans la version installée, AxoCare et AxoPulse aussi. Analyse rapide de Microsoft Defender et vérification des disques réussies depuis leur nouvel emplacement. Désinstallation propre, l'historique reste sur le PC. 221 tests sous Windows.

**Non testé :** l'assistant d'installation à la main (les essais étaient silencieux), la 1.9.0 sous Windows 10, un autre PC.

## Linux 2.0.0-beta.4 et macOS 3.0.0-alpha.5
Apportent la partie commune des lots 19 à 21 : recherche au clavier, sessions enregistrées, nettoyage analysé à l'ouverture, libération directe de l'espace, titres identiques au menu, présentation au premier lancement.

**Corrigé :** la présentation parlait de surveiller les températures. Sur Mac, seule celle de la batterie est lisible : elle parle maintenant du matériel. La 1.9.0 pour Windows garde l'ancienne phrase.

**macOS reste en alpha** tant qu'aucun essai n'a eu lieu sur un vrai Mac.

**Résultats :**
- Ubuntu, Fedora et Debian (WSL) : 28 tests sur 28, mise à jour depuis la bêta 3, ouverture, recherche au clavier et retrait
- Ubuntu, au clic : 17 fichiers factices mis en quarantaine puis remis, les 6 comparés sont identiques ; session enregistrée
- Mac virtuel de GitHub (macOS 15) : 19 tests sur 19 ; nettoyage, annulation et démarrage dans AxoCare ; recherche avec ⌘K dans AxoLot ; session enregistrée dans AxoPulse, versions Apple et Intel

**Non testé :** un vrai PC Linux, un vrai Mac, un vrai bureau GNOME ou KDE, les lecteurs d'écran.

**Publiées** le 2026-12-20 comme versions d'essai. Le paquet rpm a été refait à partir des mêmes fichiers : le premier contenait le nom du PC qui l'avait construit.

## Lot 22 : derniers points de l'audit
Reprend D4, F6, F7 et F8 de l'[audit](AUDIT.md).

**Contenu :**
- **Raccourcis cassés** (F8), dans « Nettoyer > Registre et raccourcis » : Bureau et menu Démarrer, du compte et de tous les comptes. Rien n'est coché d'office. Le raccourci part en quarantaine et se remet depuis l'historique.
- **TRIM des SSD** (F7), dans « Système > Réparation » : une ligne par SSD, avec son état et le dernier entretien fait par Windows. Le lancement passe par `defrag.exe /L`, après accord. Il est annoncé comme irréversible.
- **Nouvelle version** (F6), dans « À propos » : AxoLot interroge la page des versions sur GitHub, seulement quand on clique. Il ne télécharge et n'installe rien.
- **Mémoire d'AxoPulse** (D4) : la fenêtre rend sa mémoire 10 s après l'ouverture et à chaque réduction.

**Règles des raccourcis :** un raccourci n'est proposé que si son fichier a disparu avec certitude. Sont laissés de côté : disque absent ou réseau, fichier déplacé, programme du Microsoft Store ou géré par Windows Installer, raccourci illisible. La cible est vérifiée une seconde fois juste avant l'action.

**Mémoire mesurée sur ce PC :** la fenêtre passe de 60 à 47 Mo de mémoire privée. Le lecteur de capteurs garde environ 70 Mo, dont 48 pour les pilotes graphiques Intel et NVIDIA : AxoLot ne peut pas les réduire. Total privé : environ 117 Mo. En comptant la mémoire partagée avec Windows, le total reste au-dessus de l'objectif de 150 Mo.

**Corrigé pendant l'essai en VM :** les raccourcis de « Tous les comptes » étaient proposés, puis refusés. L'aperçu sans droits ne connaissait pas cette action. Un test le vérifie maintenant.

**Résultats :**
- 237 tests sous Windows, 28 sous Ubuntu, Fedora et Debian (WSL)
- Sur ce PC, en lecture seule : 130 raccourcis lus comme le fait Windows, 61 laissés de côté, aucun écart, aucun cassé
- VM Windows 11 : un raccourci du compte et un de tous les comptes retirés puis remis, identiques à l'octet près ; celui qui fonctionne n'est pas proposé
- TRIM : état lu sur les deux SSD de ce PC. Dans la VM, la commande seule réussit et écrit l'événement lu par AxoLot

**Non testé :**
- le lancement du TRIM depuis AxoLot : le disque de la VM ne se déclare pas comme SSD, la ligne n'y apparaît donc pas
- la recherche d'une nouvelle version face au vrai GitHub : sa page n'existe qu'une fois le dépôt public et une version publiée
- un SSD externe, Windows 10, un Mac

## Version Windows 1.10.0
Apporte le lot 22. Première version construite depuis que le dépôt est public, sous licence MIT.

**Ajouté :** un README pour la page du projet, et la licence d'AxoLot dans le fichier livré avec les programmes. Le guide ne cite plus la version 1.0.

**Résultats en VM Windows 11 :** mise à jour depuis la 1.9.0 avec AxoLot ouvert, puis désinstallation et installation neuve, sans redémarrage. 31 écrans ouverts l'un après l'autre dans la version installée, en plus de l'accueil et d'« À propos ». AxoCare et AxoPulse s'ouvrent. La recherche d'une nouvelle version interroge le vrai GitHub et répond qu'aucune n'est publiée. 237 tests sous Windows.

**Non testé :** l'assistant d'installation à la main (les essais étaient silencieux), la 1.10.0 sous Windows 10, l'annonce d'une vraie version plus récente, le téléchargement depuis GitHub et l'avertissement de Windows qui l'accompagne.

## Lot 23 : AxoLot se met à jour
Demandé par l'utilisateur après la publication de la 1.10.0.

**Contenu :**
- **Vérification à l'ouverture**, au plus une fois par jour. Elle est **coupée au départ**, comme l'utilisateur l'a choisi : l'accès au réseau reste à sa demande. Réglage dans « Réglages > À propos », commun aux trois programmes. Un bandeau annonce la nouvelle version. Sans connexion, rien ne s'affiche.
- **Télécharger et installer**, dans AxoLot et AxoCare : accord, téléchargement, contrôle de l'empreinte, autorisation de Windows, installation, réouverture sans droits élevés.
- Dans AxoPulse, la version portable, Linux et macOS : le bouton ouvre la page de la version.

**Sécurité :**
- L'adresse est construite par AxoLot, jamais reprise de la réponse de GitHub. La taille annoncée ne peut pas être dépassée.
- Le fichier est contrôlé une fois écrit, puis gardé ouvert jusqu'au lancement : il ne peut pas être remplacé entre les deux.
- L'action passe par le moteur de sécurité, avec aperçu et accord. L'historique conclut à la réouverture, d'après la version en place.
- **Limite :** l'empreinte vient de GitHub, comme le fichier. Elle détecte un fichier abîmé ou remplacé en route, pas un compte GitHub piraté. Seule une signature des programmes y répondrait.

**Résultats :** 246 tests sous Windows, 28 sous Ubuntu, Fedora et Debian (WSL). En VM Windows 11, une version d'essai 1.9.9 s'est mise à jour vers la 1.10.0 réellement publiée, depuis le bandeau. L'installateur 1.11.0, lancé avec les mêmes options, ferme AxoLot, le remplace et le rouvre sans droits élevés. Le fichier téléchargé est effacé à l'ouverture suivante.

**Non testé :** le refus de l'autorisation de Windows (la VM accepte seule), la coupure de la connexion pendant un vrai téléchargement, la mise à jour depuis AxoCare, un compte sans droits d'administrateur, Windows 10. La 1.10.0 n'a pas cette fonction : le passage à la 1.11.0 se fait encore à la main.

## Version Windows 1.11.0
Apporte le lot 23. Le projet passe au compte GitHub GuloLab : AxoLot cherche ses versions à la nouvelle adresse.

**Corrigé :** après une mise à jour réussie, l'historique ne parle plus d'un arrêt inattendu.

**Résultats en VM Windows 11 :** mise à jour depuis la 1.10.0 avec AxoLot ouvert, réouverture sans droits élevés, 31 écrans ouverts l'un après l'autre, AxoCare et AxoPulse ouverts, désinstallation. 246 tests sous Windows.

**Non testé :** la recherche de version à la nouvelle adresse depuis la version installée, car l'essai a eu lieu avant le transfert. S'y ajoutent les limites du lot 23.

## Version Windows 1.11.1
Apporte l'adresse d'assistance, axolot@gulolab.fr, dans « À propos » d'AxoLot, d'AxoCare et d'AxoPulse, et .NET 10.0.16, qui corrige des failles de sécurité de .NET.

**Résultats dans Windows Sandbox (Windows 11) :** mise à jour depuis la 1.11.0 avec AxoLot ouvert, trois programmes ouverts, adresse affichée dans chacun, désinstallation. 246 tests sous Windows.

**Non testé :** la mise à jour depuis le bouton d'AxoLot, l'ouverture de la messagerie par le bouton de l'assistance, la version portable, Windows 10.

## Linux 2.0.0-beta.5 et macOS 3.0.0-alpha.6

Apportent aux deux systèmes la recherche d'une nouvelle version des lots 22 et 23. AxoLot cherche sur demande, ou à l'ouverture si tu l'actives. Il ne télécharge rien : il ouvre la page de la version. Les guides l'expliquent.

**Résultats sous Ubuntu 24.04, Fedora 44 et Debian 13 (WSL) :** 28 tests, mise à jour depuis la bêta 4, trois programmes ouverts. Une version d'essai numérotée bêta 3 trouve la vraie bêta 4 sur GitHub. La vérification à l'ouverture est coupée d'origine, et reste coupée après réouverture.

**Résultats sur un Mac virtuel de GitHub (macOS 15) :** 19 tests, nettoyage et annulation, bandeau de nouvelle version, recherche sur GitHub, coupure de la vérification, versions Apple et Intel ouvertes. Au premier essai, GitHub a refusé la recherche (403) : il limite à 60 par heure les requêtes anonymes d'une même adresse, et ses Mac en partagent. AxoLot l'a affiché sans se fermer ; le second essai est bon.

**Essais Mac chez GuloLab :** pousser la branche `macos` ne les lance plus. Les lancer avec `gh workflow run macos.yml -R GuloLab/AxoLot --ref macos`.

**Non testé :** un vrai PC sous Linux, un vrai Mac, l'ouverture de la page dans le navigateur.

## Linux 2.0.0-beta.6 et macOS 3.0.0-alpha.7

Apportent aux deux systèmes l'adresse d'assistance dans « À propos » et .NET 10.0.16, comme la version Windows 1.11.1.

**Paquets Linux chez GitHub :** `linux.yml` construit les paquets et les essaie sans WSL. Le lancer avec `gh workflow run linux.yml -R GuloLab/AxoLot --ref main`. `installer/build-linux.ps1` reste utilisable avec WSL.

**Résultats sous Ubuntu 24.04, Debian 13 et Fedora 44 (conteneurs avec systemd) :** 28 tests, mise à jour depuis la bêta 5 refusée tant qu'AxoLot est ouvert puis réussie une fois fermé, données gardées, trois programmes ouverts, adresse affichée dans chacun, archive ouverte, retrait. L'autorisation administrateur est donnée d'avance au compte d'essai.

**Résultats sur un Mac virtuel de GitHub (macOS 15) :** 19 tests, nettoyage et annulation, recherche sur GitHub, adresse affichée dans AxoLot, versions Apple et Intel ouvertes.

**Non testé :** un vrai PC sous Linux, un vrai Mac, la fenêtre du mot de passe, la mise à jour depuis l'alpha 6 sur Mac, l'ouverture de la messagerie par le bouton de l'assistance.

## Lot 24 : AxoLot se met à jour sous Linux

Comme sous Windows, « Télécharger et installer » dans « Réglages > À propos » installe la nouvelle version, sur accord. Le processus admin télécharge le paquet deb ou rpm publié sur GitHub dans un dossier de root, contrôle son empreinte, puis l'installe avec apt ou dnf. La fenêtre se relance ensuite, et Linux redemande le mot de passe.

Les paquets refusaient de s'installer sous un AxoLot ouvert. Ils laissent maintenant ouverts les deux seuls processus de l'AxoLot qui installe : le processus admin écrit leurs numéros dans /run/axolot-update, que seul root peut modifier, et l'efface ensuite. AxoCare ou AxoPulse ouvert bloque toujours l'installation.

**Limite :** cela vaut à partir de la bêta 7. Depuis la bêta 6 ou avant, la mise à jour reste à la main, AxoLot fermé : le verrou de l'ancienne version refuse sinon.

**Résultats (WSL) :** 246 tests sous Windows, 29 sous Ubuntu 24.04, Fedora 44 et Debian 13. Une fausse bêta 5 avec ce code s'est mise à jour seule vers la vraie bêta 6 publiée, sous Ubuntu et Debian, en 6 secondes, puis s'est rouverte ; journal « vérifié ». Sous Fedora, le verrou de la bêta 6 publiée a refusé, sans rien abîmer : c'est la limite ci-dessus. Le nouveau verrou, essayé avec un paquet bêta 7 local, refuse sans autorisation ou avec AxoPulse ouvert, et accepte l'AxoLot autorisé seul, avec dnf comme avec apt.

**Après publication :** la fausse bêta 5 s'est mise à jour seule vers la bêta 7 publiée, sous Fedora (6 s) comme sous Ubuntu (4 s), puis s'est rouverte.

**Non testé :** un vrai PC sous Linux.

## Lot 25 : faire de la place, avec des cases à cocher (demandé le 23 décembre 2026)

Statut : validé le 23 décembre 2026, publié dans la 1.12.0. Constats E1 à E9 dans l'[audit 1.11.1](AUDIT-1.11.1.md).

**Contenu :**
- **Nettoyage** : cases à cocher par section, source et fichier, recherche, tri par taille, âge ou nom. Le total coché et les actions restent visibles en bas.
- **Trois sections** : « Sans risque » (caches, cochés d'avance sauf celui de la carte graphique), « À vérifier » (téléchargements de plus de 30 jours et Mes dossiers, jamais cochés d'avance), « Pour aller plus loin » (ancienne version de Windows, corbeille, liens vers les autres écrans).
- **Deux actions** : « Mettre en quarantaine », ou « Libérer maintenant » pour les caches seulement. Tes fichiers passent toujours par la quarantaine.
- **Quarantaine** : nouvel écran. Remettre ou supprimer définitivement une partie des fichiers. Ceux de plus de 7 jours sont en premier.
- **Quatre règles** : npm, cache HTTP de NuGet, Go, nouveau Teams. Total : 21 sous Windows.
- **Moteur** : annulation et purge lisent le journal par groupes et montrent leur avancement.

**Retiré :** l'écran Téléchargements, réuni avec Nettoyage, et « Purger la quarantaine » dans Historique, remplacé par l'écran Quarantaine. Le menu garde 34 écrans.

**Choix :**
- `Windows.old` est seulement mesuré, à la demande. Son retrait est irréversible et supprime le retour à l'ancienne version : le bouton ouvre les réglages de Windows.
- Un programme ouvert bloque toujours sa ligne. « Revérifier » évite de refaire toute l'analyse.
- Les flèches du clavier déplacent le repère sans rien cocher ; Espace coche.

**Résultats :**
- 255 tests sous Windows, 29 sous Ubuntu 24.04, Fedora 44 et Debian 13 (WSL)
- Parcours complet hors affichage sur 20 000 fichiers factices : détail ouvert en 0,1 s, libération en 21,6 s. Fichier utilisé, programme ouvert et dossier récent laissés en place. Les 3 fichiers personnels sont allés en quarantaine ; un a été remis seul
- Sur ce PC, en lecture seule : analyse en 1 s, 3,9 Go de caches trouvés au lieu de 2,4. Une partie reste bloquée tant que ses programmes sont ouverts
- Remettre 5 000 fichiers : 2,4 s au lieu de 3,8. Les purger : 1,1 s au lieu de 2,4

**Non testé :**
- suppression réelle des nouveaux caches, puis réinstallation de paquets avec npm ou NuGet
- Go et Teams sur de vraies installations
- version publiée, lecteur d'écran. Les éléments admin de la quarantaine, Windows 10 et Windows 11 en VM ont été essayés depuis : [essai de l'application installée](#application-installée-essayée-en-vm-24-décembre-2026)
- écrans sous Linux et macOS : les tests Linux ne les ouvrent pas, et le code macOS est seulement compilé

## Lot 28 : écrans testés automatiquement

Statut : validé le 23 décembre 2026. Corrige G1 de l'[audit 1.11.1](AUDIT-1.11.1.md). Rien ne change pour l'utilisateur.

**Contenu :** un nouveau projet, `tests/AxoLot.Screens.Tests`, ouvre la vraie fenêtre d'AxoLot sans l'afficher.
- **Les 34 écrans** s'ouvrent l'un après l'autre. Un test échoue si un écran plante, ne finit pas de charger ou n'arrive pas à lire ses données, si un bouton n'a pas de nom pour un lecteur d'écran, ou s'il est coupé à 720 points de large.
- **Nettoyage et Quarantaine** sont joués avec de vrais clics et de vraies touches : cocher, refuser, libérer, remettre un seul fichier, supprimer le reste.
- **Six écrans cassés exprès** restent dans les tests. Ils prouvent que chaque contrôle voit encore son défaut.

**Sécurité :** les fichiers d'essai, le journal, les réglages et la quarantaine vont dans un dossier jetable. Aucun processus admin n'est lancé. Les autres écrans lisent ce PC sans le modifier.

**Dépendance ajoutée :** `Avalonia.Headless` 12.2.2 (MIT), pour les tests seulement. Elle n'est pas livrée avec AxoLot.

**Corrigé au passage :** un ancien test de l'accueil écrivait ses relevés dans les vraies données d'AxoLot (`events.db`, `wear.db`), et un autre laissait deux dossiers temporaires à chaque passage.

**Résultats :**
- 43 tests d'écrans réussis en 15 à 18 secondes, quatre passages de suite, et 255 tests existants
- Quatre défauts ajoutés dans une copie d'AxoLot : quatre échecs, chacun au bon endroit
- Vraies données d'AxoLot identiques avant et après les deux suites

**Captures :** la variable `AXOLOT_CAPTURES` donne un dossier où enregistrer chaque écran. Elles montrent les programmes et dossiers du PC : à ne pas publier.

**Non testé :**
- les actions des 32 autres écrans, seulement ouverts
- les fenêtres d'AxoCare et d'AxoPulse et la version anglaise, ouvertes depuis en VM seulement : [essai de l'application installée](#application-installée-essayée-en-vm-24-décembre-2026)
- les écrans sous Linux et macOS
- un lancement automatique sur GitHub : ces tests se lancent à la main

## Lot 27 : place tenue par Windows (demandé le 23 décembre 2026)

Statut : validé le 23 décembre 2026 après essai en VM Windows 11 et Windows 10, publié dans la 1.12.0. Constats dans l'[audit 1.11.1](AUDIT-1.11.1.md).

**Contenu :** un nouvel écran, « Nettoyer > Place de Windows ». « Mesurer » lit trois endroits qu'un compte sans droits admin ne voit pas, sans rien modifier. Chaque ligne a ensuite son bouton, actif seulement s'il y a quelque chose à retirer, et l'endroit est remesuré après l'action.

| Ligne | Action | Retour possible |
|---|---|---|
| Dossier temporaire de Windows | Fichiers inchangés depuis 7 jours mis en quarantaine. Un seul fichier récent protège tout son dossier | Oui, tant que la quarantaine n'est pas vidée |
| Téléchargements partagés | Cache de l'optimisation de la distribution vidé par Windows, sauf les fichiers épinglés | Non, annoncé |
| Anciennes versions des composants | DISM `/StartComponentCleanup` | Non, annoncé |

**Choix :**
- Jamais de `/ResetBase`. Même sans lui, les versions remplacées partent sans le délai de 30 jours de Windows. La page de Microsoft ne dit pas si une mise à jour récente se désinstalle encore ensuite : l'écran prévient que cela pourrait ne plus être possible.
- Le nettoyage des composants n'est proposé que si Windows le conseille. La taille affichée est un maximum : sauvegardes, fonctions désactivées et cache.
- Le cache partagé est vidé par la commande de Microsoft, `Delete-DeliveryOptimizationCache`. PowerShell n'y cherche ses modules que dans le dossier de Windows : ceux de l'utilisateur, qu'un autre programme peut modifier, seraient lancés en admin.
- Le processus admin gagne une seule commande de lecture, avec trois valeurs possibles. Elle ne reçoit aucun chemin.
- Une taille que Windows ne donne pas s'affiche « Non disponible ».

**Résultats :**
- 261 tests sous Windows, 29 sous Ubuntu 24.04, Fedora 44 et Debian 13 (WSL)
- 45 tests d'écrans : mesure, refus, accord, quarantaine et remise en place joués à la souris, avec des outils factices
- Sur ce PC, sans droits et en lecture seule : le cache partagé répond, et il est vide

**Résultats en VM, par le vrai processus admin :**

| Essai | Windows 11 26H2 | Windows 10 22H2 |
|---|---|---|
| Dossier temporaire, fichiers factices | 201 sur 202 mis en quarantaine, le fichier ouvert laissé en place ; 100 remis, 101 purgés | Pareil |
| Téléchargements partagés | 9,7 Mo rendus en 1 s | 1,6 Go rendus en 2 s |
| Mesure des composants | 2 min 45 à 6 min 40 | 7 à 24 s |
| Nettoyage des composants | 5 min | 7 min 20 |
| Taille annoncée des composants | 12,8 Go, puis 6,7 Go | 7,4 Go, puis 2,4 Go |

- Windows 10 : mesure, accord, quarantaine et purge joués dans la vraie application, en anglais
- Un faux module PowerShell rangé dans le dossier de l'utilisateur n'est pas exécuté en admin. Lancé sans précaution, le même piège fonctionne
- Pendant un nettoyage, une deuxième fenêtre est refusée avec un message clair

**Trois défauts trouvés en VM et corrigés :**
- Windows 11 : le cache partagé était vidé, mais le processus admin s'arrêtait avant de le confirmer
- Windows 10 : l'interface WMI ne sait pas vider ce cache, d'où le passage à la commande de Microsoft
- DISM écrit « 0 bytes » avec une espace de plus : la taille devenait « Non disponible ». Ce rapport réel est maintenant dans les tests

**À savoir :** les deux Windows conseillent encore le nettoyage juste après. Un second passage, essayé sous Windows 10, n'a rien rendu.

**Non testé :**
- la désinstallation d'une mise à jour après le nettoyage des composants
- les boutons des téléchargements partagés et des composants dans la vraie application : lancés par l'outil d'essai, avec le même processus admin

Le nouvel écran a été essayé depuis sous Windows 11 : [essai de l'application installée](#application-installée-essayée-en-vm-24-décembre-2026).

**Pour refaire l'essai en VM :** `AxoLot.Harness place` mesure ; `place composants`, `place distribution` et `place temp` agissent.

## Lot 26 : paquets de développement (demandé le 23 décembre 2026)

Statut : validé le 23 décembre 2026, publié dans la 1.12.0. Constats dans l'[audit 1.11.1](AUDIT-1.11.1.md).

**Contenu :** deux lignes de plus dans « Nettoyage > À vérifier ». Rien n'est coché d'avance, et « Libérer maintenant » ne les concerne pas.

| Ligne | Ce qui est proposé | Jamais touché |
|---|---|---|
| Paquets NuGet installés | `.nuget\packages`, une case par version de paquet | Paquets incomplets, outils `.tools`, réglages |
| Paquets Rust (Cargo) | `registry\cache`, `registry\src`, `git\db`, `git\checkouts`, une case chacun | Programmes installés (`bin`), identifiants, réglages, index |

Total : 23 règles sous Windows.

**Choix :**
- **Un paquet part en entier ou pas du tout.** NuGet juge un paquet complet d'après un seul fichier, `.nupkg.metadata`. Si une partie des autres fichiers manque, il ne la remplace pas et la compilation échoue : c'est vérifié. Le moteur gagne donc une action, la quarantaine d'un dossier en un seul renommage.
- Un paquet utilisé par un programme est refusé et reste entier. Visual Studio, MSBuild et Cargo doivent être fermés.
- La remise en place est refusée si le paquet a été téléchargé à nouveau. Une purge interrompue peut seulement être terminée.
- La date affichée est celle du téléchargement. NuGet ne note pas le dernier usage par défaut : AxoLot ne prétend pas savoir quels paquets ne servent plus.
- `%USERPROFILE%` n'est pas admis dans une règle. Seuls `.nuget` et `.cargo` le sont, pour qu'aucune règle ne puisse viser les documents.

**Changé dans les textes :** Nettoyage et Quarantaine comptent maintenant des « éléments » et non des « fichiers », puisqu'une case peut être un dossier. La phrase sous « À vérifier » ne parle plus seulement de fichiers anciens.

**Résultats :**
- 281 tests sous Windows, 46 tests d'écrans, 29 sous Ubuntu 24.04, Fedora 44 et Debian 13 (WSL)
- Sur ce PC, en lecture seule : 96 paquets NuGet, 2,3 Go, trouvés en 0,1 s. Rien n'y a été supprimé

**Essais réels, sur des projets factices et de faux profils, avec les vraies règles et le vrai moteur :**

| Essai | NuGet (.NET 10) | Cargo 1.100.1 |
|---|---|---|
| Compiler sans les paquets, hors ligne | Échoue | Échoue |
| Compiler après nettoyage, avec Internet | Réussi | Réussi |
| Remettre en place, puis compiler hors ligne | Réussi | Réussi |
| Purger, puis compiler avec Internet | Réussi | Réussi |

- Une bibliothèque chargée par un autre programme : son paquet est resté entier, les deux autres sont partis
- Cargo a été essayé avec les outils officiels de Rust, décompressés dans un dossier d'essai. Rien n'a été installé sur le PC

**Limites :**
- Un dossier déplacé par `NUGET_PACKAGES`, un `nuget.config` ou `CARGO_HOME` n'est pas cherché
- Windows seulement : sous Linux et macOS, ces dossiers ne sont pas proposés

**Non testé :**
- Visual Studio ouvert, et les paquets d'une source privée
- un vrai dossier `.cargo`, installé et utilisé au quotidien
- le parcours dans l'application installée : il est joué par les tests d'écrans

**Pour refaire l'essai :** `AxoLot.Harness paquets nuget-packages <faux profil>` liste ; `retirer`, `remettre` et `purger` agissent.

## Lot 29 : agir depuis Espace disque et Doublons (demandé le 23 décembre 2026)

Statut : validé le 23 décembre 2026, publié dans la 1.12.0. Corrige G3 et G4 de l'[audit 1.11.1](AUDIT-1.11.1.md).

**Contenu :**
- **Espace disque** : une liste « Tes plus gros fichiers », avec une case par fichier et un bouton « Mettre en quarantaine ». Elle s'affiche dans l'onglet des plus gros fichiers et dans chaque dossier ouvert. Les autres gros fichiers sont montrés sans case.
- **Doublons** : un bouton « Garder la plus ancienne » par groupe. Il coche toutes les autres copies, puis devient « Tout décocher ».
- **Date** de chaque fichier dans les deux écrans : la plus récente entre son arrivée à cet endroit et sa dernière modification.
- **OneDrive** : la demande de confirmation prévient qu'un fichier retiré peut aussi disparaître en ligne et sur les autres appareils.

**Choix :**
- Une liste à part pour les fichiers personnels. Sur ce PC, seulement 6 des 100 plus gros fichiers du disque sont personnels : des cases sur la liste existante n'auraient presque rien proposé. La nouvelle en montre 100, soit 16,2 Go.
- Sont personnels : Documents, Bureau, Images, Musique, Vidéos, Téléchargements et OneDrive. Les fichiers cachés, système ou restés en ligne ne sont pas proposés, ni ceux des dossiers d'outils comme `.git` ou `node_modules`.
- Le moteur contrôle lui-même le dossier : un fichier d'ailleurs est refusé, même si un écran le demandait par erreur.
- Un dossier personnel déplacé à la racine du disque de Windows, ou au niveau du profil, contiendrait Windows ou les réglages des programmes. Il n'est plus retenu, ici comme dans Doublons et Dossiers vides.
- Le bouton d'aide existe par groupe seulement, pas pour toute la liste : chaque groupe reste regardé avant d'être coché.

**Changé dans les textes :** Espace disque ne dit plus « Lecture seule ». Dans Doublons, la confirmation nomme les fichiers et son bouton dit « Mettre en quarantaine ».

**Résultats :**
- 290 tests sous Windows, 48 tests d'écrans, 29 sous Ubuntu 24.04, Fedora 44 et Debian 13 (WSL)
- Un fichier hors des dossiers personnels est refusé, comme un chemin qui en sort par « .. »
- Les deux parcours joués à la souris sur un dossier jetable : refus, accord, fichier utilisé laissé en place, remise en place
- Analyse du disque de ce PC, en lecture seule : 908 659 fichiers en 29 s. Aucun fichier personnel n'a été déplacé

**Non testé :**
- un vrai dossier OneDrive. La page de Microsoft parle d'un fichier supprimé du dossier, pas d'un fichier déplacé ailleurs : d'où le « peut »
- des dossiers personnels placés sur un autre lecteur. La quarantaine refuse alors, avec sa raison, comme dans Doublons
- Doublons dans l'application installée. Espace disque y a été essayé depuis : [essai de l'application installée](#application-installée-essayée-en-vm-24-décembre-2026)

## Application installée, essayée en VM (24 décembre 2026)

Statut : essais terminés. Les lots 25 à 29 et le blocage des jonctions, dans une version d'essai 1.11.9 jamais publiée. Repris par la 1.12.0.

**Résultats :**

| Essai | Windows 10 22H2, en anglais | Windows 11 26H2, en français |
|---|---|---|
| Installation de la 1.11.1 publiée | Réussie | Réussie |
| Mise à jour avec AxoLot ouvert : fermé, remplacé, rouvert sans droits admin | Réussie | Réussie |
| Blocage des jonctions dans le processus admin des trois programmes | Actif | Actif |
| Écrans ouverts dans AxoLot, AxoCare et AxoPulse, sans défaut | 34 et l'accueil, 26, 4 | 35, 26, 4 |
| Espace disque : fichier factice de 300 Mo en quarantaine, puis remis | Réussi | Réussi |
| Place de Windows : 20 fichiers factices en quarantaine admin, puis remis | Réussi, dates gardées | Réussi, dates gardées |
| Mesure de Place de Windows | 23 s | 174 s |
| Désinstallation | Programme et raccourcis retirés, données gardées | Programme et raccourcis retirés, données gardées |

Une jonction créée sans droits n'est suivie ni par le processus admin, ni par les outils qu'il lance. DISM et SFC fonctionnent toujours.

**Défaut trouvé et corrigé :** la fenêtre s'ouvrait toujours en 1240 × 820. Sur un écran 1024 × 768, le bas passait sous la barre des tâches et rognait les boutons de Quarantaine. Elle s'ouvre maintenant à la taille de l'écran s'il est plus petit.

- Avant : le bas de la fenêtre dépassait de 26 points sous la barre des tâches
- Après, dans la même VM Windows 11 en 1024 × 768 : la fenêtre entière tient au-dessus, avec la barre de boutons de Nettoyage
- 295 tests et 48 tests d'écrans. La taille est calculée pour quatre écrans, dont 1366 × 768 et un Full HD agrandi à 200 %

**Non testé :**
- l'assistant d'installation à la main (les essais étaient silencieux) et l'avertissement de Windows sur un installateur téléchargé
- la mise à jour proposée par l'application, essayée depuis avec la [1.12.0](#version-windows-1120)
- le retrait des anciens composants depuis la version installée : seule leur mesure a été faite
- la nouvelle taille de la fenêtre sous Linux et macOS, sur un vrai écran agrandi à 125 % ou plus, et avec plusieurs écrans

**Pour refaire l'essai des jonctions en VM :** sans droits admin, créer une jonction vers un dossier factice qui contient `a.txt`, puis lancer `AxoLot.Harness jonction <jonction>`. Code 0 : elle n'est plus suivie.

## Version Windows 1.12.0

Statut : [publiée](https://github.com/GuloLab/AxoLot/releases/tag/windows-1.12.0) le 24 décembre 2026. Apporte les lots 25 à 29, le blocage des jonctions et la fenêtre adaptée aux petits écrans.

**Résultats en VM Windows 10 22H2 (en anglais) et Windows 11 26H2 (en français), identiques :**
- Mise à jour de la 1.11.1 publiée vers la 1.12.0 avec AxoLot ouvert : fermé, remplacé, rouvert sans droits admin
- 35 écrans dans AxoLot, 26 dans AxoCare, 4 dans AxoPulse, sans défaut. Blocage des jonctions actif dans le processus admin des trois
- Quarantaine et remise en place : un fichier personnel factice de 300 Mo, puis 20 fichiers factices de `Windows\Temp` avec droits admin, revenus avec leurs dates
- Installation neuve, puis désinstallation : programme et raccourcis retirés, données gardées
- Version portable : les trois programmes s'ouvrent, et leur fenêtre tient sur un écran 1024 × 768

**Mise à jour par le bouton, après publication :** dans les deux VM, une 1.11.1 installée a trouvé la 1.12.0, l'a téléchargée depuis GitHub, l'a installée et s'est rouverte sans droits admin. Essayé depuis AxoLot, et pour la première fois depuis AxoCare : 8 à 32 s. L'historique indique « Effectuée » et le fichier téléchargé est effacé.

295 tests sous Windows et 48 tests d'écrans. .NET 10.0.16 est à jour, et aucun paquet vulnérable n'est signalé.

**Non testé :**
- l'assistant d'installation à la main (les essais étaient silencieux) et l'avertissement de Windows sur un installateur téléchargé
- un vrai PC : ces essais ont eu lieu en machines virtuelles
- le refus de l'autorisation de Windows et la coupure de la connexion pendant le téléchargement

**Ordre suivi pour publier, à reprendre la prochaine fois :**
1. Pousser l'étiquette seule, sans `main`
2. Créer la version en brouillon, comparer les empreintes affichées par GitHub à celles de `SHA256SUMS.txt`, puis publier
3. Pousser `main` : les liens de téléchargement du README ne marchent qu'une fois la version publiée
4. Essayer « Chercher une nouvelle version » depuis la version précédente installée

## Lot 30 : audit en lecture seule (demandé le 27 décembre 2026)

Statut : validé le 27 décembre 2026, publié dans la 1.13.0. Couvre PULSE-12. Windows seulement : l'écran n'apparaît pas sous Linux ni macOS.

**Contenu :** un écran « Audit » dans Monitoring, qui ne modifie rien.
- **Réglages d'alimentation** en cours, sur secteur et sur batterie : plan, mode, préférence énergétique, vitesses minimale et maximale, turbo, économies en arrière-plan. Vérifiés dès l'ouverture, relus à chaque relevé.
- **Mesure au repos** : 20 s d'attente, puis 100 s de mesure. Charge, programmes les plus actifs, températures, mémoire, ventilateurs. Changer d'écran ne l'arrête pas.
- **Dernière session enregistrée** : limites de température atteintes, carte graphique freinée par la chaleur.
- Chaque constat montre sa valeur, son origine et une explication, avec un niveau de confiance et une source quand un réglage est en cause. Aucune note globale.

**Choix :**
- Un mode d'alimentation ne remplace que les réglages qu'il fixe lui-même. Pour les autres, Windows répond par une valeur d'usine : c'est celle du plan qui est montrée.
- La chaleur n'est jugée que si le processeur était vraiment au repos, sous 10 % de charge. Sinon, le constat est « non concluant ».
- Une zone de la carte mère n'est jamais prise pour la température du processeur.
- Une veille, un arrêt des relevés ou un changement de source d'énergie annule la mesure.
- Les seuils (50 %, 10 %, 65 °C) sont des choix d'AxoLot, faute de source. Ils sont écrits au bas de l'écran.

**Trouvé pendant l'essai réel :** sur secteur, les relevés d'AxoLot réveillent la carte NVIDIA d'un portable. Sur ce PC, elle dort 30 fois sur 30 sans AxoLot, et elle est éveillée 27 fois sur 60 pendant les relevés, avec environ 30 W lus à 0 % de charge. L'audit classait donc cette puissance en « non concluant ». Corrigé au lot 31.

**Résultats :**
- 308 tests sous Windows et 50 tests d'écrans
- État du 17 décembre reproduit en essai : vitesse minimale à 100 %, préférence à 0 %, mode « Meilleures performances » et économies désactivées sont trouvés. État du 27 : seul le mode sur batterie reste signalé
- Valeurs du plan identiques à celles de `powercfg` sur ce PC
- Deux audits réels de deux minutes sur ce PC, relevés limités : 3,9 % puis 7,3 % de charge, 0,1 % du processeur utilisé par la mesure

**Non testé :**
- la mesure au repos avec les relevés complets, donc une vraie température de processeur
- un PC fixe, un processeur AMD, une carte AMD, Windows 10
- un PC dont les ventilateurs sont lisibles, une vraie coupure de secteur ou une mise en veille pendant la mesure
- la charge d'AxoPulse réduit, avec sa fenêtre

## Lot 31 : réglages d'alimentation (demandé le 27 décembre 2026)

Statut : validé le 27 décembre 2026, publié dans la 1.13.0. Couvre PULSE-13, sauf les économies en arrière-plan, qui demandent les droits admin (lot 32). Windows seulement.

**Contenu :**
- **Écran « Alimentation »**, dans Monitoring. Un objectif pour le secteur, un autre pour la batterie : Silence, Équilibre, Performance soutenue, Autonomie ou Sur mesure.
- **Proposition** : valeur actuelle, valeur proposée, effet et contrepartie. Chaque ligne se décoche. Seul ce qui change vraiment quelque chose est proposé, sinon AxoLot dit de chercher ailleurs.
- **Application** par le moteur de sécurité, sans droits admin : aperçu, accord, valeurs gardées au journal, vérification, annulation. Une valeur modifiée depuis l'affichage est refusée.
- **Retour aux réglages d'origine**, depuis le même écran, même si un autre programme a changé une valeur entre-temps.
- **Dérive** : une valeur changée depuis est signalée, jamais remise seule.
- **Avant et après** : chaleur, consommation et ventilateurs, au repos et pendant les sessions. Trois verdicts : mieux, moins bien, non concluant.
- **Carte NVIDIA** : AxoLot demande d'abord à Windows si la carte dort, et ne la lit pas dans ce cas. L'audit signale maintenant une carte restée éveillée sans raison.

**Choix :**
- Aucune valeur inventée. Les modes et les valeurs d'origine viennent de Windows, pour ce PC. Silence coupe aussi le turbo.
- Sous Windows 11, le mode passe par la fonction documentée par Microsoft. Elle n'existe pas sous Windows 10 : AxoLot y ouvre les Paramètres et ne règle que le plan.
- Un réglage que le mode choisi remplace n'est pas proposé : il serait sans effet. Un plan qui ne suit pas les modes, comme celui d'AtlasOS, reçoit les valeurs que Windows donne à ce mode.
- Les quatre variantes du turbo se valent sur un processeur récent, d'après Microsoft. AxoLot le coupe ou le rend, sans passer de l'une à l'autre.
- En « Sur mesure », la vitesse maximale ne descend pas sous 30 % : plus bas, le PC deviendrait pénible à utiliser, y compris pour revenir en arrière. Choix d'AxoLot.
- Comparaison : même source d'énergie, charge à 5 points près, écart d'au moins 3 °C ou 10 %. Choix d'AxoLot, écrits au bas de l'écran. La vitesse du PC n'est pas mesurée, et l'écran le dit.

**Résultats :**
- 337 tests sous Windows et 54 tests d'écrans
- VM Windows 11 et Windows 10, sans droits admin : chaque réglage est appliqué, comparé à `powercfg` ou au registre, puis annulé, sur secteur et sur batterie. Aucun écart, et `powercfg` donne le même résultat avant et après. Le mode simulation n'écrit rien. Les valeurs hors bornes ou hors liste sont refusées
- Dérive jouée en VM : 35 posé par AxoLot, 34 mis par `powercfg`. Elle est vue, l'annulation simple refuse, et le retour rend la valeur d'origine
- AxoPulse réel piloté à l'écran dans la VM Windows 11 : objectif Silence, accord, application, retour à l'origine. Fenêtre réduite, relevés limités : 0,01 % du processeur sur 60 s
- Carte NVIDIA de ce PC : endormie 60 fois sur 60 pendant les relevés, contre 33 sur 60 avant. Les relevés reprennent en 2 à 4 s quand un programme l'utilise, et cessent quand elle se rendort
- Deux mesures au repos à la suite sur ce PC, sans rien changer : « non concluant », comme attendu
- Trouvé par les tests et corrigé : la fin d'une mesure au repos fermait l'application

**Non testé :**
- l'effet réel d'un objectif sur la chaleur, le bruit et la consommation d'un vrai PC : aucun réglage de ce PC n'a été modifié
- la comparaison avant et après avec les relevés complets, donc avec une vraie température
- un processeur AMD, une carte AMD, un PC fixe
- un plan d'alimentation supprimé, ou qui ne suit pas les modes, ailleurs qu'en test
- l'écran Alimentation dans la fenêtre réelle sous Windows 10 : seuls ses réglages y ont été essayés, et l'affichage en test

## Lot 32 : réglages demandant les droits admin (demandé le 27 décembre 2026)

Statut : validé le 27 décembre 2026, publié dans la 1.13.0. Termine PULSE-13. La puissance de la carte NVIDIA (PULSE-14) n'est pas construite : aucun matériel disponible ne permet de l'essayer. Windows seulement.

**Contenu :**
- **Carte « Tout le PC »** dans l'écran Alimentation : ralentir, ou non, les programmes en arrière-plan. Ce réglage vaut pour tous les comptes et toutes les sources d'énergie.
- **Objectifs** : Silence, Équilibre et Autonomie proposent de rétablir ce ralentissement s'il est coupé. Performance soutenue n'y touche pas : d'après Microsoft, son mode ne ralentit déjà rien.
- **Un seul accord** pour tous les changements. La partie admin passe en premier : si elle est refusée, rien d'autre ne change.
- **Moteur admin limité** : le processus admin d'AxoPulse n'accepte que ce réglage. Les autres actions d'AxoCare, la lecture des rapports de plantage et l'analyse du disque y sont refusées, même si l'interface les demande.

**Choix :**
- Le programme lancé fixe la limite, pas l'interface. L'option qui réduisait le processus admin d'AxoPulse à la lecture des capteurs est supprimée, y compris dans le lanceur.
- Rendre la valeur d'origine, c'est aussi retirer la valeur et la clé quand elles n'existaient pas.
- Une valeur que Microsoft ne décrit pas est affichée « Non disponible » et n'est pas modifiée.
- Microsoft ne dit pas s'il faut redémarrer. L'écran le dit et conseille de le faire.

**Puissance de la carte NVIDIA, non construite :**
- Le pilote de ce PC (597.34, RTX 3500 Ada pour portable) répond « non pris en charge », à la lecture du réglage comme à celle de son activation. Les VM n'ont pas de carte NVIDIA.
- Un réglage n'entre dans AxoLot qu'avec un retour testé. Ici, ni l'écriture ni le retour ne peuvent l'être.
- À reprendre avec un PC dont la carte l'accepte, le plus souvent un PC fixe.

**Résultats :**
- 340 tests sous Windows et 55 tests d'écrans, compilation sans avertissement
- VM Windows 11 et Windows 10, interface sans droits admin : aucun écart. L'écriture directe est refusée par Windows ; par le processus admin, le réglage est appliqué puis annulé, et la clé absente au départ l'est de nouveau
- Processus admin d'AxoPulse : valeur hors bornes, autre réglage d'alimentation, service, outil, fichier, registre et rapports de plantage sont refusés. Les relevés des capteurs passent toujours
- AxoPulse réel piloté à l'écran dans les deux VM, ralentissement coupé au départ : objectif Équilibre, accord, application, retour à la valeur de départ. Sous Windows 11, l'objectif Silence change en une fois le mode, le turbo et ce réglage, puis les trois reviennent
- Mode simulation dans les deux VM : rien n'est écrit
- Fenêtre réduite, relevés limités : de 0,01 à 0,33 % du processeur sur 60 s, selon l'essai
- Trouvé pendant ces essais et corrigé : une source d'énergie sans rien à changer annonçait « la cause est ailleurs », alors qu'un changement était proposé pour tout le PC

**Non testé :**
- l'effet du réglage sur la chaleur et la consommation, et le besoin ou non de redémarrer
- les relevés complets avec un vrai capteur de température, dans AxoPulse et son nouveau processus admin : les VM n'en ont pas
- un PC dont une stratégie d'entreprise impose ce réglage
- une carte NVIDIA qui accepte une limite de puissance

## Lot 33 : étude de risque des ventilateurs (demandée le 27 décembre 2026)

Statut : terminé. Option A retenue le 27 décembre 2026 : les ventilateurs restent en lecture seule. Couvre PULSE-15. Aucun code, aucun ventilateur touché. Détail : [Commander les ventilateurs](ETUDE-VENTILATEURS.md).

**Constats :**
- Ce PC ne donne accès à aucun ventilateur : ni Windows, ni le pilote NVIDIA, ni LibreHardwareMonitor n'en voient
- Sur une carte mère, le retour au mode automatique peut échouer sans message, d'après le code de la bibliothèque
- Si le processus admin est tué, aucun code de retour ne s'exécute. Si Windows se fige, aucune parade logicielle n'existe

**Options :**
- **A, recommandée** : lecture seule, comme aujourd'hui
- **B** : carte NVIDIA d'un PC fixe seulement, avec un second processus de surveillance, une exception écrite à la règle 5 et un PC fixe pour les essais
- **C, déconseillée** : ventilateurs de la carte mère

**Non testé :** rien n'a été essayé sur un vrai ventilateur. Le comportement de NVIDIA quand le programme qui commande disparaît n'est pas documenté.

Hors périmètre : overclocking, baisse de tension, limites PL1 et PL2, écriture directe dans le contrôleur du PC ou le processeur, interfaces de fabricant non documentées, arrêt d'un service thermique.

## Version Windows 1.13.0

Statut : [publiée](https://github.com/GuloLab/AxoLot/releases/tag/windows-1.13.0) le 27 décembre 2026. Apporte les lots 30 à 32. Le lot 33 n'ajoute aucun code.

**Résultats en VM Windows 10 22H2 (en anglais) et Windows 11 26H2 (en français), identiques sauf mention :**
- Mise à jour de la 1.12.0 publiée vers la 1.13.0 avec AxoLot ouvert : fermé, remplacé, rouvert sans droits admin
- 37 écrans dans AxoLot, 26 dans AxoCare, 6 dans AxoPulse, sans défaut. Blocage des jonctions actif dans le processus admin des trois
- Réglages d'alimentation depuis AxoLot installé : objectif Silence appliqué, puis valeurs d'origine revenues à l'identique. Windows 11 : mode, turbo et ralentissement en arrière-plan. Windows 10 : turbo et ralentissement, le mode n'y étant pas modifiable
- Quarantaine et remise en place : un fichier personnel factice de 300 Mo, puis `Windows\Temp` avec droits admin. Les 20 fichiers factices sont revenus avec leurs dates, et la quarantaine est vide ensuite
- Installation neuve, puis désinstallation : programme et raccourcis retirés, données gardées
- Version portable : les trois programmes s'ouvrent, et leur fenêtre tient sur un écran 1024 × 768

**Mise à jour par le bouton, après publication :** dans les deux VM, une 1.12.0 installée a trouvé la 1.13.0, l'a téléchargée depuis GitHub, l'a installée et s'est rouverte sans droits admin, en 8 à 16 secondes. Essayé depuis AxoLot et depuis AxoCare. L'installateur téléchargé est supprimé ensuite.

340 tests sous Windows et 55 tests d'écrans. Aucun paquet vulnérable n'est signalé.

**Non testé :**
- la recherche d'une nouvelle version depuis AxoPulse, qui ne l'installe pas lui-même
- l'assistant d'installation à la main (les essais étaient silencieux) et l'avertissement de Windows sur un installateur téléchargé
- un vrai PC : ces essais ont eu lieu en machines virtuelles
- le retour à la 1.12.0. D'après son code, elle lit l'historique mais ne sait pas annuler un réglage d'alimentation : les notes de version conseillent de le faire avant

**Publication :** faite dans l'ordre de la [1.12.0](#version-windows-1120). L'installateur se construit dans la VM Windows 11, la seule à avoir Inno Setup.

## Version Windows 1.13.1

Statut : [publiée](https://github.com/GuloLab/AxoLot/releases/tag/windows-1.13.1) le 30 décembre 2026. Une seule correction : l'analyse du nettoyage continue quand un programme efface un dossier pendant qu'elle tourne. Elle s'arrêtait sur une erreur, comme la recherche des vieux téléchargements et des restes de programmes. La quarantaine, elle, signale toujours un dossier absent.

341 tests sous Windows et 55 tests d'écrans.

**Non testé :**
- la mise à jour depuis la 1.13.0, l'installation et la version portable en machine virtuelle
- la mise à jour par le bouton, après publication
- la même correction sous Linux et macOS : le code est commun, mais elle n'est dans aucune bêta ni alpha publiée

**Publication :** faite dans l'ordre de la [1.12.0](#version-windows-1120). L'installateur a été construit avec Inno Setup 7.1.1 en version portable, hors de la VM habituelle.

## Lot 34 : un seul dossier pour les trois programmes (demandé le 1er janvier 2027)

Statut : réalisé, validé le 1er janvier 2027, livré dans la [1.14.0](#version-windows-1140). Vient de l'[audit sur Rust](AUDIT-RUST.md), qui conclut de rester en .NET.

**Contenu :**
- AxoLot, AxoCare et AxoPulse partagent une seule copie de .NET, comme sous Linux. Chacun garde son exe, son raccourci et son fonctionnement propre
- Code compilé d'avance (ReadyToRun)
- Installateur : sous-dossier des textes anglais, dictionnaire de compression ramené de 128 à 64 Mo, devenu inutile avec une seule copie de .NET
- La mise à jour intégrée n'a pas eu besoin de changer

**Mesures :**

| | 1.13.1 | Lot 34 |
|---|---|---|
| Place installée | 296 Mo, 9 fichiers | 141 Mo, 256 fichiers |
| Version portable (zip) | 127 Mo | 62 Mo |
| Installateur | 37,1 Mo | 45,6 Mo |
| Ouverture d'AxoPulse sur ce PC, déjà en cache | 0,92 s | 0,48 s |
| Ouverture d'AxoPulse, premier programme après un redémarrage (VM) | 1,91 s | 1,83 s |
| Ouverture d'AxoLot juste après, .NET déjà lu (VM) | 1,25 s | 0,68 s |
| Mémoire d'AxoPulse, partage compris | 184 Mo | 185 Mo |

Sur ce PC : médiane de 10 essais, sans demande UAC. En VM Windows 11 : médiane de 3 redémarrages, autorisation de Windows comprise. Tout premier lancement après décompression, un seul essai : 6,2 s contre 5,3 pour AxoPulse, puis 2,2 s contre 4,2 pour AxoLot.

**Contrepartie :** en version portable, un programme malveillant peut remplacer une bibliothèque du dossier. Il pouvait déjà remplacer l'exe. La version installée reste protégée : seuls Windows et les administrateurs peuvent y écrire.

**Essais :** 341 tests sous Windows et 55 tests d'écrans. Puis, en VM Windows 11 (français) et Windows 10 (anglais), avec une version d'essai numérotée 1.13.9 :
- mise à jour depuis la 1.13.1 publiée, AxoLot ouvert : fermé, remplacé, rouvert sans droits admin. Les 256 fichiers attendus, aucun ancien fichier laissé
- tous les écrans ouverts sans défaut : 37 pour AxoLot, 26 pour AxoCare, 6 pour AxoPulse
- mise en quarantaine dans `Windows\Temp` avec les droits admin, puis remise en place. Le processus admin refuse toujours de suivre les jonctions
- bouton de mise à jour : une fausse 1.12.9 au nouveau format a installé la 1.13.1 depuis GitHub
- désinstallation : dossier retiré, données gardées
- version portable : les trois programmes s'ouvrent, la fenêtre tient sur un écran 1024 × 768

**Retour à la 1.13.1 :** possible en la réinstallant par-dessus. Les bibliothèques du nouveau format restent alors dans le dossier, sans effet.

**Non testé :**
- l'installation sur un vrai PC, et l'assistant d'installation à la main
- l'avertissement de Windows sur un fichier téléchargé
- les relevés qui passent par PawnIO, et un PC avec processeur ou carte graphique AMD

## Version Windows 1.14.0

Statut : [publiée](https://github.com/GuloLab/AxoLot/releases/tag/windows-1.14.0) le 1er janvier 2027. Apporte le [lot 34](#lot-34--un-seul-dossier-pour-les-trois-programmes-demandé-le-1er-janvier-2027), sans nouvelle fonction.

**Essais en VM :** ceux du lot 34, refaits avec les fichiers publiés. Mêmes résultats sous Windows 10 et Windows 11.

**Mise à jour par le bouton, après publication :** dans les deux VM, une 1.13.1 installée a trouvé la 1.14.0, l'a téléchargée depuis GitHub, l'a installée et s'est rouverte sans droits admin. 11 secondes depuis AxoLot sous Windows 11, 9 secondes depuis AxoCare sous Windows 10. Aucun ancien fichier ne reste et l'installateur téléchargé est effacé.

341 tests sous Windows et 55 tests d'écrans. Aucun paquet vulnérable n'est signalé.

**Non testé :** la liste du lot 34.

**Publication :** faite dans l'ordre de la [1.12.0](#version-windows-1120). L'installateur a été construit avec Inno Setup 7.1.1 en version portable.

## Lot 35 : programmes natifs (demandé le 1er janvier 2027)

Statut : réalisé, validé le 1er janvier 2027, livré dans la [1.15.0](#version-windows-1150). Lot B de l'[audit sur Rust](AUDIT-RUST.md) : l'essai devait s'arrêter au premier capteur perdu. Aucun ne l'est.

**Contenu :**
- AxoLot, AxoCare et AxoPulse sont compilés en programmes natifs (Native AOT). .NET n'est plus livré à côté d'eux
- Services de Windows (pare-feu, tâches, Windows Update, points de restauration, disques) appelés par une classe unique, `ComObject`, à la place de `dynamic` et de System.Management
- Lecture et écriture du JSON préparées à la compilation. Le processus admin refuse toujours un champ inconnu, absent ou mal typé
- Protection CFG de Windows activée : .NET natif ne l'active pas de lui-même, et la 1.14 l'avait
- `av_libglesv2.dll` n'est plus livrée : AxoLot ne dessine pas avec la carte graphique
- Outil d'essai : `lectures` compare 15 lectures du système d'une version à l'autre, `misesajour` installe une mise à jour de Windows en VM
- Installateur : les anciens fichiers de .NET sont retirés à la mise à jour

**Mesures :**

| | 1.14.0 | Lot 35 |
|---|---|---|
| Ouverture d'AxoPulse sur ce PC, déjà en cache | 0,48 s | 0,09 s |
| Ouverture d'AxoLot sur ce PC, déjà en cache | 0,75 s | 0,16 s |
| Mémoire d'AxoPulse, partage compris | 186 Mo | 140 Mo |
| Place installée | 141 Mo, 256 fichiers | 116 Mo, 8 fichiers |
| Version portable (zip) | 62 Mo | 53 Mo |
| Installateur | 45,6 Mo | 26,4 Mo |

Ouverture : médiane de 10 essais, sans demande UAC, sur un PC chargé par un autre travail. Mémoire : médiane de 3, mesurée avant l'ajout de CFG. Les 15 lectures du système prennent ensemble 10,7 s contre 8,3 : écart dû aux nouveaux appels, non expliqué.

**Essais :**
- 344 tests sous Windows et 55 tests d'écrans. Aucun avertissement de compilation native dans le code d'AxoLot
- relevés complets sur ce PC, avec PawnIO : 233 capteurs sur 233, mêmes noms et mêmes valeurs vides que la version normale. Relevés limités : 181 sur 181
- 15 lectures du système identiques ligne à ligne. Seuls les compteurs d'écriture des SSD avancent
- accueils d'AxoLot, d'AxoCare et d'AxoPulse identiques à la 1.14, hors valeurs en direct
- en VM Windows 11 (français) et Windows 10 (anglais), avec une version d'essai numérotée 1.14.9 :
  - mise à jour depuis la 1.14.0 publiée, AxoLot ouvert : fermé, remplacé, rouvert sans droits admin. Les 8 fichiers attendus, aucun ancien fichier laissé
  - tous les écrans ouverts sans défaut : 37 pour AxoLot, 26 pour AxoCare, 6 pour AxoPulse
  - actions du processus admin : quarantaine puis remise en place, service et tâche changés puis remis, tâche de Windows refusée, point de restauration créé, cache de livraison vidé, réparation du disque prévue au démarrage, analyse planifiée créée puis retirée
  - une vraie mise à jour (définitions de Defender) téléchargée et installée par Windows Update, par le même chemin que les pilotes
  - désinstallation : dossier retiré, données gardées. Version portable : les trois programmes s'ouvrent et la fenêtre tient à l'écran
- Windows 10 ancien : VM neuve en 22H2 d'origine (19045.2006, sans les mises à jour suivantes). Installation, 69 écrans, processus admin, 15 lectures, désinstallation et version portable sans défaut. Un témoin .NET avec CET y refuse de démarrer, le défaut du lot 5 ; un témoin natif avec CET y démarre
- Linux, pour le code commun : 29 tests sur 29 dans Ubuntu 24.04, Debian 13 et Fedora 44. Mise à jour, ouverture des trois programmes et retrait sans défaut

**Defender bloque parfois un installateur tout neuf.** Vu deux fois sous Windows 11, sur un fichier d'essai puis sur celui de la [1.15.0](#version-windows-1150) : `Trojan:Win32/Bearfoos.A!ml`, une détection statistique, donc une fausse alerte. La réponse durable est une [signature](ROADMAP.md).

**Défaut trouvé, déjà présent dans la 1.14 :** annuler la remise à zéro du cache de Windows Update juste après l'avoir faite échoue (« accès refusé »), 3 fois sur 3 avec l'ancien code comme avec le nouveau. Rien n'est perdu : l'annulation passe 20 secondes plus tard. Corrigé depuis : voir [1.15.2](#version-windows-1152).

**À décider :** réactiver CET. Les programmes natifs n'ont plus besoin qu'il soit désactivé pour démarrer sur un Windows 10 ancien. Il faudrait refaire les relevés complets et les essais avec.

**Non testé :**
- l'installation sur un vrai PC, et l'assistant d'installation à la main
- l'avertissement de Windows sur un fichier téléchargé
- un pilote réellement installé par Windows Update, un PC avec processeur ou carte graphique AMD, un PC fixe
- macOS : le code commun compile, mais GitHub n'a fourni aucun Mac en quatre demandes, le 1er janvier 2027. À lancer avant la prochaine version macOS

## Version Windows 1.15.0

Statut : [publiée](https://github.com/GuloLab/AxoLot/releases/tag/windows-1.15.0) le 2 janvier 2027. Apporte le [lot 35](#lot-35--programmes-natifs-demandé-le-1er-janvier-2027), sans nouvelle fonction.

**Essais en VM :** mise à jour depuis la 1.14.0, écrans, processus admin, 15 lectures, désinstallation et version portable refaits avec les fichiers publiés. Mêmes résultats sous Windows 10 et Windows 11.

**Blocage par Defender :** sous Windows 11, l'installateur publié a été refusé 3 fois sur 3 pendant les dix minutes suivant sa première apparition. Le même fichier est ensuite accepté à chaque essai, même en revenant aux définitions qui le bloquaient : c'est le verdict de Microsoft sur ce fichier qui a changé. Windows 10 ne l'a jamais bloqué.

La marche à suivre a été corrigée avec la [1.15.1](#version-windows-1151).

**Mise à jour par le bouton, après publication :** dans les deux VM, une 1.14.0 installée a trouvé la 1.15.0, l'a téléchargée depuis GitHub, l'a installée et s'est rouverte sans droits admin, en 8 secondes. Essayé depuis AxoLot sous Windows 11 et AxoCare sous Windows 10, sans alerte de Defender. L'installateur téléchargé est maintenant effacé à l'ouverture suivante, et non plus à la première : le programme s'ouvre avant que l'installateur ne se ferme.

344 tests sous Windows et 55 tests d'écrans. Aucun paquet vulnérable n'est signalé.

**Non testé :** la liste du lot 35.

**Publication :** faite dans l'ordre de la [1.12.0](#version-windows-1120). L'installateur a été construit avec Inno Setup 7.1.1 en version portable.

## Licence GNU GPL v3 (demandée le 2 janvier 2027)

AxoLot passe de MIT à la GNU GPL v3 seule. Une version modifiée et distribuée doit rester libre, avec son code source. Aucun programme ne change de fonctionnement.
- Le texte complet est dans `LICENSE` et dans `LICENCES.txt`, livré avec les programmes. « À propos » l'indique, en français et en anglais
- Tous les composants livrés sont compatibles : MIT, MPL-2.0, Apache-2.0, BSD, ISC et OFL. PawnIO n'est pas livré
- Les versions déjà publiées, dont la 1.15.0, restent sous MIT : ce droit ne peut pas être retiré. La GPL s'applique à partir de la [1.15.1](#version-windows-1151)

## Version Windows 1.15.1

Statut : [publiée](https://github.com/GuloLab/AxoLot/releases/tag/windows-1.15.1) le 2 janvier 2027. Première version sous GNU GPL v3, sans nouvelle fonction. L'installateur et `AxoLotAdmin.exe` indiquent maintenant leur éditeur ; le second n'avait ni nom ni version.

**Seule version proposée au téléchargement.** Les 15 autres (8 pour Windows, 4 pour Linux, 3 pour macOS) sont retirées de GitHub à la demande du propriétaire. Leurs fichiers sont sauvegardés hors du dépôt, et leurs étiquettes restent : le code de chaque version est toujours consultable.

**Blocage par Defender, cause trouvée :** le premier installateur construit a été refusé pendant au moins une heure trois quarts, sous Windows 10 comme sous Windows 11 (`Bearfoos.A!ml` ou `.B!ml`), à une installation près. Comparaison en cinq minutes, dans les mêmes VM :

| Fichier | Acceptés |
|---|---|
| Installateur refusé | 0 sur 4 |
| Même contenu, seul le numéro change | 8 sur 8 |
| Quatre variantes : sans programme, éditeur indiqué, autre compression, sans `AxoLotAdmin.exe` | 24 sur 24 |

Le verdict porte donc sur l'empreinte exacte d'un fichier, dans le service en ligne de Microsoft. Il ne vient ni du contenu d'AxoLot ni de l'installateur.

Marche à suivre pour la prochaine version :
- essayer les fichiers exacts à publier, dans les deux VM, puis réessayer l'installateur au moins 20 minutes après sa première apparition : le refus peut arriver après coup
- si l'installateur est refusé, comparer une fois avec une copie dont seul le numéro change. Copie acceptée : fausse alerte sur ce fichier, le reconstruire et refaire tous les essais. Copie refusée : chercher la cause, ne pas publier
- signaler la fausse alerte à [Microsoft](https://www.microsoft.com/en-us/wdsi/filesubmission). La réponse durable reste la [signature](ROADMAP.md)

**Essais en VM avec les fichiers publiés :** mise à jour depuis la 1.14.0 (Windows 10) et la 1.15.0 (Windows 11), 69 écrans, processus admin, mise en quarantaine puis remise en place, désinstallation et version portable, sans défaut. Installateur accepté par Defender 8 fois sur 8. Après publication, mise à jour par le bouton en 7 et 8 secondes.

344 tests sous Windows et 55 tests d'écrans. Aucun paquet vulnérable n'est signalé.

**Non testé :** un vrai PC.

## Retrait de macOS (demandé le 2 janvier 2027)

- [x] Code retiré : `AxoLot.Mac`, `AxoLot.Home.Mac`, les trois programmes `AppsMac`, leurs tests, les règles de nettoyage, le guide, la construction et le workflow
- [x] Code commun simplifié : plus aucun cas particulier pour macOS, 53 textes retirés dans chaque langue
- [x] Les lots 16 à 18 restent dans ce plan, comme historique. Le dernier code publié est à l'étiquette [`macos-3.0.0-alpha.7`](https://github.com/GuloLab/AxoLot/tree/macos-3.0.0-alpha.7)
- [x] Essais Linux relancés : 29 tests, ouverture des trois programmes, archive et retrait sans défaut dans Ubuntu 24.04, Debian 13 et Fedora 44

**Limite des essais Linux :** aucune version Linux n'était publiée ce jour-là avant la bêta 8, donc la mise à jour a été essayée depuis la même version. Le passage réel d'une version à la suivante est vérifié plus bas, avec la bêta 8.

**Tests :** 341 sous Windows (3 de moins, propres à macOS) et 55 tests d'écrans.

## Linux 2.0.0-beta.8 (demandé le 2 janvier 2027)

Statut : publiée le 2 janvier 2027 comme version d'essai. Remet une version Linux au téléchargement, après le retrait des bêtas 4 à 7. Première version Linux sous GNU GPL v3. Apporte à Linux la partie commune des lots 25 et 29, et la correction de l'analyse du nettoyage.

- **Contrôle des paquets** : 29 tests réussis sur 29, installation, trois programmes ouverts, archive et retrait, dans Ubuntu 24.04, Debian 13 et Fedora 44. Fichiers publiés identiques à ceux qui ont été contrôlés.
- **Mise à jour réelle** : la bêta 7 installée trouve la bêta 8 sur GitHub et l'installe avec le bouton, dans les trois distributions. Durée : 3 à 4 s. AxoLot se rouvre en bêta 8.

**Non testé :** un vrai PC Linux, un vrai bureau GNOME ou KDE, Linux Mint, les lecteurs d'écran.

## Version Windows 1.15.2

Statut : [publiée](https://github.com/GuloLab/AxoLot/releases/tag/windows-1.15.2) le 2 janvier 2027. Une seule correction : annuler la remise à zéro du cache de Windows Update juste après l'avoir faite.

- **Cause** : la remise à zéro relance le service Windows Update. L'annulation immédiate lui demande de s'arrêter pendant qu'il démarre encore. Windows refuse sans erreur, AxoLot ne redemandait pas, et le service gardait ses fichiers ouverts.
- **Correction** : l'arrêt est redemandé toutes les demi-secondes, jusqu'à 30 s, dans [ToolHandler.cs](../src/AxoLot.Windows/ToolHandler.cs).
- **Essai en VM Windows 10 et 11**, service en marche au départ : ancien code refusé après 50 s, nouveau code 5 annulations sur 5 dans chaque VM, en 5 à 7 s. Le cache d'origine revient, rien ne reste à côté, les services repartent et Windows Update répond.

**Blocage par Defender :** un premier installateur, accepté 9 fois sur 9, a été refusé sous Windows 11 treize minutes après sa première apparition (`Bearfoos.B!ml`). Comparaison sous Windows 11 : vrai fichier 0 sur 2, même contenu avec un autre numéro 2 sur 2. Fausse alerte sur ce fichier, donc reconstruit, comme prévu par la [1.15.1](#version-windows-1151). Le fichier publié a été accepté 8 fois sur 8 dans chaque VM, dont 3 fois 22 minutes après sa première apparition.

**Essais en VM avec les fichiers publiés :** mise à jour depuis la 1.14.0 (Windows 10) et la 1.15.1 (Windows 11), 69 écrans, processus admin, remise à zéro du cache puis annulation immédiate par les boutons (2 fois par VM, 5 à 6 s), désinstallation et version portable, sans défaut. Après publication, mise à jour depuis la 1.15.1 par le bouton en 6 et 7 secondes.

341 tests sous Windows et 55 tests d'écrans. Aucun paquet vulnérable n'est signalé.

**Pour refaire l'essai en VM :** `Start-Service wuauserv`, puis `AxoLot.Harness action ResetUpdateCache "Windows Update" - annuler`. Code 0 : l'annulation est passée.

**Non testé :** un vrai PC.

## Définition de « terminé »

1. Le code compile sans avertissement.
2. Les tests passent.
3. Toute modification passe par le moteur de sécurité.
4. Les sources des règles et réglages sont documentées.
5. Les limites et les essais non réalisés sont écrits.

## Ce dont j'ai besoin de ta part

| Quand | Besoin |
|---|---|
| Lot 0 | Accord pour installer le SDK .NET 10 |
| Lot 2 | Accord pour PawnIO, puis comparaison des capteurs |
| Lot 3 | Une VM Windows 11, ou l'accord pour en créer une |
| Lot 5 | Une VM Windows 10 |
| Lot 7 | Essais sur un deuxième PC, idéalement portable |
| Lot 11 | Accord pour les Build Tools Microsoft (donné) |
