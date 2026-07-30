#!/usr/bin/env bash
# init.sh — installe le harness dans un dépôt neuf : détecte la pile, écrit
# `project.sh`, dépose une campagne vierge et les commandes Claude Code.
#
# Le portage tient en trois gestes :
#   1. copier ce dossier dans <projet>/harness/
#   2. ./harness/init.sh
#   3. remplir SPEC.md (l'objectif gelé) et TODO.md (les tâches)
#
# Il n'écrase RIEN par défaut : relancé sur un dossier déjà installé, il liste
# ce qui existe et sort. `--force` réécrit les fichiers de campagne (jamais les
# journaux d'une campagne en cours sans le dire).
#
# Usage :
#   ./harness/init.sh [--name "nom de la campagne"] [--stack <pile>] [--force]
#   piles reconnues : dotnet node python go rust maven gradle make autre

set -uo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)" || exit 1
H="$(basename "$HERE")"
cd "$HERE/.." || exit 1

CAMPAIGN=""; STACK=""; FORCE=0
while [ $# -gt 0 ]; do
  case "$1" in
    --name)  CAMPAIGN="${2:-}"; shift 2 ;;
    --name=*) CAMPAIGN="${1#--name=}"; shift ;;
    --stack) STACK="${2:-}"; shift 2 ;;
    --stack=*) STACK="${1#--stack=}"; shift ;;
    --force) FORCE=1; shift ;;
    -h|--help) sed -n '2,20p' "$0"; exit 0 ;;
    *) echo "❌ option inconnue : $1" >&2; exit 1 ;;
  esac
done

die()  { echo "❌ $1" >&2; exit "${2:-1}"; }
note() { echo "   $*"; }

git rev-parse --git-dir >/dev/null 2>&1 || die "pas un dépôt git — le harness commite à chaque tour (git init d'abord)"
[ -d "$HERE/templates" ] || die "$H/templates/ absent : la copie du harness est incomplète"

PROJECT="$(basename "$PWD")"
[ -n "$CAMPAIGN" ] || CAMPAIGN="à nommer"

# ── Le piège du portage par copie ── on copie en général le dossier ENTIER,
# donc aussi la campagne du projet précédent : SPEC.md, TODO.md, PROGRESS.md,
# project.sh… Sans `--force`, init.sh les conserve — et le nouveau projet
# hériterait en silence des tâches d'un autre. On le détecte et on refuse.
if [ -f "$H/project.sh" ] && [ "$FORCE" -eq 0 ]; then
  prev="$(bash -c ". '$H/project.sh' 2>/dev/null; printf '%s' \"\${PROJECT_NAME:-}\"" 2>/dev/null)"
  if [ -n "$prev" ] && [ "$prev" != "$PROJECT" ]; then
    echo "⚠ $H/ contient déjà la campagne d'un AUTRE projet : « $prev » (ici : « $PROJECT »)." >&2
    echo "  Copie du dossier entier, sans doute. Deux façons de repartir propre :" >&2
    echo "    ./$H/init.sh --force            # réécrit project.sh ET la campagne" >&2
    echo "    rm -f $H/SPEC.md $H/TODO.md $H/PROGRESS.md $H/DECISIONS.md $H/BUGS.md \\" >&2
    echo "          $H/CLAUDE.md $H/prompt.md $H/project.sh $H/status.txt && ./$H/init.sh" >&2
    echo "  (garder les logs de l'autre projet n'a pas de sens non plus : rm -rf $H/logs)" >&2
    exit 1
  fi
fi

