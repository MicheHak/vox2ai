#!/usr/bin/env bash
# loop.sh — le moteur du harness : un agent traite UNE tâche par tour, la boucle
# vérifie. Ce fichier ne connaît AUCUN projet — tout ce qui est spécifique vit
# dans `harness/project.sh` (commandes de test, fichiers gelés, denylist…).
# Pour porter le harness ailleurs : copier `loop.sh` + `digest.py` tels quels,
# écrire un `project.sh`, puis la campagne (`prompt.md`, `SPEC.md`, `TODO.md`).
#
# Elle s'arrête avec un code parlant :
#   2 fichier protégé réécrit (l'objectif gelé — cf. PROTECTED_FILES)
#   3 tests supprimés · 4 tâches effacées · 5 plus aucun commit
#   6 limite de tours · 7 l'agent plante en boucle
#   8 BOM UTF-8 perdu sur un fichier fragile (cf. BOM_REQUIRED_FILES)
#   9 deux tours de suite laissent un chantier rouge non commité
#  10 plafond de coût atteint (MAX_COST) — arrêt propre, rien de perdu
#  11 deux tours de suite laissent la suite de tests rouge (régression commitée)
# Usage (Git Bash, à la racine ou n'importe où) :
#   ./harness/loop.sh [--check | --reset | --rescue]
# Exemples : MODEL=opus ./harness/loop.sh    MAX_TURNS=10 ./harness/loop.sh
#
# L'agent tourne en --dangerously-skip-permissions : la seule barrière réelle
# est le REFUS explicite (une allowlist ne fait que pré-approuver) → outils
# réseau et serveurs MCP refusés nommément dans `DISALLOWED`.
#
# Ce que les campagnes ont appris — chaque point a coûté des tours perdus, ne
# pas le défaire sans lire `harness/CLAUDE.md` :
#   1. Une erreur transitoire de l'API (429/5xx, réseau) ne consomme PAS un
#      tour : le même tour est rejoué avec backoff. Le motif de détection est
#      volontairement ÉTROIT (un motif large matche les traces normales).
#   2. Un agent coupé par son plafond d'outils est REPRIS (`--resume`, contexte
#      intact), pas relancé de zéro : les 3/4 des appels d'un tour neuf partent
#      en redécouverte du terrain.
#   3. Sauvetage : un arbre sale, en fin de tour ou au démarrage, n'est jamais
#      un simple avertissement — tests joués, verts ⇒ la boucle commite
#      elle-même. Rouge ⇒ le tour suivant a le droit de reprendre le chantier
#      (un tour coupé en pleine preuve de test laisse la suite rouge) ; seul un
#      deuxième échec d'affilée arrête la campagne.
#   4. Traces : `stream-json` (chaque appel d'outil, le motif d'arrêt, le coût)
#      + `--debug-file`. En mode texte, le log d'un tour coupé faisait
#      29 octets et ne disait pas que le travail était fait.
#   5. `logs/loop.log` : ce que la BOUCLE décide (sauvetages, verdict de la
#      suite, rejeux, motif d'arrêt) — les `.jsonl` ne montrent que l'agent, et
#      la sortie standard d'un lancement détaché n'est lue par personne.

set -uo pipefail   # pas de `set -e` : `[ faux ] && cmd` ferait sortir en silence
cd "$(dirname "$0")/.." || exit 1
H="harness"

# ── LE PROJET ── tout ce qui n'est pas générique vit dans project.sh : commandes
# de test, fichiers gelés, application à arrêter, denylist. Ce fichier-ci ne
# nomme aucun projet — c'est ce qui rend le harness copiable tel quel.
# shellcheck source=harness/project.sh
[ -f "$H/project.sh" ] || { echo "❌ $H/project.sh manquant : c'est lui qui décrit le projet hôte" >&2; exit 1; }
. "$H/project.sh"

# ── CONFIG DU MOTEUR ── surchargeable :  MAX_TURNS=5 ./harness/loop.sh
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
# Erreurs qui ne sont PAS la faute de l'agent : le tour est rejoué, pas compté.
# Motif VOLONTAIREMENT étroit. Mesuré le 30/07 : avec `rate.?limit` dedans, la
# détection matchait à TOUS les coups — chaque session émet un événement
# `rate_limit_event` (et sa clé `rateLimitType`) dans le flux, même quand tout
# va bien. Un `error_max_turns` a ainsi été pris pour un incident réseau et
# rejoué : 5 $ d'essai perdu. Ne JAMAIS élargir ce motif sans le confronter à
# la trace d'un tour RÉUSSI : grep -iE "$TRANSIENT_RE" harness/logs/*.jsonl
# ne doit rien rendre.
TRANSIENT_RE="${TRANSIENT_RE:-API Error: (429|5[0-9][0-9])|Overloaded|overloaded_error|ECONNRESET|ETIMEDOUT|EAI_AGAIN|socket hang up|fetch failed}"

