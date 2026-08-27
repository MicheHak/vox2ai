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

SID="11111111-2222-3333-4444-555555555555"
STATE="${FAKE_STATE:-harness/logs/.fake-turn}"
SCENARIOS="${FAKE_SCENARIOS:-nothing}"

resumed=0
for a in "$@"; do [ "$a" = "--resume" ] && resumed=1; done

mkdir -p "$(dirname "$STATE")" 2>/dev/null
# La ligne de commande REÇUE, un argument par ligne : c'est la seule façon de
# vérifier ce que la boucle passe vraiment au CLI (un drapeau qui avale l'option
# suivante ne se voit nulle part ailleurs). Le prompt est remplacé par un jeton :
# il fait des milliers de caractères et n'apporte rien ici.
: > "$(dirname "$STATE")/.fake-argv"
for a in "$@"; do
  case "$a" in
    *"Tu travailles"*|*"Tu as été coupé"*|*"Consigne"*) printf '<PROMPT>\n' ;;
    *) printf '%s\n' "$a" ;;
  esac
done >> "$(dirname "$STATE")/.fake-argv"
n=$(cat "$STATE" 2>/dev/null || echo 0)
n=$((n + 1)); echo "$n" > "$STATE"

# shellcheck disable=SC2206
list=($SCENARIOS)
if [ "$n" -le "${#list[@]}" ]; then scenario="${list[$((n - 1))]}"; else scenario="nothing"; fi

emit() { printf '%s\n' "$1"; }
tool() { emit "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"tool_use\",\"name\":\"$1\",\"input\":{\"file_path\":\"$2\"}}]}}"; }
text() { emit "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"$1\"}]}}"; }
result() {   # $1 = subtype, $2 = is_error, $3 = coût
  emit "{\"type\":\"result\",\"subtype\":\"$1\",\"is_error\":$2,\"num_turns\":7,\"duration_ms\":4200,\"total_cost_usd\":$3,\"session_id\":\"$SID\",\"result\":\"faux agent : scénario $scenario\"}"
}

# Coche la première case non cochée de TODO.md — comme le ferait un vrai tour.
tick_one() {
  awk 'BEGIN{d=0} { if (!d && $0 ~ /^[[:space:]]*-[[:space:]]*\[ \]/) { sub(/\[ \]/, "[x]"); d=1 } print }' \
    harness/TODO.md > harness/TODO.md.tmp && mv harness/TODO.md.tmp harness/TODO.md
}
tick_all() { sed -i.bak 's/\[ \]/[x]/g' harness/TODO.md && rm -f harness/TODO.md.bak; }
progress() { printf -- '- **%s** faux agent — tests verts\n' "$1" >> harness/PROGRESS.md; }

emit "{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"$SID\"}"
[ "$resumed" -eq 1 ] && text "reprise de session (faux agent)"

case "$scenario" in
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
  nothing|*)
    text "rien à faire"
    result success false 0.05 ;;
esac

exit 0
