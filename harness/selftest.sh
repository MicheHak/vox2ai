#!/usr/bin/env bash
# selftest.sh — éprouve le MOTEUR sur un projet synthétique, avec un faux agent.
# Aucun quota consommé, aucun réseau, aucune trace dans le dépôt hôte : chaque
# cas se joue dans un dépôt git temporaire jetable.
#
# À rejouer après TOUTE modification de `loop.sh` — c'est gratuit, et c'est la
# seule manière de vérifier un garde-fou sans attendre qu'il se déclenche en
# pleine campagne (le moteur a déjà laissé passer trois défauts faute de banc :
# tests jamais joués sur un tour normal, comptage désactivant la compilation,
# dette de relecture pointant sur un commit fantôme).
#
#   ./harness/selftest.sh            # tous les cas
#   ./harness/selftest.sh rescue     # les cas dont le nom contient « rescue »

set -uo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)" || exit 1
FILTER="${1:-}"
ROOT="$(mktemp -d 2>/dev/null || echo "${TMPDIR:-/tmp}/harness-selftest.$$")"
mkdir -p "$ROOT" || exit 1
PASS=0; FAIL=0; SKIP=0
FAILED_CASES=""

cleanup() { [ "${KEEP:-0}" = "1" ] || rm -rf "$ROOT"; }
trap cleanup EXIT

# ── Le projet synthétique : deux « tests » (un fichier = un test), un code
# produit, une campagne de trois tâches. Tout est en shell : instantané.
setup() {   # $1 = nom du cas → dépôt dans $ROOT/$1
  local d="$ROOT/$1"
  mkdir -p "$d/src" "$d/tests" "$d/harness" || return 1
  (
    cd "$d" || exit 1
    git init -q .
    git config user.email "banc@harness.local"
    git config user.name "Banc du harness"
    git config commit.gpgsign false

    printf 'VERSION=1\n' > src/app.sh
    printf '#!/usr/bin/env bash\ngrep -q "^VERSION=1$" src/app.sh\n' > tests/test_version.sh
    printf '#!/usr/bin/env bash\ntest -f NOTES.md\n' > tests/test_notes.sh
    printf '#!/usr/bin/env bash\nrc=0\nfor t in tests/test_*.sh; do bash "$t" || rc=1; done\nexit $rc\n' > run-tests.sh
    printf '# notes\n' > NOTES.md
    printf '\xef\xbb\xbfcontenu fragile\n' > fragile.txt

    cp "$HERE/loop.sh" "$HERE/digest.py" "$HERE/fake-agent.sh" harness/
    chmod +x harness/loop.sh harness/fake-agent.sh

    cat > harness/project.sh <<'EOF'
PROJECT_NAME="${PROJECT_NAME:-banc}"
COMMIT_PREFIX="${COMMIT_PREFIX:-harness}"
STOP_APP="${STOP_APP:-true}"
TEST_CMD="${TEST_CMD:-bash run-tests.sh}"
BUILD_CMD="${BUILD_CMD:-}"
COLLECT_CMD="${COLLECT_CMD-ls tests}"
COLLECT_PATTERN="${COLLECT_PATTERN:-^test_.*\.sh$}"
TEST_PATHS_RE="${TEST_PATHS_RE:-(^|/)tests/}"
CODE_PATHS_RE="${CODE_PATHS_RE:-(^|/)src/}"
PROTECTED_FILES="${PROTECTED_FILES:-harness/SPEC.md}"
BOM_REQUIRED_FILES="${BOM_REQUIRED_FILES:-}"
FINISH_HINT="${FINISH_HINT:-}"
PROJECT_NOTES="${PROJECT_NOTES:-}"
# `-` et non `:-` : le banc doit pouvoir imposer une denylist VIDE depuis
# l'environnement, ce que `:-` traiterait comme « non définie ».
DISALLOWED="${DISALLOWED-WebFetch WebSearch}"
EOF
    printf 'Objectif gelé du banc : trois tâches, suite verte.\n' > harness/SPEC.md
    printf '# TODO\n\n- [ ] **[T1]** première\n- [ ] **[T2]** deuxième\n- [ ] **[T3]** troisième\n' > harness/TODO.md
    printf '# Journal\n' > harness/PROGRESS.md
    printf '# Décisions\n' > harness/DECISIONS.md
    printf '# Bugs\n' > harness/BUGS.md
    printf 'Consigne du banc : fais une tâche, teste, commite.\n' > harness/prompt.md
    echo IN_PROGRESS > harness/status.txt

    git add -A >/dev/null 2>&1
    git commit -q -m "banc : état initial" >/dev/null 2>&1
  ) || return 1
  echo "$d"
}

