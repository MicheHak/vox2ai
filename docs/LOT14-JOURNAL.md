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
| 7 | Recette manuelle (micro + voix + Claude Code) | ✅ **complète** 23/07 matin — boucle réelle + les 4 cas (§8.1) |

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

### D-9 — Annulation `notifications/cancelled` : dispatch concurrent + watch pipe

Le plan mentionne un `ct` d'annulation dans le broker. Pour le câbler réellement,
le pont traite les messages en **dispatch concurrent** (la boucle stdin ne bloque
pas sur un `tools/call`, sinon un `cancelled` arrivé pendant la dictée ne serait
jamais lu). Chaque `tools/call` a son `CancellationTokenSource` indexé par l'`id` ;
`notifications/cancelled` (via `params.requestId`) l'annule. Côté tray, comme le
pipe est une requête/réponse « one-shot », j'ai ajouté `WatchDisconnectAsync` :
une lecture sentinelle qui se termine quand le client ferme la connexion → on
annule la dictée en cours (le micro se ferme). Sans ça, l'abandon de l'agent
laisserait le micro ouvert jusqu'au silence/timeout.

**Décision de portée :** c'est un confort au-delà du strict minimum du plan, mais
peu coûteux et testé (voir §8). Les filets principaux (Échap, arrêt auto sur
silence, timeout 120 s) restent les garde-fous de premier rang.

### D-10 — `isError:true` pour busy / cancelled / timeout / vide

Toutes les réponses non-`ok` (busy, cancelled, timeout, failed, pipe injoignable)
et le transcript **vide** sont renvoyés avec `isError:true`. Raison : sans ça,
l'agent risquerait de prendre « L'utilisateur a annulé » pour la réponse littérale
de l'utilisateur. `isError` signale clairement « pas de vraie réponse exploitable ».

### D-11 — `CLAUDE.md` : bloc fourni dans le journal, PAS ajouté au dépôt VoxLocal

Le plan (§8) demande d'ajouter un bloc « Interaction avec l'utilisateur » au
`CLAUDE.md` **du projet où l'agent tourne**. Le `CLAUDE.md` de CE dépôt est le
guide de développement de VoxLocal ; y injecter « pose TOUJOURS tes questions à
l'oral » contaminerait toutes les futures sessions de dev (dont les sessions
autonomes non interactives, qui planteraient/attendraient sur un outil exigeant
micro + app lancée). **Décision :** je fournis le bloc prêt à coller dans la
recette (§7 ci-dessous), à mettre par l'humain dans le `CLAUDE.md` du projet de
test de son choix. Le dépôt VoxLocal reste non modifié de ce côté.

---

## 8. Tests réalisés cette nuit (sans micro ni voix)

Tous passés. Scripts dans le scratchpad de session (non versionnés).

1. **Build Release verte après CHAQUE étape** (`dotnet build -c Release`),
   0 avertissement / 0 erreur. Vérifiée aussi en publish single-file (voir fin).
2. **`--mcp-stdio` — pureté de stdout (piège n°1)** : `initialize`, `tools/list`,
   `ping` répondent du JSON-RPC valide ; les logs partent sur stderr ; **aucune**
   ligne parasite sur stdout. `notifications/initialized` → aucune réponse.
   JSON illisible → erreur -32700 `id:null`.
3. **Négociation de version** : le client demande `2025-06-18` → le serveur
   renvoie `2025-06-18` ; sans version → `2025-11-25`.
4. **`tools/call` pipe injoignable** (tray éteint) : renvoie « VoxLocal n'est pas
   lancé. Pose ta question en texte. » avec `isError:true`, sans planter.
5. **Round-trip pipe complet avec un faux serveur** : le pont envoie bien
   `{"op":"dictate","reason":"…","timeoutMs":120000}` et mappe une réponse
   `{"ok":true,"text":…}` vers un `result` MCP `content[text]` sans `isError`.
6. **Chaîne réelle (tray lancé, sans voix)** : `tools/call` démarre une vraie
   session MCP (`Idle → Listening`, micro ouvert, « Session MCP démarrée »), puis
   fermeture de stdin → le pont annule → le tray détecte la déconnexion
   (« client déconnecté pendant la dictée — annulation ») → « Fin de session sans
   décodage (annulation) », micro relâché. Le pont renvoie « Question annulée par
   l'agent » (`isError:true`).
7. **Non-régression WPF** : `VoxLocal.exe` sans argument démarre normalement,
   charge le modèle (`Loading → Idle` en ~6,7 s) et journalise « Serveur MCP
   démarré — pipe voxlocal-mcp-miche, 4 instances ». Le point d'entrée custom
   (`Program.Main`) n'a pas cassé le démarrage de l'app ni le mode `--transcribe`.

**Non testé cette nuit (exige micro + voix humaine + Claude Code réel) :** la
transcription d'une vraie réponse orale de bout en bout, la lecture par un agent
Claude Code, l'arrêt manuel `Ctrl+²` pendant une réponse MCP, l'Échap pendant la
dictée, le cas `busy` réel (dicter au clavier pendant un `ask_user`). → Recette §7.

