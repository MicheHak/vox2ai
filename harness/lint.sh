#!/usr/bin/env bash
# lint.sh — fait RESPECTER les deux règles absolues du harness.
#
#   RÈGLE 1 — GÉNÉRICITÉ. Aucune modification du harness ne doit le rendre
#   dépendant du projet hôte. Le moteur ne nomme jamais le projet, ses outils,
#   ses chemins. Tout ce qui est spécifique vit dans `project.sh` et dans la
#   campagne (SPEC.md, TODO.md, prompt.md, PROGRESS.md, DECISIONS.md, BUGS.md).
#
#   RÈGLE 2 — PORTABILITÉ. Toute modification doit rester valable sous Windows
#   (Git Bash), macOS (bash 3.2, outils BSD) et Linux (GNU). Pas de construction
#   bash 4, pas de drapeau GNU sans repli.
#
# Ces règles ne tiennent pas par la bonne volonté : une phrase dans un README ne
# se déclenche jamais. Ce fichier les vérifie, `selftest.sh` le joue, et
# `loop.sh --check` prévient. Il ne coûte rien : c'est du grep.
#
#   ./harness/lint.sh          # 0 = conforme, 1 = violation
#   ./harness/lint.sh -q       # silencieux sauf violation
#
# Ajouter une exception se fait ICI, avec la raison — jamais en silence.

set -uo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)" || exit 1
H="$(basename "$HERE")"
cd "$HERE/.." || exit 1
QUIET=0; [ "${1:-}" = "-q" ] && QUIET=1

fail=0
say()  { [ "$QUIET" -eq 1 ] || printf '%s\n' "$*"; }
bad()  { printf '  ✘ %s\n' "$*" >&2; fail=1; }
hits() { printf '%s\n' "$1" | sed 's/^/      /' >&2; }

# Un contrôle qui ne peut pas s'exécuter doit CRIER, jamais passer pour vert.
# `grep … || true` avale aussi bien « rien trouvé » (code 1) qu'un plantage
# (code ≥ 2) : c'est ainsi que la recherche du nom de projet est restée inerte
# sans que rien ne le dise — le `grep -iF` de Git Bash 3.0 meurt en core dump
# sur cette combinaison précise de drapeaux (mesuré le 30/07).
scan() {   # $@ = arguments de grep ; rend les lignes trouvées, échoue si grep casse
  local out rc
  out="$(grep "$@" 2>&1)"; rc=$?
  if [ "$rc" -ge 2 ]; then
    bad "le contrôle n'a pas pu s'exécuter (grep code $rc) — il ne peut PAS être considéré comme vert"
    hits "grep $* → ${out:-aucune sortie}"
    return 2
  fi
  printf '%s' "$out"
  return 0
}

# ── Le partage des fichiers ────────────────────────────────────────────────
# STRICT : ne doit nommer NI le projet, NI aucun outil de build. C'est le cœur
#          générique, celui qui se copie tel quel.
# MULTI  : peut nommer PLUSIEURS piles (c'est même son rôle : init.sh propose
#          des réglages par pile, le tableau de bord reconnaît les sorties de
#          plusieurs runners) mais jamais le projet hôte.
# Le reste — project.sh et les fichiers de campagne — est spécifique par nature
# et n'est pas vérifié.
#
# Les DEUX DOCS du moteur (README.md, PORTAGE.md) sont dans MULTI : elles
# citent forcément des outils de build (c'est leur sujet), mais un exemple
# emprunté au projet d'origine y ferait voyager son nom dans tous les kits —
# et PORTAGE.md est précisément la page qu'on est tenté d'illustrer avec le
# dépôt qu'on a sous les yeux. Elles ne sont PAS dans sh_files() : les
# contrôles de portabilité ne portent que sur les `.sh`.
STRICT="loop.sh digest.py"
MULTI="init.sh selftest.sh fake-agent.sh lint.sh monitor-test.js harness-monitor.html README.md PORTAGE.md"

