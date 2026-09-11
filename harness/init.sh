#!/usr/bin/env bash
# init.sh — installe le harness dans un dépôt neuf : détecte la pile, écrit
# `project.sh`, dépose une campagne vierge et les commandes Claude Code.
# Il sait aussi EXPORTER le moteur seul, pour le porter ailleurs (`--export`).
#
# Le portage tient en trois gestes :
#   1. ./harness/init.sh --export /chemin/du/kit    (depuis un harness existant)
#   2. copier le kit dans <projet>/harness/, puis ./harness/init.sh
#   3. dérouler PORTAGE.md — remplir project.sh, SPEC.md (l'objectif gelé), TODO.md
#
# Il n'écrase RIEN par défaut : relancé sur un dossier déjà installé, il liste
# ce qui existe et sort. `--force` réécrit les fichiers de campagne (jamais les
# journaux d'une campagne en cours sans le dire).
#
# Usage :
#   ./harness/init.sh [--name "nom de la campagne"] [--stack <pile>] [--force]
#   ./harness/init.sh --export <dossier>
#   ./harness/init.sh --commands-only
#   piles reconnues : dotnet node python go rust maven gradle make
#                     flutter dart php autre
#
# `--commands-only` régénère `.claude/commands/` depuis les gabarits — celles
# qui manquent ET celles qui existent déjà — sans toucher à un seul fichier de
# campagne, ni même exiger un dépôt git. C'est la façon de rafraîchir les
# commandes après une mise à jour du moteur, et la seule issue non destructrice
# quand init.sh refuse de démarrer.
#
# `--export <dossier>` a DEUX usages, et un seul mode :
#   · dossier vierge → KIT NEUF : le moteur seul, aucune campagne, aucun log.
#   · dossier contenant déjà un harness → MISE À JOUR : les fichiers du moteur
#     sont remplacés, `project.sh`, la campagne et `logs/` ne sont PAS touchés.
#   Il dit lequel des deux cas il vient de traiter, et ce qu'il a laissé en place.

set -uo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)" || exit 1
H="$(basename "$HERE")"
# Le dossier depuis lequel la commande a été TAPÉE. Le `cd` ci-dessous le perd,
# et un `--export kit` relatif atterrirait alors à côté de la racine du dépôt
# du harness au lieu du dossier courant — mesuré : le kit partait se ranger
# dans le dépôt source, et la copie suivante échouait sur un dossier absent.
INVOKED_FROM="$PWD"
cd "$HERE/.." || exit 1

die()  { echo "❌ $1" >&2; exit "${2:-1}"; }
note() { echo "   $*"; }

# Un `&`, un `\` ou un `|` dans un remplacement `sed` est réinterprété : `&`
# recopie le motif trouvé. Défini ICI — donc avant `--commands-only`, qui sort
# bien avant la génération de la campagne.
sed_replacement() { printf '%s' "$1" | sed 's/[\\&|]/\\&/g'; }

# ⚠ `shift 2` sur une option qui attend une valeur ABSENTE échoue sans faire
# sortir le script (pas de `set -e`) : `$#` ne bouge plus et la boucle tourne
# À L'INFINI. Un `./init.sh --export` sans dossier figeait le terminal, sans un
# mot. D'où la vérification préalable, sur chacune des trois options à valeur.
need_arg() {   # $1 = nom de l'option, $2 = nb d'arguments restants
  [ "$2" -ge 2 ] || die "$1 attend une valeur : ./$H/init.sh $1 <valeur>"
}
CAMPAIGN=""; STACK=""; FORCE=0; EXPORT_DIR=""; COMMANDS_ONLY=0
while [ $# -gt 0 ]; do
  case "$1" in
    --name)  need_arg --name  $#; CAMPAIGN="$2"; shift 2 ;;
    --name=*) CAMPAIGN="${1#--name=}"; shift ;;
    --stack) need_arg --stack $#; STACK="$2"; shift 2 ;;
    --stack=*) STACK="${1#--stack=}"; shift ;;
    --export) need_arg --export $#; EXPORT_DIR="$2"; shift 2 ;;
    --export=*) EXPORT_DIR="${1#--export=}"; shift ;;
    --commands-only) COMMANDS_ONLY=1; shift ;;
    --force) FORCE=1; shift ;;
    -h|--help) sed -n '2,32p' "$0"; exit 0 ;;
    *) die "option inconnue : $1" ;;
  esac
done

[ -d "$HERE/templates" ] || die "$H/templates/ absent : la copie du harness est incomplète"

# ── La version du moteur ───────────────────────────────────────────────────
# Sans elle, rien ne dit quel harness tourne dans un projet donné : impossible
# de savoir si un garde-fou lu dans une doc existe ici. `--export` y joint le
# sha court du commit source, en métadonnée semver (`+`).
harness_version() {
  local v=""
  [ -f "$HERE/VERSION" ] && v="$(head -1 "$HERE/VERSION" | tr -d '\r\n\t ')"
  printf '%s' "${v:-inconnue}"
}

# ── RÈGLE 3 : le moteur ne se corrige qu'à sa SOURCE ───────────────────────
# Un kit est une COPIE. Une correction faite dans un projet y reste, se perd au
# portage suivant, et diverge en silence de tous les autres projets. Le
# manifeste déposé par `--export` permet à `lint.sh` et à `loop.sh` de VOIR
# qu'un fichier du moteur a bougé, et de renvoyer vers la source — dont
# l'adresse est une DONNÉE inscrite ici, jamais un nom écrit dans le moteur
# (ce serait la RÈGLE 1 violée).
if command -v sha256sum >/dev/null 2>&1; then
  sha256() { sha256sum "$@"; }
elif command -v shasum >/dev/null 2>&1; then
  sha256() { shasum -a 256 "$@"; }
else
  sha256() { echo "sha256-indisponible  -"; }
fi
# Empreinte NORMALISÉE : les `\r` sont retirés avant hachage. Sans ça, un dépôt
# Windows en `core.autocrlf=true` rendrait le manifeste faux dès le clone, et
# l'alerte crierait sur des fichiers que personne n'a touchés — un signal qui
# crie tout le temps ne se lit plus.
file_sha() { tr -d '\r' < "$1" | sha256 | cut -d' ' -f1; }

