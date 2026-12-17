# Plan de réalisation : AxoKit

Version 1.0 · 17 décembre 2026 · Statut : à valider

Chaque lot se termine par une démonstration et ta validation. Le lot suivant ne commence pas avant.

## Dépendances

```text
Lot 0 Préparation
  > Lot 1 Socle de sécurité
      > Lot 2 AxoPulse
      > Lot 3 AxoCare essentiel
          > Lot 4 Lanceur (nécessite 2 et 3)
              > Lot 5 AxoCare avancé
                  > Lot 6 Fonctions signature
                      > Lot 7 Finition et sortie 1.0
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

Les projets `AxoKit.Core` et `AxoKit.Windows` sont créés au lot 1, avec leur premier code.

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
- [x] Vue simple et vue expert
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
- [ ] Processeur comparé à HWMonitor au même instant : température, puissance, tension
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
| Réglage changé dans AxoPulse, puis dans AxoKit | Suivi par l'autre fenêtre, aucun réglage perdu |
| Nettoyage dans AxoCare, annulation dans AxoKit | 8 155 fichiers factices identiques, deux fois de suite |
| Fermeture de la fenêtre qui enregistre les mesures | L'autre prend le relais en 31 s |
| Installation | `Program Files`, trois raccourcis, dossier non modifiable sans droits admin |
| Mise à jour avec AxoCare et AxoPulse ouverts | Fenêtres fermées, une seule entrée dans Windows |
| Désinstallation | Programme et raccourcis retirés, journal et quarantaine conservés |
| Version portable | S'ouvre sans installation ni .NET |

**Mesures du lanceur sur le PC réel :** fenêtre en 1 s environ, 186 à 198 Mo de RAM, 0,11 % du processeur avec l'accueil affiché.

**Reste à vérifier :**
- [ ] Installation avec une vraie demande UAC, et mise à jour pendant les relevés complets
- [ ] Windows 10, y compris le constat de fin de support
- [ ] Dates de fin de support à relire à chaque version d'AxoKit : elles sont inscrites dans le code

## Lot 5 : AxoCare avancé (CARE-4 à CARE-11, SEC-7)
- [ ] État de sécurité, en lecture seule
- [ ] Réparation Windows et réseau
- [ ] Mises à jour winget
- [ ] Désinstallation et résidus
- [ ] Pilotes, services et tâches
- [ ] Confidentialité
- [ ] Analyses planifiées et mode simulation

**Validé quand :** chaque action est testée en VM et sa réversibilité affichée correspond à la réalité.

## Lot 6 : Fonctions signature (SIG-2 à SIG-6)
- [ ] Collecte des événements et chronologie
- [ ] Boîte noire
- [ ] Traducteur de pannes
- [ ] Avant/après
- [ ] Carnet de santé

**Validé quand :** un crash simulé en VM est retrouvé, daté et expliqué avec ses preuves.

## Lot 7 : Sortie 1.0
- [ ] Revue de sécurité du processus élevé
- [ ] Traduction de l'interface en anglais
- [ ] Accessibilité et relecture des textes
- [ ] Essais sur un fixe, un portable et des VM Windows 10 et 11
- [ ] Guide utilisateur et mentions de licences
- [ ] Construction finale, empreintes SHA-256

**Validé quand :** tous les critères de sortie du PRD sont remplis.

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
