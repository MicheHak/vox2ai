# project.sh — TOUT ce que le harness sait du projet hôte. Sourcé par loop.sh.
#
# `loop.sh` et `digest.py` ne mentionnent aucun projet : pour porter le harness
# ailleurs, on copie le dossier entier et on lance `./harness/init.sh`, qui
# régénère CE fichier et une campagne vierge. Voir `README.md`.
#
# Chaque réglage reste surchargeable à la volée :
#   TEST_CMD="npm test" ./harness/loop.sh
#
# ── Valeurs pour VoxLocal (C# 12 / .NET 8 / WPF, Windows, Git Bash) ──

# Nom affiché dans la bannière de démarrage.
PROJECT_NAME="${PROJECT_NAME:-VoxLocal}"

# Adaptateurs et examen du moteur : voir README.md. Le lancement choisit
# explicitement Codex ou Claude ; les modèles vides utilisent le défaut du CLI.
AGENT_BIN="${AGENT_BIN:-claude}"
AGENT_PROVIDER="${AGENT_PROVIDER:-auto}"
COLLAB_MODE="${COLLAB_MODE:-solo}"
REVIEW_PROVIDER="${REVIEW_PROVIDER:-other}"
CLAUDE_BIN="${CLAUDE_BIN:-claude}"
CODEX_BIN="${CODEX_BIN:-codex}"
MODEL="${MODEL:-}"
AUDIT="${AUDIT:-1}"
# Leçon de la campagne « audit Astra » (166,53 $ en 3 sessions) : le rédacteur sur
# le modèle le plus capable, le RELECTEUR sur un modèle plus léger — relire un diff
# n'exige pas d'écrire le code, et le défaut du CLI est le modèle le plus cher.
# Mesuré : le coût de campagne divisé par deux, sans perte de constats.
AUDIT_MODEL="${AUDIT_MODEL:-sonnet}"
CLAUDE_REVIEW_MODEL="${CLAUDE_REVIEW_MODEL:-}"
CODEX_REVIEW_MODEL="${CODEX_REVIEW_MODEL:-}"
AUDIT_MAX_ROUNDS="${AUDIT_MAX_ROUNDS:-3}"

# Budget d'appels d'outils de l'EXAMINATEUR (défaut du moteur : 30). Relevé après
# l'examen de [L2a] du 13/09/2026, coupé à 31 appels sans avoir rendu de verdict :
# sur une tâche de MIGRATION, le relecteur compare deux états d'un fichier, rejoue
# la suite et fait du ménage de build — 30 ne suffit pas, et un examen coupé est
# un commit non relu qui passe pour relu. Sans effet sur le rédacteur
# (AGENT_MAX_TURNS, 80).
AUDIT_MAX_TURNS="${AUDIT_MAX_TURNS:-60}"

# ── Réglages du moteur ≥ 2.0 (portés le 11/09/2026, valeurs = défauts du gabarit) ──
# Commit par le parent pour Codex, par l'agent pour Claude ; surcharge explicite possible.
COMMIT_MODE="${COMMIT_MODE:-auto}"
# Sauvetages et pannes d'infrastructure tolérés par session avant arrêt (code 15).
RESCUE_MAX="${RESCUE_MAX:-3}"
INFRA_FAILURE_MAX="${INFRA_FAILURE_MAX:-3}"
RESCUE_LOG_MODE="${RESCUE_LOG_MODE:-commits}"
# Durée maximale d'une session (code 14) ; 0 exige ALLOW_UNLIMITED=1.
MAX_WALL_MINUTES="${MAX_WALL_MINUTES:-120}"

