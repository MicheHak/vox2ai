# PLAN 27 — Multi-prestataires : la retouche, la question et la correction sur l'API du prestataire choisi

> **Statut au 28/08/2026 : DÉCISIONS PRISES (§2), AUDIT FAIT (§3), RIEN DE CODÉ.**
> Remplace `PLAN-26-IA-SANS-CLE-API.md`, annulé le jour même (voir son encadré de tête).
> Déclencheur : décision produit du 28/08 — VoxLocal vise l'utilisateur final **non
> technique**, avec la **latence la plus basse possible**. Document autoportant.

---

## 1. Le constat — l'audit du 28/08

Cinq chemins IA, deux transports. La séparation est déjà nette :

| Fonction | Service | Transport | Authentification | Latence |
|---|---|---|---|---|
| Retouche d'une bulle (§7.12) | `AiRewriteService.RewriteAsync` | **API** (SDK `Anthropic` 12.39.0) | clé API (DPAPI) | 1-2 s |
| Retouche/question sur sélection (§7.13) | `AiRewriteService.RewriteAsync`/`AskAsync` | **API** | clé API | 1-2 s |
| Correction auto (§7.15) | `AiRewriteService.CorrectAsync` | **API** | clé API | ~0,3-2 s |
| Actions déléguées (§7.14) | `ClaudeCodeAgent` + `ActionService` | CLI `claude -p` | compte Claude | 36-112 s |
| `ask_user` (lot 14) | `McpStdioBridge`/`McpPipeServer` | VoxLocal **serveur** MCP | aucune | — |

Les trois chemins de **texte** sont donc déjà 100 % API : viser « API seule » ne les
change pas. Le CLI n'a qu'un consommateur — les actions — dont la valeur EST le compte
et les connecteurs de l'utilisateur (D1′, §7.14.1) : ce chemin ne se « porte » pas sur
l'API à périmètre égal, il se garde ou il se supprime (§2, décision 3).

## 2. Décisions de l'utilisateur (28/08/2026, soir) — GELÉES

1. **Transport des trois chemins de texte : l'API directe**, comme aujourd'hui. Critères
   nommés par l'utilisateur : « le plus simple pour l'utilisateur final, généralement non
   technique », « le plus rapide et performant ». Les mesures du PLAN-26 §3 tranchent
   d'elles-mêmes : API 1-2 s contre CLI ~8,5 s incompressibles.
2. **Cible : plusieurs prestataires d'IA**, enfichables derrière une interface unique.
   Claude/Anthropic reste le **défaut** (non-régression : un parc existant ne doit voir
   aucun changement de comportement à la mise à jour).
3. **Actions (§7.14) et serveur MCP `ask_user` (lot 14) : INTOUCHÉS.** ⚠ Recommandation
   de l'audit adoptée **par défaut, à confirmer** — l'utilisateur n'a pas tranché
   (« pour le MCP je sais pas »). Justification de la recommandation : ces deux
   fonctionnalités sont déjà invisibles pour l'utilisateur lambda (sans CLI installé, ni
   le bouton ⚡ Agir ni rien d'autre n'apparaît — `ActionService.IsAvailable`), leur coût
   de maintien est quasi nul, et la suppression reste possible plus tard en un lot dédié.
   L'inverse (supprimer maintenant) jetterait ~2 000 lignes durcies et testées pour un
   gain nul côté grand public.

## 3. L'audit — les huit couplages Anthropic à faire passer derrière l'interface

Tout le couplage vit dans quatre fichiers (`AiRewriteService`, `AiPower`,
`CredentialStore`, `Models/Settings.AiSettings`) :

1. **Le client et ses exceptions** — `Classify()` pattern-matche les exceptions typées du
   SDK (`AnthropicUnauthorizedException`…) vers `AiRewriteStatus`. Chaque prestataire
   devra produire le **même** enum : c'est lui que les bulles, le badge et le fail-open
   du §7.15 consomment.
2. **La sortie structurée** — `output_config.format` + schéma JSON est propre à
   Anthropic ; OpenAI a `response_format: json_schema`, d'autres n'ont rien de garanti.
