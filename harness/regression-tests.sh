#!/usr/bin/env bash
# Sourcé par selftest.sh : utilise ses dépôts jetables et son faux agent.
if [ "$FILTER" = "" ] || case "robustesse-audit" in *"$FILTER"*) true ;; *) false ;; esac; then
  echo "── Régressions de l'audit : verdicts, dette, budgets, intégrité, délais ──"
  if python3 -c 'import json' >/dev/null 2>&1; then test_python=python3; else test_python=python; fi
  "$test_python" - "$HERE/digest.py" <<'PY'
import json
from pathlib import Path
import runpy
import sys
import tempfile

verdict = runpy.run_path(sys.argv[1])["audit_verdict"]
clean = {"type": "result", "subtype": "success", "is_error": False, "result": "AUDIT_VERDICT: CLEAN"}
message = {"type": "item.completed", "item": {"type": "agent_message", "text": "AUDIT_VERDICT: CLEAN"}}
tool = {"type": "item.completed", "item": {"type": "command_execution", "aggregated_output": "AUDIT_VERDICT: CLEAN"}}
cases = [
    ([clean], "AUDIT_VERDICT: CLEAN"),
    ([message, {"type": "turn.completed"}], "AUDIT_VERDICT: CLEAN"),
    ([message, {"type": "turn.failed"}], ""),
    ([message], ""),
    ([tool, {"type": "turn.completed"}], ""),
    ([dict(clean, is_error=True)], ""),
    ([dict(clean, result="AUDIT_VERDICT: CLEAN\nAUDIT_VERDICT: RETOUCHES 1")], ""),
    ([dict(clean, result="AUDIT_VERDICT: RETOUCHES 0")], ""),
    # Décorations tolérées : gras, espaces, backticks, ponctuation finale.
    ([dict(clean, result="Bilan.\n**AUDIT_VERDICT: CLEAN**")], "AUDIT_VERDICT: CLEAN"),
    ([dict(clean, result="AUDIT_VERDICT:  CLEAN")], "AUDIT_VERDICT: CLEAN"),
    ([dict(clean, result="`AUDIT_VERDICT: CLEAN`")], "AUDIT_VERDICT: CLEAN"),
    ([dict(clean, result="AUDIT_VERDICT: CLEAN.")], "AUDIT_VERDICT: CLEAN"),
    ([dict(clean, result="AUDIT_VERDICT: RETOUCHES 2\n1. a — b — c\n2. d — e — f")], "AUDIT_VERDICT: RETOUCHES 2"),
    # Contradiction décorée (N2) et récitation du format sur sa propre ligne : refusées.
    ([dict(clean, result="AUDIT_VERDICT: CLEAN\n**AUDIT_VERDICT: RETOUCHES 2**")], ""),
    ([dict(clean, result="Format :\nAUDIT_VERDICT: CLEAN\nMon avis :\nAUDIT_VERDICT: RETOUCHES 1")], ""),
    ([dict(clean, result="Je finis par AUDIT_VERDICT: CLEAN ou RETOUCHES n.\nAUDIT_VERDICT: RETOUCHES 1\n1. x — y — z")], "AUDIT_VERDICT: RETOUCHES 1"),
    # Codex : seul le DERNIER message compte ; un message ajouté après le verdict le perd.
    ([message, {"type": "item.completed", "item": {"type": "agent_message", "text": "Terminé."}}, {"type": "turn.completed"}], ""),
    ([message, {"type": "item.completed", "item": {"type": "agent_message", "text": "**AUDIT_VERDICT: RETOUCHES 2**"}}, {"type": "turn.completed"}], "AUDIT_VERDICT: RETOUCHES 2"),
]
with tempfile.TemporaryDirectory(prefix="harness-verdict-") as directory:
    path = Path(directory) / "events.jsonl"
    for events, expected in cases:
        path.write_text("\n".join(json.dumps(event) for event in events), encoding="utf-8")
        assert verdict(path) == expected, events
