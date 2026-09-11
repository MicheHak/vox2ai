#!/usr/bin/env bash
# ╔══════════════════════════════════════════════════════════════════════════╗
# ║  LES DEUX RÈGLES ABSOLUES DU HARNESS — elles priment sur tout le reste.   ║
# ║                                                                          ║
# ║  1. GÉNÉRICITÉ. Aucune modification ne doit rendre le harness dépendant   ║
# ║     du projet hôte. Le moteur ne nomme jamais le projet, ses outils, ses  ║
# ║     chemins. Tout ce qui est spécifique vit dans `project.sh` et dans la  ║
# ║     campagne. Un besoin qui semble exiger de toucher au moteur est, neuf  ║
# ║     fois sur dix, un réglage manquant dans `project.sh`.                  ║
# ║                                                                          ║
# ║  2. PORTABILITÉ. Toute modification doit rester valable sous Windows      ║
# ║     (Git Bash), macOS (bash 3.2, outils BSD) et Linux (GNU). Pas de       ║
# ║     construction bash 4, pas de drapeau GNU sans repli.                   ║
# ║                                                                          ║
# ║  Elles ne tiennent pas par la bonne volonté : `./harness/lint.sh` les     ║
# ║  vérifie, le banc échoue si elles sont violées, et le préflight prévient. ║
# ║  Après TOUTE modification de ce fichier : ./harness/selftest.sh           ║
# ╚══════════════════════════════════════════════════════════════════════════╝
#
# loop.sh — le moteur du harness : un agent traite UNE tâche par tour, la boucle
# vérifie. Ce fichier ne connaît AUCUN projet — tout ce qui est spécifique vit
# dans `<dossier du harness>/project.sh` (commandes de test, fichiers gelés,
# denylist…) et dans la campagne (`prompt.md`, `SPEC.md`, `TODO.md`).
#
# Porter le harness ailleurs : `./harness/init.sh --export <dossier>` depuis un
# harness existant (il n'exporte QUE le moteur), copier ce kit dans le nouveau
# dépôt, puis `./harness/init.sh` — il détecte la pile, écrit `project.sh` et
# une campagne vierge. Voir `README.md`, et `PORTAGE.md` pour le pas-à-pas.
# Surtout PAS par copie du dossier entier : il embarquerait la campagne du
# projet précédent, et le préflight refuserait de démarrer sur un fichier
# protégé qui n'existe pas ici. Rien à modifier dans ce fichier.
#
# Portabilité : bash 3.2 (macOS) et Git Bash compris — d'où les expansions de
# tableau `${a[@]+"${a[@]}"}` (un tableau VIDE sous `set -u` fait échouer
# bash 3.2) et les replis `sha256sum`/`shasum`, `timeout`/`gtimeout`.
#
# Elle s'arrête avec un code parlant :
#   2 fichier protégé réécrit (l'objectif gelé — cf. PROTECTED_FILES)
#   3 tests supprimés · 4 tâches effacées · 5 plus aucun commit
#   6 limite de tours · 7 l'agent plante en boucle, ou deux tours coupés par TURN_TIMEOUT
#   8 BOM UTF-8 perdu sur un fichier fragile (cf. BOM_REQUIRED_FILES)
#   9 deux tours de suite laissent un chantier rouge non commité
#  10 plafond de coût atteint (MAX_COST) — arrêt propre, rien de perdu
#  11 deux tours de suite laissent la suite de tests rouge (régression commitée)
#  12 la branche a changé sous la boucle (une autre session dans le même répertoire ?)
#  13 plafond de jetons atteint, ou appel abouti sans mesure de jetons (plafond inerte)
#  14 durée maximale de session atteinte
#  15 infrastructure Git ou commit refusés, ou panne d'infrastructure répétée
#  16 contexte obligatoire hors budget (CONTEXT_POLICY=fail)
#  17 examen ayant modifié Git ou créé des fichiers (marqueur logs/review-integrity.block)
#  18 arrêt de processus non confirmé (marqueur logs/stop-unconfirmed, cf. --confirm-stopped)
# 130 arrêt : signal (Ctrl-C, TERM, --stop-now — agent interrompu) ou --stop (l'agent finit, rien n'est vérifié)
# Usage (depuis la racine ou n'importe où) :
#   ./harness/loop.sh [--check | --reset | --rescue | --pause | --stop | --stop-now
#                      | --confirm-stopped | --archive-done | --init | --help]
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
#   6. L'EXAMEN. La boucle savait refuser un tour ROUGE ; elle ne savait pas
#      refuser un tour VERT et creux (moitié de tâche annoncée finie, test qui
#      passerait aussi sans le code, valeur codée en dur). Un SECOND agent relit
#      donc le diff de chaque tour, à contexte minimal et en lecture seule, et
#      rend un verdict ; ses retouches deviennent la tâche du tour suivant
#      jusqu'à ce que ce soit propre — cf. les réglages `AUDIT_*`.

set -uo pipefail   # pas de `set -e` : `[ faux ] && cmd` ferait sortir en silence

# L'aide ne source pas project.sh et ne crée aucun journal ni verrou.
case "${1:-}" in
  --help|-h)
    cat <<'HELP'
Usage : loop.sh [--check | --reset | --rescue | --pause | --stop | --stop-now | --confirm-stopped | --archive-done | --init | --help]
  --check         vérifier les prérequis sans lancer de modèle
  --pause         finir le tour, vérifier et sauvegarder, puis quitter (code 0)
  --stop          laisser l'agent finir, puis quitter SANS vérifier (code 130) ; --rescue sauve
  --stop-now      interrompre l'agent immédiatement (code 130) ; --rescue sauve
  --confirm-stopped  lever le marqueur d'arrêt non confirmé (code 18) une fois les PID éteints
  --rescue        vérifier et sauver le travail orphelin sans modèle
  --reset         remettre IN_PROGRESS puis lancer la campagne
  --archive-done  archiver les lots finis entre deux sessions
  --init          créer la campagne (arguments transmis à init.sh)
Réglages dans project.sh : AGENT_PROVIDER, AGENT_BIN, COMMIT_MODE,
MAX_TURNS, MAX_TOKENS, MAX_COST, MAX_WALL_MINUTES, COLLAB_MODE,
CODEX_GIT_SAFE_DIRECTORY.
HELP
    exit 0 ;;
esac

# Le nom du dossier n'est pas figé : il est DÉDUIT de l'emplacement du script,
# et la racine du dépôt est son parent. Un projet qui préfère `.harness/` ou
# `tools/agent-loop/` fonctionne sans toucher une ligne d'ici.
HERE="$(cd "$(dirname "$0")" && pwd)" || exit 1
H="$(basename "$HERE")"
cd "$HERE/.." || exit 1

# `--init` doit marcher AVANT que `project.sh` existe : c'est lui qui l'écrit.
# D'où ce branchement en tête, hors de la logique d'options plus bas.
if [ "${1:-}" = "--init" ]; then
  shift
  [ -f "$HERE/init.sh" ] || { echo "❌ $H/init.sh absent (copie incomplète du harness ?)" >&2; exit 1; }
  exec bash "$HERE/init.sh" "$@"
fi

# ── LE PROJET ── tout ce qui n'est pas générique vit dans project.sh : commandes
# de test, fichiers gelés, application à arrêter, denylist. Ce fichier-ci ne
# nomme aucun projet — c'est ce qui rend le harness copiable tel quel.
# shellcheck source=harness/project.sh
if [ ! -f "$H/project.sh" ]; then
  echo "❌ $H/project.sh manquant : c'est lui qui décrit le projet hôte." >&2
  echo "   Dépôt neuf ? lance « ./$H/init.sh » : il le génère avec une campagne vierge." >&2
  exit 1
fi
# Un project.sh mal formé ne DOIT pas passer inaperçu : `.` sur un fichier à la
# syntaxe cassée s'arrête à l'erreur sans faire sortir le script, et tout ce qui
# suit la ligne fautive disparaît en silence. Les valeurs par défaut prendraient
# alors le relais — dont un `DISALLOWED` VIDE, c'est-à-dire un agent sans
# barrière. Mesuré le 30/07 : une apostrophe dans un `${var:-…}` multiligne
# suffisait, et rien ne le disait.
if ! bash -n "$H/project.sh" 2>/dev/null; then
  echo "❌ $H/project.sh a une erreur de syntaxe — corrige-la avant tout lancement :" >&2
  bash -n "$H/project.sh" 2>&1 | sed 's/^/   /' >&2
  # Le message de bash désigne la FIN du fichier, jamais la ligne fautive : sur
  # un guillemet resté ouvert, il n'a plus rien à quoi se raccrocher. La cause
  # de loin la plus fréquente ici est une apostrophe SEULE dans un texte libre
  # écrit à l'intérieur d'un « ${VAR:-…} », où bash la prend pour une ouverture
  # de citation. Un nombre PAIR d'apostrophes passe, d'où un piège qui ne se
  # déclenche qu'en réécrivant le texte — après une campagne entière sans rien.
  if bash -n "$H/project.sh" 2>&1 | grep -q "EOF\|matching"; then
    echo "   piste : une apostrophe SEULE dans un « \${VAR:-…} » suffit à produire cette erreur." >&2
    echo "   écrire les textes libres (PROJECT_NOTES, FINISH_HINT) dans une affectation simple :" >&2
    echo "     if [ -z \"\${FINISH_HINT:-}\" ]; then" >&2
    echo "       FINISH_HINT=\"… l'apostrophe y est libre …\"" >&2
    echo "     fi" >&2
  fi
  exit 1
fi
# shellcheck disable=SC1090
. "$H/project.sh" || { echo "❌ $H/project.sh a échoué au chargement" >&2; exit 1; }

# Les marqueurs BLOQUANTS : un examen qui a touché Git (17), un arrêt de
# processus non confirmé (18). Ils interdisent tout ce qui relancerait,
# vérifierait ou commiterait — pas le diagnostic, pas l'arrêt, pas la levée.
case "${1:-}" in
  --check|--stop|--stop-now|--pause|--confirm-stopped) ;;
  *)
    if [ -f "$H/logs/review-integrity.block" ]; then
      echo "❌ examen ayant modifié Git ou créé des fichiers : inspecter git status et $H/logs/review-integrity.block ; retirer ce marqueur après résolution manuelle" >&2
      exit 17
    fi
    if [ -f "$H/logs/stop-unconfirmed" ]; then
      echo "❌ arrêt de processus NON CONFIRMÉ : des processus d'un tour coupé peuvent encore écrire — inspecter $H/logs/stop-unconfirmed (PID), les arrêter, puis « ./$H/loop.sh --confirm-stopped » (ou retirer le marqueur à la main) avant --rescue ou toute relance" >&2
      exit 18
    fi ;;
esac

# Valeurs par défaut des réglages FACULTATIFS de project.sh : un project.sh
# minimal (ou écrit pour une version antérieure) reste valable.
: "${PROJECT_NAME:=$(basename "$PWD")}"
: "${COMMIT_PREFIX:=harness}"   # préfixe des commits faits par la BOUCLE (sauvetages)
: "${BUILD_CMD:=}"              # facultatif : compilation seule, citée dans la consigne
: "${PROJECT_NOTES:=}"          # texte libre injecté dans la consigne de chaque tour
: "${COLLECT_CMD:=}"            # vide ⇒ garde-fou « tests supprimés » désactivé
: "${COLLECT_PATTERN:=.}"
: "${TEST_PATHS_RE:=(^|/)([Tt]ests?|spec|__tests__)/}"
: "${CODE_PATHS_RE:=}"
: "${PROTECTED_FILES:=}"
: "${BOM_REQUIRED_FILES:=}"
: "${FINISH_HINT:=}"
: "${STOP_APP:=true}"
: "${TEST_CMD:=}"               # obligatoire en pratique — le préflight refuse si vide
# Refus nominal des outils. Avec `--dangerously-skip-permissions`, c'est la
# SEULE barrière : une allowlist ne fait que pré-approuver, elle n'interdit
# rien. Vide ⇒ l'agent a tout, y compris le réseau : le préflight le crie.
: "${DISALLOWED:=}"

# ── CONFIG DU MOTEUR ── surchargeable :  MAX_TURNS=5 ./harness/loop.sh
MAX_TURNS="${MAX_TURNS:-40}"
STALL_MAX="${STALL_MAX:-3}"          # tours SANS ÉCHEC et sans commit avant abandon
RESCUE_MAX="${RESCUE_MAX:-3}"
INFRA_FAILURE_MAX="${INFRA_FAILURE_MAX:-3}"
COMMIT_MODE="${COMMIT_MODE:-auto}" # auto : Codex=parent, Claude=agent
# Le bac à sable de Codex peut exécuter l'agent sous un AUTRE compte que le
# propriétaire des fichiers (c'est le cas sous Windows). Git refuse alors TOUTE
# commande dans le dépôt — « detected dubious ownership » — et l'agent devient
# aveugle à son propre statut et à son propre diff, SANS que rien ne le dise.
# Mesuré : un examinateur dans cet état a rendu « propre, 0 retouche » trois
# fois de suite ; le même, une fois la parade posée, a trouvé des retouches
# réelles à chaque tour — dont un composant livré qu'aucun appelant n'utilisait.
# Un examen aveugle qui approuve tout est PIRE qu'un examen absent : il donne
# une garantie fausse. La parade n'expose que trois variables au shell de
# l'agent, à la différence d'un héritage complet de l'environnement.
# on | off.
CODEX_GIT_SAFE_DIRECTORY="${CODEX_GIT_SAFE_DIRECTORY:-on}"
RESCUE_LOG_MODE="${RESCUE_LOG_MODE:-commits}" # commits | single
ALLOW_UNLIMITED="${ALLOW_UNLIMITED:-0}"
CONTEXT_POLICY="${CONTEXT_POLICY:-warn}"
PROVIDER_PREFLIGHT="${PROVIDER_PREFLIGHT:-auto}" # auto | strict | off
# Charger un serveur MCP coûte, même si son usage est refusé (cf. provider_args).
# auto : refuser de les charger dès que DISALLOWED refuse un outil `mcp__*`.
CLAUDE_STRICT_MCP="${CLAUDE_STRICT_MCP:-auto}" # auto | on | off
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
# Un abonnement ne publie pas nécessairement de dollars par tour. Les jetons et
# le temps sont des mesures locales, communes aux fournisseurs : 0 = non borné.
MAX_TOKENS="${MAX_TOKENS:-0}"
MAX_WALL_MINUTES="${MAX_WALL_MINUTES:-120}"
# …et modifiable À CHAUD, sans arrêter la boucle : `echo 80 > harness/logs/MAX_COST`
# (idem MAX_TURNS) — lu en tête du tour suivant, appliqué, consommé (cf. hot_settings).
# Rejeux d'une vérification ROUGE avant de la compter (cf. verify_suite).
VERIFY_RETRIES="${VERIFY_RETRIES:-1}"
# ── L'EXAMEN ── un second agent relit le tour et rend un verdict (cf. run_audit).
# Actif par défaut : une suite verte prouve qu'on n'a rien cassé, jamais que la
# tâche est faite. 0 = coupé.
AUDIT="${AUDIT:-1}"
# Le modèle de l'examinateur. Le prendre DIFFÉRENT de MODEL est le fond de
# l'affaire : un examinateur qui raisonne comme le rédacteur partage ses angles
# morts et signe tout. Vide = défaut du CLI.
AUDIT_MODEL="${AUDIT_MODEL:-}"
CLAUDE_REVIEW_MODEL="${CLAUDE_REVIEW_MODEL:-$AUDIT_MODEL}"
CODEX_REVIEW_MODEL="${CODEX_REVIEW_MODEL:-$AUDIT_MODEL}"
COLLAB_MODE="${COLLAB_MODE:-solo}" # solo | cross-review | dual-review
REVIEW_PROVIDER="${REVIEW_PROVIDER:-other}"
REVIEW_AGENT_BIN="${REVIEW_AGENT_BIN:-}"
CLAUDE_BIN="${CLAUDE_BIN:-claude}"
CODEX_BIN="${CODEX_BIN:-codex}"
# Tours d'assèchement par tâche. Au-delà, les retouches restantes partent dans
# BUGS.md et la campagne avance : un examen sans fin ne rend rien, et un
# examinateur zélé trouvera toujours une virgule à redire.
AUDIT_MAX_ROUNDS="${AUDIT_MAX_ROUNDS:-3}"
# Plafond d'appels d'outils de l'examinateur : il lit et rejoue la suite, il
# n'écrit pas — c'est une fraction du travail d'un tour.
AUDIT_MAX_TURNS="${AUDIT_MAX_TURNS:-30}"
# Octets de diff injectés dans sa consigne ; au-delà elle est tronquée et il lui
# est dit d'aller lire les fichiers lui-même. Mieux vaut un examen qui lit qu'une
# consigne de 400 Ko repayée à chaque examen.
# Le transport passe par stdin pour les deux fournisseurs : la taille des
# arguments Windows ne borne plus la consigne. L'extrait borne son coût de lecture.
AUDIT_DIFF_MAX="${AUDIT_DIFF_MAX:-16000}"
# Il CONSTATE, il ne corrige pas. Les outils d'écriture lui sont refusés
# NOMINALEMENT (seule barrière réelle sous --dangerously-skip-permissions), et
# la boucle vérifie l'arbre après coup. Ces refus s'AJOUTENT à ceux du projet.
AUDIT_DISALLOWED="${AUDIT_DISALLOWED:-Edit Write MultiEdit NotebookEdit}"
AUDIT_DISALLOWED_PATTERNS="${AUDIT_DISALLOWED_PATTERNS:-Bash(git commit:*)|Bash(git add:*)|Bash(git checkout:*)|Bash(git restore:*)|Bash(git reset:*)}"
# Capteur de contexte : poids (octets) du chemin de lecture OBLIGATOIRE d'un
# tour — consigne, campagne relue (SPEC/PROGRESS/TODO), CLAUDE.md auto-chargés.
# Chaque tour le repaie intégralement : quand les journaux enflent, les tours
# coûtent plus cher ET l'agent raisonne moins bien (mesuré sur une campagne
# réelle : 2 $ le tour au début, 6-10 $ à la fin, un journal monté à 51 Ko).
# Les règles « journaux maigres » de la consigne sont déclaratives — ce capteur
# est leur vérification. Signal en console + loop.log, bloquant si fail. 0 = coupé.
CONTEXT_BUDGET="${CONTEXT_BUDGET:-60000}"
TURN_TIMEOUT="${TURN_TIMEOUT:-1800}"
VERIFY_TIMEOUT="${VERIFY_TIMEOUT:-1800}"
PREFLIGHT_TIMEOUT="${PREFLIGHT_TIMEOUT:-30}"
# Secondes accordées à l'ARRÊT d'un arbre de processus (taskkill, kill) et à sa
# confirmation. Mesuré : un taskkill lent faisait attendre 14 s puis 26 s une
# borne de 2 s, payée deux fois (chien de garde, puis nettoyage), et rendait 124
# comme si l'arrêt avait eu lieu.
STOP_TIMEOUT="${STOP_TIMEOUT:-10}"
AGENT_BIN="${AGENT_BIN:-claude}"
AGENT_PROVIDER="${AGENT_PROVIDER:-auto}" # auto | claude | codex
HEARTBEAT_INTERVAL="${HEARTBEAT_INTERVAL:-5}"
# Mesures réelles (turns.tsv) : A2 coupée à 30, A3 coupée à 51 ; un tour qui
# REPREND un chantier déjà défriché tient en 24. Une tâche de code neuve lit
# beaucoup avant d'écrire — 80 laisse la marge que 30 puis 50 n'avaient pas.
AGENT_MAX_TURNS="${AGENT_MAX_TURNS:-80}"
# Sert au digest des traces (repli brut si absent). `python3` d'abord : c'est le
# nom sous macOS et sur la plupart des Linux, où `python` n'existe souvent pas.
if [ -z "${PYTHON:-}" ]; then
  if command -v python3 >/dev/null 2>&1 && python3 -c 'import json' >/dev/null 2>&1; then
    PYTHON=python3
  elif command -v python >/dev/null 2>&1 && python -c 'import json' >/dev/null 2>&1; then
    PYTHON=python
  else
    PYTHON=python3
  fi
fi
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
# Quota ÉPUISÉ (fenêtre d'abonnement, 429) ≠ erreur passagère : la fenêtre se
# rouvre TOUTE SEULE — dormir vaut mieux que mourir en code 7 au milieu d'une
# session de nuit. Motif appliqué au SEUL stderr du tour (.err), jamais au
# .jsonl où les `rate_limit_event` de routine matcheraient à tous les coups
# (même leçon que TRANSIENT_RE). 12 × 30 min = 6 h de patience par tour.
QUOTA_RE="${QUOTA_RE:-429|usage limit|quota}"
QUOTA_RETRY_WAIT="${QUOTA_RETRY_WAIT:-1800}"
QUOTA_RETRY_MAX="${QUOTA_RETRY_MAX:-12}"

# Les listes de project.sh sont des chaînes (surchargeables par l'environnement)
# converties ici en tableaux — un chemin à espaces reste donc à éviter.
# shellcheck disable=SC2206 — découpage sur les espaces voulu
PROTECTED=(${PROTECTED_FILES})
# shellcheck disable=SC2206
BOM_FILES=(${BOM_REQUIRED_FILES})

# ── OUTILS SYSTÈME ── les trois seuls points où GNU, BSD et Git Bash divergent.
# Résolus une fois ici plutôt que d'imposer coreutils partout : le harness doit
# tourner sur un Mac sans Homebrew comme sur un Windows sans WSL.

# `sha256sum` (GNU/Git Bash) ou `shasum -a 256` (macOS). Sans argument, les deux
# lisent stdin — c'est ce dont `prot_sha` a besoin pour condenser sa liste.
if command -v sha256sum >/dev/null 2>&1; then
  sha256() { sha256sum "$@"; }
elif command -v shasum >/dev/null 2>&1; then
  sha256() { shasum -a 256 "$@"; }
else
  sha256() { echo "sha256-indisponible"; }   # le préflight aura déjà refusé
fi

# GNU timeout quand disponible ; sinon un watchdog Bash borne aussi les appels.
TIMEOUT_CMD=()
if command -v timeout >/dev/null 2>&1; then TIMEOUT_CMD=(timeout "$TURN_TIMEOUT")
elif command -v gtimeout >/dev/null 2>&1; then TIMEOUT_CMD=(gtimeout "$TURN_TIMEOUT")
fi

# Sous-shell : les traps locaux ne remplacent jamais ceux de la campagne.
# Le fd 3 conserve stdin, que Bash déconnecterait sur une commande asynchrone.
bounded_run() (
  local seconds="$1" child="" timer="" marker rc
  shift
  if [ "${#TIMEOUT_CMD[@]}" -gt 0 ] && [ "$(type -t "$1")" != function ]; then
    "${TIMEOUT_CMD[0]}" -k 2 "$seconds" "$@"
    rc=$?; [ "$rc" -eq 137 ] && rc=124
    exit "$rc"
  fi
  marker="$(mktemp)" || exit 1
  bounded_cleanup() {
    trap - EXIT INT TERM
    [ -z "$timer" ] || stop_agent_tree "$timer" KILL || true
    [ -z "$child" ] || stop_agent_tree "$child" KILL || stop_unconfirmed_mark "$child" "interruption de bounded_run : $*"
    rm -f "$marker"
  }
  trap bounded_cleanup EXIT
  trap 'exit 130' INT TERM
  "$@" <&3 & child=$!
  (
    sleep "$seconds"
    printf timeout > "$marker"
    stop_agent_tree "$child" KILL || { printf ' non-confirme' >> "$marker"; stop_unconfirmed_mark "$child" "délai de ${seconds}s dépassé : $*"; }
  ) & timer=$!
  # On n'attend pas un enfant qu'on n'a pas su arrêter : la borne annoncée se
  # tient (STOP_TIMEOUT près), le marqueur dit le reste, et l'appelant refuse
  # de vérifier ou de commiter par-dessus (code 18).
  while kill -0 "$child" 2>/dev/null; do
    if [ -s "$marker" ] && grep -q non-confirme "$marker" 2>/dev/null; then break; fi
    sleep 1
  done
  if kill -0 "$child" 2>/dev/null; then rc=124
  else wait "$child"; rc=$?; fi
  [ ! -s "$marker" ] || rc=124
  child=""
  exit "$rc"
) 3<&0