# Filet de sécurité sur la facture d'UNE session (0 = aucun plafond, le défaut du
# moteur). Vérifié en fin de tour, sur un arbre PROPRE : l'arrêt (code 10) ne perd
# jamais de travail, la session suivante reprend où elle s'est arrêtée. Repère :
# la campagne Astra a coûté 95,71 $ puis 61,22 $ puis 9,60 $ par session.
# Relever ou remettre à 0 librement : MAX_COST=0 ./harness/loop.sh
MAX_COST="${MAX_COST:-60}"
ALLOW_UNLIMITED="${ALLOW_UNLIMITED:-0}"
# Contexte obligatoire hors budget : `warn` prévient, `fail` arrête (code 16).
CONTEXT_POLICY="${CONTEXT_POLICY:-warn}"
# Vérification d'authentification des fournisseurs au préflight.
PROVIDER_PREFLIGHT="${PROVIDER_PREFLIGHT:-auto}"
# Secondes accordées à l'arrêt d'un arbre de processus et à sa confirmation ;
# au-delà, code 18 et marqueur logs/stop-unconfirmed (cf. --confirm-stopped).
STOP_TIMEOUT="${STOP_TIMEOUT:-10}"
# Commandes de préflight propres à l'agent et à l'examinateur (vides = aucune).
AGENT_PREFLIGHT_CMD="${AGENT_PREFLIGHT_CMD:-}"
REVIEW_PREFLIGHT_CMD="${REVIEW_PREFLIGHT_CMD:-}"
# Le bac à sable de Codex peut exécuter l'agent sous un AUTRE compte que le
# propriétaire des fichiers (c'est le cas sous Windows) : Git refuse alors toute
# commande (« dubious ownership ») et l'examinateur signe tout en aveugle.
# `on` pose safe.directory dans l'environnement du shell de l'agent, rien d'écrit.
CODEX_GIT_SAFE_DIRECTORY="${CODEX_GIT_SAFE_DIRECTORY:-on}"

# Tableaux Bash : chaque élément reste un argument, même avec des espaces.
CODEX_EXTRA_ARGS=()
CODEX_REVIEW_EXTRA_ARGS=()
CODEX_WRITABLE_DIRS=()
CODEX_DISABLED_MCP_SERVERS=()
CLAUDE_EXTRA_ARGS=()
CLAUDE_REVIEW_EXTRA_ARGS=()
CONTEXT_FILES=("windows/CLAUDE.md")

# Préfixe des messages de commit que la BOUCLE écrit elle-même (sauvetages,
# dette de relecture) — pour qu'ils se rangent dans la convention du dépôt.
COMMIT_PREFIX="${COMMIT_PREFIX:-ia}"

# Commande à jouer AVANT toute compilation. Ici l'app est en instance unique et
# verrouille ses propres DLL : un build échoue tant qu'elle tourne. Sur un
# projet sans application à arrêter — ou hors Windows — mettre `true`.
STOP_APP="${STOP_APP:-powershell.exe -NoProfile -Command \"Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue\"}"

# Le SDK .NET est en installation utilisateur, hors PATH, sur cette machine.
DOTNET="${DOTNET:-$LOCALAPPDATA/Microsoft/dotnet/dotnet.exe}"

# Jouer la suite de tests : code de sortie 0 = tout vert. C'est ce qui autorise
# un sauvetage, ce qui vérifie chaque tour, et ce qui tranche une revendication
# de fin de campagne. Injectée telle quelle dans la consigne de l'agent.
TEST_CMD="${TEST_CMD:-$STOP_APP; \"$DOTNET\" test windows/Tests/VoxLocal.Tests.csproj --nologo -v q}"

# Compilation SEULE, facultative : sert uniquement à être citée dans la consigne
# (`dotnet test` compile déjà). Laisser vide si les tests suffisent.
BUILD_CMD="${BUILD_CMD:-$STOP_APP; \"$DOTNET\" build windows/VoxLocal.csproj -c Release --no-restore}"

# Texte libre ajouté à la consigne de CHAQUE tour : les contraintes que l'agent
# doit connaître sans avoir à les découvrir. Garder court — c'est du contexte
# payé à chaque tour. Vide sur un projet sans piège d'environnement.
#
# ⚠ Surtout PAS `PROJECT_NOTES="${PROJECT_NOTES:-…}"` pour un texte de plusieurs
# lignes : le `word` d'un `${var:-word}` subit le traitement des quotes, donc
# une seule apostrophe (« l'application ») ouvre une chaîne qui avale le `}` et
# casse le fichier — silencieusement, puisque tout ce qui suit disparaît alors.
if [ -z "${PROJECT_NOTES:-}" ]; then
  PROJECT_NOTES="- ⚠ Arrêter VoxLocal AVANT toute compilation (instance unique + verrous de
  fichiers) ; ne PAS relancer VoxLocal ensuite — les tests suffisent.
