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

# Même repli que le moteur : `sha256sum` (GNU/Git Bash) ou `shasum` (macOS).
if command -v sha256sum >/dev/null 2>&1; then sha256() { sha256sum "$@"; }
else sha256() { shasum -a 256 "$@"; }
fi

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
    # VERSION fait partie du moteur : sans elle, le préflight annoncerait une
    # version « inconnue » et le cas qui le vérifie ne prouverait rien.
    [ -f "$HERE/VERSION" ] && cp "$HERE/VERSION" harness/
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

# ... mais un comptage TRONQUÉ n'est pas une suppression. Le run de découverte
# d'un vrai projet se tronque sous charge (vécu quatre fois sur deux campagnes :
# 690 lignes émises sur 773, suite verte, aucun test supprimé → code 3 à tort,
# session morte). Ici le 2e appel à COLLECT_CMD ment, le 3e dit vrai : la boucle
# doit rejouer et continuer. La collecte ment UNE fois, au premier appel qui
# suit le travail de l'agent (le test qu'il vient d'ajouter sert de repère : le
# cas ne dépend donc pas du nombre d'appels que fait le démarrage). Le marqueur
# vit HORS du dépôt, sinon il salirait l'arbre.
if [ "$FILTER" = "" ] || case "compte" in *"$FILTER"*) true ;; *) false ;; esac; then
  d="$(setup "compte-tronque")"
  printf '#!/usr/bin/env bash\nif [ -f tests/test_feature1.sh ] && [ ! -f ../collect-menti ]; then\n  : > ../collect-menti\n  ls tests | head -1\nelse\n  ls tests\nfi\n' > "$d/collect-flaky.sh"
  printf 'COLLECT_CMD="bash collect-flaky.sh"\n' >> "$d/harness/project.sh"
  ( cd "$d" && git add -A >/dev/null 2>&1 && git commit -q -m "banc : collecte tronquée" >/dev/null 2>&1 )
  MT=1 run_loop "$d" "commit-test"; got=$?
  if [ "$got" -eq 6 ] && grep -q 'rejeu unique avant verdict' "$d.out" \
     && ! grep -q 'des tests ont disparu' "$d.out"; then
    ok "compte-tronque (comptage en baisse rejoué, pas de code 3)"
  else
    ko "compte-tronque : code $got — un comptage tronqué passe encore pour une suppression"
    tail -6 "$d.out" 2>/dev/null | sed 's/^/      /'
  fi
fi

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
  # « prefix: texte », SANS espace avant les deux-points : un hook commit-msg
  # conventional-commits rejette « prefix : » — 3 sauvetages perdus le 01/08.
  if git -C "$LAST_DIR" log --format=%s | grep -q '^harness: sauvetage'; then
    ok "rescue-message-compatible-hooks (« prefix: », sans espace avant les deux-points)"
  else
    # Diagnostic COMPLET : un seul sujet filtré ne dit pas lequel manque ni
    # pourquoi — imprimer TOUS les sujets du dépôt du cas.
    ko "rescue-message-compatible-hooks : sujets = $(git -C "$LAST_DIR" log --format='«%s»' | tr '\n' ' ')"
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
  # Les motifs À ESPACES (Bash(git push:*)…) : impossibles dans DISALLOWED
  # (découpé sur les espaces), ils passent par DISALLOWED_PATTERNS séparés par
  # « | » et doivent arriver au CLI en UN argument chacun, intacts.
  d="$(setup "argv-patterns")"
  ( cd "$d" && FAKE_SCENARIOS=nothing AGENT_BIN=./harness/fake-agent.sh MAX_TURNS=1 \
      DISALLOWED="WebFetch" DISALLOWED_PATTERNS='Bash(git push:*)|Bash(gh pr create:*)' \
      bash ./harness/loop.sh >"$d.out" 2>&1 )
  if grep -qxF -- 'Bash(git push:*)' "$d/harness/logs/.fake-argv" 2>/dev/null \
     && grep -qxF -- 'Bash(gh pr create:*)' "$d/harness/logs/.fake-argv" 2>/dev/null; then
    ok "argv-patterns (motifs à espaces intacts, un argument chacun)"
  else
    ko "argv-patterns : les motifs n'atteignent pas le CLI entiers"
    grep -A4 -- '--disallowedTools' "$d/harness/logs/.fake-argv" 2>/dev/null | sed 's/^/      /'
  fi
  # DISALLOWED vide + motifs seuls : le drapeau doit quand même être posé.
  d="$(setup "argv-patterns-seuls")"
  ( cd "$d" && FAKE_SCENARIOS=nothing AGENT_BIN=./harness/fake-agent.sh MAX_TURNS=1 \
      DISALLOWED="" DISALLOWED_PATTERNS='Bash(git push:*)' bash ./harness/loop.sh >"$d.out" 2>&1 )
  if grep -q -- '--disallowedTools' "$d/harness/logs/.fake-argv" 2>/dev/null \
     && grep -qxF -- 'Bash(git push:*)' "$d/harness/logs/.fake-argv" 2>/dev/null; then
    ok "argv-patterns-seuls (drapeau posé même sans DISALLOWED)"
  else
    ko "argv-patterns-seuls"
  fi

  # Le tag [model:…] d'une tâche choisit le modèle de SON tour ; sans tag, le
  # MODEL global s'applique — les tâches mécaniques ne paient plus le tarif
  # des tâches dures.
  d="$(setup "modele-par-tache")"
  printf '# TODO — campagne « banc »\n\n- [ ] **[T1]** mécanique [model:sonnet-banc]\n- [ ] **[T2]** dure\n' > "$d/harness/TODO.md"
  ( cd "$d" && git add -A >/dev/null 2>&1 && git commit -q -m "banc : todo modèle" >/dev/null 2>&1 )
  ( cd "$d" && FAKE_SCENARIOS=commit-test AGENT_BIN=./harness/fake-agent.sh MAX_TURNS=1 \
      MODEL=global-banc bash ./harness/loop.sh >"$d.out" 2>&1 )
  if grep -A1 -x -- '--model' "$d/harness/logs/.fake-argv" 2>/dev/null | grep -q 'sonnet-banc'; then
    ok "modele-par-tache (le tag [model:…] gagne sur MODEL global)"
  else
    ko "modele-par-tache : --model reçu = $(grep -A1 -x -- '--model' "$d/harness/logs/.fake-argv" 2>/dev/null | tail -1)"
  fi
  # …et la tâche du tour est écrite dans turns.tsv (task=T1) : coût par tâche,
  # mapping exact du tableau de bord.
  if grep -q 'task=T1' "$d/harness/logs/turns.tsv" 2>/dev/null; then
    ok "turns-tsv-porte-la-tache (task=T1)"
  else
    ko "turns-tsv-porte-la-tache : $(tail -1 "$d/harness/logs/turns.tsv" 2>/dev/null)"
  fi
  d="$(setup "modele-global-sans-tag")"
  ( cd "$d" && FAKE_SCENARIOS=commit-test AGENT_BIN=./harness/fake-agent.sh MAX_TURNS=1 \
      MODEL=global-banc bash ./harness/loop.sh >"$d.out" 2>&1 )
  if grep -A1 -x -- '--model' "$d/harness/logs/.fake-argv" 2>/dev/null | grep -q 'global-banc'; then
    ok "modele-global-sans-tag (MODEL s'applique quand la tâche n'a pas de tag)"
  else
    ko "modele-global-sans-tag"
  fi

  # Le SPEC d'une campagne PRÉCÉDENTE (vécu : campagne mobile jouée avec le
  # SPEC backend) : le préflight doit le voir quand le TODO nomme sa campagne.
  d="$(setup "spec-perime")"
  printf '# TODO — campagne « campagne-notre »\n\n- [ ] **[T1]** x\n' > "$d/harness/TODO.md"
  ( cd "$d" && AGENT_BIN=./harness/fake-agent.sh bash ./harness/loop.sh --check >"$d.out" 2>&1 )
  if grep -q 'ne mentionne pas' "$d.out"; then
    ok "preflight-spec-perime (SPEC muet sur la campagne du TODO → signalé)"
  else
    ko "preflight-spec-perime : rien signalé"
  fi
  printf '\ncampagne-notre\n' >> "$d/harness/SPEC.md"
  ( cd "$d" && AGENT_BIN=./harness/fake-agent.sh bash ./harness/loop.sh --check >"$d.out2" 2>&1 )
  if ! grep -q 'ne mentionne pas' "$d.out2"; then
    ok "preflight-spec-conforme (SPEC citant la campagne → silence)"
  else
    ko "preflight-spec-conforme : faux positif"
  fi