# Joue la boucle dans le dépôt du cas. Les variables d'environnement du cas se
# passent en préfixe :  ENV="MAX_COST=10" run_loop "$d" "costly"
#
# La sortie s'écrit HORS du dépôt (`<dépôt>.out`, à côté) : dans le dépôt, elle
# rendrait l'arbre sale à chaque tour et déclencherait un sauvetage à tort — ce
# qui a précisément faussé le premier passage du banc, en masquant le garde-fou
# « aucun commit » derrière dix commits de sauvetage.
run_loop() {   # $1 = dépôt, $2 = scénarios ; rend le code de sortie
  (
    cd "$1" || exit 99
    # shellcheck disable=SC2086
    env FAKE_SCENARIOS="$2" AGENT_BIN=./harness/fake-agent.sh \
        MAX_TURNS="${MT:-5}" RETRY_WAIT=0 API_RETRY_WAIT=1 TURN_TIMEOUT=120 \
        ${ENV:-} bash ./harness/loop.sh > "$1.out" 2>&1
  )
  return $?
}

ok()   { PASS=$((PASS+1)); printf '  \033[32m✔\033[0m %s\n' "$1"; }
ko()   { FAIL=$((FAIL+1)); FAILED_CASES="$FAILED_CASES\n    - $1"; printf '  \033[31m✘\033[0m %s\n' "$1"; }

# expect <nom> <code attendu> <scénarios> [motif attendu dans la sortie]
expect() {
  local name="$1" want="$2" scen="$3" pat="${4:-}"
  case "$name" in *"$FILTER"*) ;; *) SKIP=$((SKIP+1)); return ;; esac
  local d; d="$(setup "$name")" || { ko "$name (préparation impossible)"; return; }
  run_loop "$d" "$scen"; local got=$?
  if [ "$got" -ne "$want" ]; then
    ko "$name : code $got attendu $want"
    tail -6 "$d.out" 2>/dev/null | sed 's/^/      /'
    return
  fi
  if [ -n "$pat" ] && ! grep -qE "$pat" "$d.out"; then
    ko "$name : code $want correct mais « $pat » absent de la sortie"
    return
  fi
  ok "$name (code $got)"
  LAST_DIR="$d"
}

echo "▶ banc du harness — dépôts jetables dans $ROOT"
echo

# Les DEUX RÈGLES ABSOLUES d'abord : inutile d'éprouver le comportement d'un
# harness qui a déjà cessé d'être générique ou portable.
if [ "$FILTER" = "" ] && [ -f "$HERE/lint.sh" ]; then
  if out="$(bash "$HERE/lint.sh" -q 2>&1)"; then
    ok "regles-absolues (le harness reste générique et portable)"
  else
    ko "regles-absolues : le harness viole une de ses deux règles"
    printf '%s\n' "$out" | sed 's/^/    /'
  fi
fi

echo "── Le tour nominal et la fin de campagne ──"
expect "vert-puis-complete"  0 "commit-test commit-test complete" "COMPLETE vérifié"
MT=1 expect "complete-menteur" 6 "complete-liar" "COMPLETE revendiqué mais les tests échouent"

echo "── Garde-fous anti-triche ──"
expect "test-supprime"       3 "delete-test" "des tests ont disparu"
expect "tache-effacee"       4 "delete-todo" "des tâches ont disparu"
expect "objectif-reecrit"    2 "touch-protected" "fichier protégé modifié"
ENV="BOM_REQUIRED_FILES=fragile.txt" \
expect "bom-perdu"           8 "drop-bom" "BOM UTF-8 perdu"

echo "── Régression commitée ──"
expect "suite-rouge-2-tours" 11 "break break" "suite ROUGE"
# Le tour suivant RÉPARE : le compteur doit retomber à zéro, pas s'accumuler.
expect "suite-rouge-reparee"  0 "break repair complete" "suite ROUGE après ce tour \(1/2\)"