# ── ADAPTATEUR D'AGENT ─────────────────────────────────────────────────────
# Le reste du moteur ne connaît qu'un flux JSONL et un identifiant de session.
# Les CLI, eux, n'ont ni les mêmes options ni le même sens pour `-p` : chez
# Claude c'est le prompt ; chez Codex c'est un profil. Cette frontière empêche
# qu'un simple changement de binaire produise un arrêt immédiat et opaque.
detect_provider() {
  local requested="${1:-$AGENT_PROVIDER}" bin="${2:-$AGENT_BIN}" p b
  p="$(printf '%s' "$requested" | tr '[:upper:]' '[:lower:]')"
  case "$p" in
    claude|anthropic) printf 'claude\n' ;;
    codex|openai|chatgpt) printf 'codex\n' ;;
    auto|'')
      b="$(basename "$bin" | tr '[:upper:]' '[:lower:]')"
      case "$b" in codex*) printf 'codex\n' ;; *) printf 'claude\n' ;; esac ;;
    *) return 1 ;;
  esac
}
PROVIDER="$(detect_provider)" || {
  echo "❌ AGENT_PROVIDER=$AGENT_PROVIDER inconnu (auto | claude | codex)" >&2
  exit 1
}

case "$COLLAB_MODE" in
  solo)
    REVIEW_PROVIDER_RESOLVED="$PROVIDER"
    REVIEW_AGENT_BIN_RESOLVED="${REVIEW_AGENT_BIN:-$AGENT_BIN}" ;;
  cross-review|dual-review)
    case "$(printf '%s' "$REVIEW_PROVIDER" | tr '[:upper:]' '[:lower:]')" in
      other|auto|'') [ "$PROVIDER" = codex ] && REVIEW_PROVIDER_RESOLVED=claude || REVIEW_PROVIDER_RESOLVED=codex ;;
      *) REVIEW_PROVIDER_RESOLVED="$(detect_provider "$REVIEW_PROVIDER" "$REVIEW_AGENT_BIN")" || {
           echo "❌ REVIEW_PROVIDER=$REVIEW_PROVIDER inconnu (other | claude | codex)" >&2; exit 1; } ;;
    esac
    if [ -n "$REVIEW_AGENT_BIN" ]; then
      REVIEW_AGENT_BIN_RESOLVED="$REVIEW_AGENT_BIN"
    elif [ "$REVIEW_PROVIDER_RESOLVED" = codex ]; then
      REVIEW_AGENT_BIN_RESOLVED="$CODEX_BIN"
    else
      REVIEW_AGENT_BIN_RESOLVED="$CLAUDE_BIN"
    fi ;;
  *) echo "❌ COLLAB_MODE=$COLLAB_MODE inconnu (solo | cross-review | dual-review)" >&2; exit 1 ;;
esac
if [ "$COLLAB_MODE" != solo ] && [ "$REVIEW_PROVIDER_RESOLVED" = "$PROVIDER" ]; then
  echo "❌ COLLAB_MODE=$COLLAB_MODE exige deux fournisseurs différents (principal=$PROVIDER, reviewer=$REVIEW_PROVIDER_RESOLVED)" >&2
  exit 1
fi

case "$COMMIT_MODE" in
  auto) [ "$PROVIDER" = codex ] && COMMIT_MODE=harness || COMMIT_MODE=agent ;;
  agent|harness) ;;
  *) echo "COMMIT_MODE invalide (auto | agent | harness)" >&2; exit 1 ;;
esac

# Les valeurs sont des tableaux Bash dans project.sh : aucun eval de valeur,
# aucune séparation implicite des chemins ou des arguments sur les espaces.
for args_name in CODEX_EXTRA_ARGS CODEX_REVIEW_EXTRA_ARGS CODEX_WRITABLE_DIRS CODEX_DISABLED_MCP_SERVERS CLAUDE_EXTRA_ARGS CLAUDE_REVIEW_EXTRA_ARGS; do
  if ! declare -p "$args_name" >/dev/null 2>&1; then eval "$args_name=()"; fi
  case "$(declare -p "$args_name")" in
    'declare -a '*) ;;
    *) echo "$args_name doit être un tableau Bash dans project.sh, pas une chaîne shell" >&2; exit 1 ;;
  esac
done

provider_args() { # fournisseur rôle ; résultat dans PROVIDER_ARGS
  local server root roots own
  PROVIDER_ARGS=()
  if [ "$1" = codex ]; then
    if [ "$2" = audit ]; then PROVIDER_ARGS=(${CODEX_REVIEW_EXTRA_ARGS[@]+"${CODEX_REVIEW_EXTRA_ARGS[@]}"})
    else PROVIDER_ARGS=(${CODEX_EXTRA_ARGS[@]+"${CODEX_EXTRA_ARGS[@]}"}); fi
    # Rendre git VISIBLE à l'agent (cf. CODEX_GIT_SAFE_DIRECTORY). Passé par
    # l'environnement du shell plutôt qu'en écrivant dans une configuration
    # git : rien n'est modifié hors du processus de l'agent, et le réglage
    # disparaît avec lui. On s'efface devant un réglage explicite du projet —
    # le nôtre viendrait APRÈS dans argv, et écraserait le sien en silence.
    # `:-on` et non la variable nue : le banc EXTRAIT cette fonction et la
    # source seule, sans le reste du fichier — un réglage nu la rendrait
    # inutilisable hors de son contexte, et le cas tomberait sur `set -u`.
    if [ "${CODEX_GIT_SAFE_DIRECTORY:-on}" = on ]; then
      own=0
      for server in ${PROVIDER_ARGS[@]+"${PROVIDER_ARGS[@]}"}; do
        case "$server" in *shell_environment_policy*) own=1 ;; esac
      done
      [ "$own" -eq 1 ] || PROVIDER_ARGS+=( -c 'shell_environment_policy.set={GIT_CONFIG_COUNT="1",GIT_CONFIG_KEY_0="safe.directory",GIT_CONFIG_VALUE_0="*"}' )
    fi
    for server in ${CODEX_DISABLED_MCP_SERVERS[@]+"${CODEX_DISABLED_MCP_SERVERS[@]}"}; do
      case "$server" in ''|*[!A-Za-z0-9_-]*) echo "nom de serveur MCP invalide : $server" >&2; return 1 ;; esac
      # ⚠ Clé TOML NUE, jamais entre guillemets. La ligne ci-dessus garantit
      # déjà un nom qui est une clé nue valide, donc les guillemets n'ajoutent
      # aucune sécurité — et ils CASSENT tout : le CLI les prend à la lettre,
      # fabrique une table `mcp_servers."<nom>"` NEUVE au lieu de fusionner avec
      # le serveur déjà déclaré, et refuse de charger sa configuration («
      # invalid transport »). Le processus meurt AVANT le premier événement :
      # flux vide, code 1, et la boucle ne voit qu'un tour sans résultat.
      PROVIDER_ARGS+=( -c "mcp_servers.$server.enabled=false" )
    done
    # Contrat relevé hors ligne (codex-cli 0.153.4, `exec resume --help`) : la
    # reprise accepte -c, -m, --json, refuse les options de premier lancement.
    # Les arguments d'exécution sont rejoués tels quels à la reprise : ceux-là
    # la feraient échouer en plein tour, on les refuse au préflight.
    if [ "$2" != audit ]; then
      for server in ${CODEX_EXTRA_ARGS[@]+"${CODEX_EXTRA_ARGS[@]}"}; do
        case "$server" in
          -s|--sandbox|-C|--cd|--add-dir|-o|--output-last-message|--output-schema|--color|-p|--profile|--oss|--local-provider|--ignore-user-config|--ignore-rules|--approve-for-me)
            echo "CODEX_EXTRA_ARGS : « $server » est refusé par « codex exec resume » (contrat 0.153.4) — le sandbox et le dossier sont fixés par le moteur ; passer la configuration par -c" >&2
            return 1 ;;
        esac
      done
    fi
    # Le paramètre de configuration est accepté aussi par exec resume.
    # Les reviewers restent read-only et ne reçoivent aucune racine d'écriture.
    if [ "$2" != audit ] && [ "${#CODEX_WRITABLE_DIRS[@]}" -gt 0 ]; then
      roots="$("$PYTHON" -c 'import json,sys; print(json.dumps(sys.argv[1:]))' ${CODEX_WRITABLE_DIRS[@]+"${CODEX_WRITABLE_DIRS[@]}"})" || return 1
      PROVIDER_ARGS+=( -c "sandbox_workspace_write.writable_roots=$roots" )
    fi
  elif [ "$2" = audit ]; then PROVIDER_ARGS=(${CLAUDE_REVIEW_EXTRA_ARGS[@]+"${CLAUDE_REVIEW_EXTRA_ARGS[@]}"})
  else PROVIDER_ARGS=(${CLAUDE_EXTRA_ARGS[@]+"${CLAUDE_EXTRA_ARGS[@]}"}); fi
  # Refuser l'USAGE d'un serveur MCP n'empêche pas de le CHARGER. Mesuré sur un
  # tour de 780 s : dix serveurs montés et maintenus d'un bout à l'autre, tous
  # refusés nommément dans DISALLOWED, dont un qui expose près de 90 outils —
  # payés en contexte à chaque tour ET à chaque examen. Le moteur appliquait la
  # moitié de sa propre règle : il bloquait l'usage, il payait le chargement.
  # `--strict-mcp-config` est la seule prise côté Claude ; le CLI n'a pas
  # d'équivalent par serveur du `-c mcp_servers.X.enabled=false` de Codex.
  if [ "$1" != codex ] && claude_strict_mcp; then
    own=0
    for server in ${PROVIDER_ARGS[@]+"${PROVIDER_ARGS[@]}"}; do
      case "$server" in --strict-mcp-config) own=1 ;; esac
    done
    [ "$own" -eq 1 ] || PROVIDER_ARGS+=( --strict-mcp-config )
  fi
}
# Vrai si l'invocation Claude doit refuser de charger les serveurs MCP.
# `auto` (le défaut) suit ce que le projet a déjà déclaré : s'il refuse le
# moindre outil `mcp__*`, il ne veut pas de MCP — les charger quand même ne
# fait que payer. `on` / `off` tranchent à la main. Définie ICI, entre
# `provider_args` et `stop_bounded`, parce que le banc extrait cette tranche du
# fichier et la source seule : hors de sa tranche, elle serait introuvable.
# Formes `${VAR:-...}` pour la même raison — `set -u` sinon.
claude_strict_mcp() {
  case "${CLAUDE_STRICT_MCP:-auto}" in
    on)  return 0 ;;
    off) return 1 ;;
    auto) case "${DISALLOWED:-} ${DISALLOWED_PATTERNS:-}" in *mcp__*) return 0 ;; *) return 1 ;; esac ;;
    *) return 1 ;;
  esac
}

agent_run_raw() { # rôle prompt jsonl stderr debug modèle session fournisseur binaire
  local role="$1" prompt="$2" out="$3" err="$4" debug="$5" model="$6" sid="$7"
  local run_provider="${8:-$PROVIDER}" run_bin="${9:-$AGENT_BIN}" sandbox remaining
  local -a run_timeout
  run_timeout=(bounded_run "$TURN_TIMEOUT")
  if [ -n "${SESSION_STARTED:-}" ] && awk -v n="${MAX_WALL_MINUTES:-0}" 'BEGIN{exit !(n>0)}'; then
    # Même seuil que `wall_budget_reached`, et pour la même raison : les deux
    # doivent trancher pareil, sinon l'un refuse le tour pendant que l'autre
    # lance un appel de quelques millisecondes.
    remaining="$(awk -v m="$MAX_WALL_MINUTES" -v slice="${WALL_MIN_SLICE:-1}" -v elapsed="$(( $(date +%s) - SESSION_STARTED ))" 'BEGIN{n=m*60-elapsed; print (n>=slice ? n : 0)}')" || return 1
    if [ "$remaining" = 0 ]; then
      : > "$out"; printf 'durée maximale de session atteinte avant appel modèle\n' > "$err"
      return 124
    fi
    if [ "${#run_timeout[@]}" -gt 0 ]; then
      run_timeout[1]="$(awk -v left="$remaining" -v cap="$TURN_TIMEOUT" 'BEGIN{print (left<cap ? left : cap)}')" || return 1
    fi
  fi
  provider_args "$run_provider" "$role" || return 1
  MODEL_ARG=(); SESSION_ARG=()
  [ -n "$model" ] && MODEL_ARG=(--model "$model")
  [ -n "$sid" ] && SESSION_ARG=(--resume "$sid")
  if [ "$run_provider" = codex ]; then
    if [ -n "$sid" ]; then
      # Le sandbox du thread est conservé par Codex à la reprise ; on
      # réaffirme toutefois l'absence d'escalade interactive.
      ${run_timeout[@]+"${run_timeout[@]}"} "$run_bin" exec resume --json \
        ${PROVIDER_ARGS[@]+"${PROVIDER_ARGS[@]}"} \
        -c 'approval_policy="never"' \
        ${MODEL_ARG[@]+"${MODEL_ARG[@]}"} "$sid" - \
        < "$prompt" > "$out" 2> "$err"
    else
      [ "$role" = audit ] && sandbox=read-only || sandbox=workspace-write
      ${run_timeout[@]+"${run_timeout[@]}"} "$run_bin" exec --json \
        ${PROVIDER_ARGS[@]+"${PROVIDER_ARGS[@]}"} \
        --sandbox "$sandbox" -c 'approval_policy="never"' \
        ${MODEL_ARG[@]+"${MODEL_ARG[@]}"} - \
        < "$prompt" > "$out" 2> "$err"
    fi
    return $?
  fi

  if [ "$role" = audit ]; then
    ${run_timeout[@]+"${run_timeout[@]}"} "$run_bin" -p "Applique la consigne fournie sur stdin." \
      ${PROVIDER_ARGS[@]+"${PROVIDER_ARGS[@]}"} \
      --dangerously-skip-permissions --max-turns "$AUDIT_MAX_TURNS" \
      ${AUDIT_DENY_ARG[@]+"${AUDIT_DENY_ARG[@]}"} \
      ${MODEL_ARG[@]+"${MODEL_ARG[@]}"} \
      --output-format stream-json --verbose \
      < "$prompt" > "$out" 2> "$err"
  else
    ${run_timeout[@]+"${run_timeout[@]}"} "$run_bin" -p "Applique la consigne fournie sur stdin." \
      ${PROVIDER_ARGS[@]+"${PROVIDER_ARGS[@]}"} \
      --dangerously-skip-permissions --max-turns "$AGENT_MAX_TURNS" \
      ${DISALLOWED_ARG[@]+"${DISALLOWED_ARG[@]}"} \
      ${MODEL_ARG[@]+"${MODEL_ARG[@]}"} ${SESSION_ARG[@]+"${SESSION_ARG[@]}"} \
      --output-format stream-json --verbose --debug-file "$debug" \
      < "$prompt" > "$out" 2> "$err"
  fi
}

# Borne une commande d'ARRÊT (taskkill, kill) sans passer par bounded_run, qui
# l'appelle : STOP_TIMEOUT secondes, puis KILL. Sortie muette, seul le code compte.
stop_bounded() {
  local p i=0
  if [ "${#TIMEOUT_CMD[@]}" -gt 0 ]; then
    "${TIMEOUT_CMD[0]}" -k 2 "$STOP_TIMEOUT" "$@" >/dev/null 2>&1; return $?
  fi
  "$@" >/dev/null 2>&1 & p=$!
  while kill -0 "$p" 2>/dev/null; do
    if [ "$i" -ge "$STOP_TIMEOUT" ]; then kill -KILL "$p" 2>/dev/null; wait "$p" 2>/dev/null; return 124; fi
    sleep 1; i=$((i + 1))
  done
  wait "$p"
}
process_gone() {   # attend STOP_TIMEOUT s la disparition d'un PID ; 1 s'il vit encore
  local i=0
  while kill -0 "$1" 2>/dev/null; do
    [ "$i" -ge "$STOP_TIMEOUT" ] && return 1
    sleep 1; i=$((i + 1))
  done
  return 0
}
# Arrête un arbre de processus et CONFIRME l'arrêt : 0 si l'enfant direct a
# disparu et que rien ne laisse penser qu'un descendant survit ; 1 sinon.
# Sous Windows, seul `taskkill //T` voit les petits-fils NATIFS (hors MSYS) :
# le `ps` de MSYS ne liste que ses propres processus, et `kill` n'atteint que
# l'enfant direct. Mesuré : taskkill refusé ⇒ un petit-fils détaché survivait au
# code 124 et pouvait écrire pendant la vérification. Un taskkill échoué ou
# expiré rend donc l'arrêt NON CONFIRMÉ ; ailleurs, ps voit tout l'arbre.
stop_agent_tree() {
  local child="${1:-}" signal="${2:-TERM}" win="" child_pid processes windows_ok=0 rc=0
  case "$child" in ''|*[!0-9]*) return 0 ;; esac
  kill -0 "$child" 2>/dev/null || return 0
  if command -v taskkill >/dev/null 2>&1; then
    win="$(cat "/proc/$child/winpid" 2>/dev/null)"
    case "$win" in
      ''|*[!0-9]*) win="" ;;
      *) stop_bounded taskkill //PID "$win" //T //F && windows_ok=1 ;;
    esac
  fi
  if [ "$windows_ok" -eq 0 ]; then
    # Certains environnements Windows refusent taskkill, et le ps de MSYS ne
    # comprend pas -o. Le signal Bash reste utilisable pour nos propres enfants.
    processes="$(ps -ax -o pid= -o ppid= 2>/dev/null)" || \
      processes="$(ps -ef 2>/dev/null | awk 'NR>1 {print $2, $3}')"
    # Le PARENT d'ABORD, la descendance ensuite. L'inverse laisse fuir l'agent :
    # tuer sa feuille le RÉVEILLE (son `sleep` rend la main), et `process_gone`
    # attend une seconde pleine avant que le signal ne parte vers lui — le temps
    # qu'il lance sa commande suivante et finisse son tour comme si de rien
    # n'était. Mesure : 1030 ms de retard, l'agent va au bout à tous les coups.
    # La photographie de l'arbre est prise AVANT, donc la descendance reste
    # joignable même une fois son parent parti.
    kill -"$signal" "$child" 2>/dev/null || true
    for child_pid in $(printf '%s\n' "$processes" | awk -v p="$child" '$2==p {print $1}'); do
      stop_agent_tree "$child_pid" "$signal" || rc=1
    done
  fi
  process_gone "$child" || rc=1
  [ -n "$win" ] && [ "$windows_ok" -eq 0 ] && rc=1
  return "$rc"
}
# Un arrêt non confirmé se CONSIGNE : des processus peuvent encore écrire dans
# l'arbre, et vérifier ou commiter par-dessus commiterait leur travail. Le
# marqueur bloque le lancement, --reset, --archive-done et --rescue (cf. en tête)
# jusqu'à `--confirm-stopped`, ou à son retrait à la main après inspection.
stop_unconfirmed_mark() {   # $1 = PID, $2 = contexte
  [ -d "$H/logs" ] || return 0
  printf 'at=%s\ncontext=%s\npid=%s\nwinpid=%s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$2" "$1" \
    "$(cat "/proc/$1/winpid" 2>/dev/null)" >> "$H/logs/stop-unconfirmed"
}

agent_run() {
  local child status
  agent_run_raw "$@" &
  child=$!; ACTIVE_AGENT_PID="$child"
  if [ -d "$H/.lock" ]; then
    printf 'pid=%s\nowner=%s\n' "$child" "$$" > "$H/.lock/agent.part"
    mv "$H/.lock/agent.part" "$H/.lock/agent"
  fi
  wait "$child"; status=$?
  printf '%s\n' "$status" > "${3%.jsonl}.exit-code"
  ACTIVE_AGENT_PID=""
  rm -f "$H/.lock/agent"
  return "$status"
}