fi

echo "── Incidents d'agent et d'API ──"
ENV="AGENT_CONTINUE_MAX=1" \
expect "reprise-de-session"  0 "max-turns commit-test complete" "reprise de la session"
ENV="API_RETRY_MAX=2" \
expect "api-transitoire"     7 "api-error api-error api-error" "erreur transitoire"
# Quota épuisé ≠ erreur passagère : deux 429 encaissés par des attentes
# LONGUES (hors comptabilité API_RETRY_MAX), puis le tour aboutit — la
# campagne se termine au lieu de mourir en code 7 au milieu de la nuit.
ENV="API_RETRY_MAX=1 QUOTA_RETRY_WAIT=1 QUOTA_RETRY_MAX=2" \
expect "quota-patiente"      0 "quota-error quota-error commit-test complete" "attente longue"
# ... mais la patience est BORNÉE : quota_waits épuisé ⇒ code 7 comme avant.
ENV="API_RETRY_MAX=1 QUOTA_RETRY_WAIT=1 QUOTA_RETRY_MAX=1" \
expect "quota-borne"         7 "quota-error quota-error quota-error" "API indisponible"
# Le libellé NU de la fenêtre d'abonnement (« usage limit reached », sans code
# HTTP) : il ne matche aucun motif réseau. Tant que le test du quota était
# imbriqué sous le transitoire, il n'était jamais atteint — donc aucune attente,
# et la nuit s'arrêtait là. Le motif attendu est ce qui discrimine : sans le
# correctif, la campagne finit quand même 0, mais SANS avoir attendu.
ENV="QUOTA_RETRY_WAIT=1 QUOTA_RETRY_MAX=2" \
expect "quota-libelle-nu"    0 "quota-nu commit-test complete" "attente longue"
# Une attente de quota ne doit RIEN prélever sur le budget de rejeu d'une erreur
# transitoire : ici un seul rejeu est autorisé, et il doit rester disponible
# APRÈS l'attente. Avant le compteur dédié, l'attente faisait monter `attempt`
# et le 529 suivant sortait en code 7 sans un seul rejeu.
ENV="API_RETRY_MAX=1 QUOTA_RETRY_WAIT=1 QUOTA_RETRY_MAX=2" \
expect "quota-puis-transitoire" 0 "quota-error api-error commit-test complete" "attente longue"
ENV="FAIL_MAX=2" \
expect "agent-plante"        7 "crash crash" "agent en erreur"
expect "aucun-commit"        5 "nothing nothing nothing" "tours sans commit"
ENV="MAX_COST=10" \
expect "plafond-de-cout"    10 "costly" "plafond de coût atteint"
# Le tour qui FINIT la campagne en crevant le plafond : la certification est
# gratuite (aucun token), elle doit passer AVANT l'arrêt code 10 — sinon il
# faut repayer une session entière juste pour rejouer les tests (1,61 $ vécu).
ENV="MAX_COST=10" \
expect "complete-certifie-avant-plafond" 0 "complete-costly" "COMPLETE vérifié"

