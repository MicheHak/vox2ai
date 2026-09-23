# harness/ — pilotage de la campagne « onboarding » (plan 31, 13/09/2026)

Ce dossier pilote l'exécution en boucle autonome des lots **S, L, R, O, Z** de
`windows/docs/PLAN-31-ONBOARDING.md` (§2 : décisions GELÉES, qui priment
sur tout ; §4 : ce qui a été ÉCARTÉ, ne pas y revenir ; §5 : points durs ; §7 : ce
que le plan ne fait pas). Les maquettes font foi sur le rendu :
`windows/docs/maquettes/onboarding/`. Il est
volontairement **hors** de l'arborescence §4.1 de la spec : c'est de
l'outillage de campagne, pas du produit — à retirer une fois la campagne finie.

> **Le mode d'emploi du MOTEUR est dans `README.md`** : portage sur un autre
> projet, réglages délicats, invariants, codes de sortie, banc de validation.
> L'**historique des leçons** qui ont façonné le moteur (mesures, incidents,
> pourquoi chaque garde-fou existe) est archivé dans `LESSONS.md` — lecture
> humaine, à relire avant de « simplifier » quoi que ce soit.
> Ce fichier-ci ne garde que ce qui est propre à VoxLocal et à cette campagne,
> et il est **relu par l'agent à chaque tour : le garder maigre**.

## ⚠ Les quatre règles absolues — avant toute modification du harness

1. **GÉNÉRICITÉ** — aucune modification ne doit rendre le harness dépendant du
   projet. Le moteur (`loop.sh`, `digest.py`) et les gabarits ne nomment jamais
   VoxLocal, ni `dotnet`, ni un chemin du dépôt. Tout ce qui est spécifique va
   dans `project.sh` (`TEST_CMD`, `BUILD_CMD`, `PROJECT_NOTES`, `FINISH_HINT`,
   `PROTECTED_FILES`, `BOM_REQUIRED_FILES`…) ou dans la campagne.
2. **PORTABILITÉ** — toute modification doit rester valable sous Windows
   (Git Bash), macOS (bash 3.2, outils BSD) et Linux (GNU).
3. **LE MOTEUR NE SE CORRIGE QU'À SA SOURCE** — `ENGINE.manifest` est présent
   ici : cette installation est une **copie** du kit
   `MicheHak/skill_agent_harness-` (version installée dans `VERSION`). Un défaut du moteur se note
   dans `BUGS.md`, il ne se corrige pas sur place — la correction se perdrait au
   prochain portage et divergerait en silence des autres projets. Se corrige à
   la source, puis se redéploie ici par
   `bash <source>/init.sh --export <ce dépôt>/harness` (il remplace le moteur et
   laisse `project.sh`, la campagne et `logs/` intacts).
<!-- # lint-ignore-begin : la règle 4 DOIT nommer le dépôt du moteur — c'est son adresse de remontée, pas une dépendance au projet hôte. -->
4. **REMONTÉE** — tout défaut, échec, erreur ou comportement inattendu **du
   moteur** (pas du projet) ouvre une **issue GitHub sur MicheHak/skill_agent_harness-**, tout
   de suite, avant même de chercher à le corriger. `BUGS.md` porte la dette du
   PROJET ; l'issue porte le défaut DU MOTEUR — les deux ne se remplacent pas.
   C'est ce qui referme la boucle : chaque campagne, sur n'importe quel projet,
   améliore le moteur de la suivante.
<!-- # lint-ignore-end -->

Vérifiées mécaniquement par `./harness/lint.sh`, joué par le banc (qui échoue)
et par le préflight (qui prévient). Une exception se déclare en clair, dans le
fichier, entre `# lint-ignore-begin : <raison>` et `# lint-ignore-end`.

**Après toute modification du moteur : `./harness/selftest.sh`.** C'est gratuit.

## Les fichiers

