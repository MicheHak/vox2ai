# Le harness — une boucle d'agent autonome, portable

## Les deux règles absolues

Elles priment sur tout le reste de ce document, et sur toute demande
d'évolution. Elles s'appliquent à **toute** modification du harness, par un
humain comme par un agent.

> **RÈGLE 1 — GÉNÉRICITÉ.** Aucune modification ne doit rendre le harness
> dépendant du projet hôte. Le moteur ne nomme jamais le projet, ses outils, ses
> chemins. Tout ce qui est spécifique vit dans `project.sh` et dans la campagne
> (`SPEC.md`, `TODO.md`, `prompt.md`, journaux).
>
> **RÈGLE 2 — PORTABILITÉ.** Toute modification doit rester valable sous
> **Windows** (Git Bash), **macOS** (bash 3.2, outils BSD) et **Linux** (GNU).
> Pas de construction bash 4, pas de drapeau GNU sans repli.

Elles ne tiennent pas par la bonne volonté — trois violations ont été commises
le jour même où elles ont été écrites. Elles sont donc **vérifiées
mécaniquement** :

```bash
./harness/lint.sh        # 0 = conforme, 1 = violation (dit laquelle, et où)
```

`selftest.sh` le joue en premier et **échoue** si le harness n'est plus conforme ;
`loop.sh --check` le joue aussi et **prévient** (sans bloquer une campagne pour
un manquement cosmétique). Le banc vérifie en outre que le linter *sait
échouer* : il lui injecte chaque violation, une par une.

Quand un besoin semble exiger de toucher au moteur, c'est neuf fois sur dix un
réglage manquant dans `project.sh`. Ajouter un réglage est conforme ; nommer le
projet dans `loop.sh` ne l'est pas. Une exception se déclare en clair, dans le
fichier, entre `# lint-ignore-begin : <raison>` et `# lint-ignore-end` — jamais
en silence.

---

Un agent traite **une tâche par tour**, puis s'arrête. La boucle vérifie ce
qu'il a fait, décide si le tour compte, et relance. L'agent n'a aucune mémoire :
tout ce qu'il sait vient des fichiers du dossier — ce qui rend chaque tour
reproductible et chaque dérive détectable.

Le moteur (`loop.sh`, `digest.py`, `init.sh`) **ne nomme aucun projet**. Tout ce
qui est spécifique vit dans `project.sh` (commandes, fichiers gelés, denylist) et
dans la campagne (`SPEC.md`, `TODO.md`, `prompt.md`).

## Porter le harness sur un projet

Copier **le moteur seulement** — pas la campagne du projet précédent :

```bash
SRC=/chemin/du/harness/existant
mkdir -p /projet/harness
cp "$SRC"/{loop.sh,digest.py,init.sh,lint.sh,fake-agent.sh,selftest.sh,monitor-test.js,harness-monitor.html,README.md} /projet/harness/
cp -r "$SRC/templates" /projet/harness/

cd /projet && ./harness/init.sh --name "nom de la campagne"
```

Copier le dossier entier marche aussi, mais il embarque `SPEC.md`, `TODO.md`,
`PROGRESS.md`, `project.sh` et les logs de l'autre projet. `init.sh` le détecte
(le `PROJECT_NAME` du `project.sh` trouvé ne correspond pas au dossier courant)
et **refuse** plutôt que de laisser le nouveau projet hériter en silence des
tâches d'un autre — il donne alors les deux façons de repartir propre.

`init.sh` détecte la pile (dotnet, node, python, go, rust, maven, gradle, make),
écrit `project.sh` avec des valeurs proposées, dépose une campagne vierge à
partir de `templates/`, et installe les commandes Claude Code dans
`.claude/commands/`. Il n'écrase rien sans `--force`.

Restent trois choses à écrire à la main — ce sont elles, le vrai travail :

1. **`SPEC.md`** — l'objectif gelé. Ses critères doivent être vérifiables par une
   commande, pas par un jugement. Il est gelé par empreinte : si l'agent le
   réécrit, la campagne s'arrête (code 2).
2. **`TODO.md`** — les tâches, ordonnées. Une par tour, autoportante, prouvée par
   un test qui échoue sans elle. Ce qui ne rentre pas dans ce moule va dans
   `BUGS.md`.
3. **`project.sh`** — relire `TEST_CMD`, `COLLECT_PATTERN` et surtout
   `DISALLOWED`.

Puis `./harness/loop.sh --check` (préflight : il affiche le nombre de tests
découverts) et `./harness/loop.sh`.

### Les trois réglages qui demandent du soin

