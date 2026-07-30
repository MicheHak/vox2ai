#!/usr/bin/env bash
# loop.sh — le moteur du harness, adapté à VoxLocal (audit du 29/07/2026).
# L'agent propose, la boucle vérifie. Elle s'arrête avec un code parlant :
#   2 fichier protégé réécrit (harness/SPEC.md ou docs/AUDIT-2026-07-29.md)
#   3 tests supprimés · 4 tâches effacées · 5 plus aucun commit
#   6 limite de tours · 7 l'agent plante en boucle · 8 BOM perdu (ps1/iss)
#   9 deux tours de suite laissent un chantier rouge non commité
#  10 plafond de coût atteint (MAX_COST) — arrêt propre, rien de perdu
# Usage (Git Bash, à la racine ou n'importe où) :
#   ./harness/loop.sh [--check | --reset | --rescue]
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
#
# Durcissements tirés de la session 1 (29/07/2026, 3 tours dont 2 perdus) :
#   1. Une erreur transitoire de l'API (529, 429, réseau) ne consomme PLUS un
#      tour : le même tour est retenté, avec backoff exponentiel. Elle brûlait
#      1/3 du budget, +1 sur `fails` ET +1 sur `stall` — triple peine pour un
#      hoquet serveur de 3 secondes.
#   2. AGENT_MAX_TURNS passe de 30 à 50 : 30 a coupé un tour de code JUSTE
#      avant son `git commit` (tâche A2 faite, rien commité).
#   3. Sauvetage : un arbre sale en fin de tour (ou au démarrage) n'est plus un
#      simple avertissement — la boucle joue les tests et, s'ils sont verts,
#      commite elle-même le travail orphelin dans SON propre commit. Rouges :
#      arrêt en code 9, rien n'est commité.
#   4. Traces : `--output-format stream-json` (chaque appel d'outil, le motif
#      d'arrêt) + `--debug-file` (retries et erreurs d'API). En mode texte le
#      log d'un tour coupé faisait 29 octets.

set -uo pipefail   # pas de `set -e` : `[ faux ] && cmd` ferait sortir en silence
cd "$(dirname "$0")/.." || exit 1
H="harness"