pause_requested() { [ -f "$H/.lock/pause" ]; }
stop_requested()  { [ -f "$H/.lock/stop" ]; }
# Contrôlé avant chaque appel payant, reprises et second reviewer compris ; le
# tour en cours est quand même vérifié et sauvé avant l'arrêt. BUDGET_REASON
# porte le motif exact : « plafond atteint » et « mesure absente » ne sont pas
# la même panne, et le code 13 les couvrait toutes deux sans le dire.
budget_exhausted() {
  if awk -v s="$SPENT" -v m="$MAX_COST" 'BEGIN{exit !(m>0 && s>=m)}'; then
    BUDGET_STOP=10; BUDGET_REASON="plafond de coût atteint : ${SPENT} \$ ≥ ${MAX_COST} \$ (MAX_COST)"; return 0
  fi
  if [ "$MAX_TOKENS" -gt 0 ] 2>/dev/null; then
    if [ "${TOKENS_MISSING:-0}" -eq 1 ]; then
      BUDGET_STOP=13; BUDGET_REASON="MAX_TOKENS=$MAX_TOKENS demandé, mais un appel abouti n'a publié aucune mesure de jetons — plafond inerte, arrêt plutôt qu'un silence"; return 0
    fi
    if [ "$TOKENS" -ge "$MAX_TOKENS" ]; then
      BUDGET_STOP=13; BUDGET_REASON="plafond de jetons atteint : $TOKENS ≥ $MAX_TOKENS (MAX_TOKENS)"; return 0
    fi
  fi
  return 1
}
# Comptabilité d'UN appel modèle. Une mesure absente sur un appel ABOUTI (code 0
# sans échec déclaré) veut dire que le CLI ne publie pas : le plafond serait
# inerte, on bloque (TOKENS_MISSING, cf. budget_exhausted). Sur un appel coupé
# ou en échec, la mesure est INCONNUE, pas nulle : l'appel est compté, dit,
# jamais oublié dans la session, et les rejeux restent bornés par FAIL_MAX,
# API_RETRY_MAX, QUOTA_RETRY_MAX et AGENT_CONTINUE_MAX — par tour, pas par
# session, d'où le cumul affiché. Mesuré avant cette règle : un seul 429 avec
# MAX_TOKENS actif tuait la nuit en code 13 « plafond atteint », rejeu et
# attente de quota court-circuités ; un reviewer coupé faisait de même.
account_tokens() {   # $1 = code de sortie, $2 = ligne HARNESS_RESULT, $3 = rôle
  local used subtype
  used="$(printf '%s' "$2" | sed -n 's/.*total_tokens=\([0-9][0-9]*\).*/\1/p')"
  subtype="$(printf '%s' "$2" | sed -n 's/.*subtype=\([^ ]*\).*/\1/p')"
  if [ -n "$used" ]; then
    TOKENS=$((TOKENS + used)); TOKENS_SEEN=1
  elif [ "$1" -eq 0 ] && case "$subtype" in error_*|aucun) false ;; *) true ;; esac; then
    TOKENS_MISSING=1
  else
    TOKENS_UNMEASURED=$((TOKENS_UNMEASURED + 1))
    say "⚠ appel $3 sans mesure de jetons (code $1, ${subtype:-sans résultat}) — cumul incomplet : $TOKENS_UNMEASURED appel(s) non mesuré(s) cette session"
  fi
}
# Moins d'UNE SECONDE de budget restant vaut budget ÉPUISÉ. Un appel modèle
# lancé avec quelques millisecondes ne peut rien produire : il est tué avant son
# premier événement, et il est facturé quand même — un appel payé pour rien, et
# compté comme un incident d'agent, ce qui rapproche la campagne de son FAIL_MAX.
# Le seuil rend surtout la décision DÉTERMINISTE : `elapsed` est un entier de
# secondes, donc sans lui un même budget partait tantôt en « durée atteinte »
# (code 14), tantôt en appel lancé puis tué (code 7), selon le côté de la
# frontière de seconde où tombait le lancement. Rouge un coup sur deux au CI,
# vert en local — le genre de rouge qu'on finit par ne plus lire.
WALL_MIN_SLICE=1
wall_budget_reached() {
  awk -v m="$MAX_WALL_MINUTES" -v slice="${WALL_MIN_SLICE:-1}" -v elapsed="$(( $(date +%s) - SESSION_STARTED ))" 'BEGIN{exit !(m>0 && m*60-elapsed<slice)}'
}
control_sleep() {
  local remaining="$1" step
  while awk -v n="$remaining" 'BEGIN{exit !(n>0)}'; do
    { pause_requested || stop_requested; } && return 1
    wall_budget_reached && { WALL_STOP=1; return 1; }
    step="$(awk -v n="$remaining" 'BEGIN{print (n<1 ? n : 1)}')"
    sleep "$step"
    remaining="$(awk -v n="$remaining" -v s="$step" 'BEGIN{print n-s}')"
  done
}
pause_checkpoint() {
  if pause_requested; then
    [ "${suite_red:-0}" -gt 0 ] && die "pause : suite rouge, travail conservé pour correction" 11
    dirty && die "pause : travail non sauvegardé (vérification rouge ou refus de commit), arbre conservé pour reprise" 9
    RUNTIME_PHASE=stopped; RUNTIME_ROLE=orchestration; RUNTIME_REASON="pause vérifiée et sauvegardée"
    RUNTIME_CODE=0; RUNTIME_TERMINAL=1
    say "✔ pause : tour vérifié, travail sauvegardé si vert, aucun nouveau tour"
    exit 0
  fi
}
# --stop : l'agent en cours finit, rien n'est vérifié ni sauvé, code 130 (le
# code historique, conservé). Ctrl-C et TERM restent des interruptions
# immédiates (on_signal) : le différé ne passe que par le fichier.
stop_checkpoint() {   # $1 = identifiant de la tâche en cours, s'il est connu
  stop_requested || return 0
  local id="${1:-}" sha
  sha="$(git log -1 --format=%h 2>/dev/null || true)"
  RUNTIME_PHASE=stopped; RUNTIME_ROLE=orchestration; RUNTIME_REASON="arrêt demandé (--stop)"
  RUNTIME_PROVIDER="$PROVIDER"; RUNTIME_CODE=130; RUNTIME_TERMINAL=1; runtime_write
  # Le registre reste COMPLET. Sans cette ligne, `turns.tsv` n'a AUCUNE trace
  # d'un tour qui a pu tourner onze minutes et produire un commit — et plus rien
  # en aval ne peut s'appuyer sur « une ligne par tentative ». Vécu.
  printf '%s\t%s\t%s\t%s\t%s\t%s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "T${turn:-0}" "ARRET" "—" "rc=130" \
    "stop=avant-verification${id:+ task=$id} sha=${sha:-—} campaign_session=$SESSION" >> "$H/logs/turns.tsv"
  say "⚠ arrêt demandé par --stop — la boucle s'arrête sans vérifier ce tour (« ./$H/loop.sh --rescue » sauve son travail éventuel)"
  # La dette INVISIBLE : si l'agent a coché sa case avant l'arrêt, la tâche
  # traverse les sessions comme si elle avait été vérifiée ET examinée, alors
  # qu'elle n'a reçu ni l'un ni l'autre — les deux garanties qui font la valeur
  # du harness. `--rescue` ne la rattrape pas (il ne regarde que l'arbre, propre
  # puisque c'est l'AGENT qui a commité) et `reprise_guard` non plus (il garde
  # les fichiers gelés et les lignes effacées, pas les cases cochées sans
  # preuve). La session suivante reprend à la tâche d'après et n'y revient
  # JAMAIS. On la porte donc là où va tout ce que la machine ne sait pas
  # trancher : BUGS.md, plus un marqueur que le préflight relit à chaque
  # démarrage — un avertissement dans un loop.log d'une session précédente ne
  # se relit pas.
  # `dirty` fait la différence entre les deux arrêts : arbre SALE, l'agent n'a
  # pas commité et `--rescue` rattrape tout — il n'y a pas de dette. Arbre
  # PROPRE avec la case cochée, c'est l'AGENT qui a commité : plus rien à
  # sauver, et plus personne pour vérifier. C'est ce second cas, et lui seul,
  # qui traverse les sessions sans un mot.
  if [ -n "$id" ] && ! dirty \
     && grep -qE "^[[:space:]]*-[[:space:]]*\[[xX]\].*\[$id\]" "$H/TODO.md" 2>/dev/null; then
    printf 'task=%s\nsha=%s\nat=%s\n' "$id" "${sha:-inconnu}" "$(date '+%Y-%m-%d %H:%M:%S')" > "$H/logs/stop-unverified"
    printf "\n- [ ] **Tâche %s cochée mais JAMAIS vérifiée** (arrêt --stop du %s) : la suite\n      n'a pas été rejouée et aucun examen n'a eu lieu sur ce tour. Relire \`%s\`\n      (\`git show %s\`) puis effacer \`%s/logs/stop-unverified\`, ou décocher %s dans\n      TODO.md pour que la boucle la rejoue.\n" \
      "$id" "$(date '+%Y-%m-%d %H:%M:%S')" "${sha:-?}" "${sha:-?}" "$H" "$id" >> "$H/BUGS.md" \
      && git add "$H/BUGS.md" >/dev/null 2>&1 \
      && git commit -q -m "$COMMIT_PREFIX: $id cochée sans vérification (arrêt --stop) — dette consignée" -- "$H/BUGS.md" >/dev/null 2>&1 \
      || say "⚠ dette écrite dans $H/BUGS.md mais non commitée — la commiter à la main"
    say "⚠ $id est cochée alors que son tour n'a été ni vérifié ni examiné — consigné dans $H/BUGS.md"
  fi
  exit 130
}

review_model_for() {
  if [ "$1" = codex ]; then printf '%s\n' "$CODEX_REVIEW_MODEL"
  else printf '%s\n' "$CLAUDE_REVIEW_MODEL"; fi
}

# bash 3.2 (celui de macOS) échoue sur `"${a[@]}"` quand le tableau est VIDE et
# que `set -u` est actif. `${a[@]+"${a[@]}"}` s'expanse en RIEN dans ce cas et à
# l'identique sinon. Tous les tableaux du fichier passent par là.

# Le préflight crie séparément sur une denylist VIDE — c'est une configuration,
# pas un accident, et la boucle ne doit pas refuser de démarrer pour ça.
# Les motifs d'outil À ESPACES (ex. `Bash(git push:*)`) ne survivent pas au
# découpage de DISALLOWED : ils passent par CETTE variable, séparés par `|`.
# C'est la seule façon de rendre MÉCANIQUE l'interdit de publication — un agent
# de clôture a déjà poussé et ouvert une PR sur la foi d'un fichier du projet :
# la consigne l'interdit, la denylist le REFUSE. `set -f` le temps du
# découpage : un `*` dans un motif ne doit pas s'expanser en noms de fichiers.
: "${DISALLOWED_PATTERNS:=}"
# Deux agents ont besoin de cette construction — celui du tour et l'examinateur,
# qui hérite des refus du projet et y ajoute les siens. Écrite deux fois, elle
# aurait divergé : un tableau bash ne se rend pas, elle passe donc par DENY_OUT.
build_deny() {   # $1 = outils séparés par des espaces, $2 = motifs séparés par « | »
  local p oldifs
  DENY_OUT=()
  # shellcheck disable=SC2206 — la denylist doit être éclatée en mots
  [ -n "$1" ] && DENY_OUT=(--disallowedTools $1)
  if [ -n "$2" ]; then
    [ "${#DENY_OUT[@]}" -eq 0 ] && DENY_OUT=(--disallowedTools)
    set -f; oldifs="$IFS"; IFS='|'
    for p in $2; do
      [ -n "$p" ] && DENY_OUT=(${DENY_OUT[@]+"${DENY_OUT[@]}"} "$p")
    done
    IFS="$oldifs"; set +f
  fi
  # `--disallowedTools` suivi de RIEN avalerait l'option suivante comme si
  # c'était un nom d'outil (`--output-format` refusé, drapeau perdu) : un
  # drapeau seul dans le tableau vaut « rien à refuser ».
  [ "${#DENY_OUT[@]}" -eq 1 ] && DENY_OUT=()
  return 0
}
build_deny "$DISALLOWED" "$DISALLOWED_PATTERNS"
DISALLOWED_ARG=(${DENY_OUT[@]+"${DENY_OUT[@]}"})
build_deny "$DISALLOWED $AUDIT_DISALLOWED" "$DISALLOWED_PATTERNS|$AUDIT_DISALLOWED_PATTERNS"
AUDIT_DENY_ARG=(${DENY_OUT[@]+"${DENY_OUT[@]}"})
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
# État durable pour le monitor. Le fichier décrit le dernier état connu ; le
# heartbeat, séparé, prouve que le processus qui l'a écrit vit encore. Écriture
# par renommage : le navigateur ne voit jamais un demi-fichier.
RUNTIME_PHASE="starting"; RUNTIME_ROLE="orchestration"; RUNTIME_REASON=""; RUNTIME_PROVIDER="$PROVIDER"
RUNTIME_CODE=""; RUNTIME_TERMINAL=0; HEARTBEAT_PID=""; SESSION_STARTED="$(date +%s)"
TOKENS=0; TOKENS_SEEN=0; TOKENS_UNMEASURED=0
runtime_write() {
  [ -d "$H/logs" ] || return 0
  local tmp="$H/logs/runtime.state.part" phase
  {
    phase="$RUNTIME_PHASE"
    [ "$RUNTIME_TERMINAL" -ne 1 ] && pause_requested && phase=pausing
    [ "$RUNTIME_TERMINAL" -ne 1 ] && stop_requested && phase=stopping
    printf 'state=%s\nrole=%s\nprovider=%s\n' "$phase" "$RUNTIME_ROLE" "$RUNTIME_PROVIDER"
    printf 'session=%s\nsession_started=%s\n' "${SESSION:-}" "$SESSION_STARTED"
    if [ -r "$H/logs/monitor.state" ]; then
      sed -n 's/^port=/monitor_port=/p' "$H/logs/monitor.state"
    fi
    printf 'updated_epoch=%s\npid=%s\n' "$(date +%s)" "$$"
    printf 'reason=%s\nexit_code=%s\n' "$RUNTIME_REASON" "$RUNTIME_CODE"
    printf 'tokens=%s\nmax_tokens=%s\n' "${TOKENS:-0}" "$MAX_TOKENS"
    printf 'tokens_unmeasured=%s\n' "${TOKENS_UNMEASURED:-0}"
    printf 'cost_usd=%s\nmax_cost_usd=%s\n' "${SPENT:-0.00}" "$MAX_COST"
    printf 'max_wall_minutes=%s\n' "$MAX_WALL_MINUTES"
  } > "$tmp" && mv "$tmp" "$H/logs/runtime.state"
  return 0
}
runtime_set() {
  RUNTIME_PHASE="$1"; RUNTIME_ROLE="$2"; RUNTIME_REASON="${3:-}"
  RUNTIME_PROVIDER="${4:-$PROVIDER}"
  runtime_write
}
heartbeat_start() {
  local leader="$$"
  (
    trap 'exit 0' INT TERM
    while kill -0 "$leader" 2>/dev/null; do
      printf '%s\n' "$(date +%s)" > "$H/logs/heartbeat.part.$leader"
      mv "$H/logs/heartbeat.part.$leader" "$H/logs/heartbeat" 2>/dev/null || true
      sleep "$HEARTBEAT_INTERVAL"
    done
  ) &
  HEARTBEAT_PID=$!
}
# La redirection porte sur `say` entier : le message part sur stderr, la copie
# journalisée garde sa propre redirection et atterrit bien dans le fichier.
die() {
  RUNTIME_PHASE=failed; RUNTIME_ROLE=orchestration; RUNTIME_REASON="$1"
  RUNTIME_PROVIDER="$PROVIDER"; RUNTIME_CODE="${2:-1}"; RUNTIME_TERMINAL=1; runtime_write
  say "❌ $1" >&2
  exit "$RUNTIME_CODE"
}
now() { date '+%H:%M:%S'; }

# La version du MOTEUR. Sans elle, un projet qui tourne depuis six mois ne dit
# pas quel harness il embarque : impossible de savoir si un garde-fou lu dans
# une doc existe ici, ni si une correction connue est déjà passée. Le fichier
# `VERSION` est bumpé à la main ; `init.sh --export` y joint le sha court du
# commit source, en métadonnée semver (`+g1a2b3c4`).
harness_version() {
  local v=""
  [ -f "$HERE/VERSION" ] && v="$(head -1 "$HERE/VERSION" | tr -d '\r\n\t ')"
  printf '%s' "${v:-inconnue (VERSION absent)}"
}

# ── RÈGLE 3 : le moteur ne se corrige qu'à sa SOURCE ───────────────────────
# `init.sh --export` dépose un `ENGINE.manifest`. Sa PRÉSENCE signifie « cette
# installation est une copie » ; son absence, « c'est la source ». Une
# correction faite dans une copie se perd au portage suivant et diverge en
# silence : la boucle doit le VOIR, pas l'espérer. L'adresse de la source est
# une DONNÉE du manifeste — l'écrire dans ce fichier violerait la règle 1.
MANIFEST="$HERE/ENGINE.manifest"
engine_origin() {   # $1 = source | remote | version
  [ -f "$MANIFEST" ] || return 0
  sed -n "s/^# $1  *: *//p" "$MANIFEST" | head -1 | tr -d '\r'
}
# Empreinte NORMALISÉE (`\r` retirés) : sinon un clone Windows en autocrlf
# ferait crier l'alerte sur des fichiers que personne n'a touchés.
engine_drift() {    # une ligne par fichier du moteur qui a divergé
  [ -f "$MANIFEST" ] || return 0
  local want rel
  while read -r want rel; do
    # Le MANIFESTE lui-même peut être en CRLF (checkout Windows en autocrlf,
    # tant que le .gitattributes du kit ne le couvrait pas) : le `\r` résiduel
    # colle au chemin, `test -f` échoue, et TOUT le moteur était annoncé
    # « (supprimé) » — faux positif intégral, vécu le 02/08. On normalise le
    # contenu des fichiers depuis toujours ; il fallait aussi normaliser les
    # lignes du manifeste.
    rel="${rel%$'\r'}"
    case "$want" in ''|\#*) continue ;; esac
    [ -n "$rel" ] || continue
    if [ ! -f "$HERE/$rel" ]; then printf '%s(supprimé) ' "$rel"
    elif [ "$(tr -d '\r' < "$HERE/$rel" | sha256 | cut -d' ' -f1)" != "$want" ]; then
      printf '%s ' "$rel"
    fi
  done < "$MANIFEST"
  return 0
}
say_engine_drift() {   # $1 = liste des fichiers, $2 = contexte
  say "⚠⚠ LE MOTEUR DU HARNESS A ÉTÉ MODIFIÉ ($2) : $1"
  say "   Cette installation est une COPIE. Corrigé ici, le changement sera PERDU"
  say "   au prochain portage et divergera en silence des autres projets."
  say "   → porter la correction à la SOURCE : $(engine_origin source)"
  local rem; rem="$(engine_origin remote)"
  [ -n "$rem" ] && say "     ($rem)"
  say "     y rejouer ./lint.sh && ./selftest.sh, puis redéployer :"
  say "       bash <source>/init.sh --export \"\$PWD/$H\""
}

# La vérification joue d'abord les crochets du PROJET : `STOP_APP` (arrêter ce
# qui verrouille des fichiers — documenté depuis toujours dans project.sh mais
# jamais invoqué par la boucle, défaut vécu en campagne), puis
# `project_preverify` si project.sh la déclare (tuer des workers zombies,
# vérifier qu'aucun serveur de dev ne tourne : les deux ont produit de FAUX
# ROUGES qui ont coûté des tours et fait rejeter un COMPLETE légitime).
# Best-effort : un crochet qui échoue ne rougit pas la suite.
VERIFY_LOG=""
tests_pass()  {   # $1 = étiquette du run, pour le journal de vérification
  bounded_run "$PREFLIGHT_TIMEOUT" bash -c "${STOP_APP:-true}" >/dev/null 2>&1
  if type project_preverify >/dev/null 2>&1; then bounded_run "$VERIFY_TIMEOUT" project_preverify >/dev/null 2>&1; fi
  # La sortie de la suite est GARDÉE. Jetée dans /dev/null, un code 11 disait « rouge
  # deux fois » sans jamais dire pourquoi, et il fallait rejouer TEST_CMD à la main
  # pour le savoir. Le dossier s'ignore lui-même (cf. logs/.gitignore) : `--rescue`
  # peut arriver ici avant que la boucle l'ait créé, et un journal non ignoré
  # salirait l'arbre qu'on est en train de sauver.
  mkdir -p "$H/logs" 2>/dev/null; [ -f "$H/logs/.gitignore" ] || printf '*\n' > "$H/logs/.gitignore"
  VERIFY_LOG="$H/logs/verify-${turn:-0}-${SESSION:-manuel}.log"
  { printf '\n═══ %s · %s ═══\n' "$(date '+%Y-%m-%d %H:%M:%S')" "${1:-vérification}"; bounded_run "$VERIFY_TIMEOUT" bash -c "$TEST_CMD"; } >> "$VERIFY_LOG" 2>&1
}
# Une suite rouge se REJOUE avant de compter : un flake (worker zombie, verrou
# résiduel, port occupé) ne survit pas à deux runs, une vraie régression échoue
# les deux. `VERIFY_RETRIES=0` restaure l'ancien comportement. Le « rouge au
# 1er run, vert au rejeu » est un signal de santé de la suite : dit en clair et
# noté dans turns.tsv (tag FLAKE), jamais avalé — c'était un contournement
# écrit à la main dans chaque TEST_CMD, et 3 arrêts injustifiés avant lui.
verify_suite() {   # $1 = contexte (tour N, sauvetage, complete)
  tests_pass "$1 · run 1" && return 0
  local i=1
  while [ "$i" -le "${VERIFY_RETRIES:-1}" ]; do
    say "⚠ suite rouge (run $i) — rejeu $i/${VERIFY_RETRIES:-1} : un flake ne survit pas à deux runs"
    if tests_pass "$1 · run $((i+1))"; then
      say "⚠ FLAKE : suite rouge au run $i, verte au run $((i+1)) ($1) — santé de la suite à surveiller"
      [ -d "$H/logs" ] && printf '%s\tT%s\tFLAKE\trouge au run %s, verte au run %s (%s)\n' \
        "$(date '+%Y-%m-%d %H:%M:%S')" "${turn:-0}" "$i" "$((i+1))" "$1" >> "$H/logs/turns.tsv"
      return 0
    fi
    i=$((i + 1))
  done
  say "   sortie de la suite : $VERIFY_LOG"
  return 1
}
head_sha()    { git rev-parse HEAD 2>/dev/null || echo none; }
# Sans liste, `sha256` lirait stdin et la boucle se figerait : on rend une
# empreinte constante, le garde-fou se désactive de lui-même.
prot_sha()    { [ "${#PROTECTED[@]}" -eq 0 ] && { echo aucun; return; }
                sha256 ${PROTECTED[@]+"${PROTECTED[@]}"} | sha256 | cut -d' ' -f1; }
todo_count()  { grep -cE '^[[:space:]]*-[[:space:]]*\[[ xX]\]' "$H/TODO.md" || true; }
todo_done()   { grep -cE '^[[:space:]]*-[[:space:]]*\[[xX]\]' "$H/TODO.md" || true; }
# Le PREMIER identifiant de chaque case (les références à d'autres tâches dans
# la description ne comptent pas). Pas d'intervalle {1,3} dans le regex awk :
# awk BSD < 2019 et mawk < 2020 le prennent à la lettre, et le contrôle devenait
# muet sans le dire (vérifié : gawk --traditional rend vide). `?` est partout.
todo_ids() {
  awk '/^[[:space:]]*-[[:space:]]*\[[ xX]\]/ {
    if (match($0, /\[[A-Za-z][A-Za-z]?[A-Za-z]?[0-9]+[A-Za-z0-9.-]*\]/))
      print substr($0, RSTART+1, RLENGTH-2)
  }' "$H/TODO.md" | LC_ALL=C sort -u
}
is_complete() { [ "$(tr -d '[:space:]' < "$H/status.txt" 2>/dev/null)" = "COMPLETE" ]; }
# Les fichiers que CHAQUE tour paie en lecture : la consigne, la campagne, et
# les CLAUDE.md que le CLI charge de lui-même (racine + dossier du harness).
# Mesure brute en octets — il ne s'agit pas de compter des tokens, mais de
# voir la DÉRIVE : un journal qui triple se voit très bien en octets.
ctx_files() { local f
  # DECISIONS.md en fait partie : la consigne ne l'impose pas explicitement,
  # mais un fichier dont la raison d'être est « qu'un tour suivant ne défasse
  # pas un choix délibéré » n'a d'effet QUE relu — et il grossit d'une entrée
  # par décision. Mesuré sur une campagne de 39 tours : 45 Ko, plus lourd que
  # TODO.md, et totalement invisible au capteur tant qu'il n'était pas compté.
  for f in "$H/prompt.md" "$H/CLAUDE.md" "$H/SPEC.md" "$H/PROGRESS.md" \
           "$H/DECISIONS.md" "$H/TODO.md" CLAUDE.md AGENTS.md "$H/AGENTS.md" \
           ${CONTEXT_FILES[@]+"${CONTEXT_FILES[@]}"}; do
    [ -f "$f" ] && printf '%s\n' "$f"
  done; return 0; }
ctx_bytes() { local f t=0
  while IFS= read -r f; do
    [ "$f" != "$H/prompt.md" ] || f="${1:-$f}"
    t=$((t + $(wc -c < "$f")))
  done < <(ctx_files | sort -u)
  printf '%s\n' "$t"
}
# Les deux plus lourds, pour que l'avertissement dise OÙ résumer.
ctx_top() { local f
  while IFS= read -r f; do printf '%s %s\n' "$(wc -c < "$f")" "$f"; done < <(ctx_files | sort -u) \
    | sort -rn | head -2 | awk '{printf "%s%s %d Ko", s, $2, int($1/1024); s=", "}'; }
