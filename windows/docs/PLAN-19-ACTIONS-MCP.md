# Lot 19 — Actions dictées via MCP (VoxLocal client)

> ## ⚠️ Révision D1′ (26/07/2026, après test terrain) — lire ceci avant le reste
>
> **La décision D1 de ce plan — « VoxLocal parle à l'API Claude qui parle aux serveurs MCP
> déclarés dans la requête » — est abandonnée.** L'action passe désormais par le **CLI Claude
> Code** lancé en mode `-p`, qui porte déjà les connecteurs autorisés dans le compte Claude de
> l'utilisateur.
>
> **Motif** : le connector impose que *VoxLocal* détienne un identifiant par service, alors que
> Linear, Sentry, higgsfield et Gmail sont **déjà autorisés** côté compte — deux surfaces
> d'autorisation disjointes, un lot OAuth complet à écrire, et une seconde autorisation à
> demander par service. `claude mcp list` rend ces mêmes serveurs `✔ Connected`.
>
> **Conception normative : `docs/SPEC.md` §7.14.1 à §7.14.7.** Ce plan reste la référence pour
> ce qui ne dépend pas du transport — parcours en deux appels, confirmation par clic, canal
> d'activité, modes d'échec, recette. **Est caduc** tout ce qui parle de registre de serveurs,
> d'URL, de jetons, de `McpCredentialStore`, de `mcp_servers`/`mcp_toolset` ou du test de
> connexion : §1 (partiellement), l'étape 1 du §3, et les lignes correspondantes du tableau des
> fichiers du §7.
>
> **Ordre revu** (arbitrage utilisateur du 26/07) : le bouton **« Agir »** dans la bulle
> d'abord, le second raccourci global ensuite — inchangé par rapport au §3, mais confirmé
> explicitement.

> Statut : **audit terminé, plan rédigé, en attente d'accord — aucune ligne de code de
> production, `docs/SPEC.md` non touchée**, comme l'exige `docs/PROMPT-ACTIONS-MCP.md`.
> Numéro de lot : le **19**. Le 17 est le dernier livré ; le **18** est pris par la retouche de
> la sélection au raccourci (`docs/PLAN-18-RETOUCHE-SELECTION.md`), qui livre déjà le passage de
> `HotkeyManager` à N raccourcis et l'API `ShowActivity` / `ClearActivity` du badge.
> Arbitrages déjà rendus par l'utilisateur : écriture par **deux appels + allowlist stricte** ;
> déclencheur **bulle *et* raccourci dédié** ; lot **générique MCP**, pas une intégration
> Linear/GitHub/Notion écrite à la main.

Aujourd'hui le texte dicté est injecté (§8), mis en bulle (§7.9), ou retouché par l'API Claude
(§7.12) — il ne déclenche **jamais** d'action. Objectif : **« crée un ticket pour ça » exécute
réellement l'action** dans un service tiers, sous confirmation humaine.

---

## 0. Questions ouvertes — avec un défaut pour ne jamais bloquer

Deux questions restent ; chacune reçoit un **défaut qui s'applique sans réponse contraire**, pour
que l'implémentation ne s'arrête jamais dessus.

1. **`bubble.enabled = false` (§7.9) doit-il désactiver les actions ?**
   La confirmation humaine n'a **aucune autre surface possible** : une fenêtre `WS_EX_NOACTIVATE`
   ne prend jamais le focus clavier, et il n'existe pas d'autre conteneur non modal dans l'app.
   **Défaut appliqué : coupler** — l'interrupteur Actions est grisé, avec « Les actions
   nécessitent les bulles ». L'alternative (exempter la bulle d'action du réglage) ferait
   réapparaître une fenêtre que l'utilisateur croyait avoir éteinte.
2. **Quel serveur MCP pour la recette d'acceptation ?**
   Le code est générique — arbitrage utilisateur : « compatible MCP », aucune intégration nommée ;
   seule la **recette** a besoin d'un vrai compte. **Défaut appliqué : Linear**, dont le serveur
   distant accepte une **Personal API Key** en porteur, donc zéro OAuth à écrire. N'importe quel
   serveur distant HTTPS convient en remplacement.

---

## 1. Résultat de l'audit

### 1.1 Sept affirmations du prompt que le code contredit