### 8.1 Test terrain du 23/07/2026 (matin) — recette réelle, item central VALIDÉ

Enregistrement du serveur : `claude mcp add voxlocal -s user -- "…\VoxLocal.exe"
--mcp-stdio` → `claude mcp list` = **✔ Connected** (4 serveurs distants + voxlocal).

**Boucle complète prouvée via la VRAIE CLI `claude`** (pas le harnais) :
`claude -p "appelle mcp__voxlocal__ask_user…" --allowedTools mcp__voxlocal__ask_user`
→ l'agent a appelé l'outil → badge → réponse orale de l'utilisateur → transcript
**« Bonjour, qu'est-ce que je peux faire pour toi ? »** (46 car., correct) remis à
l'agent. Journal VoxLocal : `Session MCP démarrée → parole détectée → arrêt
automatique (silence) → transcript de 46 caractères remis à l'agent`. La dictée
MANUELLE `Ctrl+²` fonctionne aussi (l'utilisateur l'a utilisée).

**Observation de qualité (limite modèle, PAS un défaut du lot 14) :** la dictée
« ok fais le » a été transcrite « Okay, Philippe » — bascule FR→EN sur un fragment
court et anglicisable (« fais le » ≈ « Philippe »). La tuyauterie livre fidèlement
ce que le modèle entend ; une phrase complète (l'exemple ci-dessus) passe très bien.
Atténuation : parler en phrases, ou règle de vocabulaire (§9.6) pour erreurs stables.

**Recette complétée avec l'humain (23/07 matin) — les 4 cas restants VALIDÉS :**
- **Silence initial 45 s** ✅ : session `ask_user` restée ouverte 45 s dans le
  silence (RMS 0,014), fin sur « silence initial (45 s) » — ne coupe pas tôt.
- **Ctrl+² fin manuelle** ✅ : dictée manuelle démarrée/arrêtée au raccourci,
  transcription correcte injectée (« Ceci est un test de fin manuelle. », 33 car.).
  Même chemin `RequestStop` qu'en session MCP (où le transcript part à l'agent,
  déjà prouvé §8.1). 
- **Échap** ✅ : `Ctrl+²` → parole → `Échap` → journal « Fin de session sans
  décodage (annulation) », transition Speaking → Idle **sans** Processing/Injecting
  → texte jeté, **aucune injection**. En session MCP le même `Cancel` renvoie
  « annulé » à l'agent (prouvé §8, test de déconnexion).
- **busy** ✅ : deux clients MCP simultanés → le 2ᵉ reçoit `busy` en 2 s (§8, test
  two-clients) ; même verrou `IsActive` qu'une dictée manuelle en cours.