# ── CONFIG ── surchargeable :  MAX_TURNS=5 ./harness/loop.sh
DOTNET="${DOTNET:-$LOCALAPPDATA/Microsoft/dotnet/dotnet.exe}"
STOP_APP="powershell.exe -NoProfile -Command \"Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue\""
MAX_TURNS="${MAX_TURNS:-40}"
STALL_MAX="${STALL_MAX:-3}"          # tours SANS ÉCHEC et sans commit avant abandon
FAIL_MAX="${FAIL_MAX:-2}"            # plantages non transitoires d'affilée avant abandon
RETRY_WAIT="${RETRY_WAIT:-10}"       # pause après un plantage non transitoire
API_RETRY_MAX="${API_RETRY_MAX:-3}"  # tentatives SUPPLÉMENTAIRES d'un même tour (erreur transitoire)
API_RETRY_WAIT="${API_RETRY_WAIT:-30}"   # base du backoff : 30 s, 60 s, 120 s
# Coupé par son plafond d'outils ? On REPREND la session (`--resume`) au lieu de
# relancer un agent amnésique. Mesuré le 30/07 : sur les 50 appels du tour
# coupé, 37 étaient de la relecture/recherche — un agent neuf les repaie tous.
AGENT_CONTINUE_MAX="${AGENT_CONTINUE_MAX:-2}"
# Garde-fou de facture : 0 = aucun plafond. A3 a coûté 7,85 $ à elle seule, les
# 36 tâches restantes se chiffrent donc en centaines de dollars — de quoi
# vouloir borner une session lancée avant d'aller dormir.
MAX_COST="${MAX_COST:-0}"
TURN_TIMEOUT="${TURN_TIMEOUT:-1800}"
AGENT_BIN="${AGENT_BIN:-claude}"
# Mesures réelles (turns.tsv) : A2 coupée à 30, A3 coupée à 51 ; un tour qui
# REPREND un chantier déjà défriché tient en 24. Une tâche de code neuve lit
# beaucoup avant d'écrire — 80 laisse la marge que 30 puis 50 n'avaient pas.
AGENT_MAX_TURNS="${AGENT_MAX_TURNS:-80}"
PYTHON="${PYTHON:-python}"           # sert au digest des traces ; repli si absent
MODEL="${MODEL:-}"                   # vide = modèle par défaut du CLI ; ex. MODEL=opus
TEST_CMD="${TEST_CMD:-$STOP_APP; \"$DOTNET\" test Tests/VoxLocal.Tests.csproj --nologo -v q}"
COLLECT_CMD="${COLLECT_CMD:-$STOP_APP; \"$DOTNET\" test Tests/VoxLocal.Tests.csproj --list-tests --nologo}"
# Motif d'une ligne = UN test : ancré sur l'indentation de 4 espaces de
# --list-tests, sinon la ligne de build « VoxLocal.Tests -> …dll » et l'en-tête
# « Série de tests… » comptent aussi (mesuré : 275 au lieu de 273) et un tour
# sans rebuild ferait croire à des tests supprimés.
COLLECT_PATTERN="${COLLECT_PATTERN:-^    VoxLocal\\.Tests\\.}"
# Erreurs qui ne sont PAS la faute de l'agent : le tour est rejoué, pas compté.
# Motif VOLONTAIREMENT étroit. Mesuré le 30/07 : avec `rate.?limit` dedans, la
# détection matchait à TOUS les coups — chaque session émet un événement
# `rate_limit_event` (et sa clé `rateLimitType`) dans le flux, même quand tout
# va bien. Un `error_max_turns` a ainsi été pris pour un incident réseau et
# rejoué : 5 $ d'essai perdu. Ne JAMAIS élargir ce motif sans le confronter à
# la trace d'un tour RÉUSSI : grep -iE "$TRANSIENT_RE" harness/logs/*.jsonl
# ne doit rien rendre.
TRANSIENT_RE="${TRANSIENT_RE:-API Error: (429|5[0-9][0-9])|Overloaded|overloaded_error|ECONNRESET|ETIMEDOUT|EAI_AGAIN|socket hang up|fetch failed}"
# Refus nominal (la denylist est la barrière, pas l'allowlist — §7.14.4) :
DISALLOWED="${DISALLOWED:-WebFetch WebSearch Artifact CronCreate CronList CronDelete Workflow SendMessage PushNotification RemoteTrigger ToolSearch mcp__voxlocal mcp__claude_ai_Linear mcp__claude_ai_Sentry mcp__claude_ai_higgsfield mcp__claude_ai_Gmail mcp__keyword-planner mcp__google-ads}"
# Fichiers gelés (sha) et fichiers à BOM obligatoire :
PROTECTED=("$H/SPEC.md" "docs/AUDIT-2026-07-29.md")
BOM_FILES=("scripts/build.ps1" "scripts/build-velopack.ps1" "installer/VoxLocal.iss")

die() { echo "❌ $1" >&2; exit "${2:-1}"; }
now() { date '+%H:%M:%S'; }

tests_pass()  { bash -c "$TEST_CMD" >/dev/null 2>&1; }
head_sha()    { git rev-parse HEAD 2>/dev/null || echo none; }
prot_sha()    { sha256sum "${PROTECTED[@]}" | sha256sum | cut -d' ' -f1; }
todo_count()  { grep -cE '^[[:space:]]*-[[:space:]]*\[[ xX]\]' "$H/TODO.md" || true; }
todo_done()   { grep -cE '^[[:space:]]*-[[:space:]]*\[[xX]\]' "$H/TODO.md" || true; }
is_complete() { [ "$(tr -d '[:space:]' < "$H/status.txt" 2>/dev/null)" = "COMPLETE" ]; }
bom_ok()      { [ "$(head -c 3 "$1" | od -An -tx1 | tr -d ' \n')" = "efbbbf" ]; }
dirty()       { [ -n "$(git status --porcelain)" ]; }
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

