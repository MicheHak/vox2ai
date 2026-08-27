# Le harness — une boucle d'agent autonome, portable

## Les trois règles absolues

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
>
> **RÈGLE 3 — SOURCE UNIQUE.** Le moteur ne se corrige **qu'à sa source**. Une
> installation qui porte un `ENGINE.manifest` est une **copie** : un changement
> qui y est fait se perd au prochain portage et diverge en silence de tous les
> autres projets. Le manifeste nomme la source. Un défaut constaté dans une
> copie se **signale** (`BUGS.md`), il ne s'y corrige pas.

Elles ne tiennent pas par la bonne volonté — trois violations ont été commises
le jour même où les deux premières ont été écrites, et la troisième est née
d'une correction faite dans un projet, portée à la main, puis oubliée avant
d'être commitée : le clone suivant reproduisait le bug à l'identique. Elles sont
donc **vérifiées mécaniquement** :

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

### 1. Exporter un kit — `init.sh --export`

```bash
./harness/init.sh --export /chemin/du/kit
```

C'est **la** façon de sortir le moteur d'ici. Le kit contient `loop.sh`,
`digest.py`, `init.sh`, `lint.sh`, `fake-agent.sh`, `selftest.sh`,
`monitor-test.js`, `harness-monitor.html`, `README.md`, `PORTAGE.md`, `VERSION`,
`templates/` et `ci/` — bits exécutables posés, version tamponnée du sha court
du commit source. Il ne contient **jamais** `SPEC.md`, `TODO.md`, `PROGRESS.md`,
`DECISIONS.md`, `BUGS.md`, `CLAUDE.md`, `prompt.md`, `project.sh`, `status.txt`,
`LESSONS.md` ni `logs/`.

La même commande a **deux usages**, et dit lequel elle vient de traiter :

| La cible… | Ce qu'il fait |
|---|---|
| est vierge | **kit neuf** : le moteur seul, aucune campagne |
| contient déjà un harness | **mise à jour** : remplace les fichiers du moteur, ne touche **jamais** `project.sh`, la campagne ni `logs/` |