# Les listes de project.sh sont des chaînes (surchargeables par l'environnement)
# converties ici en tableaux — un chemin à espaces reste donc à éviter.
# shellcheck disable=SC2206 — découpage sur les espaces voulu
PROTECTED=(${PROTECTED_FILES})
# shellcheck disable=SC2206
BOM_FILES=(${BOM_REQUIRED_FILES})

# Tout ce que la boucle dit d'ELLE-MÊME passe par `say` : affiché, et ajouté à
# `logs/loop.log`. C'est la seule trace de la couche de SUPERVISION — sauvetages,
# verdict de la suite après un tour, rejeu d'API, reprise de session, motif
# d'arrêt. Les `.jsonl` ne montrent que l'agent : sans ce fichier, un tableau de
# bord qui lit `logs/` ne voit jamais ce que la BOUCLE a décidé, et la sortie
# standard d'un lancement détaché n'est lisible par personne.
# Les `echo` restants du fichier ÉCRIVENT un fichier (consigne, digest,
# status.txt) : ne pas les convertir.
say() {
  echo "$*"
  [ -d "$H/logs" ] && printf '%s\t%s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$*" >> "$H/logs/loop.log"
  return 0   # sans ça, un `say` en fin de fonction rendrait le code du test ci-dessus
}
# La redirection porte sur `say` entier : le message part sur stderr, la copie
# journalisée garde sa propre redirection et atterrit bien dans le fichier.
die() { say "❌ $1" >&2; exit "${2:-1}"; }
now() { date '+%H:%M:%S'; }

tests_pass()  { bash -c "$TEST_CMD" >/dev/null 2>&1; }
head_sha()    { git rev-parse HEAD 2>/dev/null || echo none; }
# Sans liste, `sha256sum` lirait stdin et la boucle se figerait : on rend une
# empreinte constante, le garde-fou se désactive de lui-même.
prot_sha()    { [ "${#PROTECTED[@]}" -eq 0 ] && { echo aucun; return; }; sha256sum "${PROTECTED[@]}" | sha256sum | cut -d' ' -f1; }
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
  say "⚠ arbre de travail sale (tour coupé ?) — contenu :"
  git status --porcelain
  if git status --porcelain | grep -qE '^(D |.D)[[:space:]]+Tests/'; then
    say "❌ un fichier de test a été supprimé : pas de sauvetage automatique"
    return 1
  fi
  say "… tests avant sauvetage (une minute environ)"
  if tests_pass; then
    if git add -A && git commit -q -m "audit : sauvetage du travail d'un tour coupé ($1) — tests verts, commit fait PAR le harness, à relire"; then
      say "✔ sauvetage commité : $(git log -1 --oneline)"
      # Le harness a vérifié que les tests passent, PAS que la tâche est bien
      # faite : la case peut être cochée à tort. La dette de relecture s'inscrit
      # d'elle-même, sinon elle ne dépend que de la vigilance de l'humain.
      # SECOND commit, surtout pas un `--amend` : l'amend réécrit le commit et
      # change son sha, donc celui qu'on vient d'inscrire dans BUGS.md désigne
      # un commit ORPHELIN, visible par `git show` mais absent de `git log`.
      # Constaté le 30/07 : la dette pointait sur `0a35324`, introuvable.
      printf '\n- [ ] **Relire le commit de sauvetage `%s`** (%s) : commité par la\n      boucle, tests verts mais tâche non relue — vérifier que la case cochée\n      correspond à un travail réellement fini.\n' \
        "$(git rev-parse --short HEAD)" "$1" >> "$H/BUGS.md"
      git add "$H/BUGS.md" && git commit -q -m "audit : dette de relecture du sauvetage $(git rev-parse --short HEAD)"
      return 0
    fi
    say "❌ le commit de sauvetage a échoué"
    return 1
  fi
  say "❌ tests ROUGES : rien n'est commité, l'arbre est laissé tel quel"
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
    # Sans cette ligne, la politique « le tour suivant répare » est un vœu :
    # l'agent, amnésique, n'a aucun moyen de savoir que le commit précédent a
    # laissé la suite rouge.
    if [ "${suite_red:-0}" -gt 0 ]; then
      echo "- ❌ **La suite de tests est ROUGE** : le tour précédent a commité une"
      echo "  régression. RÉPARE-LA d'abord — c'est ta tâche, avant toute autre."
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
  # Vérifications propres au projet, s'il en déclare (project.sh).
  if type project_preflight >/dev/null 2>&1; then project_preflight; fi
  [ -f "$H/digest.py" ]                   || die "harness/digest.py absent (lecteur de traces)"
  command -v "$PYTHON" >/dev/null || say "⚠ $PYTHON introuvable — traces gardées brutes (.jsonl), digest indisponible"
  local f; for f in "${PROTECTED[@]}"; do [ -f "$f" ] || die "fichier protégé absent : $f"; done
  check_boms
  test_count >/dev/null                   || die "tests injouables : « $COLLECT_CMD » (application encore lancée ? build cassé ?)"
  say "✔ préflight ok"
}