echo "── Crochets du projet avant chaque vérification ──"
# STOP_APP est documentée « jouée avant toute vérification » : elle doit
# laisser une trace À CHAQUE vérification. Le témoin vit HORS du dépôt (dans
# le dépôt, il salirait l'arbre et déclencherait un sauvetage à tort).
rm -f "$ROOT/stop-temoin"
ENV="STOP_APP=date>>../stop-temoin" \
MT=1 expect "stop-app-tour-vert" 6 "commit-test"
if [ "$FILTER" = "" ]; then
  if [ -s "$ROOT/stop-temoin" ]; then
    ok "stop-app-invoquee (trace laissée avant la vérification)"
  else
    ko "stop-app-invoquee : témoin absent — STOP_APP n'est jamais jouée"
  fi
fi
# project_preverify : même contrat, en fonction — l'assainissement du projet
# (tuer un worker zombie, un serveur de dev) avant chaque vérification.
if [ "$FILTER" = "" ]; then
  d="$(setup "preverify-invoquee")"
  printf 'project_preverify() { date >> ../preverify-temoin; }\n' >> "$d/harness/project.sh"
  ( cd "$d" && git add -A >/dev/null 2>&1 && git commit -q -m "banc : preverify" >/dev/null 2>&1 )
  MT=1 run_loop "$d" "commit-test"
  if [ -s "$ROOT/preverify-temoin" ]; then
    ok "preverify-invoquee (le crochet du projet est joué avant la vérification)"
  else
    ko "preverify-invoquee : témoin absent — project_preverify n'est jamais jouée"
  fi
fi

# ── Vérification rejouée : un flake ne survit pas à deux runs ──────────────
# Une suite qui échoue au 1er run et passe au 2e est un FLAKE (worker zombie,
# verrou résiduel) : la boucle doit continuer, le dire, et le noter dans
# turns.tsv. Une VRAIE régression, elle, échoue les deux runs (cas break plus
# haut : toujours code 11). Le marqueur du flake vit HORS du dépôt.
if [ "$FILTER" = "" ] || case "flake" in *"$FILTER"*) true ;; *) false ;; esac; then
  echo "── Vérification rejouée (VERIFY_RETRIES) ──"
  d="$(setup "verif-flake")"
  printf '#!/usr/bin/env bash\nif [ -f ../verif-flake.marqueur ]; then exit 0; fi\ntouch ../verif-flake.marqueur\nexit 1\n' > "$d/flaky.sh"
  printf 'TEST_CMD="bash run-tests.sh && bash flaky.sh"\n' >> "$d/harness/project.sh"
  ( cd "$d" && git add -A >/dev/null 2>&1 && git commit -q -m "banc : suite flaky" >/dev/null 2>&1 )
  MT=3 run_loop "$d" "commit-test complete"; got=$?
  if [ "$got" -eq 0 ] && grep -q 'FLAKE' "$d.out" && grep -q 'FLAKE' "$d/harness/logs/turns.tsv" 2>/dev/null; then
    ok "flake-rejoue-et-signale (campagne poursuivie, tag FLAKE en supervision et turns.tsv)"
  else
    ko "flake-rejoue-et-signale : code $got attendu 0, ou tag FLAKE absent"
    tail -6 "$d.out" 2>/dev/null | sed 's/^/      /'
  fi
  # VERIFY_RETRIES=0 restaure l'ancien comportement : le flake compte rouge.
  d="$(setup "verif-flake-off")"
  printf '#!/usr/bin/env bash\nif [ -f ../verif-flake-off.marqueur ]; then exit 0; fi\ntouch ../verif-flake-off.marqueur\nexit 1\n' > "$d/flaky.sh"
  printf 'TEST_CMD="bash run-tests.sh && bash flaky.sh"\n' >> "$d/harness/project.sh"
  ( cd "$d" && git add -A >/dev/null 2>&1 && git commit -q -m "banc : suite flaky" >/dev/null 2>&1 )
  ENV="VERIFY_RETRIES=0" MT=1 run_loop "$d" "commit-test"
  if grep -q 'suite ROUGE' "$d.out" && ! grep -q 'FLAKE' "$d.out"; then
    ok "flake-desactivable (VERIFY_RETRIES=0 = ancien comportement, rouge au 1er run)"
  else
    ko "flake-desactivable : rejeu joué malgré VERIFY_RETRIES=0, ou rouge non signalé"
    tail -4 "$d.out" 2>/dev/null | sed 's/^/      /'
  fi
fi

