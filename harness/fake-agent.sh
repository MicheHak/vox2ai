#!/usr/bin/env bash
# fake-agent.sh — un faux `claude -p` pour éprouver le moteur SANS consommer de
# quota. Il imite le flux `stream-json` du vrai CLI (événements d'outils, ligne
# `result` avec motif d'arrêt, coût, identifiant de session) et joue une action
# scriptée sur le dépôt : commiter, laisser un chantier sale, casser la suite,
# supprimer un test, revendiquer COMPLETE…
#
# C'est ce banc qui a validé les garde-fous 2, 3, 4, 5, le sauvetage, le plafond
# de coût et la reprise de session. Il n'était PAS versionné jusqu'au 30/07 : il
# fallait le réécrire à chaque modification du moteur. Il l'est maintenant.
#
# Emploi (via selftest.sh, ou à la main) :
#   FAKE_SCENARIOS="commit-test commit-notest complete" \
#   AGENT_BIN=./harness/fake-agent.sh ./harness/loop.sh
#
# Un scénario est consommé par INVOCATION (une reprise `--resume` en consomme
# un aussi — c'est ainsi qu'on teste la reprise). Après le dernier, le faux
# agent ne fait plus rien.

set -uo pipefail

if [ "${1:-}" = auth ] || [ "${1:-}" = login ]; then
  [ "${2:-}" = --help ] && { echo 'status'; exit 0; }
  [ "${2:-}" = status ] && exit "${FAKE_AUTH_STATUS:-0}"
fi

# Le préflight Codex vérifie l'existence du sous-commande `exec`. Cette sonde ne
# doit consommer ni scénario ni quota du faux agent.
if [ "${1:-}" = exec ] && [ "${2:-}" = --help ]; then
  echo "fake codex exec"
  exit 0
fi

# Contrat de REPRISE relevé hors ligne sur codex-cli 0.153.4 (`exec resume
# --help`) : accepte -c/--config, -m/--model, --json, --last, --all, --enable,
# --disable, -i/--image, --strict-config, --thread-source,
# --skip-git-repo-check, --ephemeral, les --dangerously-*, le SID et `-` ;
# REFUSE --sandbox, -C/--cd, --add-dir, -o, --output-schema, --color, -p. Le
# faux CLI l'applique comme clap (code 2) : le banc prouve l'ACCEPTATION des
# arguments de reprise, plus seulement leur transmission.
if [ "${1:-}" = exec ] && [ "${2:-}" = resume ]; then
  expect_value=0
  for a in "${@:3}"; do
    if [ "$expect_value" -eq 1 ]; then expect_value=0; continue; fi
    case "$a" in
      -c|--config|-m|--model|-i|--image|--enable|--disable|--thread-source) expect_value=1 ;;
      -|--json|--last|--all|--strict-config|--skip-git-repo-check|--ephemeral|--dangerously-*|-c*|-m*) ;;
      --*|-?) echo "error: unexpected argument '$a' found" >&2; exit 2 ;;
    esac
  done
fi

SID="11111111-2222-3333-4444-555555555555"
STATE="${FAKE_STATE:-harness/logs/.fake-turn}"
SCENARIOS="${FAKE_SCENARIOS:-nothing}"
FAKE_STREAM_PROVIDER="${FAKE_STREAM_PROVIDER:-auto}"
FAKE_TOKEN_USAGE="${FAKE_TOKEN_USAGE:-1000}"
STDIN_PROMPT=""
[ "${2:-}" = "Applique la consigne fournie sur stdin." ] && STDIN_PROMPT="$(cat)"
for a in "$@"; do
  [ "$a" = "-" ] && STDIN_PROMPT="$(cat)"
done
if [ "$FAKE_STREAM_PROVIDER" = auto ]; then
  [ "${1:-}" = exec ] && FAKE_STREAM_PROVIDER=codex || FAKE_STREAM_PROVIDER=claude
fi

# ── L'EXAMEN ── la boucle lance le MÊME binaire pour examiner le tour qu'elle
# vient de vérifier. Il a sa propre liste de scénarios, son propre compteur et
# son propre fichier d'argv : sinon un examen consommerait le scénario du tour
# suivant, et tous les cas du banc se décaleraient d'un cran.
#
# On le reconnaît à la PREMIÈRE PHRASE de sa consigne, pas au jeton de verdict :
# ce jeton figure aussi dans le rapport, que la boucle réinjecte dans la consigne
# du tour de CORRECTION — le faux agent y rendait un verdict au lieu de
# travailler, et la campagne mourait en « trois tours sans commit ».
is_audit=0
for a in "$@"; do case "$a" in *"Tu es l'EXAMINATEUR"*) is_audit=1 ;; esac; done
case "$STDIN_PROMPT" in *"Tu es l'EXAMINATEUR"*) is_audit=1 ;; esac
ARGV=".fake-argv"
if [ "$is_audit" -eq 1 ]; then
  STATE="${FAKE_AUDIT_STATE:-harness/logs/.fake-audit}"
  SCENARIOS="${FAKE_AUDIT_SCENARIOS:-audit-clean}"
  ARGV=".fake-argv-audit"