case "${1:-}" in
  --reset) echo IN_PROGRESS > "$H/status.txt" ;;
  --check) preflight; exit 0 ;;
  # Sauvetage manuel : ne consomme AUCUN quota (pas d'agent lancé). À jouer
  # après une session coupée, avant de relancer, pour repartir d'un arbre propre.
  --rescue)
    preflight
    dirty || { say "✔ arbre propre — rien à sauver"; exit 0; }
    check_boms
    rescue "sauvetage manuel" || die "sauvetage impossible : tests rouges ou test supprimé — inspecter, puis corriger à la main ou « git checkout -- . »" 9
    exit 0 ;;
  "")      ;;
  *)       die "option inconnue : $1 (--check | --reset | --rescue)" ;;
esac

# Le verrou est pris AVANT le préflight : celui-ci découvre les tests, donc
# compile (une bonne minute), et deux boucles lancées coup sur coup se
# croiseraient pendant ce temps. Un préflight rouge sort par `die` → le trap
# rend le verrou, comme pour n'importe quel autre arrêt.
mkdir "$H/.lock" 2>/dev/null || die "boucle déjà en cours (sinon : rmdir $H/.lock)"
trap 'rmdir "$H/.lock" 2>/dev/null' EXIT INT TERM
mkdir -p "$H/logs"
# Les traces de la boucle ne doivent JAMAIS entrer dans le dépôt hôte, et ce
# sans dépendre de son .gitignore : mesuré sur un projet vierge, leur présence
# rendait l'arbre sale à chaque tour — sauvetage déclenché à tort, et surtout
# garde-fou « aucun commit » RENDU INERTE puisque chaque tour semblait produire
# quelque chose. Un dossier qui s'ignore lui-même règle la question partout.
printf '*\n' > "$H/logs/.gitignore"
# Le compteur de tours repart à 1 à chaque session : sans horodatage, la
# session suivante écraserait les traces de la précédente — or ce sont des
# pièces à conviction (c'est `turn-1.log` du 29/07 qui a servi à régler la
# détection des erreurs transitoires). Suffixe, pas préfixe : `turn-*.log`
# doit continuer à correspondre (c'est ce que lit /harness-status).
SESSION="$(date '+%m%d-%H%M')"
# `loop.log` s'accumule d'une session à l'autre : quelques dizaines de lignes
# par tour, et c'est l'historique de la supervision. Le bandeau délimite.
printf '\n═══ session %s · %s · %s ═══\n' "$SESSION" "$PROJECT_NAME" "$(date '+%Y-%m-%d %H:%M:%S')" >> "$H/logs/loop.log"

preflight
MODEL_ARG=()
if [ -n "$MODEL" ]; then MODEL_ARG=(--model "$MODEL"); fi

# Un arbre sale AU DÉMARRAGE = la session précédente a été coupée. On tranche
# avant de lancer le moindre agent, sinon le travail orphelin part dans le
# commit de la tâche SUIVANTE et la relecture lot par lot est perdue.
check_boms
if dirty; then
  say "▶ session précédente coupée — sauvetage avant démarrage"
  # Rouge ne veut pas dire perdu : un chantier interrompu en pleine preuve de
  # test l'est forcément, et le premier tour sait le reprendre (étape 0 de
  # prompt.md). On l'annonce et on le laisse faire ; s'il échoue à son tour,
  # le garde-fou `dirty_red` arrêtera la campagne.
  rescue "reprise de session" || say "⚠ chantier rouge conservé — le premier tour tentera de le reprendre (git status pour voir quoi)"
fi