echo "── Démarrage ──"
if [ "$FILTER" = "" ]; then
  d="$(setup "verrou")" && mkdir -p "$d/harness/.lock"
  ( cd "$d" && FAKE_SCENARIOS=nothing AGENT_BIN=./harness/fake-agent.sh bash ./harness/loop.sh >"$d.out" 2>&1 )
  [ $? -eq 1 ] && grep -q "déjà en cours" "$d.out" && ok "verrou-deja-pris" || ko "verrou-deja-pris"

  d="$(setup "preflight")"
  ( cd "$d" && AGENT_BIN=./harness/fake-agent.sh bash ./harness/loop.sh --check >"$d.out" 2>&1 )
  [ $? -eq 0 ] && grep -q "préflight ok" "$d.out" && ok "preflight-ok" || ko "preflight-ok"
  # Rien ne disait quelle version du moteur tourne dans un projet donné : un
  # garde-fou lu dans une doc pouvait très bien ne pas exister sur place.
  if grep -qE 'moteur du harness v[0-9]+\.[0-9]+\.[0-9]+' "$d.out"; then
    ok "preflight-annonce-la-version-du-moteur"
  else
    ko "preflight-annonce-la-version-du-moteur"; grep -i 'moteur' "$d.out" | sed 's/^/      /'
  fi

  # Manifeste rendu en CRLF par un checkout Windows du dépôt d'ACCUEIL : le \r
  # collait aux chemins et TOUT le moteur passait pour « (supprimé) » — faux
  # positif intégral vécu le 02/08. Le préflight doit dire « copie conforme ».
  d="$(setup "preflight-manifeste-crlf")"
  shaval="$(tr -d '\r' < "$d/harness/loop.sh" | sha256 | cut -d' ' -f1)"
  printf '# source  : banc-crlf\r\n# version : 0.0.0\r\n%s  loop.sh\r\n' "$shaval" > "$d/harness/ENGINE.manifest"
  ( cd "$d" && AGENT_BIN=./harness/fake-agent.sh bash ./harness/loop.sh --check >"$d.out" 2>&1 )
  if grep -q 'copie conforme' "$d.out" && ! grep -q 'supprimé' "$d.out"; then
    ok "preflight-manifeste-crlf (chemins nettoyés du \\r, copie annoncée conforme)"
  else
    ko "preflight-manifeste-crlf : le \\r du manifeste fausse encore le contrôle"
    grep -iE 'moteur|manifest|supprim' "$d.out" | head -3 | sed 's/^/      /'
  fi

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
  for s in dotnet node python go rust maven gradle make flutter dart php autre; do
    sd="$ROOT/stack-$s"; mkdir -p "$sd/harness"
    ( cd "$sd" && git init -q . && cp -r "$HERE/templates" harness/ \
        && cp "$HERE/init.sh" harness/ && bash harness/init.sh --stack "$s" >/dev/null 2>&1 )
    read_back="$(cd "$sd" && bash -c '. harness/project.sh; printf "%s\n%s\n%s" "$TEST_CMD" "$COLLECT_CMD" "$COLLECT_PATTERN"' 2>&1)"
    if printf '%s' "$read_back" | grep -q 'unexpected\|No such file'; then
      stack_ko="$stack_ko $s(syntaxe)"; continue
    fi
    # Une chaîne mutilée perd ses échappements SANS erreur. On relit donc, pour
    # chaque pile qui en contient, le morceau le plus fragile de sa collecte :
    # s'il ressort intact, les quotes ont survécu au passage par project.sh.
    # TOUTE pile ajoutée doit avoir sa ligne ici — c'est ce banc qui a attrapé
    # le bug de guillemets rendant le compteur faux pour node, go, maven, gradle.
    canari=""
    case "$s" in
      node)         canari="git grep .* '\*\.test\.\*' '\*\.spec\.\*'" ;;
      go)           canari="git grep .* '\*_test\.go'" ;;
      flutter|dart) canari="git grep .* '\*_test\.dart'" ;;
      php)          canari="git grep .* '\*Test\.php'" ;;
      maven|gradle) canari="'@Test'" ;;
    esac
    if [ -n "$canari" ] && ! printf '%s' "$read_back" | grep -q "$canari"; then
      stack_ko="$stack_ko $s(quotes)"; continue
    fi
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
  done
  [ -z "$stack_ko" ] && ok "init-piles-relisibles (12 piles sourcées, TEST_CMD cohérente)" \
                     || ko "init-piles-relisibles :$stack_ko"

  # `pubspec.yaml` seul ne dit pas si c'est du Flutter ou du Dart pur : c'est la
  # présence d'un `flutter:` qui tranche. Se tromper donne un TEST_CMD qui échoue
  # à tous les coups (`flutter test` sur un paquet Dart, `dart test` sur une
  # application Flutter privée du binding de widgets).
  pub_ko=""
  for variante in flutter dart; do
    sd="$ROOT/pubspec-$variante"; mkdir -p "$sd/harness"
    if [ "$variante" = flutter ]; then
      printf 'name: appli\ndependencies:\n  flutter:\n    sdk: flutter\n' > "$sd/pubspec.yaml"
    else
      printf 'name: paquet\ndev_dependencies:\n  flutter_lints: ^3.0.0\n  test: ^1.24.0\n' > "$sd/pubspec.yaml"
    fi
    ( cd "$sd" && git init -q . && cp -r "$HERE/templates" harness/ \
        && cp "$HERE/init.sh" harness/ && bash harness/init.sh >/dev/null 2>&1 )
    tc="$(cd "$sd" && bash -c '. harness/project.sh; printf "%s" "$TEST_CMD"' 2>/dev/null)"
    case "$tc" in
      *"$variante test"*) ;;
      *) pub_ko="$pub_ko $variante(TEST_CMD=« $tc »)" ;;
    esac
  done
  [ -z "$pub_ko" ] && ok "init-pubspec-departage-flutter-et-dart" \
                   || ko "init-pubspec-departage-flutter-et-dart :$pub_ko"

  # Le dépôt polyglotte : init.sh doit VOIR la seconde pile dans un sous-dossier
  # (à toute profondeur — un dépôt multi-piles range ses applications sous apps/) et
  # l'écrire dans le project.sh généré ET dans sa sortie.
  sd="$ROOT/poly-detect"; mkdir -p "$sd/harness" "$sd/apps/mobile/test"
  printf '{"name":"racine"}\n' > "$sd/package.json"
  printf 'name: mobile\ndependencies:\n  flutter:\n    sdk: flutter\n' > "$sd/apps/mobile/pubspec.yaml"
  printf "void main() { test('x', () {}); }\n" > "$sd/apps/mobile/test/x_test.dart"
  ( cd "$sd" && git init -q . && git config user.email b@h.l && git config user.name B \
      && git add -A >/dev/null 2>&1 && cp -r "$HERE/templates" harness/ \
      && cp "$HERE/init.sh" harness/ && bash harness/init.sh >"$sd.out" 2>&1 )
  if ! grep -q '· apps/mobile (flutter)' "$sd/harness/project.sh"; then
    ko "init-signale-la-seconde-pile : absente du project.sh généré"
    grep -i 'pile' "$sd/harness/project.sh" | head -3 | sed 's/^/      /'
  elif ! grep -q '· apps/mobile (flutter)' "$sd.out"; then
    ko "init-signale-la-seconde-pile : absente de la sortie finale"
  elif ! grep -q 'flutter test' "$sd/harness/project.sh"; then
    ko "init-signale-la-seconde-pile : la composition proposée ne cite pas la suite 2"
  else
    ok "init-signale-la-seconde-pile (apps/mobile, à deux niveaux de profondeur)"
  fi

  # ── Le dépôt du rapport de portage : une application Flutter réelle ────────
  # CHAQUE projet Flutter porte un `android/app/build.gradle` — signature gradle
  # sans le moindre `src/test/`. Mesuré sur un portage réel : c'est LUI qui
  # était retenu comme « seconde pile », pendant que `functions/` et ses tests
  # mocha passaient inaperçus. Le TEST_CMD proposé aurait compté 0 test et
  # laissé la moitié du dépôt hors surveillance.
  sd="$ROOT/poly-flutter-reel"; mkdir -p "$sd/harness" "$sd/test" "$sd/android/app" "$sd/functions/test"
  printf 'name: appli\ndependencies:\n  flutter:\n    sdk: flutter\n' > "$sd/pubspec.yaml"
  printf "void main() { test('a', () {}); testWidgets('b', (t) async {}); }\n" > "$sd/test/x_test.dart"
  printf 'android { compileSdk 34 }\n' > "$sd/android/app/build.gradle"
  printf '{"name":"functions","scripts":{"test":"mocha"}}\n' > "$sd/functions/package.json"
  printf "it('repond 200', () => {});\nit('refuse un jeton', () => {});\n" > "$sd/functions/test/api.test.ts"
  ( cd "$sd" && git init -q . && git config user.email b@h.l && git config user.name B \
      && git add -A >/dev/null 2>&1 && cp -r "$HERE/templates" harness/ \
      && cp "$HERE/init.sh" harness/ && bash harness/init.sh >"$sd.out" 2>&1 )
  poly_ko=""
  grep -q '· functions (node)' "$sd.out"      || poly_ko="$poly_ko functions-non-signale"
  grep -q '· android/app (gradle)' "$sd.out"  && poly_ko="$poly_ko android-retenu-a-tort"
  grep -q 'android/app(gradle)' "$sd.out"     || poly_ko="$poly_ko android-ecarte-en-silence"
  grep -q 'npm test' "$sd.out"                || poly_ko="$poly_ko composition-sans-la-suite-2"
  [ -z "$poly_ko" ] \
    && ok "init-ecarte-une-pile-sans-tests (android/app ignoré, functions retenu)" \
    || { ko "init-ecarte-une-pile-sans-tests :$poly_ko"; grep -iE 'pile|ignor' "$sd.out" | head -5 | sed 's/^/      /'; }