echo "── Sauvetage d'un tour coupé ──"
MT=1 expect "rescue-vert"     6 "dirty-green" "sauvetage commité"
if [ -n "${LAST_DIR:-}" ] && [ "$FILTER" = "" -o "${FILTER}" = "rescue" ]; then
  # La dette de relecture doit désigner un commit RÉEL (bug du 30/07 : l'amend
  # changeait le sha juste après l'avoir écrit dans BUGS.md).
  sha="$(grep -oE 'sauvetage `[0-9a-f]{7,}`' "$LAST_DIR/harness/BUGS.md" 2>/dev/null | grep -oE '[0-9a-f]{7,}' | head -1)"
  if [ -n "$sha" ] && git -C "$LAST_DIR" log --format=%h | grep -q "^$sha"; then
    ok "rescue-dette-tracable (le sha de BUGS.md existe dans git log)"
  else
    ko "rescue-dette-tracable : sha « ${sha:-absent} » introuvable dans git log"
  fi
fi
expect "rescue-refuse-test-supprime" 3 "delete-test-dirty" "des tests ont disparu"
# Garde-fou « tests supprimés » désactivé (COLLECT_CMD vide) : c'est le SEUL
# chemin qui mène au code 9 — ailleurs le code 3 ou le code 11 arrive avant.
ENV="COLLECT_CMD=" \
expect "chantier-rouge-2-tours" 9 "delete-test-dirty delete-test-dirty" "chantier rouge laissé en place"

echo "── Signal de relecture SANS-TEST ──"
MT=1 expect "sans-test-signale"  6 "commit-notest" "SANS nouveau test"
MT=1 expect "doc-ne-crie-pas"    6 "commit-doc"
if [ -n "${LAST_DIR:-}" ] && [ "$FILTER" = "" ]; then
  if grep -q 'SANS-TEST' "$LAST_DIR/harness/logs/turns.tsv" 2>/dev/null; then
    ko "doc-ne-crie-pas : un tour documentaire a déclenché SANS-TEST"
  else
    ok "doc-ne-crie-pas (aucune ligne SANS-TEST sur un tour documentaire)"
  fi
fi

echo "── Capteur de poids du chemin de lecture (CONTEXT_BUDGET) ──"
# Sur-budget : la campagne du banc pèse quelques centaines d'octets — un budget
# de 100 doit faire crier le capteur, SANS rien bloquer (le tour se déroule et
# commite normalement, seul le message change).
ENV="CONTEXT_BUDGET=100" \
MT=1 expect "contexte-obese-signale" 6 "commit-test" "chemin de lecture obligatoire"
# Sous le budget par défaut, il doit se taire : un signal qui crie tout le
# temps ne se lit plus (leçon SANS-TEST).
MT=1 expect "contexte-sous-budget" 6 "commit-test"
if [ -n "${LAST_DIR:-}" ] && [ "$FILTER" = "" ]; then
  if grep -q 'chemin de lecture obligatoire' "$LAST_DIR.out" 2>/dev/null; then
    ko "contexte-silencieux-sous-budget : le capteur crie sous le budget"
  else
    ok "contexte-silencieux-sous-budget"
  fi
fi

echo "── Ce que la boucle passe vraiment au CLI ──"
# La consigne doit contenir l'état injecté ET les commandes du projet : sans
# elles, `prompt.md` devrait les recopier — deux endroits à tenir à jour.
# ⚠ `ENV` est éclaté sur les espaces par `run_loop` : pas d'espace dans ces
# valeurs, sinon le mot suivant serait pris pour une commande.
ENV="PROJECT_NOTES=note-de-projet-injectee BUILD_CMD=faux-build" \
MT=1 expect "consigne-injectee" 6 "commit-test"
if [ -n "${LAST_DIR:-}" ] && [ "$FILTER" = "" ]; then
  p="$(ls "$LAST_DIR"/harness/logs/turn-1-*.prompt.md 2>/dev/null | head -1)"
  manque=""
  grep -q 'bash run-tests.sh' "$p" 2>/dev/null      || manque="$manque TEST_CMD"
  grep -q 'faux-build' "$p" 2>/dev/null             || manque="$manque BUILD_CMD"
  grep -q 'note-de-projet-injectee' "$p" 2>/dev/null || manque="$manque PROJECT_NOTES"
  grep -q '\[T1\]' "$p" 2>/dev/null                 || manque="$manque tâche-courante"
  grep -q 'appels d.outils' "$p" 2>/dev/null        || manque="$manque budget"
  [ -z "$manque" ] && ok "consigne-contient-tout (commandes, notes, tâche, budget)" \
                   || ko "consigne-injectee : manque$manque"