Le second usage est le chemin de mise à jour d'un projet déjà branché — là où
un re-copier-coller du dossier écraserait ses réglages et sa campagne. Il se
lance **depuis le kit**, jamais depuis le harness à mettre à jour (`--export`
refuse d'écrire sur sa propre source, ou dans un sous-dossier de celle-ci) :

```bash
bash /chemin/du/kit/init.sh --export /projet/harness
```

### 2. Installer dans le projet d'accueil

```bash
mkdir -p /projet/harness && cp -r /chemin/du/kit/. /projet/harness/
cd /projet && ./harness/init.sh --name "nom de la campagne"
```

Copier le dossier entier au lieu d'un kit marche aussi, mais il embarque
`SPEC.md`, `TODO.md`, `PROGRESS.md`, `project.sh` et les logs de l'autre projet.
`init.sh` le détecte (le `PROJECT_NAME` du `project.sh` trouvé ne correspond pas
au dossier courant) et **refuse** plutôt que de laisser le nouveau projet
hériter en silence des tâches d'un autre — il donne alors les façons de repartir
propre. C'est ce qui a réellement coûté une demi-heure de rétro-ingénierie sur
un portage : `PROTECTED_FILES` pointait un document qui n'existait pas dans le
dépôt d'accueil, et le préflight refusait de démarrer sur ce seul motif.

`init.sh` détecte la pile (dotnet, node, python, go, rust, maven, gradle, make,
**flutter**, **dart**, **php**), écrit `project.sh` avec des valeurs proposées,
dépose une campagne vierge à partir de `templates/`, et installe les commandes
Claude Code dans `.claude/commands/` — un dossier que la plupart des dépôts
n'ont pas, et sans lequel aucune des six commandes n'existe. Il n'écrase rien
sans `--force`.

Il cherche aussi, **dans les sous-dossiers et à toute profondeur**, les
signatures d'autres piles (`apps/api/package.json`, `apps/mobile/pubspec.yaml`…)
et écrit son avertissement dans le `project.sh` généré **et** dans sa sortie
finale, composition à l'appui. Voir *Le piège du dépôt polyglotte*, plus bas.

### 3. Dérouler `PORTAGE.md`

`PORTAGE.md` est le mode d'emploi d'intégration, écrit comme un **prompt à
donner tel quel** à un agent dans le projet d'accueil : garde-fou anti-double-
intégration, purge, réglage de `project.sh` avec obligation de preuve pour
chacun, chasse à la seconde suite, `CLAUDE.md` réécrit, les trois vérifications,
les questions à poser à l'humain, et un rapport final des garde-fous actifs et
inactifs.

Restent trois choses à écrire à la main — ce sont elles, le vrai travail :

1. **`SPEC.md`** — l'objectif gelé. Ses critères doivent être vérifiables par une
   commande, pas par un jugement. Il est gelé par empreinte : si l'agent le
   réécrit, la campagne s'arrête (code 2).
2. **`TODO.md`** — les tâches, ordonnées. Une par tour, autoportante, prouvée par
   un test qui échoue sans elle. Ce qui ne rentre pas dans ce moule va dans
   `BUGS.md`.
3. **`project.sh`** — relire `TEST_CMD`, `COLLECT_PATTERN` et surtout
   `DISALLOWED`.

Puis `./harness/loop.sh --check` (préflight : il affiche la **version du moteur**
et le nombre de tests découverts) et `./harness/loop.sh`.

> **La version.** `VERSION` est un semver bumpé à la main, affiché par `init.sh`
> et par `loop.sh --check`. Exporté depuis un dépôt git, le kit y joint le sha
> court du commit source (`1.0.0+g1a2b3c4`, suffixé `.sale` si la source avait
> des modifications non commitées) : six mois plus tard, c'est la seule façon de
> savoir quel moteur tourne dans un projet donné, et si un garde-fou lu ailleurs
> existe bien sur place.

### Les trois réglages qui demandent du soin

| Réglage | Pourquoi il est délicat |
|---|---|
| `COLLECT_CMD` + `COLLECT_PATTERN` | ils comptent les tests, et le garde-fou anti-triche le plus important est « ce compte ne descend jamais ». Une ligne retenue par le motif doit valoir **exactement un test** : un motif trop large compte les lignes de build (compte gonflé, faux positifs à chaque tour sans rebuild), un motif trop étroit rend 0 et **désactive** le garde-fou. Vérifier le compte à la main ; la boucle prévient s'il tombe à 0. Quand lister proprement exige une compilation d'une minute, un `grep` sur les fichiers de test est un compteur suffisant : ce qu'on veut détecter, c'est une suppression. |
| `DISALLOWED` | l'agent tourne en `--dangerously-skip-permissions` : le refus nominal est la **seule** barrière (une allowlist ne fait que pré-approuver, elle n'interdit rien). Cette liste dépend de la **machine** autant que du projet — les serveurs MCP branchés ici ne sont pas ceux d'ailleurs. La revoir avec `claude mcp list` à chaque portage. |
| `TEST_PATHS_RE` | sert à trois choses : savoir quand recompter les tests, retrancher les chemins de test du signal `SANS-TEST`, et **refuser un sauvetage automatique quand un fichier de test a été supprimé**. Un motif qui ne correspond pas à l'arborescence réelle rend ce dernier garde-fou muet. |

Un quatrième, moins délicat mais plus cher : **`MODEL`**. Laissé vide, c'est le
défaut du CLI qui décide — un choix que personne n'a fait, alors que c'est le
premier levier de coût d'une campagne (mesuré : 5,9 $ le tour sur le modèle le
plus capable, sur des dizaines de tours). `init.sh` l'écrit désormais dans le
`project.sh` généré, à côté des autres réglages : le régler là plutôt qu'à
chaque lancement évite qu'une session lancée à la hâte reparte sur autre chose
que les précédentes.

### Le piège du dépôt polyglotte

Le harness n'a **qu'un** `TEST_CMD`. Sur un dépôt qui héberge deux suites — un
`flutter test` et un `mocha`, un `dotnet test` et un `pytest` — un `TEST_CMD`
mono-suite valide des tours qui cassent l'autre moitié du dépôt, **en silence** :
la boucle ne joue que ce qu'on lui a donné, et rien ne lui dit qu'il manque
quelque chose. C'est le défaut de portage le plus grave, et il est générique.

`init.sh` le signale désormais. La parade est de **composer** :

```bash
TEST_CMD="<suite 1> && ( cd <chemin> && <suite 2> )"
COLLECT_CMD="{ <collect 1> ; <collect 2> ; }"
TEST_PATHS_RE="<motif 1>|<motif 2>"
CODE_PATHS_RE="<motif 1>|<motif 2>"
```

Le `&&` chaîne les codes de sortie : rouge d'un côté ou de l'autre, `TEST_CMD`
rougit. `COLLECT_PATTERN`, lui, doit retenir **une ligne par test des deux
sorties** — un motif calibré sur la première suite peut ne rien retenir de la
seconde, et le compte serait celui d'une seule. `loop.sh --check` l'affiche : il
doit valoir la **somme**. Le banc éprouve les trois points (`selftest.sh
polyglotte`), et son dernier cas montre le défaut lui-même : le même dépôt avec
un `TEST_CMD` mono-suite laisse passer la régression sans un mot.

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
  propre : l'arrêt ne perd jamais de travail. Une revendication `COMPLETE` se
  certifie AVANT cet arrêt — la vérification ne coûte aucun token, et sortir en
  code 10 sur une campagne finie obligeait à repayer une session pour rien.