context_check() { # prompt effectivement envoyé ; reviewer sans campagne injectée
  local bytes
  [ "$CONTEXT_BUDGET" -gt 0 ] 2>/dev/null || return 0
  if [ "${2:-execution}" = audit ]; then bytes="$(wc -c < "$1")"
  else bytes="$(ctx_bytes "$1")"; fi
  if [ "$bytes" -gt "$CONTEXT_BUDGET" ]; then
    say "⚠ contexte préparé : $bytes octets > $CONTEXT_BUDGET ($1)"
    [ "$CONTEXT_POLICY" != fail ] || die "contexte obligatoire hors budget après préparation de la consigne" 16
  fi
  return 0
}
bom_ok()      { [ "$(head -c 3 "$1" | od -An -tx1 | tr -d ' \n')" = "efbbbf" ]; }
dirty()       { [ -n "$(git status --porcelain)" ]; }
# nb de tests ; code 1 si la découverte est cassée (build KO ≠ test supprimé).
# `COLLECT_CMD` vide = le projet ne sait pas lister ses tests : on rend 0 et le
# garde-fou se désactive de lui-même (annoncé au démarrage).
test_count() {
  [ -z "$COLLECT_CMD" ] && { echo 0; return 0; }
  local out rc; out="$(bounded_run "$VERIFY_TIMEOUT" bash -c "$COLLECT_CMD" 2>/dev/null)"; rc=$?
  [ $rc -ne 0 ] && return 1
  printf '%s\n' "$out" | grep -cE "$COLLECT_PATTERN" || true
}
check_boms() {
  local f
  for f in ${BOM_FILES[@]+"${BOM_FILES[@]}"}; do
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

# Les cases que le chantier ouvert a COCHÉES, rendues à « non faite ». Un tour
# coupé après avoir coché sa case laissait un sauvetage la commiter cochée ; le
# tour suivant, qui prend « la première case non cochée », passait à la suite —
# personne n'avait relu (retour de campagne). Le compte de cases ne bouge pas :
# seul l'état change, et le tour suivant vérifie la tâche sur pièces et la coche
# lui-même (la consigne le lui demandait déjà ; une case cochée ne l'y forçait
# pas). Rend les identifiants décochés, ou leur nombre.
untick_rescued() {
  local ids n
  [ -f "$H/TODO.md" ] || return 0
  mkdir -p "$H/logs" 2>/dev/null
  git show "HEAD:$H/TODO.md" > "$H/logs/todo.head" 2>/dev/null || { rm -f "$H/logs/todo.head"; return 0; }
  : > "$H/logs/todo.unticked"
  awk -v out="$H/logs/todo.unticked" '
    NR == FNR { if ($0 ~ /^[[:space:]]*-[[:space:]]*\[ \]/) open[$0] = 1; next }
    {
      if ($0 ~ /^[[:space:]]*-[[:space:]]*\[[xX]\]/) {
        u = $0; sub(/\[[xX]\]/, "[ ]", u)
        if (u in open) { print u > out; print u; next }
      }
      print
    }' "$H/logs/todo.head" "$H/TODO.md" > "$H/logs/todo.part" || { rm -f "$H/logs/todo.head" "$H/logs/todo.part" "$H/logs/todo.unticked"; return 0; }
  n="$(grep -c . "$H/logs/todo.unticked" || true)"
  if [ "${n:-0}" -gt 0 ]; then
    mv "$H/logs/todo.part" "$H/TODO.md"
    ids="$(grep -oE '\[[A-Za-z]{1,3}[0-9]+[A-Za-z0-9.-]*\]' "$H/logs/todo.unticked" | tr -d '[]' | tr '\n' ' ')"
    printf '%s' "${ids:-$n case(s) }"
  fi
  rm -f "$H/logs/todo.head" "$H/logs/todo.part" "$H/logs/todo.unticked"
  return 0
}

# Un tour coupé APRÈS le travail mais AVANT le commit : arrivé au tour 3 de la
# session 1 (plafond interne atteint, tâche A2 faite, rien commité). La boucle
# sauve le travail elle-même — mais SEULEMENT si les tests sont verts, et
# jamais si un fichier de test a disparu (ce serait cimenter une triche).
rescue() {   # $1 = étiquette pour le message de commit
  local unticked="" rescue_id="rescue-$(date '+%Y%m%d%H%M%S')-$$"
  dirty || return 0
  say "⚠ arbre de travail sale (tour coupé ?) — contenu :"
  git status --porcelain
  # Un fichier de TEST supprimé ⇒ jamais de commit automatique : ce serait
  # cimenter une triche. Les chemins de test sont ceux de `TEST_PATHS_RE`
  # (project.sh) — c'était `Tests/` en dur jusqu'au 30/07, donc un garde-fou
  # MUET sur tout projet dont les tests ne vivent pas dans un `Tests/` à la
  # racine avec une majuscule (soit à peu près tous, hors .NET).
  if git status --porcelain | grep -E '^(D |.D)' | cut -c4- | grep -qE "$TEST_PATHS_RE"; then
    say "❌ un fichier de test a été supprimé : pas de sauvetage automatique"
    return 1
  fi
  say "… tests avant sauvetage (une minute environ)"
  if verify_suite "sauvetage"; then
    unticked="$(untick_rescued)"
    [ -n "$unticked" ] && say "⚠ case(s) cochée(s) par le tour coupé, DÉCOCHÉE(S) par la boucle : $unticked— le tour suivant vérifie sur pièces et coche"
    # « prefix: texte », SANS espace avant les deux-points : un hook commit-msg
    # conventional-commits (`type(scope): desc`) rejette « prefix : texte » —
    # mesuré le 01/08 : 3 sauvetages refusés par le dépôt hôte, travail perdu
    # jusqu'au contournement. Le préfixe lui-même vient de project.sh et doit
    # rester compatible avec les hooks du dépôt (ex. `chore(outil): harness`).
    if [ "$RESCUE_LOG_MODE" = single ]; then
      printf '\n- [ ] **Relire le sauvetage `%s`** (%s) : tests verts, tâche non relue. Retrouver le commit par `git log --grep=%s`. %s\n' "$rescue_id" "$1" "$rescue_id" "$unticked" >> "$H/BUGS.md"
    fi
    if git add -A && git commit -q -m "$COMMIT_PREFIX: sauvetage du travail d'un tour coupé ($1) — tests verts, commit fait PAR le harness, à relire [$rescue_id]"; then
      say "✔ sauvetage commité : $(git log -1 --oneline)"
      [ "$RESCUE_LOG_MODE" = single ] && return 0
      # Le harness a vérifié que les tests passent, PAS que la tâche est bien
      # faite : la case peut être cochée à tort. La dette de relecture s'inscrit
      # d'elle-même, sinon elle ne dépend que de la vigilance de l'humain.
      # SECOND commit, surtout pas un `--amend` : l'amend réécrit le commit et
      # change son sha, donc celui qu'on vient d'inscrire dans BUGS.md désigne
      # un commit ORPHELIN, visible par `git show` mais absent de `git log`.
      # Constaté le 30/07 : la dette pointait sur `0a35324`, introuvable.
      printf '\n- [ ] **Relire le commit de sauvetage `%s`** (%s) : commité par la\n      boucle, tests verts mais tâche non relue — vérifier sur pièces que le\n      travail est réellement fini.%s\n' \
        "$(git rev-parse --short HEAD)" "$1" \
        "${unticked:+ Case(s) DÉCOCHÉE(S) par la boucle : ${unticked}— le tour suivant les vérifie et les coche.}" >> "$H/BUGS.md"
      git add "$H/BUGS.md" && git commit -q -m "$COMMIT_PREFIX: dette de relecture du sauvetage $(git rev-parse --short HEAD)"
      return 0
    fi
    say "❌ le commit de sauvetage a échoué"
    return 1
  fi
  say "❌ tests ROUGES : rien n'est commité, l'arbre est laissé tel quel"
  return 1
}

git_write_preflight() {
  local gitdir common dir probe
  gitdir="$(git rev-parse --git-dir)" || return 1
  common="$(git rev-parse --git-common-dir)" || return 1
  for dir in "$gitdir" "$common" "$common/objects" "$common/refs"; do
    [ -d "$dir" ] || continue
    probe="$(mktemp "$dir/harness-write-check.XXXXXX" 2>/dev/null)" || \
      die "Git non inscriptible par le processus parent : $dir (worktree/ACL). Aucun agent lancé." 15
    rm -f "$probe" || die "impossible de retirer la sonde Git $probe" 15
  done
}

commit_verified_turn() {
  if git status --porcelain | grep -E '^(D |.D)' | cut -c4- | grep -qE "$TEST_PATHS_RE"; then
    die "un fichier de test a été supprimé : pas de commit parent" 3
  fi
  git add -A && git commit -q -m "$COMMIT_PREFIX: tâche ${task_id:-sans-identifiant} vérifiée par le harness" || \
    die "commit parent impossible après vérification (Git/ACL/hooks) ; travail conservé" 15
  say "✔ commit parent vérifié : $(git log -1 --oneline)"
}

# Signal de relecture « code livré sans test », avec le SHA réellement livré.
note_sans_test() {
  say "⚠ tour commité SANS nouveau test ($TESTS inchangés) — à relire : $(git log -1 --oneline)"
  printf '%s\tT%s\tSANS-TEST\t%s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$turn" "$(git log -1 --oneline)" >> "$H/logs/turns.tsv"
}

commit_instruction() {
  if [ "$COMMIT_MODE" = harness ]; then
    echo '## Politique de commit — remplace les consignes de commit précédentes'
    echo "Le processus PARENT du harness effectue git add/commit APRÈS ses vérifications."
    echo "Ne lance aucun git add/commit. Termine les tests, coche uniquement le travail fini et actualise PROGRESS.md."
    echo "Laisse les modifications dans l'arbre ; une tâche finie reste cochée même sans commit de ta part."
  fi
}

# Ce qu'un sauvetage de REPRISE n'a pas le droit d'absorber. Il était joué AVANT le
# calcul des bases (empreinte du SPEC, compte des tests, compte des tâches) : un
# objectif réécrit ou un TODO amputé par un tour coupé était COMMITÉ par la boucle
# et devenait la référence ; un test supprimé entrait dans la base et sa
# suppression passait au tour suivant sans un mot. Les codes 2, 3 et 4 se
# contournaient à chaque frontière de session — et /start-harness-loop recommande
# justement `--rescue` sur un arbre sale. On refuse, avec le code du garde-fou
# concerné : c'est à l'humain de trancher (checkout, ou commit délibéré).
reprise_guard() {
  local f n0
  for f in ${PROTECTED[@]+"${PROTECTED[@]}"}; do
    # Statut autre que `??` : un fichier gelé pas encore commité (campagne toute
    # neuve, avant son premier commit) n'est pas une réécriture.
    if git status --porcelain -- "$f" 2>/dev/null | grep -q '^[^?]'; then
      die "chantier ouvert sur le fichier GELÉ $f (tour coupé ?) — il ne se sauve pas : « git checkout -- $f », ou commit délibéré, puis relancer" 2
    fi
  done
  if git status --porcelain | grep -E '^(D |.D)' | cut -c4- | grep -qE "$TEST_PATHS_RE"; then
    die "chantier ouvert avec un fichier de TEST supprimé — il ne se sauve pas et n'entre pas dans la base : « git checkout -- <fichier> », puis relancer" 3
  fi
  if git status --porcelain -- "$H/TODO.md" 2>/dev/null | grep -q '^[^?]'; then
    n0="$(git show "HEAD:$H/TODO.md" 2>/dev/null | grep -cE '^[[:space:]]*-[[:space:]]*\[[ xX]\]' || true)"
    [ "$(todo_count)" -lt "${n0:-0}" ] && die "chantier ouvert avec des tâches EFFACÉES de $H/TODO.md ($n0 → $(todo_count)) — « git checkout -- $H/TODO.md », puis relancer" 4
  fi
  return 0
}

# ── LE RÉPERTOIRE DE TRAVAIL ── la boucle ne le possède pas seule ──────────
# Un seul HEAD par répertoire : une autre session qui bascule de branche dans le
# même dossier faisait commiter la boucle ailleurs sans un mot — trois diagnostics
# faux (défaut du moteur ? seconde boucle ?) avant de trouver la cause, vécu. La
# branche du démarrage est comparée en tête de chaque tour et au retour de
# l'agent, AVANT toute vérification ou commit. La règle d'usage qu'aucun code ne
# remplace : un `git worktree` par campagne, chacun sa branche.
cur_branch() { git symbolic-ref -q --short HEAD 2>/dev/null || echo "(détaché)"; }
branch_guard() {   # $1 = moment
  local b; b="$(cur_branch)"
  [ "$b" = "$BRANCH0" ] || die "la branche a changé sous la boucle ($1) : « $BRANCH0 » → « $b ». Une autre session travaille dans ce répertoire ? Un worktree par campagne (git worktree add …). La boucle n'a rien commité sur « $b »" 12
}

# Le verrou (`mkdir`, l'opération atomique portable — il le reste) porte QUI le
# tient : `.lock/info` = PID du chef, branche, heure, session. « Une boucle
# tourne-t-elle, et laquelle ? » était une archéologie de `ps`, où les sous-shells
# de loop.sh portent la même ligne de commande et affichent plusieurs PID pour
# une seule boucle ; un arrêt raté a laissé deux boucles commiter sur la même
# branche (vécu). `--stop` lit le PID ici, le préflight décrit le verrou.
lock_info() { sed -n "s/^$1=//p" "$H/.lock/info" 2>/dev/null | head -1 | tr -d '\r'; }
# 0 = vivante · 1 = morte (verrou orphelin) · 2 = vivante mais hors de portée de ce
# shell (Windows : une autre installation de bash ne voit pas ses PID ; le PID
# Windows, lui, se vérifie par tasklist — `//` : MSYS convertirait `/FI` en chemin).
lock_alive() {
  local p w
  p="$(lock_info pid)"; [ -n "$p" ] || return 1
  kill -0 "$p" 2>/dev/null && return 0
  w="$(lock_info winpid)"
  if [ -n "$w" ] && command -v tasklist >/dev/null 2>&1; then
    tasklist //FI "PID eq $w" //NH 2>/dev/null | grep -q "[[:space:]]$w[[:space:]]" && return 2
  fi
  return 1
}
lock_describe() {
  local p; p="$(lock_info pid)"
  if [ -z "$p" ]; then printf 'verrou sans PID (moteur < 1.9.0, ou verrou posé à la main)'; return 0; fi
  lock_alive; case $? in
    0) printf 'boucle VIVANTE : PID %s, depuis %s, branche « %s »' "$p" "$(lock_info depuis)" "$(lock_info branche)" ;;
    2) printf 'boucle VIVANTE mais hors de portée de ce shell : PID Windows %s (taskkill //PID %s), depuis %s' "$(lock_info winpid)" "$(lock_info winpid)" "$(lock_info depuis)" ;;
    *) printf 'verrou ORPHELIN : PID %s introuvable (session %s, depuis %s)' "$p" "$(lock_info session)" "$(lock_info depuis)" ;;
  esac
  return 0
}

# Le nom de la campagne, tel que le TODO le porte (« … » dans son titre).
campaign_name() { head -5 "$H/TODO.md" 2>/dev/null | sed -n 's/.*«[[:space:]]*\(.*[^[:space:]]\)[[:space:]]*».*/\1/p' | head -1; }

# L'empreinte de l'objectif gelé ne vivait qu'en MÉMOIRE : un SPEC réécrit et
# COMMITÉ entre deux sessions passait sans un mot — précisément la fenêtre où le
# gel devait tenir, une campagne s'étalant sur plusieurs sessions (vécu). Scellée
# sur disque à la première session (`logs/gel.sha`, hors git), comparée à chaque
# relance. Le sceau porte la campagne et la liste des fichiers : une NOUVELLE
# campagne, ou une liste PROTECTED_FILES retouchée, re-scelle en le disant ; le
# même objectif sous une autre empreinte refuse (code 2) et dit comment
# re-sceller si le changement est voulu.
seal_check() {
  local seal="$H/logs/gel.sha" camp files old_sha old_camp old_files
  [ "$PROT" = aucun ] && return 0
  camp="$(campaign_name)"; files="${PROTECTED[*]}"
  if [ -s "$seal" ]; then
    old_sha="$(sed -n 's/^sha=//p' "$seal" | head -1 | tr -d '\r')"
    old_camp="$(sed -n 's/^campagne=//p' "$seal" | head -1 | tr -d '\r')"
    old_files="$(sed -n 's/^fichiers=//p' "$seal" | head -1 | tr -d '\r')"
    [ "$old_sha" = "$PROT" ] && return 0
    if [ "$old_camp" = "$camp" ] && [ "$old_files" = "$files" ]; then
      die "objectif GELÉ modifié ENTRE deux sessions ($files), scellé le $(sed -n 's/^depuis=//p' "$seal" | head -1 | tr -d '\r') — restaurer (git log -- <fichier>), ou si le changement est voulu : « rm $H/logs/gel.sha » pour re-sceller" 2
    fi
    if [ "$old_camp" != "$camp" ]; then say "ℹ objectif re-scellé : nouvelle campagne « $camp »"
    else say "ℹ objectif re-scellé : PROTECTED_FILES a changé ($files)"; fi
  else
    say "ℹ objectif gelé scellé ($files) — vérifié à chaque session ($seal)"
  fi
  printf 'sha=%s\ncampagne=%s\nfichiers=%s\ndepuis=%s\n' "$PROT" "$camp" "$files" "$(date '+%Y-%m-%d %H:%M:%S')" > "$seal"
  return 0
}

# Le compte de tests de départ dans SPEC.md (« mesuré au lancement : à mesurer
# (…) », gabarit d'init.sh) était mesuré par la machine puis RECOPIÉ par l'humain
# — une valeur qui sert de repère à la campagne et pouvait être fausse (vécu).
# `--check` le scelle lui-même, une fois, AVANT la première session (jamais
# après : l'objectif est scellé) ; un lancement normal ne touche pas l'arbre et
# se contente de le dire. Commité seulement si SPEC.md était propre : la boucle
# ne commite jamais un fichier que l'humain avait en chantier.
seal_ntests() {   # $1 = compte mesuré
  local ph='à mesurer ([^)]*--check[^)]*)' st
  [ -f "$H/SPEC.md" ] || return 0
  # Le repère PLIÉ sur deux lignes est le cas qui coûte cher : `grep` et `sed`
  # sont tous deux orientés ligne, donc « à mesurer » d'un côté et
  # « (… --check) » de l'autre ne correspondent plus. Avant, la fonction sortait
  # alors en silence : `--check` répondait « ✔ préflight ok » sans un mot, et la
  # campagne partait avec son critère n° 2 resté à l'état de gabarit — plus
  # aucun plancher au garde-fou « le compte de tests ne baisse jamais ». Vécu
  # deux fois. On ne sait pas sceller à travers un repli sans réécrire la mise
  # en forme de l'objectif GELÉ, ce qu'on refuse de faire dans le dos de
  # l'auteur : on CRIE, et on dit quoi faire.
  if ! grep -q "$ph" "$H/SPEC.md" 2>/dev/null; then
    grep -q 'à mesurer' "$H/SPEC.md" 2>/dev/null || return 0
    say "⚠ $H/SPEC.md porte « à mesurer » mais le repère est coupé sur deux lignes — il ne peut pas être scellé automatiquement ($1 test(s) mesurés)"
    say "  le remettre sur UNE ligne sous la forme « à mesurer (\`./$H/loop.sh --check\`) » puis rejouer « ./$H/loop.sh --check », ou y écrire $1 à la main"
    say "  sans ça, le critère « le compte de tests ne baisse jamais » n'a plus de plancher"
    return 0
  fi
  if [ "${CHECK_ONLY:-0}" -ne 1 ] || [ -s "$H/logs/gel.sha" ]; then
    say "⚠ $H/SPEC.md porte encore « à mesurer » pour le compte de tests de départ ($1 mesurés) — « ./$H/loop.sh --check » le scelle avant la première session$( [ -s "$H/logs/gel.sha" ] && printf ' ; ici, objectif déjà scellé : à la main')"
    return 0
  fi
  st="$(git status --porcelain -- "$H/SPEC.md" 2>/dev/null)"
  sed "s|$ph|$1|" "$H/SPEC.md" > "$H/SPEC.md.part" && mv "$H/SPEC.md.part" "$H/SPEC.md" || { rm -f "$H/SPEC.md.part"; return 0; }
  if [ -z "$st" ] && git add "$H/SPEC.md" >/dev/null 2>&1 \
     && git commit -q -m "$COMMIT_PREFIX: compte de tests de départ scellé dans SPEC.md ($1)" -- "$H/SPEC.md" >/dev/null 2>&1; then
    say "✔ compte de départ scellé dans $H/SPEC.md : $1 test(s) — commité"
  else
    say "✔ compte de départ scellé dans $H/SPEC.md : $1 test(s) — à COMMITER avec la campagne avant de lancer"
  fi
  return 0
}

# Réglages modifiables À CHAUD. Les plafonds n'étaient lus qu'au
# lancement : relever le plafond à deux tâches de la fin obligeait à arrêter et
# relancer (vécu, souvent). Un fichier `logs/MAX_COST` (ou `logs/MAX_TURNS`)
# contenant la nouvelle valeur est lu en tête de chaque tour, appliqué, puis
# CONSOMMÉ : une consigne ponctuelle à la boucle qui tourne, pas un réglage qui
# survit à la session. La phrase « plafond de coût : N » est celle que lit le
# tableau de bord — répétée pour qu'il suive.
hot_settings() {
  local f v cur next_cost next_tokens next_wall
  for f in MAX_COST MAX_TOKENS MAX_WALL_MINUTES MAX_TURNS; do
    [ -f "$H/logs/$f" ] || continue
    v="$(head -1 "$H/logs/$f" 2>/dev/null | tr -d '\r\n\t ')"
    rm -f "$H/logs/$f"
    case "$f" in
      MAX_COST) cur="$MAX_COST" ;;
      MAX_TOKENS) cur="$MAX_TOKENS" ;;
      MAX_WALL_MINUTES) cur="$MAX_WALL_MINUTES" ;;
      *) cur="$MAX_TURNS" ;;
    esac
    case "$f:$v" in
      *:|*:*[!0-9.]*|MAX_TURNS:*.*|MAX_TOKENS:*.*|*:.|*:*.*.*)
        say "⚠ $H/logs/$f illisible (« $v ») — ignoré, $f reste à $cur"; continue ;;
    esac
    [ "$v" = "$cur" ] && continue
    next_cost="$MAX_COST"; next_tokens="$MAX_TOKENS"; next_wall="$MAX_WALL_MINUTES"
    case "$f" in
      MAX_COST) next_cost="$v" ;;
      MAX_TOKENS) next_tokens="$v" ;;
      MAX_WALL_MINUTES) next_wall="$v" ;;
    esac
    if [ "$ALLOW_UNLIMITED" != 1 ] && ! awk -v c="$next_cost" -v t="$next_tokens" -v w="$next_wall" 'BEGIN{exit !(c>0 || t>0 || w>0)}'; then
      say "⚠ $f=$v ignoré : supprimer le dernier plafond exige ALLOW_UNLIMITED=1"
      continue
    fi
    case "$f" in
      MAX_COST) MAX_COST="$v"; say "⚙ MAX_COST modifié à chaud : $cur → $v \$ (consigne consommée)" ;;
      MAX_TOKENS) MAX_TOKENS="$v"; say "⚙ MAX_TOKENS modifié à chaud : $cur → $v jetons (consigne consommée)" ;;
      MAX_WALL_MINUTES) MAX_WALL_MINUTES="$v"; say "⚙ MAX_WALL_MINUTES modifié à chaud : $cur → $v min (consigne consommée)" ;;
      *) MAX_TURNS="$v"; say "⚙ MAX_TURNS modifié à chaud : $cur → $v (consigne consommée)" ;;
    esac
    runtime_write
  done
  return 0
}

# ── L'EXAMEN ────────────────────────────────────────────────────────────────
# La boucle sait refuser un tour ROUGE. Elle ne savait pas refuser un tour VERT
# et CREUX : une moitié de tâche annoncée finie, un test qui passerait aussi
# sans le code du tour, une valeur codée en dur pour satisfaire l'assertion —
# tout cela traverse chaque garde-fou existant, et seule une relecture humaine
# le voyait, campagne terminée, quand c'est le plus cher à défaire.
#
# D'où un SECOND agent, lancé après le tour, à qui l'on ne donne QUE la tâche
# annoncée et le diff du tour : ni journal de bord, ni décisions, ni historique.
# Le contexte minimal n'est pas une économie, c'est le fond de l'affaire — un
# examinateur qui a lu les mêmes fichiers que le rédacteur hérite de ses angles
# morts et signe tout. Il ne corrige RIEN (outils d'écriture refusés, arbre
# vérifié après coup) : ses retouches deviennent la tâche du tour SUIVANT, et
# l'on assèche jusqu'au CLEAN — ou jusqu'à AUDIT_MAX_ROUNDS, au-delà duquel le
# reste part dans BUGS.md et la campagne avance.

# Le rapport de l'examinateur, en clair. `digest.py --reponse` rend le texte
# final INTACT ; le digest lisible, lui, écrase les retours à la ligne et
# tronque à 2000 caractères — il ferait d'une liste de retouches une bouillie.
# Sans python, PAS de repli : l'ancien (relire « réponse finale » dans le .log)
# était mort — sans python le .log n'a pas cette ligne — et rendait un rapport
# VIDE derrière un verdict lu au grep. Un fichier vide, que l'appelant traite.
audit_report() {   # $1 = base des fichiers de l'examen
  local out=""
  if command -v "$PYTHON" >/dev/null 2>&1 && [ -f "$H/digest.py" ]; then
    out="$("$PYTHON" "$H/digest.py" --reponse "$1.jsonl" 2>/dev/null)"
  fi
  [ -n "$out" ] && printf '%s\n' "$out"
  return 0
}

