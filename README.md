# AxoLot

Entretien et surveillance du PC, sans compte ni télémétrie. Interface en français et en anglais.

- **AxoLot** réunit tout dans une seule fenêtre
- **AxoCare** : l'entretien seul (nettoyage, démarrage, mises à jour, réparation)
- **AxoPulse** : les mesures seules (températures, charge, usure des disques et de la batterie)

## Principes
- Chaque modification est montrée avant d'être faite, puis gardée dans un historique.
- Ce qui peut être annulé s'annule. Le reste est annoncé comme définitif avant ton accord.
- Aucune automatisation ne modifie le PC. Aucun gain de vitesse n'est promis.
- Chaque règle de nettoyage et chaque réglage cite sa source.

## Systèmes

| Système | État |
|---|---|
| Windows 10 et 11 | Version stable |
| Linux (Ubuntu, Debian, Fedora) | Bêta, jamais essayée sur un vrai PC |
| macOS | Alpha, essayée seulement sur un Mac virtuel |

## Installer
Les fichiers sont dans les [versions publiées](https://github.com/GuloLab/AxoLot/releases). Les programmes ne sont pas signés : Windows peut afficher un avertissement. Compare d'abord l'empreinte du fichier avec `SHA256SUMS.txt`, comme l'explique le [guide](docs/guide.html).

## Construire
Il faut le SDK .NET 10 et les Build Tools C++ de Microsoft, puis `installer/build.ps1`. L'installateur demande aussi Inno Setup 7.

Tests : `dotnet test --project tests/AxoLot.Tests`

## Documents
[Besoins et sources](docs/PRD.md) · [Architecture](docs/ARCHITECTURE.md) · [Plan](docs/PLAN.md) · [Roadmap](docs/ROADMAP.md)

## Licence
[MIT](LICENSE). Les composants livrés gardent la leur : [liste](docs/LICENCES.txt).
