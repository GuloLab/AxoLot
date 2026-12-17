# Charte Graphique & Identité Visuelle : AxoKit

Version 1.0 · 17 décembre 2026 · Livraison Studio — [Ouvrir le Brand Book interactif](brand/brand-book.html)

---

## 1. Plateforme de marque & Positionnement

**AxoKit** repose sur une promesse produit singulière face aux nettoyeurs opaques du marché : *« L'axolotl régénère ses membres : AxoKit entretient le PC, explique ce qui ne va pas et permet de revenir en arrière. »* ([PRD §1](PRD.md))

### Territoire de marque : « La régénération par la preuve »
- **Personnalité** : Précise, clinique, transparente, bienveillante sans naïveté.
- **Émotion** : La sérénité de maîtriser sa machine — pas d'alertes anxiogènes ni de faux compteurs de santé.
- **Différenciation** : Chaque action est prévisualisée, sourcée, mise en quarantaine et réversible via la *Machine à remonter*.

### Les 3 piliers créatifs
1. **Preuve clinique** — Aucun « score magique ». Chaque constat affiche sa cible, son risque, sa réversibilité et sa source technique.
2. **Régénération réversible** — L'axolotl symbolise la restauration intacte : quarantaine sur le même volume, export registre/services et annulation par action.
3. **Calme instrumental** — Une interface sombre reposante à haute lisibilité (WCAG AA/AAA) où seuls les écarts réels attirent l'œil.

### Propositions de slogans (Taglines)
1. **« Entretenez. Comprenez. Revenez en arrière. »** *(Recommandé — fidèle aux trois actes du produit)*
2. **« La maintenance PC réversible, preuves à l'appui. »**
3. **« Le pouls du matériel. Le pouvoir d'annuler. »**

---

## 2. Exploration des 3 pistes de logo & Choix recommandé

Trois directions vectorielles distinctes ont été dessinées sur grille `256×256` et calibrées pour rester nettes dès `16×16 px` :

| Piste | Nom | Concept & Symbolique | Fichier |
|---|---|---|---|
| **Piste A** *(Recommandée)* | **Axo Crest** | **Iconique & Audacieuse.** Silhouette géométrique d'axolotl à tête $C^2$ continue encadrée de 6 branchies corail détachées par un canal d'espace négatif net. Mémorable à la milliseconde et déclinable par module. | [proposal-a-axo-crest.svg](brand/logos/proposal-a-axo-crest.svg) |
| **Piste B** | **Swiss Regen Loop** | **Minimaliste & Architecturale.** Anneau ouvert à ~280° pointant vers l'arrière (*Machine à remonter*) autour d'un monogramme `A` traversé par une onde de télémétrie. | [proposal-b-swiss-regen.svg](brand/logos/proposal-b-swiss-regen.svg) |
| **Piste C** | **Shield & Pulse** | **Conceptuelle & Espace négatif.** Bouclier de sécurité `AxoKit.Core` scindé en deux blocs par une onde ECG en espace négatif pur, encadré par 6 repères latéraux de branchies. | [proposal-c-shield-pulse.svg](brand/logos/proposal-c-shield-pulse.svg) |

### Fichiers du système de logo retenu (Piste A — *Axo Crest*)
- **App Icon Lanceur (`AxoKit.exe`)** : [axokit-icon.svg](brand/logos/axokit-icon.svg)
- **Symbole détouré (fond transparent)** : [axokit-mark.svg](brand/logos/axokit-mark.svg)
- **Version monochrome pure (`currentColor` + masque facial ajouré)** : [axokit-monochrome.svg](brand/logos/axokit-monochrome.svg)
- **Lockup horizontal — Fond sombre** : [axokit-lockup-dark.svg](brand/logos/axokit-lockup-dark.svg)
- **Lockup horizontal — Fond clair** : [axokit-lockup-light.svg](brand/logos/axokit-lockup-light.svg)

---

## 3. Architecture de la suite (`AxoKit`, `AxoCare`, `AxoPulse`)

Les trois exécutables autonomes partagent une silhouette commune immédiatement reconnaissable dans la barre des tâches et l'installateur Windows. Conformément à l'exigence d'accessibilité du PRD (*« jamais la couleur seule »*), chaque module porte à la fois une couleur bioluminescente propre **et** un glyphe distinctif sur le front du symbole :