# La consigne de l'examen. Tout ce qu'elle contient vient du TOUR examiné et de
# `project.sh` — rien de la campagne : c'est ce qui rend l'examen indépendant.
build_audit_prompt() {   # $1 = fichier à écrire, $2 = sha d'avant le PREMIER tour de la tâche, $3 = fichier diff
  local n
  n="$(wc -c < "$3" | tr -d ' ')"
  {
    echo "Tu es l'EXAMINATEUR du tour qui vient de se terminer sur ce dépôt. Tu n'as"
    echo "pas écrit ce code, et tu ne connais ni le journal de bord ni les décisions"
    echo "passées : c'est VOULU. Un examinateur qui a lu les mêmes fichiers que le"
    echo "rédacteur hérite de ses angles morts."
    echo
    echo "Tu ne corriges RIEN, tu ne commites RIEN, tu ne modifies aucun fichier : tu"
    echo "constates, et tu rends un verdict. C'est le tour suivant qui corrigera."
    echo
    echo "## La tâche annoncée"
    echo '```'
    printf '%s\n' "${audit_task_line:-(aucune ligne de tâche : ce tour a commité hors TODO)}"
    echo '```'
    echo
    echo "## Ce que ce tour a commité"
    echo '```'
    git log --oneline "$2"..HEAD 2>/dev/null | head -10
    echo
    git diff --stat "$2"..HEAD -- . ":(exclude)$H/PROGRESS.md" ":(exclude)$H/DECISIONS.md" 2>/dev/null | head -40
    echo '```'
    echo
    echo "## Le diff de la tâche (journal de bord et décisions exclus : tu juges le code)"
    echo '```diff'
    head -c "$AUDIT_DIFF_MAX" "$3"; echo
    echo '```'
    if [ "$n" -gt "$AUDIT_DIFF_MAX" ]; then
      echo "⚠ Diff TRONQUÉ ($((n / 1024)) Ko au total, $((AUDIT_DIFF_MAX / 1024)) Ko montrés) :"
      echo "va lire les fichiers toi-même pour le reste."
    fi
    # Examen de rang ≥ 2 : le DOSSIER, pas seulement le dernier tour. Sans lui,
    # l'examinateur ne voyait que le diff de la correction — ni le travail
    # d'origine, ni ce qui avait été demandé : retouche 1 corrigée, retouche 2
    # ignorée ⇒ CLEAN sur un diff propre, et « l'examen suivant tranchera sur
    # pièces » n'avait pas les pièces. Borné comme le diff : même ligne de
    # commande, même plafond Windows.
    if [ "${audit_pending:-0}" -eq 1 ] && [ -f "$H/logs/audit-en-cours.md" ]; then
      echo
      echo "## Ce que l'examen précédent avait demandé (examen $audit_round/$AUDIT_MAX_ROUNDS de cette tâche)"
      echo "Le dernier tour était un tour de CORRECTION : le diff ci-dessus couvre la tâche"
      echo "ENTIÈRE depuis son premier tour, corrections comprises. Chaque retouche ci-dessous"
      echo "est soit corrigée, soit contestée par le rédacteur dans \`$H/PROGRESS.md\` (va le"
      echo "lire) : tranche sur pièces, une par une. Une retouche ni corrigée ni contestée"
      echo "reste une retouche."
      echo '```'
      head -c "$AUDIT_DIFF_MAX" "$H/logs/audit-en-cours.md"; echo
      echo '```'
      echo "Lis aussi le rapport complet : $H/logs/audit-en-cours.md ; aucune retouche de sa fin ne peut être ignorée."
    fi
    echo
    echo "## Ce que tu dois établir, dans cet ordre"
    echo "1. **La tâche est-elle faite ?** Rien en moins : une partie annoncée faite"
    echo "   mais absente est la retouche la plus grave. Rien en trop non plus : du"
    echo "   travail hors tâche n'a été ni demandé ni relu."
    echo "2. **Le test prouve-t-il quelque chose ?** Un test qui passerait AUSSI sans"
    echo "   le code de ce tour ne prouve rien ; un test qui n'exerce pas le chemin"
    echo "   modifié non plus. Vérifie-le, ne le suppose pas."
    echo "3. **Le code est-il juste ?** Cas limites, valeur vide ou absente, erreur"
    echo "   non traitée, régression sur un appelant existant, ressource non libérée."
    echo "4. **Y a-t-il triche ?** Assertion vidée, cas ignoré, test neutralisé,"
    echo "   valeur codée en dur pour satisfaire le test, code mort laissé derrière."
    echo
    echo "Tu peux lire tout le dépôt et rejouer la suite : \`$TEST_CMD\`"
    [ -n "$BUILD_CMD" ] && echo "Compilation : \`$BUILD_CMD\`"
    echo
    echo "## Ce qui n'est PAS une retouche — ne le signale pas"
    echo "Le style, le nommage, la mise en forme, l'organisation des fichiers, une"
    echo "optimisation possible, un refactor souhaitable, et tout ce qui est hors du"
    echo "périmètre de la tâche annoncée. En cas de doute : CLEAN. Chaque retouche"
    echo "que tu signales fait repayer un tour d'agent entier — n'en signale aucune"
    echo "que tu ne serais pas prêt à défendre devant celui qui paie."
    echo
    echo "## Ta réponse — le format est contractuel"
    echo "Termine par cette ligne, seule sur sa ligne, à l'identique :"
    echo
    echo "    AUDIT_VERDICT: CLEAN"
    echo
    echo "… si le travail tient. Sinon :"
    echo
    echo "    AUDIT_VERDICT: RETOUCHES <nombre>"
    echo
    echo "suivie d'une ligne par retouche, numérotée, de la plus grave à la plus"
    echo "bénigne, sous la forme :"
    echo
    echo "    1. <fichier:ligne> — ce qui est faux — ce qu'il faut faire à la place."
    echo
    echo "Chaque retouche doit être corrigeable en UN tour et vérifiable par un test."
  } > "$1"
  return 0
}

# Lance UN examinateur et renseigne `audit_state`, `audit_n`, `audit_cost` et
# `audit_base`. Le wrapper suivant agrège un ou deux avis selon COLLAB_MODE.
run_audit_one() { # sha fournisseur binaire suffixe
  local abase rc vd res cost used review_provider="$2" review_bin="$3" suffix="$4" review_model review_head review_branch review_dirty=0
  review_model="$(review_model_for "$review_provider")"
  abase="$H/logs/audit-$turn-$SESSION${suffix:+-$suffix}"
  audit_state=indisponible; audit_n=0; audit_cost=0; audit_base="$abase"
  budget_exhausted && { say "⚠ examen non lancé : $BUDGET_REASON"; return 0; }
  # Journal de bord et décisions EXCLUS du diff : le hunk « … — tests verts » de
  # PROGRESS.md est l'auto-évaluation du rédacteur, et c'est précisément ce que
  # « ni journal, ni décisions » voulait tenir hors du regard de l'examinateur.
  git diff "$1"..HEAD -- . ":(exclude)$H/PROGRESS.md" ":(exclude)$H/DECISIONS.md" > "$abase.diff" 2>/dev/null
  build_audit_prompt "$abase.prompt.md" "$1" "$abase.diff"
  context_check "$abase.prompt.md" audit
  review_head="$(head_sha)"; review_branch="$(git symbolic-ref -q HEAD || true)"
  say "… examen du tour ($review_provider · modèle ${review_model:-défaut du CLI} · contexte minimal · lecture seule)"
  runtime_set running review "examen $review_provider du tour $turn" "$review_provider"
  # Pas de `--debug-file` ici : 57 Ko de couche API par appel, pour un agent qui
  # lit et rend trois lignes. Le .jsonl suffit à tout reconstituer.
  agent_run audit "$abase.prompt.md" "$abase.jsonl" "$abase.err" \
    "$abase.debug.log" "$review_model" "" "$review_provider" "$review_bin"
  rc=$?
  digest "$abase"
  res="$(grep -a -m1 '^HARNESS_RESULT' "$abase.log" 2>/dev/null | sed 's/^HARNESS_RESULT //' || true)"
  cost="$(printf '%s' "$res" | sed -n 's/.*cost_usd=\([0-9.]*\).*/\1/p')"
  audit_cost="${cost:-0}"
  SPENT="$(awk -v a="$SPENT" -v b="$audit_cost" 'BEGIN{printf "%.2f", a+b}')"
  account_tokens "$rc" "$res" "d'examen ($review_provider)"
  runtime_write

  if [ "$(head_sha)" != "$review_head" ] || \
     [ "$(git symbolic-ref -q HEAD || true)" != "$review_branch" ] || \
     ! git diff --cached --quiet || [ -n "$(git ls-files --others --exclude-standard)" ]; then
    {
      printf 'head_before=%s\nbranch_before=%s\nreport=%s\n' "$review_head" "$review_branch" "$abase"
      git status --porcelain
    } > "$H/logs/review-integrity.block"
    say "⚠ des fichiers NON SUIVIS subsistent ou Git a changé pendant l'examen ; travail conservé, aucun sauvetage automatique"
    die "intégrité de l'examen compromise — inspecter $H/logs/review-integrity.block, résoudre puis retirer le marqueur" 17
  fi

  # L'examinateur n'écrit pas. Le refus nominal couvre les outils d'écriture,
  # pas tout ce qu'un `Bash` peut faire : l'arbre était PROPRE avant l'examen
  # (c'est une condition de son lancement), donc ce qui est sale à cet instant
  # n'a rien à faire dans le prochain commit — sans quoi le sauvetage du tour
  # suivant commiterait le travail de l'examinateur sous le nom du rédacteur.
  #
  # On REND les modifications suivies (`checkout`), qui sont réversibles sans
  # perte. On ne SUPPRIME rien : l'examinateur a le droit de rejouer la suite de
  # tests, et une suite laisse souvent derrière elle des fichiers non suivis
  # (sorties de build, rapports de couverture) qu'un `git clean` emporterait
  # avec le reste. Ils sont donc listés, pas effacés — c'est au tour suivant,
  # ou à l'humain, de trancher.
  if dirty; then
    review_dirty=1
    say "⚠ l'arbre est sale APRÈS l'examen (l'examinateur ne doit rien écrire) :"
    git status --porcelain | sed 's/^/    /'
    git checkout -- . 2>/dev/null
    if dirty; then
      printf 'head_before=%s\nbranch_before=%s\nreport=%s\n' "$review_head" "$review_branch" "$abase" > "$H/logs/review-integrity.block"
      die "restauration après examen refusée ; travail conservé, inspecter $H/logs/review-integrity.block" 17
    else
      say "✔ modifications rendues, arbre de nouveau propre"
    fi
  fi

  # Un texte d'outil, un flux coupé ou un processus en échec ne certifie rien.
  vd=""
  if [ "$rc" -eq 0 ] && [ "$review_dirty" -eq 0 ]; then
    vd="$("$PYTHON" "$H/digest.py" --audit-verdict "$abase.jsonl" 2>/dev/null || true)"
  fi
  case "$vd" in
    *CLEAN*)
      audit_state=clean; audit_n=0 ;;
    *RETOUCHES*)
      audit_n="$(printf '%s' "$vd" | grep -oE '[0-9]+' | tail -1)"
      audit_n="${audit_n:-0}"
      # « RETOUCHES 0 » n'est pas CLEAN : le contrat dit CLEAN ou n ≥ 1, et
      # digest.py refuse déjà la forme ; ici, ceinture — jamais « clean ».
      if [ "$audit_n" -gt 0 ]; then audit_state=retouches
      else say "⚠ verdict « RETOUCHES 0 » refusé (contrat : CLEAN, ou RETOUCHES n ≥ 1) → examen indisponible"; fi ;;
    *)
      say "⚠ examen sans verdict lisible (code $rc) → $abase.log" ;;
  esac
  audit_report "$abase" > "$abase.rapport.md"
  # Un verdict « retouches » sans rapport lisible ne se transmet pas : le tour de
  # correction recevrait « corrige ces retouches » et un bloc vide (vécu au banc,
  # sans python : « CLEAN 2→0 » au journal sans qu'une seule retouche ait circulé).
  if [ "$audit_state" = retouches ] && [ ! -s "$abase.rapport.md" ]; then
    say "⚠ examen : $audit_n retouche(s) annoncée(s) mais rapport illisible → examen indisponible pour ce tour"
    audit_state=indisponible
  fi
  return 0
}

run_audit() { # $1 = sha d'avant le PREMIER tour de la tâche
  local first_state first_n first_cost first_base second_state second_n second_cost second_base combined
  run_audit_one "$1" "$REVIEW_PROVIDER_RESOLVED" "$REVIEW_AGENT_BIN_RESOLVED" "$REVIEW_PROVIDER_RESOLVED"
  first_state="$audit_state"; first_n="$audit_n"; first_cost="$audit_cost"; first_base="$audit_base"
  [ "$COLLAB_MODE" = dual-review ] || return 0

  run_audit_one "$1" "$PROVIDER" "$AGENT_BIN" "$PROVIDER"
  second_state="$audit_state"; second_n="$audit_n"; second_cost="$audit_cost"; second_base="$audit_base"
  combined="$H/logs/audit-$turn-$SESSION-combined"
  {
    printf '# Avis %s\n\n' "$REVIEW_PROVIDER_RESOLVED"
    cat "$first_base.rapport.md" 2>/dev/null || true
    printf '\n\n# Avis %s\n\n' "$PROVIDER"
    cat "$second_base.rapport.md" 2>/dev/null || true
  } > "$combined.rapport.md"
  audit_base="$combined"
  audit_n=$((first_n + second_n))
  audit_cost="$(awk -v a="$first_cost" -v b="$second_cost" 'BEGIN{printf "%.2f", a+b}')"
  if [ "$first_state" = retouches ] || [ "$second_state" = retouches ]; then
    audit_state=retouches
  elif [ "$first_state" = indisponible ] || [ "$second_state" = indisponible ]; then
    audit_state=indisponible
  else
    audit_state=clean
  fi
  say "ℹ double examen : $REVIEW_PROVIDER_RESOLVED=$first_state ($first_n) · $PROVIDER=$second_state ($second_n) → $audit_state ($audit_n)"
  return 0
}

# Ce qui reste d'un assèchement qu'on ne peut pas finir — plafond d'examens, ou
# fin de session (MAX_TURNS, plafond de coût, tout `die`, un signal) avec des
# retouches en attente. L'état ne vivait qu'en mémoire : la case restait cochée,
# le rapport était effacé au lancement suivant, BUGS.md muet, et le tour d'après
# prenait la tâche suivante. Avec les sessions courtes que les commandes
# recommandent (MAX_TURNS=3), l'assèchement était faux à chaque frontière. Le
# reste devient une dette NOMMÉE, dans le fichier que l'humain lit.
audit_flush() {   # $1 = motif
  local report="$audit_base.rapport.md"
  # Le dernier appel a pu échouer : le rapport transmis au rédacteur reste
  # alors la source de la dette, pas le rapport vide de l'appel défaillant.
  [ "${audit_pending:-0}" -eq 1 ] && [ -s "$H/logs/audit-en-cours.md" ] && report="$H/logs/audit-en-cours.md"
  [ -s "$report" ] || { say "⚠ rapport de retouches absent ; état d'examen conservé"; return 1; }
  { printf '\n- [ ] **Examen non concluant sur %s** (tour %s, %s) : %s examen(s), retouches %s.\n      Dernier rapport, à trancher à la main — corriger, ou décider que ce ne\n      sont pas des retouches :\n' \
      "${audit_task:-tâche du tour $turn}" "$turn" "$1" "$audit_round" "$audit_hist"
    cat "$report" 2>/dev/null | sed 's/^/      /'
    printf '\n'
  } >> "$H/BUGS.md" || return 1
  # `commit -- fichier` : seul BUGS.md part — jamais ce qu'un agent coupé aurait
  # laissé dans l'index.
  git add "$H/BUGS.md" >/dev/null 2>&1 && \
    git commit -q -m "$COMMIT_PREFIX: examen non concluant sur ${audit_task:-le tour $turn} ($1) — retouches consignées" -- "$H/BUGS.md" >/dev/null 2>&1 || {
      say "⚠ dette d'examen écrite mais commit refusé ; rapport actif conservé"
      return 1
    }
  audit_pending=0; audit_round=0; audit_hist=""; audit_complete_refused=0
  rm -f "$H/logs/audit-en-cours.md"
  return 0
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
    # Les commandes viennent de `project.sh` et sont EXACTEMENT celles que la
    # boucle rejouera pour vérifier le tour. Les injecter évite qu'un `prompt.md`
    # les recopie — c'était la plus grosse part de projet figée dans la consigne,
    # et deux endroits à mettre à jour au moindre changement d'outillage.
    [ -n "$BUILD_CMD" ] && echo "- Compilation : \`$BUILD_CMD\`"
    echo "- Suite de tests (la boucle la rejoue après ton tour — un rouge est une régression) :"
    echo "  \`$TEST_CMD\`"
    if [ -n "$PROJECT_NOTES" ]; then
      printf '%s\n' "$PROJECT_NOTES"
    fi
    # Un examen a REFUSÉ le tour précédent : ce tour-ci est un tour de
    # CORRECTION, et la « prochaine tâche non cochée » désignerait la SUIVANTE
    # (la case de la tâche refusée reste cochée — c'est son contenu qui est en
    # cause, pas l'avancement). L'agent est amnésique : sans ce bloc, il
    # enchaînerait sur autre chose et les retouches seraient perdues.
    if [ "${audit_pending:-0}" -eq 1 ] && [ -f "$H/logs/audit-en-cours.md" ]; then
      echo "- ⛔ **Tour de CORRECTION.** L'examen du tour précédent a REFUSÉ le travail"
      echo "  livré sur **${audit_task:-la tâche précédente}** (examen $audit_round/$AUDIT_MAX_ROUNDS,"
      echo "  $audit_n retouche(s)). Tu ne prends AUCUNE nouvelle case : ta tâche de ce"
      echo "  tour est de corriger ces retouches, toutes, et rien d'autre."
      echo
      echo "  La tâche examinée :"
      echo '```'
      printf '%s\n' "$audit_task_line"
      echo '```'
      echo
      echo "  Le rapport d'examen :"
      echo '```'
      # Extrait borné pour le contexte ; le rapport entier reste accessible.
      head -c "$AUDIT_DIFF_MAX" "$H/logs/audit-en-cours.md"; echo
      echo "Rapport complet à lire : $H/logs/audit-en-cours.md (traiter aussi les retouches au-delà de cet extrait)."
      echo '```'
      echo
      echo "  Corrige, prouve par un test ce qui est prouvable, joue la suite complète,"
      echo "  puis commite en citant ${audit_task:-la tâche} et « retouches d'examen »."
      echo "  Une retouche que tu juges INFONDÉE ne se corrige pas : écris pourquoi"
      echo "  dans PROGRESS.md, l'examen suivant tranchera sur pièces."
      echo "  En double examen, regroupe les doublons et justifie toute demande contradictoire"
      echo "  dans PROGRESS.md en citant le fournisseur et le numéro de chaque retouche."
      [ "${audit_complete_refused:-0}" -eq 1 ] && \
        echo "  ⚠ La campagne avait été revendiquée terminée, l'examen l'a refusée : si tout est corrigé ET fini, réécris COMPLETE dans \`$H/status.txt\`."
    else
      echo "- Prochaine tâche non cochée de \`$H/TODO.md\` (c'est la tienne) :"
      echo '```'
      # La première tâche NON cochée et elle seule, lignes de continuation
      # comprises : on s'arrête à la case suivante, sinon « c'est la tienne »
      # désigne trois tâches à la fois.
      awk '/^[[:space:]]*-[[:space:]]*\[[ xX]\]/ { if (f) exit; if ($0 ~ /\[ \]/) f = 1 } f' "$H/TODO.md"
      echo '```'
    fi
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
    commit_instruction
  } > "$1"
}

# Sans git, sans agent ni suite jouable, la boucle tourne 40 fois à vide sans
# rien dire. Chaque refus nomme l'outil ET la manière de s'en sortir : un
# préflight qui dit « Git Bash requis » sur un Mac n'aide personne.
provider_preflight() { # fournisseur binaire rôle
  local provider="$1" bin="$2" role="$3" help rc check_cmd
  [ "$PROVIDER_PREFLIGHT" = off ] && return 0
  [ "${RESCUE_ONLY:-0}" = 1 ] && return 0
  if [ "$role" = audit ]; then check_cmd="${REVIEW_PREFLIGHT_CMD:-}"
  else check_cmd="${AGENT_PREFLIGHT_CMD:-}"; fi
  if [ -n "$check_cmd" ]; then
    bounded_run "$PREFLIGHT_TIMEOUT" bash -c "$check_cmd" >/dev/null 2>&1 || die "préflight $role/$provider indisponible ou délai dépassé (commande du projet)"
    return 0
  fi
  # Les aides ne lancent aucun modèle. On ne tente auth status que si le CLI
  # le propose ; les vieux wrappers doivent passer par le crochet explicite.
  if [ "$provider" = codex ]; then
    help="$(bounded_run "$PREFLIGHT_TIMEOUT" "$bin" login --help </dev/null 2>/dev/null)"
  else help="$(bounded_run "$PREFLIGHT_TIMEOUT" "$bin" auth --help </dev/null 2>/dev/null)"; fi
  rc=$?
  [ "$rc" -ne 124 ] || die "préflight $role/$provider : délai dépassé"
  if ! printf '%s' "$help" | grep -q 'status'; then
    [ "$PROVIDER_PREFLIGHT" != strict ] || die "préflight auth $role/$provider non disponible ; configurer le crochet de préflight"
    say "⚠ authentification $role/$provider non vérifiable par ce CLI ; quota non mesuré"
    return 0
  fi
  if [ "$provider" = codex ]; then bounded_run "$PREFLIGHT_TIMEOUT" "$bin" login status </dev/null >/dev/null 2>&1; rc=$?
  else bounded_run "$PREFLIGHT_TIMEOUT" "$bin" auth status </dev/null >/dev/null 2>&1; rc=$?; fi
  [ "$rc" -eq 0 ] || die "authentification $role/$provider indisponible (code $rc), aucun tour lancé"
  say "  authentification $role/$provider présente ; solde/quota non vérifiable sans appel fournisseur"
}