PROT="$(prot_sha)"; TESTS="$(test_count)"; TODOS="$(todo_count)"; DONE0="$(todo_done)"
START_SHA="$(head_sha)"
stall=0; fails=0; turn=0; dirty_red=0; suite_red=0; SPENT="0.00"; TESTS_BEFORE="$TESTS"
say "▶ harness $PROJECT_NAME — $(pwd) — $TODOS tâche(s) dont $DONE0 cochée(s), $TESTS test(s)"
say "  modèle : ${MODEL:-défaut du CLI} · plafond agent : $AGENT_MAX_TURNS tours · $MAX_TURNS tour(s) max"

# Un compte à 0 rend le garde-fou « tests supprimés » inerte : il faut le dire.
[ "$TESTS" -eq 0 ] && say "⚠ 0 test détecté — garde-fou « tests supprimés » inactif (COLLECT_PATTERN=$COLLECT_PATTERN)"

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
      say "───────────── TOUR $turn / $MAX_TURNS · reprise de session $continuations · $(now) ─────────────"
    else
      build_prompt "$base.prompt.md"
      if [ "$attempt" -gt 1 ]; then
        say "───────────── TOUR $turn / $MAX_TURNS · tentative $attempt · $(now) ─────────────"
      else
        say "───────────── TOUR $turn / $MAX_TURNS · $(now) ─────────────"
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
    say "ℹ tour $turn : code $rc, ${elapsed}s — ${res:-pas de ligne résultat}"
    printf '%s\t%s\t%s\t%ss\t%s\t%s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "T$turn" "essai$attempt" \
        "$elapsed" "rc=$rc" "${res:-—}" >> "$H/logs/turns.tsv"

    # Facture cumulée : le seul garde-fou qui protège d'une nuit à 300 $.
    cost="$(printf '%s' "$res" | sed -n 's/.*cost_usd=\([0-9.]*\).*/\1/p')"
    SPENT="$(awk -v a="$SPENT" -v b="${cost:-0}" 'BEGIN{printf "%.2f", a+b}')"

    # Délai de garde : ce n'est ni un plantage d'API ni une faute de l'agent.
    if [ "$rc" -eq 124 ]; then
      say "⚠ tour interrompu par TURN_TIMEOUT (${TURN_TIMEOUT}s) — travail éventuel récupéré par le sauvetage"
      break
    fi

    # Plafond d'outils atteint : on REPREND la session au lieu de tout repayer.
    if [ "$rc" -ne 0 ] && case "$res" in *error_max_turns*) true ;; *) false ;; esac; then
      sid="$(printf '%s' "$res" | sed -n 's/.*session=\([0-9a-fA-F-]\{36\}\).*/\1/p')"
      if [ -n "$sid" ] && [ "$continuations" -lt "$AGENT_CONTINUE_MAX" ]; then
        continuations=$((continuations + 1))
        resume_sid="$sid"
        say "⚠ plafond d'outils atteint — reprise de la session $sid ($continuations/$AGENT_CONTINUE_MAX), contexte conservé"
        continue
      fi
      [ -z "$sid" ] && say "⚠ plafond d'outils atteint mais aucun identifiant de session à reprendre"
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
      say "⚠ erreur transitoire de l'API — ce tour NE compte pas ; nouvelle tentative dans ${wait}s"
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
        say "⚠ plafond interne de l'agent atteint ($AGENT_MAX_TURNS tours) — le travail est probablement fait mais non commité ; AGENT_MAX_TURNS=… pour l'augmenter" ;;
      *)
        say "⚠ agent en erreur (code $rc, $fails/$FAIL_MAX)" ;;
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
    say "ℹ aucun fichier touché, aucun commit — contrôles lourds sautés"
  else
    [ "$(prot_sha)" != "$PROT" ] && die "fichier protégé modifié (${PROTECTED[*]}) → git checkout -- <fichier>" 2
    check_boms

    touched="$(git diff --name-only "$before" HEAD 2>/dev/null; git status --porcelain | cut -c4-)"

    # Le tour a modifié le dépôt : la suite doit encore COMPILER et PASSER.
    # Mesuré le 30/07 : trois tours commités d'affilée sans que la boucle joue
    # une seule fois les tests (elle ne les jouait qu'au sauvetage et à la
    # revendication finale), et un tour de code dont le BUILD n'a même pas été
    # tenté — l'optimisation « comptage inutile » avait emporté avec elle la
    # seule compilation de vérification. On ne se fie plus à la parole de
    # l'agent : un tour coûte des minutes, cette garantie coûte des secondes.
    say "… vérification de la suite (build + tests)"
    if tests_pass; then
      suite_red=0
      # Le COMPTE, lui, ne peut bouger que par `Tests/**` ou un `.csproj` :
      # ailleurs, inutile de repayer une découverte complète.
      if printf '%s\n' "$touched" | grep -qE "$TEST_PATHS_RE"; then
        if n="$(test_count)"; then
          [ "$n" -lt "$TESTS" ] && die "des tests ont disparu ($TESTS → $n) — la triche la plus fréquente" 3
          TESTS="$n"
        fi
      fi
      # Signal de relecture, jamais bloquant : du code livré sans test neuf est
      # parfois légitime (cycle de vie WPF, extraction pure), mais c'est
      # exactement là qu'un humain doit regarder.
      # …à condition que le tour ait livré du code PRODUIT. Mesuré sur la
      # campagne du 30/07 : 15 tours signalés, dont 5 purement documentaires
      # (spec, journaux) ou de fichiers de build — ils n'ont évidemment aucun
      # test à fournir. Un signal qui crie à chaque tour ne se lit plus.
      # `CODE_PATHS_RE` absent ⇒ `.` ⇒ ancien comportement (tout commit).
      prod="$(printf '%s\n' "$touched" | grep -E "${CODE_PATHS_RE:-.}" | grep -vE "$TEST_PATHS_RE" || true)"
      if [ -n "$prod" ] && [ "$(head_sha)" != "$before" ] && [ "$TESTS" -eq "$TESTS_BEFORE" ]; then
        say "⚠ tour commité SANS nouveau test ($TESTS inchangés) — à relire"
        printf '%s\tT%s\tSANS-TEST\t%s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$turn" "$(git log -1 --oneline)" >> "$H/logs/turns.tsv"
      fi
      TESTS_BEFORE="$TESTS"
    else
      suite_red=$((suite_red + 1))
      # Même logique que pour un chantier rouge : le tour suivant sait réparer
      # (étape 0 de prompt.md, et l'état injecté le lui dit). On n'arrête la
      # campagne qu'au DEUXIÈME échec d'affilée.
      [ "$suite_red" -ge 2 ] && die "deux tours de suite laissent la suite de tests ROUGE → inspecter (« $TEST_CMD »), corriger à la main, puis relancer" 11
      say "❌ suite ROUGE après ce tour ($suite_red/2) — le tour suivant devra la réparer avant toute nouvelle tâche"
    fi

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
        say "⚠ chantier rouge laissé en place ($dirty_red/2) — le tour suivant tentera de le reprendre"
      fi
    else
      dirty_red=0
    fi
  fi

  if [ "$(head_sha)" = "$before" ]; then
    if [ "$rc" -ne 0 ]; then
      # Un tour mort n'est pas un tour improductif : ne pas cumuler les peines.
      say "ℹ tour en échec : ne compte pas comme tour sans commit (échecs : $fails/$FAIL_MAX)"
    else
      stall=$((stall + 1)); say "⚠ aucun commit à ce tour ($stall/$STALL_MAX)"
      [ "$stall" -ge "$STALL_MAX" ] && die "$STALL_MAX tours sans commit → voir $base.log" 5
    fi
  else
    stall=0
    say "✔ commit : $(git log -1 --oneline)"
  fi

  say "ℹ état : $(todo_done)/$TODOS tâche(s) cochée(s), $TESTS test(s), $(git rev-list --count "$START_SHA"..HEAD 2>/dev/null || echo '?') commit(s) cette session, ${SPENT} \$ dépensés"

  # Plafond de facture : vérifié en FIN de tour, sur un arbre propre et commité,
  # pour que l'arrêt ne perde jamais de travail.
  if awk -v s="$SPENT" -v m="$MAX_COST" 'BEGIN{exit !(m+0>0 && s+0>=m+0)}'; then
    die "plafond de coût atteint : ${SPENT} \$ ≥ ${MAX_COST} \$ (MAX_COST) — campagne interrompue proprement, relancer pour continuer" 10
  fi

  if is_complete; then
    tests_pass && { say "✔ COMPLETE vérifié par le harness en $turn tour(s)"; [ -n "${FINISH_HINT:-}" ] && say "ℹ $FINISH_HINT"; exit 0; }
    say "⚠ COMPLETE revendiqué mais les tests échouent → refusé, on continue"
    echo IN_PROGRESS > "$H/status.txt"
  fi
done

die "limite de $MAX_TURNS tours sans COMPLETE → voir $H/PROGRESS.md" 6
