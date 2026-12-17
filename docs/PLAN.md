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
- [ ] Confirmer le lancement sur une machine sans .NET installé (VM du lot 3)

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
- [ ] Modification réelle d'un service, en VM. Seuls la lecture et les refus sont testés
- [ ] Coupure de courant réelle, en VM. Seul l'arrêt brutal du processus est testé
- [ ] Quarantaine sur les autres lecteurs, au lot 3. Ils sont refusés pour l'instant
- [ ] Retirer le bouton d'essai, au lot 3

## Lot 2 : AxoPulse (PULSE-1 à PULSE-9)
- [ ] Mode limité
- [ ] Détection de PawnIO et installation avec accord
- [ ] Lecture des capteurs et valeurs min, max, moyenne
- [ ] Vue simple et vue expert
- [ ] Historique, graphiques, alertes
- [ ] Export, zone de notification, mini-fenêtre, correction par capteur
- [ ] Mesure du CPU, de la RAM et du volume écrit
- [ ] Réduire la RAM : la fenêtre vide consomme déjà les 150 Mo visés

**Validé quand :** les valeurs sont cohérentes avec un outil de référence sur ton PC, et les objectifs de charge sont mesurés.

## Lot 3 : AxoCare essentiel (CARE-1 à CARE-3)
- [ ] Format et validation des règles
- [ ] Premières règles : Windows, navigateurs, applications et jeux courants
- [ ] Analyse, aperçu, nettoyage et rapport
- [ ] Gestion du démarrage
- [ ] Analyse du disque

**Validé quand :** un nettoyage complet dans une VM est annulé à l'identique.

## Lot 4 : Lanceur (APP-1 à APP-3)
- [ ] Accueil et constats classés
- [ ] Intégration des deux modules
- [ ] Réglages communs
- [ ] Première version portable et premier installateur

**Validé quand :** les trois exe fonctionnent séparément et partagent leurs données sans conflit.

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
