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
#   6 limite de tours · 7 l'agent plante en boucle
#   8 BOM UTF-8 perdu sur un fichier fragile (cf. BOM_REQUIRED_FILES)
#   9 deux tours de suite laissent un chantier rouge non commité
#  10 plafond de coût atteint (MAX_COST) — arrêt propre, rien de perdu
#  11 deux tours de suite laissent la suite de tests rouge (régression commitée)
# Usage (depuis la racine ou n'importe où) :
#   ./harness/loop.sh [--check | --reset | --rescue | --archive-done | --init]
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
  exit 1
fi
# shellcheck disable=SC1090
. "$H/project.sh" || { echo "❌ $H/project.sh a échoué au chargement" >&2; exit 1; }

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
# Rejeux d'une vérification ROUGE avant de la compter (cf. verify_suite).
VERIFY_RETRIES="${VERIFY_RETRIES:-1}"
# Capteur de contexte : poids (octets) du chemin de lecture OBLIGATOIRE d'un
# tour — consigne, campagne relue (SPEC/PROGRESS/TODO), CLAUDE.md auto-chargés.
# Chaque tour le repaie intégralement : quand les journaux enflent, les tours
# coûtent plus cher ET l'agent raisonne moins bien (mesuré sur une campagne
# réelle : 2 $ le tour au début, 6-10 $ à la fin, un journal monté à 51 Ko).
# Les règles « journaux maigres » de la consigne sont déclaratives — ce capteur
# est leur vérification. Signal en console + loop.log, JAMAIS bloquant. 0 = coupé.
CONTEXT_BUDGET="${CONTEXT_BUDGET:-60000}"
TURN_TIMEOUT="${TURN_TIMEOUT:-1800}"
AGENT_BIN="${AGENT_BIN:-claude}"
# Mesures réelles (turns.tsv) : A2 coupée à 30, A3 coupée à 51 ; un tour qui
# REPREND un chantier déjà défriché tient en 24. Une tâche de code neuve lit
# beaucoup avant d'écrire — 80 laisse la marge que 30 puis 50 n'avaient pas.
AGENT_MAX_TURNS="${AGENT_MAX_TURNS:-80}"
# Sert au digest des traces (repli brut si absent). `python3` d'abord : c'est le
# nom sous macOS et sur la plupart des Linux, où `python` n'existe souvent pas.
if [ -z "${PYTHON:-}" ]; then
  if command -v python3 >/dev/null 2>&1; then PYTHON=python3; else PYTHON=python; fi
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

# `timeout` (GNU) ou `gtimeout` (macOS + coreutils). Absent : on lance SANS
# borne plutôt que de refuser de démarrer — un tour qui s'éternise est un
# désagrément, un harness qui refuse de tourner sur un Mac est un mur.
TIMEOUT_CMD=()
if command -v timeout >/dev/null 2>&1; then TIMEOUT_CMD=(timeout "$TURN_TIMEOUT")
elif command -v gtimeout >/dev/null 2>&1; then TIMEOUT_CMD=(gtimeout "$TURN_TIMEOUT")
fi

# bash 3.2 (celui de macOS) échoue sur `"${a[@]}"` quand le tableau est VIDE et
# que `set -u` est actif. `${a[@]+"${a[@]}"}` s'expanse en RIEN dans ce cas et à
# l'identique sinon. Tous les tableaux du fichier passent par là.

# `--disallowedTools` suivi de RIEN avalerait l'option suivante comme si c'était
# un nom d'outil (`--output-format` refusé, drapeau perdu) : le drapeau n'est
# donc ajouté que s'il y a quelque chose à refuser. Le préflight, lui, crie
# séparément sur une denylist vide — c'est une configuration, pas un accident.
DISALLOWED_ARG=()
# shellcheck disable=SC2206 — la denylist doit être éclatée en mots
[ -n "$DISALLOWED" ] && DISALLOWED_ARG=(--disallowedTools ${DISALLOWED})
# Les motifs d'outil À ESPACES (ex. `Bash(git push:*)`) ne survivent pas au
# découpage de DISALLOWED : ils passent par CETTE variable, séparés par `|`.
# C'est la seule façon de rendre MÉCANIQUE l'interdit de publication — un agent
# de clôture a déjà poussé et ouvert une PR sur la foi d'un fichier du projet :
# la consigne l'interdit, la denylist le REFUSE. `set -f` le temps du
# découpage : un `*` dans un motif ne doit pas s'expanser en noms de fichiers.
: "${DISALLOWED_PATTERNS:=}"
if [ -n "$DISALLOWED_PATTERNS" ]; then
  [ "${#DISALLOWED_ARG[@]}" -eq 0 ] && DISALLOWED_ARG=(--disallowedTools)
  set -f; _oldifs="$IFS"; IFS='|'
  for _p in $DISALLOWED_PATTERNS; do
    [ -n "$_p" ] && DISALLOWED_ARG=(${DISALLOWED_ARG[@]+"${DISALLOWED_ARG[@]}"} "$_p")
  done
  IFS="$_oldifs"; set +f