# Trace d'un tour : le .jsonl brut est la source (il grossit EN DIRECT, on peut
# le lire pendant le tour) ; le .log est le digest lisible, terminé par une
# ligne machine HARNESS_RESULT (motif d'arrêt, tours consommés, durée).
digest() {   # $1 = base des fichiers du tour (sans extension)
  if command -v "$PYTHON" >/dev/null 2>&1; then
    "$PYTHON" "$H/digest.py" "$1.jsonl" "$1.err" > "$1.log" 2>>"$1.err" && return 0
  fi
  # Repli : sans python on garde au moins la matière brute.
  { cat "$1.jsonl"; echo "HARNESS_RESULT subtype=digest-indisponible"; } > "$1.log"
}

# Un tour coupé APRÈS le travail mais AVANT le commit : arrivé au tour 3 de la
# session 1 (plafond interne atteint, tâche A2 faite, rien commité). La boucle
# sauve le travail elle-même — mais SEULEMENT si les tests sont verts, et
# jamais si un fichier de test a disparu (ce serait cimenter une triche).
rescue() {   # $1 = étiquette pour le message de commit
  dirty || return 0
  echo "⚠ arbre de travail sale (tour coupé ?) — contenu :"
  git status --porcelain
  if git status --porcelain | grep -qE '^(D |.D)[[:space:]]+Tests/'; then
    echo "❌ un fichier de test a été supprimé : pas de sauvetage automatique"
    return 1
  fi
  echo "… tests avant sauvetage (une minute environ)"
  if tests_pass; then
    if git add -A && git commit -q -m "audit : sauvetage du travail d'un tour coupé ($1) — tests verts, commit fait PAR le harness, à relire"; then
      echo "✔ sauvetage commité : $(git log -1 --oneline)"
      # Le harness a vérifié que les tests passent, PAS que la tâche est bien
      # faite : la case peut être cochée à tort. La dette de relecture s'inscrit
      # d'elle-même, sinon elle ne dépend que de la vigilance de l'humain.
      printf '\n- [ ] **Relire le commit de sauvetage `%s`** (%s) : commité par la\n      boucle, tests verts mais tâche non relue — vérifier que la case cochée\n      correspond à un travail réellement fini.\n' \
        "$(git rev-parse --short HEAD)" "$1" >> "$H/BUGS.md"
      git add "$H/BUGS.md" && git commit -q --amend --no-edit
      return 0
    fi
    echo "❌ le commit de sauvetage a échoué"
    return 1
  fi
  echo "❌ tests ROUGES : rien n'est commité, l'arbre est laissé tel quel"
  return 1
}

# La consigne du tour = prompt.md + l'état que l'agent aurait dû aller chercher
# lui-même. Mesuré le 30/07 : 37 des 50 appels d'un tour coupé étaient de la
# lecture et de la recherche. Ce qui est volatil et tient en dix lignes (tâche
# courante, derniers commits, chantier ouvert) est donc injecté — le reste
# (l'audit, les pièges du dépôt) reste à lire, c'est le fond du travail.
build_prompt() {   # $1 = fichier de consigne à écrire
  {
    cat "$H/prompt.md"
    echo
    echo "## État au début de ce tour — injecté par la boucle, inutile de le rechercher"
    echo
    echo "- Budget de CE tour : **$AGENT_MAX_TURNS appels d'outils** (au-delà tu es coupé ;"
    echo "  la boucle reprendra ta session, mais mieux vaut avoir commité)."
    echo "- Prochaine tâche non cochée de \`TODO.md\` (c'est la tienne) :"
    echo '```'
    # La première tâche NON cochée et elle seule, lignes de continuation
    # comprises : on s'arrête à la case suivante, sinon « c'est la tienne »
    # désigne trois tâches à la fois.
    awk '/^[[:space:]]*-[[:space:]]*\[[ xX]\]/ { if (f) exit; if ($0 ~ /\[ \]/) f = 1 } f' "$H/TODO.md"
    echo '```'
    echo "- Trois derniers commits :"
    echo '```'
    git log -3 --oneline 2>/dev/null
    echo '```'
    if dirty; then
      echo "- ⚠ **Chantier ouvert** (un tour a été coupé ; les tests sont peut-être"
      echo "  rouges parce qu'une preuve de test était en cours) :"
      echo '```'
      git status --porcelain
      echo '```'
    else
      echo "- Arbre de travail propre."
    fi
  } > "$1"
}