- Le build doit rester à 0 avertissement (analyseurs actifs, TreatWarningsAsErrors) :
  ne jamais affaiblir un analyseur pour verdir.
- Tu n'as PAS le réseau. N'écris jamais un identifiant de modèle tiers, une capacité
  de fournisseur ni une EMPREINTE de modèle que tu ne peux pas vérifier : une valeur
  inventée est une panne silencieuse. Les transports externes passent par des doubles
  (faux HttpMessageHandler, faux stockage, petites archives synthétiques).
- Aucune dépendance NuGet nouvelle.
- Jamais une clé, une URL portant une clé, un texte utilisateur ni des pixels au
  journal (§13) : longueurs, dimensions, poids et durées seulement.
- Localisation (§18) : SEULES les chaînes VISIBLES se localisent. Les journaux, les
  commentaires, les messages de commit, les noms de tests et les rapports d'autotest
  (CorrectionSelfTest, PowerSelfTest) restent en français — les traduire serait une
  régression, pas un oubli.
- ModelSetLayout.RemoveStagings ne se modifie PAS : le partiel de reprise vit dans
  models/.partial/, hors des stagings, pour que le contrat transactionnel d'AST-09b
  (§3.4) reste littéralement inchangé. Aucune borne existante ne se relâche.
- ai.enabled reste FAUX par défaut (§7.12.1) : seule une clé réellement saisie le
  passe à vrai. Une clé ne va JAMAIS dans settings.json, toujours dans CredentialStore
  (DPAPI, un fichier par prestataire, §7.18.7).
- Un écran ne s'annonce jamais « enregistré » sans un PersistResult réussi (§9.7).
- DEUX TESTS CLIGNOTENT (rouges au 1er passage, verts au 2nd), connus depuis le 28/08 :
  NoteBubbleRestTests.LaBullePlusRecenteNEstJamaisGelee et
  NoteBubbleSmokeTests.Le_clic_inserer_ne_gele_pas_la_boucle_de_messages. Ce ne sont
  PAS des régressions de cette campagne : rejouer la suite avant de conclure, et ne
  jamais les neutraliser pour verdir.
- Ne jamais neutraliser un test (Skip, assertion vidée, fichier supprimé) : un test
  légitime qui échoue, c'est le code qu'on corrige. Un état Failed=false ou un
  message de journal ne sont JAMAIS la preuve qu'un effet a eu lieu."
fi

# LISTER les tests sans les jouer, pour le garde-fou « leur nombre ne descend
# jamais » (la triche la plus fréquente d'un agent : supprimer un test gênant).
COLLECT_CMD="${COLLECT_CMD:-$STOP_APP; \"$DOTNET\" test windows/Tests/VoxLocal.Tests.csproj --list-tests --nologo}"

# Une ligne de la sortie ci-dessus = UN test. Le réglage le plus délicat d'un
# portage : ancré ici sur l'indentation de 4 espaces de `--list-tests`, sans
# quoi la ligne de build « VoxLocal.Tests -> …dll » et l'en-tête « Série de
# tests… » comptent aussi (mesuré : 275 au lieu de 273) — et un tour sans
# rebuild ferait croire à des tests supprimés. Vérifier le compte à la main
# avant de lancer une campagne : la boucle prévient si elle en trouve 0.
COLLECT_PATTERN="${COLLECT_PATTERN:-^    VoxLocal\\.Tests\\.}"

# Chemins dont un changement rend le comptage des tests possiblement caduc :
# ailleurs, un test ne peut pas disparaître, donc on économise un build entier.
# EXPRESSION RÉGULIÈRE (ERE), pas un glob : une alternance `|` passée par
# variable dans un motif de `case` ne s'évalue PAS — vérifié, ça rendait le
# garde-fou muet au lieu de le déclencher.
TEST_PATHS_RE="${TEST_PATHS_RE:-(^|/)Tests/|\\.csproj$}"