fi

# ── `--export` ── deux usages, un seul mode. Le portage qui a coûté une
# demi-heure de rétro-ingénierie tenait entièrement à un kit qui embarquait la
# campagne du projet d'origine : c'est ce que ce cas interdit désormais.
if [ "$FILTER" = "" ] || case "export" in *"$FILTER"*) true ;; *) false ;; esac; then
  echo "── init.sh --export : kit neuf, puis mise à jour sur place ──"
  kit="$ROOT/kit"
  ( cd "$HERE/.." && bash "$HERE/init.sh" --export "$kit" >"$ROOT/kit.out" 2>&1 )
  manque=""; fuite=""
  for f in loop.sh digest.py init.sh lint.sh fake-agent.sh selftest.sh monitor-test.js \
           harness-monitor.html README.md PORTAGE.md VERSION; do
    [ -f "$kit/$f" ] || manque="$manque $f"
  done
  [ -d "$kit/templates" ] || manque="$manque templates/"
  [ -d "$kit/ci" ]        || manque="$manque ci/"
  for f in SPEC.md TODO.md PROGRESS.md DECISIONS.md BUGS.md CLAUDE.md prompt.md \
           project.sh status.txt LESSONS.md logs; do
    [ -e "$kit/$f" ] && fuite="$fuite $f"
  done
  if [ -n "$manque" ]; then
    ko "export-kit-neuf : manque$manque"
  elif [ -n "$fuite" ]; then
    ko "export-kit-neuf : la campagne du projet source a FUITÉ dans le kit :$fuite"
  elif ! grep -qE '^[0-9]+\.[0-9]+\.[0-9]+' "$kit/VERSION"; then
    ko "export-kit-neuf : VERSION illisible (« $(head -1 "$kit/VERSION" 2>/dev/null) »)"
  elif ! grep -q 'KIT NEUF' "$ROOT/kit.out"; then
    ko "export-kit-neuf : le mode traité n'est pas annoncé"
  else
    ok "export-kit-neuf (moteur seul, aucune campagne, v$(head -1 "$kit/VERSION"))"
  fi
  # Le bit exécutable ne survit ni à un clone Windows ni à certaines copies
  # réseau. Sous un système de fichiers qui ne le porte pas, `cp` le rend déjà
  # exécutable : le cas ne peut alors rien prouver, il ne doit pas mentir.
  if [ -x "$kit/loop.sh" ] && [ -x "$kit/selftest.sh" ]; then
    ok "export-bits-executables"
  else
    ko "export-bits-executables : loop.sh ou selftest.sh non exécutable dans le kit"
  fi

  # Un chemin d'export RELATIF doit se résoudre depuis le dossier où la
  # commande a été TAPÉE. `init.sh` fait `cd` vers la racine de SON dépôt au
  # démarrage : sans précaution, `--export kit` lancé d'ailleurs range le kit
  # à côté du harness source, et la copie suivante échoue sur un dossier
  # absent. Mesuré en portant le moteur depuis un vault cloné.
  rel="$ROOT/export-relatif"; mkdir -p "$rel"
  ( cd "$rel" && bash "$HERE/init.sh" --export kit >/dev/null 2>&1 )
  if [ -f "$rel/kit/loop.sh" ]; then
    ok "export-chemin-relatif-depuis-le-dossier-courant"
  else
    ko "export-chemin-relatif-depuis-le-dossier-courant : kit introuvable dans $rel/kit"
    printf '      (parti dans %s ?)\n' "$(cd "$HERE/.." && pwd)/kit"
  fi

  # `shift 2` sur une option privée de sa valeur ÉCHOUE sans faire sortir le
  # script (pas de `set -e`) : `$#` ne bouge plus et la boucle d'options tourne
  # à l'infini. Mesuré : `./init.sh --export` seul figeait le terminal, sans un
  # mot — le pire des symptômes pour un agent, qui y perd tout son tour. Le cas
  # EXIGE un timeout, sinon c'est le banc lui-même qui se fige.
  if command -v timeout >/dev/null 2>&1; then
    hang=""
    for opt in --export --name --stack; do
      timeout 10 bash "$HERE/init.sh" "$opt" >/dev/null 2>&1
      [ $? -eq 124 ] && hang="$hang $opt"
    done
    [ -z "$hang" ] && ok "init-option-sans-valeur-ne-boucle-pas" \
                   || ko "init-option-sans-valeur-ne-boucle-pas : boucle infinie sur$hang"
  else
    SKIP=$((SKIP+1)); printf '  · timeout absent — boucle infinie des options non éprouvée\n'
  fi

  # ── RÈGLE 3 : le moteur ne se corrige qu'à sa SOURCE ────────────────────
  # Le kit doit porter un ENGINE.manifest (« tu es une copie »), lint.sh doit
  # rester VERT tant que rien n'a bougé, et ROUGIR dès qu'un fichier du moteur
  # est modifié dans la copie — en nommant le fichier ET la source. Sans ce
  # cas, la règle 3 ne vaudrait pas mieux qu'une phrase dans un README.
  if [ ! -f "$kit/ENGINE.manifest" ]; then
    ko "regle3-manifeste-pose : ENGINE.manifest absent du kit exporté"
  elif ! grep -q '^# source' "$kit/ENGINE.manifest"; then
    ko "regle3-manifeste-pose : le manifeste ne nomme pas sa source"
  else
    ok "regle3-manifeste-pose (le kit sait qu'il est une copie, et d'où)"
  fi
  # Une copie INTACTE doit passer : un contrôle qui rougit toujours ne se lit plus.
  r3="$ROOT/regle3"; mkdir -p "$r3/harness"
  cp -r "$kit/." "$r3/harness/"
  ( cd "$r3" && git init -q . && bash harness/lint.sh >"$r3.ok.out" 2>&1 ); rc_ok=$?
  # ... et la même copie, un octet changé dans le moteur, doit ROUGIR.
  printf '\n# correction faite dans la copie, au mauvais endroit\n' >> "$r3/harness/loop.sh"
  ( cd "$r3" && bash harness/lint.sh >"$r3.ko.out" 2>&1 ); rc_ko=$?
  if [ "$rc_ok" -ne 0 ]; then
    ko "regle3-copie-intacte-passe : lint rouge sans aucune modification"
    tail -4 "$r3.ok.out" | sed 's/^/      /'
  elif [ "$rc_ko" -eq 0 ]; then
    ko "regle3-copie-modifiee-rougit : le moteur a été modifié et lint est resté VERT"
  elif ! grep -q 'loop.sh' "$r3.ko.out"; then
    ko "regle3-copie-modifiee-rougit : l'alerte ne nomme pas le fichier qui a divergé"
  elif ! grep -q 'corriger à la SOURCE' "$r3.ko.out"; then
    ko "regle3-copie-modifiee-rougit : l'alerte ne renvoie pas vers la source"
  else
    ok "regle3-copie-modifiee-rougit (fichier nommé, renvoi vers la source)"
  fi
  # Le MANIFESTE lui-même en CRLF (checkout Windows) : la copie intacte doit
  # RESTER conforme — avant le fix, le \r collait aux chemins et lint annonçait
  # tout le moteur « (supprimé) ».
  r3c="$ROOT/regle3-crlf"; mkdir -p "$r3c/harness"
  cp -r "$kit/." "$r3c/harness/"
  awk '{printf "%s\r\n", $0}' "$kit/ENGINE.manifest" > "$r3c/harness/ENGINE.manifest"
  ( cd "$r3c" && git init -q . && bash harness/lint.sh >"$r3c.out" 2>&1 )
  if [ $? -eq 0 ]; then
    ok "regle3-manifeste-crlf-tolere (copie intacte conforme malgré un manifeste CRLF)"
  else
    ko "regle3-manifeste-crlf-tolere : faux positif intégral sur manifeste CRLF"
    tail -4 "$r3c.out" | sed 's/^/      /'
  fi

  # La SOURCE, elle, n'a pas de manifeste : aucune alerte ne doit s'y déclencher.
  rm -f "$r3/harness/ENGINE.manifest"
  ( cd "$r3" && bash harness/lint.sh >"$r3.src.out" 2>&1 )
  if [ $? -eq 0 ] && ! grep -q 'Règle 3' "$r3.src.out"; then
    ok "regle3-la-source-nest-pas-une-copie (aucune alerte sans manifeste)"
  else
    ko "regle3-la-source-nest-pas-une-copie : alerte déclenchée sans manifeste"
  fi

  # Usage 2 : sur une installation EXISTANTE, le moteur est remplacé et rien du
  # projet d'accueil ne bouge. C'est le chemin de mise à jour d'un projet déjà
  # branché, là où un re-copier-coller du dossier écraserait project.sh.
  inst="$ROOT/export-maj"; mkdir -p "$inst/harness"
  cp -r "$kit/." "$inst/harness/"
  ( cd "$inst" && git init -q . && git config user.email b@h.l && git config user.name B \
      && printf '{"name":"hote"}\n' > package.json \
      && bash harness/init.sh --name "campagne de l-hote" >/dev/null 2>&1 )
  printf 'PROJECT_NAME="hote-a-ne-pas-ecraser"\n' >> "$inst/harness/project.sh"
  printf -- '- [ ] **[X9]** tache du projet d-accueil\n' >> "$inst/harness/TODO.md"
  mkdir -p "$inst/harness/logs" && printf 'trace-a-garder\n' > "$inst/harness/logs/turns.tsv"
  printf '# marqueur-a-ecraser\n' >> "$inst/harness/loop.sh"
  # `cksum` plutôt qu'une empreinte : POSIX, présent partout, et la fonction
  # sha256() du moteur n'est pas disponible ici.
  before="$(cksum "$inst/harness/project.sh" "$inst/harness/TODO.md" \
                  "$inst/harness/SPEC.md" "$inst/harness/logs/turns.tsv" 2>&1)"
  ( cd "$HERE/.." && bash "$HERE/init.sh" --export "$inst/harness" >"$ROOT/maj.out" 2>&1 )
  after="$(cksum "$inst/harness/project.sh" "$inst/harness/TODO.md" \
                 "$inst/harness/SPEC.md" "$inst/harness/logs/turns.tsv" 2>&1)"
  if [ "$before" != "$after" ]; then
    ko "export-maj-preserve-le-projet : project.sh, campagne ou logs modifiés"
  elif grep -q 'marqueur-a-ecraser' "$inst/harness/loop.sh"; then
    ko "export-maj-remplace-le-moteur : loop.sh n'a pas été remplacé"
  elif ! grep -q 'MISE À JOUR' "$ROOT/maj.out"; then
    ko "export-maj : le mode traité n'est pas annoncé"
  else
    ok "export-maj (moteur remplacé, project.sh + campagne + logs intacts)"
  fi