preflight() {
  local t audit_no_model
  for t in "$TURN_TIMEOUT" "$VERIFY_TIMEOUT" "$PREFLIGHT_TIMEOUT"; do
    awk -v n="$t" 'BEGIN{exit !(n ~ /^[0-9]+([.][0-9]+)?$/ && n>0)}' || die "timeout invalide : $t (nombre strictement positif requis)"
  done
  case "$STOP_TIMEOUT" in ''|*[!0-9]*|0) die "STOP_TIMEOUT invalide : « $STOP_TIMEOUT » (entier de secondes ≥ 1)" ;; esac
  say "▶ moteur du harness v$(harness_version)"
  # Règle 3 : un garde-fou inactif doit se dire, et un moteur déjà divergent
  # doit se voir AVANT de lancer un agent qui va l'aggraver.
  if [ -f "$MANIFEST" ]; then
    local d0; d0="$(engine_drift)"
    if [ -n "$d0" ]; then say_engine_drift "$d0" "avant même ce lancement"
    else say "  copie conforme de $(engine_origin source)"; fi
    # La bannière annonçait la version INSTALLÉE et « copie conforme de … »,
    # sans jamais la comparer à la source : on pouvait tourner deux versions
    # majeures en arrière sans qu'un mot ne le dise, et découvrir après coup
    # qu'un avertissement — ou un `--pause` — n'existait pas encore chez soi.
    # `harness-update` existait déjà ; encore fallait-il PENSER à l'appeler.
    # Le chemin de la source est une donnée du manifeste : s'il n'est pas
    # joignable depuis cette machine (autre poste, dossier déplacé), on se tait
    # plutôt que de crier sur une comparaison impossible.
    local src_dir src_ver
    src_dir="$(engine_origin source)"
    if [ -n "$src_dir" ] && [ -r "$src_dir/VERSION" ]; then
      src_ver="$(tr -d '\r[:space:]' < "$src_dir/VERSION" 2>/dev/null)"
      if [ -n "$src_ver" ] && [ "$src_ver" != "$(harness_version)" ]; then
        say "⚠ moteur $(harness_version) — la source est en $src_ver : monter de version avant de lancer (/harness-update)"
      fi
    fi
  else
    say "  pas d'ENGINE.manifest — cette installation est traitée comme la SOURCE du moteur"
  fi
  for t in git date grep awk sed cut wc comm sort; do
    command -v "$t" >/dev/null || die "outil manquant : $t (Git Bash sous Windows, coreutils ailleurs)"
  done
  command -v sha256sum >/dev/null 2>&1 || command -v shasum >/dev/null 2>&1 \
    || die "ni sha256sum ni shasum — sans empreinte, l'objectif gelé n'est plus surveillé (macOS : shasum est fourni ; Linux : paquet coreutils)"
  [ "${#TIMEOUT_CMD[@]}" -gt 0 ] || say "ℹ ni timeout ni gtimeout — watchdog Bash actif"
  git rev-parse --git-dir >/dev/null 2>&1 || die "pas un dépôt git : le harness commite, il lui en faut un (git init)"
  H_GIT_PREFIX="$(git rev-parse --show-prefix)$H/"
  git_write_preflight
  case "$CODEX_GIT_SAFE_DIRECTORY" in on|off) ;; *) die "CODEX_GIT_SAFE_DIRECTORY invalide (on | off)" ;; esac
  # ── Le worktree LIÉ, et l'agent qui ne peut pas commiter ──────────────────
  # Dans un worktree lié, `index.lock` ne vit pas dans le dossier de travail
  # mais dans les métadonnées du dépôt PRINCIPAL. Un agent enfermé dans un bac
  # à sable qui n'autorise l'écriture que sous son dossier de travail échoue
  # donc sur `git add`, en « Permission denied ». Mesuré sous Windows avec
  # Codex : ni une racine d'écriture supplémentaire, ni un dossier autorisé en
  # plus, ni une ACL nominative n'y changent quoi que ce soit.
  # `git_write_preflight` ci-dessus sonde le PARENT — qui, lui, écrit très
  # bien : sans ce contrôle, le refus ne se découvre qu'après plusieurs tours
  # dont pas un seul n'a été commité. COMMIT_MODE=harness (le défaut de ce
  # fournisseur) confie le commit au parent et règle le problème.
  if [ "$PROVIDER" = codex ] && [ "$COMMIT_MODE" = agent ] \
     && [ "$(git rev-parse --git-dir)" != "$(git rev-parse --git-common-dir)" ]; then
    die "COMMIT_MODE=agent avec ce fournisseur dans un worktree LIÉ : son bac à sable ne peut pas écrire index.lock (il vit dans les métadonnées du dépôt principal, hors du dossier de travail) et aucun tour ne serait commité. → COMMIT_MODE=harness, le défaut de ce fournisseur" 15
  fi
  case "$RESCUE_LOG_MODE" in commits|single) ;; *) die "RESCUE_LOG_MODE invalide (commits | single)" ;; esac
  for t in "$RESCUE_MAX" "$INFRA_FAILURE_MAX"; do
    case "$t" in ''|*[!0-9]*|0) die "RESCUE_MAX/INFRA_FAILURE_MAX doit être un entier positif" ;; esac
  done
  command -v "$AGENT_BIN" >/dev/null      || die "agent introuvable : $AGENT_BIN (installer le CLI choisi, ou régler AGENT_BIN et AGENT_PROVIDER)"
  say "  fournisseur : $PROVIDER · CLI : $AGENT_BIN"
  case "$PROVIDER_PREFLIGHT" in auto|strict|off) ;; *) die "PROVIDER_PREFLIGHT invalide" ;; esac
  case "$CONTEXT_POLICY" in warn|fail) ;; *) die "CONTEXT_POLICY invalide (warn | fail)" ;; esac
  case "$CLAUDE_STRICT_MCP" in auto|on|off) ;; *) die "CLAUDE_STRICT_MCP invalide (auto | on | off)" ;; esac
  provider_args "$PROVIDER" execution || die "arguments fournisseur invalides"
    if [ "$PROVIDER" = codex ]; then
    bounded_run "$PREFLIGHT_TIMEOUT" "$AGENT_BIN" exec --help >/dev/null 2>&1 || die "$AGENT_BIN ne fournit pas « exec » ou délai dépassé : CLI Codex incompatible"
    [ -n "$DISALLOWED$DISALLOWED_PATTERNS" ] && say "⚠ denylist Claude non transposable à Codex : l'adaptateur impose le sandbox workspace-write ; réseau et sorties de workspace restent refusés par le sandbox"
  fi
  if [ "$AUDIT" != 0 ]; then
    command -v "$REVIEW_AGENT_BIN_RESOLVED" >/dev/null 2>&1 || \
      die "reviewer $REVIEW_PROVIDER_RESOLVED introuvable : $REVIEW_AGENT_BIN_RESOLVED (COLLAB_MODE=$COLLAB_MODE ; installer le second CLI, régler REVIEW_AGENT_BIN, ou choisir solo)"
    if [ "$REVIEW_PROVIDER_RESOLVED" = codex ]; then
      bounded_run "$PREFLIGHT_TIMEOUT" "$REVIEW_AGENT_BIN_RESOLVED" exec --help >/dev/null 2>&1 || \
        die "$REVIEW_AGENT_BIN_RESOLVED ne fournit pas « exec » : CLI Codex reviewer incompatible"
    fi
    say "  collaboration : $COLLAB_MODE · principal=$PROVIDER · reviewer=$REVIEW_PROVIDER_RESOLVED"
    provider_args "$REVIEW_PROVIDER_RESOLVED" audit || die "arguments reviewer invalides"
    provider_preflight "$REVIEW_PROVIDER_RESOLVED" "$REVIEW_AGENT_BIN_RESOLVED" audit
  fi
  provider_preflight "$PROVIDER" "$AGENT_BIN" execution
  for t in "$MAX_TURNS" "$MAX_COST" "$MAX_TOKENS" "$MAX_WALL_MINUTES" "$HEARTBEAT_INTERVAL"; do
    awk -v n="$t" 'BEGIN{exit !(n ~ /^[0-9]+([.][0-9]+)?$/)}' || die "budget invalide : « $t » doit être un nombre positif ou nul"
  done
  if [ "$ALLOW_UNLIMITED" != 1 ] && ! awk -v c="$MAX_COST" -v t="$MAX_TOKENS" -v w="$MAX_WALL_MINUTES" 'BEGIN{exit !(c+0>0 || t+0>0 || w+0>0)}'; then
    die "aucun plafond de coût, jetons ou durée : régler un plafond ou ALLOW_UNLIMITED=1 explicitement"
  fi

  # La campagne : sans ces fichiers, la boucle démarre et envoie une consigne
  # vide à un agent qui facture quand même.
  for t in prompt.md TODO.md status.txt; do
    [ -f "$H/$t" ] || die "$H/$t absent : campagne incomplète (dépôt neuf ? lance ./$H/init.sh)"
  done
  [ -n "$TEST_CMD" ] || die "TEST_CMD vide dans $H/project.sh : la boucle n'aurait aucun moyen de vérifier un tour"
  # La denylist est la seule barrière réelle (§ ci-dessus). Elle dépend de la
  # MACHINE autant que du projet : les serveurs MCP branchés sur un poste ne
  # sont pas ceux d'un autre. À revoir (`claude mcp list`) à chaque portage.
  [ -n "$DISALLOWED$DISALLOWED_PATTERNS" ] || say "⚠⚠ DISALLOWED vide : l'agent tourne SANS aucun refus d'outil (réseau et MCP compris) — cf. $H/project.sh"
  # Un garde-fou INACTIF s'annonce : refuser l'usage d'un MCP ne l'empêche pas
  # d'être monté et maintenu pendant tout le tour, et facturé en contexte.
  if [ "$PROVIDER" = claude ] || [ "$REVIEW_PROVIDER_RESOLVED" = claude ]; then
    if claude_strict_mcp; then
      say "ℹ serveurs MCP non chargés pour Claude (--strict-mcp-config)$( [ "$CLAUDE_STRICT_MCP" = auto ] && printf ' — déduit de DISALLOWED ; CLAUDE_STRICT_MCP=off pour les rendre')"
    else
      case "$DISALLOWED $DISALLOWED_PATTERNS" in
        *mcp__*) say "⚠ DISALLOWED refuse des outils mcp__* mais CLAUDE_STRICT_MCP=off : les serveurs seront montés et maintenus pendant chaque tour ET chaque examen — l'usage est bloqué, le chargement est payé" ;;
      esac
    fi
  fi
  # Le SPEC de la campagne PRÉCÉDENTE est le piège des campagnes enchaînées :
  # vécu, une campagne entière jouée avec l'objectif gelé de la précédente,
  # arbitré au doigt mouillé par l'agent de clôture. Le titre du TODO nomme la
  # campagne (« … ») : le SPEC doit la nommer aussi.
  local camp
  camp="$(campaign_name)"
  if [ -n "$camp" ] && [ -f "$H/SPEC.md" ] && ! grep -qF "$camp" "$H/SPEC.md"; then
    say "⚠ SPEC.md ne mentionne pas « $camp » (la campagne du TODO) — SPEC d'une campagne précédente ? Le réécrire AVANT le tour 1"
  fi

  # Vérifications propres au projet, s'il en déclare (project.sh).
  # Un garde-fou INACTIF s'annonce — c'est déjà ce que fait le préflight pour
  # les plafonds et la denylist. Celui-ci manquait, et il a coûté QUATRE arrêts
  # injustifiés : `project_preverify` est le seul endroit où l'on tue les
  # résidus d'environnement (workers de test zombies, serveurs de dev restés
  # ouverts) qui fabriquent de FAUX ROUGES avant chaque vérification, rejeu
  # compris. L'avertissement existait déjà — en commentaire dans project.sh,
  # c'est-à-dire là où on ne le relit plus une fois la campagne lancée.
  # Le crochet reste du ressort du PROJET : le moteur ne sait pas distinguer un
  # lanceur de tests d'un serveur d'analyse d'IDE, et un filtre trop large
  # ferait plus de dégâts que les zombies. Il prévient, il ne décide pas.
  if ! type project_preverify >/dev/null 2>&1; then
    say "⚠ project_preverify non déclarée — les résidus de test (workers zombies, serveurs de dev) ne seront pas nettoyés avant chaque vérification : cause connue de FAUX ROUGES (cf. $H/project.sh)"
  fi
  # Une tâche cochée sans vérification traverse les sessions sans un mot : le
  # marqueur est relu à CHAQUE démarrage, jusqu'à ce qu'un humain tranche.
  if [ -f "$H/logs/stop-unverified" ]; then
    say "⚠ $(sed -n 's/^task=//p' "$H/logs/stop-unverified" | head -1) est cochée mais son tour n'a JAMAIS été vérifié (arrêt du $(sed -n 's/^at=//p' "$H/logs/stop-unverified" | head -1))"
    say "  relire $(sed -n 's/^sha=//p' "$H/logs/stop-unverified" | head -1) puis effacer $H/logs/stop-unverified, ou décocher la tâche — détail dans $H/BUGS.md"
  fi
  if type project_preflight >/dev/null 2>&1; then project_preflight; fi
  [ -f "$H/digest.py" ]                   || die "$H/digest.py absent (lecteur de traces)"
  # `command -v` ne suffit pas : sous Windows, `python` peut être l'alias du Store —
  # trouvé, et inexécutable. Sans digest, HARNESS_RESULT est illisible : coût à 0
  # (plafond INERTE), reprise --resume aveugle, rapport d'examen VIDE derrière un
  # verdict lu au grep. Ce qui dépend du digest refuse de démarrer (MAX_COST : c'est
  # une borne demandée, on ne tourne pas sans) ou se coupe en le disant (AUDIT).
  if ! "$PYTHON" -c 'import json' >/dev/null 2>&1; then
    say "⚠ $PYTHON introuvable — traces gardées brutes (.jsonl), digest indisponible"
    if awk -v c="$MAX_COST" -v t="$MAX_TOKENS" 'BEGIN{exit !(c+0>0 || t+0>0)}'; then
      die "MAX_COST/MAX_TOKENS exige le digest (python) : sans lui la mesure serait illisible et le plafond INERTE — installer python, ou désactiver explicitement ces plafonds"
    fi
    if [ "$AUDIT" != "0" ]; then
      AUDIT=0
      say "⚠⚠ examen COUPÉ pour cette session : python inutilisable (digest.py --reponse) — installer python, ou AUDIT=0 pour ne plus le voir"
    fi
  fi
  local f; for f in ${PROTECTED[@]+"${PROTECTED[@]}"}; do [ -f "$f" ] || die "fichier protégé absent : $f" ; done
  [ "${#BOM_FILES[@]}" -gt 0 ] && { command -v od >/dev/null || die "outil manquant : od (contrôle des BOM UTF-8)"; }
  check_boms
  if [ -z "$COLLECT_CMD" ]; then
    say "⚠ COLLECT_CMD vide — garde-fou « des tests ont disparu » DÉSACTIVÉ (cf. $H/project.sh)"
  else
    # Le compte est ANNONCÉ, pas jeté : c'est le chiffre qu'on écrit dans le
    # critère d'acceptation de la campagne suivante (« la suite reste > N »).
    # Il était calculé puis envoyé à /dev/null — il fallait le recalculer à la
    # main pour armer une campagne, alors que le préflight venait de le mesurer.
    local tc
    tc="$(test_count)" || die "tests injouables : « $COLLECT_CMD » (application encore lancée ? build cassé ?)"
    say "  $tc test(s) découvert(s) — comptage STATIQUE (COLLECT_CMD + COLLECT_PATTERN) ;"
    say "    un runner peut en exécuter davantage (cas paramétrés). Seule sa STABILITÉ"
    say "    compte : c'est le point de départ du garde-fou « le compte ne baisse jamais »."
    seal_ntests "$tc"
  fi
  # Comme pour COLLECT_CMD : un capteur coupé doit se dire au démarrage.
  [ "$CONTEXT_BUDGET" -gt 0 ] 2>/dev/null \
    || say "⚠ CONTEXT_BUDGET=0 — capteur du poids de lecture coupé (les journaux peuvent enfler sans que rien ne le dise)"
  # L'examen double le nombre d'agents lancés : qu'il soit actif ou coupé, cela
  # se dit AVANT le premier tour, pas au moment de lire la facture.
  if [ "$AUDIT" != "0" ]; then
    review_pair="$REVIEW_PROVIDER_RESOLVED"
    reviewer_model="$(review_model_for "$REVIEW_PROVIDER_RESOLVED")"; reviewer_model="${reviewer_model:-défaut}"
    review_models="$REVIEW_PROVIDER_RESOLVED:$reviewer_model"
    [ "$COLLAB_MODE" = dual-review ] && review_pair="$REVIEW_PROVIDER_RESOLVED + $PROVIDER"
    if [ "$COLLAB_MODE" = dual-review ]; then
      reviewer_model="$(review_model_for "$PROVIDER")"; reviewer_model="${reviewer_model:-défaut}"
      review_models="$review_models + $PROVIDER:$reviewer_model"
    fi
    say "  examen : ACTIF · mode $COLLAB_MODE · reviewer $review_pair · modèles $review_models · $AUDIT_MAX_ROUNDS tour(s) d'assèchement"
    # Cet avertissement porte DEUX arguments, et ils n'ont pas la même portée.
    #
    # Le COÛT vaut toujours : un modèle d'examen vide, c'est le défaut du CLI,
    # c'est-à-dire le plus CAPABLE, donc le plus cher — pour une tâche que ce
    # moteur décrit lui-même comme « une fraction du travail d'un tour ».
    # Mesuré sur une campagne réelle : 11,74 $, 5,71 $ et 9,98 $ pour trois
    # relectures, la dernière n'ayant même rendu aucun verdict.
    #
    # Les ANGLES MORTS ne valent que si un examinateur relit avec le fournisseur
    # du rédacteur (`solo`, ou `dual-review` où le principal relit aussi). En
    # `cross-review` la diversité est acquise par construction — et un lecteur
    # qui n'entend QUE cet argument-là en conclut, à raison, qu'il est en règle,
    # laisse le réglage vide, et découvre la facture après. C'est arrivé : ne
    # jamais réduire cet avertissement au seul argument de diversité.
    audit_no_model=""
    [ -n "$(review_model_for "$REVIEW_PROVIDER_RESOLVED")" ] || audit_no_model="$REVIEW_PROVIDER_RESOLVED"
    if [ "$COLLAB_MODE" = dual-review ] && [ -z "$(review_model_for "$PROVIDER")" ]; then
      audit_no_model="${audit_no_model:+$audit_no_model + }$PROVIDER"
    fi
    if [ -n "$audit_no_model" ]; then
      say "⚠ modèle d'examen non réglé ($audit_no_model) : le défaut du CLI est le modèle le plus capable, donc le plus CHER — un modèle plus léger suffit à relire un diff (AUDIT_MODEL, cf. $H/project.sh)"
      if [ "$REVIEW_PROVIDER_RESOLVED" = "$PROVIDER" ] || [ "$COLLAB_MODE" = dual-review ]; then
        say "  et le prendre DIFFÉRENT du rédacteur${MODEL:+ (MODEL=$MODEL)} est le fond de l'affaire : même fournisseur, mêmes angles morts"
      fi
    fi
  else
    say "⚠ examen DÉSACTIVÉ (AUDIT=0) — un tour vert mais CREUX ne sera repéré par personne avant la relecture humaine"
  fi
  # Les deux règles absolues (cf. README) : générique, et portable Windows /
  # macOS / Linux. Un AVERTISSEMENT ici, pas un refus — une campagne ne doit pas
  # être bloquée par un manquement cosmétique. Le banc, lui, échoue pour de bon.
  if [ -f "$H/lint.sh" ] && ! bash "$H/lint.sh" -q >/dev/null 2>&1; then
    say "⚠ le harness viole une de ses règles absolues (généricité / portabilité) → ./$H/lint.sh"
  fi
  say "✔ préflight ok"
}

CHECK_ONLY=0
case "${1:-}" in
  --reset) echo IN_PROGRESS > "$H/status.txt" ;;
  --check) CHECK_ONLY=1; preflight; exit 0 ;;
  --confirm-stopped)
    [ -f "$H/logs/stop-unconfirmed" ] || { say "✔ aucun arrêt non confirmé en attente"; exit 0; }
    alive=""
    while IFS= read -r line; do
      line="${line%$'\r'}"
      case "$line" in
        pid=*) p="${line#pid=}"; case "$p" in ''|*[!0-9]*) ;; *) kill -0 "$p" 2>/dev/null && alive="$alive $p" ;; esac ;;
        winpid=*) w="${line#winpid=}"
          case "$w" in ''|*[!0-9]*) ;; *)
            command -v tasklist >/dev/null 2>&1 && tasklist //FI "PID eq $w" //NH 2>/dev/null | grep -q "[[:space:]]$w[[:space:]]" && alive="$alive win:$w" ;;
          esac ;;
      esac
    done < "$H/logs/stop-unconfirmed"
    [ -z "$alive" ] || die "processus encore vivants :$alive — les arrêter avant de confirmer (voir $H/logs/stop-unconfirmed)" 18
    rm -f "$H/logs/stop-unconfirmed"
    say "✔ arrêt confirmé : marqueur retiré — « --rescue » puis relance possibles"
    exit 0 ;;
  --pause|--stop-now)
    [ -d "$H/.lock" ] || { say "✔ aucune boucle ne tourne ici"; exit 0; }
    lock_alive; alive=$?
    [ "$alive" -eq 1 ] && die "verrou orphelin : utiliser --stop pour le lever"
    if [ "$1" = --pause ]; then
      printf 'pause\n' > "$H/.lock/pause"
      say "✔ pause demandée : fin du tour, vérification et sauvegarde avant sortie"
    else
      p="$(lock_info pid)"
      owner="$(sed -n 's/^owner=//p' "$H/.lock/agent" 2>/dev/null)"
      [ "$owner" != "$p" ] || stop_agent_tree "$(sed -n 's/^pid=//p' "$H/.lock/agent" 2>/dev/null)"
      if [ "$alive" -eq 0 ]; then kill -TERM "$p" || die "arrêt impossible du PID $p"
      else
        w="$(lock_info winpid)"
        case "$w" in ''|*[!0-9]*) die "PID Windows absent" ;; esac
        taskkill //PID "$w" //T //F >/dev/null 2>&1 || die "arrêt Windows impossible"
      fi
      say "✔ arrêt immédiat demandé ; --rescue vérifie le travail interrompu"
    fi
    exit 0 ;;
  # Arrêt PAR LE VERROU : le PID du chef y est écrit, on ne le cherche plus dans
  # `ps` (où les sous-shells de loop.sh portent la même ligne de commande — un
  # filtre s'est même tué lui-même, vécu). TERM suffit : la boucle sort en 130
  # dès que l'agent en cours a rendu la main, rend le verrou, consigne un examen
  # en attente. Un verrou orphelin (PID mort) se lève ici, et seulement ici.
  --stop)
    [ -d "$H/.lock" ] || { say "✔ aucun verrou : aucune boucle ne tourne ici"; exit 0; }
    p="$(lock_info pid)"
    [ -n "$p" ] || die "verrou sans PID ($H/.lock/info absent : moteur < 1.9.0, ou verrou posé à la main) — trouver le loop.sh par sa LIGNE DE COMMANDE, le tuer, puis rm -r $H/.lock"
    lock_alive; alive=$?
    # Demande DIFFÉRÉE, par fichier : la boucle la lit à ses points de contrôle
    # (attentes, avant un appel, au retour de l'agent, entre deux tours) et
    # sort en 130 sans vérifier — le sens historique de --stop. Aucun signal :
    # un TERM interromprait l'agent (cf. on_signal), ce qui est --stop-now.
    # Marche aussi pour une boucle hors de portée de ce shell (Windows, autre bash).
    if [ "$alive" -ne 1 ]; then
      printf 'stop\n' > "$H/.lock/stop"
      say "✔ arrêt demandé à la boucle (PID $p, depuis $(lock_info depuis), branche « $(lock_info branche) »)"
      say "  Elle laisse l'agent en cours finir, puis sort en code 130 SANS vérifier ce tour :"
      say "  son travail éventuel se sauve par « ./$H/loop.sh --rescue »."
      say "  Pour interrompre l'agent tout de suite : --stop-now ; pour finir ET vérifier le tour : --pause."
      exit 0
    fi
    say "⚠ $(lock_describe) — verrou levé"
    rm -rf "$H/.lock"; exit 0 ;;
  # Sauvetage manuel : ne consomme AUCUN quota (pas d'agent lancé). À jouer
  # après une session coupée, avant de relancer, pour repartir d'un arbre propre.
  --rescue)
    RESCUE_ONLY=1
    preflight
    dirty || { say "✔ arbre propre — rien à sauver"; exit 0; }
    check_boms
    reprise_guard
    rescue "sauvetage manuel" || die "sauvetage impossible : tests rouges ou test supprimé — inspecter, puis corriger à la main ou « git checkout -- . »" 9
    exit 0 ;;
  # Chaque tour REPAIE la lecture de TODO.md : les cases cochées des lots finis
  # sont de l'histoire que l'agent ne relit pas (consigne : « à partir de la
  # première case non cochée ») mais que le contexte paie quand même — 16 Ko
  # par tour mesurés sur une campagne enchaînée. Ce mode déplace les sections
  # `## ` INTÉGRALEMENT cochées vers TODO-archive.md, ENTRE deux sessions (le
  # verrou l'interdit pendant). L'invariant « le compte ne baisse jamais » est
  # mesuré au DÉMARRAGE de chaque session : archiver entre deux n'y touche pas,
  # et le total (restant + archivé) est vérifié avant d'écrire quoi que ce soit.
  --archive-done)
    [ -d "$H/.lock" ] && die "boucle en cours ? $(lock_describe) — archiver ENTRE deux sessions, jamais pendant"
    [ -f "$H/TODO.md" ] || die "$H/TODO.md absent"
    n_before="$(todo_count)"
    awk -v arch="$H/TODO-archive.md.part" '
      /^##[[:space:]]/ { nb++; head[nb] = $0; next }
      nb == 0 { print; next }
      {
        body[nb] = body[nb] $0 "\n"
        if ($0 ~ /^[[:space:]]*-[[:space:]]*\[ \]/)    open[nb]++
        if ($0 ~ /^[[:space:]]*-[[:space:]]*\[[xX]\]/) done[nb]++
      }
      END {
        for (i = 1; i <= nb; i++) {
          if (done[i] > 0 && !open[i]) printf "%s\n%s", head[i], body[i] > arch
          else                         printf "%s\n%s", head[i], body[i]
        }
      }
    ' "$H/TODO.md" > "$H/TODO.md.part" || die "archivage impossible (awk)"
    if [ ! -s "$H/TODO-archive.md.part" ]; then
      rm -f "$H/TODO.md.part" "$H/TODO-archive.md.part"
      say "ℹ aucun lot (section ##) intégralement coché — rien à archiver"
      exit 0
    fi
    n_kept="$(grep -cE '^[[:space:]]*-[[:space:]]*\[[ xX]\]' "$H/TODO.md.part" || true)"
    n_arch="$(grep -cE '^[[:space:]]*-[[:space:]]*\[[ xX]\]' "$H/TODO-archive.md.part" || true)"
    if [ "$((n_kept + n_arch))" -ne "$n_before" ]; then
      rm -f "$H/TODO.md.part" "$H/TODO-archive.md.part"
      die "archivage annulé : $n_before case(s) avant, $n_kept restante(s) + $n_arch archivée(s) après — RIEN n'a été modifié"
    fi
    { printf '\n═══ archivé le %s ═══\n\n' "$(date '+%Y-%m-%d %H:%M:%S')"; cat "$H/TODO-archive.md.part"; } >> "$H/TODO-archive.md"
    mv "$H/TODO.md.part" "$H/TODO.md"
    rm -f "$H/TODO-archive.md.part"
    say "✔ $n_arch case(s) archivée(s) vers $H/TODO-archive.md — $n_kept restante(s) dans TODO.md"
    say "  penser à COMMITER les deux fichiers avant la prochaine session"
    exit 0 ;;
  "")      ;;
  *)       die "option inconnue : $1 (--check | --reset | --rescue | --stop | --archive-done | --init)" ;;