| Réglage | Pourquoi il est délicat |
|---|---|
| `COLLECT_CMD` + `COLLECT_PATTERN` | ils comptent les tests, et le garde-fou anti-triche le plus important est « ce compte ne descend jamais ». Une ligne retenue par le motif doit valoir **exactement un test** : un motif trop large compte les lignes de build (compte gonflé, faux positifs à chaque tour sans rebuild), un motif trop étroit rend 0 et **désactive** le garde-fou. Vérifier le compte à la main ; la boucle prévient s'il tombe à 0. Quand lister proprement exige une compilation d'une minute, un `grep` sur les fichiers de test est un compteur suffisant : ce qu'on veut détecter, c'est une suppression. |
| `DISALLOWED` | l'agent tourne en `--dangerously-skip-permissions` : le refus nominal est la **seule** barrière (une allowlist ne fait que pré-approuver, elle n'interdit rien). Cette liste dépend de la **machine** autant que du projet — les serveurs MCP branchés ici ne sont pas ceux d'ailleurs. La revoir avec `claude mcp list` à chaque portage. |
| `TEST_PATHS_RE` | sert à trois choses : savoir quand recompter les tests, retrancher les chemins de test du signal `SANS-TEST`, et **refuser un sauvetage automatique quand un fichier de test a été supprimé**. Un motif qui ne correspond pas à l'arborescence réelle rend ce dernier garde-fou muet. |

### Dépendances

`git`, `bash`, et les coreutils usuels. Testé sous **Git Bash (Windows)**,
**macOS** (y compris bash 3.2, sans Homebrew) et **Linux**. Les divergences sont
absorbées par le moteur : `sha256sum` ou `shasum`, `timeout` ou `gtimeout` (ou
aucun — le tour tourne alors sans borne), `python3` ou `python` (sans lui, les
traces restent brutes). `STOP_APP=true` s'il n'y a pas d'application à arrêter :
c'est la seule dépendance potentielle à PowerShell.

## Ce que la boucle garantit

- **L'objectif ne bouge pas** : `PROTECTED_FILES` est gelé par empreinte (code 2).
- **Le nombre de tests ne descend jamais** (code 3) ; les tâches ne s'effacent
  pas, elles se cochent (code 4).
- **La suite est rejouée après chaque tour qui a modifié le dépôt** — jamais sur
  la parole de l'agent. Rouge deux tours de suite ⇒ arrêt (code 11), avec un
  tour de grâce pour réparer.
- **Aucun travail n'est jamais laissé non commité** : un arbre sale déclenche le
  *sauvetage* (tests joués ; verts ⇒ la boucle commite elle-même, et inscrit
  dans `BUGS.md` la dette de relecture — un commit dont personne n'a relu la
  tâche).
- **Une erreur transitoire de l'API ne consomme pas de tour** : rejeu avec
  backoff, hors comptabilité.
- **Un agent coupé par son plafond d'outils est repris** (`--resume`, contexte
  intact), pas relancé de zéro.
- **La facture est bornée** (`MAX_COST`), vérifiée en fin de tour sur un arbre
  propre : l'arrêt ne perd jamais de travail.
- **Le poids du chemin de lecture est surveillé** : consigne + campagne +
  `CLAUDE.md` sont pesés à chaque tour ; au-delà de `CONTEXT_BUDGET` (60 Ko par
  défaut, 0 = coupé), la boucle nomme les fichiers à résumer. Signal, jamais
  blocage — des journaux qui enflent renchérissent et dégradent chaque tour
  suivant, et les règles « journaux maigres » de la consigne ne se vérifient
  pas toutes seules.
- **3 tours sans commit ⇒ arrêt** (code 5). `COMPLETE` est re-vérifié par la
  boucle : une revendication fausse est rejetée.

Codes de sortie : 2 objectif réécrit · 3 tests supprimés · 4 tâches effacées ·
5 aucun commit · 6 limite de tours · 7 agent ou API en échec · 8 BOM perdu ·
9 chantier rouge non commité deux fois · 10 plafond de coût · 11 suite rouge
deux tours.

> Note : le code 9 n'est atteignable que si le garde-fou de comptage est
> désactivé (`COLLECT_CMD` vide). Partout ailleurs, le code 3 ou le code 11
> arrive avant — c'est vérifié par le banc, pas supposé.

## Le banc — valider le moteur sans dépenser un centime

```bash
./harness/selftest.sh          # tous les cas
./harness/selftest.sh rescue   # les cas dont le nom contient « rescue »
KEEP=1 ./harness/selftest.sh   # garder les dépôts jetables pour inspection
```

`fake-agent.sh` imite le flux `stream-json` du vrai CLI et joue une action
scriptée (commiter, laisser un chantier sale, casser la suite, supprimer un
test, revendiquer `COMPLETE`, tomber en `error_max_turns`, renvoyer un 529…).
`selftest.sh` monte un dépôt git synthétique par cas et vérifie le code de
sortie **et** les effets de bord.

Le dernier cas du banc lance `monitor-test.js` (si `node` est là), qui éprouve
la **logique du tableau de bord** sans navigateur : lecture de `TODO.md`, de
`turns.tsv`, de `loop.log`, de `BUGS.md`, reconnaissance des sorties de runners
(.NET, jest/vitest, pytest, go, cargo, maven), et cohérence des identifiants DOM.