fi

# ── Dépôt POLYGLOTTE ── deux suites, un seul TEST_CMD. C'est le défaut de
# portage le plus grave : la boucle ne joue que ce qu'on lui a donné, donc un
# TEST_CMD mono-suite valide des tours qui cassent l'autre moitié du dépôt, en
# silence. On éprouve ici la composition que propose init.sh : le `&&` chaîne
# bien les codes de sortie, et COLLECT_PATTERN retient une ligne par test des
# DEUX sorties — le compte doit être leur SOMME. Le dernier cas montre le
# défaut lui-même, pour qu'on sache à quoi il ressemble.
setup_poly() {   # $1 = nom du cas ; $2 = 1 pour composer TEST_CMD, 0 sinon
  local d t; d="$(setup "$1")" || return 1
  mkdir -p "$d/sub/spec"
  for t in a b c; do printf '#!/usr/bin/env bash\ntrue\n' > "$d/sub/spec/spec_$t.sh"; done
  printf '#!/usr/bin/env bash\nrc=0\nfor t in spec/spec_*.sh; do bash "$t" || rc=1; done\nexit $rc\n' > "$d/sub/run.sh"
  if [ "$2" = 1 ]; then
    # Écrit dans project.sh, donc la composition traverse le même passage par
    # guillemets doubles que n'importe quel réglage réel.
    cat >> "$d/harness/project.sh" <<'POLY'
TEST_CMD="bash run-tests.sh && ( cd sub && bash run.sh )"
COLLECT_CMD="{ ls tests ; ls sub/spec ; }"
COLLECT_PATTERN="^(test|spec)_.*\.sh$"
TEST_PATHS_RE="(^|/)tests/|(^|/)sub/spec/"
POLY
  fi
  ( cd "$d" && git add -A >/dev/null 2>&1 && git commit -q -m "banc : seconde suite" >/dev/null 2>&1 )
  echo "$d"
}

