# PLAN 26 — L'IA sans clé API : passer la retouche, la question et la correction par le compte de l'utilisateur

> ⚠️ **CADUC — les décisions du §2 sont ANNULÉES le jour même (28/08/2026, soir).**
> Le cap produit a changé : VoxLocal vise l'utilisateur final **non technique**, pour qui
> installer, authentifier et maintenir un CLI est rédhibitoire — et le plancher de ~8,5 s
> mesuré au §3 est l'inverse du « rapide et performant » demandé. Décision inverse actée :
> les trois chemins de texte **restent sur l'API directe** et s'ouvrent à **plusieurs
> prestataires** — voir `PLAN-27-MULTI-PRESTATAIRES-IA.md`, qui remplace ce plan.
> Ce qui SURVIT de ce document : les **mesures du §3** (elles motivent précisément le
> revirement) et l'**abstraction du §4** (transport enfichable), dont l'axe devient
> « API enfichables » au lieu de « CLI enfichables ». Rien n'avait été codé.

> **Statut au 28/08/2026 : DÉCISIONS PRISES, MESURES FAITES, RIEN DE CODÉ.**
> Déclencheur : un `401 — clé API refusée` sur trois questions d'affilée (journal du 28/08,
> 08:47-08:48), et le constat de l'utilisateur : « je croyais qu'on avait arrêté la clé API ».
> Il avait raison — mais pour les **actions** seulement (révision D1′ du 26/07). Ce plan étend
> la même logique à tout le reste. Document autoportant.

---

## 1. Le constat — trois chemins IA, deux transports, une confusion légitime

| Fonction | Service | Transport aujourd'hui | Clé API |
|---|---|---|---|
| Retouche IA d'une bulle (§7.12) | `AiRewriteService` | API Anthropic directe | **oui** |
| Retouche / question sur sélection (§7.13, Ctrl+&) | `AiRewriteService` | API Anthropic directe | **oui** |
| Correction auto des dictées (§7.15) | `AiRewriteService` | API Anthropic directe | **oui** |
| Actions déléguées (§7.14, bouton « Agir ») | `ClaudeCodeAgent` | CLI `claude -p` → **compte de l'utilisateur** | non |
| `ask_user` (lot 14) | `McpStdioBridge` | VoxLocal est **serveur** MCP (sens inverse) | non |

