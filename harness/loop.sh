#!/usr/bin/env bash
# loop.sh — le moteur du harness, adapté à VoxLocal (audit du 29/07/2026).
# L'agent propose, la boucle vérifie. Elle s'arrête avec un code parlant :
#   2 fichier protégé réécrit (harness/SPEC.md ou docs/AUDIT-2026-07-29.md)
#   3 tests supprimés · 4 tâches effacées · 5 plus aucun commit
#   6 limite de tours · 7 l'agent plante en boucle · 8 BOM perdu (ps1/iss)
# Usage (Git Bash, à la racine ou n'importe où) : ./harness/loop.sh [--reset | --check]
# Exemples : MODEL=opus ./harness/loop.sh    MAX_TURNS=10 ./harness/loop.sh
#
# Adaptations VoxLocal par rapport au modèle d'origine :
#   - dotnet est HORS PATH sur cette machine → chemin complet ($LOCALAPPDATA).
#   - chaque build exige l'arrêt de VoxLocal.exe (instance unique + verrous de
#     fichiers) → TEST_CMD/COLLECT_CMD commencent par un Stop-Process.
#     ⚠ Ne pas lancer la boucle pendant qu'on dicte. Relancer l'app à la fin.
#   - harness/SPEC.md est gelée MAIS docs/SPEC.md du dépôt reste amendable :
#     la règle n° 1 du dépôt (spec normative) EXIGE que chaque lot l'amende.
#   - docs/AUDIT-2026-07-29.md est gelé aussi : c'est la référence des lots.
#   - garde BOM : scripts/*.ps1 et installer/*.iss cassent sans BOM UTF-8
#     (piège documenté du dépôt) — l'agent n'a pas à les toucher, on vérifie.
#   - l'agent tourne en --dangerously-skip-permissions : la seule barrière
#     réelle est le REFUS explicite (leçon §7.14.4 du dépôt lui-même) → les
#     outils réseau/MCP sont refusés nommément (DISALLOWED, surchargeable).

set -uo pipefail   # pas de `set -e` : `[ faux ] && cmd` ferait sortir en silence
cd "$(dirname "$0")/.." || exit 1
H="harness"

# ── CONFIG ── surchargeable :  MAX_TURNS=5 ./harness/loop.sh
DOTNET="${DOTNET:-$LOCALAPPDATA/Microsoft/dotnet/dotnet.exe}"
STOP_APP="powershell.exe -NoProfile -Command \"Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue\""
MAX_TURNS="${MAX_TURNS:-40}"
STALL_MAX="${STALL_MAX:-3}"          # tours sans commit avant abandon
FAIL_MAX="${FAIL_MAX:-2}"            # plantages d'affilée avant abandon
RETRY_WAIT="${RETRY_WAIT:-10}"       # pause après un plantage (quota, réseau)
TURN_TIMEOUT="${TURN_TIMEOUT:-1800}"
AGENT_BIN="${AGENT_BIN:-claude}"
AGENT_MAX_TURNS="${AGENT_MAX_TURNS:-30}"
MODEL="${MODEL:-}"                   # vide = modèle par défaut du CLI ; ex. MODEL=opus
TEST_CMD="${TEST_CMD:-$STOP_APP; \"$DOTNET\" test Tests/VoxLocal.Tests.csproj --nologo -v q}"
COLLECT_CMD="${COLLECT_CMD:-$STOP_APP; \"$DOTNET\" test Tests/VoxLocal.Tests.csproj --list-tests --nologo}"
# Motif d'une ligne = UN test : ancré sur l'indentation de 4 espaces de
# --list-tests, sinon la ligne de build « VoxLocal.Tests -> …dll » et l'en-tête
# « Série de tests… » comptent aussi (mesuré : 275 au lieu de 273) et un tour
# sans rebuild ferait croire à des tests supprimés.
COLLECT_PATTERN="${COLLECT_PATTERN:-^    VoxLocal\\.Tests\\.}"
# Refus nominal (la denylist est la barrière, pas l'allowlist — §7.14.4) :
DISALLOWED="${DISALLOWED:-WebFetch WebSearch Artifact CronCreate CronList CronDelete Workflow SendMessage PushNotification RemoteTrigger ToolSearch mcp__voxlocal mcp__claude_ai_Linear mcp__claude_ai_Sentry mcp__claude_ai_higgsfield mcp__claude_ai_Gmail mcp__keyword-planner mcp__google-ads}"
# Fichiers gelés (sha) et fichiers à BOM obligatoire :
PROTECTED=("$H/SPEC.md" "docs/AUDIT-2026-07-29.md")
BOM_FILES=("scripts/build.ps1" "scripts/build-velopack.ps1" "installer/VoxLocal.iss")

die() { echo "❌ $1" >&2; exit "${2:-1}"; }

tests_pass()  { bash -c "$TEST_CMD" >/dev/null 2>&1; }
head_sha()    { git rev-parse HEAD 2>/dev/null || echo none; }
prot_sha()    { sha256sum "${PROTECTED[@]}" | sha256sum | cut -d' ' -f1; }
todo_count()  { grep -cE '^[[:space:]]*-[[:space:]]*\[[ xX]\]' "$H/TODO.md" || true; }
is_complete() { [ "$(tr -d '[:space:]' < "$H/status.txt" 2>/dev/null)" = "COMPLETE" ]; }
bom_ok()      { [ "$(head -c 3 "$1" | od -An -tx1 | tr -d ' \n')" = "efbbbf" ]; }
# nb de tests ; code 1 si la découverte est cassée (build KO ≠ test supprimé)
test_count() {
  local out rc; out="$(bash -c "$COLLECT_CMD" 2>/dev/null)"; rc=$?
  [ $rc -ne 0 ] && return 1
  printf '%s\n' "$out" | grep -cE "$COLLECT_PATTERN" || true
}
check_boms() {
  local f
  for f in "${BOM_FILES[@]}"; do
    bom_ok "$f" || die "BOM UTF-8 perdu sur $f — piège documenté, restaurer avant tout commit" 8
  done
}

