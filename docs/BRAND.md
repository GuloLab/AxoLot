# Charte graphique : AxoLot

Version 3.0 · 17 décembre 2026 · [Ouvrir la charte illustrée](brand/brand-book.html)

Versions précédentes : [v1](brand/archive-v1/), [v2](brand/archive-v2/) (AxoKit), [v2.3](brand/archive-v3/) (AxoLot plat).

## 1. Idée
**Le nom :** axolotl + lot, plusieurs outils réunis en un. Il s'écrit `AxoLot`, avec un `L` majuscule, comme `AxoCare` et `AxoPulse`.

L'axolotl régénère ses membres : c'est la promesse d'AxoLot, remettre les choses en état ([PRD §1](PRD.md)). L'emblème v3.0 adopte une tête sculptée en trois-quarts, composée de rubans de soie organiques et de branchies plumeuses nettes, pensée pour vivre **sans fond ni cadre imposé** directement sur les interfaces sombres ou claires et dans la barre des tâches Windows.

**Signature :** La maintenance système claire, propre et réversible.

## 2. Logo et déclinaisons

| Produit | Signe distinctif | Couleur | Emblème 1024 px | Emblème 256 px | Lockup fond clair | Lockup fond sombre | Icône Windows |
|---|---|---|---|---|---|---|---|
| AxoLot | Ruban tricolore corail / menthe / azur | Corail | [PNG](brand/logos/axolot-mark.png) | [PNG](brand/logos/axolot-mark-256.png) | [PNG](brand/logos/axolot-lockup-light.png) | [PNG](brand/logos/axolot-lockup-dark.png) | [ICO](brand/logos/AxoLot.ico) |
| AxoCare | Écusson médical à croix de soin | Menthe | [PNG](brand/logos/axocare-mark.png) | [PNG](brand/logos/axocare-mark-256.png) | [PNG](brand/logos/axocare-lockup-light.png) | [PNG](brand/logos/axocare-lockup-dark.png) | [ICO](brand/logos/AxoCare.ico) |
| AxoPulse | Onde ECG de télémétrie | Azur | [PNG](brand/logos/axopulse-mark.png) | [PNG](brand/logos/axopulse-mark-256.png) | [PNG](brand/logos/axopulse-lockup-light.png) | [PNG](brand/logos/axopulse-lockup-dark.png) | [ICO](brand/logos/AxoPulse.ico) |

Image de partage social : [axolot-partage.png](brand/logos/axolot-partage.png), `1280 × 640`.

### Icônes Windows et barre latérale (`src/AxoLot.UI/Icons/`)
Les trois fichiers `.ico` (`AxoLot.ico`, `AxoCare.ico`, `AxoPulse.ico`) sont synchronisés entre `docs/brand/logos/` et `src/AxoLot.UI/Icons/`. Chacun embarque **9 résolutions RGBA détourées sans cadre** : `16`, `20`, `24`, `32`, `40`, `48`, `64`, `128` et `256 px`, avec un léger renforcement des détails RVB (alpha intact) de `16` à `32 px` pour rester lisible dans la barre des tâches et dans la barre latérale de l'application (`36 × 36 px`).

### Règles d'utilisation
- **Sans cadre obligatoire :** l'emblème est détouré sur fond transparent et s'affiche directement sur les surfaces sombres (`#090C12`, `#0D121C`, `#17132B`) comme sur fond blanc (`#FFFFFF`). Ne pas l'enfermer dans un carré ou une tuile arrondie superflue.
- **Zone de protection :** dégagement minimal de **15 %** de la largeur de l'emblème sur les quatre côtés.
- **Tailles minimales :** `16 px` pour l'emblème seul (barre des tâches, systray), `120 px` de largeur pour un lockup horizontal avec nom.
- **Interdits :** ne pas déformer, incliner, recolorer artificiellement, ni ajouter d'ombre portée lourde autour du détourage. Ne pas poser un emblème sur un fond de teinte voisine (corail sur rose, menthe sur vert d'eau, azur sur cyan).

## 3. Couleurs