La révision **D1′** (26/07, en tête de `PLAN-19`) avait retiré la clé API des **actions**, au motif
que les connecteurs sont déjà autorisés côté compte. Les trois premières lignes n'ont jamais
suivi : elles exigent toujours une clé, stockée en DPAPI (`credentials.dat`, §7.12.2), et
tombent en `401` dès qu'elle expire — sans que rien de la chaîne de dictée ne soit en cause
(vérifié : la campagne « mémoire-perf » n'a touché aucun fichier de ce chemin).

## 2. Décisions de l'utilisateur (28/08/2026) — GELÉES

1. **Transport unique : le compte Claude**, via le CLI, pour la retouche, la question **et**
   la correction automatique. Plus de clé API sur ces chemins.
2. **Objectif d'architecture** : ne pas câbler Claude en dur. La cible est un **transport
   d'agent enfichable** — Claude Code d'abord, puis d'autres CLI déjà authentifiés sur la
   machine (Codex/ChatGPT, etc.). C'est la raison d'être du §4.
3. La correction automatique passe elle aussi par ce transport, **malgré la latence mesurée
   au §3** — risque assumé, encadré par le §5.3.

## 3. Mesures — faites le 28/08 sur la machine de l'utilisateur

Retouche réelle (« mets cette phrase au passé »), modèle `claude-haiku-4-5`, prompt par stdin :

| Transport | Essais | Verdict |
|---|---|---|
| CLI `claude -p`, MCP chargés | 11 098 / 11 415 / 11 512 ms | ~**11,3 s** |
| CLI `claude -p --strict-mcp-config` | 9 204 / 8 586 / 8 320 ms | ~**8,7 s** |
| API directe (Haiku, pour mémoire) | — | ~**1-2 s** |

**Trois enseignements** :

- Le chargement des serveurs MCP coûte **~2,5 s** et n'apporte RIEN à une retouche sans outil.
- Le plancher incompressible est **~8,5 s** : démarrage `cmd.exe` → `node` → CLI. Aucun réglage
  ne le fera descendre ; le CLI n'offre pas de mode résident.
- Le résultat est correct et stable (« Je suis allé au marché et j'ai acheté du pain. »).

**Piège rencontré en mesurant** (déjà connu du dépôt, re-confirmé) : le prompt DOIT passer par
**stdin**. Passé en argument, il est avalé par le `--disallowedTools` variadique qui le précède
— la commande échoue avec « Permission deny rule "Réécris" matches no known tool ».

## 4. Conception — un transport enfichable, pas un remplacement en dur

L'erreur à ne pas commettre : remplacer `AiRewriteService` par `ClaudeCodeAgent`. La décision 2
exige une **interface**, dont Claude Code est la première implémentation.

```
IAiTransport                      ← nouvelle abstraction (nom à figer en spec)
  ├─ ClaudeCliTransport           ← CLI `claude -p`, compte de l'utilisateur   [ce plan]
  ├─ AnthropicApiTransport        ← l'actuel AiRewriteService, CONSERVÉ mais non câblé
  └─ (Codex/autres)               ← plus tard, même contrat                    [hors lot]
```

Le contrat porte ce dont les trois usages ont besoin, et rien d'autre : `RewriteAsync`,
`AskAsync`, `CorrectAsync`, plus `IsAvailable` et un statut d'échec typé (le fail-open du
§7.15 en dépend).

**Ce qui est déjà acquis et se réutilise tel quel** (vérifié dans le code) :

- Le **répertoire de travail isolé** : dossier vide, sans `CLAUDE.md`, sans `.claude/`, sans
  serveur MCP de projet (`ClaudeCodeAgent.WorkingDirectory`, §7.14.4 règle 5). Une retouche ne
  peut donc pas hériter du contexte d'un projet.
- Le **lancement via `cmd.exe`**, le **prompt par stdin**, le refus nominal `--disallowedTools`.
- La **borne de volume 16 Mo** posée par la campagne « mémoire-perf » ([E3]).
- Le **compteur de secondes** du badge et de la bulle (§7.14.6, Annexe D 100) : conçu
  exactement pour une attente longue, il devient indispensable ici.

**Exception à documenter** : `--strict-mcp-config` est proscrit par l'Annexe D 86 — mais ce
verdict vise les **actions**, où les connecteurs du compte SONT la fonctionnalité. Une retouche
n'appelle aucun outil : l'option y est légitime et vaut 2,5 s. L'exception doit être écrite au
§7.14.4 (encadré), jamais appliquée en silence.

## 5. Points durs — à traiter explicitement

### 5.1 La discipline de prompt (§7.13, Annexe D 108) ne se relâche pas

Le texte de l'utilisateur reste une **donnée délimitée**, jamais une consigne ; un prompt dédié
par usage (retouche / question / correction). Le transport change, la règle non. À vérifier par
les mêmes tests purs qu'aujourd'hui.

### 5.2 Les crans de puissance (§7.16)

`--model` et `--effort` existent sur le CLI : le cran se transpose. **Attention** : Haiku 4.5
refuse `effort` (Annexe D 113) — la garde `SupportsEffort` doit être conservée telle quelle.

### 5.3 La correction automatique à 8,5 s — le vrai risque de ce plan

Elle s'interpose entre l'utilisateur et son texte à **chaque dictée** : le texte n'arriverait
plus 1-2 s après la parole, mais ~10 s. C'est le contraire de ce que le §7.15 cherchait
(« fail-open, jamais bloquer une dictée »).

Décision 3 l'accepte. Garde-fous exigés en contrepartie :

1. Réglage **désactivé par défaut**, et son libellé dans les Paramètres **annonce l'attente**
   (« ajoute ~10 s avant l'insertion »).
2. Le badge affiche le **compteur de secondes** (§7.14.6) pendant l'attente — jamais des points
   animés muets, qui tournent aussi bien quand le processus est mort.
3. **Un seul appel en vol** : une dictée qui démarre pendant une correction ne doit pas ouvrir
   un second processus.
4. **Fail-open strict conservé** : CLI absent, non authentifié, délai dépassé ⇒ le texte brut
   est livré, silencieusement (§7.15, Annexe D 82).

### 5.4 Ce qu'on ne casse pas

- `AnthropicApiTransport` (l'actuel service) est **conservé**, testé, mais non câblé : c'est lui
  qui servira de comparaison de qualité, et il évite un aller-retour si la décision se révise.
- `CredentialStore` et l'onglet IA des Paramètres **restent** : la clé peut redevenir utile pour
  un transport futur. Le champ passe simplement au second plan.
- Les auto-tests facturés (`--selftest-correction`, `--selftest-puissance`) doivent être
  repointés ou déclarés hors service — ils appellent l'API directement.

## 6. Découpage proposé (compatible campagne harness, sauf mention contraire)

| # | Tâche | Preuve |
|---|---|---|
| 1 | **Spec d'abord** : §7.12/§7.13/§7.15 réécrits sur le transport « compte », exception `--strict-mcp-config` au §7.14.4, entrées d'Annexe D | doc, suite verte |
| 2 | `IAiTransport` + extraction de l'existant en `AnthropicApiTransport`, sans changer le câblage | tests existants inchangés |
| 3 | `ClaudeCliTransport` : construction d'invocation (fonction **pure**, testée) — modèle, effort, `--strict-mcp-config`, refus d'outils, prompt par stdin | tests purs sur la ligne de commande produite |
| 4 | Lecture du résultat + statuts typés (indisponible / non authentifié / délai / volume) | tests purs sur flux `stream-json` |
| 5 | Câblage retouche + question (§7.12-§7.13) sur le nouveau transport | tests de bout en bout hors réseau |
| 6 | Câblage correction auto (§7.15) + les quatre garde-fous du §5.3 | tests de `ShouldAutoCorrect` étendus |
| 7 | Paramètres : libellés, mention de l'attente, état du CLI détecté | test de fumée de la fenêtre |
| **H** | **Recette humaine** : Ctrl+& réel, retouche réelle, correction réelle au micro | **hors boucle** |
| **H** | Décider du sort des auto-tests facturés | **hors boucle** |

## 7. Ce que ce plan NE fait PAS

- Il n'ajoute **aucun autre CLI** (Codex/ChatGPT) : il prépare l'interface, c'est tout. Le
  second transport sera un lot à part, qui validera l'abstraction — c'est même son intérêt.
- Il ne touche ni aux actions (§7.14), ni au serveur MCP `ask_user` (lot 14), déjà sans clé.
- Il ne supprime ni la clé API, ni son magasin DPAPI (§5.4).