3. **Effort / thinking** — `SupportsEffort` (liste noire Haiku), thinking adaptatif,
   vocabulaire `low|medium|high` : tout cela est Anthropic. Devient une **table de
   capacités** par (prestataire, modèle).
4. **L'échelle de puissance** (§7.16) — les 5 crans d'`AiPower.Scale` sont des paires de
   modèles Claude en dur.
5. **`AiSettings.AvailableModels`** — catalogue de 3 modèles Claude en dur.
6. **`CredentialStore`** — mono-clé (`credentials.dat`, entropie
   `VoxLocal.ClaudeApiKey.v1`).
7. **Budgets** — `MaxTokensFor`, `ClientTimeoutSeconds`, `MaxRetries = 1` : pensés pour
   les modèles Claude, à paramétrer par prestataire.
8. **Les prompts** — RIEN à changer : les trois prompts systèmes, la délimitation par
   nonce (§7.12.2, Annexe D 147) et les schémas de sortie sont portables tels quels.
   C'est l'acquis principal.

## 4. Conception — un prestataire enfichable

```
IAiProvider                        ← nouvelle abstraction (nom à figer en spec)
  ├─ AnthropicApiProvider          ← extraction de l'actuel AiRewriteService  [ce plan]
  └─ OpenAiCompatProvider          ← base URL + clé : OpenAI, Mistral, Groq,
                                     OpenRouter, Ollama local…               [ce plan]
```

Le contrat porte ce dont les trois usages ont besoin, et rien d'autre : `RewriteAsync`,
`AskAsync`, `CorrectAsync`, `TestKeyAsync`, `IsAvailable`, statuts `AiRewriteStatus`
(inchangés). Les fonctions pures existantes (`BuildRewriteMessage`,
`BuildCorrectorMessage`, `CollectVocabularyTerms`, `TryReadOutput`,
`IsPlausibleCorrection`, `ShouldAutoCorrect`, `NewNonce`) sont **communes** aux
prestataires : elles ne bougent pas, leurs tests non plus.

**Pourquoi « compatible OpenAI » comme second prestataire et pas trois intégrations
natives** : un seul transport (base URL + clé, format `chat/completions`) couvre d'un
coup OpenAI, Mistral, Groq, OpenRouter — et **Ollama en local**, qui s'aligne sur le
positionnement « 100 % local » de VoxLocal. Une intégration native (Gemini…) reste
possible plus tard : c'est l'intérêt de l'interface, exactement comme le second CLI
l'était au PLAN-26.