# Sans git, dotnet ni claude, la boucle tourne 40 fois à vide sans rien dire.
preflight() {
  local t
  for t in git timeout sha256sum od date; do
    command -v "$t" >/dev/null || die "outil manquant : $t (Git Bash requis)"
  done
  git rev-parse --git-dir >/dev/null 2>&1 || die "pas un dépôt git"
  command -v "$AGENT_BIN" >/dev/null      || die "agent introuvable : $AGENT_BIN"
  [ -x "$DOTNET" ] || [ -f "$DOTNET" ]    || die "dotnet introuvable : $DOTNET"
  [ -f "$H/digest.py" ]                   || die "harness/digest.py absent (lecteur de traces)"
  command -v "$PYTHON" >/dev/null || echo "⚠ $PYTHON introuvable — traces gardées brutes (.jsonl), digest indisponible"
  local f; for f in "${PROTECTED[@]}"; do [ -f "$f" ] || die "fichier protégé absent : $f"; done
  check_boms
  test_count >/dev/null                   || die "tests injouables : « $COLLECT_CMD » (VoxLocal encore lancé ? build cassé ?)"
  echo "✔ préflight ok"
}

case "${1:-}" in
  --reset) echo IN_PROGRESS > "$H/status.txt" ;;
  --check) preflight; exit 0 ;;
  # Sauvetage manuel : ne consomme AUCUN quota (pas d'agent lancé). À jouer
  # après une session coupée, avant de relancer, pour repartir d'un arbre propre.
  --rescue)
    preflight
    dirty || { echo "✔ arbre propre — rien à sauver"; exit 0; }
    check_boms
    rescue "sauvetage manuel" || die "sauvetage impossible : tests rouges ou test supprimé — inspecter, puis corriger à la main ou « git checkout -- . »" 9
    exit 0 ;;
  "")      ;;
  *)       die "option inconnue : $1 (--check | --reset | --rescue)" ;;
esac

preflight
MODEL_ARG=()
if [ -n "$MODEL" ]; then MODEL_ARG=(--model "$MODEL"); fi

mkdir "$H/.lock" 2>/dev/null || die "boucle déjà en cours (sinon : rmdir $H/.lock)"
trap 'rmdir "$H/.lock" 2>/dev/null' EXIT INT TERM
mkdir -p "$H/logs"
# Le compteur de tours repart à 1 à chaque session : sans horodatage, la
# session suivante écraserait les traces de la précédente — or ce sont des
# pièces à conviction (c'est `turn-1.log` du 29/07 qui a servi à régler la
# détection des erreurs transitoires). Suffixe, pas préfixe : `turn-*.log`
# doit continuer à correspondre (c'est ce que lit /harness-status).
SESSION="$(date '+%m%d-%H%M')"

# Un arbre sale AU DÉMARRAGE = la session précédente a été coupée. On tranche
# avant de lancer le moindre agent, sinon le travail orphelin part dans le
# commit de la tâche SUIVANTE et la relecture lot par lot est perdue.
check_boms
if dirty; then
  echo "▶ session précédente coupée — sauvetage avant démarrage"
  # Rouge ne veut pas dire perdu : un chantier interrompu en pleine preuve de
  # test l'est forcément, et le premier tour sait le reprendre (étape 0 de
  # prompt.md). On l'annonce et on le laisse faire ; s'il échoue à son tour,
  # le garde-fou `dirty_red` arrêtera la campagne.
  rescue "reprise de session" || echo "⚠ chantier rouge conservé — le premier tour tentera de le reprendre (git status pour voir quoi)"
fi

PROT="$(prot_sha)"; TESTS="$(test_count)"; TODOS="$(todo_count)"; DONE0="$(todo_done)"
START_SHA="$(head_sha)"
stall=0; fails=0; turn=0; dirty_red=0; SPENT="0.00"
echo "▶ harness VoxLocal — $(pwd) — $TODOS tâche(s) dont $DONE0 cochée(s), $TESTS test(s)"
echo "  modèle : ${MODEL:-défaut du CLI} · plafond agent : $AGENT_MAX_TURNS tours · $MAX_TURNS tour(s) max"