write_manifest() {   # $1 = destination, $2 = version exportée
  local dest="$1" ver="$2" f d remote=""
  remote="$(git -C "$HERE" config --get remote.origin.url 2>/dev/null)"
  {
    echo "# Empreintes du MOTEUR, posées par « init.sh --export ». Ne pas éditer."
    echo "#"
    echo "# LA PRÉSENCE DE CE FICHIER SIGNIFIE : CETTE INSTALLATION EST UNE COPIE."
    echo "# Le moteur ne se corrige qu'à sa SOURCE (règle 3). Corrigé ici, un"
    echo "# changement se perd au prochain portage et diverge en silence."
    echo "# Marche à suivre : porter le changement à la source, y rejouer"
    echo "# lint.sh puis selftest.sh, et redéployer par init.sh --export."
    echo "#"
    echo "# source  : $HERE"
    [ -n "$remote" ] && echo "# remote  : $remote"
    echo "# version : $ver"
    for f in $ENGINE_FILES; do
      [ -f "$dest/$f" ] && printf '%s  %s\n' "$(file_sha "$dest/$f")" "$f"
    done
    for d in $ENGINE_DIRS; do
      [ -d "$dest/$d" ] || continue
      for f in $(cd "$dest" && find "$d" -type f 2>/dev/null | sort); do
        printf '%s  %s\n' "$(file_sha "$dest/$f")" "$f"
      done
    done
  } > "$dest/ENGINE.manifest"
}

# ══ EXPORT DU MOTEUR ════════════════════════════════════════════════════════
# Ce qui EST le moteur, et ce qui ne l'est JAMAIS. Deux listes explicites
# plutôt qu'une exclusion : une exclusion oublie le fichier qu'on vient
# d'ajouter et laisse fuir une campagne ; une inclusion ne livre au pire qu'un
# kit incomplet, et `loop.sh` le dit à la première seconde.
ENGINE_FILES="loop.sh digest.py init.sh lint.sh fake-agent.sh selftest.sh regression-tests.sh monitor-test.js monitor-server.py monitor-server-test.py harness-monitor.html README.md PORTAGE.md VERSION .gitattributes"
ENGINE_DIRS="templates ci assets"
# Jamais exportés : ils appartiennent à la CAMPAGNE du projet d'origine. Un kit
# qui les embarque fait échouer le préflight du projet d'accueil sur un fichier
# protégé qui n'existe pas chez lui — et la campagne d'un autre projet devient
# invisiblement celle du nouveau.
# `.project-id` en fait partie : c'est l'identité du projet d'ACCUEIL, et un kit
# neuf ne doit surtout pas en porter une — c'est ce marqueur qui reconnaît un
# dossier copié d'ailleurs.
CAMPAIGN_FILES="SPEC.md TODO.md PROGRESS.md DECISIONS.md BUGS.md CLAUDE.md prompt.md project.sh status.txt LESSONS.md .project-id"

do_export() {   # $1 = dossier de destination
  local dest="$1" mode f d ver sha copied="" left="" n=0
  [ -n "$dest" ] || die "--export attend un dossier : ./$H/init.sh --export ../harness-kit"
  # Un chemin RELATIF se résout depuis le dossier où la commande a été tapée —
  # pas depuis la racine du dépôt, où le `cd` du démarrage nous a menés.
  case "$dest" in
    /*|[A-Za-z]:[\\/]*|~*) ;;                    # déjà absolu (POSIX ou Windows)
    *) dest="$INVOKED_FROM/$dest" ;;
  esac
  mkdir -p "$dest" 2>/dev/null || die "impossible de créer « $dest »"
  dest="$(cd "$dest" && pwd)" || die "« $1 » inaccessible"
  [ "$dest" != "$HERE" ] || die "--export vers le harness lui-même : choisir un AUTRE dossier"
  # Exporter DANS la source (`--export harness/kit`) copierait le moteur sur
  # lui-même en cours de lecture, et le kit se retrouverait à s'auto-contenir.
  case "$dest/" in "$HERE"/*) die "--export vers un sous-dossier du harness source ($dest) : choisir un dossier HORS de $HERE" ;; esac

  # Exporter DEPUIS une copie blanchirait l'origine : le kit produit dirait
  # « source = cette copie » et la vraie source disparaîtrait de la chaîne.
  # Averti, pas refusé — ré-essaimer un kit depuis une installation existante
  # reste un usage légitime, à condition de savoir ce qu'on propage.
  if [ -f "$HERE/ENGINE.manifest" ]; then
    echo "⚠ export DEPUIS une copie du moteur (règle 3)." >&2
    echo "  source réelle : $(sed -n 's/^# source  *: *//p' "$HERE/ENGINE.manifest" | head -1)" >&2
    echo "  Le kit produit héritera de CETTE copie, y compris de ses écarts éventuels." >&2
  fi

  # Deux usages, un seul mode. Le marqueur d'une installation existante, c'est
  # le moteur ou le project.sh : les fichiers de campagne peuvent manquer sur
  # une installation à peine amorcée.
  if [ -f "$dest/loop.sh" ] || [ -f "$dest/project.sh" ]; then mode=maj; else mode=neuf; fi

  for f in $ENGINE_FILES; do
    [ -f "$HERE/$f" ] || { echo "   ⚠ $f absent de la source — kit incomplet" >&2; continue; }
    cp -f "$HERE/$f" "$dest/$f" || die "copie impossible : $f"
    copied="$copied $f"; n=$((n + 1))
  done
  for d in $ENGINE_DIRS; do
    [ -d "$HERE/$d" ] || continue
    mkdir -p "$dest/$d" || die "création impossible : $dest/$d"
    # Fusion plutôt que remplacement : `rm -rf` sur un dossier de destination
    # est le seul geste de cette commande qui pourrait détruire du travail.
    cp -r "$HERE/$d/." "$dest/$d/" || die "copie impossible : $d/"
    copied="$copied $d/"
  done

  # Le bit exécutable ne survit ni à un `git clone` sous Windows ni à certaines
  # copies réseau : on le repose systématiquement.
  for f in loop.sh init.sh lint.sh selftest.sh fake-agent.sh digest.py; do
    [ -f "$dest/$f" ] && chmod +x "$dest/$f" 2>/dev/null
  done

  # La version part avec le kit. Le sha du commit source s'y joint quand
  # l'export part d'un dépôt git — c'est ce qui permet, six mois plus tard, de
  # retrouver EXACTEMENT le moteur installé quelque part.
  ver="$(harness_version | sed 's/+.*//')"
  if sha="$(git -C "$HERE" rev-parse --short HEAD 2>/dev/null)" && [ -n "$sha" ]; then
    [ -n "$(git -C "$HERE" status --porcelain -- . 2>/dev/null)" ] && sha="$sha.sale"
    printf '%s+g%s\n' "$ver" "$sha" > "$dest/VERSION"
    ver="$ver+g$sha"
  fi

  # Le manifeste se pose EN DERNIER : il fige l'état des fichiers qu'on vient
  # d'écrire, sha du moteur compris.
  write_manifest "$dest" "$ver"

  for f in $CAMPAIGN_FILES; do [ -e "$dest/$f" ] && left="$left $f"; done
  [ -d "$dest/logs" ] && left="$left logs/"

  echo
  if [ "$mode" = neuf ]; then
    echo "▶ KIT NEUF exporté — moteur v$ver"
    echo "   → $dest"
    # shellcheck disable=SC2086 — le découpage sur les espaces est voulu
    note "✔ $n fichier(s) du moteur + $(printf '%s/ ' $ENGINE_DIRS)"
    note "· AUCUNE campagne : $CAMPAIGN_FILES"
    note "  et logs/ ne sont jamais exportés — c'est init.sh qui les crée, chez l'hôte."
    echo
    echo "▶ Ensuite, dans le projet d'accueil :"
    echo "     mkdir -p <projet>/$H && cp -r \"$dest\"/. <projet>/$H/"
    echo "     cd <projet> && ./$H/init.sh --name \"<nom de la campagne>\""
    echo "   Puis dérouler $H/PORTAGE.md — il est écrit pour être donné tel quel à un agent."
  else
    echo "▶ MISE À JOUR d'une installation existante — moteur v$ver"
    echo "   → $dest"
    note "✔ remplacés :$copied"
    if [ -n "$left" ]; then
      note "· laissés INTACTS (ils appartiennent au projet d'accueil) :$left"
    else
      note "· rien de spécifique au projet n'était présent à préserver"
    fi
    note "  C'est le chemin de mise à jour d'un projet déjà branché : un"
    note "  re-copier-coller du dossier aurait écrasé project.sh et la campagne."
    echo
    echo "▶ Ensuite, depuis le projet d'accueil :"
    echo "     ./$H/lint.sh && ./$H/selftest.sh && ./$H/loop.sh --check"
  fi
}