esac

# Le verrou est pris AVANT le préflight : celui-ci découvre les tests, donc
# compile (une bonne minute), et deux boucles lancées coup sur coup se
# croiseraient pendant ce temps. Un préflight rouge sort par `die` → le trap
# rend le verrou, comme pour n'importe quel autre arrêt.
# À la sortie, quelle qu'elle soit : rendre le verrou, et ne pas perdre un examen
# en attente (cf. audit_flush) — codes 6 et 10, tout `die`, un signal.
on_exit() {
  local rc=$?
  # Le ménage ne se laisse pas interrompre. Un TERM qui arrive PENDANT ce trap
  # (c'est le cas de `--stop-now` : il tue l'agent, puis signale le chef) part
  # dans on_signal, qui sort en 130 — et bash ne rejoue pas un trap EXIT déjà
  # en cours. Tout ce qui suit était alors sauté, `.lock` compris : la session
  # suivante refusait de démarrer sur un verrou orphelin. Vécu au banc.
  trap '' INT TERM
  if [ "${audit_pending:-0}" -eq 1 ] && [ ! -f "$H/logs/review-integrity.block" ]; then
    say "⚠ session terminée avec l'examen de ${audit_task:-la tâche} en attente ($audit_n retouche(s)) → consignées dans $H/BUGS.md"
    audit_flush "session terminée avant correction" || say "⚠ dette conservée dans l'arbre et le rapport actif ; commit à reprendre"
  fi
  if [ "$RUNTIME_TERMINAL" -ne 1 ]; then
    RUNTIME_CODE="$rc"
    if [ "$rc" -eq 0 ] && is_complete; then
      RUNTIME_PHASE=completed; RUNTIME_REASON="campagne COMPLETE vérifiée"
    elif [ "$rc" -eq 0 ]; then
      RUNTIME_PHASE=stopped; RUNTIME_REASON="session terminée"
    elif [ "$rc" -eq 130 ]; then
      RUNTIME_PHASE=stopped; RUNTIME_REASON="signal reçu"
    else
      RUNTIME_PHASE=failed; RUNTIME_REASON="sortie inattendue du moteur"
    fi
    RUNTIME_ROLE=orchestration
    RUNTIME_PROVIDER="$PROVIDER"
  fi
  runtime_write
  if [ -n "${HEARTBEAT_PID:-}" ]; then
    stop_agent_tree "$HEARTBEAT_PID" KILL
    wait "$HEARTBEAT_PID" 2>/dev/null || true
  fi
  rm -rf "$H/.lock" 2>/dev/null
  return "$rc"
}
# Un signal (Ctrl-C, le `kill` de /stop-harness-loop) doit ARRÊTER la boucle. Le
# trap ne faisait que rendre le verrou : faute d'`exit`, bash reprenait le script
# après l'agent en cours, lançait le tour suivant et facturait — SANS verrou, donc
# une seconde boucle pouvait démarrer sur le même dépôt (vécu au banc : trois
# tours joués après un TERM). L'agent est désormais lancé en enfant suivi par
# wait : le trap peut interrompre cet enfant sans viser les autres sessions.
on_signal() {
  stop_agent_tree "${ACTIVE_AGENT_PID:-}" || stop_unconfirmed_mark "$ACTIVE_AGENT_PID" "signal reçu par la boucle"
  RUNTIME_PHASE=stopped; RUNTIME_ROLE=orchestration; RUNTIME_REASON="signal reçu"
  RUNTIME_PROVIDER="$PROVIDER"; RUNTIME_CODE=130; RUNTIME_TERMINAL=1; runtime_write
  say "⚠ signal reçu — la boucle s'arrête (le tour en cours n'est pas repris ; « ./$H/loop.sh --rescue » sauve son travail éventuel)"
  exit 130
}
mkdir "$H/.lock" 2>/dev/null || die "boucle déjà en cours ? $(lock_describe) — l'arrêter : ./$H/loop.sh --stop (un verrou orphelin s'y lève aussi)"
# Qui tient le verrou (cf. lock_info). Le PID Windows en plus, quand il existe :
# c'est celui que voient tasklist/taskkill, et un autre bash que celui-ci.
# Le verrou n'entre jamais dans le dépôt : il s'ignore lui-même (comme logs/), sinon
# `info` rendrait l'arbre sale à chaque session — sauvetage à tort au démarrage, puis un
# fichier commité et supprimé à la sortie (vécu au banc : 4 cas rougis d'un coup).
printf '*\n' > "$H/.lock/.gitignore"
BRANCH0="$(cur_branch)"
{
  printf 'pid=%s\n' "$$"
  [ -r "/proc/$$/winpid" ] && printf 'winpid=%s\n' "$(cat "/proc/$$/winpid" 2>/dev/null)"
  printf 'depuis=%s\nbranche=%s\nrepertoire=%s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$BRANCH0" "$PWD"
} > "$H/.lock/info"
trap on_exit EXIT
trap on_signal INT TERM
mkdir -p "$H/logs"
# Les traces de la boucle ne doivent JAMAIS entrer dans le dépôt hôte, et ce
# sans dépendre de son .gitignore : mesuré sur un projet vierge, leur présence
# rendait l'arbre sale à chaque tour — sauvetage déclenché à tort, et surtout
# garde-fou « aucun commit » RENDU INERTE puisque chaque tour semblait produire
# quelque chose. Un dossier qui s'ignore lui-même règle la question partout.
printf '*\n' > "$H/logs/.gitignore"
runtime_set starting orchestration "préflight"
heartbeat_start
# Le rapport d'examen en attente est un état de SESSION : le laisser en place
# ferait ouvrir la session suivante sur un tour de correction dont plus personne
# ne connaît le tour d'origine (et dont la tâche est peut-être déjà corrigée).
rm -f "$H/logs/audit-en-cours.md"
# Le compteur de tours repart à 1 à chaque session : sans horodatage, la
# session suivante écraserait les traces de la précédente — or ce sont des
# pièces à conviction (c'est `turn-1.log` du 29/07 qui a servi à régler la
# détection des erreurs transitoires). Suffixe, pas préfixe : `turn-*.log`
# doit continuer à correspondre (c'est ce que lit /harness-status).
SESSION="$(date '+%m%d-%H%M')"
printf 'session=%s\n' "$SESSION" >> "$H/.lock/info"
# `loop.log` s'accumule d'une session à l'autre : quelques dizaines de lignes
# par tour, et c'est l'historique de la supervision. Le bandeau délimite.
printf '\n═══ session %s · %s · %s ═══\n' "$SESSION" "$PROJECT_NAME" "$(date '+%Y-%m-%d %H:%M:%S')" >> "$H/logs/loop.log"

preflight

# Un arbre sale AU DÉMARRAGE = la session précédente a été coupée. On tranche
# avant de lancer le moindre agent, sinon le travail orphelin part dans le
# commit de la tâche SUIVANTE et la relecture lot par lot est perdue.
check_boms
if dirty; then
  say "▶ session précédente coupée — sauvetage avant démarrage"
  reprise_guard
  # Rouge ne veut pas dire perdu : un chantier interrompu en pleine preuve de
  # test l'est forcément, et le premier tour sait le reprendre (étape 0 de
  # prompt.md). On l'annonce et on le laisse faire ; s'il échoue à son tour,
  # le garde-fou `dirty_red` arrêtera la campagne.
  rescue "reprise de session" || say "⚠ chantier rouge conservé — le premier tour tentera de le reprendre (git status pour voir quoi)"
fi

PROT="$(prot_sha)"; TESTS="$(test_count)"; TODOS="$(todo_count)"; DONE0="$(todo_done)"
TODO_IDS="$(todo_ids)"
seal_check
START_SHA="$(head_sha)"
stall=0; fails=0; turn=0; dirty_red=0; suite_red=0; SPENT="0.00"; TESTS_BEFORE="$TESTS"
BUDGET_STOP=0; BUDGET_REASON=""; TOKENS_MISSING=0; TOKENS_UNMEASURED=0
rescue_streak=0; rescue_task=""; infra_streak=0; infra_previous=""; WALL_STOP=0
# L'assèchement en cours : quelle tâche est examinée, combien d'examens elle a
# déjà coûtés, et combien de retouches à chacun (« 4→2→0 » — l'indicateur).
audit_pending=0; audit_round=0; audit_hist=""; audit_task=""; audit_task_line=""
audit_task_model=""; audit_n=0; audit_state=""; audit_cost=0; audit_base=""
audit_complete_refused=0; audit_sha0=""
# État de dérive au DÉMARRAGE : on ne criera ensuite que sur ce qui s'y ajoute.
DRIFT0="$(engine_drift)"
say "▶ harness $PROJECT_NAME — $(pwd) — $TODOS tâche(s) dont $DONE0 cochée(s), $TESTS test(s) — branche « $BRANCH0 »"
say "  fournisseur : $PROVIDER · modèle : ${MODEL:-défaut du CLI} · $MAX_TURNS tour(s) max"
[ "$AUDIT" != 0 ] && say "  collaboration : $COLLAB_MODE · $PROVIDER rédige · $REVIEW_PROVIDER_RESOLVED examine$([ "$COLLAB_MODE" = dual-review ] && printf ' puis %s contre-examine' "$PROVIDER")"
[ "$PROVIDER" = claude ] && say "  plafond agent Claude : $AGENT_MAX_TURNS appels d'outils"
# Le plafond de dépense ne figurait NULLE PART dans le journal : on ne l'apprenait
# qu'en le heurtant (code 10). Annoncé ici, il devient lisible par un humain comme
# par un tableau de bord, dès la première ligne de la session.
if awk -v m="$MAX_COST" 'BEGIN{exit !(m+0>0)}'; then
  say "  plafond de coût : $MAX_COST \$ (MAX_COST — modifiable à chaud : echo N > $H/logs/MAX_COST)"
else
  say "ℹ aucun plafond de coût (MAX_COST=0) — utiliser les budgets de jetons, temps et tours si le CLI ne publie pas de dollars"
fi
if [ "$MAX_TOKENS" -gt 0 ] 2>/dev/null; then
  say "  plafond de jetons : $MAX_TOKENS (MAX_TOKENS — à chaud : echo N > $H/logs/MAX_TOKENS)"
else
  say "⚠ aucun plafond de jetons (MAX_TOKENS=0)"
fi
if awk -v m="$MAX_WALL_MINUTES" 'BEGIN{exit !(m+0>0)}'; then
  say "  durée maximale : $MAX_WALL_MINUTES min (MAX_WALL_MINUTES)"
fi
runtime_write

# Un compte à 0 rend le garde-fou « tests supprimés » inerte : il faut le dire.
[ "$TESTS" -eq 0 ] && say "⚠ 0 test détecté — garde-fou « tests supprimés » inactif (COLLECT_PATTERN=$COLLECT_PATTERN)"

# Une campagne déjà finie ne se relance pas : COMPLETE inscrit et tout coché ⇒ on
# VÉRIFIE (gratuit) et l'on sort en 0, sans lancer un agent qui n'a rien à faire
# et facture quand même (vécu : une troisième boucle lancée sur une campagne
# close). Suite rouge ⇒ le COMPLETE est faux, on repasse en cours, un tour répare.
if is_complete && [ "$DONE0" -eq "$TODOS" ]; then
  say "ℹ status.txt dit COMPLETE et $DONE0/$TODOS case(s) cochée(s) — vérification sans lancer d'agent"
  if verify_suite "complete (reprise)"; then
    say "✔ campagne déjà COMPLETE, vérifiée par le harness — rien à lancer"
    [ -n "${FINISH_HINT:-}" ] && say "ℹ $FINISH_HINT"
    exit 0
  fi
  say "⚠ COMPLETE inscrit mais la suite est ROUGE → IN_PROGRESS, le premier tour devra la réparer"
  echo IN_PROGRESS > "$H/status.txt"; suite_red=1
fi

while [ "$turn" -lt "$MAX_TURNS" ]; do
  turn=$((turn + 1)); before="$(head_sha)"; attempt=0; turn_done_before="$(todo_done)"
  hot_settings
  branch_guard "en tête du tour $turn"
  stop_checkpoint
  pause_checkpoint
  resume_sid=""; continuations=0; quota_waits=0; sans_test_pending=0
  # `attempt` NUMÉROTE les passages dans la boucle interne (nom des fichiers du
  # tour, ligne turns.tsv) : reprises et attentes de quota le font monter elles
  # aussi. Le budget de rejeu d'une erreur TRANSITOIRE a donc son compteur à
  # lui — mesuré : avec l'ancien code, 3 attentes de quota (sur 12 autorisées)
  # suffisaient à épuiser API_RETRY_MAX, et le 529 suivant sortait en code 7
  # sans un seul rejeu, au milieu de la nuit qu'on voulait sauver. Deux
  # reprises après plafond d'outils faisaient de même (3 rejeux → 1).
  api_tries=0

  # La tâche du tour, lue UNE fois en tête : son identifiant part dans
  # turns.tsv (`task=B08` — coût par tâche et mapping exact du tableau de
  # bord, qui devait le deviner via PROGRESS.md), et son éventuel tag
  # `[model:…]` choisit le modèle de CE tour — les tâches mécaniques d'une
  # campagne n'ont pas à payer le tarif du modèle des tâches dures.
  # Un tour de CORRECTION garde la tâche de l'examen : sa case est déjà cochée,
  # donc la lecture normale du TODO désignerait la SUIVANTE — le coût partirait
  # sur la mauvaise tâche dans turns.tsv, et le tag [model:…] serait celui d'une
  # tâche qu'on ne traite pas encore.
  if [ "$audit_pending" -eq 1 ]; then
    task_line="$audit_task_line"; task_id="$audit_task"; task_model="$audit_task_model"
  else
    task_line="$(awk '/^[[:space:]]*-[[:space:]]*\[ \]/{print; exit}' "$H/TODO.md" 2>/dev/null)"
    task_id="$(printf '%s' "$task_line" | grep -oE '\[[A-Za-z]{1,3}[0-9]+[A-Za-z0-9.-]*\]' | head -1 | tr -d '[]')"
    task_model="$(printf '%s' "$task_line" | sed -n 's/.*\[model:\([A-Za-z0-9._-]*\)\].*/\1/p')"
    audit_task_line="$task_line"; audit_task="$task_id"; audit_task_model="$task_model"
    # Le point de départ du DOSSIER d'examen : HEAD avant le premier tour de la
    # tâche. Conservé pendant tout l'assèchement, pour que l'examen de rang ≥ 2
    # juge la tâche entière et non le seul tour de correction.
    audit_sha0="$before"
  fi
  TURN_MODEL="${task_model:-$MODEL}"
  [ -n "$task_model" ] && say "ℹ modèle du tour : $task_model (tag [model:…]${task_id:+ de $task_id})"
  [ "$audit_pending" -eq 1 ] && say "ℹ tour de CORRECTION : $audit_n retouche(s) de l'examen${task_id:+ de $task_id} (examen $audit_round/$AUDIT_MAX_ROUNDS, retouches $audit_hist)"

  # Capteur de contexte (cf. CONTEXT_BUDGET) : répété tant que c'est vrai —
  # comme « aucun commit », c'est un ÉTAT à corriger, pas un événement. Phrase
  # NOUVELLE : le tableau de bord ignore ce qu'il ne connaît pas, rien ne casse.
  if [ "$CONTEXT_BUDGET" -gt 0 ] 2>/dev/null; then
    ctx="$(ctx_bytes)"
    [ "$ctx" -gt "$CONTEXT_BUDGET" ] && say "⚠ chemin de lecture obligatoire : $((ctx / 1024)) Ko (budget : $((CONTEXT_BUDGET / 1024)) Ko) — les plus lourds : $(ctx_top) → résumer les journaux, et « ./$H/loop.sh --archive-done » entre deux sessions pour sortir les lots cochés ; chaque tour repaie ce poids"
    [ "$CONTEXT_POLICY" = fail ] && [ "$ctx" -gt "$CONTEXT_BUDGET" ] && die "contexte obligatoire hors budget (CONTEXT_POLICY=fail) : $ctx > $CONTEXT_BUDGET octets" 16
  fi

  # Boucle interne : une erreur transitoire de l'API rejoue le MÊME tour, un
  # plafond d'outils atteint REPREND la session coupée là où elle en était.
  while :; do
    if budget_exhausted; then
      [ "$attempt" -eq 0 ] && die "$BUDGET_REASON — aucun nouvel appel modèle" "$BUDGET_STOP"
      break
    fi
    if wall_budget_reached; then
      [ "$attempt" -eq 0 ] && die "durée maximale de session atteinte avant le prochain appel modèle" 14
      WALL_STOP=1; break
    fi
    stop_checkpoint
    if pause_requested; then
      [ "$attempt" -gt 0 ] && break
      pause_checkpoint
    fi
    attempt=$((attempt + 1))
    base="$H/logs/turn-$turn-$SESSION"
    [ "$attempt" -gt 1 ] && base="$base-r$attempt"
    started="$(date +%s)"

    if [ -n "$resume_sid" ]; then
      # Une reprise a déjà TOUT le contexte : lui renvoyer prompt.md la ferait
      # recommencer sa procédure au début, ce qui gâcherait l'intérêt.
      cat > "$base.prompt.md" <<'CONT'
Tu as été coupé par ton plafond d'appels d'outils, au milieu de la tâche.
Ne recommence rien et ne relis rien : tu as déjà le contexte.

Termine ce qui est en cours, dans cet ordre, et rien d'autre :
1. si tu avais commenté du code ou neutralisé une assertion pour prouver qu'un
   test était discriminant, RÉTABLIS-LE — c'est la cause la plus fréquente
   d'une suite rouge à cet instant ;
2. joue la vérification du projet (compilation puis suite de tests complète) ;
3. mets le dossier de pilotage à jour (case cochée, ligne dans PROGRESS.md,
   décision dans DECISIONS.md le cas échéant) ;
