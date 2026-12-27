# Commander les ventilateurs : étude de risque

Lot 33, 27 décembre 2026. Aucun code n'a été écrit et aucun ventilateur n'a été touché. Cette étude sert à décider si AxoPulse doit, un jour, faire plus que lire les ventilateurs.

**Décision du 27 décembre 2026 : option A, lecture seule.**

## Recommandation

**Ne rien construire maintenant.** Trois raisons :

1. **Ton ThinkPad P16 Gen 2 ne donne accès à aucun ventilateur.** La fonction n'y servirait à rien.
2. **Sur un PC fixe, le retour au mode automatique n'est pas garanti** par la bibliothèque de capteurs qu'AxoLot utilise. C'est la condition minimale, et elle manque.
3. **Aucun matériel disponible ne permet d'essayer.** Les VM n'ont pas de ventilateur, et aucun PC fixe n'a été testé.

Un seul cas mérite d'être repris plus tard : **la carte graphique NVIDIA d'un PC fixe**, par les fonctions documentées de NVIDIA, si tu as un tel PC pour les essais.

## Ce que voit ce PC

Lecture seule, le 27 décembre 2026.

| Source | Réponse |
|---|---|
| Pilote NVIDIA (NVML) | 0 ventilateur ; vitesse « non prise en charge » |
| Windows (`Win32_Fan`) | Aucun ventilateur |
| LibreHardwareMonitor et HWMonitor | Aucun ventilateur, constaté lors des premiers lots |

Windows signale bien un « Ventilateur ACPI », sans vitesse ni commande. C'est le contrôleur interne du portable qui pilote tout. Lui écrire directement est hors périmètre.

## Matériel

