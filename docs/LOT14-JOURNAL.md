# Journal du lot 14 — Serveur MCP `ask_user`

> Journal de l'implémentation autonome du lot 14 (nuit du 23/07/2026).
> Réalisé sans supervision : chaque décision non tranchée par
> `docs/PLAN-LOT14-MCP.md` est notée ici avec sa justification.
> La spec (`docs/SPEC.md`) n'a **pas** été modifiée (spec figée, consigne).

---

## 0. État d'avancement (résumé pour le matin)

| Étape | Sujet | État |
|---|---|---|
| 0 | Vérifs préalables + version protocole | ✅ terminée |
| 1 | `DictationBroker` | ✅ terminée |
| 2 | Timeouts de session paramétrables | ✅ terminée |
| 3 | Serveur named pipe + ACL | ✅ terminée |
| 4 | `Program.cs` + mode `--mcp-stdio` | ✅ terminée |
| 5 | JSON-RPC MCP + outil `ask_user` | ✅ terminée |
| 6 | Branchement Claude Code + `CLAUDE.md` | ✅ documentée (voir §6, rien à builder) |
| 7 | Recette manuelle (micro + voix + Claude Code) | ⏳ **à dérouler par l'humain** (voir §7) |

Tout compile (build Release verte après chaque étape). Les tests réalisables
sans micro ont été passés (voir §8). L'étape 7 exige un micro, une voix humaine
et Claude Code : elle ne pouvait pas être faite cette nuit.

---

## 1. Décisions autonomes et justifications

### D-0 — Commit « baseline » : arbre déjà propre

Le plan (Discipline git, point 1) demande un commit `baseline v1 avant lot 14`.
Or `git status` était **déjà propre** au démarrage (HEAD = `2acda73`,
« Documentation à jour »). Un `git add -A && git commit` aurait échoué (rien à
committer) ou nécessité un commit vide non pertinent.

**Décision :** HEAD `2acda73` **est** la baseline. La branche `lot-14-mcp` part
directement de ce commit propre ; le diff du lot 14 = l'ensemble des commits de
la branche depuis `2acda73`. Objectif du plan (diff isolable) atteint sans
commit artificiel.

### D-1 — Version du protocole MCP : `2025-11-25`

Récupérée sur <https://modelcontextprotocol.io/specification> (et confirmée par
`/specification/2025-11-25/basic/transports`). La page de spec référence son
schéma `schema/2025-11-25/schema.ts` et toutes les cartes « Learn More »
pointent vers `/specification/2025-11-25/`. **Non devinée.**

`initialize` renvoie donc `"protocolVersion": "2025-11-25"`. Règle de
négociation appliquée : si le client demande une version que l'on supporte, on
renvoie la sienne ; sinon on renvoie la nôtre (`2025-11-25`) et le client décide.
En pratique, comme ce serveur n'a qu'un outil sans état, on **renvoie la version
demandée par le client si elle est une chaîne non vide**, sinon `2025-11-25`.
Cela maximise la compatibilité avec les Claude Code plus anciens.

### D-2 — Cadrage stdio : JSON délimité par lignes (pas de `Content-Length`)

La spec transports (2025-11-25) est explicite :

> Messages are delimited by newlines, and **MUST NOT** contain embedded newlines.
> The server **MUST NOT** write anything to its `stdout` that is not a valid MCP message.
> The server **MAY** write UTF-8 strings to its standard error (`stderr`) for any logging purposes.