**Non-régression absolue** : au premier lancement après la mise à jour, un settings.json
existant (`ai.model = claude-sonnet-5`…) et le `credentials.dat` existant doivent
produire **exactement les mêmes requêtes qu'avant** — prestataire implicite
« anthropic », aucun assistant de migration, aucun re-consentement (la promesse §7.12/
§7.15 ne change pas : mêmes destinataires possibles, seul le choix s'élargit).

## 5. Points durs — à traiter explicitement

### 5.1 La discipline de prompt ne se relâche pas (§7.13, Annexe D 108)

Texte = donnée délimitée par nonce, un prompt dédié par usage, jamais de consigne issue
du texte. Le prestataire change, la règle non. Mêmes tests purs.

### 5.2 Sortie structurée non garantie partout

Là où le schéma n'est pas garanti par l'API, la consigne JSON passe dans le prompt et la
lecture emploie un **repli tolérant** (le modèle existe déjà :
`ActionService.TryReadJson`). Les gardes existantes (`TryReadOutput`,
`IsPlausibleCorrection`) restent le dernier filet — elles ont été conçues pour ne pas
faire confiance au schéma même quand il est garanti.

### 5.3 Erreurs : un mapping par prestataire, le même enum à l'arrivée

`OpenAiCompatProvider` se fait en `HttpClient` nu — **aucune dépendance NuGet
nouvelle** ; le mapping (401/403/429/404/5xx/réseau/délai → `AiRewriteStatus`) est une
fonction pure testée, comme `Classify` aujourd'hui. Les messages restent en français,
sans jargon HTTP (§13).

### 5.4 `CredentialStore` multi-clés

Un fichier par prestataire (`credentials-{id}.dat`, même DPAPI, entropie versionnée par
prestataire). **Migration en lecture de repli, pas en renommage** : `credentials.dat`
existant est lu comme la clé Anthropic tant qu'il existe — un downgrade de version doit
retrouver sa clé. Jamais de clé dans settings.json, jamais au journal (§10.4, §13).

### 5.5 L'échelle de puissance (§7.16) se résout par prestataire

Les 5 crans deviennent génériques ; chaque prestataire fournit sa table de 5 paires
(modèle, effort/équivalent). Invariants conservés : rien de persisté sous « cran »
(Annexe D 120), `LevelOf(Rung(n)) == n` testé **par prestataire**, cran 3 Anthropic =
comportement actuel à l'octet près. Un prestataire sans notion d'effort dégrade sur ses
modèles seuls ; la molette et ses libellés ne changent pas.

### 5.6 La correction auto a besoin d'un « modèle rapide » partout

Le défaut Haiku (§7.15.3, D3) devient « le modèle rapide déclaré par le prestataire »
dans son catalogue. Le fail-open strict, le délai 5-30 s et `ShouldAutoCorrect` ne
bougent pas.

### 5.7 Paramètres

Sélecteur de prestataire (défaut : Claude), une clé **par** prestataire (celle des
autres n'est ni affichée ni envoyée), catalogue de modèles par prestataire avec libellés
tarifaires (§7.12.3), champ base URL uniquement pour le prestataire « compatible
OpenAI » (avec préréglages nommés). Tout passe par `SettingsWindow.Save()` (§9.7).

### 5.8 Ce qu'on ne casse pas

- Les auto-tests facturés (`--selftest-correction`, `--selftest-puissance`) restent
  câblés sur Anthropic ; c'est documenté, pas silencieux.
- Les Actions (§7.14), le serveur MCP `ask_user`, `ClaudeCodeAgent` : intouchés
  (décision 3).
- Le SDK `Anthropic` reste la voie du prestataire Anthropic — on n'introduit pas de
  shim « compatible OpenAI » pour parler à Claude.

## 6. Découpage proposé (compatible campagne harness, sauf mention contraire)

| # | Tâche | Preuve |
|---|---|---|
| 1 | **Spec d'abord** : nouveau § « prestataire d'IA enfichable », §7.12/§7.13/§7.15/§7.16 relus, entrées d'Annexe D, renvoi de caducité PLAN-26 | doc, suite verte |
| 2 | `IAiProvider` + extraction `AnthropicApiProvider`, câblage inchangé | tests existants inchangés |
| 3 | `CredentialStore` multi-clés + lecture de repli de `credentials.dat` | tests purs (migration, masque, effacement) |
| 4 | Table de capacités (prestataire, modèle) + échelle §7.16 générique | tests purs, invariant `LevelOf(Rung(n))==n` par prestataire |
| 5 | `OpenAiCompatProvider` : construction de requête (fonction **pure**), mapping d'erreurs, lecture de sortie avec repli tolérant | tests purs hors réseau |
| 6 | Paramètres : sélecteur, clés par prestataire, catalogues, préréglages base URL | test de fumée de la fenêtre |
| 7 | Selftests : documenter le câblage Anthropic | doc |
| **H** | **Recette humaine** : retouche, question et correction réelles sur Anthropic ET un second prestataire ; « Tester la clé » ; molette | **hors boucle** |
| **H** | Confirmer la décision 3 (garde « expert » vs suppression des Actions) | **hors boucle** |

## 7. Ce que ce plan NE fait PAS

- Il ne touche **ni aux actions (§7.14), ni au serveur MCP `ask_user`** (décision 3) —
  leur éventuelle suppression serait un lot à part, après confirmation.
- Il n'ajoute **pas de backend VoxLocal** portant la clé à la place de l'utilisateur
  (la vraie réponse « zéro saisie » du grand public) — question commerciale ouverte,
  l'interface n'y ferme aucune porte.
- Il ne met **pas Ollama en avant dans l'UI** : atteignable via la base URL du
  prestataire compatible, une mise en avant « retouche 100 % locale » serait un lot
  produit à part.
- Il n'introduit **pas le streaming** des réponses (piste future pour la latence perçue
  des questions longues §7.13.7).
- Il ne supprime **ni le CLI ni son code** — rien n'est jeté tant que la décision 3
  n'est pas confirmée.