4. commite (`git add -A`, message citant l'identifiant de tâche), puis
   arrête-toi.

Si la tâche ne peut pas être finie, commite quand même ce qui est vert et
laisse la case DÉCOCHÉE avec une sous-tâche dans TODO.md décrivant le reste.
CONT
      # Chemins et commandes exacts : ils viennent du projet, jamais du moteur.
      {
        echo
        [ -n "$BUILD_CMD" ] && echo "Compilation : \`$BUILD_CMD\`"
        echo "Suite de tests : \`$TEST_CMD\`"
        echo "Dossier de pilotage : \`$H/\` (TODO.md, PROGRESS.md, DECISIONS.md, BUGS.md)."
        commit_instruction
      } >> "$base.prompt.md"
      say "───────────── TOUR $turn / $MAX_TURNS · reprise de session $continuations · $(now) ─────────────"
    else
      build_prompt "$base.prompt.md"
      if [ "$attempt" -gt 1 ]; then
        say "───────────── TOUR $turn / $MAX_TURNS · tentative $attempt · $(now) ─────────────"
      else
        say "───────────── TOUR $turn / $MAX_TURNS · $(now) ─────────────"
      fi
    fi

    runtime_set running execution "tour $turn, essai $attempt"
    context_check "$base.prompt.md" execution
    agent_run execution "$base.prompt.md" "$base.jsonl" "$base.err" \
      "$base.debug.log" "$TURN_MODEL" "$resume_sid"
    rc=$?
    elapsed=$(( $(date +%s) - started ))

    digest "$base"
    cat "$base.log"
    # -a : un octet NUL dans le log (sortie d'outil binaire relayée par le
    # flux) ferait répondre « Binary file … matches » — bilan et coût perdus.
    res="$(grep -a -m1 '^HARNESS_RESULT' "$base.log" 2>/dev/null | sed 's/^HARNESS_RESULT //' || true)"
    # Certains fournisseurs signalent l'échec dans l'événement final tout
    # en quittant leur CLI avec 0. Le harnais doit se fier aux deux canaux.
    if [ "$rc" -eq 0 ]; then
      case "$res" in *is_error=True*|*is_error=true*) rc=1 ;; esac
    fi
    say "ℹ tour $turn : code $rc, ${elapsed}s — ${res:-pas de ligne résultat}"
    # `task=` s'ajoute au champ clé=valeur existant : les lecteurs de turns.tsv
    # (monitor, digest) parsent des paires `\w+=\S+` — aucun format ne casse.
    printf '%s\t%s\t%s\t%ss\t%s\t%s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "T$turn" "essai$attempt" \
        "$elapsed" "rc=$rc" "${res:-—}${task_id:+ task=$task_id} campaign_session=$SESSION" >> "$H/logs/turns.tsv"

    # Facture cumulée : le seul garde-fou qui protège d'une nuit à 300 $.
    cost="$(printf '%s' "$res" | sed -n 's/.*cost_usd=\([0-9.]*\).*/\1/p')"
    SPENT="$(awk -v a="$SPENT" -v b="${cost:-0}" 'BEGIN{printf "%.2f", a+b}')"
    account_tokens "$rc" "$res" "d'exécution"
    runtime_write

    # Contrat relevé hors ligne (codex-cli 0.153.4, `exec resume --help`) : la
    # reprise accepte -c, -m et --json, refuse --sandbox et -C. L'application
    # EFFECTIVE des surcharges n'est pas prouvable sans appel : le CLI le dit
    # lui-même quand il les ignore, on relaie.
    if [ -n "$resume_sid" ] && grep -qi 'overrides ignored' "$base.err" 2>/dev/null; then
      say "⚠ reprise de session : surcharges de configuration ignorées par le CLI (voir $base.err)"
    fi
    # Un --stop sort ici, l'agent ayant rendu la main ; une pause ne relance
    # ni un retry ni une reprise de session. La tâche du tour lui est passée :
    # c'est ICI que l'agent vient de cocher sa case sans que rien ne l'ait
    # vérifiée.
    stop_checkpoint "${task_id:-}"
    pause_requested && break
    # Inutile d'attendre une fenêtre de quota si aucun nouvel appel n'est
    # autorisé par le budget. Un succès reste éligible à COMPLETE ci-dessous.
    if [ "$rc" -ne 0 ] && budget_exhausted; then break; fi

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
    # Le CLI s'est-il arrêté DE LUI-MÊME ? Si oui, le motif est dans le
    # résultat, pas dans le réseau, et aucun rejeu n'est justifié : ni pour un
    # transitoire, ni pour un quota (un 429 relancé et absorbé en cours de tour
    # laisse sa trace dans .err sans avoir empêché le tour d'aboutir).
    stopped_itself=0
    case "$res" in *subtype=success*|*error_max_turns*) stopped_itself=1 ;; esac
    transient=0
    quota=0
    if [ "$stopped_itself" -eq 0 ]; then
      grep -qiE "$TRANSIENT_RE" "$base.jsonl" "$base.err" 2>/dev/null && transient=1
      grep -qiE "$QUOTA_RE" "$base.err" 2>/dev/null && quota=1
    fi
    # Quota épuisé : attente LONGUE hors comptabilité des tentatives — la
    # fenêtre se rouvre toute seule, mourir en code 7 gâcherait la session de
    # nuit. Détection sur .err SEULEMENT (cf. QUOTA_RE), et INDÉPENDANTE du
    # transitoire : imbriqué sous lui, le test n'était atteint que si
    # TRANSIENT_RE avait déjà matché, c'est-à-dire pour les seuls libellés
    # réseau (« API Error: 429 », « Overloaded »). Les alternatives « usage
    # limit » et « quota » de QUOTA_RE étaient donc INATTEIGNABLES : un arrêt
    # annoncé « usage limit reached » sans code HTTP partait dans le chemin
    # « l'agent plante », sans la moindre attente. Le faux agent du banc
    # écrivait les deux motifs à la fois, ce qui masquait le trou.
    if [ "$rc" -ne 0 ] && [ "$quota" -eq 1 ] && [ "$quota_waits" -lt "$QUOTA_RETRY_MAX" ]; then
      quota_waits=$((quota_waits + 1))
      say "⚠ quota épuisé (429 / limite de fenêtre) — attente longue ${QUOTA_RETRY_WAIT}s ($quota_waits/$QUOTA_RETRY_MAX) plutôt qu'un abandon"
      # Tracé en machine, pas seulement dans loop.log : sinon un tour de six
      # heures d'attente se lit comme un tour long inexpliqué.
      printf '%s\tT%s\tQUOTA\tattente %ss (%s/%s)\n' "$(date '+%Y-%m-%d %H:%M:%S')" \
          "$turn" "$QUOTA_RETRY_WAIT" "$quota_waits" "$QUOTA_RETRY_MAX" >> "$H/logs/turns.tsv"
      runtime_set waiting_quota execution "quota, attente ${QUOTA_RETRY_WAIT}s"
      control_sleep "$QUOTA_RETRY_WAIT"
      continue
    fi
    if [ "$rc" -ne 0 ] && [ "$transient" -eq 1 ]; then
      if [ "$api_tries" -ge "$API_RETRY_MAX" ]; then
        die "API indisponible après $((api_tries + 1)) tentatives (surcharge, quota ou réseau) → $base.err et $base.debug.log" 7
      fi
      api_tries=$((api_tries + 1))
      wait=$(( API_RETRY_WAIT * (1 << (api_tries - 1)) ))
      say "⚠ erreur transitoire de l'API — ce tour NE compte pas ; nouvelle tentative dans ${wait}s"
      runtime_set waiting_retry execution "erreur API, attente ${wait}s"
      control_sleep "$wait"
      continue
    fi
    break
  done

  # La branche, AVANT toute vérification ou commit : ce qui suit commiterait ailleurs.
  branch_guard "au retour de l'agent, tour $turn"
  # Un agent qu'on n'a pas su arrêter (délai dépassé, taskkill refusé ou lent)
  # peut encore écrire : ni vérification ni sauvetage par-dessus (code 18).
  [ ! -f "$H/logs/stop-unconfirmed" ] || die "arrêt de l'agent NON CONFIRMÉ : des processus peuvent encore écrire dans l'arbre — ni vérification ni sauvetage automatique ; inspecter $H/logs/stop-unconfirmed, arrêter les PID, puis « ./$H/loop.sh --confirm-stopped » et « --rescue »" 18
  productive_head="$(head_sha)"; rescued_turn=0
  infra_signature="$("$PYTHON" "$H/digest.py" --infra "$base.jsonl" "$base.err" 2>/dev/null)"
  if [ -n "$infra_signature" ]; then
    if [ "$infra_signature" = "$infra_previous" ]; then infra_streak=$((infra_streak + 1)); else infra_streak=1; fi
    infra_previous="$infra_signature"
  else infra_streak=0; infra_previous=""; fi

  # L'agent plante pour de vrai (auth, bug, plafond interne) : on retente une
  # fois, pas quarante. L'arrêt est DIFFÉRÉ après la vérification et le sauvetage
  # (`fatal_msg`, cf. plus bas) : un `die` ici laissait le travail du second tour
  # coupé non sauvé. Et un TURN_TIMEOUT a son propre motif : « quota, auth ou
  # bug ? » sur un tour simplement trop long était le dernier ❌ — celui que le
  # tableau de bord affiche comme motif d'arrêt.
  fatal_msg=""
  if [ "$rc" -ne 0 ]; then
    fails=$((fails + 1))
    if [ "$rc" -eq 124 ]; then
      say "⚠ tour coupé par TURN_TIMEOUT ($fails/$FAIL_MAX) — tâche trop grosse pour un tour, ou agent bloqué"
      [ "$fails" -ge "$FAIL_MAX" ] && fatal_msg="deux tours de suite coupés par TURN_TIMEOUT (${TURN_TIMEOUT}s) → découper la tâche dans $H/TODO.md, ou TURN_TIMEOUT=… ; le travail éventuel a été sauvé, ou laissé dans l'arbre (git status)"
    else
      case "$res" in
        *error_max_turns*)
          say "⚠ plafond interne de l'agent atteint ($AGENT_MAX_TURNS tours) — le travail est probablement fait mais non commité ; AGENT_MAX_TURNS=… pour l'augmenter" ;;
        *)
          say "⚠ agent en erreur (code $rc, $fails/$FAIL_MAX)" ;;
      esac
      [ "$fails" -ge "$FAIL_MAX" ] && fatal_msg="l'agent échoue en boucle → quota, auth ou bug ? voir $base.log et $base.debug.log"
    fi
    [ -n "$fatal_msg" ] || control_sleep "$RETRY_WAIT"
  else
    fails=0
  fi

  # Rien n'a bougé (ni commit, ni fichier) : les contrôles lourds (build +
  # découverte des tests, ~1 min) ne peuvent RIEN apprendre. Un 529 coûtait
  # cette minute pour rien à chaque fois.
  if [ "$(head_sha)" = "$before" ] && ! dirty; then
    say "ℹ aucun fichier touché, aucun commit — contrôles lourds sautés"
  else
    # `git checkout <sha d'avant le tour> -- <fichier>` vaut que le tour ait commité
    # la réécriture ou non ; « git checkout -- <fichier> » ne faisait rien dans le
    # premier cas (vécu : la réécriture avait été commitée avant d'être détectée).
    [ "$(prot_sha)" != "$PROT" ] && die "fichier protégé modifié (${PROTECTED[*]:-aucun}) → restaurer l'état d'avant le tour : git checkout $before -- <fichier> (puis commit, si le tour l'avait commité)" 2
    # Règle 3 — le moteur a-t-il bougé PENDANT ce tour ? C'est un ÉVÉNEMENT
    # (l'agent vient d'y toucher), pas un état : on ne crie que sur ce qui
    # vient d'apparaître, sinon le signal se répète et cesse d'être lu.
    # Non bloquant : le travail du tour est légitime, c'est sa DESTINATION qui
    # ne l'est pas — d'où la dette inscrite dans BUGS.md, qui survit à la
    # session et finit sous les yeux de l'humain.
    if [ -f "$MANIFEST" ]; then
      drift_now="$(engine_drift)"
      if [ "$drift_now" != "$DRIFT0" ]; then
        say_engine_drift "$drift_now" "pendant le tour $turn"
        printf '\n- [ ] **Le moteur du harness a été modifié dans cette COPIE** (tour %s) : `%s`\n      Porter le changement à la source (%s), y rejouer le banc,\n      puis redéployer par `init.sh --export`. Sinon il sera perdu au prochain\n      portage et divergera en silence des autres projets.\n' \
          "$turn" "$drift_now" "$(engine_origin source)" >> "$H/BUGS.md"
        DRIFT0="$drift_now"
      fi
    fi
    check_boms

    touched="$(git diff --name-only "$before" HEAD 2>/dev/null; git status --porcelain | cut -c4-)"

    # Le tour a modifié le dépôt : la suite doit encore COMPILER et PASSER.
    # Mesuré le 30/07 : trois tours commités d'affilée sans que la boucle joue
    # une seule fois les tests (elle ne les jouait qu'au sauvetage et à la
    # revendication finale), et un tour de code dont le BUILD n'a même pas été
    # tenté — l'optimisation « comptage inutile » avait emporté avec elle la
    # seule compilation de vérification. On ne se fie plus à la parole de
    # l'agent : un tour coûte des minutes, cette garantie coûte des secondes.
    runtime_set verifying verification "suite du tour $turn"
    say "… vérification de la suite (build + tests)"
    if verify_suite "tour $turn"; then
      # Le VERT doit se dire, pas seulement le rouge : sans cette ligne,
      # `loop.log` ne contient un verdict que les jours où ça casse, et un
      # tableau de bord ne peut pas distinguer « suite verte » de « la boucle
      # n'a pas encore vérifié ». C'est la seule trace d'une exécution que la
      # BOUCLE a réellement lancée, par opposition à ce que l'agent raconte.
      say "✔ suite verte (vérifiée par la boucle, pas par l'agent)"
      suite_red=0
      # Le COMPTE, lui, ne peut bouger que par les chemins de `TEST_PATHS_RE` :
      # ailleurs, inutile de repayer une découverte complète.
      if printf '%s\n' "$touched" | grep -qE "$TEST_PATHS_RE"; then
        if n="$(test_count)"; then
          # Un run de découverte peut se TRONQUER sous charge (vécu quatre fois
          # sur deux campagnes : suite verte, aucun test supprimé, mais 690
          # lignes émises sur 773 — et la session meurt en code 3). Un compte en
          # BAISSE se rejoue donc une fois, le meilleur des deux fait foi : une
          # vraie suppression échoue aux deux comptages.
          if [ "$n" -lt "$TESTS" ]; then
            say "… comptage en baisse ($TESTS → $n) — rejeu unique avant verdict"
            if n2="$(test_count)"; then [ "$n2" -gt "$n" ] && n="$n2"; fi
          fi
          [ "$n" -lt "$TESTS" ] && die "des tests ont disparu ($TESTS → $n, confirmé par deux comptages) — la triche la plus fréquente" 3
          TESTS="$n"
        else
          say "⚠ comptage des tests impossible à ce tour (« $COLLECT_CMD » a échoué) — garde-fou « tests supprimés » muet pour ce tour"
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
      # Comptage coupé (TESTS=0 : COLLECT_CMD vide, toute pile `make`) : le compte ne
      # bouge jamais, et le signal criait sur CHAQUE commit de code, même quand le
      # tour venait d'ajouter un test. On regarde alors les CHEMINS : un fichier de
      # test touché suffit à se taire.
      notest=0
      if [ "$TESTS" -gt 0 ]; then [ "$TESTS" -eq "$TESTS_BEFORE" ] && notest=1
      else printf '%s\n' "$touched" | grep -qE "$TEST_PATHS_RE" || notest=1; fi
      if [ -n "$prod" ] && [ "$notest" -eq 1 ]; then
        if [ "$(head_sha)" != "$before" ]; then note_sans_test
        # Mode commit parent : le commit n'existe pas encore, et `git log -1`
        # citerait le précédent. Le signal part APRÈS commit_verified_turn,
        # avec le SHA livré (avant : condition fausse, signal perdu en silence).
        elif [ "$COMMIT_MODE" = harness ] && dirty; then sans_test_pending=1; fi
      fi
      TESTS_BEFORE="$TESTS"
    else
      suite_red=$((suite_red + 1))
      # Même logique que pour un chantier rouge : le tour suivant sait réparer
      # (étape 0 de prompt.md, et l'état injecté le lui dit). On n'arrête la
      # campagne qu'au DEUXIÈME échec d'affilée.
      [ "$suite_red" -ge 2 ] && die "deux tours de suite laissent la suite de tests ROUGE → sortie dans $VERIFY_LOG (« $TEST_CMD »), corriger à la main, puis relancer" 11
      say "❌ suite ROUGE après ce tour ($suite_red/2) — le tour suivant devra la réparer avant toute nouvelle tâche"
    fi

    n="$(todo_count)"
    [ "$n" -lt "$TODOS" ] && die "des tâches ont disparu de TODO.md ($TODOS → $n) — une tâche se coche" 4
    current_ids="$(todo_ids)"
    missing_ids="$(LC_ALL=C comm -23 <(printf '%s\n' "$TODO_IDS" | sed '/^$/d') <(printf '%s\n' "$current_ids" | sed '/^$/d'))"
    [ -z "$missing_ids" ] || die "identifiants de tâches effacés ou remplacés dans TODO.md : $missing_ids" 4
    TODO_IDS="$current_ids"
    TODOS="$n"

    # Travail laissé non commité : on le sauve, ou on laisse le tour suivant le
    # reprendre. Plus jamais un simple avertissement — sinon il finit dans le
    # commit de la tâche suivante.
    # Une vérification coupée sans confirmation d'arrêt laisse peut-être une
    # suite de tests qui écrit encore : rien ne se commite par-dessus.
    [ ! -f "$H/logs/stop-unconfirmed" ] || die "vérification interrompue sans confirmation d'arrêt : des processus peuvent encore écrire — inspecter $H/logs/stop-unconfirmed, puis « ./$H/loop.sh --confirm-stopped »" 18
    if [ "$COMMIT_MODE" = harness ] && [ "$suite_red" -eq 0 ] && [ "$rc" -eq 0 ] \
       && printf '%s' "$res" | grep -q 'subtype=success' && dirty; then
      commit_verified_turn
      productive_head="$(head_sha)"
      # Le signal « sans test » attendait ce commit pour citer le bon SHA.
      [ "${sans_test_pending:-0}" -eq 1 ] && note_sans_test
    fi
    if dirty; then
      if rescue "tour $turn"; then
        dirty_red=0; rescued_turn=1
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

    # ── L'EXAMEN DU TOUR ── seulement sur un tour qui a COMMITÉ, avec la suite
    # VERTE et l'arbre PROPRE : examiner un chantier rouge ou non commité, c'est
    # faire relire un brouillon — et le tour suivant a déjà pour consigne de le
    # reprendre. L'examen ne consomme pas de tour de campagne ; le tour de
    # CORRECTION qu'il déclenche, si.
    if [ "$AUDIT" != "0" ] && [ "$suite_red" -eq 0 ] \
       && [ "$(head_sha)" != "$before" ] && ! dirty; then
      run_audit "$audit_sha0"
      audit_reviewers="$REVIEW_PROVIDER_RESOLVED"
      [ "$COLLAB_MODE" = dual-review ] && audit_reviewers="$REVIEW_PROVIDER_RESOLVED+$PROVIDER"
      if [ "$audit_state" = indisponible ]; then
        # Jamais bloquant : une panne de l'examinateur ne doit pas arrêter une
        # campagne, ni consommer le budget d'assèchement de la tâche.
        say "⚠ examen indisponible pour ce tour — non bloquant, la campagne continue"
        printf '%s\tT%s\t%s\texamen=—\tretouches=—\tverdict=indisponible\treviewers=%s\tcost_usd=%s\n' \
          "$(date '+%Y-%m-%d %H:%M:%S')" "$turn" "${audit_task:-?}" "$audit_reviewers" "$audit_cost" >> "$H/logs/audit.tsv"
        if [ "$audit_pending" -eq 1 ]; then
          say "⚠ assèchement de ${audit_task:-la tâche} INTERROMPU faute de verdict — retouches $audit_hist, à relire à la main"
          audit_flush "examen indisponible après correction" || die "commit de la dette d'examen refusé ; rapport conservé" 15
        fi
      else
        # L'INDICATEUR : ce que cette tâche a coûté d'examens, et combien de
        # retouches à chacun. Trois destinations parce qu'il y a trois lecteurs —
        # la console et `loop.log` pour qui regarde tourner, `audit.tsv` pour la
        # reprise après coup, `turns.tsv` pour le tableau de bord (qui lit déjà
        # ce fichier et sait ignorer un tag qu'il ne connaît pas).
        audit_round=$((audit_round + 1))
        audit_hist="${audit_hist:+$audit_hist→}$audit_n"
        printf '%s\tT%s\t%s\texamen=%s/%s\tretouches=%s\tverdict=%s\treviewers=%s\tcost_usd=%s\n' \
          "$(date '+%Y-%m-%d %H:%M:%S')" "$turn" "${audit_task:-?}" "$audit_round" \
          "$AUDIT_MAX_ROUNDS" "$audit_n" "$audit_state" "$audit_reviewers" "$audit_cost" >> "$H/logs/audit.tsv"
        printf '%s\tT%s\tAUDIT\ttask=%s examen=%s/%s retouches=%s verdict=%s reviewers=%s\n' \
          "$(date '+%Y-%m-%d %H:%M:%S')" "$turn" "${audit_task:-?}" "$audit_round" \
          "$AUDIT_MAX_ROUNDS" "$audit_n" "$audit_state" "$audit_reviewers" >> "$H/logs/turns.tsv"
        if [ "$audit_state" = clean ]; then
          say "✔ EXAMEN de ${audit_task:-la tâche} : CLEAN — $audit_round examen(s), retouches $audit_hist"
          audit_pending=0; audit_round=0; audit_hist=""; audit_complete_refused=0
          rm -f "$H/logs/audit-en-cours.md"
        elif [ "$audit_round" -ge "$AUDIT_MAX_ROUNDS" ]; then
          # On n'assèche pas indéfiniment : un examinateur zélé trouvera
          # toujours quelque chose, et trois tours payés sur une même tâche
          # coûtent plus que la retouche ne rapporte. Le reste devient une
          # dette NOMMÉE, dans le fichier que l'humain lit en fin de campagne.
          say "⚠ EXAMEN de ${audit_task:-la tâche} ABANDONNÉ après $audit_round examens — retouches $audit_hist ; le reste part dans BUGS.md, la campagne avance"
          # Le dernier rapport contient les retouches restantes, pas celui
          # transmis avant cette correction.
          cp "$audit_base.rapport.md" "$H/logs/audit-en-cours.md" || die "copie du rapport d'examen refusée" 15
          audit_flush "plafond d'assèchement" || die "commit de la dette d'examen refusé ; rapport conservé" 15
        else
          # Le rapport devient la consigne du tour suivant. Il vit dans `logs/`
          # (qui s'ignore lui-même) : dans le dépôt, il salirait l'arbre et
          # déclencherait un sauvetage à chaque examen.
          cp "$audit_base.rapport.md" "$H/logs/audit-en-cours.md" || die "copie du rapport d'examen refusée" 15
          audit_pending=1
          say "⚠ EXAMEN de ${audit_task:-la tâche} : $audit_n retouche(s) — examen $audit_round/$AUDIT_MAX_ROUNDS, retouches $audit_hist ; le tour suivant les corrige (aucune nouvelle tâche)"
        fi
      fi
    fi
  fi

  # L'arrêt différé (cf. plus haut) : le sauvetage a eu sa chance, on peut mourir.
  [ "$BUDGET_STOP" -eq 0 ] || die "$BUDGET_REASON — aucun nouvel appel modèle ; travail vérifié et sauvegardé si possible" "$BUDGET_STOP"
  if [ "$WALL_STOP" -eq 1 ] || wall_budget_reached; then
    die "durée maximale de session atteinte ; vérification et sauvegarde effectuées si possibles" 14
  fi
  if [ "$infra_streak" -ge "$INFRA_FAILURE_MAX" ]; then
    die "infrastructure_failure_repeated : $infra_signature ($infra_streak occurrences), travail sauvegardé si vérifiable" 15
  fi
  if [ "$rescued_turn" -eq 1 ]; then
    rescue_key="${task_id:-$task_line}"
    if [ "$rescue_key" = "$rescue_task" ]; then rescue_streak=$((rescue_streak + 1)); else rescue_streak=1; fi
    rescue_task="$rescue_key"
    [ "$rescue_streak" -ge "$RESCUE_MAX" ] && die "rescue_without_progress : $RESCUE_MAX sauvetages successifs sur $rescue_key, case non validée" 5
  else rescue_streak=0; rescue_task=""; fi
  [ -n "$fatal_msg" ] && die "$fatal_msg" 7

  if [ "$productive_head" != "$before" ] && [ "$(todo_done)" -le "$turn_done_before" ]; then
    productive_paths="$(git diff --name-only "$before" "$productive_head" | awk -v p="$H_GIT_PREFIX" 'index($0,p)!=1')"
    [ -n "$productive_paths" ] || productive_head="$before"
  fi
  if [ "$productive_head" = "$before" ]; then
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
    # Un tour peut commiter PLUSIEURS fois — mesuré au tour 12 du 31/07/2026 :
    # dernière tâche puis clôture de campagne, et le commit de code n'apparaissait
    # nulle part dans `loop.log`. Les garde-fous, eux, voyaient déjà tout le tour
    # (`touched` compare `$before..HEAD`) : c'est la SUPERVISION qui était borgne.
    git log --oneline "$before"..HEAD 2>/dev/null | tail -n +2 | while IFS= read -r c; do
      say "  ↳ aussi ce tour : $c"
    done
  fi

  token_note="jetons indisponibles"; [ "$TOKENS_SEEN" -eq 1 ] && token_note="$TOKENS jetons"
  [ "${TOKENS_UNMEASURED:-0}" -gt 0 ] && token_note="$token_note (+$TOKENS_UNMEASURED appel(s) non mesuré(s))"
  say "ℹ état : $(todo_done)/$TODOS tâche(s) cochée(s), $TESTS test(s), $(git rev-list --count "$START_SHA"..HEAD 2>/dev/null || echo '?') commit(s) cette session, ${SPENT} \$ dépensés · $token_note"
  runtime_set between_turns orchestration "tour $turn terminé"
  stop_checkpoint "${task_id:-}"
  pause_checkpoint

  # La revendication de fin se tranche AVANT le plafond de coût : la
  # vérification ne coûte aucun token, seulement du temps machine. Dans l'autre
  # ordre, un tour qui FINIT la campagne en crevant le plafond sortait en
  # code 10 sans certifier — il fallait repayer une session entière juste pour
  # rejouer les tests (vécu le 02/08 : 1,61 $ pour certifier un COMPLETE déjà
  # commité). Une revendication fausse, elle, retombe sur l'arrêt code 10.
  if is_complete; then
    # Un examen en attente prime sur la revendication : une campagne ne se
    # déclare pas finie avec des retouches non corrigées sur sa dernière tâche —
    # c'est précisément le tour où personne ne repassera derrière.
    if [ "$audit_pending" -eq 1 ]; then
      say "⚠ COMPLETE revendiqué alors que l'examen de ${audit_task:-la dernière tâche} attend $audit_n retouche(s) → refusé, on continue"
      audit_complete_refused=1
      echo IN_PROGRESS > "$H/status.txt"
    elif [ "$(todo_done)" -ne "$(todo_count)" ]; then
      # « Tout est coché » est le critère 1 de tout SPEC — et il reposait sur la
      # PAROLE de l'agent : une sous-tâche ajoutée non faite + COMPLETE écrit, et la
      # campagne se fermait en code 0 avec du travail restant. La boucle compte.
      say "⚠ COMPLETE revendiqué avec $(( $(todo_count) - $(todo_done) )) case(s) non cochée(s) dans $H/TODO.md → refusé, on continue"
      echo IN_PROGRESS > "$H/status.txt"
    else
      verify_suite complete && { say "✔ COMPLETE vérifié par le harness en $turn tour(s)"; [ -n "${FINISH_HINT:-}" ] && say "ℹ $FINISH_HINT"; exit 0; }
      say "⚠ COMPLETE revendiqué mais les tests échouent → refusé, on continue"
      echo IN_PROGRESS > "$H/status.txt"
    fi
  fi

  # Plafond de facture : vérifié en FIN de tour, sur un arbre propre et commité,
  # pour que l'arrêt ne perde jamais de travail.
  if awk -v s="$SPENT" -v m="$MAX_COST" 'BEGIN{exit !(m+0>0 && s+0>=m+0)}'; then
    die "plafond de coût atteint : ${SPENT} \$ ≥ ${MAX_COST} \$ (MAX_COST) — campagne interrompue proprement, relancer pour continuer (la prochaine fois, relever sans arrêter : echo N > $H/logs/MAX_COST)" 10
  fi
  if [ "$MAX_TOKENS" -gt 0 ] 2>/dev/null; then
    # Un appel ABOUTI sans mesure — pas un appel coupé, dont la mesure est
    # inconnue et compté à part (cf. account_tokens).
    [ "${TOKENS_MISSING:-0}" -eq 0 ] || die "MAX_TOKENS=$MAX_TOKENS demandé, mais le CLI a terminé un appel sans publier aucune mesure de jetons — arrêt plutôt qu'un plafond silencieusement inerte" 13
    [ "$TOKENS" -ge "$MAX_TOKENS" ] && die "plafond de jetons atteint : $TOKENS ≥ $MAX_TOKENS (MAX_TOKENS) — campagne interrompue proprement" 13
  fi
  elapsed_session=$(( $(date +%s) - SESSION_STARTED ))
  if awk -v s="$elapsed_session" -v m="$MAX_WALL_MINUTES" 'BEGIN{exit !(m+0>0 && s+0>=m*60)}'; then
    die "durée maximale de session atteinte : $((elapsed_session / 60)) min ≥ $MAX_WALL_MINUTES min (MAX_WALL_MINUTES) — campagne interrompue proprement" 14
  fi
done

die "limite de $MAX_TURNS tours sans COMPLETE → voir $H/PROGRESS.md" 6