if [ "$FILTER" = "" ] || case "polyglotte" in *"$FILTER"*) true ;; *) false ;; esac; then
  echo "── Dépôt polyglotte : deux suites, un seul TEST_CMD ──"
  d="$(setup_poly "polyglotte" 1)"
  ( cd "$d" && AGENT_BIN=./harness/fake-agent.sh bash ./harness/loop.sh --check >"$d.check" 2>&1 )
  # 2 tests dans tests/ + 3 dans sub/spec/ : le compte doit être 5, pas 2.
  if grep -q '5 test(s) découvert' "$d.check"; then
    ok "polyglotte-compte-est-la-somme (2 + 3 = 5)"
  else
    ko "polyglotte-compte-est-la-somme"; grep -i 'test(s)' "$d.check" | sed 's/^/      /'
  fi

  tcmd="$(cd "$d" && bash -c '. harness/project.sh; printf "%s" "$TEST_CMD"')"
  ( cd "$d" && bash -c "$tcmd" >/dev/null 2>&1 ); rc_vert=$?
  ( cd "$d" && printf 'VERSION=2\n' > src/app.sh )
  ( cd "$d" && bash -c "$tcmd" >/dev/null 2>&1 ); rc_r1=$?
  ( cd "$d" && printf 'VERSION=1\n' > src/app.sh )
  ( cd "$d" && printf '#!/usr/bin/env bash\nfalse\n' > sub/spec/spec_a.sh )
  ( cd "$d" && bash -c "$tcmd" >/dev/null 2>&1 ); rc_r2=$?
  ( cd "$d" && printf '#!/usr/bin/env bash\ntrue\n' > sub/spec/spec_a.sh )
  if [ "$rc_vert" -eq 0 ] && [ "$rc_r1" -ne 0 ] && [ "$rc_r2" -ne 0 ]; then
    ok "polyglotte-rougit-des-deux-cotes (vert=$rc_vert · suite1=$rc_r1 · suite2=$rc_r2)"
  else
    ko "polyglotte-rougit-des-deux-cotes : vert=$rc_vert suite1=$rc_r1 suite2=$rc_r2 (attendu 0, ≠0, ≠0)"
  fi

  # Bout en bout : une régression dans la SECONDE suite doit arrêter la
  # campagne comme n'importe quelle autre (code 11, deux tours rouges).
  MT=4 run_loop "$d" "break-sub break-sub"; got=$?
  if [ "$got" -eq 11 ] && grep -q "suite ROUGE" "$d.out"; then
    ok "polyglotte-boucle-voit-la-seconde-suite (code 11)"
  else
    ko "polyglotte-boucle-voit-la-seconde-suite : code $got attendu 11"
    tail -6 "$d.out" 2>/dev/null | sed 's/^/      /'
  fi

  # Le défaut, montré : le MÊME dépôt avec un TEST_CMD mono-suite ne voit rien.
  # Ce cas n'est pas là pour vérifier une garantie — il est là pour que la
  # garantie manquante ait un nom et une preuve.
  d2="$(setup_poly "polyglotte-mono" 0)"
  MT=2 run_loop "$d2" "break-sub break-sub"; got=$?
  if [ "$got" -eq 6 ] && ! grep -q "suite ROUGE" "$d2.out"; then
    ok "polyglotte-mono-suite-est-AVEUGLE (la régression passe : c'est le défaut à composer)"
  else
    ko "polyglotte-mono-suite-est-AVEUGLE : code $got attendu 6, et aucune suite rouge attendue"
    tail -6 "$d2.out" 2>/dev/null | sed 's/^/      /'
  fi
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
  # Le nom du DOSSIER du dépôt est déduit lui aussi : un dossier dont le nom
  # est une SOUS-CHAÎNE d'un identifiant légitime du moteur déclenchait un
  # faux positif garanti — vécu avec un worktree au nom tronqué, morceau d'un
  # nom de cas de CE banc. Les frontières de mot (alphanum + tiret) doivent
  # l'absorber : le jeton injecté contient le nom du dossier du cas en
  # sous-chaîne, borné par des tirets, et lint DOIT rester vert.
  lint_case "harness-pro"           0 "echo '# voisin du cas lint-harness-propre du banc' >> harness/loop.sh"
