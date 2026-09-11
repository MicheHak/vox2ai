# Le harness — une boucle d'agent autonome, portable

## Les quatre règles absolues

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
<!-- # lint-ignore-begin : la règle 4 DOIT nommer le dépôt du moteur — c'est son adresse de remontée, pas une dépendance au projet hôte. -->
>
> **RÈGLE 4 — REMONTÉE.** Tout défaut, échec, erreur ou comportement inattendu
> **du moteur** — pas du projet — ouvre une **issue GitHub sur MicheHak/skill_agent_harness-**,
> tout de suite, avant même de chercher à le corriger. `BUGS.md` porte la dette
> **du projet** ; l'issue porte le défaut **du moteur** : les deux ne se
> remplacent pas. C'est ce qui referme la boucle — chaque campagne, sur
> n'importe quel projet, améliore le moteur de la suivante. Un défaut corrigé
> sans issue n'existe que dans la tête de celui qui l'a vu, et le prochain
> portage le redécouvre.
<!-- # lint-ignore-end -->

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

Le moteur accepte deux fournisseurs sans changer la campagne : `AGENT_PROVIDER`
vaut `auto` (défaut), `claude` ou `codex`. En mode `auto`, le nom de
`AGENT_BIN` choisit l'adaptateur. Claude conserve son protocole
`--output-format stream-json`; Codex passe par `codex exec --json`, puis les
deux flux sont ramenés au même bilan par `digest.py`. Changer seulement le
binaire ne suffit pas : les options, la reprise et les événements terminaux des
deux CLI sont différents, et l'adaptateur est précisément la frontière qui les
traduit. L'adaptateur Codex fixe aussi `approval_policy="never"` afin qu'une
exécution autonome ne reste pas suspendue à une demande d'autorisation.

La collaboration se règle avec `COLLAB_MODE` :

- `solo` (défaut compatible) : rédaction et examen utilisent le fournisseur
  principal, dans deux contextes distincts ;
- `cross-review` : l'IA depuis laquelle l'utilisateur lance le harness rédige,
  l'autre fournisseur examine chaque tour ;
- `dual-review` : l'autre fournisseur puis le fournisseur principal examinent
  tous les deux le tour, et leurs retouches sont réunies avant correction.