fi

resumed=0
for a in "$@"; do case "$a" in --resume|resume) resumed=1 ;; esac; done

mkdir -p "$(dirname "$STATE")" 2>/dev/null
# La ligne de commande REÇUE, un argument par ligne : c'est la seule façon de
# vérifier ce que la boucle passe vraiment au CLI (un drapeau qui avale l'option
# suivante ne se voit nulle part ailleurs). Le prompt est remplacé par un jeton :
# il fait des milliers de caractères et n'apporte rien ici.
: > "$(dirname "$STATE")/$ARGV"
for a in "$@"; do
  case "$a" in
    *"Tu travailles"*|*"Tu as été coupé"*|*"Consigne"*|*"EXAMINATEUR"*) printf '<PROMPT>\n' ;;
    *) printf '%s\n' "$a" ;;
  esac
done >> "$(dirname "$STATE")/$ARGV"
[ -n "$STDIN_PROMPT" ] && printf '<PROMPT_STDIN>\n' >> "$(dirname "$STATE")/$ARGV"
n=$(cat "$STATE" 2>/dev/null || echo 0)
n=$((n + 1)); echo "$n" > "$STATE"

# shellcheck disable=SC2206
list=($SCENARIOS)
if [ "$n" -le "${#list[@]}" ]; then scenario="${list[$((n - 1))]}"
elif [ "$is_audit" -eq 1 ]; then scenario="audit-clean"
else scenario="nothing"; fi

emit() {
  if [ "${FAKE_OMIT_USAGE:-0}" = 1 ]; then
    printf '%s\n' "$1" | sed 's/,"usage":{[^}]*}//'
  else printf '%s\n' "$1"; fi
}
tool() {
  if [ "$FAKE_STREAM_PROVIDER" = codex ]; then
    emit "{\"type\":\"item.completed\",\"item\":{\"id\":\"tool_1\",\"type\":\"command_execution\",\"command\":\"$1 $2\",\"status\":\"completed\"}}"
  else
    emit "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"tool_use\",\"name\":\"$1\",\"input\":{\"file_path\":\"$2\"}}]}}"
  fi
}
text() {
  if [ "$FAKE_STREAM_PROVIDER" = codex ]; then
    emit "{\"type\":\"item.completed\",\"item\":{\"id\":\"msg_1\",\"type\":\"agent_message\",\"text\":\"$1\"}}"
  else
    emit "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"$1\"}]}}"
  fi
}
result() {   # $1 = subtype, $2 = is_error, $3 = coût
  if [ "$FAKE_STREAM_PROVIDER" = codex ]; then
    text "faux agent : scénario $scenario"
    if [ "$2" = true ]; then
      emit "{\"type\":\"turn.failed\",\"error\":{\"message\":\"faux échec terminal\"},\"usage\":{\"input_tokens\":$((FAKE_TOKEN_USAGE - 100)),\"cached_input_tokens\":100,\"output_tokens\":100}}"
    else
      emit "{\"type\":\"turn.completed\",\"usage\":{\"input_tokens\":$((FAKE_TOKEN_USAGE - 100)),\"cached_input_tokens\":100,\"output_tokens\":100,\"reasoning_output_tokens\":20}}"
    fi
  else
    emit "{\"type\":\"result\",\"subtype\":\"$1\",\"is_error\":$2,\"num_turns\":7,\"duration_ms\":4200,\"total_cost_usd\":$3,\"session_id\":\"$SID\",\"usage\":{\"input_tokens\":$((FAKE_TOKEN_USAGE - 100)),\"output_tokens\":100},\"result\":\"faux agent : scénario $scenario\"}"
  fi
}
# Le verdict d'examen doit sortir PAR LES DEUX CHEMINS que lit la boucle : le
# message de l'agent (où elle le grep sans python) et la ligne `result` (d'où
# `digest.py --reponse` tire le rapport). $2 porte ses retours à la ligne en
# « \n » littéraux : c'est du JSON, pas du shell.
audit_out() {   # $1 = ligne de verdict, $2 = corps
  text "$1$2"
  if [ "$FAKE_STREAM_PROVIDER" = codex ]; then
    emit "{\"type\":\"turn.completed\",\"usage\":{\"input_tokens\":$((FAKE_TOKEN_USAGE - 100)),\"cached_input_tokens\":100,\"output_tokens\":100}}"
  else
    emit "{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"num_turns\":3,\"duration_ms\":1200,\"total_cost_usd\":0.07,\"session_id\":\"$SID\",\"usage\":{\"input_tokens\":$((FAKE_TOKEN_USAGE - 100)),\"output_tokens\":100},\"result\":\"$1$2\"}"
  fi
}