- **Une vérification rouge se rejoue une fois** (`VERIFY_RETRIES`, défaut 1,
  0 = coupé) : un flake d'environnement (worker zombie, verrou résiduel) ne
  survit pas à deux runs, une vraie régression échoue les deux. Le « rouge
  puis vert » est signalé (tag `FLAKE`, supervision + `turns.tsv`) — c'est un
  signal de santé de la suite. Avant chaque run : `STOP_APP` puis
  `project_preverify()` de `project.sh`, les crochets d'assainissement du
  projet (best-effort).
- **`--archive-done`** déplace les lots (`## `) intégralement cochés de
  `TODO.md` vers `TODO-archive.md` — chaque tour repaie la lecture du TODO, et
  les cases cochées d'une campagne enchaînée sont de l'histoire. Entre deux
  sessions seulement (le verrou l'interdit pendant), et jamais au prix d'une
  case perdue (total vérifié avant écriture).
- **Le poids du chemin de lecture est surveillé** : consigne + campagne
  (`SPEC`, `PROGRESS`, `DECISIONS`, `TODO`) + `CLAUDE.md` sont pesés à chaque
  tour ; au-delà de `CONTEXT_BUDGET` (60 Ko par défaut, 0 = coupé), la boucle
  nomme les fichiers à résumer. Signal, jamais blocage — des journaux qui
  enflent renchérissent et dégradent chaque tour suivant, et les règles
  « journaux maigres » de la consigne ne se vérifient pas toutes seules.
  `DECISIONS.md` en fait partie depuis la v1.5.0 : la consigne ne l'impose pas
  explicitement, mais un fichier dont la raison d'être est « qu'un tour suivant
  ne défasse pas un choix délibéré » n'a d'effet que relu — mesuré à 45 Ko sur
  une campagne de 39 tours, plus lourd que `TODO.md`, et jusque-là invisible.
- **3 tours sans commit ⇒ arrêt** (code 5). `COMPLETE` est re-vérifié par la
  boucle : une revendication fausse est rejetée.
- **La publication est refusée mécaniquement** : `DISALLOWED_PATTERNS`
  (motifs à espaces séparés par `|`, ex. `Bash(git push:*)`) complète
  `DISALLOWED` — la consigne interdit de publier, la denylist le REFUSE.
- **Chaque tour connaît sa tâche** : l'identifiant part dans `turns.tsv`
  (`task=B08` — coût par tâche, mapping exact du tableau de bord), et un tag
  `[model:…]` sur la ligne de tâche choisit le modèle de CE tour — les tâches
  mécaniques ne paient pas le tarif des tâches dures.
- **Quota épuisé ≠ plantage** : un 429 / « usage limit » sur le stderr du tour
  déclenche des attentes longues (`QUOTA_RETRY_WAIT`, 30 min ×
  `QUOTA_RETRY_MAX` 12) au lieu du code 7 — la fenêtre se rouvre toute seule,
  la session de nuit survit. La détection est INDÉPENDANTE de `TRANSIENT_RE`
  (un libellé sans code HTTP compte aussi), l'attente est tracée dans
  `turns.tsv` (`QUOTA`), et elle ne prélève RIEN sur le budget de rejeu des
  erreurs transitoires — celui-ci a son propre compteur.
- **Un comptage de tests en BAISSE se rejoue avant le verdict** : le run de
  découverte d'un vrai projet se tronque sous charge (suite verte, aucun test
  supprimé, et pourtant un arrêt code 3). Le meilleur de deux comptages fait
  foi ; une vraie suppression échoue aux deux.
- **Le préflight repère un `SPEC.md` d'une campagne précédente** (le TODO
  nomme sa campagne « … », le SPEC doit la nommer aussi) — vécu : une campagne
  entière jouée avec l'objectif gelé de la précédente.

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

### En intégration continue

Le harness a vocation à vivre dans son propre dépôt. La seule garantie que le
moteur marche encore, c'est qu'un humain pense à lancer le banc — autant ne pas
en dépendre. Le kit livre `ci/github-actions.yml` : sur `push` et
`pull_request`, `ubuntu-latest`, node et python installés, il joue `./lint.sh`
puis `./selftest.sh`.