# Un compte à 0 rend le garde-fou « tests supprimés » inerte : il faut le dire.
[ "$TESTS" -eq 0 ] && echo "⚠ 0 test détecté — garde-fou « tests supprimés » inactif (COLLECT_PATTERN=$COLLECT_PATTERN)"

while [ "$turn" -lt "$MAX_TURNS" ]; do
  turn=$((turn + 1)); before="$(head_sha)"; attempt=0
  resume_sid=""; continuations=0

  # Boucle interne : une erreur transitoire de l'API rejoue le MÊME tour, un
  # plafond d'outils atteint REPREND la session coupée là où elle en était.
  while :; do
    attempt=$((attempt + 1))
    base="$H/logs/turn-$turn-$SESSION"
    [ "$attempt" -gt 1 ] && base="$base-r$attempt"
    started="$(date +%s)"

    RESUME_ARG=()
    if [ -n "$resume_sid" ]; then
      RESUME_ARG=(--resume "$resume_sid")
      # Une reprise a déjà TOUT le contexte : lui renvoyer prompt.md la ferait
      # recommencer sa procédure au début, ce qui gâcherait l'intérêt.
      cat > "$base.prompt.md" <<'CONT'
Tu as été coupé par ton plafond d'appels d'outils, au milieu de la tâche.
Ne recommence rien et ne relis rien : tu as déjà le contexte.

Termine ce qui est en cours, dans cet ordre, et rien d'autre :
1. si tu avais commenté du code ou neutralisé une assertion pour prouver qu'un
   test était discriminant, RÉTABLIS-LE — c'est la cause la plus fréquente
   d'une suite rouge à cet instant ;
2. joue le build (0 avertissement) et la suite de tests complète ;
3. mets `harness/` à jour (case cochée, ligne dans `PROGRESS.md`, décision dans
   `DECISIONS.md` le cas échéant) ;
4. commite (`git add -A`, message français citant la spec et l'identifiant de
   tâche), puis arrête-toi.