| Affirmation | Réalité |
|---|---|
| « `AiRewriteService` (seul chemin réseau existant) » | **Faux.** Trois sorties réseau : `AiRewriteService`, [`ModelDownloader.cs:41`](../Services/ModelDownloader.cs#L41) et Velopack ([`App.xaml.cs:256`](../App.xaml.cs#L256)). AiRewrite est le seul qui transmet **le contenu de l'utilisateur**. |
| « Le hook Échap existe […] une boucle d'agent est-elle annulable ? » | **Échap est mort là où ça compte.** `EscapeHook` n'est installé que pour `Listening` / `Speaking` ([`App.xaml.cs:157-163`](../App.xaml.cs#L157-L163)). Une opération réseau tourne à `Idle` → **Échap n'annule aucun appel API aujourd'hui**. |
| « Pas de suite de tests automatisés » | **Faux**, et `CLAUDE.md` répète l'erreur. [`Tests/VoxLocal.Tests.csproj`](../Tests/VoxLocal.Tests.csproj) (xUnit) existe, dont [`NoteBubbleSmokeTests.cs:125-158`](../Tests/NoteBubbleSmokeTests.cs#L125-L158) qui **mesure la géométrie après rendu**. Il n'atteint simplement pas le réseau. |
| « en respectant l'arborescence du §4.1 » | **Le §4.1 est périmé de sept fichiers** : ni `AiRewriteService`, ni `CredentialStore`, ni `McpStdioBridge`, ni `McpPipeServer`, ni `DictationBroker`, ni `UpdateService`, ni `Tests/`. |
| « Le tableau des transitions du §4.3 est fermé » | Vrai dans le code ([`AppState.cs:39-49`](../Core/AppState.cs#L39-L49)), mais **le tableau de la spec est déjà faux** : `Idle → Loading` est autorisé par le code et documenté en Annexe D n° 20, jamais reporté au §4.3. |
| « §7.13 et une section réglages sont les candidats » | Confirmé. Libres : §7.13 *(pris par le lot 18)*, **§7.14**, **§9.9**, **§10.5**, **§12.6**. Annexe D : prochain numéro sûr **74** (61-64 sont dupliqués). Le lot 17 n'a **aucun bloc** en Annexe D. |
| *(implicite)* « §7.12.5 n° 4 protège une bulle occupée » | **Défaut réel, trouvé pendant cet audit.** [`NoteBubbleManager.EnforceCap:118-131`](../UI/NoteBubbleManager.cs#L118-L131) retombe sur `?? _bubbles[0]` quand aucune candidate n'est libre — donc **il ferme une bulle occupée**. Avec `MaxVisible = 1` (valeur autorisée), la première dictée ferme une retouche IA en cours. Correctif dans ce lot : si tout est occupé, **ne rien fermer et refuser la nouvelle bulle** (`Show()` rend `false`, l'appelant retombe sur la notification, chemin déjà écrit [`App.xaml.cs:431`](../App.xaml.cs#L431)). |

### 1.2 Réutilisable du lot 14 : rien — et c'est sans importance

`McpStdioBridge` fait de VoxLocal un **serveur**. Il manque exactement la moitié dont on aurait
besoin : émission de requêtes, corrélation `id → TaskCompletionSource`, lecture d'un `result`
entrant, parsing d'un `tools/list`, envoi d'`initialize`, transport HTTP/SSE, OAuth. Tout est
`private static` et soudé à `Console.OpenStandardInput/Output`
([`McpStdioBridge.cs:57-58`](../Services/McpStdioBridge.cs#L57-L58)).

**La décision D1 supprime le besoin d'écrire ce client.**

### 1.3 Ce que dit la doc officielle du connector (vérifié, non deviné)

- Beta header **`mcp-client-2025-11-20`** (`…-04-04` est déprécié).
- Deux composants **obligatoires ensemble** : `mcp_servers: [{type:"url", url, name,
  authorization_token?}]` **et** `tools: [{type:"mcp_toolset", mcp_server_name}]`. Chaque serveur
  doit être référencé par exactement un toolset.
- **Serveurs distants HTTPS uniquement** — « Local STDIO servers cannot be connected directly ».
- **Anthropic ne fait pas l'OAuth** : « API consumers are expected to handle the OAuth flow […]
  and to refresh the token as needed ».
- **Allowlist** : `default_config: {enabled:false}` + `configs: {"<outil>": {enabled:true}}`. La
  doc recommande explicitement la denylist des outils d'écriture « when you want a human
  confirmation step before state changes ».
- **Aucun point d'interception** — l'équivalent de `permission_policy: always_ask` n'existe que
  dans Managed Agents, une autre surface.
- **Pas de ZDR** : « Data exchanged with MCP servers, including tool definitions and execution
  results, is retained according to Anthropic's standard data retention policy. »

**Types C# confirmés** (doc officielle *et* inspection de `Anthropic.dll` 12.39.0) :
`AnthropicBeta.McpClient2025_11_20`, `BetaRequestMcpServerUrlDefinition` (`Url`, `Name`,
`AuthorizationToken`), `BetaMcpToolset` (`McpServerName`, `DefaultConfig`, `Configs`,
`CacheControl`), `MessageCreateParams.McpServers`, `BetaMcpToolUseBlock` (`Name`, `ServerName`,
`Input`), `BetaMcpToolResultBlock`, `BetaStopReason.PauseTurn`, et pour la reprise
`BetaMcpToolUseBlockParam` / `BetaRequestMcpToolResultBlockParam`.

---

## 2. Décisions d'architecture

### D1. Connector distant — et VoxLocal reste générique

**Décidé : le MCP connector.** L'argument qui tranche n'est pas l'économie de code, c'est **le
périmètre de confiance**. Avec un client local, les résultats d'outils — un e-mail, un ticket, du
texte écrit par un tiers — transiteraient par le processus VoxLocal et deviendraient un vecteur
d'injection dans notre propre boucle. Avec le connector, ils ne touchent jamais la machine.

**VoxLocal n'intègre aucun service** : les Paramètres exposent un registre (nom, URL HTTPS,
jeton) ; pas une ligne de code spécifique à un service.

*Écarté : client MCP local.* Il faudrait écrire la moitié manquante du lot 14, spawner des
processus (donc dépendre de Node — inacceptable pour un single-file `SelfContained`), et faire
entrer du contenu tiers dans le processus. Les paquets `Anthropic.Mcp` + `ModelContextProtocol`
existent si le besoin revient : **hors périmètre**.

**À assumer et à écrire dans la spec :** les serveurs MCP **locaux sont hors d'atteinte**, et le
trafic **n'est pas couvert par le ZDR**. C'est une entorse plus large que celle du §7.12 : là,
seul le texte de la bulle sort ; ici, **les données rendues par le service tiers** transitent
aussi, et **une opération est exécutée au nom de l'utilisateur**.

### D2. Jetons : un jumeau de `CredentialStore`, pas une migration

`credentials.dat` est un **blob base64 nu**, sans enveloppe ni version, entropie figée
`"VoxLocal.ClaudeApiKey.v1"` ([`CredentialStore.cs:32`](../Services/CredentialStore.cs#L32)). Le
rendre multi-entrées imposerait de migrer un fichier chiffré **en production**, dont l'échec coûte
la clé API facturée. **On n'y touche pas.**

`Services/McpCredentialStore.cs`, jumeau assumé : `%APPDATA%\VoxLocal\mcp-credentials.dat`, DPAPI
`CurrentUser`, entropie **distincte** `"VoxLocal.McpTokens.v1"`, contenu = un JSON
`{ "<serveur>": "<jeton>" }` chiffré d'un bloc, écriture atomique, même doctrine de
journalisation, même `Mask()`. Il expose un **`TryLoad`** qui déchiffre réellement — parce que
[`CredentialStore.HasKey:52`](../Services/CredentialStore.cs#L52) ne teste que l'existence du
fichier et ment donc quand il est illisible.

Une trentaine de lignes dupliquées est **préférée** à une refonte de `CredentialStore`, livré et
testé.

*Écarté : OAuth 2.1 + PKCE dans l'app* (découverte `.well-known`, enregistrement dynamique,
écouteur en boucle locale, rafraîchissement). C'est un lot à soi seul et **pas nécessaire pour
livrer** : plusieurs serveurs hébergés acceptent une clé personnelle en porteur. Les serveurs qui
exigent un vrai OAuth sont **hors périmètre**, avec la procédure de secours documentée
(`npx @modelcontextprotocol/inspector` → « Quick OAuth Flow » → copier l'`access_token`).

### D3. L'écriture : deux appels, allowlist stricte, vérification a posteriori

| Phase | Ce qui part | Allowlist envoyée |
|---|---|---|
| **1. Reconnaissance** | la demande dictée, en **donnée délimitée** | `default_config.enabled = false` + **outils de lecture seulement** |
| **2. Confirmation** | rien — tout est local | — |
| **3. Exécution** | l'appel confirmé, arguments en JSON délimité | `default_config.enabled = false` + **le seul outil confirmé** |

**Ce n'est pas la bonne volonté du modèle qui empêche l'écriture prématurée, c'est le serveur.**
La boucle du connector peut enchaîner des outils toute seule ; la seule chose qui la borne est
l'allowlist de la requête. L'outil d'écriture n'apparaît **que dans la seconde**.

**Le risque résiduel est rendu détectable.** Rien ne garantit que l'appel 2 emploie exactement les
arguments confirmés — mais la réponse contient le bloc `mcp_tool_use` avec son `Input` réel :
**on le compare**, et tout écart est journalisé et affiché. C'est la seule ligne qui reposerait
sinon sur « le modèle ne fera pas ça ».

**Vérification d'allowlist côté client aussi** : tout `BetaMcpToolUseBlock.Name` observé doit
appartenir à l'allowlist locale. Le serveur est censé l'empêcher — mais « le serveur l'empêche »
et « je peux le prouver dans mon journal » sont deux choses différentes, et la vérification coûte
une comparaison de chaînes. Un écart est un **incident** : `Logger.Error`, arrêt immédiat, aucune
reprise.

### D4. Canal d'état parallèle — la machine à états n'est pas touchée

`Core/ActivityTracker.cs`, sans aucune référence à `AppState`. Un registre d'activités vivantes
(`Preparing`, `Confirming`, `Running`, `Succeeded`, `Failed`, `Cancelled`), un `ActivityHandle`
par action, un événement `Changed`.

**Les règles de threading sont l'INVERSE de `StateMachine`, et c'est délibéré :**

| | `StateMachine` (existant) | `ActivityTracker` |
|---|---|---|
| Portée du verrou | couvre mutation **et** émission ([`AppState.cs:88`](../Core/AppState.cs#L88)) | mutation + capture du snapshot **seulement** |
| Thread d'émission | thread appelant ; chaque abonné se marshale | thread UI garanti, `Dispatcher.BeginInvoke` fait par le tracker |
| Abonné lent | bloque toutes les transitions (les sons, [`App.xaml.cs:122`](../App.xaml.cs#L122), tournent **dans** le verrou) | ne bloque que la file du Dispatcher |

Deux invariants à écrire dans la spec : **(a)** aucun événement n'est levé sous le verrou ;
**(b)** le snapshot est capturé **au moment de la mutation**, pas lu à la livraison — sinon deux
mutations rapprochées livrent deux fois le dernier état et la phase `Confirming` est perdue,
c'est-à-dire que **l'utilisateur ne voit jamais la demande de confirmation**.

**Une dictée reste possible pendant qu'une action tourne** — c'est déjà le cas au §7.12, mais
subi ; ici on le rend visible. Le badge reçoit une API minimale `ShowActivity` /
`UpdateActivity` / `ClearActivity` (`ShowActivity` et `ClearActivity` naissent au **lot 18** ; ce
lot ajoute `UpdateActivity` et la restauration de l'activité au retour à `Idle`), et **surtout
pas** un détour par `TryTransition(Error, …)` : celui-ci déclencherait le retour auto à `Idle`
après 3 s, les sons de fin ([`App.xaml.cs:126-128`](../App.xaml.cs#L126-L128)) et la
désinstallation du hook — un échec d'action sonnerait comme une fin de dictée.

Règle d'arbitrage du badge, en une phrase : **la dictée gagne toujours le badge ; l'activité est
restaurée dès le retour à `Idle`.** Seule modification de `HandleState` : dans la branche
`Loading/Idle` ([`BadgeWindow.xaml.cs:202-226`](../UI/BadgeWindow.xaml.cs#L202-L226)),
`HideBadge()` n'est appelé que si aucune activité n'est en cours.

### D5. Confirmation par clic — pas par dictée

Une bulle ne prend jamais le focus clavier (§7.9.3) mais reçoit parfaitement les clics :
« Insérer », « Copier », « IA » en vivent déjà. **Confirmer / Annuler sont deux boutons**, plus
sûrs qu'une confirmation dictée (pas de transcription à interpréter, pas de faux positif sur
« ouais »).

Sans réponse, **rien ne part** : au bout de 5 min la proposition expire, bandeau « Proposition
expirée ». L'inaction ne déclenche jamais l'action.

**La bulle d'action réutilise `NoteBubbleWindow`**, comme la retouche IA réutilise déjà la même
fenêtre en changeant `SetStatus` et sa barre de boutons. *Écarté : une `ActionBubbleWindow`
séparée* — plus propre en théorie, mais elle imposerait d'extraire une interface commune dans
`NoteBubbleManager` (qui itère une `List<NoteBubbleWindow>` typée pour `Layout()` et
`EnforceCap()`) sous peine de voir deux piles se superposer à l'écran. Le §7.12 est le précédent
direct.

### D6. Annulation : bouton d'abord, hook ensuite — et une doctrine explicite

**Canal 1 (normatif) — bouton `Glass.Button.Danger` dans la bulle.** Aucune surface système,
fonctionne même si `SetWindowsHookEx` échoue (cas déjà journalisé
[`EscapeHook.cs:31-35`](../Core/EscapeHook.cs#L31-L35)), et il est *découvrable*, ce qu'Échap
n'est pas.

**Canal 2 (confort, étape séparée) — étendre l'installation du hook** à `tracker.IsBusy`. Trois
précautions non négociables :

- `Install()` est idempotent mais **`Uninstall()` est inconditionnel**. Avec deux raisons
  indépendantes de vouloir le hook, écrire `else Uninstall()` dans l'un des deux gestionnaires
  démonte le hook de l'autre. *Symptôme :* une dictée démarrée pendant une action se termine → son
  handler `→ Idle` désinstalle → Échap devient mort pour l'action **toujours en vol**. D'où un
  helper unique `RefreshEscapeHook()` appelé par les deux sources.
- Le prédicat doit **exclure `Injecting`** : `TextInjector.Inject()` bloque l'appelant
  200-400 ms, et Windows retire silencieusement un hook dont le thread dépasse
  `LowLevelHooksTimeout` (300 ms). Aujourd'hui inoffensif parce que le hook est désinstallé
  pendant `Injecting` ; ça cesse de l'être dès qu'il est piloté par l'activité.
- L'aiguillage d'`EscapePressed` ([`App.xaml.cs:156`](../App.xaml.cs#L156), aujourd'hui une lambda
  inconditionnelle) devient ordonné, et **n'annule jamais les deux à la fois** : session active →
  `_session.Cancel()` ; sinon activité → `tracker.CancelAll()` ; sinon rien.

**Doctrine, à écrire telle quelle dans la spec :**

- **R1 — « Annuler » veut dire « arrêter d'attendre », jamais « défaire ».** Les outils
  s'exécutent chez Anthropic ; annuler le `CancellationToken` annule *la requête HTTP de VoxLocal
  vers l'API Claude*, rien d'autre. Le ticket peut exister. Pire : après annulation VoxLocal perd
  la réponse, donc il ne sait même pas **quels** outils ont tourné.
- **R2 — Il y a deux annulations, prouvablement différentes.** Aucune écriture n'étant jamais
  envoyée avant confirmation, une annulation en phase `Preparing` / `Confirming` est
  **démontrablement sans effet de bord** → « Demande annulée — rien n'a été envoyé. » Après
  confirmation → « Demande interrompue — une opération déjà envoyée a pu aboutir. Vérifiez dans
  *X*. » C'est le vrai gain du découpage en deux appels, et ça mérite d'être écrit comme tel.
- **R3 — `MaxRetries = 0` sur le client d'action.** `AiRewriteService` utilise `MaxRetries = 1`
  ([`AiRewriteService.cs:131`](../Services/AiRewriteService.cs#L131)), justifié pour une retouche
  idempotente. Pour une action, **une reprise après délai rejoue une requête dont les outils ont
  peut-être déjà tourné** : elle duplique l'effet de bord. D'où un **second client mis en cache**,
  distinct. À ne pas confondre avec la reprise sur `pause_turn`, sûre par construction (le serveur
  *reprend* au lieu de rejouer).
- **R4 — Le journal est le seul témoin** de ce qui a pu se produire.

### D7. Déclencheurs : la bulle d'abord, le raccourci ensuite

Les deux sont demandés, mais **séquencés** : bouton **« Agir »** dans la bulle (étapes 1-4), puis
raccourci global dédié (étape 5), qui lance une dictée d'action directe via `DictationBroker`. Si
l'étape 5 saute, rien n'est cassé.

**Interaction avec le lot 18 :** ce serait le **troisième** raccourci global (dictée, retouche de
sélection, action). Le lot 18 ayant déjà fait passer `HotkeyManager` à N raccourcis, l'étape 5 se
réduit à un enregistrement de plus. À arbitrer au moment venu : trois raccourcis distincts, ou un
seul raccourci « assistant » qui route selon qu'il y a une sélection ou non. Je penche pour
**trois distincts** — un raccourci dont le sens dépend du contexte est un raccourci qu'on n'ose
plus presser.

---

## 3. Découpage en étapes

Chaque étape est livrable et vérifiable seule ; la première est la plus petite chose utilisable de
bout en bout.

1. **Registre de serveurs + jetons.** `McpCredentialStore`, `ActionsSettings`, onglet **Actions**
   (interrupteur, serveurs en `Glass.Chip`, champ jeton masqué, **URL éditable**, bouton « Tester
   la connexion » qui **liste les outils exposés** — c'est ce qui alimente les allowlists).
   *Vérifiable seul : on ajoute un serveur, on colle un jeton, « Tester » affiche ses outils.*
2. **Lecture seule de bout en bout.** `ReconnaitreAsync()` : appel 1, allowlist de lecture, sortie
   structurée. Bouton « Agir », bandeau + aura, résultat dans la bulle.
   *Vérifiable seul : « résume mes tickets ouverts » → la bulle affiche le résumé. Aucune écriture
   atteignable.*
3. **Confirmation + écriture.** Confirmer / Annuler, `ExecuterAsync()`, comparaison des arguments,
   bandeau permanent **« ACTION EXÉCUTÉE »**.
   *Vérifiable seul : « crée un ticket … » → proposition → clic → l'objet existe dans le service.*
4. **Chemins d'échec et dégradation.** `Classify` complet, `pause_turn`, expiration,
   `--simulate-action-failure`, correctif d'`EnforceCap`.
   *Vérifiable seul : la recette du §6 passe intégralement.*
5. **Second raccourci global.** *Supprimable sans toucher aux étapes 1-4.*

---

## 4. Modes d'échec — un comportement décidé par cas

```csharp
enum ActionStatus { Ok, Disabled, NoToken,
    TokenRejected, ServerUnreachable, ToolNotAllowed,   // plan CONTENU
    RateLimited, Refused, Truncated, Unreadable, NeedsMoreSteps,
    Offline, TimedOut, Cancelled, Failed }              // plan TRANSPORT

record ActionResult(ActionStatus Status, string? Summary, string? Message, bool SideEffectPossible);
```

`SideEffectPossible` est le champ que `AiRewriteResult` n'a pas besoin d'avoir et dont une action
ne peut pas se passer : il répond à « quelque chose a-t-il pu être écrit ? » et pilote le message
dans quatre cas (annulation, délai, troncature, échec inattendu en écriture).

**Le piège central : un 401 du serveur MCP n'est PAS un 401 de l'API Claude.** Quand le jeton du
tiers expire, l'appel à l'API Claude **réussit** (HTTP 200) ; l'échec est **dans le corps**, dans
un `BetaMcpToolResultBlock` en erreur. `AnthropicUnauthorizedException` ne sera **jamais** levée.
Réutiliser `Classify` tel quel rapporterait « Clé API refusée — vérifiez-la dans Paramètres →
**IA** » : faux, et activement trompeur.

| Cause | Détection | Message français | Reprise |
|---|---|---|---|
| Jeton MCP expiré | **HTTP 200**, `mcp_tool_result` en erreur | « Votre accès à *X* a expiré — reconnectez-vous dans Paramètres → Actions. » | Non |
| Serveur MCP injoignable | idem, code ≠ 401/403 | « Le service *X* n'a pas répondu. » | Non |
| *Indiscernable* | analyse non concluante | le message le moins alarmant et le plus actionnable ; le code brut au **journal**, jamais à l'écran | Non |
| 429 (API Claude ou MCP) | exception typée / corps | « Limite d'appels atteinte — réessayez dans un instant. » | Non (R3) |
| `stop_reason: "refusal"` | testé **avant** de lire `Content` | « Le modèle a refusé cette demande. » *(identique au §7.12)* | Non |
| `stop_reason: "pause_turn"` | `BetaStopReason.PauseTurn` | *aucun* — le badge passe à « suite… » | **Oui**, 2 en lecture / **1** en écriture |
| Plafond de reprises | compteur | « Demande trop complexe — reformulez plus simplement. » | Non |
| `max_tokens` | après lecture | lecture : « réponse coupée, reformulez » — écriture : « coupée **après l'envoi**, vérifiez dans *X*. » | Non |
| Sortie illisible | garde défensive, cf. [`TryReadRewritten:359-375`](../Services/AiRewriteService.cs#L359-L375) | « Réponse inattendue du service. » | Non |
| **Outil hors allowlist** | comparaison côté client | « Opération non autorisée — action interrompue. » | **Jamais** |
| Réseau absent | `AnthropicIOException` | « Pas de connexion — les actions nécessitent Internet. » | Non |
| Délai dépassé | `TaskCanceledException` | lecture : « trop de temps » — écriture : « l'opération a pu aboutir, vérifiez dans *X*. » | **Non (R3)** |

**Piège C# sur `pause_turn` :** `BetaContentBlock` (réponse) n'est **pas** assignable à
`BetaContentBlockParam` (requête) et il n'existe **aucun `.ToParam()`** — chaque bloc doit être
reconstruit variante par variante (`BetaMcpToolUseBlockParam`, `BetaRequestMcpToolResultBlockParam`
existent pour ça). Et **ne pas ajouter de message « Continue. »** : l'API détecte le bloc d'outil
serveur en fin de tour et reprend d'elle-même.

---

## 5. Journalisation

Règle §13 inchangée.

**Journalisable :** nom déclaré du serveur, nom d'outil, **nombre** d'arguments, durées, tokens,
itérations serveur, reprises, phase, décision de l'utilisateur, statut terminal,
`SideEffectPossible`, catégorie d'un refus.

**Jamais :** la demande dictée (sa longueur oui), la valeur des arguments, le contenu des
résultats (leur longueur oui), le jeton, et **l'URL du serveur** — un serveur auto-hébergé
(`mcp.acme-corp.internal/tenant-42/…`) porte une identité d'organisation.

**Règle de forme :** une action émet **exactement une** ligne terminale
`Action terminée : <Statut>`, quel que soit le chemin. C'est ce qui rend le journal auditable —
un `Select-String "Action terminée"` compte les actions et donne leur issue.

```
14:32:07.118 [INFO ] Action démarrée (serveur linear, modèle claude-sonnet-5, phase lecture, instruction 42 car.).
14:32:11.902 [INFO ] Action lecture terminée en 4,8 s — 2 outils appelés (linear/list_issues, linear/get_team), 1 itération, 3412 tokens entrée / 208 sortie.
14:32:11.910 [INFO ] Action : confirmation demandée (outil linear/create_issue, résumé 96 car.).
14:32:19.455 [INFO ] Action : confirmée par l'utilisateur après 7,5 s.
14:32:24.090 [INFO ] Action terminée : Ok (durée 17,0 s, 2 requêtes, 8532 tokens entrée / 351 sortie, effet possible : oui).
14:41:03.221 [WARN ] Action : jeton refusé par le serveur linear (401 côté MCP, hors API Claude) — reconnexion nécessaire.
15:10:12.006 [ERROR] Action : outil hors allowlist appelé (serveur linear, outil delete_issue) — interruption immédiate.
15:12:30.418 [WARN ] Action : annulée en phase écriture, 6,2 s après l'envoi — effet possible côté linear.
17:03:55.140 [INFO ] Action : confirmation abandonnée — aucune réponse en 5 min, rien n'a été envoyé.
```

Chaque ligne se lit sans la précédente (serveur et outil re-nommés) : un journal est grepé, pas lu
de bout en bout.

---

## 6. Critères d'acceptation (manuels, reproductibles)

**Prérequis de conception, à décider maintenant :** un 429 ou un refus ne se provoquent pas à la
demande, et `Tests/` n'atteint pas le réseau. Le lot livre donc un commutateur caché
`VoxLocal.exe --simulate-action-failure <statut>` (précédent : `--transcribe`,
[`App.xaml.cs:54-58`](../App.xaml.cs#L54-L58)), qui court-circuite le service **après**
construction de la requête. **Garde-fou non négociable : il ne fabrique qu'un ÉCHEC, jamais un
succès** — un faux `Ok` ferait croire qu'un ticket a été créé alors qu'aucune requête n'est
partie. Second effet : tester « serveur injoignable » exige de pointer l'URL vers un hôte mort,
donc **l'URL doit être éditable** dans les réglages.

1. **Réglage off (défaut)** — onglet présent, interrupteur décoché, aucun bouton « Agir », aucun
   libellé d'activité, aucune ligne `Action` au journal.
2. **Activé sans jeton** — le point de déclenchement est **`Collapsed`, pas désactivé** (copie de
   `IsAvailable => Enabled && HasKey`,
   [`AiRewriteService.cs:103`](../Services/AiRewriteService.cs#L103)).
3. **Lecture** — « résume mes tickets ouverts » → résumé affiché ; journal avec outil et durée,
   **aucun contenu**.
4. **Écriture confirmée** — l'objet existe côté service, bandeau `ACTION EXÉCUTÉE`, exactement une
   ligne `Action terminée : Ok`.
5. **Écriture refusée** — clic Annuler → rien n'est créé (vérifié dans l'interface web du
   service).
6. **Dictée simultanée** *(l'exigence centrale)* — action en vol, appuyer sur le raccourci : la
   dictée démarre, le badge bascule, le texte est injecté, **et au retour à `Idle` le badge
   réaffiche l'activité au lieu de disparaître**. Aucune ligne « Transition refusée ».
7. **Plafond de bulles** — `MaxVisible = 1`, action en vol, provoquer une dictée sans champ
   focalisé : la bulle d'action **ne se ferme pas**, le texte part en notification. *(Échoue sur le
   code actuel sans le correctif d'`EnforceCap`.)*
8. **Annulation avant confirmation** — « Demande annulée — rien n'a été envoyé. », rien de créé,
   journal « effet possible : non ».
9. **Annulation après confirmation** — « une opération déjà envoyée a pu aboutir ». **Les deux
   issues (créé / non créé) sont des succès du test** : c'est le message qui est testé.
10. **Échap ne casse pas l'autre canal** — action en vol → dictée → Échap (annule **la dictée
    seule**, l'action continue) → Échap (annule l'action). Aucun des deux n'est ignoré.
11. **Jeton invalide** — message pointant vers **Paramètres → Actions**, et surtout **pas** vers
    Paramètres → IA.
12. **Réseau coupé** — `Offline`, distinct de « serveur injoignable » ; l'app reste réactive, une
    dictée normale fonctionne.
13. **Non-réponse** — 5 min → « Proposition expirée », rien n'est créé.
14. **Statuts non provocables** — un passage par statut via `--simulate-action-failure`, message
    français exact, une seule ligne terminale.
15. **Géométrie** — [`Tests/NoteBubbleSmokeTests.cs`](../Tests/NoteBubbleSmokeTests.cs) étendu : la
    barre ne déborde pas des 376 px avec Confirmer + Annuler + Insérer + Copier + ✕, en tailles
    **Normale et Grande**.
16. **Retour EXACT, lot désactivé** — rejouer et comparer à la version publiée : dictée dans un
    champ ; dictée sans champ ; retouche IA ; Échap pendant une dictée ; **Échap à `Idle` ne fait
    toujours rien** ; les cinq onglets ; démarrage et arrêt. Journal sans aucune ligne
    `Action` / `Activité` ; `settings.json` existant inchangé hormis la section `actions` à ses
    défauts.

**Automatisable dans `Tests/` (sans réseau)** : ordre des événements d'`ActivityTracker` et
absence d'émission sous verrou ; vérificateur d'allowlist (fonction pure) ; classificateur sur
réponses synthétiques (`refusal`, `pause_turn`, `max_tokens`, JSON invalide) → verrouille les
messages français ; géométrie de la bulle.

---

## 7. Pièges anticipés

1. **Un 401 du serveur MCP n'est pas une exception.** *Symptôme :* l'action « réussit » avec un
   résumé vide. *Règle :* inspecter chaque `mcp_tool_result` ; `is_error` est une branche d'échec à
   part entière.
2. **`Role` est ambigu entre les deux namespaces.** *Symptôme :* `CS0104`. *Cause :* le connector
   impose la voie **beta**, `AiRewriteService` utilise la non-beta. *Règle :* n'importer que le
   namespace beta ; aliaser au besoin.
3. **`Uninstall()` du hook est inconditionnel.** *Symptôme :* une dictée qui se termine tue Échap
   pour l'action encore en vol. *Règle :* un seul `RefreshEscapeHook()`, appelé par les deux
   sources, prédicat excluant `Injecting`.
4. **`MaxRetries = 1` duplique un effet de bord.** *Symptôme :* deux tickets créés après un délai
   réseau. *Règle :* client d'action distinct, `MaxRetries = 0`.
5. **`BetaContentBlock` n'a pas de `.ToParam()`.** *Symptôme :* la reprise sur `pause_turn` ne
   compile pas, ou compile en JSON dégradé. *Règle :* reconstruire chaque variante ; ne jamais
   ajouter « Continue. ».
6. **Sortie structurée + outils dans le même appel.** *Symptôme :* le modèle rend le JSON sans
   avoir appelé d'outil. *Règle :* valider au premier essai ; sinon replier sur un JSON délimité
   demandé dans le prompt système — exactement comme le §7.12 a dû replier après le refus du
   *prefill*.
7. **La bulle change de hauteur trois fois.** *Règle :* `NotifyLayoutChanged()` **et**
   `ReseatBackdrop()` à chaque phase (§7.9.7, §7.12.5 n° 1).
8. **`EnforceCap` ferme une bulle occupée** via `?? _bubbles[0]`
   ([`NoteBubbleManager.cs:118-131`](../UI/NoteBubbleManager.cs#L118-L131)). *Règle :* si tout est
   occupé, ne rien fermer et refuser la nouvelle bulle.
9. **La barre d'actions déborde.** *Règle :* libellés courts, et **le test de géométrie est étendu
   avant** d'ajouter les boutons.
10. **Le jeton finit dans `settings.json`.** *Règle :* `settings.json` ne porte que **nom + URL** ;
    le jeton vit dans `mcp-credentials.dat`.
11. **Deux `Glow()` enchaînés ne s'enchaînent pas** (§7.12.5 n° 5). *Règle :* retombée différée.
12. **Passer par `Error` pour afficher l'activité.** *Symptôme :* un échec d'action sonne comme
    une fin de dictée et disparaît après 3 s. *Règle :* API `ShowActivity` / `ClearActivity`
    dédiée sur le badge.

---

## 8. Coût et latence

| Phase | Tokens attendus | Latence |
|---|---|---|
| Reconnaissance (1-3 outils) | 3 000-15 000 entrée, 150-400 sortie | 5-20 s |
| Exécution (1 outil) | 1 000-3 000 entrée, 80-200 sortie | 3-10 s |

Sur `claude-sonnet-5` (3 $ / 15 $ le million ; tarif d'introduction 2 $ / 10 $ jusqu'au
31/08/2026), une action complète coûte de l'ordre de **0,02 à 0,05 €**. Poste dominant : la
**définition des outils** renvoyée à chaque appel → `cache_control` sur le `mcp_toolset` dès
l'étape 2, et `defer_loading` si un serveur expose des dizaines d'outils.

Mesure : les lignes du §5 portent déjà durée et tokens des deux appels ; après dix actions réelles
on compare au tableau et on corrige la spec.

---

## 9. Fichiers touchés ou créés

| Fichier | Rôle |
|---|---|
| `Services/McpActionService.cs` *(nouveau)* | Deux appels, allowlists, `Classify` à deux plans, comparaison d'arguments, client `MaxRetries = 0`. |
| `Services/McpCredentialStore.cs` *(nouveau)* | Jetons multi-serveurs, DPAPI, entropie distincte, `TryLoad`. |
| `Core/ActivityTracker.cs` *(nouveau)* | Canal d'état parallèle, hors machine à états. |
| [`Models/Settings.cs`](../Models/Settings.cs) | `ActionsSettings` + `McpServerConfig` (nom, URL, outils de lecture, outils d'écriture). |
| [`Services/SettingsService.cs`](../Services/SettingsService.cs) | `Sanitize` : `https://` obligatoire, noms uniques, bornes. |
| [`UI/SettingsWindow.xaml(.cs)`](../UI/SettingsWindow.xaml) | Onglet **Actions** (7ᵉ), vocabulaire de contrôles du §9.7, tout via `Save()`. |
| [`UI/BadgeWindow.xaml.cs`](../UI/BadgeWindow.xaml.cs) | `ShowActivity` / `UpdateActivity` / `ClearActivity` ; **unique** retouche de `HandleState`, branche `Loading/Idle` ([:202-226](../UI/BadgeWindow.xaml.cs#L202-L226)). |
| [`UI/NoteBubbleWindow.xaml(.cs)`](../UI/NoteBubbleWindow.xaml) | Boutons Agir / Confirmer / Annuler, phases, `SetText` reste le point de passage unique. |
| [`UI/NoteBubbleManager.cs`](../UI/NoteBubbleManager.cs) | **Correctif d'`EnforceCap`** ([:118-131](../UI/NoteBubbleManager.cs#L118-L131)). |
| [`App.xaml.cs`](../App.xaml.cs) | Instanciation du tracker, `RefreshEscapeHook()` unifié ([:154-163](../App.xaml.cs#L154-L163)), aiguillage d'`EscapePressed` ([:156](../App.xaml.cs#L156)), infobulle ([:490](../App.xaml.cs#L490)), arrêt ([:547](../App.xaml.cs#L547)). |
| [`Core/HotkeyManager.cs`](../Core/HotkeyManager.cs) | **Étape 5 seulement** : troisième raccourci (le lot 18 a déjà fait passer le composant à N raccourcis). |
| [`Tests/NoteBubbleSmokeTests.cs`](../Tests/NoteBubbleSmokeTests.cs) + nouveaux tests | Géométrie à 5 boutons ; tracker ; allowlist ; classificateur. |
| [`docs/SPEC.md`](SPEC.md) | Voir §10. |
| [`CLAUDE.md`](../CLAUDE.md) | Corriger « seul chemin réseau » et « pas de suite de tests » ; passer de deux à **trois** fonctionnalités réseau. |
| [`docs/COMMERCIALISATION.md`](COMMERCIALISATION.md) | Reformuler « 100 % hors ligne » (déjà en retard depuis le lot 17). |

`Core/ActivityTracker.cs` est le seul fichier hors §4.1 tel qu'écrit — et le §4.1 étant déjà
périmé de sept fichiers, il est remis à jour dans le même lot.

---

## 10. Sections de spec à écrire (règle n° 1 : la spec est normative)

| Section | Ce qu'elle arrête |
|---|---|
| **§7.14** *(nouveau)* | Le parcours d'une action : deux appels, allowlists, confirmation par clic, expiration à 5 min, bandeau « ACTION EXÉCUTÉE », doctrine d'annulation R1-R4, canal d'état parallèle (invariants (a) et (b) de D4), règle d'arbitrage du badge. |
| **§9.9** *(nouveau)* | Onglet Paramètres → **Actions** : registre de serveurs, URL éditable, jeton masqué, « Tester la connexion », couplage au réglage des bulles. |
| **§10.5** *(nouveau)* | `mcp-credentials.dat` : DPAPI `CurrentUser`, entropie distincte, format, pourquoi ce n'est **pas** `credentials.dat`. |
| **§4.1** *(mise à jour)* | Ajouter les sept fichiers manquants + les trois nouveaux. |
| **§4.3** *(correction)* | Reporter `Idle → Loading`, autorisé par le code depuis l'Annexe D n° 20. |
| **§1.1** *(reformulation)* | Trois fonctionnalités réseau, dont une qui **exécute** au nom de l'utilisateur ; absence de ZDR sur le trafic MCP. |
| **§13** *(extension)* | Le vocabulaire de journalisation du §5, et la règle « exactement une ligne terminale ». |
| **Annexe D** | À partir de **74** (61-64 sont dupliqués). |

---

## 11. Hors périmètre, explicitement

Serveurs MCP **locaux** (stdio) ; **flux OAuth** dans l'application ; plusieurs écritures par
action ; enchaînement automatique d'actions ; mémoire entre actions ; ressources et prompts MCP
(le connector ne gère que les outils) ; Managed Agents ; annulation d'une action **déjà exécutée**
côté service.

---

## 12. Vérification de bout en bout

1. `Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue` puis
   `& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" build VoxLocal.csproj -c Release --no-restore`.
2. `& $dotnet test Tests\VoxLocal.Tests.csproj` — géométrie aux deux tailles de texte, tracker,
   allowlist, classificateur.
3. Dérouler la recette du §6, points 1 à 16, avec un vrai serveur MCP distant et un vrai compte.
4. `Get-Content "$env:LOCALAPPDATA\VoxLocal\logs\voxlocal-$(Get-Date -Format 'yyyy-MM-dd').log"` —
   vérifier qu'aucune ligne ne contient de contenu, d'arguments, d'URL ni de jeton.