| Rôle | Nom | HEX | RGB | Contraste |
|---|---|---|---|---|
| AxoLot | Corail | `#FF7E9B` | 255, 126, 155 | 7,6:1 sur `#101520` |
| AxoCare | Menthe | `#5CE0B8` | 92, 224, 184 | 11,1:1 sur `#101520` |
| AxoPulse | Azur | `#72C8F5` | 114, 200, 245 | 9,8:1 sur `#101520` |
| Tuile / Fond marque | Encre | `#17132B` | 23, 19, 43 | 16,4:1 avec la nacre |
| Nom sur fond sombre | Nacre | `#FFF1EC` | 255, 241, 236 | 16,4:1 sur l'encre |
| Fond de fenêtre | Fond | `#090C12` | 9, 12, 18 | 17,9:1 avec le texte |
| Cartes | Surface | `#101520` | 16, 21, 32 | 16,7:1 avec le texte |
| Texte principal | Texte | `#F2F5FA` | 242, 245, 250 | 16,7:1 sur `#101520` |
| Texte secondaire | Légende | `#9AA8C2` | 154, 168, 194 | 7,6:1 sur `#101520` |
| Réversible en partie | Ambre | `#FBBF24` | 251, 191, 36 | 10,9:1 sur `#101520` |
| Irréversible | Rouge orangé | `#FF8A5C` | 255, 138, 92 | 7,9:1 sur `#101520` |

**Ombre et lumière de l'emblème**, jamais pour du texte : corail `#D64F74` et `#FFC4D0`, menthe `#2BA583` et `#C5F6E6`, azur `#3C8FC9` et `#CFEDFC`.

**Textes et boutons sur fond clair :** corail `#D61F56` (5,0:1 sur blanc), menthe `#047857` (5,5:1), azur `#0369A1` (5,9:1). Les trois couleurs pastel sont trop claires sur blanc (2,4:1 au mieux).

**À éviter pour du texte courant :** `#687794` (`AxoTextMuted`) n'atteint que 4,05:1 sur `#101520`, sous le seuil AA de 4,5:1. Utiliser `#9AA8C2`.

**Interfaces plates, emblème sculpté :** le modelé soyeux en volume est réservé exclusivement à l'emblème (et à sa lueur très douce sur les visuels de présentation). Les écrans de l'application restent en aplats nets sans dégradés décoratifs. Jamais la couleur seule pour l'état d'une action : `↺ Réversible`, `◐ Réversible en partie`, `⚠ Irréversible`, `— Non disponible`.

## 4. Typographie

| Usage | Police | Réglages |
|---|---|---|
| Logo, titres | Outfit 700 | Interlettrage −2 % |
| Interface, textes | Inter 400 à 600 | Déjà fournie avec l'application |
| Chemins, empreintes | Cascadia Mono, Consolas | |

Outfit et Inter sont libres, sous licence SIL OFL. Mesures en chiffres tabulaires : `58,4 °C`, `1 420 tr/min`.

## 5. Langage graphique
- Coins arrondis de `6`, `10` ou `16 px` selon la taille de l'élément d'interface.
- Icônes fonctionnelles d'interface au trait de `2 px`, bouts ronds, en aplats nets sans ombre décorative ni lueur.
- Transitions de `150` à `200 ms`, désactivées si Windows demande de réduire les animations.
- Une courbe par graphique. Une mesure absente laisse un vide, jamais un zéro.

## 6. Ton
AxoLot tutoie, avec des phrases courtes. Il dit ce qu'il a fait, ce qu'il n'a pas fait, et si on peut l'annuler.

| On écrit | On n'écrit pas |
|---|---|
| Nettoyer sans rien casser | Boostez votre PC à 200 % ! |
| Cette action est irréversible. | Êtes-vous vraiment sûr ? |
| Non disponible | 0 °C |

Chaque règle cite sa source. Aucune promesse de performances.

## 7. Fichiers techniques
- [tokens.css](brand/tokens.css) : variables CSS, thèmes sombre et clair
- [AxoBrandTokens.axaml](brand/AxoBrandTokens.axaml) : couleurs compilées dans l'application. Ne pas renommer les clés.