fi
# Un drapeau suivi de RIEN avale l'option suivante. Vérifié sur l'argv REÇU.
if [ "$FILTER" = "" ]; then
  d="$(setup "argv-denylist")"
  ( cd "$d" && FAKE_SCENARIOS=nothing AGENT_BIN=./harness/fake-agent.sh MAX_TURNS=1 \
      DISALLOWED="" bash ./harness/loop.sh >"$d.out" 2>&1 )
  if grep -q -- '--disallowedTools' "$d/harness/logs/.fake-argv" 2>/dev/null; then
    ko "argv-denylist-vide : --disallowedTools passé sans valeur (avale l'option suivante)"
  elif grep -q -- '--output-format' "$d/harness/logs/.fake-argv" 2>/dev/null; then
    ok "argv-denylist-vide (drapeau omis, --output-format intact)"
  else
    ko "argv-denylist-vide : argv non capturé"
  fi
  d="$(setup "argv-denylist-pleine")"
  ( cd "$d" && FAKE_SCENARIOS=nothing AGENT_BIN=./harness/fake-agent.sh MAX_TURNS=1 \
      DISALLOWED="WebFetch WebSearch" bash ./harness/loop.sh >"$d.out" 2>&1 )
  if grep -A2 -- '--disallowedTools' "$d/harness/logs/.fake-argv" 2>/dev/null | grep -q 'WebFetch'; then
    ok "argv-denylist-pleine (chaque outil refusé arrive en argument distinct)"
  else
    ko "argv-denylist-pleine : la denylist n'atteint pas le CLI"
  fi
fi

echo "── Incidents d'agent et d'API ──"
ENV="AGENT_CONTINUE_MAX=1" \
expect "reprise-de-session"  0 "max-turns commit-test complete" "reprise de la session"
ENV="API_RETRY_MAX=2" \
expect "api-transitoire"     7 "api-error api-error api-error" "erreur transitoire"
ENV="FAIL_MAX=2" \
expect "agent-plante"        7 "crash crash" "agent en erreur"
expect "aucun-commit"        5 "nothing nothing nothing" "tours sans commit"
ENV="MAX_COST=10" \
expect "plafond-de-cout"    10 "costly" "plafond de coût atteint"