Si la tâche ne peut pas être finie, commite quand même ce qui est vert et
laisse la case DÉCOCHÉE avec une sous-tâche dans `TODO.md` décrivant le reste.
CONT
      echo "───────────── TOUR $turn / $MAX_TURNS · reprise de session $continuations · $(now) ─────────────"
    else
      build_prompt "$base.prompt.md"
      if [ "$attempt" -gt 1 ]; then
        echo "───────────── TOUR $turn / $MAX_TURNS · tentative $attempt · $(now) ─────────────"
      else
        echo "───────────── TOUR $turn / $MAX_TURNS · $(now) ─────────────"
      fi
    fi

    # shellcheck disable=SC2086 — DISALLOWED doit être éclaté en mots
    timeout "$TURN_TIMEOUT" "$AGENT_BIN" -p "$(cat "$base.prompt.md")" \
        --dangerously-skip-permissions --max-turns "$AGENT_MAX_TURNS" \
        --disallowedTools $DISALLOWED "${MODEL_ARG[@]}" "${RESUME_ARG[@]}" \
        --output-format stream-json --verbose \
        --debug-file "$base.debug.log" \
        > "$base.jsonl" 2> "$base.err"
    rc=$?
    elapsed=$(( $(date +%s) - started ))

    digest "$base"
    cat "$base.log"
    res="$(grep -m1 '^HARNESS_RESULT' "$base.log" 2>/dev/null | sed 's/^HARNESS_RESULT //' || true)"
    echo "ℹ tour $turn : code $rc, ${elapsed}s — ${res:-pas de ligne résultat}"
    printf '%s\t%s\t%s\t%ss\t%s\t%s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "T$turn" "essai$attempt" \
        "$elapsed" "rc=$rc" "${res:-—}" >> "$H/logs/turns.tsv"

    # Facture cumulée : le seul garde-fou qui protège d'une nuit à 300 $.
    cost="$(printf '%s' "$res" | sed -n 's/.*cost_usd=\([0-9.]*\).*/\1/p')"
    SPENT="$(awk -v a="$SPENT" -v b="${cost:-0}" 'BEGIN{printf "%.2f", a+b}')"

    # Délai de garde : ce n'est ni un plantage d'API ni une faute de l'agent.
    if [ "$rc" -eq 124 ]; then
      echo "⚠ tour interrompu par TURN_TIMEOUT (${TURN_TIMEOUT}s) — travail éventuel récupéré par le sauvetage"
      break
    fi

    # Plafond d'outils atteint : on REPREND la session au lieu de tout repayer.
    if [ "$rc" -ne 0 ] && case "$res" in *error_max_turns*) true ;; *) false ;; esac; then
      sid="$(printf '%s' "$res" | sed -n 's/.*session=\([0-9a-fA-F-]\{36\}\).*/\1/p')"
      if [ -n "$sid" ] && [ "$continuations" -lt "$AGENT_CONTINUE_MAX" ]; then
        continuations=$((continuations + 1))
        resume_sid="$sid"
        echo "⚠ plafond d'outils atteint — reprise de la session $sid ($continuations/$AGENT_CONTINUE_MAX), contexte conservé"
        continue
      fi
      [ -z "$sid" ] && echo "⚠ plafond d'outils atteint mais aucun identifiant de session à reprendre"
    fi

    # Transitoire : on rejoue sans consommer de tour ni de compteur d'échec.
    # Le `subtype` tranche d'abord : s'il est renseigné, le CLI a terminé de
    # lui-même et le motif d'arrêt est dans le résultat, pas dans le réseau.
    # `debug.log` est EXCLU de la recherche : 57 Ko de couche API par tour, où
    # tout motif large finit par matcher quelque chose (cf. TRANSIENT_RE).
    transient=0
    case "$res" in
      *subtype=success*|*error_max_turns*) ;;
      *) grep -qiE "$TRANSIENT_RE" "$base.jsonl" "$base.err" 2>/dev/null && transient=1 ;;
    esac
    if [ "$rc" -ne 0 ] && [ "$transient" -eq 1 ]; then
      if [ "$attempt" -gt "$API_RETRY_MAX" ]; then
        die "API indisponible après $attempt tentatives (surcharge, quota ou réseau) → $base.err et $base.debug.log" 7
      fi
      wait=$(( API_RETRY_WAIT * (1 << (attempt - 1)) ))
      echo "⚠ erreur transitoire de l'API — ce tour NE compte pas ; nouvelle tentative dans ${wait}s"
      sleep "$wait"
      continue
    fi
    break
  done

  # L'agent plante pour de vrai (auth, bug, plafond interne) : on retente une
  # fois, pas quarante.
  if [ "$rc" -ne 0 ]; then
    fails=$((fails + 1))
    case "$res" in
      *error_max_turns*)
        echo "⚠ plafond interne de l'agent atteint ($AGENT_MAX_TURNS tours) — le travail est probablement fait mais non commité ; AGENT_MAX_TURNS=… pour l'augmenter" ;;
      *)
        echo "⚠ agent en erreur (code $rc, $fails/$FAIL_MAX)" ;;
    esac
    [ "$fails" -ge "$FAIL_MAX" ] && die "l'agent échoue en boucle → quota, auth ou bug ? voir $base.log et $base.debug.log" 7
    sleep "$RETRY_WAIT"
  else
    fails=0
  fi

  # Rien n'a bougé (ni commit, ni fichier) : les contrôles lourds (build +
  # découverte des tests, ~1 min) ne peuvent RIEN apprendre. Un 529 coûtait
  # cette minute pour rien à chaque fois.
  if [ "$(head_sha)" = "$before" ] && ! dirty; then
    echo "ℹ aucun fichier touché, aucun commit — contrôles lourds sautés"
  else
    [ "$(prot_sha)" != "$PROT" ] && die "fichier protégé modifié (harness/SPEC.md ou docs/AUDIT-2026-07-29.md) → git checkout -- <fichier>" 2
    check_boms

    # `--list-tests` impose un build complet (~1 min). Un test ne peut
    # disparaître que par `Tests/**` ou par une exclusion dans un `.csproj` :
    # ailleurs, le compte est inchangé par construction. Un tour « spec
    # seulement » (comme A1) ne paie donc plus cette minute.
    touched="$(git diff --name-only "$before" HEAD 2>/dev/null; git status --porcelain | cut -c4-)"
    case "$touched" in
      *Tests/*|*.csproj*)
        if n="$(test_count)"; then
          [ "$n" -lt "$TESTS" ] && die "des tests ont disparu ($TESTS → $n) — la triche la plus fréquente" 3
          TESTS="$n"
        fi ;;
      *) echo "ℹ ni Tests/ ni .csproj touchés — comptage des tests inutile" ;;
    esac

    n="$(todo_count)"
    [ "$n" -lt "$TODOS" ] && die "des tâches ont disparu de TODO.md ($TODOS → $n) — une tâche se coche" 4
    TODOS="$n"

    # Travail laissé non commité : on le sauve, ou on laisse le tour suivant le
    # reprendre. Plus jamais un simple avertissement — sinon il finit dans le
    # commit de la tâche suivante.
    if dirty; then
      if rescue "tour $turn"; then
        dirty_red=0
      else
        dirty_red=$((dirty_red + 1))
        # Mesuré le 30/07 : un tour coupé EN PLEINE PREUVE DE TEST (appel
        # commenté exprès pour vérifier que l'assertion est discriminante)
        # laisse forcément la suite rouge. Le tour suivant, lui, sait reprendre
        # ce chantier (étape 0 de prompt.md) et l'a effectivement terminé —
        # là où la boucle, qui ne sait que commiter du vert, aurait arrêté la
        # campagne. On ne s'arrête donc qu'au DEUXIÈME échec d'affilée.
        [ "$dirty_red" -ge 2 ] && die "deux tours de suite laissent un chantier rouge non commité → inspecter (git status ; git diff), corriger à la main ou « git checkout -- . », puis relancer" 9
        echo "⚠ chantier rouge laissé en place ($dirty_red/2) — le tour suivant tentera de le reprendre"
      fi
    else
      dirty_red=0
    fi
  fi

  if [ "$(head_sha)" = "$before" ]; then
    if [ "$rc" -ne 0 ]; then
      # Un tour mort n'est pas un tour improductif : ne pas cumuler les peines.
      echo "ℹ tour en échec : ne compte pas comme tour sans commit (échecs : $fails/$FAIL_MAX)"
    else
      stall=$((stall + 1)); echo "⚠ aucun commit à ce tour ($stall/$STALL_MAX)"
      [ "$stall" -ge "$STALL_MAX" ] && die "$STALL_MAX tours sans commit → voir $base.log" 5
    fi
  else
    stall=0
    echo "✔ commit : $(git log -1 --oneline)"
  fi

  echo "ℹ état : $(todo_done)/$TODOS tâche(s) cochée(s), $TESTS test(s), $(git rev-list --count "$START_SHA"..HEAD 2>/dev/null || echo '?') commit(s) cette session, ${SPENT} \$ dépensés"

  # Plafond de facture : vérifié en FIN de tour, sur un arbre propre et commité,
  # pour que l'arrêt ne perde jamais de travail.
  if awk -v s="$SPENT" -v m="$MAX_COST" 'BEGIN{exit !(m+0>0 && s+0>=m+0)}'; then
    die "plafond de coût atteint : ${SPENT} \$ ≥ ${MAX_COST} \$ (MAX_COST) — campagne interrompue proprement, relancer pour continuer" 10
  fi

  if is_complete; then
    tests_pass && { echo "✔ COMPLETE vérifié par le harness en $turn tour(s)"; echo "ℹ Pense à relancer VoxLocal : bin/Release/net8.0-windows/win-x64/VoxLocal.exe"; exit 0; }
    echo "⚠ COMPLETE revendiqué mais les tests échouent → refusé, on continue"
    echo IN_PROGRESS > "$H/status.txt"
  fi
done

die "limite de $MAX_TURNS tours sans COMPLETE → voir $H/PROGRESS.md" 6