Le processus ne peut pas deviner fiablement quelle interface conversationnelle
l'a lancé. La commande de lancement doit donc fixer le rôle principal avec
`AGENT_PROVIDER` et `AGENT_BIN`; `REVIEW_PROVIDER=other` choisit automatiquement
l'autre fournisseur. Exemples : depuis Codex, `AGENT_PROVIDER=codex
AGENT_BIN=codex COLLAB_MODE=cross-review`; depuis Claude, inverser les deux
premières valeurs. `CLAUDE_BIN`, `CODEX_BIN` ou `REVIEW_AGENT_BIN` permettent de
nommer un exécutable installé ailleurs. Un mode croisé sans second CLI refuse de
démarrer explicitement. `CLAUDE_REVIEW_MODEL` et `CODEX_REVIEW_MODEL` permettent
de choisir deux modèles compatibles en `dual-review`; `AUDIT_MODEL` reste le
repli commun pour les campagnes existantes.

Dans `init.sh`, les exemples Markdown du heredoc qui génère `project.sh` sont
échappés : leurs backticks doivent rester du texte dans le fichier produit et
ne doivent jamais être exécutés comme des substitutions de commande.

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

Dans un projet déjà branché, `/harness-update` déroule cette séquence en entier :
il arrête une boucle en cours et sauve son tour, commite l'état comme point de
retour, tire la source dont l'adresse est inscrite dans `ENGINE.manifest`,
exporte, puis vérifie par `lint.sh`, `selftest.sh` et le préflight. Il rattrape
surtout les quatre choses que `--export` **ne fait pas** : installer une
commande NOUVELLE dans `.claude/commands/` (un fichier déjà présent y est
toujours conservé), et rappeler que `prompt.md`, `project.sh` et le `CLAUDE.md`
du harness sont gardés — donc possiblement en retard d'un réglage sur le moteur
qui vient d'arriver.

> **Une campagne d'avant la v1.7.0 tourne telle quelle.** Son `project.sh` ne
> connaît aucun réglage `AUDIT` : les défauts s'appliquent, et son `prompt.md`
> n'a pas besoin d'être réécrit — la consigne d'un tour de correction se suffit
> à elle-même (le banc le vérifie : `examen-campagne-ancienne`). La seule chose
> qui change sans être demandée, c'est la **facture** : l'examen lance un second
> agent après chaque tour. Le préflight l'annonce à chaque démarrage, et
> `AUDIT=0` rend exactement le comportement d'avant.

### 2. Installer dans le projet d'accueil

```bash
mkdir -p /projet/harness && cp -r /chemin/du/kit/. /projet/harness/
cd /projet && ./harness/init.sh --name "nom de la campagne"
```

Copier le dossier entier au lieu d'un kit marche aussi, mais il embarque
`SPEC.md`, `TODO.md`, `PROGRESS.md`, `project.sh` et les logs de l'autre projet.
`init.sh` le détecte et **refuse** plutôt que de laisser le nouveau projet
hériter en silence des tâches d'un autre — il donne alors les façons de repartir
propre. C'est ce qui a réellement coûté une demi-heure de rétro-ingénierie sur
un portage : `PROTECTED_FILES` pointait un document qui n'existait pas dans le
dépôt d'accueil, et le préflight refusait de démarrer sur ce seul motif.

Ce qu'il compare est un **marqueur dédié**, `harness/.project-id`, posé à
l'installation et jamais exporté. Surtout pas `PROJECT_NAME`, qui est un
**libellé** — le nom affiché dans la bannière, que l'on renomme précisément pour
nommer sa campagne, et qui diffère donc *systématiquement* du nom du dossier dans
un `git worktree`, la topologie que ce README recommande deux sections plus bas.
Les confondre faisait refuser `init.sh` sur des campagnes parfaitement saines, en
ne proposant que des issues destructrices : qui venait réinstaller une commande y
perdait sa campagne. Une installation antérieure au marqueur l'adopte au premier
`init.sh` ; entre-temps elle ne reçoit qu'un avertissement, jamais un refus.

### Rafraîchir les seules commandes — `init.sh --commands-only`

```bash
./harness/init.sh --commands-only
```

Régénère `.claude/commands/` depuis `templates/commands/` — celles qui manquent
**et** celles qui existent déjà. Ce sont des artefacts du moteur, sans contenu de
campagne : seul `@@HARNESS@@` y est substitué, rien ne s'y perd. Le mode ne lit ni
n'écrit aucun fichier de campagne et n'exige même pas un dépôt git. C'est la
façon de rafraîchir les commandes après une mise à jour du moteur (`init.sh` nu
n'installe que celles qui manquent), et la seule issue non destructrice quand la
détection ci-dessus refuse de démarrer.

`init.sh` détecte la pile (dotnet, node, python, go, rust, maven, gradle, make,
**flutter**, **dart**, **php**), écrit `project.sh` avec des valeurs proposées,
dépose une campagne vierge à partir de `templates/`, et installe les commandes
Claude Code dans `.claude/commands/` — un dossier que la plupart des dépôts
n'ont pas, et sans lequel aucune des huit commandes n'existe. Il n'écrase rien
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
traces restent brutes — **et** `MAX_COST` refuse de démarrer, l'examen se coupe
en le disant : les deux lisent le digest, et sans lui le coût valait 0 et le
rapport d'examen était vide. Le préflight l'exécute vraiment, `command -v` ne
suffisait pas face à l'alias du Store sous Windows). `STOP_APP=true` s'il n'y a
pas d'application à arrêter : c'est la seule dépendance potentielle à
PowerShell.

## Ce que la boucle garantit

- **L'objectif ne bouge pas** : `PROTECTED_FILES` est gelé par empreinte (code 2),
  et l'empreinte est **scellée sur disque** à la première session
  (`logs/gel.sha`) : un SPEC réécrit et commité *entre* deux sessions est refusé
  au démarrage — c'était la seule fenêtre où le gel ne tenait pas (l'empreinte
  ne vivait qu'en mémoire jusqu'à la v1.9.0). Le sceau porte la campagne et la
  liste des fichiers : `/new-harness-campaign` re-scelle de lui-même, une liste
  retouchée aussi ; un changement voulu sur le même objectif : `rm logs/gel.sha`.
  Le code 2 nomme la restauration exacte (`git checkout <sha d'avant le tour>
  -- <fichier>`), valable que le tour ait commité la réécriture ou non.
- **La branche ne change pas sous la boucle** (code 12) : celle du démarrage est
  comparée en tête de chaque tour et au retour de l'agent, avant toute
  vérification ou commit. Un seul `HEAD` par répertoire : une autre session qui
  bascule de branche dans le même dossier faisait commiter la boucle ailleurs
  sans un mot. La règle d'usage que ce garde-fou rend visible : **un `git
  worktree` par campagne**, chacun sa branche (voir les pièges en fin de page).
- **Le nombre de tests ne descend jamais** (code 3) ; les tâches ne s'effacent
  pas, elles se cochent (code 4).
- **…y compris à la reprise d'une session.** Un chantier ouvert (tour coupé)
  qui touche un fichier gelé, retire une case de `TODO.md` ou supprime un test
  n'est **jamais** sauvé par la boucle : elle refuse de démarrer, avec le code
  du garde-fou concerné, et c'est l'humain qui tranche (`git checkout --`, ou
  commit délibéré). Avant la v1.8.0, le sauvetage de reprise était joué avant le
  calcul des bases : un SPEC réécrit ou un TODO amputé devenait la référence, et
  un test supprimé entrait dans le compte de départ — les trois garde-fous se
  contournaient à chaque frontière de session (`selftest.sh reprise`).
- **La suite est rejouée après chaque tour qui a modifié le dépôt** — jamais sur
  la parole de l'agent. Rouge deux tours de suite ⇒ arrêt (code 11), avec un
  tour de grâce pour réparer. Sa sortie est **gardée** dans
  `logs/verify-N-<session>.log`, que le code 11 nomme : un « rouge deux fois »
  sans le pourquoi obligeait à rejouer `TEST_CMD` à la main.
- **Chaque tour est EXAMINÉ par un second agent** (voir la section dédiée) :
  contexte minimal, lecture seule, verdict `CLEAN` ou liste de retouches. Les
  retouches deviennent la tâche du tour suivant, et l'on assèche jusqu'à ce que
  ce soit propre. C'est la seule garantie qui porte sur le **contenu** du
  travail ; tout le reste vérifie qu'on n'a rien cassé.
- **Trois façons d'arrêter, un signal.** `--pause` finit le tour, le vérifie et
  le sauvegarde (code 0). `--stop` laisse l'agent en cours finir puis sort en
  130 sans vérifier (demande par fichier `.lock/stop`, lue aux points de
  contrôle ; `--rescue` sauve). `--stop-now`, Ctrl-C et TERM interrompent
  l'agent tout de suite (130), verrou rendu, examen en attente consigné. Un
  arrêt de processus que la boucle n'a pas pu confirmer sort en 18 et bloque
  toute reprise jusqu'à `--confirm-stopped`.
  Avant la v1.8.0, le trap ne faisait que
  rendre le verrou et la boucle **continuait** — tour suivant lancé, facturé,
  sans verrou (`selftest.sh signal`).
  Deux détails d'implémentation portent tout cela, et la 2.1.1 les a corrigés :
  l'arbre de processus est signalé **du parent vers les feuilles**, jamais
  l'inverse — tuer la feuille d'abord *réveille* le script visé, qui lance sa
  commande suivante et finit son tour pendant la seconde que `process_gone`
  passe à constater la mort de la feuille (mesuré : 1030 ms, l'agent va au bout
  à tous les coups). Et le trap de sortie **désarme INT/TERM en entrant** : le
  TERM que `--stop-now` envoie au chef juste après avoir tué l'agent tombait
  autrement au milieu du ménage, et bash ne rejoue pas un trap EXIT déjà en
  cours — `.lock` restait en place et la session suivante refusait de démarrer.
- **Un `--stop` qui laisse une case cochée le CONSIGNE.** `--stop` sort sans
  vérifier le tour : c'est documenté et voulu. Le piège est ailleurs — si
  l'agent a commité ET coché sa case dans les secondes qui précèdent, l'état
  qu'il laisse est **indiscernable d'un état sain**. `--rescue` ne rattrape
  rien (l'arbre est propre, c'est l'agent qui a commité), `reprise_guard` non
  plus (il garde les fichiers gelés et les lignes effacées, pas les cases
  cochées sans preuve), et la session suivante reprend à la tâche d'après sans
  jamais y revenir : la tâche a traversé sans la vérification ni l'examen, les
  deux garanties qui font la valeur du harness. Vécu — onze minutes de tour, un
  commit, et zéro ligne dans `turns.tsv`. Depuis la 2.3.0, tout `--stop` écrit
  sa ligne d'arrêt dans `turns.tsv` (`stop=avant-verification task=… sha=…`), et
  le cas « arbre propre, case cochée » ajoute une entrée dans `BUGS.md` — la
  file d'action de l'humain — plus un marqueur `logs/stop-unverified` que le
  préflight redit à **chaque** démarrage, jusqu'à ce que quelqu'un relise le
  commit ou décoche la tâche. Arbre sale, il n'y a pas de dette : `--rescue`
  fait son travail, et rien ne crie.
- **Le verrou dit qui le tient** : `.lock/info` porte le PID du chef (et le PID
  Windows s'il existe), la branche, l'heure, la session. `loop.sh --stop` lit ce
  PID et envoie TERM — plus d'archéologie de `ps`, où les sous-shells de
  `loop.sh` portent la même ligne de commande et où un filtre finit par se tuer
  lui-même. Un verrou orphelin (PID mort) est décrit tel quel au lancement et se
  lève par `--stop`. Le `mkdir` reste l'exclusion mutuelle : le PID est écrit
  *dedans*, il ne le remplace pas.
- **Une campagne déjà close ne relance pas d'agent** : `COMPLETE` inscrit et
  tout coché ⇒ la boucle rejoue la suite et sort en 0 sans lancer un tour qui
  n'aurait rien à faire (et facturerait). Suite rouge ⇒ le `COMPLETE` est faux,
  la campagne repasse en cours et le premier tour répare.
- **Aucun travail n'est jamais laissé non commité** : un arbre sale déclenche le
  *sauvetage* (tests joués ; verts ⇒ la boucle commite elle-même, et inscrit
  dans `BUGS.md` la dette de relecture — un commit dont personne n'a relu la
  tâche). Les cases que ce chantier avait **cochées sont décochées** par la
  boucle (le compte ne bouge pas) : le tour suivant vérifie la tâche sur pièces
  et la coche lui-même. Jusqu'à la v1.9.0 la case restait cochée et le tour
  suivant passait à la tâche d'après.
- **Une erreur transitoire de l'API ne consomme pas de tour** : rejeu avec
  backoff, hors comptabilité.
- **Un agent coupé par son plafond d'outils est repris** (`--resume`, contexte
  intact), pas relancé de zéro.
- **Les ressources sont bornées** en fin de tour, sur un arbre propre.
  `MAX_COST` borne les dollars quand le CLI en publie un coût fiable ;
  `MAX_TOKENS` borne les jetons cumulés (entrée + sortie, examens compris), et
  `MAX_WALL_MINUTES` borne la durée de la session. Une limite demandée dont la
  mesure n'est pas publiée arrête la session en le disant au lieu de compter
  silencieusement zéro. Sous un abonnement Codex, les dollars ne sont pas une
  mesure par tour : utiliser `MAX_TOKENS`, `MAX_WALL_MINUTES` et `MAX_TURNS`.
  Les trois limites sont vérifiées après le sauvetage et la vérification du
  tour : aucune ne sacrifie le travail en cours.
- **La facture est bornée** (`MAX_COST`), vérifiée en fin de tour sur un arbre
  propre : l'arrêt ne perd jamais de travail. Une revendication `COMPLETE` se
  certifie AVANT cet arrêt — la vérification ne coûte aucun token, et sortir en
  code 10 sur une campagne finie obligeait à repayer une session pour rien.
  Le plafond se **modifie à chaud** : `echo 80 > harness/logs/MAX_COST` (idem
  `MAX_TURNS`) est lu en tête du tour suivant, appliqué, puis consommé — plus
  besoin d'arrêter et relancer à deux tâches de la fin.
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
  boucle — suite rejouée **et** toutes les cases de `TODO.md` cochées : une
  revendication fausse est rejetée. Le « tout coché » reposait sur la parole de
  l'agent jusqu'à la v1.8.0 : une sous-tâche ajoutée non faite plus un `COMPLETE`
  fermait la campagne en code 0.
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
5 aucun commit · 6 limite de tours · 7 agent ou API en échec, ou deux tours
coupés par `TURN_TIMEOUT` · 8 BOM perdu · 9 chantier rouge non commité deux
fois · 10 plafond de coût · 11 suite rouge deux tours · 12 branche changée sous
la boucle · 13 plafond de jetons ou mesure demandée indisponible · 14 durée de
session atteinte · 130 signal reçu. Les codes 2, 3 et 4 valent aussi au **démarrage**,
sur un chantier ouvert qui les concerne (le 2 aussi sur un objectif réécrit
*entre* deux sessions). Un arrêt en code 7 ne tombe qu'**après** le sauvetage
du tour : le travail d'un second tour coupé n'est plus laissé dans l'arbre.

Le préflight (`--check`) **scelle le compte de tests de départ** dans `SPEC.md`
quand le gabarit y a laissé « à mesurer (…) » — une fois, avant la première
session, commité si le fichier était propre. Une valeur mesurée par la machine
n'a plus à être recopiée par un humain ; un lancement normal ne touche pas
l'arbre et se contente de signaler le placeholder.

Le repère doit tenir sur **une seule ligne** : `grep` et `sed` sont orientés
ligne, donc « à mesurer » d'un côté et « (`… --check`) » de l'autre ne se
reconnaissent plus. Jusqu'à la 2.2.0 la fonction sortait alors **en silence** —
`--check` répondait « ✔ préflight ok » et la campagne partait avec son critère
d'acceptation n° 2 resté à l'état de gabarit, donc sans plancher au garde-fou
« le compte de tests ne baisse jamais » (vécu deux fois). Le repli est
désormais annoncé, avec la marche à suivre ; sceller à travers un repli
demanderait de réécrire la mise en forme d'un objectif GELÉ, ce que le moteur
ne fait pas dans le dos de son auteur.

> Note : le code 9 n'est atteignable que si le garde-fou de comptage est
> désactivé (`COLLECT_CMD` vide). Partout ailleurs, le code 3 ou le code 11
> arrive avant — c'est vérifié par le banc, pas supposé.

## L'examen de chaque tour

Le harness savait refuser un tour **rouge**. Il ne savait pas refuser un tour
**vert et creux** : une moitié de tâche annoncée finie, un test qui passerait
aussi bien sans le code du tour, une valeur codée en dur pour satisfaire une
assertion. Rien de tout cela ne casse quoi que ce soit — donc rien ne le voyait,
jusqu'à la relecture humaine de fin de campagne, quand c'est le plus cher à
défaire.

Après chaque tour vérifié, la boucle lance donc un **second agent** :

- **à contexte minimal** — la ligne de tâche et le diff de la tâche, rien
  d'autre. Ni journal de bord, ni décisions, ni objectif — `PROGRESS.md` et
  `DECISIONS.md` sont **exclus du diff** lui-même, sinon le hunk « … — tests
  verts » du rédacteur arrivait sous les yeux de l'examinateur. Ce n'est pas
  une économie, c'est le fond de l'affaire : un examinateur qui a lu les mêmes
  fichiers que le rédacteur hérite de ses angles morts et signe tout ;
- **en lecture seule** — `Edit`, `Write` et les commandes git d'écriture lui
  sont refusés nominalement (la denylist est la seule barrière réelle sous
  `--dangerously-skip-permissions`), et la boucle **vérifie l'arbre après coup** :
  sans ce contrôle, le sauvetage du tour suivant commiterait le travail de
  l'examinateur sous le nom du rédacteur. Elle **rend** les modifications
  suivies non indexées et invalide cet avis. Une mutation de Git ou des fichiers
  non suivis provoquent un arrêt 17 ; aucun fichier n'est supprimé. Les sorties
  habituelles de la suite doivent être ignorées par Git ;
- **sur quatre questions** : la tâche annoncée est-elle faite (rien en moins,
  rien en trop) ; le test prouve-t-il quelque chose ; le code est-il juste ;
  y a-t-il triche. Le style, le nommage et les améliorations possibles ne sont
  pas des retouches — la consigne le lui dit, parce qu'un examinateur zélé fait
  repayer un tour entier pour une virgule.

Il termine par `AUDIT_VERDICT: CLEAN` ou `AUDIT_VERDICT: RETOUCHES <n>` suivi de
la liste. `digest.py --audit-verdict` ne lit le verdict que dans une réponse
terminale réussie (la ligne `result` de Claude, le DERNIER message de l'agent
pour Codex) ; le processus doit aussi sortir sans erreur. Dans ce texte, les
décorations markdown, les espaces et la ponctuation finale sont tolérés, mais il
faut exactement UNE ligne de verdict : deux lignes, même l'une décorée, sont une
contradiction et rendent l'examen indisponible ; `RETOUCHES 0` est refusé. Le
rapport est extrait intact par `digest.py --reponse`.

**L'assèchement.** Des retouches ⇒ le rapport devient la consigne du tour
suivant, qui ne prend **aucune nouvelle case** : la case reste cochée, c'est son
contenu qui est en cause. Le tour corrige, la boucle vérifie, l'examen
recommence — et l'examinateur de rang 2 reçoit le **dossier entier** : le diff
depuis le premier tour de la tâche et le rapport précédent, avec pour consigne
de trancher retouche par retouche (corrigée, contestée dans `PROGRESS.md`, ou
toujours due). Sans cela il ne voyait que le diff de la correction : retouche 1
corrigée, retouche 2 ignorée, `CLEAN` sur un diff propre. Jusqu'au `CLEAN`, ou
jusqu'à `AUDIT_MAX_ROUNDS` — au-delà, les retouches restantes sont consignées
dans `BUGS.md`, commitées, et la campagne avance : un examen sans fin ne rend
rien. **Une session qui se termine** (limite de tours, plafond de coût, arrêt,
signal) avec des retouches en attente les consigne de la même façon : elles ne
vivaient qu'en mémoire, et une session courte finissait sur une case cochée
dont personne ne savait plus qu'elle avait été refusée. Une revendication
`COMPLETE` est **refusée** tant qu'un examen attend ses retouches.

**L'indicateur.** Ce que chaque tâche a coûté d'examens et combien de retouches
y ont été trouvées, tour par tour :

```
⚠ EXAMEN de B08 : 4 retouche(s) — examen 1/3, retouches 4 ; le tour suivant les corrige
✔ EXAMEN de B08 : CLEAN — 3 examen(s), retouches 4→2→0
```

Trois destinations, parce qu'il y a trois lecteurs : la console et `loop.log`
pour qui regarde tourner, `logs/audit.tsv` pour la reprise après coup (une ligne
par examen : tâche, rang, retouches, verdict, coût), et `logs/turns.tsv` pour le
tableau de bord — qui pose la série sur l'infobulle du ticket et souligne les
tickets qui n'y sont pas passés du premier coup.

| Réglage | Défaut | Ce qu'il fait |
|---|---|---|
| `AUDIT` | `1` | `0` coupe l'examen — et le préflight le crie |
| `AUDIT_MODEL` | vide | le modèle de l'examinateur. **À prendre différent de `MODEL`** |
| `AUDIT_MAX_ROUNDS` | `3` | tours d'assèchement par tâche avant de consigner le reste |
| `AUDIT_MAX_TURNS` | `30` | plafond d'appels d'outils de l'examen |
| `AUDIT_DIFF_MAX` | `16000` | octets de diff ou de rapport injectés par extrait ; au-delà, il va lire les fichiers. La consigne passe par stdin. |
| `AUDIT_DISALLOWED(_PATTERNS)` | écriture | ce qui lui est refusé, **en plus** de la denylist du projet |

Une panne de l'examinateur (aucun verdict lisible) n'arrête rien : c'est un
garde-fou de qualité, pas une dépendance. La boucle le dit et continue.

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
sortie **et** les effets de bord. Le faux agent tient aussi le rôle de
l'**examinateur** — verdicts scriptés par `FAKE_AUDIT_SCENARIOS`, compteur et
argv séparés, faute de quoi un examen consommerait le scénario du tour suivant
et décalerait tous les cas. L'examen est **coupé par défaut sur le banc**
(`AUDIT=0` dans le `project.sh` synthétique) : les cas qui l'éprouvent le
rallument.

Le dernier cas du banc lance `monitor-test.js` (si `node` est là), qui éprouve
la **logique du tableau de bord** sans navigateur : lecture de `TODO.md`, de
`turns.tsv`, de `loop.log`, de `BUGS.md`, reconnaissance des sorties de runners
(.NET, jest/vitest, pytest, go, cargo, maven), et cohérence des identifiants DOM.

Le header du monitor identifie aussi l'IA qui travaille et son rôle courant
(`exécution` ou `review`). Il suit aussi bien `turn-*.jsonl` que
`audit-*.jsonl`, préfère un champ `provider` explicite dans le flux et, pour les
anciens flux, déduit prudemment Claude ou ChatGPT/Codex du nom du modèle. Les
logos fournis vivent dans `assets/` et font partie du kit exporté.

Le monitor ne confond plus verrou et preuve de vie. La boucle écrit
`logs/runtime.state` (état, rôle, fournisseur, motif et code de sortie) et un
`logs/heartbeat` rafraîchi par un petit processus indépendant. Un verrou resté
après un arrêt brutal mais dont le heartbeat est périmé est affiché
**INTERROMPU**, jamais « en cours ». Les moteurs anciens, qui ne produisent pas
encore ces fichiers, conservent le repli historique sur `.lock/`.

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

`python3 monitor-server.py` **depuis le dossier du harness**, puis ouvrir l'URL
imprimée. Le port libre est réservé par le système. Le monitor ne fait que lire.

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

Les KPI de coût et les frises affichent par défaut la **session courante**.
Le sélecteur permet de consulter tout l'historique conservé dans
`logs/turns.tsv`, sans déplacer ce fichier entre deux sessions.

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
| `assets/` | logos locaux utilisés par le monitor, sans dépendance réseau | personne |
| `fake-agent.sh`, `selftest.sh` | le banc | personne |
| `harness-monitor.html` | tableau de bord (servir le dossier en HTTP) | personne |
| `monitor-test.js` | éprouve la logique du tableau de bord (`node`) | personne |
| `monitor-server.py`, `monitor-server-test.py` | serveur HTTP local à port libre et son test | personne |
| `regression-tests.sh` | cas d'exploitation exécutés par `selftest.sh` | personne |
| `AUDIT-2026-09-09.md` | audit du moteur du 9 septembre 2026 (justification des versions 1.16.0 et 2.0.0) — historique, jamais exporté | personne |
| `logs/review-integrity.block`, `logs/stop-unconfirmed` | marqueurs BLOQUANTS (codes 17 et 18) : à lever à la main après inspection, ou par `--confirm-stopped` | la boucle |
| `SPEC.md` | l'objectif GELÉ | personne (empreinte vérifiée) |
| `TODO.md` | les tâches, ordonnées | l'agent (coche, ajoute — ne supprime jamais) |
| `PROGRESS.md`, `DECISIONS.md`, `BUGS.md` | journal, décisions, défauts + restes humains | l'agent |
| `LESSONS.md` | l'historique des leçons qui ont façonné le moteur — lecture humaine, hors du parcours de l'agent (propre à l'installation d'origine, facultatif au portage) | personne |
| `status.txt` | `IN_PROGRESS` / `COMPLETE` (revendication vérifiée) | l'agent |
| `.lock/` | le verrou (`mkdir` atomique) ; `.lock/info` = PID du chef, branche, heure, session — ce que lit `--stop` | la boucle |
| `logs/gel.sha` | le sceau de l'objectif gelé (empreinte, campagne, fichiers), vérifié à chaque session | la boucle |
| `logs/MAX_COST`, `logs/MAX_TOKENS`, `logs/MAX_WALL_MINUTES`, `logs/MAX_TURNS` | consignes à chaud : une valeur, lue en tête du tour suivant puis consommée | l'humain, pendant une session |
| `logs/runtime.state`, `logs/heartbeat` | état terminal lisible et preuve de vie ; permettent au monitor de reconnaître un arrêt brutal malgré un verrou orphelin | la boucle |
| `prompt.md` | la consigne envoyée à chaque tour | personne |
| `logs/` | traces (hors git) : `turn-N.jsonl` brut qui grossit en direct, `turn-N.log` digest lisible, `turn-N.debug.log` couche API, `turns.tsv` une ligne par tentative, `loop.log` ce que la **boucle** décide, `audit-N.*` l'examen d'un tour (consigne, flux, rapport), `audit.tsv` l'examen tâche par tâche | la boucle |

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
| `/harness-update` | met à jour le moteur depuis sa source, après avoir arrêté et sauvé la campagne en cours |
| `/harness-reset` | remet le harness à neuf : campagne effacée et archivée dans git, moteur intact |

## Trois pièges de portage déjà payés

- **Un répertoire de travail par boucle.** Deux sessions dans le même dossier
  partagent un seul `HEAD` : l'une bascule de branche pendant que l'autre écrit,
  et les `git add -A` des tours emportent le travail du voisin. Ce n'est pas
  réparable dans `loop.sh` — le code 12 le *détecte*, il ne l'empêche pas. La
  règle : **un `git worktree add ../<campagne> -b campagne-<nom>` par
  campagne**, chacun sa branche. Vécu : le désordre a été imputé au moteur, puis
  à une seconde boucle — trois diagnostics faux avant la vraie cause.
- **Les traces ne doivent pas entrer dans le dépôt hôte.** Le moteur écrit
  lui-même `logs/.gitignore` (contenant `*`) et ne dépend donc plus du
  `.gitignore` du projet. Sans ça, mesuré sur un projet vierge : l'arbre paraît
  sale à chaque tour, un sauvetage se déclenche à tort, et le garde-fou « aucun
  commit » devient **inerte**. Si des logs ont déjà été commités une fois :
  `git rm -r --cached harness/logs`.
- **Une alternance `|` passée par variable dans un motif de `case` ne s'évalue
  pas.** D'où `TEST_PATHS_RE` en expression régulière et non en glob : la
  version glob rendait le comptage muet au lieu de le déclencher.

## Historique des versions

### Migration vers 2.0.0

Rupture assumée par rapport à 1.16.x, décidée après double relecture (Claude,
Codex, 9 septembre 2026) :

- **Trois commandes d'arrêt, au sens fixé.** `--pause` finit le tour, vérifie et
  sauvegarde (code 0). `--stop` retrouve son sens historique : l'agent en cours
  finit, rien n'est vérifié ni sauvé, code 130, `--rescue` récupère — et passe
  par un fichier `.lock/stop` lu aux points de contrôle, jamais par un signal.
  `--stop-now` interrompt l'agent immédiatement (code 130). Ctrl-C et TERM
  restent des interruptions immédiates. En 1.15.0 et 1.16.0, `--stop` tuait l'agent.
- **Jetons.** Une mesure absente sur un appel COUPÉ ou EN ÉCHEC (429, 529,
  crash, `TURN_TIMEOUT`, reviewer mort) n'est plus un plafond atteint : l'appel
  est compté (« cumul incomplet : N appel(s) non mesuré(s) »), affiché dans
  l'état, `runtime.state` (`tokens_unmeasured`) et le monitor (« +N? »), jamais
  effacé dans la session ; les rejeux bornés reprennent. Seul un appel ABOUTI
  sans mesure arrête encore (code 13). `MAX_TOKENS` est une limite entre appels
  sur des mesures publiées, pas une garantie de consommation réelle. Mesuré
  avant : un seul 429 avec `MAX_TOKENS` actif tuait la nuit.
- **Arrêt confirmé.** `STOP_TIMEOUT` (10 s) borne chaque `taskkill`/`kill` et sa
  confirmation. Un arrêt non confirmé (Windows sans `taskkill` utilisable, ou
  trop lent) écrit `logs/stop-unconfirmed` et sort en **18** : ni vérification,
  ni sauvetage, ni `--rescue`, ni relance tant que le marqueur existe ;
  `--confirm-stopped` le lève une fois les PID éteints. `--check`, `--stop`,
  `--stop-now` et `--pause` restent libres. Sous Git Bash, `timeout` est livré :
  le repli Bash ne sert qu'aux fonctions shell et aux machines sans `timeout`.
- **Verdict d'examen.** Décorations markdown, espaces et ponctuation finale
  tolérés ; il faut exactement UNE ligne de verdict dans la réponse terminale,
  sinon l'examen est indisponible — une contradiction, même décorée, est
  refusée ; pour Codex, seul le dernier message du dernier tour compte.
  `RETOUCHES 0` reste refusé.
- **Signal SANS-TEST** émis après le commit réellement livré, avec son SHA,
  aussi en commit parent (il était muet dans ce mode).
- **Identifiants de tâches** : regex awk sans intervalle `{n,m}` (awk BSD < 2019
  et mawk < 2020 le prenaient à la lettre) ; `lint.sh` le refuse désormais.
- **Reprise Codex** : contrat relevé hors ligne sur codex-cli 0.153.4 —
  `exec resume` accepte `-c`, `-m`, `--json`, refuse les options de premier
  lancement. `CODEX_EXTRA_ARGS` ne doit contenir ni `--sandbox`, ni `-C`, ni
  `-o`, ni `--output-schema`, ni `--color`, ni `-p` : refusés au préflight. Un
  avertissement « overrides ignored » du CLI à la reprise est relayé.
- Défauts conservés de 1.15.0 : `MAX_WALL_MINUTES=120` (0 exige
  `ALLOW_UNLIMITED=1`), `COMMIT_MODE=auto` (Codex ne commite pas, le parent le
  fait). Un `project.sh` antérieur à 1.15.0 hérite de ces défauts.
- Codes de sortie : 13 « plafond atteint, ou appel abouti sans mesure », 15 à
  18 documentés en tête de `loop.sh` et dans `--help`.

Les notes ci-dessous décrivent chaque version telle que livrée ; 2.0.0 modifie
le sens de `--stop` et la comptabilité des jetons décrits en 1.15.0 et 1.16.0.

### Durcissement de la version 1.16.0

Les reviews ne valident désormais que la réponse finale d'un appel réussi.
Une formule `AUDIT_VERDICT` dans une sortie d'outil, un flux interrompu ou un
processus en erreur ne vaut plus CLEAN. Si un examen de correction devient
indisponible, le dernier rapport exploitable est conservé intégralement dans
`BUGS.md`, puis commité ; un refus de commit conserve le rapport actif.

Les plafonds de coût et de jetons sont contrôlés avant **chaque nouvel appel**,
y compris une reprise ou le second reviewer. Une mesure de jetons manquante
empêche un nouvel appel quand `MAX_TOKENS` est actif. Le travail déjà produit
reste vérifié et sauvegardé si possible. Un appel déjà engagé peut dépasser le
plafond : il ne s'agit pas d'une limite de facturation imposée au fournisseur.

| Réglage | Défaut | Portée |
|---|---|---|
| `TURN_TIMEOUT` | 1800 s | Un appel modèle, réduit au temps de session restant |
| `VERIFY_TIMEOUT` | 1800 s | Une exécution de tests, découverte ou hook de vérification |
| `PREFLIGHT_TIMEOUT` | 30 s | Une sonde CLI/authentification ou commande STOP_APP |
| `WALL_MIN_SLICE` | 1 s | Sous ce reste de budget de session, la durée est déclarée ATTEINTE plutôt que de lancer un appel qui sera tué avant son premier événement — et facturé quand même. Le seuil rend aussi la décision déterministe : `elapsed` étant un entier de secondes, un budget inférieur à la seconde partait tantôt en code 14, tantôt en incident d'agent (code 7), selon le côté de la frontière de seconde. |

Ces délais doivent être strictement positifs. `timeout`/`gtimeout` est utilisé
avec arrêt forcé après deux secondes de grâce ; sans cet outil, un watchdog
Bash interrompt l'arbre de processus à l'échéance. La vérification et la
sauvegarde peuvent dépasser la durée de session, chacune restant bornée.

Le prompt Claude passe par stdin avec une courte instruction en argument,
selon le [contrat CLI documenté](https://code.claude.com/docs/en/cli-usage).
Le diff reste limité par `AUDIT_DIFF_MAX` pour contenir le contexte, et les
consignes renvoient au rapport complet si l'extrait est insuffisant.
`CONTEXT_POLICY=fail` contrôle aussi la consigne réellement préparée avant
appel. `CONTEXT_FILES=('doc avec espaces.md')` ajoute des lectures obligatoires
au capteur ; les fichiers AGENTS sont pris en compte. Ce capteur en octets
reste une estimation du parcours de lecture, pas de la fenêtre du modèle.

Un reviewer qui change HEAD, la branche, l'index ou crée des fichiers non
ignorés provoque un arrêt **17**, avec état conservé dans
`logs/review-integrity.block`. Inspecter le dépôt, résoudre les modifications,
puis retirer ce marqueur pour reprendre. Le sauvetage automatique est bloqué
tant qu'il existe. Des modifications suivies non indexées sont restaurées
comme auparavant, mais invalident le verdict de cet examen. Les sorties de
tests habituelles doivent être ignorées par Git dans le projet.

Le monitor ne télécharge plus le JSONL entier à chaque poll : le serveur gère
les plages d'octets 206/416. Les tâches sont contrôlées aussi par leurs
identifiants : remplacer une tâche par une autre à nombre de cases constant
est refusé. Aucune nouvelle dépendance n'est requise.

Version 1.15.0 : le monitor distingue les diagnostics stderr d'un échec de
tour, suit les audits suffixés Claude/Codex et affiche les outils Codex dès
leur démarrage. Les identifiants de sous-tâches (`T16.1`) sont reconnus dans
le TODO, le journal et l'attribution des tours, avec les deux fournisseurs.

Un avertissement `shell_snapshot` PowerShell ne prouve pas un arrêt : consulter
l'événement terminal (`result` pour Claude, `turn.completed`/`turn.failed` pour
Codex), le bilan du tour et `logs/runtime.state`. Une erreur d'accès à `.git`
reste un diagnostic distinct ; ne pas modifier les ACL sur la seule foi de
cet avertissement. Le harness transmet déjà `exec` au CLI Codex : un wrapper
doit relayer ses arguments sans ajouter une seconde sous-commande. Sous
Windows, `shift` dans un batch ne modifie pas `%*` ; un wrapper Bash peut
utiliser `exec codex "$@"` pour transmettre exactement les arguments reçus.

### Exploitation depuis la version 1.15.0

`COMMIT_MODE=auto` laisse Claude commiter et confie les commits Codex au
processus parent du harness. `COMMIT_MODE=harness` active aussi ce fonctionnement
avec Claude ; `agent` conserve l'ancien protocole. Un tour réussi laisse son
code, ses cases et son journal dans l'arbre. Le parent contrôle les fichiers
gelés, les tâches, les tests et les BOM avant de commiter ; une interruption
reste un sauvetage à relire. Le préflight essaie d'écrire une sonde temporaire
dans les métadonnées Git réelles, y compris celles d'un worktree, puis la retire.
Il ne modifie aucune ACL. Des hooks Git ou des permissions plus fines peuvent
encore refuser le commit : le travail est alors conservé et la campagne s'arrête.

Cette sonde mesure le **parent**, jamais l'agent — et l'agent Codex, lui, est
enfermé dans un bac à sable qui n'autorise l'écriture que sous son dossier de
travail. Dans un `git worktree` **lié**, `index.lock` vit dans les métadonnées du
dépôt principal, hors de ce dossier : `git add` y échoue en *Permission denied*,
et ni une racine d'écriture supplémentaire, ni un dossier autorisé en plus, ni une
ACL nominative n'y changent quoi que ce soit. Le préflight **refuse** désormais
cette combinaison (`COMMIT_MODE=agent`, Codex, worktree lié) au lieu de la laisser
découvrir après plusieurs tours dont pas un n'a été commité — `COMMIT_MODE=harness`,
le défaut de ce fournisseur, confie le commit au parent et règle le problème.

Symptôme voisin et plus insidieux : lorsque le bac à sable exécute l'agent sous un
autre compte que le propriétaire des fichiers, git refuse **toute** commande
(*detected dubious ownership*) et l'agent ne voit ni son statut ni son diff, sans
que rien ne le dise. Mesuré : un examinateur dans cet état a rendu « propre, 0
retouche » trois fois de suite ; le même, une fois `safe.directory` posé, a trouvé
des retouches réelles à chaque tour — dont un composant livré qu'aucun appelant
n'utilisait. Un examen aveugle qui approuve tout est pire qu'un examen absent.
`CODEX_GIT_SAFE_DIRECTORY=on` (le défaut) pose ce réglage dans l'environnement du
shell de l'agent, et rien d'autre : trois variables, aucune configuration git
modifiée sur la machine, rien qui survive au processus.

| Réglage | Comportement |
|---|---|
| `RESCUE_MAX=3` | Arrêt après des sauvetages successifs sur la même tâche ; les commits techniques ne réarment plus le compteur de progression. |
| `INFRA_FAILURE_MAX=3` | Arrêt `infrastructure_failure_repeated` pour une erreur répétée de création de `index.lock` refusée, détectée dans les erreurs d'outils Claude/Codex ou stderr. |
| `RESCUE_LOG_MODE=single` | Un seul commit de sauvetage, dette comprise, retrouvé par un identifiant dans son message. Le défaut `commits` conserve les deux commits historiques. |
| `MAX_WALL_MINUTES=120` | Limite par défaut. Pour supprimer coût, jetons **et** durée, il faut aussi `ALLOW_UNLIMITED=1`. |
| `CONTEXT_POLICY=fail` | Refuse de lancer un tour si le chemin de lecture dépasse `CONTEXT_BUDGET`. Le défaut `warn` conserve le signal sans blocage. |
| `PROVIDER_PREFLIGHT=auto` | Vérifie l'authentification si le CLI expose la commande ; `strict` refuse aussi un CLI qui ne permet pas ce contrôle ; `off` le désactive explicitement. |
| `project_preverify` (crochet de `project.sh`) | Assainit l'environnement avant **chaque** vérification, rejeu compris : workers de test zombies, serveurs de dev restés ouverts — la cause connue des FAUX ROUGES. Le préflight annonce désormais qu'elle n'est **pas** déclarée : l'avertissement existait, mais dans un commentaire de `project.sh`, là où on ne le relit plus une fois la campagne lancée — quatre arrêts injustifiés. Le crochet reste du ressort du projet : le moteur ne sait pas distinguer un lanceur de tests d'un serveur d'analyse d'IDE, et un filtre trop large ferait plus de dégâts que les zombies. |
| ENGINE.manifest → `source` | Le préflight compare la version INSTALLÉE à celle de la source quand ce chemin est joignable, et annonce le retard (`⚠ moteur 1.11.0 — la source est en 2.3.0`). Avant, la bannière disait « copie conforme de … » sans jamais comparer : on tournait deux versions majeures en arrière sans qu'un mot ne le dise. Source injoignable, il se tait. |
| `AGENT_PREFLIGHT_CMD`, `REVIEW_PREFLIGHT_CMD` | Commandes propres au projet pour vérifier la disponibilité sans génération ; un code non nul refuse le lancement. |
| `CODEX_GIT_SAFE_DIRECTORY=on` | Rend git visible à l'agent Codex quand son bac à sable l'exécute sous un autre compte que le propriétaire des fichiers. `off` le désactive ; un `shell_environment_policy` explicite dans `CODEX_EXTRA_ARGS` reste prioritaire. |
| `CLAUDE_STRICT_MCP=auto` | Refuser l'USAGE d'un serveur MCP ne l'empêche pas d'être CHARGÉ : mesuré, dix serveurs montés et maintenus pendant les 780 s d'un tour, tous refusés nommément par `DISALLOWED`, dont un exposant près de 90 outils — payés en contexte à chaque tour **et** à chaque examen. `auto` ajoute `--strict-mcp-config` à l'invocation Claude dès que `DISALLOWED` refuse un outil `mcp__*` : le projet a déjà dit qu'il n'en voulait pas. `on` / `off` tranchent à la main, et `off` est annoncé au préflight. C'est la seule prise côté Claude — le CLI n'a pas d'équivalent par serveur du `-c mcp_servers.X.enabled=false` de Codex. |

Le contrôle d'authentification utilise `codex login status` ou `claude auth status`,
sans imprimer les données du compte. Il ne garantit **pas** un solde de jetons,
ni la disponibilité future du service. Les quotas épuisés restent traités par
les reprises bornées. Un reviewer dont l'authentification échoue bloque avant
le premier tour ; aucun changement silencieux de fournisseur n'est effectué.

Les arguments natifs se configurent dans `project.sh` sous forme de tableaux
Bash, jamais sous forme d'une chaîne à découper :

```bash
CODEX_EXTRA_ARGS=(-c 'model_reasoning_effort="high"')
CODEX_REVIEW_EXTRA_ARGS=(-c 'model_reasoning_effort="medium"')
CODEX_WRITABLE_DIRS=('../assets partagés')
CODEX_DISABLED_MCP_SERVERS=(serveur_optionnel)
CLAUDE_EXTRA_ARGS=()
CLAUDE_REVIEW_EXTRA_ARGS=()
```

`AGENT_BIN` et `REVIEW_AGENT_BIN` restent uniquement des chemins d'exécutables.
Les tableaux sont appliqués au rôle correspondant ; les configurations Codex
sont conservées lors d'une reprise. Les racines supplémentaires utilisent la
configuration `sandbox_workspace_write.writable_roots`, compatible avec
`exec resume`, et ne sont jamais ajoutées au reviewer en lecture seule.
Les options passées doivent être acceptées par la version du CLI installée.

`--pause` finit le tour courant, vérifie et sauvegarde le travail vérifiable,
puis s'arrête sans nouveau tour. Le monitor affiche `pausing`. `--stop-now`
interrompt le processus d'agent de cette boucle et la boucle ; le travail reste
dans l'arbre et peut être repris par `--rescue`. `--stop` conserve l'arrêt sur
signal (code 130) et le nettoyage d'un verrou orphelin. `--help` fonctionne
sans `project.sh`, sans journal et sans verrou.

Le serveur se lance par `python harness/monitor-server.py` (adapter le nom du
dossier). Il réserve un port libre par le système, affiche l'URL et écrit
`logs/monitor.state`. Le moteur reprend ce port dans `runtime.state` à sa
prochaine publication. `--port N` impose un port, sans tenter de le voler s'il
est occupé. Les accès ordinaires et les 404 attendus ne remplissent plus les logs.
Le monitor affiche les statistiques de la session courante par défaut et propose
« toute la campagne ». Les alertes actives restent celles de la session courante.
Les fichiers optionnels absents sont réessayés avec un délai allant jusqu'à 60 s.

Codes supplémentaires : **15** infrastructure Git/commit refusée ou répétée ;
**16** contexte obligatoire hors budget en mode bloquant.

