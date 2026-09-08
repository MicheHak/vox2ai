---
description: Arrête proprement la boucle du harness en cours (processus + verrou), en ne perdant au pire que le tour en cours
---

Tu arrêtes la boucle autonome du harness. Au pire, le tour en cours est perdu — jamais un tour déjà commité.

## 1. Constater

- `@@HARNESS@@/.lock` : présent ou non. Absent = rien à arrêter, dis-le et propose `/harness-status`.
- Présent : lis `@@HARNESS@@/.lock/info` — `pid=` (le chef, celui qu'on arrête), `branche=`, `depuis=`, `session=`. `kill -0 <pid>` dit si la boucle est vivante. Ne cherche PAS la boucle dans `ps` : les sous-shells de `loop.sh` portent la même ligne de commande, et un filtre sur `claude -p` se trouve lui-même.
- Annonce ce que tu as trouvé (PID, branche, heure de départ, vivante ou non) et demande confirmation avant d'arrêter quoi que ce soit.

## 2. Arrêter

- `./@@HARNESS@@/loop.sh --stop` (outil Bash — c'est un script shell). Il lit le PID du verrou et envoie TERM : la boucle sort en 130 dès que l'agent en cours a rendu la main (bash diffère le trap jusque-là), rend le verrou, et consigne dans `@@HARNESS@@/BUGS.md` un examen resté en attente. Si le PID est mort (verrou orphelin, après un `kill -9` ou un redémarrage), `--stop` le dit et lève le verrou lui-même.
- Si l'utilisateur ne veut pas attendre la fin du tour en cours (jusqu'à `TURN_TIMEOUT`, 30 min par défaut) : tuer aussi le processus agent **enfant du PID du verrou**, identifié par son parent et sa ligne de commande (`claude …` ou `codex exec …`), jamais par le seul nom du binaire. Ne touche jamais à une session interactive distincte.
- Vérifier après coup que `@@HARNESS@@/.lock` a disparu. S'il reste alors que le PID est mort : `./@@HARNESS@@/loop.sh --stop` une seconde fois le lève.

## 3. Récupérer le travail du tour interrompu

`git status --porcelain` : si l'arbre est sale, le tour a été coupé avant son commit. Deux voies :

- `./@@HARNESS@@/loop.sh --rescue` : joue les tests et commite le travail SI et seulement s'ils sont verts, sans consommer de quota. C'est la voie normale.
- Tests rouges : ne rien commiter. Laisser tel quel — le premier tour de la prochaine session sait reprendre un chantier ouvert (étape 0 de `prompt.md`) — ou `git checkout -- .` pour repartir propre, au choix de l'utilisateur.

## 4. Bilan

Dernières lignes de `@@HARNESS@@/PROGRESS.md` et de `@@HARNESS@@/logs/loop.log`, commits produits pendant la session. Rappelle que `/start-harness-loop` reprendra exactement où la campagne s'est arrêtée, et mentionne `FINISH_HINT` de `project.sh` s'il est renseigné (ce qu'il reste à relancer à la main).
