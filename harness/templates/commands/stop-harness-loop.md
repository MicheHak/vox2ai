---
description: Arrête proprement la boucle du harness en cours (processus + verrou), en ne perdant au pire que le tour en cours
---

Tu arrêtes la boucle autonome du harness. Au pire, le tour en cours est perdu — jamais un tour déjà commité.

## 1. Constater

- `@@HARNESS@@/.lock` : présent ou non. Absent + aucun processus = rien à arrêter, dis-le et propose `/harness-status`.
- Processus à chercher, en lisant TOUJOURS la **ligne de commande** et jamais le seul nom du binaire : le `bash` qui exécute `loop.sh`, et son agent `claude -p … --dangerously-skip-permissions`. **Ne touche JAMAIS** à la session Claude interactive de l'utilisateur ni à un éventuel pont MCP : seule la ligne de commande les discrimine.
- Annonce ce que tu as trouvé et demande confirmation avant de tuer quoi que ce soit.

## 2. Arrêter

- Tuer d'abord le `loop.sh` (il ne lancera pas de tour suivant), puis l'agent `claude -p` s'il tourne encore.
- Lever le verrou : `rmdir @@HARNESS@@/.lock` (le `trap` du script le fait de lui-même sur un arrêt propre — vérifier après coup, et le lever à la main s'il reste).

## 3. Récupérer le travail du tour interrompu

`git status --porcelain` : si l'arbre est sale, le tour a été coupé avant son commit. Deux voies :

- `./@@HARNESS@@/loop.sh --rescue` : joue les tests et commite le travail SI et seulement s'ils sont verts, sans consommer de quota. C'est la voie normale.
- Tests rouges : ne rien commiter. Laisser tel quel — le premier tour de la prochaine session sait reprendre un chantier ouvert (étape 0 de `prompt.md`) — ou `git checkout -- .` pour repartir propre, au choix de l'utilisateur.

## 4. Bilan

Dernières lignes de `@@HARNESS@@/PROGRESS.md` et de `@@HARNESS@@/logs/loop.log`, commits produits pendant la session. Rappelle que `/start-harness-loop` reprendra exactement où la campagne s'est arrêtée, et mentionne `FINISH_HINT` de `project.sh` s'il est renseigné (ce qu'il reste à relancer à la main).