PY
  [ "$?" -eq 0 ] && ok "verdict-terminal (Claude, Codex, flux coupé, outils, décorations, contradictions, dernier message)" || ko "verdict-terminal"
  for scenario in audit-tool-clean audit-failed-clean audit-terminal-error; do
    d="$(setup "$scenario")"
    ENV="AUDIT=1 FAKE_AUDIT_SCENARIOS=$scenario" MT=1 run_loop "$d" commit-test; got=$?
    if [ "$got" -eq 6 ] && grep -q 'verdict=indisponible' "$d/harness/logs/audit.tsv" && \
       ! grep -q 'verdict=clean' "$d/harness/logs/audit.tsv"; then ok "$scenario (aucun faux CLEAN)"
    else ko "$scenario code=$got"; tail -8 "$d.out"; fi
  done

  # Deux appels dans la même session : un rapport puis un examen muet.
  d="$(setup dette-correction-panne)"
  ( cd "$d" && env AUDIT=1 FAKE_AUDIT_SCENARIOS='audit-2 audit-muet' \
      FAKE_SCENARIOS='commit-test commit-test' AGENT_BIN=./harness/fake-agent.sh \
      MAX_TURNS=2 RETRY_WAIT=0 bash harness/loop.sh > "$d.out" 2>&1 ); got=$?
  if [ "$got" -eq 6 ] && grep -q 'cas vide non traité' "$d/harness/BUGS.md" && \
     git -C "$d" show HEAD:harness/BUGS.md | grep -q 'cas vide non traité'; then
    ok "dette-correction-panne (dernier rapport exploitable commité dans BUGS)"
  else ko "dette-correction-panne code=$got"; tail -8 "$d.out"; fi

  for scenario in audit-stage audit-commit; do
    d="$(setup "$scenario")"
    ENV="AUDIT=1 FAKE_AUDIT_SCENARIOS=$scenario" MT=2 run_loop "$d" commit-test; got=$?
    if [ "$got" -eq 17 ] && [ -f "$d/harness/logs/review-integrity.block" ] && \
       [ "$(cat "$d/harness/logs/.fake-turn")" = 1 ]; then ok "$scenario (arrêt avant sauvetage)"
    else ko "$scenario code=$got"; fi
    ( cd "$d" && AGENT_BIN=./harness/fake-agent.sh bash harness/loop.sh --rescue > "$d.restart" 2>&1 ); got=$?
    [ "$got" -eq 17 ] && ok "$scenario-reprise-bloquee" || ko "$scenario-reprise-bloquee code=$got"
  done

  d="$(setup budget-avant-reprise)"
  ENV="MAX_COST=0.50" MT=2 run_loop "$d" 'max-turns commit-test'; got=$?
  [ "$got" -eq 10 ] && [ "$(cat "$d/harness/logs/.fake-turn")" = 1 ] \
    && ok "budget-avant-reprise" || ko "budget-avant-reprise code=$got"
  d="$(setup budget-avant-review)"
  ENV="AUDIT=1 MAX_COST=1" MT=2 run_loop "$d" costly; got=$?
  [ "$got" -eq 10 ] && [ ! -f "$d/harness/logs/.fake-audit" ] \
    && ok "budget-avant-review" || ko "budget-avant-review code=$got"
  d="$(setup budget-entre-reviewers)"
  ENV="AUDIT=1 AGENT_PROVIDER=codex COLLAB_MODE=dual-review CLAUDE_BIN=./harness/fake-agent.sh MAX_COST=0.05" MT=2 run_loop "$d" commit-test; got=$?
  [ "$got" -eq 10 ] && [ "$(cat "$d/harness/logs/.fake-audit")" = 1 ] \
    && ok "budget-entre-reviewers" || ko "budget-entre-reviewers code=$got"
  d="$(setup jetons-partiels)"
  ENV="AUDIT=1 AGENT_PROVIDER=codex COLLAB_MODE=dual-review CLAUDE_BIN=./harness/fake-agent.sh FAKE_AUDIT_SCENARIOS=audit-missing-usage MAX_TOKENS=10000" MT=2 run_loop "$d" commit-test; got=$?
  [ "$got" -eq 13 ] && [ "$(cat "$d/harness/logs/.fake-audit")" = 1 ] \
    && ok "jetons-partiels (mesure absente après une mesure valide)" || ko "jetons-partiels code=$got"

  d="$(setup prompt-long-stdin)"
  printf '%40000s' '' | tr ' ' x >> "$d/harness/prompt.md"
  ( cd "$d" && git add harness/prompt.md && git commit -qm 'banc : longue consigne' ) >/dev/null 2>&1
  ENV="COMMIT_MODE=harness" MT=1 run_loop "$d" parent-ready; got=$?
  [ "$got" -eq 0 ] && grep -qx '<PROMPT_STDIN>' "$d/harness/logs/.fake-argv" && \
    [ "$(wc -c < "$d/harness/logs/.fake-argv")" -lt 2000 ] \
    && ok "prompt-long-stdin (40000 octets, argv court)" || ko "prompt-long-stdin code=$got"

  d="$(setup contexte-final-borne)"
  { printf '\nPROJECT_NOTES="'; printf '%10000s' '' | tr ' ' x; printf '"\n'; } >> "$d/harness/project.sh"
  ( cd "$d" && git add harness/project.sh && git commit -qm 'banc : contexte injecte' ) >/dev/null 2>&1
  ENV="CONTEXT_POLICY=fail CONTEXT_BUDGET=5000" MT=1 run_loop "$d" parent-ready; got=$?
  [ "$got" -eq 16 ] && [ ! -f "$d/harness/logs/.fake-turn" ] \
    && ok "contexte-final-borne (PROJECT_NOTES compté avant appel)" || ko "contexte-final-borne code=$got"
  d="$(setup identite-tache)"
  MT=1 run_loop "$d" replace-task; got=$?
  [ "$got" -eq 4 ] && grep -q 'identifiants de tâches' "$d.out" \
    && ok "identite-tache (remplacement à cardinalité constante refusé)" || ko "identite-tache code=$got"

  sed -n '/^ctx_files()/,/^bom_ok()/p' "$HERE/loop.sh" | sed '$d' > "$ROOT/context.sh"
  (
    cd "$ROOT" || exit 1
    . ./context.sh
    H='context with spaces'; mkdir "$H"
    printf aaa > "$H/prompt.md"
    printf bb > 'extra context.md'
    printf cccc > final-prompt.md
    CONTEXT_FILES=('extra context.md')
    [ "$(ctx_bytes final-prompt.md)" -eq 6 ]
  ) && ok "contexte-chemins-espaces" || ko "contexte-chemins-espaces"

  # Le budget de durée, éprouvé sur la FONCTION avec un `elapsed` imposé : le
  # cas de bout en bout `plafond-de-duree` dépend, lui, du côté de la frontière
  # de seconde où tombe le lancement — c'est précisément ce qui le rendait
  # rouge un coup sur deux au CI et vert en local. Ici, aucune horloge.
  sed -n '/^WALL_MIN_SLICE=/,/^}/p' "$HERE/loop.sh" > "$ROOT/wall.sh"
  (
    . "$ROOT/wall.sh"
    x=""
    # Budget de 6 ms : épuisé des DEUX côtés de la frontière de seconde.
    for e in 0 1; do
      MAX_WALL_MINUTES=0.0001 SESSION_STARTED="$(( $(date +%s) - e ))"
      export MAX_WALL_MINUTES SESSION_STARTED
      wall_budget_reached || x="$x sous-la-seconde-non-epuise(elapsed=$e)"
    done
    # Campagne normale : le seuil ne doit rien avancer d'autre qu'une seconde.
    MAX_WALL_MINUTES=120
    SESSION_STARTED="$(( $(date +%s) - 7000 ))"; wall_budget_reached && x="$x arret-premature"
    SESSION_STARTED="$(( $(date +%s) - 7200 ))"; wall_budget_reached || x="$x plafond-rate"
    [ -z "$x" ] && exit 0
    printf '%s' "$x" > "$ROOT/wall.err"; exit 1
  ) && ok "budget-duree-sous-la-seconde (épuisé des deux côtés de la frontière, campagne normale intacte)" \
    || ko "budget-duree-sous-la-seconde :$(cat "$ROOT/wall.err" 2>/dev/null)"

  # Fonctions réelles, sans lancer de modèle ni monter de campagne.
  sed -n '/^bounded_run()/,/^) 3</p' "$HERE/loop.sh" > "$ROOT/bounded.sh"
  sed -n '/^stop_bounded()/,/^agent_run()/p' "$HERE/loop.sh" | sed '$d' >> "$ROOT/bounded.sh"
  for backend in native fallback; do
    (
      . "$ROOT/bounded.sh"
      H="$ROOT"; STOP_TIMEOUT=3
      TIMEOUT_CMD=()
      if [ "$backend" = native ]; then
        if command -v timeout >/dev/null 2>&1; then TIMEOUT_CMD=(timeout)
        elif command -v gtimeout >/dev/null 2>&1; then TIMEOUT_CMD=(gtimeout); fi
      fi
      bounded_run 0.2 bash -c 'sleep 10; echo leaked' > "$ROOT/$backend.out"; rc=$?
      [ "$rc" -eq 124 ] && [ ! -s "$ROOT/$backend.out" ] || exit 1
      printf 'stdin-intact\n' | bounded_run 2 cat > "$ROOT/$backend.stdin"
      grep -qx stdin-intact "$ROOT/$backend.stdin"
    ) && ok "delai-$backend (interruption et stdin conservé)" || ko "delai-$backend"
  done
