# AxoLot

Suite de maintenance et de monitoring pour PC. Windows d'abord, Linux puis macOS ensuite.

- **AxoLot** : lanceur réunissant les deux modules
- **AxoCare** : maintenance, exe indépendant
- **AxoPulse** : monitoring, exe indépendant

Documents : [PRD](docs/PRD.md) · [Architecture](docs/ARCHITECTURE.md) · [Plan](docs/PLAN.md) · [Roadmap](docs/ROADMAP.md)

## Rôle attendu
Développeur senior d'utilitaires système. La fiabilité passe avant le nombre de fonctions.

## Stack
C# / .NET 10 LTS, Avalonia 12, SQLite, xUnit v3. Capteurs Windows : LibreHardwareMonitorLib ≥ 0.9.6 avec PawnIO.

## Règles non négociables
1. Toute modification du système suit : analyse > aperçu > confirmation > sauvegarde > action > vérification > journal.
2. Toute modification passe par le moteur de sécurité de `AxoLot.Core`. Aucun appel direct à `File.Delete`, au registre en écriture ou à un outil système depuis un module.
3. Si la sauvegarde prévue échoue, l'action n'a pas lieu.
4. Une action irréversible est annoncée comme telle avant confirmation.
5. Aucune automatisation ne modifie le PC : seules les analyses peuvent être planifiées.
6. L'interface tourne sans droits admin. Le processus élevé n'accepte que des commandes typées d'une liste fermée, jamais une ligne de commande ou un script.
7. Jamais : WinRing0, nettoyage global du registre, promesse de FPS, désactivation de Defender, du pare-feu, de l'UAC ou de Windows Update, site tiers de pilotes.
8. 100 % local, aucune télémétrie. Accès réseau uniquement à la demande, vers les sources du PRD.
9. Un capteur absent ou incohérent s'affiche « non disponible ». Ne jamais inventer une valeur.
10. Chaque règle de nettoyage et chaque réglage cite sa source.

## Méthode
- Suivre les lots de `docs/PLAN.md` dans l'ordre. Après chaque lot : compiler, tester, montrer, attendre la validation.
- Tester les suppressions sur des dossiers factices ou une VM, jamais sur les données de l'utilisateur.
- Dire clairement ce qui n'a pas été testé, notamment le matériel non disponible.
- Documents en français. Interface en français, puis aussi en anglais au lot 7 : tous les textes restent dans des fichiers de ressources.