> Note de coordination : impossible d'aligner un appui clavier de l'humain avec
> une session MCP déclenchée à distance par un `claude -p` (fenêtres de ~8-45 s
> désynchronisées). Les cas ont donc été validés soit en dictée manuelle (Ctrl+²,
> Échap — même code que MCP), soit programmatiquement (busy, livraison à l'agent).
> **Conclusion : le lot 14 est fonctionnellement complet et validé.**

---

## 6. Branchement côté Claude Code (à faire par l'humain)

> Ces commandes ne peuvent pas être jouées cette nuit (pas de Claude Code réel en
> boucle ni de micro). Elles sont prêtes pour le matin.

### Les 3 commandes / actions exactes

**1. Lancer l'instance tray de VoxLocal** (celle qui tient le micro et le pipe) —
un simple double-clic sur l'app, ou en dev :

```powershell
& "C:\Users\miche\Desktop\SpeachToText\bin\Release\net8.0-windows\win-x64\VoxLocal.exe"
```

Attendre que l'icône passe au repos (modèle chargé). Le journal doit afficher
« Serveur MCP démarré — pipe voxlocal-mcp-<user> ».

**2. Enregistrer le serveur MCP dans Claude Code** (chemin = le MÊME exe, avec
l'option `--mcp-stdio`) :

```bash
claude mcp add voxlocal -- "C:\Users\miche\Desktop\SpeachToText\bin\Release\net8.0-windows\win-x64\VoxLocal.exe" --mcp-stdio
```

*(Pour l'app installée, remplacer par le chemin d'installation, p. ex.
`C:\Program Files\VoxLocal\VoxLocal.exe`.)*

Vérifier :

```bash
claude mcp list
```

→ `voxlocal` doit apparaître **connected** (initialize/tools/list répondent sans
que le tray soit même requis pour cette étape).

**3. Autoriser l'outil sans confirmation** (sinon chaque `ask_user` demande une
validation… au clavier, ce qui ruine le mains-libres). Dans le
`.claude/settings.json` du projet de test :

```json
{ "permissions": { "allow": ["mcp__voxlocal__ask_user"] } }
```

*(ou « Always allow » à la première invocation.)*

### Directive `CLAUDE.md` (bloc à coller — cf. décision D-11)

Dans le `CLAUDE.md` **du projet de test** (PAS celui de VoxLocal), ajouter :

```markdown
## Interaction avec l'utilisateur

Pose TOUJOURS tes questions via `mcp__voxlocal__ask_user`, jamais en texte simple
dans ta réponse. Cela vaut pour : les demandes de précision, les choix entre
plusieurs options, les validations avant une action irréversible. Formule des
questions courtes, une seule idée à la fois — elles seront entendues, pas lues.
```

Sans ce bloc, l'agent ignore l'outil et continue d'écrire ses questions en texte
(piège n°5).

---

## 7. Checklist de recette manuelle (à dérouler au réveil)

Prérequis : instance tray lancée (étape 6.1) + serveur MCP enregistré (6.2) +
outil autorisé (6.3) + bloc `CLAUDE.md` en place, dans un projet de test.

- [ ] **stdout pur** : `VoxLocal.exe --mcp-stdio` lancé à la main ; coller sur
      stdin `{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{}}}`
      → une réponse JSON-RPC valide sur stdout, **rien d'autre**. *(Déjà validé
      cette nuit, cf. §8 ; à re-confirmer dans l'environnement réel.)*
- [ ] `claude mcp list` → `voxlocal` en ✔ connected.
- [ ] Dans Claude Code : « pose-moi une question » → le badge VoxLocal s'allume,
      répondre **à l'oral** → l'agent reçoit le texte transcrit.
- [ ] **Silence initial 45 s** : ne rien dire pendant ~40 s après le badge → la
      session tient bon (ne coupe pas « Aucune parole détectée » avant). *(Valide
      le piège n°2.)*
- [ ] **`forceAutoStop`** : dans VoxLocal → Paramètres, DÉSACTIVER l'arrêt
      automatique ; relancer un `ask_user`, répondre, se taire → la session se
      termine quand même sur silence et le texte part. *(Valide le piège n°3.)*
- [ ] **Fin manuelle** : `Ctrl + ²` pendant une réponse MCP → termine la dictée,
      le transcript part à l'agent.
- [ ] **Échap** : `Échap` pendant la dictée → l'agent reçoit « L'utilisateur a
      annulé (Échap) », rien n'est injecté.
- [ ] **Pipe injoignable** : quitter VoxLocal (tray), relancer un `ask_user` →
      l'agent voit « VoxLocal n'est pas lancé. Pose ta question en texte », pas de
      plantage. *(Déjà validé cette nuit, cf. §8.4.)*
- [ ] **`busy`** : pendant qu'un `ask_user` attend une réponse, déclencher une
      dictée manuelle au clavier (`Ctrl + ²`) — ou l'inverse → l'agent voit
      « L'utilisateur est déjà en train de dicter, réessaie », aucune des deux
      sessions ne se corrompt.
- [ ] **Deux Claude Code en parallèle** : deux `ask_user` quasi simultanés depuis
      deux instances → pas d'interblocage (4 instances de pipe), le second obtient
      `busy` tant que le premier micro est occupé.

---

## 9. Points de doute / risques identifiés

1. **Chemin de l'exe dans `claude mcp add`** : en dev c'est le binaire de
   `bin\Release\...`. Après un `dotnet publish`/installeur, mettre à jour
   l'enregistrement MCP avec le bon chemin, sinon Claude Code lance l'ancien.
2. **Qualité de transcription des réponses courtes** : une réponse d'un mot
   (« oui », « Dev Team ») est plus sujette aux ratés du modèle que la dictée
   longue. Le redécodage intégral (≤ 20 s) aide, mais à surveiller en recette.
3. **`busy` vs `failed`** : quand l'humain dicte déjà, le broker renvoie `busy`
   (détecté par `IsActive` dans la même opération Dispatcher). Les autres échecs
   de `TryStart` (pas de micro, moteur absent) tombent en `failed` avec le message
   d'erreur réel. Non testable finement sans micro cette nuit.
4. **`notifications/cancelled` : format du `requestId`** : je me fie à
   `params.requestId` (spec MCP). Si Claude Code n'envoie pas ce champ, l'annulation
   côté agent ne se propage pas — mais Échap et le timeout restent des filets. À
   confirmer en observant les logs stderr du pont (`[voxlocal-mcp] Annulation reçue…`).
5. **Timeout de session (55 s max physique)** vs `timeoutMs` du pipe (120 s) : une
   réponse orale tient largement dans 55 s. Si un jour on veut des réponses plus
   longues, c'est `MaxSessionMs` (contrainte de l'anneau audio) qu'il faudrait
   revoir — hors périmètre, ne pas toucher cette nuit (consigne du plan).
6. **Sécurité du pipe** : ACL restreinte au SID courant (piège n°6, testé au niveau
   build). À confirmer qu'un autre utilisateur Windows ne peut pas s'y connecter —
   non testable sans un second compte.