**Il doit être déplacé en `.github/workflows/` à la racine du dépôt DU
HARNESS** — une Action ne se déclenche pas depuis un sous-dossier, laissé dans
`ci/` le fichier est un gabarit inerte :

```bash
mkdir -p .github/workflows && git mv ci/github-actions.yml .github/workflows/harness.yml
```

Il n'a **rien à faire** dans le `.github/` d'un projet hôte : il éprouve le
moteur, pas le projet. Si le moteur y vit dans un sous-dossier plutôt qu'à la
racine, ajouter un `working-directory` (le fichier dit où).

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

Trois rubans, trois axes. **Durée par tour** et **coût par tour** racontent la
session ; la **frise des tickets** raconte la campagne : une case par tâche,
dans l'ordre de `TODO.md`, verte si faite, ambre sur celle du tour, **grise
tant qu'elle attend**. Les rubans du haut portent bien un prévisionnel gris,
mais ses barres sont des *tours* estimés et anonymes — elles disent « il reste
sans doute douze tours », jamais *ce qu'il reste à faire*. La frise répond à
l'autre question, sans dérouler l'onglet des lots : les lots y sont séparés
d'un écart, l'infobulle donne l'identifiant et le libellé, et la vue se
recentre toute seule sur la case ambre. Elle lit **aussi `TODO-archive.md`** :
sans cela, `--archive-done` faisait reculer l'avancement affiché, effondrait
le rythme observé et doublait le prévisionnel — les tâches sorties de
`TODO.md` restent des tâches faites.

Les cinq vues — lots, revue humaine, direct, outils, supervision — sont des
**onglets** : une seule à l'écran, sur toute la hauteur. En grille, chacune
défilait dans sa boîte et le flux était plafonné à 46 vh, qu'il fallait aller
chercher en bas de page. L'onglet choisi survit au poll et au rechargement.

Le KPI **« contexte de l'agent »** donne l'occupation de SA fenêtre pendant son
tour, lue sur le dernier message de son flux (les trois compteurs d'entrée
décrivent le même prompt ; le `usage` du `result`, lui, est un cumul sur tout le
tour et ne vaut rien comme jauge). Il vire à l'ambre à 70 %, au rouge à 90 % :
un tour qui approche du plafond va se faire compacter, et le signal utile —
« la tâche était trop grosse » — n'apparaît nulle part ailleurs.

Le pourcentage n'est affiché que si le modèle annoncé par le reçu `init` porte
le suffixe `[1m]` (⇒ 1 M) ; **sinon on affiche le nombre de jetons, sans ratio**.
Rien d'autre dans le flux ne dit la fenêtre d'un modèle, et la supposer mène à
des chiffres faux : mesuré sur 40 tours réels, un modèle sans suffixe a atteint
**235 069 jetons**, soit 117 % d'une borne à 200 k qu'on avait crue sûre.

Le KPI « tour » affiche **`T3 / 8`** — le tour courant sur le plafond demandé à
la session (lu dans l'en-tête de tour de `loop.log`) : sans le second nombre, on
ne sait pas s'il reste un tour ou trente. Et quand le verrou disparaît, un
**voile central** annonce la fin — `FINI` si la campagne est terminée, sinon
`SESSION FINIE` avec le motif d'arrêt réel. C'est le seul élément modal, parce
que c'est le seul moment où il n'y a plus rien à surveiller : autrement, une
boucle qui a rendu la main ressemble trait pour trait à un agent qui réfléchit.

Les KPI de coût et les frises lisent **tout** `logs/turns.tsv`, qui n'est pas
remis à zéro par une nouvelle campagne (le moteur possède `logs/`, hors git).
Pour repartir d'un compteur propre, archiver le fichier entre deux sessions :
`mv logs/turns.tsv logs/turns-<campagne>.tsv`.

## Les fichiers

| Fichier | Rôle | Qui écrit |
|---|---|---|
| `loop.sh` | le moteur | personne |
| `project.sh` | tout ce que le moteur sait du projet hôte | l'humain, une fois |
| `digest.py` | rend lisible le flux `stream-json` d'un tour | personne |
| `init.sh` | installe le harness dans un dépôt neuf, et **exporte** le moteur (`--export`) | personne |
| `lint.sh` | fait respecter les **deux règles absolues** | personne |
| `VERSION` | la version du moteur (semver, bumpée à la main ; `--export` y joint le sha du commit source) | l'humain, à chaque évolution |
| `PORTAGE.md` | le mode d'emploi d'intégration, écrit comme un prompt pour un agent | personne |
| `ci/github-actions.yml` | le banc en CI — **à déplacer en `.github/workflows/`** dans le dépôt du harness | personne |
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