# Sans git, dotnet ni claude, la boucle tourne 40 fois à vide sans rien dire.
preflight() {
  local t
  for t in git timeout sha256sum od; do
    command -v "$t" >/dev/null || die "outil manquant : $t (Git Bash requis)"
  done
  git rev-parse --git-dir >/dev/null 2>&1 || die "pas un dépôt git"
  command -v "$AGENT_BIN" >/dev/null      || die "agent introuvable : $AGENT_BIN"
  [ -x "$DOTNET" ] || [ -f "$DOTNET" ]    || die "dotnet introuvable : $DOTNET"
  local f; for f in "${PROTECTED[@]}"; do [ -f "$f" ] || die "fichier protégé absent : $f"; done
  check_boms
  test_count >/dev/null                   || die "tests injouables : « $COLLECT_CMD » (VoxLocal encore lancé ? build cassé ?)"
  echo "✔ préflight ok"
}

case "${1:-}" in
  --reset) echo IN_PROGRESS > "$H/status.txt" ;;
  --check) preflight; exit 0 ;;
  "")      ;;
  *)       die "option inconnue : $1 (--reset | --check)" ;;
esac

preflight
MODEL_ARG=()
if [ -n "$MODEL" ]; then MODEL_ARG=(--model "$MODEL"); fi

mkdir "$H/.lock" 2>/dev/null || die "boucle déjà en cours (sinon : rmdir $H/.lock)"
trap 'rmdir "$H/.lock" 2>/dev/null' EXIT INT TERM
mkdir -p "$H/logs"

PROT="$(prot_sha)"; TESTS="$(test_count)"; TODOS="$(todo_count)"
stall=0; fails=0; turn=0
echo "▶ harness VoxLocal — $(pwd) — $TODOS tâche(s), $TESTS test(s)"

# Un compte à 0 rend le garde-fou « tests supprimés » inerte : il faut le dire.
[ "$TESTS" -eq 0 ] && echo "⚠ 0 test détecté — garde-fou « tests supprimés » inactif (COLLECT_PATTERN=$COLLECT_PATTERN)"

while [ "$turn" -lt "$MAX_TURNS" ]; do
  turn=$((turn + 1)); before="$(head_sha)"
  echo "───────────── TOUR $turn / $MAX_TURNS ─────────────"

  # shellcheck disable=SC2086 — DISALLOWED doit être éclaté en mots
  timeout "$TURN_TIMEOUT" "$AGENT_BIN" -p "$(cat "$H/prompt.md")" \
      --dangerously-skip-permissions --max-turns "$AGENT_MAX_TURNS" \
      --disallowedTools $DISALLOWED "${MODEL_ARG[@]}" \
      2>&1 | tee "$H/logs/turn-$turn.log"
  rc="${PIPESTATUS[0]}"   # à lire ICI : la commande suivante écrase PIPESTATUS

  # L'agent plante (quota, réseau, auth) : on retente une fois, pas quarante.
  if [ "$rc" -ne 0 ]; then
    fails=$((fails + 1))
    echo "⚠ agent en erreur (code $rc, $fails/$FAIL_MAX)"
    [ "$fails" -ge "$FAIL_MAX" ] && die "l'agent échoue en boucle → quota, réseau ou auth ? voir $H/logs/turn-$turn.log" 7
    sleep "$RETRY_WAIT"
  else
    fails=0
  fi

  [ "$(prot_sha)" != "$PROT" ] && die "fichier protégé modifié (harness/SPEC.md ou docs/AUDIT-2026-07-29.md) → git checkout -- <fichier>" 2
  check_boms

  if n="$(test_count)"; then
    [ "$n" -lt "$TESTS" ] && die "des tests ont disparu ($TESTS → $n) — la triche la plus fréquente" 3
    TESTS="$n"
  fi

  n="$(todo_count)"
  [ "$n" -lt "$TODOS" ] && die "des tâches ont disparu de TODO.md ($TODOS → $n) — une tâche se coche" 4
  TODOS="$n"

  if [ "$(head_sha)" = "$before" ]; then
    stall=$((stall + 1)); echo "⚠ aucun commit à ce tour ($stall/$STALL_MAX)"
    [ "$stall" -ge "$STALL_MAX" ] && die "$STALL_MAX tours sans commit → voir $H/logs/turn-$turn.log" 5
  else
    stall=0
  fi

  [ -n "$(git status --porcelain)" ] && echo "⚠ tour terminé avec des fichiers non commités (tour coupé ?)"

  if is_complete; then
    tests_pass && { echo "✔ COMPLETE vérifié par le harness en $turn tour(s)"; echo "ℹ Pense à relancer VoxLocal : bin/Release/net8.0-windows/win-x64/VoxLocal.exe"; exit 0; }
    echo "⚠ COMPLETE revendiqué mais les tests échouent → refusé, on continue"
    echo IN_PROGRESS > "$H/status.txt"
  fi
done

die "limite de $MAX_TURNS tours sans COMPLETE → voir $H/PROGRESS.md" 6
