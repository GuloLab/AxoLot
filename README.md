<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/brand/logos/axolot-lockup-dark.png">
    <img src="docs/brand/logos/axolot-lockup-light.png" alt="AxoLot" width="374">
  </picture>
</p>

<p align="center">
  <strong>Entretien et surveillance du PC, sans compte ni télémétrie.</strong><br>
  Pour Windows, Linux et macOS, en français et en anglais.
</p>

<p align="center">
  <a href="#télécharger">Télécharger</a> ·
  <a href="#principes">Principes</a> ·
  <a href="#construire">Construire</a> ·
  <a href="#documents">Documents</a> ·
  <a href="#assistance">Assistance</a> ·
  <a href="https://axolot.gulolab.fr">Site</a>
</p>

## Trois programmes

<table>
  <tr>
    <td align="center" valign="top" width="33%">
      <img src="docs/brand/logos/axolot-mark-256.png" alt="" width="112"><br>
      <strong>AxoLot</strong><br>
      Tout dans une seule fenêtre
    </td>
    <td align="center" valign="top" width="33%">
      <img src="docs/brand/logos/axocare-mark-256.png" alt="" width="112"><br>
      <strong>AxoCare</strong><br>
      L'entretien seul : nettoyage, démarrage, mises à jour, réparation
    </td>
    <td align="center" valign="top" width="33%">
      <img src="docs/brand/logos/axopulse-mark-256.png" alt="" width="112"><br>
      <strong>AxoPulse</strong><br>
      Les mesures : températures, charge, usure des disques et de la batterie. Sous Windows, aussi l'audit et l'alimentation
    </td>
  </tr>
</table>

## Principes
- Chaque modification est montrée avant d'être faite, puis gardée dans un historique.
- Ce qui peut être annulé s'annule. Le reste est annoncé comme définitif avant votre accord.
- Aucune automatisation ne modifie le PC. Aucun gain de vitesse n'est promis.
- Chaque règle de nettoyage et chaque réglage cite sa source.

## Télécharger

| Système | Fichier | État |
|---|---|---|
| Windows 10 et 11 | [Installateur 1.15.0](https://github.com/GuloLab/AxoLot/releases/download/windows-1.15.0/AxoLot-1.15.0-installation.exe) · [Version portable](https://github.com/GuloLab/AxoLot/releases/download/windows-1.15.0/AxoLot-1.15.0-portable.zip) | Version stable, essayée sous Windows 10 et 11 |
| Ubuntu, Debian | [Paquet deb](https://github.com/GuloLab/AxoLot/releases/download/linux-2.0.0-beta.7/axolot_2.0.0-beta.7_amd64.deb) | Bêta, jamais essayée sur un vrai PC |
| Fedora | [Paquet rpm](https://github.com/GuloLab/AxoLot/releases/download/linux-2.0.0-beta.7/axolot-2.0.0-beta.7-1.x86_64.rpm) | Bêta, jamais essayée sur un vrai PC |
| Autre Linux 64 bits | [Archive tar.gz](https://github.com/GuloLab/AxoLot/releases/download/linux-2.0.0-beta.7/AxoLot-2.0.0-beta.7-linux-x64.tar.gz) | Bêta, sans installation |
| Mac à puce Apple | [AxoLot](https://github.com/GuloLab/AxoLot/releases/download/macos-3.0.0-alpha.7/AxoLot-3.0.0-alpha.7-macos-arm64.dmg) · [AxoCare](https://github.com/GuloLab/AxoLot/releases/download/macos-3.0.0-alpha.7/AxoCare-3.0.0-alpha.7-macos-arm64.dmg) · [AxoPulse](https://github.com/GuloLab/AxoLot/releases/download/macos-3.0.0-alpha.7/AxoPulse-3.0.0-alpha.7-macos-arm64.dmg) | Alpha, essayée seulement sur un Mac virtuel |
| Mac Intel | [AxoLot](https://github.com/GuloLab/AxoLot/releases/download/macos-3.0.0-alpha.7/AxoLot-3.0.0-alpha.7-macos-x64.dmg) · [AxoCare](https://github.com/GuloLab/AxoLot/releases/download/macos-3.0.0-alpha.7/AxoCare-3.0.0-alpha.7-macos-x64.dmg) · [AxoPulse](https://github.com/GuloLab/AxoLot/releases/download/macos-3.0.0-alpha.7/AxoPulse-3.0.0-alpha.7-macos-x64.dmg) | Alpha, essayée seulement sur un Mac virtuel |

Sur Mac, il faut macOS 15 ou plus récent. AxoLot seul suffit : il contient les deux autres. Sous Windows et Linux, les trois programmes sont installés ensemble.

[Toutes les versions et leurs nouveautés](https://github.com/GuloLab/AxoLot/releases)

Les programmes ne sont pas signés : Windows et macOS affichent un avertissement. Comparez d'abord l'empreinte du fichier avec `SHA256SUMS.txt`, présent dans chaque version. Les guides expliquent comment faire : [Windows](docs/guide.html), [Linux](docs/guide-linux.html), [macOS](docs/guide-mac.html).

## Construire
Il faut le SDK .NET 10 et les Build Tools C++ de Microsoft, puis `installer/build.ps1`. L'installateur demande aussi Inno Setup 7.

Tests : `dotnet test --project tests/AxoLot.Tests`, et `dotnet test --project tests/AxoLot.Screens.Tests` pour les écrans

## Documents
[Besoins et sources](docs/PRD.md) · [Architecture](docs/ARCHITECTURE.md) · [Plan](docs/PLAN.md) · [Roadmap](docs/ROADMAP.md)

## Assistance
Une question, un problème ? Écrivez à [axolot@gulolab.fr](mailto:axolot@gulolab.fr).

## Licence
[GNU GPL v3](LICENSE) © 2026 GuloLab ([gulolab@gulolab.fr](mailto:gulolab@gulolab.fr)). AxoLot est un logiciel libre, fourni sans aucune garantie. Une version modifiée que vous distribuez doit rester sous la même licence, avec son code source. Les versions publiées jusqu'à Windows 1.15.0, Linux 2.0.0 bêta 7 et macOS 3.0.0 alpha 7 restent sous licence MIT. Les composants livrés gardent la leur : [liste](docs/LICENCES.txt).