| Fichier | Rôle | Qui écrit |
|---|---|---|
| `SPEC.md` | l'objectif GELÉ et ses critères d'acceptation | personne (sha vérifié) |
| `TODO.md` | les tâches, ordonnées, à cocher | l'agent (coche, ajoute — ne supprime jamais) |
| `PROGRESS.md` | journal de bord, une entrée courte par tour | l'agent |
| `DECISIONS.md` | décisions d'architecture prises en route | l'agent |
| `BUGS.md` | défauts hors tâche + reste-à-faire humain | l'agent |
| `status.txt` | `IN_PROGRESS` ou `COMPLETE` (revendication, vérifiée par la boucle) | l'agent |
| `prompt.md` | la consigne envoyée à chaque tour | personne |
| `README.md` | le mode d'emploi du **moteur** (portage, invariants, banc) | personne |
| `LESSONS.md` | l'historique des leçons du moteur — hors du parcours de l'agent | personne |
| `loop.sh` | le moteur — **ne nomme aucun projet** | personne |
| `project.sh` | tout ce que le moteur sait du projet hôte | personne |
| `init.sh` + `templates/` | installe le harness et une campagne vierge dans un dépôt neuf | personne |
| `fake-agent.sh` + `selftest.sh` | le banc : éprouve le moteur **sans consommer de quota** | personne |
| `monitor-test.js` | éprouve la logique du tableau de bord (joué par le banc) | personne |
| `digest.py` | rend lisible le flux `stream-json` d'un tour | personne |
| `harness-monitor.html` | tableau de bord (servir `harness/` en HTTP, cf. `/start-harness-loop`) | personne |
| `ENGINE.manifest` + `VERSION` | l'empreinte du moteur et sa source (règle 3) | `init.sh --export` |
| `PORTAGE.md` | la marche à suivre pour brancher le moteur sur un autre dépôt | personne |
| `logs/` | traces de chaque tour (hors git) : `turn-N.jsonl` brut **qui grossit en direct**, `turn-N.log` digest lisible, `turn-N.debug.log` couche API (retries, 529), `turns.tsv` une ligne par tentative, `loop.log` ce que la **boucle** décide | la boucle |

## Lancer

```bash
# Git Bash, depuis la racine du dépôt (ou n'importe où) :
./harness/loop.sh --check      # préflight seul (outils, tests jouables)
./harness/selftest.sh          # éprouve le MOTEUR (faux agent) — sans quota
./harness/loop.sh --rescue     # sauver le travail d'une session coupée, SANS quota
./harness/loop.sh              # la campagne
MODEL=opus ./harness/loop.sh   # avec Opus
MAX_TURNS=6 ./harness/loop.sh  # une session courte
AGENT_MAX_TURNS=100 ./harness/loop.sh  # tâche très bavarde (défaut : 80)
```

Huit commandes Claude Code pilotent ce dossier (`.claude/commands/`), dans
l'ordre du cycle de vie :

| Commande | Rôle |
|---|---|
| `/prepare-plan-to-harness-loop <plan>` | convertit un `windows/docs/PLAN-*.md` en lot compatible (décisions tranchées d'abord, étapes humaines dans `BUGS.md`, lot ajouté en fin de `TODO.md`) |
| `/start-harness-loop` | état des lieux, avertissements, préflight, lancement en arrière-plan, bilan de fin |
| `/harness-status` | tableau de bord en lecture seule + diagnostic d'arrêt |
| `/stop-harness-loop` | arrêt propre (processus + verrou) — au pire le tour en cours est perdu |
| `/finish-harness-campaign` | clôture : vérification du fini, relecture des commits par lot, reste-à-faire humain |
| `/new-harness-campaign` | réamorce le harness pour un nouvel objectif (archive git, SPEC/TODO neufs, `PROTECTED` et `prompt.md` ajustés) |
| `/harness-reset` | efface et réamorce la campagne après sauvegarde et accord explicite |
| `/harness-update` | met à jour le moteur depuis sa source en préservant la campagne |

Avec Codex, lire les procédures de ces fichiers via le `AGENTS.md` de la racine.
Les choix de fournisseur, d'examen et de budget sont documentés dans `README.md`
et configurés dans `project.sh`. Pour un lancement Codex explicite :
`AGENT_BIN=codex AGENT_PROVIDER=codex ./harness/loop.sh`.
Les modes `cross-review` et `dual-review` sont disponibles sur demande ; une mise
à jour du moteur ne lance pas de campagne.

⚠ Chaque tour **tue VoxLocal.exe** pour compiler (instance unique + verrous).
Lancer quand on ne dicte pas ; relancer l'app à la fin
(`windows/bin/Release/net8.0-windows/win-x64/VoxLocal.exe`).

## Invariants tenus par la boucle

- `harness/SPEC.md` et `windows/docs/PLAN-31-ONBOARDING.md` sont immuables (sha).
- Le nombre de tests découverts ne descend jamais.
- Le nombre de lignes-cases de `TODO.md` ne descend jamais.
- BOM UTF-8 intact sur `windows/scripts/*.ps1` et `windows/installer/VoxLocal.iss`.
- 3 tours sans commit ⇒ arrêt. `COMPLETE` ⇒ re-vérifié par la boucle.
- L'agent tourne avec un refus nominal des outils réseau/MCP (`DISALLOWED`
  dans `project.sh`) avec Claude — la denylist est la seule barrière (§7.14.4 du
  dépôt). L'adaptateur Codex utilise son sandbox : les refus Claude ne s'y
  transposent pas (voir `README.md`).