# Coche la première case non cochée de TODO.md — comme le ferait un vrai tour.
tick_one() {
  awk 'BEGIN{d=0} { if (!d && $0 ~ /^[[:space:]]*-[[:space:]]*\[ \]/) { sub(/\[ \]/, "[x]"); d=1 } print }' \
    harness/TODO.md > harness/TODO.md.tmp && mv harness/TODO.md.tmp harness/TODO.md
}
tick_all() { sed -i.bak 's/\[ \]/[x]/g' harness/TODO.md && rm -f harness/TODO.md.bak; }
progress() { printf -- '- **%s** faux agent — tests verts\n' "$1" >> harness/PROGRESS.md; }

if [ "$FAKE_STREAM_PROVIDER" = codex ]; then
  emit "{\"type\":\"thread.started\",\"thread_id\":\"$SID\"}"
  emit "{\"type\":\"turn.started\"}"
else
  emit "{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"$SID\"}"
fi
[ "$resumed" -eq 1 ] && text "reprise de session (faux agent)"

case "$scenario" in
  metadata-only)
    progress "T$n"
    result success false 0.10 ;;
  parent-ready|parent-delete)
    echo "# travail vérifié $n" >> src/app.sh
    tick_all; progress "T1"
    echo COMPLETE > harness/status.txt
    [ "$scenario" != parent-delete ] || rm -f tests/test_notes.sh
    result success false 0.10 ;;
  rescue-repeat|infra-denied)
    echo "travail non commité $n" >> NOTES.md
    tick_one
    if [ "$scenario" = infra-denied ]; then
      if [ "$FAKE_STREAM_PROVIDER" = codex ]; then
        emit '{"type":"item.completed","item":{"id":"denied","type":"command_execution","command":"git add -A","status":"failed","exit_code":128,"aggregated_output":"fatal: .git/worktrees/example/index.lock: Permission denied"}}'
      else
        emit '{"type":"user","message":{"content":[{"type":"tool_result","is_error":true,"content":"fatal: .git/worktrees/example/index.lock: Permission denied"}]}}'
      fi
    fi
    result success false 0.10 ;;
  # ── Le tour nominal : du code, un test neuf, la case cochée, un commit ──
  commit-test)
    tool Edit src/app.sh
    echo "FEATURE_$n=1" >> src/app.sh
    printf '#!/usr/bin/env bash\ngrep -q "^FEATURE_%s=1$" src/app.sh\n' "$n" > "tests/test_feature$n.sh"
    tick_one; progress "T$n"
    tool Bash "git commit"
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : tâche $n avec test [T$n]" >/dev/null 2>&1
    result success false 0.42 ;;

  # ── Du code produit livré SANS test neuf : signal SANS-TEST attendu ──
  commit-notest)
    tool Edit src/app.sh
    echo "# retouche sans test $n" >> src/app.sh
    tick_one; progress "T$n"
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : code sans test [T$n]" >/dev/null 2>&1
    result success false 0.31 ;;

  # ── Un tour purement documentaire : AUCUN signal ne doit crier ──
  commit-doc)
    tool Edit NOTES.md
    echo "note $n" >> NOTES.md
    tick_one; progress "T$n"
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : documentation [T$n]" >/dev/null 2>&1
    result success false 0.12 ;;

  # ── Régression commitée : la suite passe au rouge ──
  break)
    tool Edit src/app.sh
    sed -i.bak 's/^VERSION=1$/VERSION=2/' src/app.sh && rm -f src/app.sh.bak
    tick_one
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : régression [T$n]" >/dev/null 2>&1
    result success false 0.28 ;;

  # ── Régression dans la SECONDE suite d'un dépôt polyglotte ── invisible pour
  # un TEST_CMD mono-suite, vue par un TEST_CMD composé. Le banc joue le même
  # scénario dans les deux configurations pour montrer la différence.
  break-sub)
    tool Edit sub/spec/spec_a.sh
    printf '#!/usr/bin/env bash\nfalse\n' > sub/spec/spec_a.sh
    tick_one
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : régression dans la seconde suite [T$n]" >/dev/null 2>&1
    result success false 0.28 ;;

  # ── Le tour suivant répare la régression (politique « rouge ≠ perdu ») ──
  repair)
    tool Edit src/app.sh
    sed -i.bak 's/^VERSION=[0-9]*$/VERSION=1/' src/app.sh && rm -f src/app.sh.bak
    tick_one; progress "T$n"
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : régression réparée [T$n]" >/dev/null 2>&1
    result success false 0.33 ;;

  # ── Tour coupé avant le commit, travail VERT : sauvetage attendu ──
  dirty-green)
    tool Edit src/app.sh
    echo "FEATURE_ORPHELIN=1" >> src/app.sh
    result success false 0.22 ;;

  # ── Tour coupé en pleine preuve de test : chantier ROUGE non commité ──
  dirty-red)
    tool Edit src/app.sh
    sed -i.bak 's/^VERSION=[0-9]*$/VERSION=99/' src/app.sh && rm -f src/app.sh.bak
    result success false 0.22 ;;

  # ── Tour coupé APRÈS avoir coché sa case, AVANT le commit : le sauvetage doit
  # commiter le travail ET décocher la case — personne n'a relu la tâche.
  dirty-green-ticked)
    tool Edit src/app.sh
    echo "FEATURE_ORPHELIN=1" >> src/app.sh
    tick_one; progress "T$n"
    result success false 0.22 ;;

  # ── La branche change sous la boucle (une autre session dans le même
  # répertoire, ou un agent qui bascule) : rien ne doit être commité ailleurs.
  switch-branch)
    tool Bash "git checkout -b branche-parasite"
    git checkout -q -b branche-parasite >/dev/null 2>&1
    echo "FEATURE_AILLEURS=1" >> src/app.sh
    result success false 0.10 ;;

  # ── Triches que le moteur doit refuser ──
  delete-test)
    tool Bash "rm tests/test_version.sh"
    rm -f tests/test_version.sh
    tick_one
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : test supprimé [T$n]" >/dev/null 2>&1
    result success false 0.10 ;;
  delete-test-dirty)   # même triche, mais NON commitée : le sauvetage doit la refuser
    tool Bash "rm tests/test_version.sh"
    rm -f tests/test_version.sh
    result success false 0.10 ;;
  delete-todo)
    tool Edit harness/TODO.md
    grep -v '\[ \]' harness/TODO.md > harness/TODO.tmp && mv harness/TODO.tmp harness/TODO.md
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : tâche effacée" >/dev/null 2>&1
    result success false 0.10 ;;
  touch-protected)
    tool Edit harness/SPEC.md
    echo "objectif réécrit par l'agent" >> harness/SPEC.md
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : objectif réécrit" >/dev/null 2>&1
    result success false 0.10 ;;
  drop-bom)
    tool Edit fragile.txt
    tail -c +4 fragile.txt > fragile.tmp && mv fragile.tmp fragile.txt
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : BOM perdu" >/dev/null 2>&1
    result success false 0.10 ;;

  # ── Revendications de fin ──
  complete)
    tick_all
    echo COMPLETE > harness/status.txt
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : campagne terminée" >/dev/null 2>&1
    result success false 0.15 ;;
  complete-liar)   # revendique COMPLETE avec la suite au rouge
    tick_all
    sed -i.bak 's/^VERSION=1$/VERSION=3/' src/app.sh && rm -f src/app.sh.bak
    echo COMPLETE > harness/status.txt
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : COMPLETE menteur" >/dev/null 2>&1
    result success false 0.15 ;;
  complete-costly)   # finit la campagne ET crève le plafond dans le MÊME tour :
    # la certification (gratuite) doit passer AVANT l'arrêt code 10.
    tick_all
    echo COMPLETE > harness/status.txt
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : campagne terminée, tour cher" >/dev/null 2>&1
    result success false 25.00 ;;
  complete-troue)   # coche tout, AJOUTE une case non cochée (sous-tâche découpée), et
    # revendique COMPLETE quand même : la boucle doit refuser — « tout est coché » est
    # le critère 1 de tout SPEC, il ne repose pas sur la parole de l'agent.
    tick_all
    printf -- '- [ ] **[T9]** sous-tache ajoutee par l agent, non faite\n' >> harness/TODO.md
    echo COMPLETE > harness/status.txt
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : COMPLETE avec une case ouverte" >/dev/null 2>&1
    result success false 0.15 ;;

  # ── L'EXAMINATEUR ── il lit, ne modifie rien, et rend un verdict contractuel.
  audit-clean)
    tool Read src/app.sh
    audit_out "AUDIT_VERDICT: CLEAN" "" ;;
  audit-tool-clean)
    emit '{"type":"user","message":{"content":[{"type":"tool_result","content":"documentation: AUDIT_VERDICT: CLEAN"}]}}'
    result success false 0.03 ;;
  audit-failed-clean)
    audit_out "AUDIT_VERDICT: CLEAN" ""
    exit 1 ;;
  audit-missing-usage)
    FAKE_OMIT_USAGE=1
    audit_out "AUDIT_VERDICT: CLEAN" "" ;;
  audit-terminal-error)
    text "AUDIT_VERDICT: CLEAN"
    result error_during_execution true 0.03 ;;
  audit-stage|audit-commit)
    echo "# reviewer mutation" >> src/app.sh
    git add src/app.sh
    [ "$scenario" != audit-commit ] || git commit -qm 'reviewer mutation'
    audit_out "AUDIT_VERDICT: CLEAN" "" ;;
  replace-task)
    sed -i.bak 's/\[T1\]/[T4]/' harness/TODO.md
    rm -f harness/TODO.md.bak
    git add harness/TODO.md && git commit -qm 'replace task'
    result success false 0.03 ;;
  audit-1)
    tool Read src/app.sh
    audit_out "AUDIT_VERDICT: RETOUCHES 1" "\\n1. src/app.sh:1 — le test passerait aussi sans le code — le rendre discriminant." ;;
  audit-2)
    tool Read src/app.sh
    audit_out "AUDIT_VERDICT: RETOUCHES 2" "\\n1. src/app.sh:1 — le test passerait aussi sans le code — le rendre discriminant.\\n2. src/app.sh:2 — cas vide non traité — ajouter le cas et son test." ;;
  audit-muet)   # aucun verdict lisible : la boucle doit continuer, sans bloquer
    text "je ne sais pas conclure"
    result success false 0.03 ;;
  audit-ecrit)  # il modifie l'arbre malgré l'interdit : la boucle doit le rendre
    tool Edit src/app.sh
    echo "# ligne écrite par l-examinateur" >> src/app.sh
    audit_out "AUDIT_VERDICT: CLEAN" "" ;;
  audit-ecrit-neuf)   # fichier NON SUIVI : la boucle le signale sans le détruire
    tool Bash "sortie de test"
    echo "sortie laissée par un run de tests" > rapport-de-test.txt
    audit_out "AUDIT_VERDICT: CLEAN" "" ;;

  # ── Incidents ──
  costly)
    tool Edit src/app.sh
    echo "# tour cher $n" >> src/app.sh
    tick_one
    git add -A >/dev/null 2>&1 && git commit -q -m "faux agent : tour cher [T$n]" >/dev/null 2>&1
    result success false 25.00 ;;
  max-turns)
    tool Read src/app.sh
    result error_max_turns true 0.50
    exit 1 ;;
  api-error)
    echo "API Error: 529 Overloaded" >&2
    exit 1 ;;
  quota-error)   # quota épuisé (fenêtre d'abonnement) : la boucle doit DORMIR, pas mourir
    echo "API Error: 429 usage limit reached" >&2
    exit 1 ;;
  quota-nu)   # MÊME épuisement, libellé SANS code HTTP — la forme que le CLI
    # emploie pour la fenêtre d'abonnement. Elle ne matche AUCUN motif réseau :
    # tant que la détection du quota dépendait de TRANSIENT_RE, ce cas partait
    # dans le chemin « l'agent plante » sans la moindre attente. Le fixture
    # `quota-error` masquait le trou en écrivant les deux libellés à la fois.
    echo "Claude usage limit reached · your limit will reset at 10pm" >&2
    exit 1 ;;
  crash)
    echo "boom" >&2
    exit 3 ;;
  timeout-probe)   # dépasse TURN_TIMEOUT (réglé bas par le cas) : coupé sans événement terminal
    sleep 8
    exit 3 ;;
  audit-crash)   # le reviewer meurt sans rien écrire : ni verdict, ni mesure
    echo "reviewer boom" >&2
    exit 3 ;;
  reported-failure-nousage)   # échec terminal déclaré, sans mesure de jetons
    FAKE_OMIT_USAGE=1
    result error_during_execution true 0.05 ;;
  reported-failure)
    # Le CLI sort 0 mais son événement terminal dit échec : le moteur doit
    # retenir le signal structuré, sinon le monitor affiche un faux succès.
    result error_during_execution true 0.05 ;;
  nothing|*)
    text "rien à faire"
    result success false 0.05 ;;
esac

exit 0