exists() { [ -f "$H/$1" ]; }
strict_files() { local f; for f in $STRICT; do exists "$f" && echo "$H/$f"; done
                 ls "$H"/templates/*.md "$H"/templates/commands/*.md 2>/dev/null; }
multi_files()  { local f; for f in $MULTI; do exists "$f" && echo "$H/$f"; done; }
all_files()    { strict_files; multi_files; }
sh_files()     { local f; for f in $STRICT $MULTI; do
                   case "$f" in *.sh) exists "$f" && echo "$H/$f";; esac; done; }

# ── L'exception, et son unique forme ────────────────────────────────────────
# Deux fichiers contiennent délibérément des motifs interdits : ce linter (sa
# table de règles) et le banc (ses données de test, qui injectent chaque
# violation pour vérifier qu'elle est bien vue). Les exclure en bloc les
# priverait de tout contrôle. On neutralise donc des RÉGIONS explicitement
# encadrées — visibles dans le fichier, à la ligne près :
#
#     # lint-ignore-begin : <la raison, en clair>
#     …
#     # lint-ignore-end
#
# Les lignes sont VIDÉES, pas supprimées : les numéros de ligne du rapport
# restent justes. Toute autre partie du fichier reste vérifiée.
strip_ignored() { awk '/# lint-ignore-begin/{s=1} {print (s ? "" : $0)} /# lint-ignore-end/{s=0}' "$1"; }

# Cherche un motif dans le CODE des scripts : régions neutralisées retirées,
# lignes de commentaire retirées (un motif cité dans un commentaire ne s'exécute
# pas). Rend « fichier:ligne:contenu ».
grep_code() {   # $1 = motif ERE
  local f h rc=0
  for f in $(sh_files); do
    h="$(strip_ignored "$f" | grep -nE "$1")"; rc=$?
    [ "$rc" -ge 2 ] && { bad "contrôle inexécutable sur $f (grep code $rc)"; continue; }
    [ -n "$h" ] && printf '%s\n' "$h" | sed "s|^|$f:|"
  done | grep -vE '^[^:]+:[0-9]+:[[:space:]]*#' || true
}

# ══ RÈGLE 1 ════════════════════════════════════════════════════════════════
say "── Règle 1 : le harness reste générique ──"

# 1a. Le nom du projet hôte. Il est DÉDUIT (PROJECT_NAME de project.sh, et le
#     nom du dossier du dépôt) : la règle s'applique donc d'elle-même sur
#     n'importe quel projet, sans liste à tenir à jour.
names=""
if [ -f "$H/project.sh" ]; then
  pn="$(bash -c ". '$H/project.sh' 2>/dev/null; printf '%s' \"\${PROJECT_NAME:-}\"" 2>/dev/null)"
  names="$pn $(basename "$PWD")"
fi
for n in $names; do
  # Trop court ou trop générique : un mot comme « test » matcherait partout.
  [ "${#n}" -ge 4 ] || continue
  case "$(printf '%s' "$n" | tr 'A-Z' 'a-z')" in
    harness|test|tests|projet|project|agent|loop|main|src|app) continue ;;
  esac
  # ⚠ PAS `-F` avec `-i` : le grep de Git Bash meurt en core dump sur cette
  # combinaison. On échappe donc les métacaractères et on cherche en -E.
  # FRONTIÈRES DE MOT (alphanum + tiret) obligatoires : un worktree dont le
  # nom était un MORCEAU d'un nom de cas du banc matchait en sous-chaîne —
  # faux positif garanti pour tout dossier dont le nom est un fragment d'un
  # identifiant légitime du moteur. (Et ne JAMAIS écrire dans un commentaire
  # du moteur un nom de dossier plausible : ces fichiers sont scannés aussi —
  # ce correctif a dû être réécrit deux fois pour cette raison précise.)
  esc="$(printf '%s' "$n" | sed 's/[][\\.^$*+?(){}|]/\\&/g')"
  # Les RÉGIONS NEUTRALISÉES valent ici aussi, et pas seulement dans les
  # scripts : la règle 4 doit nommer le dépôt du moteur pour être applicable,
  # et ce dépôt porte forcément un nom de projet. Sans cette exception, le
  # moteur ne pourrait pas écrire sa propre adresse de remontée. L'exception
  # reste visible dans le fichier, à la ligne près, et tout le reste du fichier
  # continue d'être vérifié.
  found=""
  for f in $(all_files); do
    h="$(strip_ignored "$f" | grep -E "(^|[^A-Za-z0-9-])$esc([^A-Za-z0-9-]|\$)")"; rc=$?
    if [ "$rc" -ge 2 ]; then
      bad "le contrôle n'a pas pu s'exécuter sur $f (grep code $rc) — il ne peut PAS être considéré comme vert"
      continue
    fi
    [ -n "$h" ] && found="$found$f
"
  done
  if [ -n "$found" ]; then
    bad "le nom du projet « $n » apparaît dans le moteur ou les gabarits :"
    hits "$found"
    printf '      → le déplacer dans project.sh (PROJECT_NAME, PROJECT_NOTES, FINISH_HINT)\n' >&2
  fi
done

# 1b. Les outils de build. Interdits dans le cœur STRICT et dans les gabarits :
#     un moteur qui sait ce qu'est un `.csproj` n'est plus générique. Autorisés
#     dans MULTI, dont c'est précisément le rôle (init.sh propose une commande
#     par pile, le tableau de bord lit plusieurs formats de sortie de tests).
TOOLCHAIN='dotnet|csproj|msbuild|nuget|xunit|\bnpm |yarn |pnpm |package\.json|node_modules|\bjest\b|vitest|mocha|pytest|\bcargo |gradlew|\bmaven\b|\bmvn |go\.mod|Gemfile|composer\.json|\.sln\b'
found="$(scan -rinE "$TOOLCHAIN" $(strict_files))"
if [ -n "$found" ]; then
  bad "un outil de build est nommé dans le cœur générique ou dans un gabarit :"
  hits "$found"
  printf '      → le moteur ne connaît que TEST_CMD / BUILD_CMD / COLLECT_CMD (project.sh)\n' >&2
fi

[ "$fail" -eq 0 ] && say "  ✔ aucun nom de projet ni d'outil de build dans le moteur"

# ══ RÈGLE 2 ════════════════════════════════════════════════════════════════
r1=$fail
say "── Règle 2 : Windows (Git Bash), macOS (bash 3.2, BSD), Linux (GNU) ──"

# Chaque motif a coûté quelque chose à quelqu'un. Le message dit le remplacement.
check() {   # $1 = motif ERE, $2 = explication
  local found
  found="$(grep_code "$1")"
  [ -z "$found" ] && return 0
  bad "$2"
  hits "$found"
}

# lint-ignore-begin : la table des règles CITE chaque motif interdit ; sans
# cette exception, le linter échouerait sur chacune de ses propres lignes.

check 'declare -A'                      'tableaux associatifs : bash 4 uniquement (macOS a bash 3.2) → deux tableaux indexés, ou une chaîne'
check '\b(mapfile|readarray)\b'         'mapfile/readarray : bash 4 → while read -r'
check '\$\{[A-Za-z_][A-Za-z0-9_]*(\^\^|,,)' 'conversion de casse ${v^^} : bash 4 → tr'
check '[^0-9&>]&>[^&]'                  '&> : redirection bash 4 → >fichier 2>&1'
check '\|&'                             '|& : bash 4 → 2>&1 |'
check 'sed -i[[:space:]]'               "sed -i sans suffixe : GNU l'accepte, BSD exige un argument → sed -i.bak … && rm -f ….bak"
check 'readlink -f'                     'readlink -f : absent de macOS → cd "$(dirname "$0")" && pwd'
check 'grep -[a-zA-Z]*P'                'grep -P : absent du grep BSD → grep -E'
check 'date (-d|--date)'                'date -d : GNU uniquement → passer un horodatage, ou date +%s'
check 'stat -c'                         'stat -c : GNU uniquement (BSD : stat -f) → éviter, ou tester les deux'
check 'sort -[a-zA-Z]*V'                'sort -V : GNU uniquement'
check 'xargs -[a-zA-Z]*r'               'xargs -r : GNU uniquement → tester la vacuité avant'
check 'head -n -'                       'head -n -N : GNU uniquement → sed'
check 'cp --|mv --|rm --[a-z]'          'options longues GNU sur cp/mv/rm : absentes de BSD'
check 'mktemp -p'                       'mktemp -p : GNU uniquement → TMPDIR'
check '\btac\b'                         'tac : GNU uniquement → sed -n 1!G;h;$p'
# Les intervalles {n,m} sont de l'ERE POSIX, mais awk BSD < 2019 (macOS ≤ 10.15)
# et mawk < 2020 (Ubuntu ≤ 22.04) les prennent À LA LETTRE : le motif ne matche
# plus rien et le garde-fou qui s'en sert devient muet sans le dire (vécu :
# todo_ids). grep -E les supporte partout ; dans un regex awk, on écrit x? x?.
check '(match\(|~ */)[^#]*\{[0-9]+,[0-9]*\}' 'intervalle {n,m} dans un regex awk : awk BSD < 2019 et mawk < 2020 le prennent à la lettre → [a-z][a-z]?[a-z]?'
# `sha256sum` en position de COMMANDE (pas dans un `command -v`, qui est le test
# de disponibilité légitime) : il faut passer par la fonction sha256() et son
# repli `shasum`, sinon le harness ne tourne pas sur un Mac.
check '(^|[;&|][[:space:]]*)sha256sum[[:space:]]' 'sha256sum appelé en direct : passer par la fonction sha256() (repli shasum sous macOS)'
# lint-ignore-end

# Le tableau VIDE sous `set -u` fait échouer bash 3.2 : "${a[@]}" doit s'écrire
# ${a[@]+"${a[@]}"}. On retire d'abord les formes DÉJÀ protégées, puis on
# cherche ce qui reste. `${#a[@]}` (le compte) est sûr et n'est pas visé.
leftover=""
for f in $(sh_files); do
  h="$(strip_ignored "$f" \
       | sed -E 's/\$\{[A-Za-z_][A-Za-z0-9_]*\[@\]\+"\$\{[A-Za-z_][A-Za-z0-9_]*\[@\]\}"\}//g' \
       | grep -nE '"\$\{[A-Za-z_][A-Za-z0-9_]*\[@\]\}"' | sed "s|^|$f:|" \
       | grep -vE '^[^:]+:[0-9]+:[[:space:]]*#' || true)"
  [ -n "$h" ] && leftover="$leftover$h
"
done
leftover="$(printf '%s' "$leftover" | grep . || true)"
if [ -n "$leftover" ]; then
# lint-ignore-begin : le message d'erreur CITE la forme interdite, forcément.
  bad 'expansion de tableau non protégée : "${a[@]}" échoue sur un tableau VIDE en bash 3.2 (macOS) avec set -u'
  hits "$leftover"
  printf '      → écrire ${a[@]+"${a[@]}"}\n' >&2
# lint-ignore-end
fi

# Un script sans shebang portable finit exécuté par le sh du système.
for f in $(sh_files); do
  head -1 "$f" | grep -q '^#!/usr/bin/env bash$' || bad "shebang non portable dans $f (attendu : #!/usr/bin/env bash)"
done

[ "$fail" -eq "$r1" ] && say "  ✔ aucune construction bash 4 ni drapeau GNU sans repli"

# ══ RÈGLE 3 ════════════════════════════════════════════════════════════════
# Le moteur ne se corrige qu'à sa SOURCE. `init.sh --export` dépose un
# `ENGINE.manifest` : sa PRÉSENCE dit « cette installation est une copie ».
# Corrigé dans une copie, un changement se perd au portage suivant et diverge
# en silence de tous les autres projets — sans que rien ne le dise.
#
# L'adresse de la source est une DONNÉE du manifeste, jamais un nom écrit dans
# le moteur : l'inverse violerait la règle 1.
#
# Pas de manifeste = c'est la source, il n'y a rien à faire respecter.
r2=$fail
MANIFEST="$H/ENGINE.manifest"
if [ -f "$MANIFEST" ]; then
  say "── Règle 3 : le moteur ne se corrige qu'à sa source ──"
  if command -v sha256sum >/dev/null 2>&1;  then sha256() { sha256sum "$@"; }
  elif command -v shasum >/dev/null 2>&1;   then sha256() { shasum -a 256 "$@"; }
  else                                           sha256() { echo "indisponible  -"; }
  fi
  drift=""
  while read -r want rel; do
    # Manifeste possiblement en CRLF (checkout Windows) : sans ce strip, le `\r`
    # colle au chemin et TOUT le moteur passe pour « (supprimé) » (cf. loop.sh).
    rel="${rel%$'\r'}"
    case "$want" in ''|\#*) continue ;; esac
    [ -n "$rel" ] || continue
    if [ ! -f "$H/$rel" ]; then
      drift="$drift      $rel (supprimé)
"
    elif [ "$(tr -d '\r' < "$H/$rel" | sha256 | cut -d' ' -f1)" != "$want" ]; then
      drift="$drift      $rel
"
    fi
  done < "$MANIFEST"
  if [ -n "$drift" ]; then
    src="$(sed -n 's/^# source  *: *//p' "$MANIFEST" | head -1)"
    rem="$(sed -n 's/^# remote  *: *//p' "$MANIFEST" | head -1)"
    bad "le MOTEUR a été modifié dans une COPIE — ces fichiers ont divergé :"
    printf '%s' "$drift" >&2
    printf '      → corriger à la SOURCE, pas ici : %s\n' "${src:-inconnue}" >&2
    [ -n "$rem" ] && printf '        (%s)\n' "$rem" >&2
    printf '        y rejouer ./lint.sh && ./selftest.sh, puis redéployer :\n' >&2
    printf '          bash <source>/init.sh --export "$PWD/%s"\n' "$H" >&2
    printf '      → sinon : « git checkout -- %s/ » pour rendre cette copie conforme\n' "$H" >&2
  else
    say "  ✔ moteur conforme à sa source${src:+ ($src)}"
  fi
fi

if [ "$fail" -ne 0 ]; then
  if [ "$fail" -ne "$r2" ]; then
    printf '\n❌ Le moteur a été modifié dans une copie (règle 3, cf. README.md).\n' >&2
  else
    printf '\n❌ Le harness viole une de ses règles absolues (cf. README.md).\n' >&2
  fi
  exit 1
fi
say "✔ harness conforme : générique, portable, et fidèle à sa source"