# ── Détection de la pile ── un fichier-signature suffit ; l'utilisateur peut
# toujours forcer par --stack, et de toute façon tout est relisible dans le
# project.sh généré.
detect_stack() {
  ls ./*.sln ./*.csproj >/dev/null 2>&1 && { echo dotnet; return; }
  [ -f package.json ]      && { echo node;   return; }
  [ -f go.mod ]            && { echo go;     return; }
  [ -f Cargo.toml ]        && { echo rust;   return; }
  [ -f pom.xml ]           && { echo maven;  return; }
  { [ -f build.gradle ] || [ -f build.gradle.kts ]; } && { echo gradle; return; }
  { [ -f pyproject.toml ] || [ -f setup.py ] || [ -f requirements.txt ]; } && { echo python; return; }
  [ -f Makefile ]          && { echo make;   return; }
  echo autre
}
[ -n "$STACK" ] || STACK="$(detect_stack)"

# ── Réglages par pile ──
# TEST_CMD    : code 0 = tout vert. C'est ce qui vérifie CHAQUE tour.
# COLLECT_CMD : LISTE les tests sans les jouer ; une ligne retenue = un test.
#               C'est le garde-fou anti-triche (« le compte ne baisse jamais »).
#               Quand lister proprement exige un build d'une minute, un grep sur
#               les fichiers de test fait un compteur suffisant et instantané :
#               ce qu'on veut détecter, c'est une SUPPRESSION.
#
# ⚠ Ces valeurs sont réinjectées dans un `project.sh` où elles seront entre
# GUILLEMETS DOUBLES : tout guillemet double à l'intérieur casse silencieusement
# la chaîne (mesuré : le motif du grep node ressortait sans ses échappements, et
# le garde-fou anti-triche devenait inerte sans rien dire). D'où des quotes
# SIMPLES partout à l'intérieur — `selftest.sh` source chaque pile pour vérifier.
NEED_FILL=0
case "$STACK" in
  dotnet)
    T_TEST='dotnet test --nologo -v q'
    T_BUILD='dotnet build -c Release --no-restore'
    T_COLLECT='dotnet test --list-tests --nologo'
    T_PATTERN='^    [A-Za-z_][A-Za-z0-9_.]*\.'
    T_TESTPATHS='(^|/)[Tt]ests?/|\.csproj$'
    T_CODEPATHS='\.(cs|xaml)$' ;;
  node)
    T_TEST='npm test --silent'
    T_BUILD=''
    T_COLLECT="grep -rhoE '(^|[^a-zA-Z])(it|test)(\.[a-z]+)?[[:space:]]*\(' --include='*.test.*' --include='*.spec.*' --exclude-dir=node_modules ."
    T_PATTERN='\('
    T_TESTPATHS='(^|/)(test|tests|__tests__|spec)/|\.(test|spec)\.[jt]sx?$'
    T_CODEPATHS='\.(js|jsx|ts|tsx|mjs|cjs|vue|svelte)$' ;;
  python)
    T_TEST='python -m pytest -q'
    T_BUILD=''
    T_COLLECT='python -m pytest --collect-only -q'
    T_PATTERN='::'
    T_TESTPATHS='(^|/)tests?/|(^|/)test_[^/]*\.py$|_test\.py$'
    T_CODEPATHS='\.py$' ;;
  go)
    T_TEST='go test ./...'
    T_BUILD='go build ./...'
    T_COLLECT="grep -rhoE '^func (Test|Benchmark|Example)[A-Za-z0-9_]*' --include='*_test.go' ."
    T_PATTERN='^func '
    T_TESTPATHS='_test\.go$'
    T_CODEPATHS='\.go$' ;;
  rust)
    T_TEST='cargo test'
    T_BUILD='cargo build'
    T_COLLECT='cargo test -- --list'
    T_PATTERN=': test$'
    T_TESTPATHS='(^|/)tests/'
    T_CODEPATHS='\.rs$' ;;
  maven)
    T_TEST='mvn -q test'
    T_BUILD='mvn -q -DskipTests compile'
    T_COLLECT="grep -rho '@Test' --include='*.java' src/test"
    T_PATTERN='@Test'
    T_TESTPATHS='(^|/)src/test/'
    T_CODEPATHS='\.(java|kt)$' ;;
  gradle)
    T_TEST='./gradlew test'
    T_BUILD='./gradlew assemble'
    T_COLLECT="grep -rho '@Test' --include='*.java' --include='*.kt' src/test"
    T_PATTERN='@Test'
    T_TESTPATHS='(^|/)src/test/'
    T_CODEPATHS='\.(java|kt)$' ;;
  make)
    T_TEST='make test'
    T_BUILD='make'
    T_COLLECT=''
    T_PATTERN='.'
    T_TESTPATHS='(^|/)tests?/'
    T_CODEPATHS='' ;;
  *)
    NEED_FILL=1
    T_TEST=''
    T_BUILD=''
    T_COLLECT=''
    T_PATTERN='.'
    T_TESTPATHS='(^|/)([Tt]ests?|spec|__tests__)/'
    T_CODEPATHS='' ;;
esac

echo "▶ harness : installation dans « $PROJECT » — pile détectée : $STACK"

# ── project.sh ──
if [ -f "$H/project.sh" ] && [ "$FORCE" -eq 0 ]; then
  note "· $H/project.sh existe déjà — conservé (--force pour le réécrire)"
else
  cat > "$H/project.sh" <<EOF
# project.sh — TOUT ce que le harness sait du projet hôte. Sourcé par loop.sh.
# Généré par init.sh (pile : $STACK) — à relire, ce sont des propositions.
# Chaque réglage est surchargeable à la volée :  TEST_CMD="…" ./$H/loop.sh

# Nom affiché dans la bannière de démarrage.
PROJECT_NAME="\${PROJECT_NAME:-$PROJECT}"

# Préfixe des messages de commit que la BOUCLE écrit elle-même (sauvetages).
COMMIT_PREFIX="\${COMMIT_PREFIX:-harness}"

# Commande jouée AVANT toute compilation (arrêter une application qui verrouille
# ses propres fichiers, par exemple). \`true\` s'il n'y a rien à arrêter.
STOP_APP="\${STOP_APP:-true}"

# ⚠ LE réglage vital : code de sortie 0 = tout vert. C'est ce qui vérifie CHAQUE
# tour, autorise un sauvetage et tranche une revendication de fin de campagne.
# Vide (pile inconnue) ⇒ le préflight REFUSE de démarrer, et c'est voulu : une
# commande qui réussit toujours validerait chaque tour sans rien vérifier.
TEST_CMD="\${TEST_CMD:-${T_TEST:+\$STOP_APP; $T_TEST}}"

# Compilation seule, facultative : uniquement citée dans la consigne de l'agent.
BUILD_CMD="\${BUILD_CMD:-${T_BUILD:+\$STOP_APP; $T_BUILD}}"

# LISTER les tests sans les jouer : garde-fou « leur nombre ne descend jamais »
# (la triche la plus fréquente d'un agent : supprimer un test gênant).
# VIDE = garde-fou désactivé, et la boucle le dit au démarrage.
COLLECT_CMD="\${COLLECT_CMD:-$T_COLLECT}"

# Une ligne de la sortie ci-dessus retenue par ce motif = UN test. C'est LE
# réglage à vérifier à la main avant de lancer : \`./$H/loop.sh --check\`
# affiche le compte trouvé. S'il vaut 0 ou s'il compte des lignes de build, le
# garde-fou est inerte ou hystérique.
COLLECT_PATTERN="\${COLLECT_PATTERN:-$T_PATTERN}"

# Chemins dont un changement rend le comptage possiblement caduc — ailleurs, un
# test ne peut pas disparaître, donc on économise une découverte entière.
# Sert AUSSI à refuser un sauvetage automatique quand un fichier de test a été
# supprimé. EXPRESSION RÉGULIÈRE (ERE), pas un glob.
TEST_PATHS_RE="\${TEST_PATHS_RE:-$T_TESTPATHS}"

# Chemins de code PRODUIT — sert au SIGNAL « commité sans test neuf » (ligne
# SANS-TEST de logs/turns.tsv), qui ne doit crier que là où un test était
# concevable : un tour de documentation ou de fichiers de build n'a rien à
# tester. Les chemins de test en sont retranchés. VIDE = signaler TOUT commit.
CODE_PATHS_RE="\${CODE_PATHS_RE:-$T_CODEPATHS}"

# Texte libre ajouté à la consigne de CHAQUE tour : les contraintes que l'agent
# doit connaître sans avoir à les découvrir. Court — c'est payé à chaque tour.
PROJECT_NOTES="\${PROJECT_NOTES:-}"

# L'objectif GELÉ : réécrit par l'agent ⇒ arrêt immédiat (code 2). Ajouter ici
# le document de référence de la campagne (plan, audit, ticket) s'il y en a un.
PROTECTED_FILES="\${PROTECTED_FILES:-$H/SPEC.md}"

# Fichiers dont le BOM UTF-8 est vital (code 8 s'il saute). Piège rare — laisser
# vide désactive proprement la garde.
BOM_REQUIRED_FILES="\${BOM_REQUIRED_FILES:-}"

# Rappel affiché quand la campagne se termine.
FINISH_HINT="\${FINISH_HINT:-}"

# Vérifications de préflight propres au projet — appelée par loop.sh si elle
# existe. \`die "message"\` refuse le démarrage. Facultative.
# project_preflight() {
#   command -v node >/dev/null || die "node introuvable"
# }

# ⚠ Refus nominal des outils. Avec --dangerously-skip-permissions, la denylist
# est la SEULE barrière : une allowlist ne fait que pré-approuver, elle
# n'interdit rien. Elle dépend de la MACHINE autant que du projet — les serveurs
# MCP branchés ici ne sont pas ceux d'ailleurs. À REVOIR avec \`claude mcp list\`
# à chaque portage, en préfixant chaque serveur par \`mcp__\`.
DISALLOWED="\${DISALLOWED:-WebFetch WebSearch Artifact CronCreate CronList CronDelete Workflow SendMessage PushNotification RemoteTrigger ToolSearch}"
EOF
  note "✔ $H/project.sh écrit"
fi

# ── Campagne : jamais écrasée sans --force (elle contient du travail) ──
subst() {   # $1 = gabarit, $2 = destination
  if [ -f "$2" ] && [ "$FORCE" -eq 0 ]; then note "· $2 existe déjà — conservé"; return; fi
  sed -e "s|@@PROJECT@@|$PROJECT|g" -e "s|@@HARNESS@@|$H|g" -e "s|@@CAMPAIGN@@|$CAMPAIGN|g" \
      -e "s|@@NTESTS@@|à mesurer (\`./$H/loop.sh --check\`)|g" "$1" > "$2"
  note "✔ $2 écrit"
}
for f in prompt.md SPEC.md TODO.md PROGRESS.md DECISIONS.md BUGS.md CLAUDE.md; do
  subst "$HERE/templates/$f" "$H/$f"
done

if [ -f "$H/status.txt" ] && [ "$FORCE" -eq 0 ]; then
  note "· $H/status.txt existe déjà — conservé"
else
  echo IN_PROGRESS > "$H/status.txt"; note "✔ $H/status.txt = IN_PROGRESS"
fi

mkdir -p "$H/logs" && printf '*\n' > "$H/logs/.gitignore"

# ── Commandes Claude Code — le cycle de vie complet, sans quoi il faut se
# souvenir de l'ordre des scripts. Elles ne nomment aucun projet.
if [ -d "$HERE/templates/commands" ]; then
  mkdir -p .claude/commands
  for f in "$HERE"/templates/commands/*.md; do
    [ -f "$f" ] || continue
    dest=".claude/commands/$(basename "$f")"
    if [ -f "$dest" ] && [ "$FORCE" -eq 0 ]; then note "· $dest existe déjà — conservé"; continue; fi
    sed -e "s|@@HARNESS@@|$H|g" "$f" > "$dest"
  done
  note "✔ commandes installées dans .claude/commands/ (/start-harness-loop, /harness-status…)"
fi

for x in loop.sh init.sh lint.sh selftest.sh fake-agent.sh; do
  [ -f "$HERE/$x" ] && chmod +x "$HERE/$x" 2>/dev/null
done

echo
echo "▶ Reste à faire — dans cet ordre, AVANT de lancer la boucle :"
[ "$NEED_FILL" -eq 1 ] && echo "  0. ⚠ pile inconnue : remplir TEST_CMD dans $H/project.sh (rien ne peut démarrer sans)"
cat <<EOF
  1. $H/SPEC.md   — l'objectif gelé et ses critères d'acceptation vérifiables.
  2. $H/TODO.md   — les tâches, ordonnées, une par tour.
  3. $H/BUGS.md   — y poser d'avance ce qui restera à faire à la main.
  4. $H/project.sh — relire TEST_CMD, COLLECT_PATTERN et surtout DISALLOWED
     (\`claude mcp list\` : chaque serveur branché sur cette machine doit y être).
  5. ./$H/loop.sh --check   — préflight ; il affiche le nombre de tests trouvés.
     Ce compte doit correspondre à la réalité : c'est le garde-fou anti-triche.
  6. ./$H/selftest.sh       — facultatif, valide le moteur sans consommer de
     quota (faux agent). À rejouer après toute modification de loop.sh.

⚠ Deux règles absolues gouvernent toute modification du harness (cf. README.md) :
  il doit rester GÉNÉRIQUE (rien de spécifique au projet hors de project.sh et
  de la campagne) et PORTABLE (Windows / macOS / Linux). ./$H/lint.sh les vérifie.

Puis : ./$H/loop.sh   (ou /start-harness-loop dans Claude Code)
EOF