fi

# ── `--archive-done` ── chaque tour repaie la lecture de TODO.md : les lots
# intégralement cochés partent dans TODO-archive.md, entre deux sessions
# seulement, et jamais au prix d'une case perdue (total vérifié avant écriture).
if [ "$FILTER" = "" ] || case "archive" in *"$FILTER"*) true ;; *) false ;; esac; then
  echo "── --archive-done : les lots cochés sortent du chemin de lecture ──"
  d="$(setup "archive-done")"
  printf '# TODO\n\nintro hors lot\n\n## Lot A — fini\n\n- [x] **[A1]** faite\n- [x] **[A2]** faite aussi\n\n## Lot B — en cours\n\n- [x] **[B1]** faite\n- [ ] **[B2]** reste\n' > "$d/harness/TODO.md"
  ( cd "$d" && bash ./harness/loop.sh --archive-done >"$d.out" 2>&1 ); got=$?
  arch_ko=""
  [ "$got" -eq 0 ] || arch_ko="$arch_ko code=$got"
  grep -q '\[A1\]' "$d/harness/TODO-archive.md" 2>/dev/null || arch_ko="$arch_ko A1-non-archivee"
  grep -q '\[A1\]' "$d/harness/TODO.md" && arch_ko="$arch_ko A1-restee"
  grep -q '\[B1\]' "$d/harness/TODO.md" || arch_ko="$arch_ko B1-partie-lot-incomplet"
  grep -q '\[B2\]' "$d/harness/TODO.md" || arch_ko="$arch_ko B2-partie"
  grep -q 'intro hors lot' "$d/harness/TODO.md" || arch_ko="$arch_ko en-tete-perdu"
  n_t="$(grep -cE '^[[:space:]]*-[[:space:]]*\[[ xX]\]' "$d/harness/TODO.md" || true)"
  n_a="$(grep -cE '^[[:space:]]*-[[:space:]]*\[[ xX]\]' "$d/harness/TODO-archive.md" 2>/dev/null || true)"
  [ "$((n_t + n_a))" -eq 4 ] || arch_ko="$arch_ko compte($n_t+$n_a!=4)"
  [ -z "$arch_ko" ] && ok "archive-done-deplace-les-lots-finis (2 archivées, 2 restantes, en-tête intact)" \
                    || ko "archive-done-deplace-les-lots-finis :$arch_ko"
  # Rejouée sans rien de coché : ne doit RIEN toucher.
  cp "$d/harness/TODO.md" "$d/harness/TODO.avant"
  ( cd "$d" && bash ./harness/loop.sh --archive-done >"$d.out2" 2>&1 )
  if grep -q 'rien à archiver' "$d.out2" && cmp -s "$d/harness/TODO.md" "$d/harness/TODO.avant"; then
    ok "archive-done-idempotent (rien à archiver = rien modifié)"
  else
    ko "archive-done-idempotent"
  fi
  rm -f "$d/harness/TODO.avant"
  # Verrou présent = boucle en cours : refus obligatoire.
  mkdir -p "$d/harness/.lock"
  ( cd "$d" && bash ./harness/loop.sh --archive-done >"$d.out3" 2>&1 )
  if [ $? -ne 0 ] && grep -q 'boucle en cours' "$d.out3"; then
    ok "archive-done-refuse-sous-verrou"
  else
    ko "archive-done-refuse-sous-verrou"
  fi
  rmdir "$d/harness/.lock" 2>/dev/null
fi

# ── Le gabarit de consigne interdit toute publication ── l'incident vécu :
# un agent de clôture a lu un « /open-pr » dans un fichier du projet et a
# PUBLIÉ. Le moteur ne peut pas l'empêcher (la denylist est la seule barrière
# mécanique) : la consigne, elle, doit au moins l'interdire en toutes lettres.
if [ "$FILTER" = "" ]; then
  if grep -q 'ouvres JAMAIS de PR' "$HERE/templates/prompt.md" \
     && grep -q 'git push' "$HERE/templates/prompt.md"; then
    ok "gabarit-interdit-la-publication (push/PR interdits, même suggérés par un fichier du projet)"
  else
    ko "gabarit-interdit-la-publication : l'interdit a disparu de templates/prompt.md"
  fi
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