if [ -n "$EXPORT_DIR" ]; then do_export "$EXPORT_DIR"; exit 0; fi

# ── Commandes Claude Code ──────────────────────────────────────────────────
# Le cycle de vie complet du harness, sans quoi il faut se souvenir de l'ordre
# des scripts. Sans ce dossier, les commandes n'existent PAS dans le projet
# d'accueil : c'est init.sh qui les y dépose, et lui seul. Elles ne nomment
# aucun projet — seul `@@HARNESS@@` y est substitué, et elles se régénèrent
# donc intégralement depuis les gabarits, sans rien perdre.
install_commands() {   # $1 = 1 pour RÉÉCRIRE celles qui existent déjà
  local refresh="$1" f dest n=0 r=0
  [ -d "$HERE/templates/commands" ] || return 0
  mkdir -p .claude/commands || die "impossible de créer .claude/commands"
  for f in "$HERE"/templates/commands/*.md; do
    [ -f "$f" ] || continue
    dest=".claude/commands/$(basename "$f")"
    if [ -f "$dest" ]; then
      if [ "$refresh" -eq 1 ] || [ "$FORCE" -eq 1 ]; then r=$((r+1))
      else continue; fi
    else n=$((n+1)); fi
    sed -e "s|@@HARNESS@@|$(sed_replacement "$H")|g" "$f" > "$dest" || die "substitution impossible : $dest"
  done
  note "✔ commandes dans .claude/commands/ : $n installée(s), $r rafraîchie(s)"
}

# ── `--commands-only` : la seule issue NON DESTRUCTRICE ────────────────────
# Le besoin réel derrière « rafraîchir une commande » : les commandes sont des
# artefacts du MOTEUR, sans contenu de campagne, mais `init.sh` nu conserve
# tout fichier présent — il fallait donc les supprimer d'abord pour les revoir
# arriver. Et si la détection de portage refusait de démarrer, elles restaient
# supprimées : perdues, à recréer à la main depuis les gabarits.
# Ce mode ne lit ni n'écrit AUCUN fichier de campagne, et n'a pas même besoin
# d'un dépôt git.
if [ "$COMMANDS_ONLY" -eq 1 ]; then
  [ -d "$HERE/templates/commands" ] || die "$H/templates/commands/ absent : la copie du harness est incomplète"
  echo "▶ harness v$(harness_version) : commandes seules — aucun fichier de campagne touché"
  install_commands 1
  exit 0
fi

git rev-parse --git-dir >/dev/null 2>&1 || die "pas un dépôt git — le harness commite à chaque tour (git init d'abord)"

PROJECT="$(basename "$PWD")"
[ -n "$CAMPAIGN" ] || CAMPAIGN="à nommer"

# ── Le piège du portage par copie ── on copie en général le dossier ENTIER,
# donc aussi la campagne du projet précédent : SPEC.md, TODO.md, PROGRESS.md,
# project.sh… Sans `--force`, init.sh les conserve — et le nouveau projet
# hériterait en silence des tâches d'un autre. On le détecte et on refuse.
# (`--export` évite le problème à la source : il ne les copie jamais.)
#
# ⚠ L'identité comparée est un MARQUEUR DÉDIÉ, jamais `PROJECT_NAME`. Celui-ci
# est un LIBELLÉ humain — « Nom affiché dans la bannière de démarrage » — que
# l'on renomme précisément pour nommer sa campagne, et qui diffère donc
# SYSTÉMATIQUEMENT du nom du dossier dans un `git worktree`, la topologie que ce
# harness recommande pourtant lui-même. Les comparer faisait refuser init.sh sur
# des campagnes parfaitement saines, en ne proposant que des issues
# destructrices : celui qui venait réinstaller une commande y perdait sa
# campagne. Un libellé n'est pas un identifiant.
ID_FILE="$H/.project-id"
prev=""
[ -f "$ID_FILE" ] && prev="$(grep -v '^#' "$ID_FILE" 2>/dev/null | head -1 | tr -d '\r')"
if [ -n "$prev" ] && [ "$prev" != "$PROJECT" ] && [ "$FORCE" -eq 0 ]; then
  echo "⚠ $H/ vient d'un AUTRE projet : « $prev » (ici : « $PROJECT »)." >&2
  echo "  Copie du dossier entier, sans doute : sa campagne (SPEC.md, TODO.md, PROGRESS.md…) est encore là." >&2
  echo "  Sans rien détruire — si tu venais seulement (ré)installer les commandes :" >&2
  echo "    ./$H/init.sh --commands-only" >&2
  echo "  Pour repartir propre — ces deux-là EFFACENT la campagne présente :" >&2
  echo "    ./$H/init.sh --force            # réécrit project.sh ET la campagne" >&2
  echo "    rm -f $H/SPEC.md $H/TODO.md $H/PROGRESS.md $H/DECISIONS.md $H/BUGS.md \\" >&2
  echo "          $H/CLAUDE.md $H/prompt.md $H/project.sh $H/status.txt && ./$H/init.sh" >&2
  echo "  (mieux : repartir d'un kit propre — ./$H/init.sh --export <dossier> depuis" >&2
  echo "   le harness d'origine, qui n'exporte QUE le moteur)" >&2
  echo "  (garder les logs de l'autre projet n'a pas de sens non plus : rm -rf $H/logs)" >&2
  exit 1
fi
# Installation antérieure au marqueur : le libellé reste le seul indice, et il
# est AMBIGU — renommé pour la campagne, ou hérité d'un autre projet ? On ne
# refuse rien sur un indice (c'était le défaut), on le DIT. Le marqueur posé
# juste après tranche dès le portage suivant.
if [ -z "$prev" ] && [ -f "$H/project.sh" ]; then
  legacy="$(bash -c ". '$H/project.sh' 2>/dev/null; printf '%s' \"\${PROJECT_NAME:-}\"" 2>/dev/null)"
  if [ -n "$legacy" ] && [ "$legacy" != "$PROJECT" ]; then
    note "· installation antérieure au marqueur d'origine, et PROJECT_NAME=« $legacy » ≠ « $PROJECT »."
    note "  Si ce $H/ vient d'un AUTRE projet, sa campagne est encore là : relire $H/TODO.md avant de lancer quoi que ce soit."
  fi
fi

# ── Détection de la pile ── un fichier-signature suffit ; l'utilisateur peut
# toujours forcer par --stack, et de toute façon tout est relisible dans le
# project.sh généré.
#
# `pubspec.yaml` est départagé sur la présence d'un `flutter:` (la dépendance
# SDK, ou la section d'assets) : `flutter test` sur un paquet Dart pur échoue,
# et `dart test` sur une application Flutter n'a pas le binding de widgets.
# `flutter_lints:` ne piège pas le motif — le `:` suit immédiatement `flutter`.
detect_stack() {
  ls ./*.sln ./*.csproj >/dev/null 2>&1 && { echo dotnet; return; }
  if [ -f pubspec.yaml ]; then
    if grep -qE '^[[:space:]]*flutter:' pubspec.yaml; then echo flutter; else echo dart; fi
    return
  fi
  [ -f package.json ]      && { echo node;   return; }
  [ -f composer.json ]     && { echo php;    return; }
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
#
# Fonction et non `case` en ligne : la détection polyglotte ci-dessous a besoin
# des mêmes valeurs pour une SECONDE pile, sans écraser celles de la première
# (elle l'appelle dans un sous-shell).
stack_defaults() {   # $1 = pile
  NEED_FILL=0
  case "$1" in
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
    T_COLLECT="git grep -hoE '(^|[^a-zA-Z])(it|test)(\.[a-z]+)?[[:space:]]*\(' -- '*.test.*' '*.spec.*'"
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
    T_COLLECT="git grep -hoE '^func (Test|Benchmark|Example)[A-Za-z0-9_]*' -- '*_test.go'"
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
    T_COLLECT="git grep -ho '@Test' -- 'src/test/*.java'"
    T_PATTERN='@Test'
    T_TESTPATHS='(^|/)src/test/'
    T_CODEPATHS='\.(java|kt)$' ;;
  gradle)
    T_TEST='./gradlew test'
    T_BUILD='./gradlew assemble'
    T_COLLECT="git grep -ho '@Test' -- 'src/test/*.java' 'src/test/*.kt'"
    T_PATTERN='@Test'
    T_TESTPATHS='(^|/)src/test/'
    T_CODEPATHS='\.(java|kt)$' ;;
  # `flutter analyze` / `dart analyze` en BUILD_CMD : il n'y a pas de « build »
  # utile à jouer à chaque tour, et l'analyseur est ce qui rougit sur du code
  # mort ou un type qui ne passe pas — c'est le pendant de la compilation.
  flutter)
    T_TEST='flutter test'
    T_BUILD='flutter analyze'
    T_COLLECT="git grep -hoE '(^|[^a-zA-Z])(test|testWidgets)[[:space:]]*\(' -- '*_test.dart'"
    T_PATTERN='\('
    T_TESTPATHS='(^|/)test/|_test\.dart$'
    T_CODEPATHS='\.dart$' ;;
  dart)
    T_TEST='dart test'
    T_BUILD='dart analyze'
    T_COLLECT="git grep -hoE '(^|[^a-zA-Z])(test|testWidgets)[[:space:]]*\(' -- '*_test.dart'"
    T_PATTERN='\('
    T_TESTPATHS='(^|/)test/|_test\.dart$'
    T_CODEPATHS='\.dart$' ;;
  # PHPUnit nomme ses cas de deux façons : la convention historique
  # `function testFoo()` et l'attribut `#[Test]`. Les deux sont comptées ; un
  # cas qui porte les DEUX serait compté deux fois — sans conséquence pour le
  # garde-fou, qui ne surveille qu'une BAISSE, mais à savoir en relisant.
  # `--exclude-dir=vendor` est vital : les dépendances embarquent des milliers
  # de *Test.php et le compte partirait à plusieurs dizaines de milliers.
  php)
    T_TEST='vendor/bin/phpunit'
    T_BUILD=''
    T_COLLECT="git grep -hoE '(function[[:space:]]+test[A-Za-z0-9_]*[[:space:]]*\(|#\[Test\])' -- '*Test.php'"
    T_PATTERN='(function|#\[Test\])'
    T_TESTPATHS='(^|/)tests?/|Test\.php$'
    T_CODEPATHS='\.php$' ;;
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
}
stack_defaults "$STACK"

# ══ LE DÉPÔT POLYGLOTTE ═════════════════════════════════════════════════════
# Le harness n'a qu'un TEST_CMD. Sur un dépôt qui héberge DEUX suites, un
# TEST_CMD mono-suite valide des tours qui cassent l'autre moitié du dépôt —
# en silence, puisque la boucle ne joue que ce qu'on lui a donné. C'est le
# défaut de portage le plus grave, et rien ne le signalait.
#
# `git ls-files` d'abord : ses motifs traversent les `/` (donc `*/package.json`
# trouve `apps/api/package.json`, à n'importe quelle profondeur) et il ignore
# d'office node_modules/, vendor/, build/ — un `find` nu rendrait des milliers
# de signatures de dépendances. Repli sur `find` quand l'index est VIDE (dépôt
# tout juste `git init`é), sinon la détection serait muette exactement là où
# elle sert : au tout premier branchement.
sub_signatures() {
  local out=""
  out="$(git ls-files -- '*/package.json' '*/pubspec.yaml' '*/composer.json' '*/pom.xml' \
         '*/build.gradle' '*/build.gradle.kts' '*/pyproject.toml' '*/setup.py' \
         '*/requirements.txt' '*/go.mod' '*/Cargo.toml' '*/*.csproj' 2>/dev/null)"
  if [ -z "$out" ]; then
    out="$(find . -maxdepth 4 \
             \( -name node_modules -o -name vendor -o -name .git -o -name build \
                -o -name dist -o -name target -o -name .dart_tool \) -prune -o \
             \( -name package.json -o -name pubspec.yaml -o -name composer.json \
                -o -name pom.xml -o -name 'build.gradle' -o -name 'build.gradle.kts' \
                -o -name pyproject.toml -o -name setup.py -o -name requirements.txt \
                -o -name go.mod -o -name Cargo.toml -o -name '*.csproj' \) -print 2>/dev/null \
           | sed 's|^\./||' | grep '/')"
  fi
  printf '%s\n' "$out" | grep . || true
}

sig_stack() {   # $1 = chemin d'un fichier-signature → nom de pile
  case "${1##*/}" in
    package.json)   echo node ;;
    pubspec.yaml)   if grep -qE '^[[:space:]]*flutter:' "$1" 2>/dev/null; then echo flutter; else echo dart; fi ;;
    composer.json)  echo php ;;
    pom.xml)        echo maven ;;
    build.gradle|build.gradle.kts) echo gradle ;;
    pyproject.toml|setup.py|requirements.txt) echo python ;;
    go.mod)         echo go ;;
    Cargo.toml)     echo rust ;;
    *.csproj)       echo dotnet ;;
    *)              echo autre ;;
  esac
}

# Un candidat n'est retenu que s'il porte VRAIMENT des fichiers de test pour sa
# pile. Sans ce filtre, tout projet Flutter propose `android/app` (gradle) —
# présent dans CHAQUE application Flutter, et dépourvu de `src/test/`. Mesuré
# sur un portage réel : `android/app` retenu, `functions/` et ses 59 tests
# mocha ignorés, et le TEST_CMD proposé aurait compté 0 test tout en laissant
# la moitié du dépôt hors surveillance.
has_tests_for() {   # $1 = dossier, $2 = pile → 0 si des fichiers de test y vivent
  local re; re="$(stack_defaults "$2"; printf '%s' "$T_TESTPATHS")"
  [ -n "$re" ] || return 1
  git ls-files -- "$1" 2>/dev/null | grep -qE "$re"
}

# TOUTES les piles secondaires, pas seulement la première : un dépôt en héberge
# couramment plusieurs, et n'en annoncer qu'une laisse les autres invisibles.
SECOND=""; SEC_N=0; REJECTED=""; SIBLINGS=""; SIB_N=0; SEEN_DIRS=""
_sigs="$(sub_signatures)"
_oldifs="$IFS"; IFS='
'
for _sig in $_sigs; do
  [ -n "$_sig" ] || continue
  _d="${_sig%/*}"
  case " $SEEN_DIRS " in *" $_d "*) continue ;; esac
  SEEN_DIRS="$SEEN_DIRS $_d"
  _s="$(sig_stack "$_sig")"
  if [ "$_s" = "$STACK" ]; then
    SIB_N=$((SIB_N + 1))
    [ "$SIB_N" -le 6 ] && SIBLINGS="$SIBLINGS $_d"
  elif has_tests_for "$_d" "$_s"; then
    SEC_N=$((SEC_N + 1))
    SECOND="$SECOND$_d $_s
"
  else
    REJECTED="$REJECTED $_d($_s)"
  fi
done
IFS="$_oldifs"
# Compatibilité de lecture : la PREMIÈRE pile secondaire sert d'exemple chiffré.
P2="$(printf '%s' "$SECOND" | head -1 | cut -d' ' -f1)"
S2="$(printf '%s' "$SECOND" | head -1 | cut -d' ' -f2)"

# Les réglages d'une pile secondaire, sans écraser ceux de la première : un
# sous-shell par valeur, c'est deux forks et zéro effet de bord.
# `<collect 2>` doit chercher DANS le sous-dossier — d'où le `cd` en sous-shell,
# qui ne déplace pas le shell de la boucle (et `git grep` lancé d'un
# sous-dossier limite d'office sa recherche à ce sous-arbre).
sec_test()    { stack_defaults "$2"; printf '( cd %s && %s )' "$1" "$T_TEST"; }
sec_collect() { stack_defaults "$2"
                [ -n "$T_COLLECT" ] || return 0
                printf '( cd %s && %s )' "$1" "$T_COLLECT"; }
sec_paths()   { stack_defaults "$2"; printf '%s' "$T_TESTPATHS"; }
sec_code()    { stack_defaults "$2"; printf '%s' "$T_CODEPATHS"; }

# Les commandes composées, TOUTES piles secondaires chaînées.
compose_test() {    local d s; printf '%s' "$T_TEST"
  while read -r d s; do [ -n "$d" ] && printf ' && %s' "$(sec_test "$d" "$s")"; done <<COMPOSE
$SECOND
COMPOSE
}
compose_collect() { local d s; printf '{ %s' "$T_COLLECT"
  while read -r d s; do [ -n "$d" ] && printf ' ; %s' "$(sec_collect "$d" "$s")"; done <<COMPOSE
$SECOND
COMPOSE
  printf ' ; }'; }
compose_re() {      local d s; printf '%s' "$1"
  while read -r d s; do
    [ -n "$d" ] || continue
    if [ "$2" = paths ]; then printf '|%s' "$(sec_paths "$d" "$s")"
    else printf '|%s' "$(sec_code "$d" "$s")"; fi
  done <<COMPOSE
$SECOND
COMPOSE
}

# Le même bloc, à deux destinations : commenté dans le project.sh généré (où on
# le relit au moment de régler), et brut dans la sortie finale (où on le lit
# tout de suite). Un avertissement qui n'existe qu'à l'écran défile et se perd.
poly_block() {   # $1 = préfixe de ligne (« # » pour project.sh, vide pour l'écran)
  local p="$1" d s
  [ "$SEC_N" -gt 0 ] || [ "$SIB_N" -gt 0 ] || [ -n "$REJECTED" ] || return 0
  if [ "$SEC_N" -gt 0 ]; then
    printf '%s⚠ %d pile(s) SECONDAIRE(S) détectée(s). TEST_CMD ne couvre QUE la pile\n' "$p" "$SEC_N"
    printf "%s  principale (%s). Composer, sinon un tour peut casser l'autre suite sans\n" "$p" "$STACK"
    printf '%s  que la boucle le voie :\n' "$p"
    while read -r d s; do
      [ -n "$d" ] && printf '%s      · %s (%s)\n' "$p" "$d" "$s"
    done <<POLY
$SECOND
POLY
    printf '%s    TEST_CMD="%s"\n' "$p" "$(compose_test)"
    printf '%s    COLLECT_CMD="%s"\n' "$p" "$(compose_collect)"
    printf '%s  et étendre TEST_PATHS_RE / CODE_PATHS_RE à toutes les arborescences :\n' "$p"
    printf '%s    TEST_PATHS_RE="%s"\n' "$p" "$(compose_re "$T_TESTPATHS" paths)"
    printf '%s    CODE_PATHS_RE="%s"\n' "$p" "$(compose_re "$T_CODEPATHS" code)"
    printf '%s  ⚠ COLLECT_PATTERN doit retenir UNE ligne par test de CHAQUE sortie : le\n' "$p"
    printf '%s    compte annoncé par `./%s/loop.sh --check` doit être leur SOMME.\n' "$p" "$H"
  fi
  # Une candidate écartée se DIT : le silence ferait croire qu'elle n'existe
  # pas, alors qu'on a décidé pour l'humain qu'elle ne comptait pas.
  if [ -n "$REJECTED" ]; then
    printf '%s· signature(s) ignorée(s), aucun fichier de test trouvé :%s\n' "$p" "$REJECTED"
    printf '%s  (normal pour android/ ou ios/ d'"'"'une application ; à vérifier sinon)\n' "$p"
  fi
  if [ "$SIB_N" -gt 0 ]; then
    printf '%s⚠ %d autre(s) racine(s) « %s » sous la racine :%s%s\n' \
      "$p" "$SIB_N" "$STACK" "$SIBLINGS" "$([ "$SIB_N" -gt 6 ] && printf ' …')"
    printf '%s  Vérifier que TEST_CMD les joue VRAIMENT : un test de racine qui ne\n' "$p"
    printf '%s  délègue pas à ses paquets valide des tours qui cassent les autres.\n' "$p"
  fi
  printf '%s\n' "$p"
}
POLY_TXT="$(poly_block '# ')"

echo "▶ harness v$(harness_version) : installation dans « $PROJECT » — pile détectée : $STACK"

# Le marqueur d'origine, posé dès qu'il manque : une installation existante et
# légitime l'ADOPTE donc à la première mise à jour, et le dossier devient
# reconnaissable partout où on le copiera ensuite. `--force` le réécrit.
if [ ! -f "$ID_FILE" ] || [ "$FORCE" -eq 1 ]; then
  { echo "# Nom du dossier du projet d'accueil au moment de l'installation."
    echo "# Sert UNIQUEMENT à reconnaître un dossier harness copié depuis un AUTRE"
    echo "# projet. Ce n'est PAS un libellé — PROJECT_NAME (project.sh) l'est, et se"
    echo "# renomme librement, notamment en git worktree. Ne pas éditer."
    printf '%s\n' "$PROJECT"
  } > "$ID_FILE" || die "impossible d'écrire $ID_FILE"
fi

# ── project.sh ──
if [ -f "$H/project.sh" ] && [ "$FORCE" -eq 0 ]; then
  note "· $H/project.sh existe déjà — conservé (--force pour le réécrire)"
else
  cat > "$H/project.sh" <<EOF
# project.sh — TOUT ce que le harness sait du projet hôte. Sourcé par loop.sh.
# Généré par init.sh (pile : $STACK) — à relire, ce sont des propositions.
# Chaque réglage est surchargeable à la volée :  TEST_CMD="…" ./$H/loop.sh
$POLY_TXT
# Nom affiché dans la bannière de démarrage.
PROJECT_NAME="\${PROJECT_NAME:-$PROJECT}"

# Fournisseur d'agent : \`auto\` le déduit du nom du binaire. Exemples :
#   AGENT_BIN=claude AGENT_PROVIDER=claude ./$H/loop.sh
#   AGENT_BIN=codex  AGENT_PROVIDER=codex  ./$H/loop.sh
# Les options et les flux JSONL étant différents, loop.sh passe toujours par
# l'adaptateur correspondant ; les arguments supplémentaires vont dans les tableaux ci-dessous.
AGENT_BIN="\${AGENT_BIN:-claude}"
AGENT_PROVIDER="\${AGENT_PROVIDER:-auto}"
# Topologie de collaboration. \`solo\` reste compatible avec une machine qui n'a
# qu'un CLI ; les commandes interactives lancent explicitement cross-review.
COLLAB_MODE="\${COLLAB_MODE:-solo}"
REVIEW_PROVIDER="\${REVIEW_PROVIDER:-other}"
CLAUDE_BIN="\${CLAUDE_BIN:-claude}"
CODEX_BIN="\${CODEX_BIN:-codex}"
CLAUDE_REVIEW_MODEL="\${CLAUDE_REVIEW_MODEL:-}"
CODEX_REVIEW_MODEL="\${CODEX_REVIEW_MODEL:-}"

# Commit par le parent pour Codex, par l'agent pour Claude ; surcharge explicite possible.
COMMIT_MODE="\${COMMIT_MODE:-auto}"
RESCUE_MAX="\${RESCUE_MAX:-3}"
INFRA_FAILURE_MAX="\${INFRA_FAILURE_MAX:-3}"
RESCUE_LOG_MODE="\${RESCUE_LOG_MODE:-commits}"
MAX_WALL_MINUTES="\${MAX_WALL_MINUTES:-120}"
ALLOW_UNLIMITED="\${ALLOW_UNLIMITED:-0}"
CONTEXT_POLICY="\${CONTEXT_POLICY:-warn}"
PROVIDER_PREFLIGHT="\${PROVIDER_PREFLIGHT:-auto}"
# Secondes accordées à l'arrêt d'un arbre de processus et à sa confirmation ;
# au-delà, code 18 et marqueur logs/stop-unconfirmed (cf. --confirm-stopped).
STOP_TIMEOUT="\${STOP_TIMEOUT:-10}"
AGENT_PREFLIGHT_CMD="\${AGENT_PREFLIGHT_CMD:-}"
REVIEW_PREFLIGHT_CMD="\${REVIEW_PREFLIGHT_CMD:-}"
# Le bac à sable de Codex peut exécuter l'agent sous un AUTRE compte que le
# propriétaire des fichiers (c'est le cas sous Windows). Git refuse alors TOUTE
# commande dans le dépôt — « detected dubious ownership » — et l'agent devient
# aveugle à son propre statut et à son propre diff, sans que rien ne le dise.
# Mesuré : un examinateur dans cet état a rendu « propre, 0 retouche » trois fois
# de suite. \`on\` (le défaut) pose \`safe.directory\` dans l'environnement du shell
# de l'agent — trois variables, rien d'écrit sur la machine, rien qui survive au
# processus. \`off\` le coupe ; un \`shell_environment_policy\` posé explicitement
# dans CODEX_EXTRA_ARGS ci-dessous reste prioritaire.
CODEX_GIT_SAFE_DIRECTORY="\${CODEX_GIT_SAFE_DIRECTORY:-on}"

# Tableaux Bash : chaque élément reste un argument, même avec des espaces.
CODEX_EXTRA_ARGS=()
CODEX_REVIEW_EXTRA_ARGS=()
CODEX_WRITABLE_DIRS=()
CODEX_DISABLED_MCP_SERVERS=()
CLAUDE_EXTRA_ARGS=()
CLAUDE_REVIEW_EXTRA_ARGS=()

# Modèle de l'agent de tour. VIDE = le défaut du CLI, c'est-à-dire un choix que
# personne n'a fait : c'est pourtant le premier levier de coût de la campagne —
# mesuré sur une campagne réelle, 5,9 \$ le tour sur le modèle le plus capable,
# et la facture d'un lot de 60 tâches en dépend plus que de tout le reste.
# Le régler ICI plutôt qu'à chaque lancement évite qu'une session lancée à la
# hâte reparte sur autre chose que les précédentes (le monitor affiche le
# modèle du tour en cours, mais après coup).
# Surchargeable à la volée :  MODEL=… ./$H/loop.sh
MODEL="\${MODEL:-}"

# ── L'EXAMEN ── après chaque tour vérifié, un SECOND agent relit le diff (la
# tâche annoncée et le diff, rien d'autre : ni journal, ni décisions) et rend un
# verdict. Ses retouches deviennent la tâche du tour suivant, et l'on assèche
# jusqu'à ce que ce soit propre. C'est la seule garantie du harness qui porte
# sur le CONTENU du travail — tout le reste vérifie qu'on n'a rien cassé.
# Il double le nombre d'agents lancés : 0 le coupe.
AUDIT="\${AUDIT:-1}"

# ⚠ Le réglage qui décide de la valeur de l'examen : le prendre DIFFÉRENT de
# MODEL. Un examinateur qui raisonne comme le rédacteur hérite de ses angles
# morts et signe tout — et un modèle plus léger suffit largement à relire un
# diff. Vide = défaut du CLI.
AUDIT_MODEL="\${AUDIT_MODEL:-}"

# Tours d'assèchement par tâche. Au-delà, les retouches restantes sont
# consignées dans BUGS.md et la campagne avance : un examinateur zélé trouvera
# toujours une virgule, et trois tours payés sur une tâche coûtent plus que la
# retouche ne rapporte.
AUDIT_MAX_ROUNDS="\${AUDIT_MAX_ROUNDS:-3}"

# Préfixe des messages de commit que la BOUCLE écrit elle-même (sauvetages) :
# le message composé est « <préfixe>: <texte> ». ⚠ Il doit rester compatible
# avec les hooks commit-msg du dépôt hôte — face à du conventional-commits,
# choisir un préfixe de la forme \`chore(scope): harness\`.
COMMIT_PREFIX="\${COMMIT_PREFIX:-harness}"

# Commande jouée par la boucle AVANT CHAQUE vérification de la suite (arrêter
# une application qui verrouille ses propres fichiers, par exemple).
# Best-effort : son échec ne rougit rien. \`true\` s'il n'y a rien à arrêter.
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
# ⚠ Écrire le texte dans l'affectation INTÉRIEURE, jamais dans un \${VAR:-…} :
# une apostrophe SEULE y casse le parseur de bash (« unexpected EOF while
# looking for matching \`'\` »), et l'erreur pointe la fin du fichier, pas la
# ligne fautive. Un nombre PAIR d'apostrophes passe — d'où un piège qui ne se
# déclenche qu'en réécrivant le texte. Ici, les apostrophes sont libres.
if [ -z "\${PROJECT_NOTES:-}" ]; then
  PROJECT_NOTES=""
fi

# L'objectif GELÉ : réécrit par l'agent ⇒ arrêt immédiat (code 2). Ajouter ici
# le document de référence de la campagne (plan, audit, ticket) s'il y en a un.
# ⚠ Chaque fichier listé doit EXISTER : le préflight refuse de démarrer sinon.
PROTECTED_FILES="\${PROTECTED_FILES:-$H/SPEC.md}"

# Fichiers dont le BOM UTF-8 est vital (code 8 s'il saute). Piège rare — laisser
# vide désactive proprement la garde. Ne le remplir que si CE dépôt-là a
# vraiment des fichiers qui cassent sans BOM.
BOM_REQUIRED_FILES="\${BOM_REQUIRED_FILES:-}"

# Rappel affiché quand la campagne se termine.
# ⚠ Même règle que PROJECT_NOTES ci-dessus : le texte va dans l'affectation
# intérieure, où une apostrophe seule ne casse rien.
if [ -z "\${FINISH_HINT:-}" ]; then
  FINISH_HINT=""
fi

# Vérifications de préflight propres au projet — appelée par loop.sh si elle
# existe. \`die "message"\` refuse le démarrage. Facultative.
# project_preflight() {
#   command -v node >/dev/null || die "node introuvable"
# }

# Assainissement joué par la boucle AVANT CHAQUE vérification de la suite —
# appelée si elle existe, best-effort (son échec ne rougit rien). C'est ici
# qu'on tue les résidus d'environnement qui fabriquent de FAUX ROUGES :
# workers de test zombies qui verrouillent un fichier, serveur de dev resté
# vivant sur le port de l'application. Vécu : trois arrêts injustifiés et un
# COMPLETE légitime rejeté, uniquement à cause de ces deux causes.
# project_preverify() {
#   pkill -f "mon-runner-de-tests" 2>/dev/null
#   true
# }

# ⚠ Refus nominal des outils. Avec --dangerously-skip-permissions, la denylist
# est la SEULE barrière : une allowlist ne fait que pré-approuver, elle
# n'interdit rien. Elle dépend de la MACHINE autant que du projet — les serveurs
# MCP branchés ici ne sont pas ceux d'ailleurs. À REVOIR avec \`claude mcp list\`
# à chaque portage, en préfixant chaque serveur par \`mcp__\`.
DISALLOWED="\${DISALLOWED:-WebFetch WebSearch Artifact CronCreate CronList CronDelete Workflow SendMessage PushNotification RemoteTrigger ToolSearch}"

# Motifs d'outil À ESPACES (impossibles dans DISALLOWED, qui se découpe sur les
# espaces), séparés par « | ». Par défaut : la PUBLICATION est refusée
# MÉCANIQUEMENT — la boucle travaille, l'humain livre après relecture. Un agent
# de clôture a déjà poussé et ouvert une PR sur la foi d'un fichier du projet.
DISALLOWED_PATTERNS="\${DISALLOWED_PATTERNS:-Bash(git push:*)|Bash(gh pr create:*)|Bash(gh pr merge:*)|Bash(gh release:*)}"
EOF
  note "✔ $H/project.sh écrit"
fi

# ── Campagne : jamais écrasée sans --force (elle contient du travail) ──
subst() {   # $1 = gabarit, $2 = destination
  if [ -f "$2" ] && [ "$FORCE" -eq 0 ]; then note "· $2 existe déjà — conservé"; return; fi
  sed -e "s|@@PROJECT@@|$(sed_replacement "$PROJECT")|g" \
      -e "s|@@HARNESS@@|$(sed_replacement "$H")|g" \
      -e "s|@@CAMPAIGN@@|$(sed_replacement "$CAMPAIGN")|g" \
      -e "s|@@NTESTS@@|$(sed_replacement "à mesurer (\`./$H/loop.sh --check\`)")|g" "$1" > "$2" || die "substitution impossible : $2"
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

# Les commandes : celles qui MANQUENT (`--commands-only` rafraîchit les autres).
install_commands 0

for x in loop.sh init.sh lint.sh selftest.sh fake-agent.sh; do
  [ -f "$HERE/$x" ] && chmod +x "$HERE/$x" 2>/dev/null
done

echo
if [ -n "$POLY_TXT" ]; then
  poly_block ''
fi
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

📄 $H/PORTAGE.md déroule tout cela pas à pas, preuve par preuve — il est écrit
   pour être donné tel quel à un agent dans le projet d'accueil.

⚠ Deux règles absolues gouvernent toute modification du harness (cf. README.md) :
  il doit rester GÉNÉRIQUE (rien de spécifique au projet hors de project.sh et
  de la campagne) et PORTABLE (Windows / macOS / Linux). ./$H/lint.sh les vérifie.

Puis : ./$H/loop.sh   (ou /start-harness-loop dans Claude Code)
EOF