| Exécutable | Rôle | Couleur signature | Glyphe frontal | Icône SVG |
|---|---|---|---|---|
| `AxoKit.exe` | Lanceur unifié (Accueil + Care + Pulse) | `Axo Coral` (`#FF4D7D`) | Front pur (neutre) | [axokit-icon.svg](brand/logos/axokit-icon.svg) |
| `AxoCare.exe` | Maintenance, quarantaine, réparation | `Regen Mint` (`#12E2A4`) | Bouclier de protection | [axocare-icon.svg](brand/logos/axocare-icon.svg) |
| `AxoPulse.exe` | Monitoring matériel & boîte noire | `Telemetry Cyan` (`#38BDF8`) | Onde ECG de télémétrie | [axopulse-icon.svg](brand/logos/axopulse-icon.svg) |

---

## 4. Règles d'utilisation du logo

- **Zone de protection (*Clear Space*)** : conserver autour du symbole ou du lockup un espace libre minimal égal à `0,25 × h` (un quart de la hauteur totale du symbole), correspondant au rayon extérieur des branchies.
- **Tailles minimales** :
  - Symbole seul (`axokit-icon.svg` / `axokit-mark.svg`) : **`16 × 16 px`** (favicon, zone de notification `PULSE-8`, fenêtre barre de titre).
  - Lockup horizontal (`axokit-lockup-dark.svg` / `axokit-lockup-light.svg`) : **`96 px`** de largeur minimale.
- **Fonds autorisés** :
  - Version sombre sur surfaces `#090C12` à `#171F2E`.
  - Version claire (`Axo Crimson` `#D61F56` + Obsidian `#0D121C`) sur `#FFFFFF` ou `#F4F6FA` (rapports HTML *Carnet de santé*, impression).
  - Version monochrome (`axokit-monochrome.svg`) en `#FFFFFF` ou `#090C12` lorsque le support limite à une seule encre.