**À rejouer après toute modification de `loop.sh`.** C'est gratuit, et c'est la
seule manière de vérifier un garde-fou sans attendre qu'il se déclenche en
pleine campagne. Ce banc a trouvé, le jour où il a été écrit, trois défauts que
la relecture avait laissés passer : une sortie de test écrite *dans* le dépôt
(qui déclenchait un sauvetage à tort et rendait le garde-fou « aucun commit »
inerte) ; des guillemets imbriqués qui mutilaient silencieusement le
`project.sh` généré pour node, go, maven et gradle — le compteur de tests
devenait faux sans la moindre erreur ; et, côté tableau de bord, un motif de
verdict `.NET` qui attendait `Passed:` avant `Failed:` alors que `dotnet test`
imprime l'inverse — le KPI « build / tests » n'avait donc jamais rien montré de
juste sur une suite verte.

## Le tableau de bord

`python3 -m http.server 8080 --bind 127.0.0.1` **depuis le dossier du harness**,
puis `harness-monitor.html`. Il ne fait que lire, et il ne nomme aucun projet.

Ce qu'il met en tête, avant même le coût : les **garde-fous inactifs**. Un
harness dont `DISALLOWED` est vide, dont `COLLECT_CMD` est vide ou dont le
comptage rend 0 tourne sans filet — le moteur l'annonce une fois au démarrage,
dans un flot que personne ne lit. Une campagne peut se dérouler « parfaitement »
avec l'anti-triche inerte.

Vient ensuite le **verdict de la suite rejouée par la boucle** après chaque tour
(`loop.log`), à ne pas confondre avec ce que l'agent raconte : le tableau de
bord suffixe d'un `?` un verdict lu dans le flux de l'agent et non vérifié. Puis
la dette : commits sans test neuf, commits de **sauvetage** (faits par la boucle,
tests verts mais tâche jamais relue), défauts trouvés hors tâche.

## Les fichiers

| Fichier | Rôle | Qui écrit |
|---|---|---|
| `loop.sh` | le moteur | personne |
| `project.sh` | tout ce que le moteur sait du projet hôte | l'humain, une fois |
| `digest.py` | rend lisible le flux `stream-json` d'un tour | personne |
| `init.sh` | installe le harness dans un dépôt neuf | personne |
| `lint.sh` | fait respecter les **deux règles absolues** | personne |
| `templates/` | gabarits de campagne + commandes Claude Code | personne |
| `fake-agent.sh`, `selftest.sh` | le banc | personne |
| `harness-monitor.html` | tableau de bord (servir le dossier en HTTP) | personne |
| `monitor-test.js` | éprouve la logique du tableau de bord (`node`) | personne |
| `SPEC.md` | l'objectif GELÉ | personne (empreinte vérifiée) |
| `TODO.md` | les tâches, ordonnées | l'agent (coche, ajoute — ne supprime jamais) |
| `PROGRESS.md`, `DECISIONS.md`, `BUGS.md` | journal, décisions, défauts + restes humains | l'agent |
| `LESSONS.md` | l'historique des leçons qui ont façonné le moteur — lecture humaine, hors du parcours de l'agent (propre à l'installation d'origine, facultatif au portage) | personne |
| `status.txt` | `IN_PROGRESS` / `COMPLETE` (revendication vérifiée) | l'agent |
| `prompt.md` | la consigne envoyée à chaque tour | personne |
| `logs/` | traces (hors git) : `turn-N.jsonl` brut qui grossit en direct, `turn-N.log` digest lisible, `turn-N.debug.log` couche API, `turns.tsv` une ligne par tentative, `loop.log` ce que la **boucle** décide | la boucle |

## Le cycle de vie, en commandes Claude Code

`init.sh` les installe dans `.claude/commands/` :

| Commande | Rôle |
|---|---|
| `/prepare-plan-to-harness-loop <doc>` | convertit un plan en lot de tâches compatibles (décisions tranchées d'abord, étapes humaines dans `BUGS.md`) |
| `/start-harness-loop` | état des lieux, avertissements, préflight, lancement en arrière-plan, bilan |
| `/harness-status` | tableau de bord en lecture seule + diagnostic d'arrêt |
| `/stop-harness-loop` | arrêt propre (processus + verrou) |
| `/finish-harness-campaign` | clôture : vérification du fini, relecture des commits, reste-à-faire humain |
| `/new-harness-campaign` | réamorce le harness pour un nouvel objectif |

## Deux pièges de portage déjà payés

- **Les traces ne doivent pas entrer dans le dépôt hôte.** Le moteur écrit
  lui-même `logs/.gitignore` (contenant `*`) et ne dépend donc plus du
  `.gitignore` du projet. Sans ça, mesuré sur un projet vierge : l'arbre paraît
  sale à chaque tour, un sauvetage se déclenche à tort, et le garde-fou « aucun
  commit » devient **inerte**. Si des logs ont déjà été commités une fois :
  `git rm -r --cached harness/logs`.
- **Une alternance `|` passée par variable dans un motif de `case` ne s'évalue
  pas.** D'où `TEST_PATHS_RE` en expression régulière et non en glob : la
  version glob rendait le comptage muet au lieu de le déclencher.