# Chemins de code PRODUIT — sert au SIGNAL « commité sans test neuf » (ligne
# `SANS-TEST` de `turns.tsv`), qui ne doit se déclencher que là où un test était
# concevable. Un tour de spec, de journal ou de fichier de build
# (`Directory.Build.props`, `.editorconfig`, `.sln`) n'a rien à tester : sans ce
# filtre, il criait pour un tour sur trois et la file de relecture devenait du
# bruit. Les chemins de test en sont retranchés par `TEST_PATHS_RE`.
# Laisser VIDE pour signaler TOUT commit sans test neuf (comportement d'origine).
CODE_PATHS_RE="${CODE_PATHS_RE:-\\.(cs|xaml)$}"

# L'objectif GELÉ : réécrit par l'agent ⇒ arrêt immédiat (code 2). Le sha de
# l'ensemble est pris au démarrage et comparé après chaque tour.
PROTECTED_FILES="${PROTECTED_FILES:-harness/SPEC.md windows/docs/PLAN-31-ONBOARDING.md}"

# Fichiers fragiles à BOM UTF-8 obligatoire (code 8 si le BOM saute). Piège
# PROPRE À CE DÉPÔT : les outils d'édition retirent le BOM, et sans lui
# `build.ps1` et l'installeur Inno cassent. Laisser VIDE sur un projet qui n'a
# pas ce problème — le garde-fou se désactive alors de lui-même.
BOM_REQUIRED_FILES="${BOM_REQUIRED_FILES:-windows/scripts/build.ps1 windows/scripts/build-velopack.ps1 windows/installer/VoxLocal.iss}"

# Rappel affiché quand la campagne se termine (l'app a été tuée à chaque tour).
FINISH_HINT="${FINISH_HINT:-Pense à relancer VoxLocal : windows/bin/Release/net8.0-windows/win-x64/VoxLocal.exe}"

# Vérifications de préflight propres au projet — appelée par loop.sh si elle
# existe. Utiliser `die "message"` pour refuser le démarrage. Facultative : la
# supprimer sur un projet dont les outils sont dans le PATH.
project_preflight() {
  [ -x "$DOTNET" ] || [ -f "$DOTNET" ] || die "dotnet introuvable : $DOTNET"
}

# Assainissement joué par la boucle AVANT CHAQUE vérification (moteur ≥ 2.3),
# best-effort : tue les résidus qui fabriquent de FAUX ROUGES. Ici, la seule
# cause mesurée est une instance VoxLocal encore vivante (instance unique +
# verrous de DLL) : on rejoue STOP_APP. Les workers `testhost` ne sont PAS tués :
# d'autres fenêtres VS Code jouent la même suite en parallèle sur cette machine.
project_preverify() {
  eval "$STOP_APP" >/dev/null 2>&1
  true
}

# Refus nominal des outils : avec --dangerously-skip-permissions, la denylist
# est la SEULE barrière (leçon §7.14.4 du dépôt : une allowlist ne fait que
# pré-approuver, elle n'interdit rien). Réseau et serveurs MCP refusés.
DISALLOWED="${DISALLOWED:-WebFetch WebSearch Artifact CronCreate CronList CronDelete Workflow SendMessage PushNotification RemoteTrigger ToolSearch mcp__voxlocal mcp__claude_ai_Linear mcp__claude_ai_Sentry mcp__claude_ai_higgsfield mcp__claude_ai_Gmail mcp__keyword-planner mcp__google-ads}"

# Motifs Claude à espaces : la publication reste réservée à la clôture humaine.
# Avec Codex, ces refus ne se transposent pas : voir l'adaptateur dans README.md.
DISALLOWED_PATTERNS="${DISALLOWED_PATTERNS:-Bash(git push:*)|Bash(gh pr create:*)|Bash(gh pr merge:*)|Bash(gh release:*)}"