fi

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
tests_pass()  {
  bash -c "${STOP_APP:-true}" >/dev/null 2>&1
  if type project_preverify >/dev/null 2>&1; then project_preverify >/dev/null 2>&1; fi
  bash -c "$TEST_CMD" >/dev/null 2>&1
}
# Une suite rouge se REJOUE avant de compter : un flake (worker zombie, verrou
# résiduel, port occupé) ne survit pas à deux runs, une vraie régression échoue
# les deux. `VERIFY_RETRIES=0` restaure l'ancien comportement. Le « rouge au
# 1er run, vert au rejeu » est un signal de santé de la suite : dit en clair et
# noté dans turns.tsv (tag FLAKE), jamais avalé — c'était un contournement
# écrit à la main dans chaque TEST_CMD, et 3 arrêts injustifiés avant lui.
verify_suite() {   # $1 = contexte (tour N, sauvetage, complete)
  tests_pass && return 0
  local i=1
  while [ "$i" -le "${VERIFY_RETRIES:-1}" ]; do
    say "⚠ suite rouge (run $i) — rejeu $i/${VERIFY_RETRIES:-1} : un flake ne survit pas à deux runs"
    if tests_pass; then
      say "⚠ FLAKE : suite rouge au run $i, verte au run $((i+1)) ($1) — santé de la suite à surveiller"
      [ -d "$H/logs" ] && printf '%s\tT%s\tFLAKE\trouge au run %s, verte au run %s (%s)\n' \
        "$(date '+%Y-%m-%d %H:%M:%S')" "${turn:-0}" "$i" "$((i+1))" "$1" >> "$H/logs/turns.tsv"
      return 0
    fi
    i=$((i + 1))
  done
  return 1
}
head_sha()    { git rev-parse HEAD 2>/dev/null || echo none; }
# Sans liste, `sha256` lirait stdin et la boucle se figerait : on rend une
# empreinte constante, le garde-fou se désactive de lui-même.
prot_sha()    { [ "${#PROTECTED[@]}" -eq 0 ] && { echo aucun; return; }
                sha256 ${PROTECTED[@]+"${PROTECTED[@]}"} | sha256 | cut -d' ' -f1; }
todo_count()  { grep -cE '^[[:space:]]*-[[:space:]]*\[[ xX]\]' "$H/TODO.md" || true; }
todo_done()   { grep -cE '^[[:space:]]*-[[:space:]]*\[[xX]\]' "$H/TODO.md" || true; }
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
           "$H/DECISIONS.md" "$H/TODO.md" CLAUDE.md; do
    [ -f "$f" ] && printf '%s\n' "$f"
  done; return 0; }
ctx_bytes() { local f t=0; for f in $(ctx_files); do t=$((t + $(wc -c < "$f"))); done; printf '%s\n' "$t"; }
# Les deux plus lourds, pour que l'avertissement dise OÙ résumer.
ctx_top() { local f
  for f in $(ctx_files); do printf '%s %s\n' "$(wc -c < "$f")" "$f"; done \
    | sort -rn | head -2 | awk '{printf "%s%s %d Ko", s, $2, int($1/1024); s=", "}'; }