- **Aucun travail n'est jamais laissé non commité** : un arbre sale, en fin de
  tour comme au démarrage, déclenche le *sauvetage* (tests joués ; verts → la
  boucle commite elle-même, message « sauvetage … »). Rouges : le tour suivant
  a le droit de reprendre le chantier ; c'est au **deuxième** échec d'affilée
  que la campagne s'arrête (code 9).
- Une erreur transitoire de l'API (529, 429, réseau) **ne consomme pas de tour** :
  le même tour est rejoué avec backoff (30 s, 60 s, 120 s), 3 tentatives.
- Un agent coupé par son plafond d'outils est **repris** (`--resume`, contexte
  intact), pas relancé de zéro : 2 reprises au plus par tour.
- `MAX_COST=40` borne la facture d'une session (défaut : 0 = aucun plafond) :
  vérifié en fin de tour, sur un arbre propre, donc l'arrêt (code 10) ne perd
  jamais de travail.
- Le poids du chemin de lecture (consigne + campagne + `CLAUDE.md`) est pesé à
  chaque tour : au-delà de `CONTEXT_BUDGET` (60 Ko par défaut), la boucle nomme
  les fichiers à résumer — signal, jamais blocage.

## Porter ce harness ailleurs, ou le mettre à jour ici

Voir `README.md` et `PORTAGE.md`. En trois gestes : copier le dossier,
`./harness/init.sh`, remplir `SPEC.md` et `TODO.md`.

**Monter de version ici** (le moteur vit dans son propre dépôt, cf. règle 3) :

```bash
bash /c/Users/miche/Desktop/skill_agent_harness-/harness-loop/init.sh \
     --export /c/Users/miche/Desktop/SpeachToText/harness
./harness/lint.sh && ./harness/selftest.sh && ./harness/loop.sh --check
```

Il remplace le moteur seul ; `project.sh`, la campagne et `logs/` ne bougent
pas. En revanche `prompt.md` et ce fichier-ci sont à **relire à la main** : les
gabarits (`templates/`) évoluent, mais eux appartiennent au projet et ne sont
jamais écrasés. Et rejouer `./harness/selftest.sh` après **toute** modification
du moteur — c'est gratuit et c'est la seule preuve.

## À la fin de la campagne

1. Relire les commits lot par lot (`git log --oneline`, identifiants `[O4]`…).
2. Dérouler le reste-à-faire humain listé dans `BUGS.md` (relecture de la
   traduction anglaise, recette du parcours au micro réel, micro refusé par
   Windows, touche captée ailleurs, coupure de téléchargement et reprise `Range`
   réelle, rendu des sept écrans à l'œil contre les maquettes, relecture des
   tâches SANS-TEST).
3. Relancer VoxLocal, dérouler une recette rapide au micro.
4. Supprimer `harness/` (ou le garder pour une campagne future).