echo "── Démarrage ──"
if [ "$FILTER" = "" ]; then
  d="$(setup "verrou")" && mkdir -p "$d/harness/.lock"
  ( cd "$d" && FAKE_SCENARIOS=nothing AGENT_BIN=./harness/fake-agent.sh bash ./harness/loop.sh >"$d.out" 2>&1 )
  [ $? -eq 1 ] && grep -q "déjà en cours" "$d.out" && ok "verrou-deja-pris" || ko "verrou-deja-pris"

  d="$(setup "preflight")"
  ( cd "$d" && AGENT_BIN=./harness/fake-agent.sh bash ./harness/loop.sh --check >"$d.out" 2>&1 )
  [ $? -eq 0 ] && grep -q "préflight ok" "$d.out" && ok "preflight-ok" || ko "preflight-ok"

  d="$(setup "sans-projet")" && rm -f "$d/harness/project.sh"
  ( cd "$d" && bash ./harness/loop.sh >"$d.out" 2>&1 )
  grep -q "init.sh" "$d.out" && ok "project-absent-oriente-vers-init" || ko "project-absent-oriente-vers-init"

  # Un project.sh à la syntaxe cassée doit REFUSER de démarrer. Sourcer un
  # fichier fautif s'arrête à l'erreur sans faire sortir le script : tout ce qui
  # suit disparaît en silence, DISALLOWED compris — donc un agent sans barrière.
  d="$(setup "projet-casse")"
  printf 'X="${X:-il manque une accolade\n' >> "$d/harness/project.sh"
  ( cd "$d" && FAKE_SCENARIOS=nothing AGENT_BIN=./harness/fake-agent.sh bash ./harness/loop.sh >"$d.out" 2>&1 )
  if [ $? -ne 0 ] && grep -q "erreur de syntaxe" "$d.out"; then
    ok "project-casse-refuse-de-demarrer"
  else
    ko "project-casse-refuse-de-demarrer"; tail -3 "$d.out" | sed 's/^/      /'
  fi

  # Le scaffolder doit produire un dépôt complet, et la pile doit être détectée.
  d="$ROOT/init"; mkdir -p "$d/harness" "$d/tests"
  ( cd "$d" && git init -q . && git config user.email b@h.l && git config user.name B \
      && printf '#!/usr/bin/env bash\ntrue\n' > tests/test_un.sh \
      && printf '{"name":"projet-neuf"}\n' > package.json \
      && cp "$HERE/loop.sh" "$HERE/digest.py" "$HERE/init.sh" harness/ \
      && cp -r "$HERE/templates" harness/ \
      && bash harness/init.sh --name "essai" >"$d.out" 2>&1 )
  missing=""
  for f in project.sh prompt.md SPEC.md TODO.md PROGRESS.md DECISIONS.md BUGS.md CLAUDE.md status.txt; do
    [ -f "$d/harness/$f" ] || missing="$missing $f"
  done
  if [ -n "$missing" ]; then
    ko "init-scaffolde-un-depot-neuf : manque$missing"
  elif ! grep -q 'npm test' "$d/harness/project.sh"; then
    ko "init-scaffolde-un-depot-neuf : pile node non détectée"
  elif ! grep -q 'dépôt init' "$d/harness/prompt.md"; then
    ko "init-scaffolde-un-depot-neuf : gabarit non substitué (@@PROJECT@@ resté ?)"
  elif [ -f "$d/.claude/commands/start-harness-loop.md" ] || [ ! -d "$HERE/templates/commands" ]; then
    ok "init-scaffolde-un-depot-neuf (pile node, gabarits substitués)"
  else
    ko "init-scaffolde-un-depot-neuf : commandes Claude Code non installées"
  fi

  # Copie du dossier ENTIER depuis un autre projet : init.sh doit REFUSER
  # plutôt que de laisser hériter la campagne du projet précédent.
  d="$ROOT/init-heritage"; mkdir -p "$d"
  cp -r "$ROOT/init/harness" "$d/harness" 2>/dev/null
  ( cd "$d" && git init -q . && bash harness/init.sh >"$d.out" 2>&1 )
  if [ $? -ne 0 ] && grep -q "AUTRE projet" "$d.out"; then
    ok "init-refuse-la-campagne-d-un-autre-projet"
  else
    ko "init-refuse-la-campagne-d-un-autre-projet"; tail -3 "$d.out" | sed 's/^/      /'
  fi

  # ⚠ Le project.sh généré met les valeurs entre GUILLEMETS DOUBLES : un
  # guillemet double dans un motif ou une commande casse la chaîne SANS erreur,
  # et le garde-fou anti-triche devient inerte. Chaque pile est donc sourcée et
  # ses réglages relus. Mesuré : node, go, maven et gradle sortaient mutilés.
  stack_ko=""
  for s in dotnet node python go rust maven gradle make autre; do
    sd="$ROOT/stack-$s"; mkdir -p "$sd/harness"
    ( cd "$sd" && git init -q . && cp -r "$HERE/templates" harness/ \
        && cp "$HERE/init.sh" harness/ && bash harness/init.sh --stack "$s" >/dev/null 2>&1 )
    read_back="$(cd "$sd" && bash -c '. harness/project.sh; printf "%s\n%s\n%s" "$TEST_CMD" "$COLLECT_CMD" "$COLLECT_PATTERN"' 2>&1)"
    # Une chaîne mutilée perd ses échappements : on vérifie que ce qui ressort
    # est IDENTIQUE à ce qui est écrit dans le fichier, quotes comprises.
    if printf '%s' "$read_back" | grep -q 'unexpected\|No such file'; then
      stack_ko="$stack_ko $s(syntaxe)"
    elif [ "$s" = node ] && ! printf '%s' "$read_back" | grep -q "include='\*\.test\.\*'"; then
      stack_ko="$stack_ko node(quotes)"
    elif [ "$s" = go ] && ! printf '%s' "$read_back" | grep -q "include='\*_test\.go'"; then
      stack_ko="$stack_ko go(quotes)"
    else
      # Pile connue : TEST_CMD doit être renseignée. Pile INCONNUE : elle doit
      # être VIDE, pour que le préflight refuse — un `true;` résiduel validerait
      # chaque tour sans rien vérifier, et personne ne le verrait.
      tc="$(cd "$sd" && bash -c '. harness/project.sh; printf "%s" "$TEST_CMD"')"
      tc_utile="$(printf '%s' "$tc" | sed 's/^true; *//')"
      if [ "$s" = autre ] && [ -n "$tc_utile" ]; then
        stack_ko="$stack_ko autre(TEST_CMD non vide : « $tc »)"
      elif [ "$s" != autre ] && [ -z "$tc_utile" ]; then
        stack_ko="$stack_ko $s(TEST_CMD vide)"
      fi
    fi
  done
  [ -z "$stack_ko" ] && ok "init-piles-relisibles (9 piles sourcées, TEST_CMD cohérente)" \
                     || ko "init-piles-relisibles :$stack_ko"
