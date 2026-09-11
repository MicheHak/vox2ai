# @@HARNESS@@/ — pilotage de la campagne « @@CAMPAIGN@@ »

Ce dossier pilote l'exécution en boucle autonome d'une campagne sur @@PROJECT@@.
C'est de l'outillage, pas du produit : il vit à côté du code et se retire (ou se
réamorce pour une autre campagne) une fois le travail fini.

Le mode d'emploi du **moteur** — invariants, codes de sortie, portage, banc de
validation — est dans `README.md`. Ce fichier-ci ne décrit que **cette
campagne**.

## ⚠ Les quatre règles absolues — avant toute modification du harness

1. **GÉNÉRICITÉ** — aucune modification ne doit rendre le harness dépendant du
   projet. Le moteur et les gabarits ne nomment jamais @@PROJECT@@, ni ses
   outils de build, ni ses chemins. Tout ce qui est spécifique va dans
   `project.sh` ou dans la campagne.
2. **PORTABILITÉ** — toute modification doit rester valable sous Windows
   (Git Bash), macOS (bash 3.2, outils BSD) et Linux (GNU).
3. **SOURCE UNIQUE** — le moteur ne se corrige **qu'à sa source**. Si
   `ENGINE.manifest` existe ici, cette installation est une **copie** : y
   corriger le moteur perd le changement au prochain portage et le fait diverger
   en silence de tous les autres projets. Le manifeste nomme la source. Un
   défaut du moteur constaté ici se **signale dans `BUGS.md`**, il ne se corrige
   pas sur place.
<!-- # lint-ignore-begin : la règle 4 DOIT nommer le dépôt du moteur — c'est son adresse de remontée, pas une dépendance au projet hôte. -->
4. **REMONTÉE** — tout défaut, échec, erreur ou comportement inattendu **du
   moteur** (pas du projet) ouvre une **issue GitHub sur MicheHak/skill_agent_harness-**, tout
   de suite, avant même de chercher à le corriger. `BUGS.md` porte la dette du
   PROJET ; l'issue porte le défaut DU MOTEUR — les deux ne se remplacent pas.
   C'est ce qui referme la boucle : chaque campagne, sur n'importe quel projet,
   améliore le moteur de la suivante.
<!-- # lint-ignore-end -->

Vérifiées mécaniquement par `./@@HARNESS@@/lint.sh`, joué par le banc (qui
échoue) et par le préflight (qui prévient). Une exception se déclare en clair
entre `# lint-ignore-begin : <raison>` et `# lint-ignore-end`.

**Après toute modification du moteur : `./@@HARNESS@@/selftest.sh`.**

## Les fichiers

| Fichier | Rôle | Qui écrit |
|---|---|---|
| `SPEC.md` | l'objectif GELÉ et ses critères d'acceptation | personne (empreinte vérifiée) |
| `TODO.md` | les tâches, ordonnées, à cocher | l'agent (coche, ajoute — ne supprime jamais) |
| `PROGRESS.md` | journal de bord, une ligne par tour | l'agent |
| `DECISIONS.md` | décisions d'architecture prises en route | l'agent |
| `BUGS.md` | défauts hors tâche + reste-à-faire humain | l'agent, et la boucle pour les sauvetages |
| `status.txt` | `IN_PROGRESS` ou `COMPLETE` (revendication, vérifiée par la boucle) | l'agent |
| `prompt.md` | la consigne envoyée à chaque tour | personne |
| `project.sh` | tout ce que le moteur sait du projet hôte | personne |
| `loop.sh`, `digest.py`, `init.sh` | le moteur — **ne nomme aucun projet** | personne |
| `lint.sh` | fait respecter les deux règles absolues | personne |
| `fake-agent.sh`, `selftest.sh`, `monitor-test.js` | banc de validation, sans quota | personne |
| `logs/` | traces de chaque tour (hors git) | la boucle |

## Lancer

```bash
./@@HARNESS@@/loop.sh --check      # préflight seul
./@@HARNESS@@/loop.sh --rescue     # sauver le travail d'une session coupée, SANS quota
./@@HARNESS@@/loop.sh              # la campagne
MAX_TURNS=3 MAX_TOKENS=500000 MAX_WALL_MINUTES=90 ./@@HARNESS@@/loop.sh
AGENT_BIN=codex AGENT_PROVIDER=codex COLLAB_MODE=cross-review ./@@HARNESS@@/loop.sh   # Codex écrit, Claude examine
AGENT_BIN=claude AGENT_PROVIDER=claude COLLAB_MODE=cross-review ./@@HARNESS@@/loop.sh # Claude écrit, Codex examine
COLLAB_MODE=dual-review ./@@HARNESS@@/loop.sh # les deux examinent chaque livraison
```

## Ce que cette campagne doit savoir

<!-- Les pièges propres à CE projet que l'agent doit connaître et qui ne sont
     pas déjà dans le CLAUDE.md de la racine. Garder court : PROJECT_NOTES
     (project.sh) est le canal qui les injecte dans chaque tour. -->

## Journal des sessions

<!-- Une entrée par session lancée : ce qui a marché, ce qui a coûté un tour
     perdu, ce qu'on a durci en conséquence. C'est ce qui rend la campagne
     suivante moins chère. -->