bom_ok()      { [ "$(head -c 3 "$1" | od -An -tx1 | tr -d ' \n')" = "efbbbf" ]; }
dirty()       { [ -n "$(git status --porcelain)" ]; }
# nb de tests ; code 1 si la découverte est cassée (build KO ≠ test supprimé).
# `COLLECT_CMD` vide = le projet ne sait pas lister ses tests : on rend 0 et le
# garde-fou se désactive de lui-même (annoncé au démarrage).
test_count() {
  [ -z "$COLLECT_CMD" ] && { echo 0; return 0; }
  local out rc; out="$(bash -c "$COLLECT_CMD" 2>/dev/null)"; rc=$?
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

# Un tour coupé APRÈS le travail mais AVANT le commit : arrivé au tour 3 de la
# session 1 (plafond interne atteint, tâche A2 faite, rien commité). La boucle
# sauve le travail elle-même — mais SEULEMENT si les tests sont verts, et
# jamais si un fichier de test a disparu (ce serait cimenter une triche).
rescue() {   # $1 = étiquette pour le message de commit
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
    # « prefix: texte », SANS espace avant les deux-points : un hook commit-msg
    # conventional-commits (`type(scope): desc`) rejette « prefix : texte » —
    # mesuré le 01/08 : 3 sauvetages refusés par le dépôt hôte, travail perdu
    # jusqu'au contournement. Le préfixe lui-même vient de project.sh et doit
    # rester compatible avec les hooks du dépôt (ex. `chore(outil): harness`).
    if git add -A && git commit -q -m "$COMMIT_PREFIX: sauvetage du travail d'un tour coupé ($1) — tests verts, commit fait PAR le harness, à relire"; then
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
      git add "$H/BUGS.md" && git commit -q -m "$COMMIT_PREFIX: dette de relecture du sauvetage $(git rev-parse --short HEAD)"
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
    echo "- Prochaine tâche non cochée de \`$H/TODO.md\` (c'est la tienne) :"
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

# Sans git, sans agent ni suite jouable, la boucle tourne 40 fois à vide sans
# rien dire. Chaque refus nomme l'outil ET la manière de s'en sortir : un
# préflight qui dit « Git Bash requis » sur un Mac n'aide personne.
preflight() {
  local t
  say "▶ moteur du harness v$(harness_version)"
  # Règle 3 : un garde-fou inactif doit se dire, et un moteur déjà divergent
  # doit se voir AVANT de lancer un agent qui va l'aggraver.
  if [ -f "$MANIFEST" ]; then
    local d0; d0="$(engine_drift)"
    if [ -n "$d0" ]; then say_engine_drift "$d0" "avant même ce lancement"
    else say "  copie conforme de $(engine_origin source)"; fi
  else
    say "  pas d'ENGINE.manifest — cette installation est traitée comme la SOURCE du moteur"
  fi
  for t in git date grep awk sed cut wc; do
    command -v "$t" >/dev/null || die "outil manquant : $t (Git Bash sous Windows, coreutils ailleurs)"
  done
  command -v sha256sum >/dev/null 2>&1 || command -v shasum >/dev/null 2>&1 \
    || die "ni sha256sum ni shasum — sans empreinte, l'objectif gelé n'est plus surveillé (macOS : shasum est fourni ; Linux : paquet coreutils)"
  [ "${#TIMEOUT_CMD[@]}" -gt 0 ] || say "⚠ ni timeout ni gtimeout — un tour bloqué ne sera pas interrompu (macOS : brew install coreutils)"
  git rev-parse --git-dir >/dev/null 2>&1 || die "pas un dépôt git : le harness commite, il lui en faut un (git init)"
  command -v "$AGENT_BIN" >/dev/null      || die "agent introuvable : $AGENT_BIN (installer le CLI Claude Code, ou AGENT_BIN=…)"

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
  # Le SPEC de la campagne PRÉCÉDENTE est le piège des campagnes enchaînées :
  # vécu, une campagne entière jouée avec l'objectif gelé de la précédente,
  # arbitré au doigt mouillé par l'agent de clôture. Le titre du TODO nomme la
  # campagne (« … ») : le SPEC doit la nommer aussi.
  local camp
  camp="$(head -5 "$H/TODO.md" 2>/dev/null | sed -n 's/.*«[[:space:]]*\(.*[^[:space:]]\)[[:space:]]*».*/\1/p' | head -1)"
  if [ -n "$camp" ] && [ -f "$H/SPEC.md" ] && ! grep -qF "$camp" "$H/SPEC.md"; then
    say "⚠ SPEC.md ne mentionne pas « $camp » (la campagne du TODO) — SPEC d'une campagne précédente ? Le réécrire AVANT le tour 1"
  fi

  # Vérifications propres au projet, s'il en déclare (project.sh).
  if type project_preflight >/dev/null 2>&1; then project_preflight; fi
  [ -f "$H/digest.py" ]                   || die "$H/digest.py absent (lecteur de traces)"
  command -v "$PYTHON" >/dev/null || say "⚠ $PYTHON introuvable — traces gardées brutes (.jsonl), digest indisponible"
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
  fi
  # Comme pour COLLECT_CMD : un capteur coupé doit se dire au démarrage.
  [ "$CONTEXT_BUDGET" -gt 0 ] 2>/dev/null \
    || say "⚠ CONTEXT_BUDGET=0 — capteur du poids de lecture coupé (les journaux peuvent enfler sans que rien ne le dise)"
  # Les deux règles absolues (cf. README) : générique, et portable Windows /
  # macOS / Linux. Un AVERTISSEMENT ici, pas un refus — une campagne ne doit pas
  # être bloquée par un manquement cosmétique. Le banc, lui, échoue pour de bon.
  if [ -f "$H/lint.sh" ] && ! bash "$H/lint.sh" -q >/dev/null 2>&1; then
    say "⚠ le harness viole une de ses règles absolues (généricité / portabilité) → ./$H/lint.sh"
  fi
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
  # Chaque tour REPAIE la lecture de TODO.md : les cases cochées des lots finis
  # sont de l'histoire que l'agent ne relit pas (consigne : « à partir de la
  # première case non cochée ») mais que le contexte paie quand même — 16 Ko
  # par tour mesurés sur une campagne enchaînée. Ce mode déplace les sections
  # `## ` INTÉGRALEMENT cochées vers TODO-archive.md, ENTRE deux sessions (le
  # verrou l'interdit pendant). L'invariant « le compte ne baisse jamais » est
  # mesuré au DÉMARRAGE de chaque session : archiver entre deux n'y touche pas,
  # et le total (restant + archivé) est vérifié avant d'écrire quoi que ce soit.
  --archive-done)
    [ -d "$H/.lock" ] && die "boucle en cours (verrou $H/.lock) — archiver ENTRE deux sessions, jamais pendant"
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
  *)       die "option inconnue : $1 (--check | --reset | --rescue | --archive-done | --init)" ;;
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
# État de dérive au DÉMARRAGE : on ne criera ensuite que sur ce qui s'y ajoute.
DRIFT0="$(engine_drift)"
say "▶ harness $PROJECT_NAME — $(pwd) — $TODOS tâche(s) dont $DONE0 cochée(s), $TESTS test(s)"
say "  modèle : ${MODEL:-défaut du CLI} · plafond agent : $AGENT_MAX_TURNS tours · $MAX_TURNS tour(s) max"
# Le plafond de dépense ne figurait NULLE PART dans le journal : on ne l'apprenait
# qu'en le heurtant (code 10). Annoncé ici, il devient lisible par un humain comme
# par un tableau de bord, dès la première ligne de la session.
if awk -v m="$MAX_COST" 'BEGIN{exit !(m+0>0)}'; then
  say "  plafond de coût : $MAX_COST \$ (MAX_COST)"
else
  say "⚠ aucun plafond de coût (MAX_COST=0) — la facture n'est pas bornée"
fi

# Un compte à 0 rend le garde-fou « tests supprimés » inerte : il faut le dire.
[ "$TESTS" -eq 0 ] && say "⚠ 0 test détecté — garde-fou « tests supprimés » inactif (COLLECT_PATTERN=$COLLECT_PATTERN)"

while [ "$turn" -lt "$MAX_TURNS" ]; do
  turn=$((turn + 1)); before="$(head_sha)"; attempt=0
  resume_sid=""; continuations=0; quota_waits=0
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
  task_line="$(awk '/^[[:space:]]*-[[:space:]]*\[ \]/{print; exit}' "$H/TODO.md" 2>/dev/null)"
  task_id="$(printf '%s' "$task_line" | grep -oE '\[[A-Za-z]{1,3}[0-9]+[A-Za-z0-9-]*\]' | head -1 | tr -d '[]')"
  task_model="$(printf '%s' "$task_line" | sed -n 's/.*\[model:\([A-Za-z0-9._-]*\)\].*/\1/p')"
  TURN_MODEL="${task_model:-$MODEL}"
  TURN_MODEL_ARG=()
  [ -n "$TURN_MODEL" ] && TURN_MODEL_ARG=(--model "$TURN_MODEL")
  [ -n "$task_model" ] && say "ℹ modèle du tour : $task_model (tag [model:…]${task_id:+ de $task_id})"

  # Capteur de contexte (cf. CONTEXT_BUDGET) : répété tant que c'est vrai —
  # comme « aucun commit », c'est un ÉTAT à corriger, pas un événement. Phrase
  # NOUVELLE : le tableau de bord ignore ce qu'il ne connaît pas, rien ne casse.
  if [ "$CONTEXT_BUDGET" -gt 0 ] 2>/dev/null; then
    ctx="$(ctx_bytes)"
    [ "$ctx" -gt "$CONTEXT_BUDGET" ] && say "⚠ chemin de lecture obligatoire : $((ctx / 1024)) Ko (budget : $((CONTEXT_BUDGET / 1024)) Ko) — les plus lourds : $(ctx_top) → résumer les journaux, et « ./$H/loop.sh --archive-done » entre deux sessions pour sortir les lots cochés ; chaque tour repaie ce poids"
  fi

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

    ${TIMEOUT_CMD[@]+"${TIMEOUT_CMD[@]}"} "$AGENT_BIN" -p "$(cat "$base.prompt.md")" \
        --dangerously-skip-permissions --max-turns "$AGENT_MAX_TURNS" \
        ${DISALLOWED_ARG[@]+"${DISALLOWED_ARG[@]}"} \
        ${TURN_MODEL_ARG[@]+"${TURN_MODEL_ARG[@]}"} ${RESUME_ARG[@]+"${RESUME_ARG[@]}"} \
        --output-format stream-json --verbose \
        --debug-file "$base.debug.log" \
        > "$base.jsonl" 2> "$base.err"
    rc=$?
    elapsed=$(( $(date +%s) - started ))

    digest "$base"
    cat "$base.log"
    # -a : un octet NUL dans le log (sortie d'outil binaire relayée par le
    # flux) ferait répondre « Binary file … matches » — bilan et coût perdus.
    res="$(grep -a -m1 '^HARNESS_RESULT' "$base.log" 2>/dev/null | sed 's/^HARNESS_RESULT //' || true)"
    say "ℹ tour $turn : code $rc, ${elapsed}s — ${res:-pas de ligne résultat}"
    # `task=` s'ajoute au champ clé=valeur existant : les lecteurs de turns.tsv
    # (monitor, digest) parsent des paires `\w+=\S+` — aucun format ne casse.
    printf '%s\t%s\t%s\t%ss\t%s\t%s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "T$turn" "essai$attempt" \
        "$elapsed" "rc=$rc" "${res:-—}${task_id:+ task=$task_id}" >> "$H/logs/turns.tsv"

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
      sleep "$QUOTA_RETRY_WAIT"
      continue
    fi
    if [ "$rc" -ne 0 ] && [ "$transient" -eq 1 ]; then
      if [ "$api_tries" -ge "$API_RETRY_MAX" ]; then
        die "API indisponible après $((api_tries + 1)) tentatives (surcharge, quota ou réseau) → $base.err et $base.debug.log" 7
      fi
      api_tries=$((api_tries + 1))
      wait=$(( API_RETRY_WAIT * (1 << (api_tries - 1)) ))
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
    [ "$(prot_sha)" != "$PROT" ] && die "fichier protégé modifié (${PROTECTED[*]:-aucun}) → git checkout -- <fichier>" 2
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
    # Un tour peut commiter PLUSIEURS fois — mesuré au tour 12 du 31/07/2026 :
    # dernière tâche puis clôture de campagne, et le commit de code n'apparaissait
    # nulle part dans `loop.log`. Les garde-fous, eux, voyaient déjà tout le tour
    # (`touched` compare `$before..HEAD`) : c'est la SUPERVISION qui était borgne.
    git log --oneline "$before"..HEAD 2>/dev/null | tail -n +2 | while IFS= read -r c; do
      say "  ↳ aussi ce tour : $c"
    done
  fi

  say "ℹ état : $(todo_done)/$TODOS tâche(s) cochée(s), $TESTS test(s), $(git rev-list --count "$START_SHA"..HEAD 2>/dev/null || echo '?') commit(s) cette session, ${SPENT} \$ dépensés"

  # La revendication de fin se tranche AVANT le plafond de coût : la
  # vérification ne coûte aucun token, seulement du temps machine. Dans l'autre
  # ordre, un tour qui FINIT la campagne en crevant le plafond sortait en
  # code 10 sans certifier — il fallait repayer une session entière juste pour
  # rejouer les tests (vécu le 02/08 : 1,61 $ pour certifier un COMPLETE déjà
  # commité). Une revendication fausse, elle, retombe sur l'arrêt code 10.
  if is_complete; then
    verify_suite complete && { say "✔ COMPLETE vérifié par le harness en $turn tour(s)"; [ -n "${FINISH_HINT:-}" ] && say "ℹ $FINISH_HINT"; exit 0; }
    say "⚠ COMPLETE revendiqué mais les tests échouent → refusé, on continue"
    echo IN_PROGRESS > "$H/status.txt"
  fi

  # Plafond de facture : vérifié en FIN de tour, sur un arbre propre et commité,
  # pour que l'arrêt ne perde jamais de travail.
  if awk -v s="$SPENT" -v m="$MAX_COST" 'BEGIN{exit !(m+0>0 && s+0>=m+0)}'; then
    die "plafond de coût atteint : ${SPENT} \$ ≥ ${MAX_COST} \$ (MAX_COST) — campagne interrompue proprement, relancer pour continuer" 10
  fi
done

die "limite de $MAX_TURNS tours sans COMPLETE → voir $H/PROGRESS.md" 6