fi

if [ "$FILTER" = "" ] || case "regressions-exploitation" in *"$FILTER"*) true ;; *) false ;; esac; then
  echo "── Régressions d'exploitation : Windows, pause, arguments et préflight ──"
  for provider in claude codex; do
    d="$(setup "parent-commit-$provider")"
    ENV="AGENT_PROVIDER=$provider FAKE_STREAM_PROVIDER=$provider COMMIT_MODE=harness" MT=1 run_loop "$d" parent-ready; got=$?
    if [ "$got" -eq 0 ] && grep -q 'commit parent vérifié' "$d.out" \
       && [ "$(git -C "$d" rev-list --count HEAD)" = 2 ] \
       && grep -q 'Ne lance aucun git add/commit' "$d"/harness/logs/turn-*.prompt.md; then
      ok "parent-commit-$provider (une livraison, cases conservées, pas de dette)"
    else ko "parent-commit-$provider code=$got"; tail -5 "$d.out"; fi
  done

  d="$(setup parent-worktree)"
  wt="$d-worktree"
  git -C "$d" worktree add -qb banc-parent "$wt" >/dev/null 2>&1
  ENV="AGENT_PROVIDER=codex FAKE_STREAM_PROVIDER=codex" MT=1 run_loop "$wt" parent-ready; got=$?
  if [ "$got" -eq 0 ] && [ -f "$wt/.git" ] && grep -q 'commit parent vérifié' "$wt.out"; then
    ok "parent-worktree (git-dir déporté, commit par le parent)"
  else ko "parent-worktree code=$got"; tail -5 "$wt.out"; fi
  case "$wt" in "$ROOT"/*) git -C "$d" worktree remove "$wt" >/dev/null 2>&1 ;; esac

  d="$(setup parent-refuse-test-supprime)"
  ENV="COMMIT_MODE=harness COLLECT_CMD=" MT=1 run_loop "$d" parent-delete; got=$?
  [ "$got" -eq 3 ] && ok "parent-refuse-test-supprime (même sans comptage)" || ko "parent-refuse-test-supprime code=$got"

  d="$(setup rescue-borne)"
  ENV="COMMIT_MODE=agent RESCUE_MAX=2 STALL_MAX=4" MT=5 run_loop "$d" 'rescue-repeat rescue-repeat rescue-repeat'; got=$?
  [ "$got" -eq 5 ] && grep -q 'rescue_without_progress' "$d.out" \
    && ok "rescue-borne (commits techniques sans progression)" || ko "rescue-borne code=$got"

  d="$(setup journal-sans-progression)"
  ENV="COMMIT_MODE=harness STALL_MAX=2" MT=5 run_loop "$d" 'metadata-only metadata-only metadata-only'; got=$?
  [ "$got" -eq 5 ] && grep -q 'tours sans commit' "$d.out" \
    && ok "journal-sans-progression (commits parent techniques ignorés)" || ko "journal-sans-progression code=$got"

  for provider in claude codex; do
    d="$(setup "infra-repetee-$provider")"
    ENV="AGENT_PROVIDER=$provider FAKE_STREAM_PROVIDER=$provider COMMIT_MODE=agent INFRA_FAILURE_MAX=2 RESCUE_MAX=4 STALL_MAX=4" MT=5 run_loop "$d" 'infra-denied infra-denied infra-denied'; got=$?
    [ "$got" -eq 15 ] && grep -q 'infrastructure_failure_repeated' "$d.out" \
      && ok "infra-repetee-$provider (arrêt après sauvegarde)" || ko "infra-repetee-$provider code=$got"
  done

  d="$(setup rescue-commit-unique)"
  ENV="RESCUE_LOG_MODE=single" MT=1 run_loop "$d" rescue-repeat; got=$?
  if [ "$got" -eq 6 ] && [ "$(git -C "$d" rev-list --count HEAD)" = 2 ] \
     && grep -q 'Retrouver le commit' "$d/harness/BUGS.md"; then
    ok "rescue-commit-unique (dette dans le même commit)"
  else ko "rescue-commit-unique code=$got"; fi

  d="$(setup aide-sans-effet)"
  rm -f "$d/harness/project.sh"
  ( cd "$d" && bash harness/loop.sh --help > "$d.help" ); got=$?
  if [ "$got" -eq 0 ] && [ ! -d "$d/harness/logs" ] && [ ! -d "$d/harness/.lock" ]; then
    ok "aide-sans-effet (sans projet, logs ou verrou)"
  else ko "aide-sans-effet code=$got"; fi

  d="$(setup nom-campagne-special)"
  cp "$HERE/init.sh" "$d/harness/"
  cp -r "$HERE/templates" "$d/harness/"
  campaign='Recherche & QA | C:\preuve été'
  ( cd "$d" && bash harness/init.sh --force --stack autre --name "$campaign" > "$d.init" 2>&1 ); got=$?
  if [ "$got" -eq 0 ] && grep -qF "$campaign" "$d/harness/TODO.md" \
     && ! grep -q '@@CAMPAIGN@@' "$d/harness/TODO.md"; then
    ok "nom-campagne-special (&, délimiteur, antislash, espaces, Unicode)"
  else ko "nom-campagne-special code=$got"; tail -4 "$d.init"; fi

  for failure in gitdir auth reviewer unlimited context; do
    d="$(setup "preflight-$failure")"
    case "$failure" in
      gitdir) printf '\nmktemp() { return 1; }\n' >> "$d/harness/project.sh"; ENV=""; want=15; pattern='Git non inscriptible' ;;
      auth) ENV="FAKE_AUTH_STATUS=1"; want=1; pattern='authentification.*indisponible' ;;
      reviewer) ENV="AUDIT=1 REVIEW_PREFLIGHT_CMD=false"; want=1; pattern='préflight audit.*indisponible' ;;
      unlimited) ENV="MAX_COST=0 MAX_TOKENS=0 MAX_WALL_MINUTES=0 ALLOW_UNLIMITED=0"; want=1; pattern='aucun plafond de coût, jetons ou durée' ;;
      context) ENV="CONTEXT_BUDGET=1 CONTEXT_POLICY=fail"; want=16; pattern='contexte obligatoire hors budget' ;;
    esac
    MT=1 run_loop "$d" parent-ready; got=$?
    if [ "$got" -eq "$want" ] && grep -q "$pattern" "$d.out" && [ ! -f "$d/harness/logs/.fake-turn" ]; then ok "preflight-$failure (aucun appel modèle)"
    else ko "preflight-$failure code=$got"; fi
  done

  d="$(setup executable-espaces)"
  cp "$d/harness/fake-agent.sh" "$d/harness/agent & espaces.sh"
  ( cd "$d" && git add -A && git commit -qm 'banc : exécutable à espaces' ) >/dev/null 2>&1
  ( cd "$d" && env AGENT_BIN='./harness/agent & espaces.sh' COMMIT_MODE=harness \
      FAKE_SCENARIOS=parent-ready MAX_TURNS=1 bash harness/loop.sh > "$d.out" 2>&1 ); got=$?
  [ "$got" -eq 0 ] && ok "executable-espaces (chemin indivisible)" || ko "executable-espaces code=$got"

  d="$(setup budget-chaud-protege)"
  mkdir -p "$d/harness/logs"
  sed -n '/^hot_settings()/,/^}/p' "$HERE/loop.sh" > "$d/harness/hot.sh"
  ( cd "$d" && . harness/hot.sh
    H=harness; ALLOW_UNLIMITED=0; MAX_COST=0; MAX_TOKENS=0; MAX_WALL_MINUTES=120; MAX_TURNS=40
    say() { :; }; runtime_write() { :; }
    printf '0\n' > harness/logs/MAX_WALL_MINUTES
    hot_settings
    [ "$MAX_WALL_MINUTES" = 120 ] || exit 1
    ALLOW_UNLIMITED=1
    printf '0\n' > harness/logs/MAX_WALL_MINUTES
    hot_settings
    [ "$MAX_WALL_MINUTES" = 0 ]
  ); got=$?
  [ "$got" -eq 0 ] && ok "budget-chaud-protege (illimité seulement explicite)" || ko "budget-chaud-protege"

  d="$(setup arguments-natifs)"
  cat >> "$d/harness/project.sh" <<'ARGS'
CODEX_EXTRA_ARGS=(-c 'label="un chemin & des espaces"')
CODEX_REVIEW_EXTRA_ARGS=(-c 'label="review séparée"')
CODEX_WRITABLE_DIRS=('un dossier avec espaces')
CODEX_DISABLED_MCP_SERVERS=(test_server)
ARGS
  ( cd "$d" && git add harness/project.sh && git commit -qm 'banc : arguments natifs' ) >/dev/null 2>&1
  ENV="AGENT_PROVIDER=codex FAKE_STREAM_PROVIDER=codex AUDIT=1" MT=1 run_loop "$d" parent-ready; got=$?
  x=""
  grep -qx 'label="un chemin & des espaces"' "$d/harness/logs/.fake-argv" || x="$x execution"
  grep -q 'sandbox_workspace_write.writable_roots=\["un dossier avec espaces"\]' "$d/harness/logs/.fake-argv" || x="$x racines"
  # Clé NUE : entre guillemets, le CLI fabrique une table neuve au lieu de
  # fusionner, et meurt au chargement de sa configuration (« invalid transport »).
  grep -qFx 'mcp_servers.test_server.enabled=false' "$d/harness/logs/.fake-argv" || x="$x mcp"
  grep -qx 'label="review séparée"' "$d/harness/logs/.fake-argv-audit" || x="$x review"
  grep -q writable_roots "$d/harness/logs/.fake-argv-audit" && x="$x reviewer-inscriptible"
  # Rendre git visible à l'agent vaut pour les DEUX rôles — et d'abord pour
  # l'examinateur : aveugle à son diff, il approuve tout sans le dire.
  safe='shell_environment_policy.set={GIT_CONFIG_COUNT="1",GIT_CONFIG_KEY_0="safe.directory",GIT_CONFIG_VALUE_0="*"}'
  grep -qFx "$safe" "$d/harness/logs/.fake-argv"       || x="$x safe-directory"
  grep -qFx "$safe" "$d/harness/logs/.fake-argv-audit" || x="$x safe-directory-reviewer"
  [ -z "$x" ] && ok "arguments-natifs (valeurs indivisibles, rôles distincts)" || ko "arguments-natifs :$x (code=$got)"
  # Le dépôt de CE cas est repris plus bas par la reprise Codex : son project.sh
  # porte les tableaux que l'adaptateur extrait relit. Nommé explicitement — sur
  # le `$d` ambiant, tout cas inséré entre les deux faisait tomber la reprise sur
  # un `unbound variable`, sans un mot du vrai coupable. Mesuré.
  ARGS_DIR="$d"

  # `off` coupe l'injection ; un réglage explicite du projet la remplace au lieu
  # de s'y ajouter — sinon le nôtre, venant APRÈS dans argv, écraserait le sien.
  d="$(setup safe-directory-reglable)"
  ENV="AGENT_PROVIDER=codex FAKE_STREAM_PROVIDER=codex CODEX_GIT_SAFE_DIRECTORY=off" MT=1 \
    run_loop "$d" parent-ready >/dev/null 2>&1
  x=""
  grep -q 'shell_environment_policy' "$d/harness/logs/.fake-argv" && x="$x off-inopérant"
  d="$(setup safe-directory-projet)"
  printf 'CODEX_EXTRA_ARGS=(-c %s)\n' "'shell_environment_policy.inherit=\"all\"'" >> "$d/harness/project.sh"
  ( cd "$d" && git add harness/project.sh && git commit -qm 'banc : politique du projet' ) >/dev/null 2>&1
  ENV="AGENT_PROVIDER=codex FAKE_STREAM_PROVIDER=codex" MT=1 run_loop "$d" parent-ready >/dev/null 2>&1
  grep -qFx 'shell_environment_policy.inherit="all"' "$d/harness/logs/.fake-argv" || x="$x reglage-projet-perdu"
  grep -q 'GIT_CONFIG_COUNT' "$d/harness/logs/.fake-argv" && x="$x ecrase-le-reglage-projet"
  [ -z "$x" ] && ok "safe-directory-reglable (off respecté, réglage du projet prioritaire)" || ko "safe-directory-reglable :$x"


  # Éprouver le point d'entrée de reprise sans génération réelle : le faux CLI
  # enregistre exactement argv, y compris le SID et les configurations.
  sed -n '/^provider_args()/,/^stop_bounded()/p' "$HERE/loop.sh" | sed '$d' > "$ARGS_DIR/harness/adapter.sh"
  sed -n '/^bounded_run()/,/^) 3</p' "$HERE/loop.sh" >> "$ARGS_DIR/harness/adapter.sh"
  sed -n '/^stop_bounded()/,/^agent_run()/p' "$HERE/loop.sh" | sed '$d' >> "$ARGS_DIR/harness/adapter.sh"
  ( cd "$ARGS_DIR" && . harness/project.sh && . harness/adapter.sh
    PROVIDER=codex; AGENT_BIN=./harness/fake-agent.sh; TIMEOUT_CMD=(); TURN_TIMEOUT=120; STOP_TIMEOUT=3; H=harness
    if python3 -c 'import json' >/dev/null 2>&1; then PYTHON=python3; else PYTHON=python; fi
    export FAKE_SCENARIOS=nothing
    agent_run_raw execution harness/prompt.md harness/logs/resume.jsonl harness/logs/resume.err \
      harness/logs/resume.debug '' preserved-session
  )
  x=""
  for arg in resume preserved-session 'label="un chemin & des espaces"'; do
    grep -qxF -- "$arg" "$ARGS_DIR/harness/logs/.fake-argv" || x="$x argument-perdu"
  done
  grep -q 'writable_roots' "$ARGS_DIR/harness/logs/.fake-argv" || x="$x racines-perdues"
  grep -q 'test_server' "$ARGS_DIR/harness/logs/.fake-argv" || x="$x mcp-perdu"
  [ -z "$x" ] && ok "arguments-reprise-codex (SID et configurations conservés)" || ko "arguments-reprise-codex :$x"
  # L'avertissement du modèle d'examen porte DEUX arguments de portée inégale.
  # Le COÛT vaut partout : vide = défaut du CLI = le modèle le plus capable,
  # donc le plus cher, pour « une fraction du travail d'un tour » — mesuré à
  # 11,74 $, 5,71 $ et 9,98 $ sur trois relectures réelles. Les ANGLES MORTS ne
  # valent que si un examinateur partage le fournisseur du rédacteur. Réduire
  # l'avertissement au second argument le rend muet en cross-review, où le
  # lecteur conclut alors qu'il est en règle et découvre la facture après : ce
  # banc existe pour que cette erreur ne puisse pas être refaite deux fois.
  d="$(setup audit-model-avertissement)"
  ( cd "$d" && env AGENT_BIN=./harness/fake-agent.sh AUDIT=1 MODEL=redacteur-banc \
      PROVIDER_PREFLIGHT=off bash harness/loop.sh --check >"$d.solo" 2>&1 )
  ( cd "$d" && env AGENT_BIN=./harness/fake-agent.sh AUDIT=1 MODEL=redacteur-banc \
      PROVIDER_PREFLIGHT=off COLLAB_MODE=cross-review REVIEW_AGENT_BIN=./harness/fake-agent.sh \
      bash harness/loop.sh --check >"$d.croise" 2>&1 )
  ( cd "$d" && env AGENT_BIN=./harness/fake-agent.sh AUDIT=1 MODEL=redacteur-banc \
      AUDIT_MODEL=examinateur-leger PROVIDER_PREFLIGHT=off bash harness/loop.sh --check >"$d.regle" 2>&1 )
  x=""
  grep -q 'plus CHER' "$d.solo"     || x="$x solo-sans-cout"
  grep -q 'angles morts' "$d.solo"  || x="$x solo-sans-angles-morts"
  grep -q 'plus CHER' "$d.croise"   || x="$x croise-sans-cout"
  grep -q 'angles morts' "$d.croise" && x="$x croise-angles-morts-hors-sujet"
  grep -q 'plus CHER' "$d.regle"    && x="$x crie-alors-que-regle"
  [ -z "$x" ] && ok "audit-model-avertissement (coût partout, angles morts si même fournisseur, muet si réglé)" \
              || ko "audit-model-avertissement :$x"

  # Codex dans un worktree LIÉ ne peut pas écrire index.lock : il vit dans les
  # métadonnées du dépôt principal, hors de son bac à sable. Le préflight refuse
  # au démarrage, au lieu de laisser découvrir au bout de plusieurs tours que
  # rien n'a été commité — la sonde d'écriture, elle, mesure le PARENT.
  d="$(setup worktree-codex)"
  ( cd "$d" && git worktree add -q ../worktree-codex-lie -b campagne-banc ) >/dev/null 2>&1
  w="$ROOT/worktree-codex-lie"
  if [ -d "$w/harness" ]; then
    ( cd "$w" && env AGENT_BIN=./harness/fake-agent.sh AGENT_PROVIDER=codex COMMIT_MODE=agent \
        PROVIDER_PREFLIGHT=off bash harness/loop.sh --check >"$w.out" 2>&1 ); got=$?
    x=""
    [ "$got" -eq 15 ] || x="$x code=$got"
    grep -q 'worktree' "$w.out" || x="$x sans-explication"
    ( cd "$w" && env AGENT_BIN=./harness/fake-agent.sh AGENT_PROVIDER=codex \
        PROVIDER_PREFLIGHT=off bash harness/loop.sh --check >"$w.auto" 2>&1 ) || x="$x defaut-refuse"
    [ -z "$x" ] && ok "worktree-codex (COMMIT_MODE=agent refusé, le défaut passe)" \
                || ko "worktree-codex :$x"
    ( cd "$d" && git worktree remove --force ../worktree-codex-lie ) >/dev/null 2>&1
  else
    SKIP=$((SKIP+1)); printf '  \033[33m~\033[0m %s\n' "worktree-codex (git worktree indisponible)"
  fi

  for action in pause stop-now; do
    d="$(setup "controle-$action")"
    printf '#!/usr/bin/env bash\ncase "$1" in auth|login|exec) if [ "${2:-}" = --help ] || [ "${2:-}" = status ]; then exec ./harness/fake-agent.sh "$@"; fi ;; esac\nprintf started > harness/logs/agent-started\nsleep 4\nexec ./harness/fake-agent.sh "$@"\n' > "$d/harness/slow.sh"
    chmod +x "$d/harness/slow.sh"
    ( cd "$d" && git add -A && git commit -qm 'banc : agent lent' ) >/dev/null 2>&1
    ( cd "$d" && exec env AGENT_BIN=./harness/slow.sh PROVIDER_PREFLIGHT=off COMMIT_MODE=harness \
        FAKE_SCENARIOS=parent-ready MAX_TURNS=3 bash harness/loop.sh > "$d.out" 2>&1 ) &
    controller=$!
    i=0; while [ ! -f "$d/harness/logs/agent-started" ] && kill -0 "$controller" 2>/dev/null && [ "$i" -lt 60 ]; do sleep 1; i=$((i+1)); done
    ( cd "$d" && bash harness/loop.sh "--$action" > "$d.control" 2>&1 )
    wait "$controller"; got=$?
    if [ "$action" = pause ]; then
      if [ "$got" -eq 0 ] && grep -q 'commit parent vérifié' "$d.out" && grep -q 'pause :' "$d.out" \
         && [ ! -d "$d/harness/.lock" ]; then ok "pause-transactionnelle (travail vérifié et commité)"
      else ko "pause-transactionnelle code=$got"; tail -5 "$d.out"; fi
    else
      [ "$got" -eq 130 ] && [ ! -d "$d/harness/.lock" ] \
        && ok "stop-now (enfant interrompu, verrou rendu)" || ko "stop-now code=$got"
    fi
  done
fi

if [ "$FILTER" = "" ] || case "regressions-2.0" in *"$FILTER"*) true ;; *) false ;; esac; then
  echo "── Régressions 2.0.0 : usage inconnu, arrêt confirmé, --stop différé, SANS-TEST parent, identifiants, contrat de reprise ──"

  # R1 — un incident sans mesure ne vide plus le budget de jetons : les rejeux
  # bornés reprennent, la campagne livre, le cumul incomplet se voit. Mesuré
  # avant : rc=13 « plafond atteint » dès le premier 529, 429 ou crash.
  for provider in claude codex; do
    for incident in api-error quota-error crash; do
      d="$(setup "jetons-incident-$provider-$incident")"
      ENV="AGENT_PROVIDER=$provider FAKE_STREAM_PROVIDER=$provider MAX_TOKENS=100000000 QUOTA_RETRY_WAIT=1" MT=3 run_loop "$d" "commit-test $incident commit-test"; got=$?
      if [ "$got" -eq 6 ] && [ "$(git -C "$d" rev-list --count HEAD)" = 3 ] \
         && grep -q 'cumul incomplet : 1 appel' "$d.out" && grep -q '+1 appel(s) non mesuré' "$d.out"; then
        ok "jetons-incident-apres-succes ($provider · $incident : reprise, deux livraisons, cumul incomplet affiché)"
      else ko "jetons-incident-apres-succes $provider $incident code=$got"; tail -4 "$d.out"; fi
    done
  done
  d="$(setup jetons-quota-trace)"
  ENV="MAX_TOKENS=100000000 QUOTA_RETRY_WAIT=1" MT=3 run_loop "$d" 'commit-test quota-error commit-test'; got=$?
  [ "$got" -eq 6 ] && grep -q 'QUOTA' "$d/harness/logs/turns.tsv" \
    && ok "jetons-quota-trace (ligne QUOTA, attente puis nouvel appel)" || ko "jetons-quota-trace code=$got"
  d="$(setup cout-transitoire-temoin)"
  ENV="MAX_COST=1000" MT=3 run_loop "$d" 'commit-test api-error commit-test'; got=$?
  [ "$got" -eq 6 ] && [ "$(git -C "$d" rev-list --count HEAD)" = 3 ] \
    && ok "cout-transitoire-temoin (MAX_COST seul : inchangé)" || ko "cout-transitoire-temoin code=$got"
  d="$(setup jetons-timeout-apres-succes)"
  ENV="MAX_TOKENS=100000000 TURN_TIMEOUT=3" MT=3 run_loop "$d" 'commit-test timeout-probe commit-test'; got=$?
  [ "$got" -eq 6 ] && [ "$(git -C "$d" rev-list --count HEAD)" = 3 ] && grep -q 'cumul incomplet' "$d.out" \
    && ok "jetons-timeout-apres-succes (tour coupé par TURN_TIMEOUT, poursuite, cumul incomplet)" \
    || { ko "jetons-timeout-apres-succes code=$got"; tail -4 "$d.out"; }
  d="$(setup jetons-premier-appel-interrompu)"
  ENV="MAX_TOKENS=100000000" MT=3 run_loop "$d" 'crash commit-test commit-test'; got=$?
  [ "$got" -eq 6 ] && [ "$(git -C "$d" rev-list --count HEAD)" = 3 ] \
    && ok "jetons-premier-appel-interrompu (crash au tour 1 : la campagne continue)" || ko "jetons-premier-appel-interrompu code=$got"
  d="$(setup jetons-codex-turn-failed-sans-usage)"
  ENV="AGENT_PROVIDER=codex FAKE_STREAM_PROVIDER=codex MAX_TOKENS=100000000" MT=3 run_loop "$d" 'commit-test reported-failure-nousage commit-test'; got=$?
  [ "$got" -eq 6 ] && [ "$(git -C "$d" rev-list --count HEAD)" = 3 ] && grep -q 'cumul incomplet' "$d.out" \
    && ok "jetons-codex-turn-failed-sans-usage (échec terminal sans mesure = incident, pas plafond)" \
    || { ko "jetons-codex-turn-failed-sans-usage code=$got"; tail -4 "$d.out"; }
  d="$(setup jetons-review-interrompue)"
  ( cd "$d" && env AUDIT=1 FAKE_AUDIT_SCENARIOS='audit-crash audit-clean audit-clean' FAKE_SCENARIOS='commit-test commit-test commit-test' \
      AGENT_BIN=./harness/fake-agent.sh MAX_TOKENS=100000000 MAX_TURNS=3 RETRY_WAIT=0 API_RETRY_WAIT=1 TURN_TIMEOUT=120 \
      bash harness/loop.sh > "$d.out" 2>&1 ); got=$?
  if [ "$got" -eq 6 ] && grep -q 'verdict=indisponible' "$d/harness/logs/audit.tsv" \
     && [ "$(grep -c 'verdict=clean' "$d/harness/logs/audit.tsv")" = 2 ] && grep -q 'cumul incomplet' "$d.out"; then
    ok "jetons-review-interrompue (reviewer coupé : examen indisponible, campagne poursuivie, cumul incomplet)"
  else ko "jetons-review-interrompue code=$got"; tail -4 "$d.out"; fi
  # Les deux refus « appel abouti sans mesure » restent éprouvés par
  # plafond-de-jetons-indisponible et jetons-partiels.

  # R2 — le signal SANS-TEST désigne le commit réellement livré, dans les deux
  # modes ; un commit parent refusé n'en émet aucun.
  d="$(setup sans-test-parent)"
  ENV="COMMIT_MODE=harness" MT=1 run_loop "$d" parent-ready; got=$?
  if [ "$got" -eq 0 ] && grep -q "SANS-TEST.*$(git -C "$d" rev-parse --short HEAD)" "$d/harness/logs/turns.tsv"; then
    ok "sans-test-parent (signal après le commit parent, avec son SHA)"
  else ko "sans-test-parent code=$got"; grep 'SANS-TEST' "$d/harness/logs/turns.tsv" 2>/dev/null; fi
  d="$(setup sans-test-commit-refuse)"
  ENV="COMMIT_MODE=harness" MT=1 run_loop "$d" parent-delete; got=$?
  [ "$got" -eq 3 ] && ! grep -q 'SANS-TEST' "$d/harness/logs/turns.tsv" 2>/dev/null \
    && ok "sans-test-commit-refuse (livraison refusée : aucun faux signal)" || ko "sans-test-commit-refuse code=$got"

  # R4 — identifiants : premier par ligne, 1 à 3 lettres, sans intervalle awk.
  sed -n '/^todo_ids()/,/^}/p' "$HERE/loop.sh" > "$ROOT/todo-ids.sh"
  mkdir -p "$ROOT/ids"
  printf '%s\n' '- [ ] **[T1]** a' '- [x] **[T16.1]** sous-tâche' '- [ ] **[AB12]** deux lettres' \
    '- [ ] **[ABC3-x]** trois lettres' '- [ ] **[ABCD4]** quatre lettres' '- [ ] **[T5]** dépend de [T3] et [T4]' \
    '  - [ ] **[U7.2]** indentée' > "$ROOT/ids/TODO.md"
  want='AB12 ABC3-x T1 T16.1 T5 U7.2'
  got_ids="$( H="$ROOT/ids"; . "$ROOT/todo-ids.sh"; todo_ids | tr '\n' ' ' | sed 's/ $//' )"
  [ "$got_ids" = "$want" ] && ok "identifiants-awk-portables (premier identifiant par ligne, 1 à 3 lettres, sous-tâches)" \
    || ko "identifiants-awk-portables : « $got_ids »"
  if command -v gawk >/dev/null 2>&1; then
    got_ids="$( H="$ROOT/ids"; awk() { gawk --traditional "$@"; }; . "$ROOT/todo-ids.sh"; todo_ids | tr '\n' ' ' | sed 's/ $//' )"
    [ "$got_ids" = "$want" ] && ok "identifiants-awk-historiques (gawk --traditional : intervalles désactivés)" \
      || ko "identifiants-awk-historiques : « $got_ids »"
  else echo "  · identifiants-awk-historiques : gawk absent, non exécuté ici"; fi

  # N1 — arrêt borné et confirmé : taskkill refusé ou lent ne suspend plus la
  # borne ; sous Windows l'arrêt est alors NON CONFIRMÉ et marqué, ailleurs ps
  # voit tout l'arbre et confirme. Fonctions réelles, sans campagne.
  sed -n '/^bounded_run()/,/^) 3</p' "$HERE/loop.sh" > "$ROOT/stop.sh"
  sed -n '/^stop_bounded()/,/^agent_run()/p' "$HERE/loop.sh" | sed '$d' >> "$ROOT/stop.sh"
  for tk in refuse lent; do
    (
      H="$ROOT/stop-$tk"; mkdir -p "$H/logs"; STOP_TIMEOUT=2; TIMEOUT_CMD=()
      . "$ROOT/stop.sh"
      if [ "$tk" = refuse ]; then taskkill() { return 1; }; else taskkill() { sleep 20; return 0; }; fi
      s=$(date +%s); bounded_run 1 bash -c 'sleep 30'; rc=$?; e=$(date +%s)
      [ "$rc" -eq 124 ] || exit 1
      [ $((e - s)) -le 14 ] || exit 2
      if [ -r "/proc/$$/winpid" ]; then [ -f "$H/logs/stop-unconfirmed" ] || exit 3
      else [ ! -f "$H/logs/stop-unconfirmed" ] || exit 4; fi
      exit 0
    ); rc=$?
    case "$rc" in
      0) ok "arret-taskkill-$tk (borne tenue ; arrêt confirmé, ou marqué sous Windows)" ;;
      1) ko "arret-taskkill-$tk : code ≠ 124" ;;
      2) ko "arret-taskkill-$tk : borne non tenue (taskkill attendu)" ;;
      *) ko "arret-taskkill-$tk : marqueur incohérent ($rc)" ;;
    esac
  done
  d="$(setup arret-non-confirme-bloque)"
  mkdir -p "$d/harness/logs"; printf 'at=banc\ncontext=banc\npid=999999\nwinpid=\n' > "$d/harness/logs/stop-unconfirmed"
  MT=1 run_loop "$d" commit-test; got=$?
  x=""; [ "$got" -eq 18 ] || x="$x lancement=$got"; [ -f "$d/harness/logs/.fake-turn" ] && x="$x agent-lance"
  ( cd "$d" && AGENT_BIN=./harness/fake-agent.sh bash harness/loop.sh --rescue > "$d.rescue" 2>&1 ); [ $? -eq 18 ] || x="$x rescue-non-bloque"
  ( cd "$d" && AGENT_BIN=./harness/fake-agent.sh bash harness/loop.sh --check > "$d.check" 2>&1 ) || x="$x check-bloque"
  ( cd "$d" && bash harness/loop.sh --confirm-stopped > "$d.confirm" 2>&1 ) || x="$x confirmation-refusee"
  [ -f "$d/harness/logs/stop-unconfirmed" ] && x="$x marqueur-restant"
  [ -z "$x" ] && ok "arret-non-confirme-bloque (18 au lancement et à --rescue, --check libre, levée par --confirm-stopped)" \
    || ko "arret-non-confirme-bloque :$x"

  # D4 — trois commandes d'arrêt : --stop laisse l'agent finir et sort en 130
  # sans vérifier (--rescue sauve) ; un signal interrompt l'agent tout de suite.
  for action in stop signal; do
    d="$(setup "controle-$action")"
    printf '#!/usr/bin/env bash\ncase "$1" in auth|login|exec) if [ "${2:-}" = --help ] || [ "${2:-}" = status ]; then exec ./harness/fake-agent.sh "$@"; fi ;; esac\nprintf started > harness/logs/agent-started\nsleep 4\n./harness/fake-agent.sh "$@"; rc=$?\nprintf done > harness/logs/agent-finished\nexit $rc\n' > "$d/harness/slow.sh"
    chmod +x "$d/harness/slow.sh"
    ( cd "$d" && git add -A && git commit -qm 'banc : agent lent' ) >/dev/null 2>&1
    ( cd "$d" && exec env AGENT_BIN=./harness/slow.sh PROVIDER_PREFLIGHT=off COMMIT_MODE=agent \
        FAKE_SCENARIOS=rescue-repeat MAX_TURNS=3 RETRY_WAIT=0 bash harness/loop.sh > "$d.out" 2>&1 ) &
    controller=$!
    i=0; while [ ! -f "$d/harness/logs/agent-started" ] && kill -0 "$controller" 2>/dev/null && [ "$i" -lt 60 ]; do sleep 1; i=$((i+1)); done
    if [ "$action" = stop ]; then ( cd "$d" && bash harness/loop.sh --stop > "$d.control" 2>&1 )
    else kill -TERM "$controller" 2>/dev/null; fi
    wait "$controller"; got=$?
    x=""; [ "$got" -eq 130 ] || x="$x code=$got"; [ -d "$d/harness/.lock" ] && x="$x verrou-laisse"
    if [ "$action" = stop ]; then
      [ -f "$d/harness/logs/agent-finished" ] || x="$x agent-interrompu"
      grep -q 'vérification de la suite' "$d.out" && x="$x tour-verifie"
      [ -n "$(git -C "$d" status --porcelain)" ] || x="$x travail-absent"
      ( cd "$d" && AGENT_BIN=./harness/fake-agent.sh bash harness/loop.sh --rescue > "$d.rescue" 2>&1 ) || x="$x rescue=$?"
      [ -z "$x" ] && ok "controle-stop-differe (l'agent finit, 130 sans vérification, travail sauvé par --rescue)" \
        || { ko "controle-stop-differe :$x"; tail -4 "$d.out"; }
    else
      [ -f "$d/harness/logs/agent-finished" ] && x="$x agent-non-interrompu"
      [ -z "$x" ] && ok "controle-signal-immediat (TERM : agent interrompu avant sa fin, 130)" \
        || { ko "controle-signal-immediat :$x"; tail -4 "$d.out"; }
    fi
  done

  # La tâche COCHÉE mais jamais vérifiée : l'agent commite, coche sa case, et
  # `--stop` sort avant la vérification et l'examen. `--rescue` ne rattrape
  # rien (l'arbre est propre, c'est l'agent qui a commité) et `reprise_guard`
  # non plus (il garde les fichiers gelés, pas les cases cochées sans preuve).
  # Vécu : onze minutes de tour, un commit, et ZÉRO ligne dans turns.tsv — la
  # session suivante reprend à la tâche d'après et n'y revient jamais.
  d="$(setup controle-stop-coche)"
  printf '#!/usr/bin/env bash\ncase "$1" in auth|login|exec) if [ "${2:-}" = --help ] || [ "${2:-}" = status ]; then exec ./harness/fake-agent.sh "$@"; fi ;; esac\nprintf started > harness/logs/agent-started\nsleep 4\nexec ./harness/fake-agent.sh "$@"\n' > "$d/harness/slow.sh"
  chmod +x "$d/harness/slow.sh"
  ( cd "$d" && git add -A && git commit -qm 'banc : agent lent' ) >/dev/null 2>&1
  ( cd "$d" && exec env AGENT_BIN=./harness/slow.sh PROVIDER_PREFLIGHT=off COMMIT_MODE=agent \
      FAKE_SCENARIOS='commit-test commit-test' MAX_TURNS=3 bash harness/loop.sh > "$d.out" 2>&1 ) &
  controller=$!
  i=0; while [ ! -f "$d/harness/logs/agent-started" ] && kill -0 "$controller" 2>/dev/null && [ "$i" -lt 60 ]; do sleep 1; i=$((i+1)); done
  ( cd "$d" && bash harness/loop.sh --stop > "$d.control" 2>&1 )
  wait "$controller"; got=$?
  x=""
  [ "$got" -eq 130 ] || x="$x code=$got"
  # 1. le registre est complet : le tour arrêté laisse une ligne.
  grep -q 'stop=avant-verification' "$d/harness/logs/turns.tsv" 2>/dev/null || x="$x turns-sans-ligne-arret"
  if [ -z "$(git -C "$d" status --porcelain)" ]; then
    # 2. la dette est portée à l'humain, et 3. le préflight suivant la redit.
    [ -f "$d/harness/logs/stop-unverified" ] || x="$x marqueur-absent"
    grep -q 'JAMAIS vérifiée' "$d/harness/BUGS.md" 2>/dev/null || x="$x bugs-muet"
    ( cd "$d" && AGENT_BIN=./harness/fake-agent.sh bash harness/loop.sh --check > "$d.check" 2>&1 )
    grep -q "n'a JAMAIS été vérifié" "$d.check" || x="$x preflight-suivant-muet"
  else
    # Arbre sale : --rescue rattrape, il n'y a PAS de dette — et surtout pas
    # d'avertissement, sinon on crie au loup à chaque --stop.
    [ -f "$d/harness/logs/stop-unverified" ] && x="$x faux-positif-arbre-sale"
  fi
  [ -z "$x" ] && ok "controle-stop-coche (ligne d'arrêt, dette dans BUGS.md, redite au préflight)" \
    || { ko "controle-stop-coche :$x"; tail -4 "$d.out"; }

  # N3 — contrat de reprise (codex-cli 0.153.4) : le faux CLI refuse à la
  # reprise ce que le vrai refuse ; le préflight refuse avant tout appel une
  # option de CODEX_EXTRA_ARGS qui ferait échouer la reprise en plein tour.
  d="$(setup arguments-reprise-contrat)"
  ( cd "$d" && ./harness/fake-agent.sh exec resume --sandbox read-only 11111111-2222-3333-4444-555555555555 - < /dev/null > /dev/null 2> "$d.err" ); got=$?
  [ "$got" -eq 2 ] && grep -q 'unexpected argument' "$d.err" \
    && ok "arguments-reprise-contrat (faux CLI strict : --sandbox refusé à la reprise)" || ko "arguments-reprise-contrat code=$got"
  printf 'CODEX_EXTRA_ARGS=(--sandbox read-only)\n' >> "$d/harness/project.sh"
  ( cd "$d" && git add harness/project.sh && git commit -qm 'banc : option incompatible avec la reprise' ) >/dev/null 2>&1
  ENV="AGENT_PROVIDER=codex FAKE_STREAM_PROVIDER=codex" MT=1 run_loop "$d" commit-test; got=$?
  [ "$got" -eq 1 ] && grep -q 'refusé par « codex exec resume »' "$d.out" && [ ! -f "$d/harness/logs/.fake-turn" ] \
    && ok "preflight-extra-args-reprise (option de premier lancement refusée avant tout appel)" || ko "preflight-extra-args-reprise code=$got"

  d="$(setup aide-controles)"
  ( cd "$d" && bash harness/loop.sh --help > "$d.help" ); got=$?
  [ "$got" -eq 0 ] && grep -q -- '--confirm-stopped' "$d.help" && grep -q -- '--stop-now' "$d.help" && grep -q -- '--pause' "$d.help" \
    && ok "aide-controles (pause, stop, stop-now, confirm-stopped)" || ko "aide-controles"
fi