| Matériel | Moyen | Avis |
|---|---|---|
| Windows, tous PC | `Win32_Fan.SetSpeed` : [« Not implemented »](https://learn.microsoft.com/windows/win32/cimwin32prov/win32-fan) d'après Microsoft | Impossible |
| Portables | Contrôleur interne, propre à chaque modèle. [FanControl](https://github.com/Rem0o/FanControl.Releases), le programme le plus proche, répond « surtout non ». Le [pilote Linux des ThinkPad](https://docs.kernel.org/admin-guide/laptops/thinkpad-acpi.html) désactive cette commande par défaut « pour des raisons de sécurité » | **Non** |
| Carte mère d'un PC fixe | LibreHardwareMonitor, qui écrit dans la puce de la carte mère | **Non**, voir plus bas |
| Carte NVIDIA d'un PC fixe | Fonctions documentées de NVML, bornes données par le pilote, retour au mode automatique par une fonction dédiée | **Envisageable**, sous conditions |
| Carte AMD d'un PC fixe | Bibliothèque ADLX d'AMD | Pas maintenant : un [plantage lors du retour au mode automatique](https://github.com/Rem0o/FanControl.Releases/issues/4244) est ouvert depuis octobre 2026 |

## Pourquoi pas la carte mère

Constats tirés du code de LibreHardwareMonitor 0.9.6, la version utilisée par AxoLot. Lus, pas essayés.

- **Un retour peut échouer sans rien dire.** Chaque écriture attend son tour 10 ms. Passé ce délai, elle est abandonnée sans erreur, y compris le retour au mode automatique à la fermeture. Le redemander ne fait rien : la bibliothèque croit l'avoir fait.
- **N'importe quel programme peut provoquer cet échec**, même sans droits admin : le verrou utilisé pour attendre son tour est ouvert à tous.
- **Après un arrêt brutal, l'origine est perdue.** La bibliothèque note l'état trouvé à sa première écriture. Relancée après un plantage, elle prend la vitesse figée pour l'état d'origine.
- **Sur certaines puces (NCT6683, 6686 et 6687), le retour semble laisser le ventilateur en mode manuel.** À confirmer sur une vraie carte.
- **Le branchement varie d'une carte à l'autre.** Un « ventilateur 2 » peut être la pompe d'un refroidissement liquide.

Les règles 1 et 3 d'AxoLot demandent une sauvegarde sûre avant d'agir. Ici, elle ne l'est pas. Le BIOS règle déjà ces ventilateurs, et il continue de le faire si Windows se bloque.

## Pannes possibles

Pour une courbe lancée à la main, active seulement tant qu'AxoPulse est ouvert. « Retour » désigne le retour au mode automatique.

| Panne | Conséquence | Parade | Ce qui reste |
|---|---|---|---|
| Capteur absent, figé ou incohérent | La courbe suit une fausse température | Retour dès la première lecture manquante ou incohérente, et si la valeur ne bouge plus | Un capteur faux mais crédible |
| Température trop haute | Surchauffe | Retour sous le seuil de ralentissement donné par le pilote | Le temps que le ventilateur accélère |
| Vitesse trop basse | NVIDIA : [« you can burn your GPU »](https://github.com/NVIDIA/go-nvml/blob/main/gen/nvml/nvml.h) | Jamais sous le minimum du pilote, jamais à l'arrêt | Un ventilateur usé ou encrassé |
| Interface fermée ou plantée | Plus personne ne surveille | Le processus admin s'arrête déjà avec l'interface : il ferait le retour avant | Aucun, si le retour réussit |
| **Processus admin tué ou planté** | **Aucun code de retour ne s'exécute. La vitesse risque de rester figée** | Un second processus admin, le gardien, qui ne fait que surveiller le premier et commander le retour | Les deux arrêtés ensemble |
| Processus admin bloqué, mais présent | Vitesse figée. [Cas réel de décembre 2026](https://github.com/Rem0o/FanControl.Releases/issues/4300), resté ainsi plusieurs jours | Signal de vie régulier. S'il manque, le gardien commande le retour | Le délai de détection |
| Veille | AxoPulse est suspendu | Retour avant la veille. Windows laisse [environ deux secondes](https://learn.microsoft.com/windows/win32/power/pbt-apmsuspend) | Une mise en veille forcée |
| Mise à jour ou redémarrage du pilote graphique | Commande perdue, ou bibliothèque bloquée | Retour, puis arrêt de la courbe sans reprise | Un blocage dans le pilote |
| Autre logiciel de ventilateurs | Les deux se contredisent | Refus de démarrer s'il est reconnu, arrêt si la vitesse lue n'est pas celle demandée | Un logiciel inconnu |
| **Windows figé ou écran bleu** | **Aucun programme ne répond. La vitesse risque de rester figée jusqu'au redémarrage** | **Aucune** | Seules les protections de la carte et du processeur agissent |

La dernière ligne ne se corrige pas par logiciel. Les composants se protègent en partie eux-mêmes : la carte NVIDIA a un seuil de ralentissement et un seuil d'arrêt, et une [gamme Intel récente](https://edc.intel.com/content/www/us/en/design/platforms/core-processor-series-3-datasheet-volume-1-of-2/error-and-thermal-protection-signals/) s'arrête vers 125 °C. C'est un dernier recours, pas un fonctionnement normal.

## Arrêt brutal du processus admin

Quand Windows [termine un programme de force](https://learn.microsoft.com/windows/win32/api/processthreadsapi/nf-processthreadsapi-terminateprocess), tout s'arrête aussitôt : AxoLot ne peut rien exécuter à ce moment-là. La réponse dépend donc du matériel.

- **Carte NVIDIA :** « revenir au mode automatique » est un ordre complet, qui ne dépend d'aucune valeur notée avant. Le gardien peut le donner. AxoPulse peut aussi, à son lancement suivant, voir que la carte est restée en mode manuel et proposer le retour.
- **Carte mère :** il faut l'état d'origine, que seul le processus tué connaissait. Le gardien ne pourrait que mettre les ventilateurs au maximum jusqu'au redémarrage.

NVIDIA ne dit pas si son pilote revient seul au mode automatique quand le programme disparaît. Ce serait le premier point à essayer.

## Le gain serait limité

- **Une courbe manuelle peut faire plus de bruit.** D'après [FanControl](https://github.com/Rem0o/FanControl.Releases/wiki/Nvidia-30%25-and-0-RPM), les cartes NVIDIA récentes refusent moins de 30 % en manuel, alors qu'elles arrêtent souvent leurs ventilateurs au repos en automatique.
- **La cause du bruit est la chaleur.** L'objectif Silence du lot 31 agit sur elle, s'annule, et laisse chaque protection du fabricant en place.

## Exception à la règle 5

La règle 5 dit : « Aucune automatisation ne modifie le PC ». Une courbe change une vitesse toute seule, toutes les quelques secondes. Elle contredit aussi la règle 1, qui demande un accord et une ligne de journal pour chaque modification. Aucune de ces règles ne change sans ton accord écrit.

Texte à ajouter **seulement si tu choisis l'option B** :

> **Exception, ventilateurs d'une carte NVIDIA de PC fixe.** Après une confirmation donnée à chaque lancement, AxoPulse peut ajuster leur vitesse tant que sa fenêtre existe. Une seule confirmation et deux lignes de journal, début et fin, couvrent la session. Rien n'est relancé au démarrage de Windows, à la sortie de veille ni après une erreur. Le retour au mode automatique est vérifié par relecture ; s'il échoue, AxoPulse le dit et demande de redémarrer.

## Options

| | Contenu | Conséquence |
|---|---|---|
| **A, recommandée** | Lecture seule, comme aujourd'hui | Aucun risque ajouté. La règle 5 ne change pas |
| **B** | Carte NVIDIA d'un PC fixe seulement | Demande un PC fixe pour les essais, l'exception ci-dessus et un gardien. Sans effet sur ce portable |
| **C** | Ventilateurs de la carte mère | Déconseillée : retour non garanti |

### Conditions de l'option B

Le lot ne serait livré que si chacune est vérifiée sur une vraie carte :

1. Le pilote annonce au moins un ventilateur, ses bornes et son mode. Sinon, la fonction n'apparaît pas.
2. Seules des fonctions documentées de NVML servent, pas celles de LibreHardwareMonitor, qui passent par des fonctions NVIDIA non documentées.
3. Une vitesse hors bornes est refusée par le processus admin, même si l'interface la demande.
4. Le retour est essayé pour chaque panne du tableau : processus tué, processus bloqué, veille, pilote redémarré, capteur perdu.
5. Le comportement après un blocage complet de Windows est mesuré et écrit à l'écran avant l'accord.

## Limites de cette étude

- Rien n'a été essayé sur un vrai ventilateur. Le tableau des pannes vient de la documentation, du code et d'incidents publiés.
- La documentation NVML a été lue dans le fichier `nvml.h` publié par NVIDIA : la page web habituelle ne répondait plus.
- Le comportement d'une carte mère ou d'une carte graphique après un redémarrage à chaud n'est pas documenté dans les sources lues.