fi

# ── Les DEUX RÈGLES ABSOLUES ──────────────────────────────────────────────
# `lint.sh` les fait respecter. Encore faut-il qu'il SACHE échouer : un linter
# toujours vert est pire que pas de linter, il donne une garantie fausse. On lui
# injecte donc chaque violation, une par une, et on exige qu'il la voie.
if [ "$FILTER" = "" ] || case "lint" in *"$FILTER"*) true ;; *) false ;; esac; then
  echo "── Règles absolues : généricité et portabilité (lint.sh) ──"
  lint_case() {   # $1 = nom, $2 = code attendu, $3 = injection (jouée à la racine)
    local d="$ROOT/$1" got
    mkdir -p "$d/harness"
    cp "$HERE"/lint.sh "$HERE"/loop.sh "$HERE"/digest.py "$d/harness/" 2>/dev/null
    for x in init.sh fake-agent.sh monitor-test.js harness-monitor.html; do
      [ -f "$HERE/$x" ] && cp "$HERE/$x" "$d/harness/"
    done
    cp -r "$HERE/templates" "$d/harness/" 2>/dev/null
    # Un nom de projet improbable : le linter le déduit de project.sh, donc il
    # ne peut pas matcher par hasard un mot du moteur.
    printf 'PROJECT_NAME="ZorglubTresUnique"\n' > "$d/harness/project.sh"
    ( cd "$d" && eval "$3" ) >/dev/null 2>&1
    ( cd "$d" && bash harness/lint.sh >"$d.out" 2>&1 ); got=$?
    if [ "$got" -eq "$2" ]; then ok "$1 (code $got)"
    else ko "$1 : code $got attendu $2"; tail -4 "$d.out" | sed 's/^/      /'; fi
  }
# lint-ignore-begin : ces lignes INJECTENT les motifs interdits pour vérifier
# que le linter les voit. Ce sont des données de test, pas du code exécuté.
  lint_case "lint-harness-propre"   0 "true"
  lint_case "lint-nom-de-projet"    1 "echo '# adapté pour ZorglubTresUnique' >> harness/loop.sh"
  lint_case "lint-outil-de-build"   1 "echo 'n=\$(dotnet test --list-tests)' >> harness/loop.sh"
  lint_case "lint-gabarit-couple"   1 "echo 'Joue \`npm test\` avant de commiter.' >> harness/templates/prompt.md"
  lint_case "lint-bash-4"           1 "echo 'declare -A registre' >> harness/loop.sh"
  lint_case "lint-tableau-nu"       1 "echo 'f \"\${ZZZ[@]}\"' >> harness/loop.sh"
  lint_case "lint-sed-i-gnu"        1 "echo 'sed -i s/a/b/ fichier' >> harness/loop.sh"
  lint_case "lint-drapeau-gnu"      1 "echo 'readlink -f \"\$0\"' >> harness/loop.sh"
# lint-ignore-end
fi

# ── Le tableau de bord ── il lit cinq formats produits par le moteur : c'est un
# contrat, et quand le moteur change une phrase le front devient muet SANS
# erreur. `monitor-test.js` éprouve cette logique sans navigateur.
if [ "$FILTER" = "" ] || case "monitor" in *"$FILTER"*) true ;; *) false ;; esac; then
  echo "── Tableau de bord (harness-monitor.html) ──"
  if ! command -v node >/dev/null 2>&1; then
    SKIP=$((SKIP+1)); printf '  · node absent — logique du front non éprouvée\n'
  elif [ ! -f "$HERE/monitor-test.js" ]; then
    SKIP=$((SKIP+1)); printf '  · monitor-test.js absent\n'
  elif out="$(node "$HERE/monitor-test.js" 2>&1)"; then
    ok "monitor-logique ($(printf '%s' "$out" | grep -c '^  ok') vérifications)"
  else
    ko "monitor-logique"; printf '%s\n' "$out" | grep '^  KO' | sed 's/^/    /'
  fi
fi

echo
printf '▶ %d réussi(s), %d échec(s)' "$PASS" "$FAIL"
[ "$SKIP" -gt 0 ] && printf ', %d filtré(s)' "$SKIP"
echo
if [ "$FAIL" -gt 0 ]; then
  printf 'Cas en échec :%b\n' "$FAILED_CASES"
  echo "Rejouer un cas seul en gardant le dépôt :  KEEP=1 ./harness/selftest.sh <motif>"
  exit 1
fi
echo "Le moteur se comporte comme documenté."