Donc : **une ligne JSON UTF-8 par message**, `\n` terminateur, aucun en-tête
`Content-Length` (ça, c'est LSP). Le plan (§7) laissait le choix « à vérifier
sur la spec » → tranché : lignes. `System.Text.Json` sérialise sans indentation
par défaut (aucun retour à la ligne interne), ce qui respecte la contrainte
« pas de newline embarqué ». Le pont écrit ses octets UTF-8 directement sur le
flux stdout brut (pas de BOM, `\n` explicite, `Flush` après chaque message).

### D-3 — JSON à la main via `System.Text.Json`

Consigne : pas de dépendance NuGet MCP tierce. `System.Text.Json` fait partie du
framework (.NET 8), ce n'est pas une dépendance MCP : je l'utilise pour
parser/sérialiser. Aucun package ajouté au `.csproj` côté JSON-RPC.

### D-4 — ACL du named pipe : API in-box, aucun package ajouté

Vérifié empiriquement (build verte) : sur `net8.0-windows`, les types
`NamedPipeServerStreamAcl`, `PipeSecurity`, `PipeAccessRule` et
`WindowsIdentity` sont **disponibles en-boîte** — aucun package NuGet
(`System.IO.Pipes.AccessControl`) à ajouter. C'était le point d'incertitude de
l'étape 3 ; il est levé, le `.csproj` reste inchangé côté dépendances.

**ACL posée** (piège n°6) : une seule règle `Allow` pour le SID de l'utilisateur
courant (`WindowsIdentity.GetCurrent().User`), droits
`ReadWrite | CreateNewInstance`. `CreateNewInstance` est nécessaire pour que les
instances de serveur suivantes (`maxNumberOfServerInstances: 4`) puissent être
créées malgré l'ACL restrictive ; `ReadWrite` couvre à la fois le service et le
client (même SID). Résultat : aucun autre utilisateur/process ne peut ouvrir le
pipe et déclencher le micro.

### D-5 — Protocole du pipe interne (privé, pas du JSON-RPC)

Une ligne JSON UTF-8 par message, `\n` terminateur, **une requête / une réponse
par connexion** (le pont MCP ouvre une nouvelle connexion par `tools/call`).
`op` accepté : `dictate`. `timeoutMs` par défaut 120 000 si absent/≤0. Réponses :
`ok:true,text` ou `ok:false,reason∈{busy,cancelled,timeout,failed,bad_request}`
(+`error` détaillé pour `failed`). 4 instances de serveur en parallèle → deux
Claude Code simultanés ne s'interbloquent pas.

### D-7 — Découpage étape 4 / étape 5 du pont JSON-RPC

`Program.Main` (étape 4) ne compile pas sans `McpStdioBridge.RunAsync` (étape 5).
Plutôt qu'un stub jetable, j'ai réparti ainsi pour garder deux commits verts et
utiles :
- **Étape 4** : `Program.cs` + `StartupObject` + pont avec la boucle stdio,
  `initialize`, `tools/list` (description `ask_user` définitive), `ping`,
  erreurs JSON-RPC, et un `tools/call` qui renvoie une erreur applicative
  « pas encore câblé ». **Testable** : `initialize` et `tools/list` répondent
  du JSON-RPC propre et rien d'autre sur stdout — c'est le jalon de l'étape 4.
- **Étape 5** : passage de la boucle en dispatch concurrent + annulation
  (`notifications/cancelled`), `tools/call` réel via le pipe, et détection de
  déconnexion côté tray pour couper le micro si l'agent abandonne.

### D-8 — `id` JSON-RPC renvoyé tel quel via `JsonNode`

Le pont réutilise l'`id` de la requête sans le réinterpréter (nombre ou chaîne),
via `System.Text.Json.Nodes`. Enveloppe `{"jsonrpc":"2.0","id":…,"result"|"error":…}`.
Les notifications (`notifications/initialized`, `notifications/cancelled`, ou
toute méthode sans `id`) ne reçoivent **aucune** réponse (règle JSON-RPC 2.0).
Erreur de parsing → `id:null`, code -32700. Méthode inconnue avec `id` → -32601.
`ToJsonString()` produit du JSON compact (aucun retour à la ligne littéral →
respecte « pas de newline embarqué »).

### D-6 — Démarrage du serveur MCP après chargement du moteur

Le pipe n'est ouvert qu'à la transition `Loading → Idle` (moteur prêt) : une
dictée sans moteur échouerait de toute façon. Le démarrage est enveloppé dans un
`try/catch` — un échec du pipe ne doit jamais empêcher la dictée manuelle de
fonctionner (§13 « ne jamais planter »). `claude mcp list` (qui ne fait que
`initialize`/`tools/list`, sans toucher au pipe) fonctionne même moteur non
chargé.