- **4 interdits visuels (*Don'ts*)** :
  1. Ne jamais étirer, comprimer ou incliner le symbole hors de son ratio `1:1`.
  2. Ne jamais remplacer les branchies par des dégradés arc-en-ciel ni modifier l'écartement facial.
  3. Ne jamais poser la version `Axo Coral` (`#FF4D7D`) sur fond blanc sans basculer sur `Axo Crimson` (`#D61F56`).
  4. Ne jamais ajouter d'ombre portée floue ou de contour néon artificiel autour du mot-symbole.

---

## 5. Palette chromatique & Accessibilité WCAG

Palette **« Abyssal Obsidian & Bioluminescent Coral »** optimisée pour le thème sombre par défaut (`ThemeVariant.Dark` dans Avalonia 12) et les exports HTML autonomes.

### Nuancier complet (ratios vérifiés selon WCAG 2.1)

| Rôle | Nom | Token CSS | HEX | RGB | HSL | Contraste vérifié |
|---|---|---|---|---|---|---|
| Fond principal | `Abyss 950` | `--bg-canvas` | `#090C12` | `rgb(9, 12, 18)` | `hsl(220, 33%, 5%)` | Base sombre |
| Cartes & panneaux | `Abyss 900` | `--bg-surface` | `#101520` | `rgb(16, 21, 32)` | `hsl(221, 33%, 9%)` | Surface niveau 1 |
| Tuile d'icône | `Abyss 850` | `--bg-tile` | `#0D121C` | `rgb(13, 18, 28)` | `hsl(220, 37%, 8%)` | Fond d'icône |
| Surface élevée | `Abyss 800` | `--bg-elevated` | `#171F2E` | `rgb(23, 31, 46)` | `hsl(219, 33%, 14%)` | Survol & modales |
| Bordure 1px | `Abyss 700` | `--border-subtle` | `#243047` | `rgb(36, 48, 71)` | `hsl(219, 33%, 21%)` | Filets de structure |
| Texte primaire | `Leucistic White` | `--text-primary` | `#F2F5FA` | `rgb(242, 245, 250)` | `hsl(217, 44%, 96%)` | **17.9:1 (AAA)** sur `#090C12` · **16.7:1 (AAA)** sur `#101520` |
| Texte secondaire | `Slate 300` | `--text-secondary` | `#9AA8C2` | `rgb(154, 168, 194)` | `hsl(219, 25%, 68%)` | **8.2:1 (AAA)** sur `#090C12` · **7.6:1 (AAA)** sur `#101520` |
| Texte discret / N/A | `Slate 500` | `--text-muted` | `#687794` | `rgb(104, 119, 148)` | `hsl(220, 17%, 49%)` | **4.3:1** sur `#090C12` · **4.5:1 (AA)** sur `#FFFFFF` *(UI & libellés larges ; pour du texte court sur `#101520`, préférer `#9AA8C2`)* |
| Primaire sombre | `Axo Coral` | `--brand-axo-coral` | `#FF4D7D` | `rgb(255, 77, 125)` | `hsl(344, 100%, 65%)` | **6.2:1 (AA)** sur `#090C12` · **5.7:1 (AA)** sur `#101520` |
| Primaire clair | `Axo Crimson` | `--brand-axo-crimson` | `#D61F56` | `rgb(214, 31, 86)` | `hsl(342, 75%, 48%)` | **5.0:1 (AA)** sur `#FFFFFF` · **4.6:1 (AA)** sur `#F4F6FA` |
| Module Care / Sain | `Regen Mint` | `--module-care-mint` | `#12E2A4` | `rgb(18, 226, 164)` | `hsl(162, 85%, 48%)` | **11.6:1 (AAA)** sur `#090C12` · **10.8:1 (AAA)** sur `#101520` |
| Module Pulse | `Telemetry Cyan` | `--module-pulse-cyan` | `#38BDF8` | `rgb(56, 189, 248)` | `hsl(198, 93%, 60%)` | **9.1:1 (AAA)** sur `#090C12` · **8.5:1 (AAA)** sur `#101520` |
| Partiel / Attention | `Amber Signal` | `--status-partial` | `#FBBF24` | `rgb(251, 191, 36)` | `hsl(43, 96%, 56%)` | **11.7:1 (AAA)** sur `#090C12` · **10.9:1 (AAA)** sur `#101520` |
| Irréversible / Risque | `Rose Alert` | `--status-irreversible` | `#FB7185` | `rgb(251, 113, 133)` | `hsl(351, 95%, 71%)` | **7.3:1 (AAA)** sur `#090C12` · **6.8:1 (AA)** sur `#101520` |

**Dégradé signature** *(réservé au hero, bannières de version ou écran de bienvenue — jamais dans les tableaux de mesures ni les alertes)* :
`linear-gradient(135deg, #FF4D7D 0%, #FF7A59 48%, #12E2A4 100%)`

### Règle « Jamais la couleur seule » (Accessibilité)
Chaque badge d'état combine couleur + symbole vectoriel/Unicode + terme explicite :
- `↺ Réversible` (`#12E2A4`) — quarantaine sur le même volume, export registre ou état de service.
- `◐ Partiel` (`#FBBF24`) — point de restauration tenté, version notée (désinstallation / mise à jour).
- `⚠ Irréversible` (`#FB7185`) — DISM, SFC, CHKDSK, purge définitive (annoncé avant confirmation).
- `— Non disponible` (`#687794` / texte `#9AA8C2` sur bordure pointillée) — capteur absent, bloqué ou incohérent.

---

## 6. Système typographique

| Rôle | Police principale | Fallbacks | Graisses | Réglages clés |
|---|---|---|---|---|
| **Identité & Titres (Display)** | `Space Grotesk` | `Plus Jakarta Sans`, `system-ui` | `600`, `700` | `letter-spacing: -0.025em` sur titres, interlignage `1.12` à `1.2` |
| **Interface & Corps (UI)** | `Plus Jakarta Sans` | `Inter`, `Segoe UI`, `system-ui` | `400`, `500`, `600` | Diacritiques français nets, interlignage `1.55` |
| **Données, Chemins & Empreintes** | `JetBrains Mono` | `Cascadia Mono`, `Consolas`, `monospace` | `400`, `500`, `600` | `font-variant-numeric: tabular-nums` obligatoire pour les capteurs à 2 s |

Exemples d'application tabulaire : `58,4 °C`, `1,240 V`, `1 420 RPM`, `%ProgramData%\AxoKit`, empreintes `SHA-256`.

---

## 7. Ton éditorial (*Tone of Voice*)

1. **Citer la source** : chaque règle de nettoyage ou réglage indique son origine (`Microsoft Learn`, `winget`, `KUDU MIT`).
2. **Annoncer l'irréversibilité avant l'acte** : aucune ambiguïté sur `DISM`, `SFC`, `CHKDSK` ou la purge de quarantaine ; séparer toujours *« espace libéré »* et *« espace récupérable après purge »*.
3. **Rester honnête sur l'inconnu** : un capteur absent affiche `— Non disponible`, une corrélation chronologique ne se fait jamais passer pour une causalité prouvée.
4. **Refuser les promesses marketing creuses** : zéro promesse de FPS, zéro « booster de RAM », zéro nettoyage global du registre.

---

## 8. Fichiers techniques associés

- Variables CSS (thèmes sombre & clair) : [tokens.css](brand/tokens.css)
- Ressources Avalonia 12 prêtes à l'emploi : [AxoBrandTokens.axaml](brand/AxoBrandTokens.axaml)
- Planche de présentation interactive : [brand-book.html](brand/brand-book.html)
