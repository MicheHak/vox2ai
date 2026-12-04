# Audit du 02/09/2026 — mémoire, performance, production readiness

> **Statut : AUDIT STATIQUE, RIEN DE CODÉ.** `main` @ `b8056e4`, lecture intégrale des 56
> fichiers de production (25 671 lignes) par quatre relectures parallèles (cœur audio/session,
> UI/Glass, services, transversal), chaque constat **revérifié sur pièce** avant d'entrer ici.
> Le code ne se compile pas sur la machine d'audit (VPS Linux) : aucune mesure dynamique.
> Prolonge `PLAN-25-AUDIT-MEMOIRE-PERF.md` (27/08) : ses lots A et E sont vérifiés livrés
> (§5), ses lots B, C, D restent ouverts. Priorité donnée aux ~9 400 lignes arrivées depuis
> (plans 27 et 28), jamais auditées pour la mémoire.

## 1. Verdict en cinq lignes

1. **Aucune fuite mémoire progressive à l'usage courant** : le verdict du plan 25 tient. Une
   seule rétention définitive trouvée, à fenêtre étroite (§3, C-UI-1 : bulle fermée pendant
   une animation de 150 ms).
2. Le socle est **nettement au-dessus de la moyenne** : analyseurs `latest-recommended` et
   avertissements en erreurs sur les deux projets, 525 tests xUnit hors réseau/micro, décisions
   sorties en fonctions pures, trois gestionnaires d'exceptions globaux, journal sans texte.
3. **Cinq défauts de concurrence** méritent une correction avant toute release (§3, P2 code) :
   un d'entre eux touche la **confidentialité** (le texte d'une dictée humaine peut partir
   chez l'agent MCP).
4. Ce qui sépare l'app d'un produit « tier 1 » n'est **pas le code, c'est la distribution** :
   auto-update mort et muet, aucune CI, aucune signature Authenticode, deux chaînes
   d'installation qui se détruisent mutuellement (§4).
5. Le poste mémoire n° 1 reste un **choix produit** non arbitré : l'instance partielle
   (~600-700 Mo, plan 25 §3.5, lot D).

## 2. Chiffres

| | |
|---|---|
| Constats P1 | 1 (distribution) |
| Constats P2 code | 13 |
| Constats P2 distribution | 5 |
| Constats P3 | 26 |
| Correctifs du plan 25 vérifiés | A2 OK · A3 OK incomplet · A4 OK incomplet · A5 OK · E2 OK · E3 OK incomplet · E4 OK · E5 OK |
| Soupçons écartés sur pièce | ~45 (§7) |

## 3. Constats P2 — code (à corriger avant release)

Classés par gravité de conséquence. Chaque ligne : Fichier:ligne, constat, scénario, correctif.

### C-CORE-1 · Le courtier MCP peut remettre à l'agent le texte d'une dictée HUMAINE — confidentialité

`Core/DictationBroker.cs:90` (abonnement `SessionEnded += OnEnded`) puis `:101-110` (test
`IsActive` + `TryStart` dans le dispatcher) ; `Core/TranscriptionSession.cs:760`
(`SessionEnded?.Invoke`) → `:780` (`CompactLohOnce()`, GC gen2 bloquant sur ~1,4 Go) →
`:781` (`IsActive = false`).

Le courtier s'abonne **avant** de tester `IsActive`. Une session humaine qui finit entre les
deux résout le `TaskCompletionSource` avec le texte de l'utilisateur ; `IsActive` ne tombe
que des dizaines à centaines de ms plus tard (la compaction LOH est entre les deux). Le
dispatcher voit alors `IsActive == false`, démarre la session MCP, et `Task.WhenAny`
(`:135`) rend **immédiatement** la dictée humaine à l'agent. La session MCP tourne orpheline.

**Correctif** : déplacer l'abonnement `SessionEnded += OnEnded` **dans** la lambda du
dispatcher, après le test `IsActive` et avant `TryStart`. Voir aussi C-CORE-P3-2 (ordre
`IsActive` / `Idle`), qui réduit la fenêtre.

### C-CORE-2 · Les hooks bas niveau vivent sur le fil UI, que la retouche de sélection bloque par `Thread.Join`

Hooks posés depuis le fil UI : `App.xaml.cs:296` (`_wheelHook`), `:304` (`_ctrlTapHook`),
`:309-315` (`_escapeHook`). Blocages du fil UI : `App.xaml.cs:1110` (`_injector.Inject` dans
`DeliverSelectionRewrite`) et `:1140` (`CopyToClipboard`) ; `Core/TextInjector.cs:50` et
`:156` (`thread.Join()`), avec `Sleep(150)+Sleep(40)+≤200 ms+Sleep(120)` (`:77,120,123,127`).

Un hook `WH_KEYBOARD_LL`/`WH_MOUSE_LL` est servi par la boucle de messages du fil qui l'a
posé. Pendant les 200-500 ms de `Join`, **chaque frappe et chaque mouvement de souris du
bureau** attend le hook jusqu'au `LowLevelHooksTimeout` ; depuis Windows 7, un hook qui
dépasse est **retiré silencieusement**. Les 4 frappes synthétiques de `SendCtrlV`
(`TextInjector.cs:200-207`) passent elles-mêmes par `CtrlTapHook` sur le fil bloqué.

Scénario : après quelques retouches de sélection injectées, le double-Ctrl (§7.17) et
Ctrl+Alt+molette (§7.16) cessent de répondre ; `IsInstalled` reste vrai, aucune ligne de
journal ; entre-temps, latence d'entrée sur tout le bureau à chaque injection.

**Correctif** : dans `StartSelectionRewrite` (déjà `async`), exécuter `Inject` /
`CopyToClipboard` via `await Task.Run(...)` ; à terme, héberger les hooks sur un thread dédié
avec sa propre boucle de messages.

### C-CORE-3 · Le fil `PartialLoop` survit à sa session (aperçu périmé + double boucle)

`Core/TranscriptionSession.cs:631-632` (`_partialThread?.Join(500)`), `:315` (condition de
boucle), `:349` (garde après `DecodePartial`), `:251` et `:266` (`TryStart` remet les deux
drapeaux à zéro).

`DecodePartial` sur jusqu'à 25 s d'audio avec 2 threads dépasse aisément 500 ms. Après le
timeout, la référence est perdue mais le thread vit. S'il est encore dans `DecodePartial`
quand `TryStart` de la session suivante remet les drapeaux : `PartialTextChanged` affiche le
fragment de la **dictée précédente** sur le badge de la nouvelle, puis **deux** `PartialLoop`
se disputent `_partialBusy` jusqu'au prochain `EndSession`.

**Correctif** : numéro de génération de session capturé par le thread, comparé avant tout
`Invoke` et à chaque tour ; ou `Join()` non borné dans `FinalizeSession` (la durée est bornée
par l'audio).

### C-UI-1 · Une bulle fermée pendant une animation de révélation relance ses horloges pour toujours

`UI/NoteBubbleWindow.Reveal.cs:139-147` : le `Completed` de l'animation appelle
`Root.SetMotionSuspended(false)` et `Aura.SetMotionSuspended(false)` **avant** de tester
`_closing` (`:147`). `UI/Glass/GlassSurface.cs:316-327` et `UI/Glass/AuraLayer.cs:539-550`
relancent alors `StartPulse()`/`StartClock()` ; `OnUnloaded` (`GlassSurface.cs:928-932`,
`AuraLayer.cs:130-134`) arrête les horloges mais ne pose **aucun drapeau**. L'énergie tenue par
`HoldEnd` (0,16 / 0,44 / 0,78) ne descend jamais sous les seuils d'auto-arrêt (0,01 / 0,005).

Scénario : bulle survolée (animation 150-170 ms en vol) → `Close()` direct par `EnforceCap`
(`UI/NoteBubbleManager.cs:472-473`, fin de toute dictée qui ouvre une bulle) ou `CloseAll`.
≤ 170 ms plus tard, `Completed` relance 8 `StreamGeometry` + `InvalidateVisual` à 24 Hz et
3 `ImageBrush` à 20 Hz sur une fenêtre morte, **enracinée par ses `DispatcherTimer` jusqu'à la
fin du processus**. Cumulatif. C'est la seule rétention définitive trouvée par l'audit.

**Correctif** : tester `_closing` en première ligne du `Completed` ; faire refuser
`StartPulse`/`StartClock` après `Unloaded` (drapeau posé dans `OnUnloaded`, levé dans
`OnLoaded`).

### C-SVC-1 · `InvalidateClient` dispose un client HTTP possiblement sous une requête en vol

`Services/OpenAiCompatProvider.cs:180-187` (`_client?.Dispose()`),
`Services/AnthropicApiProvider.cs:170-181` et `:195-203` (`DisposeClient()`). Appelants :
`Services/AiPowerController.cs:108` — dont le commentaire `:105-107` (« ne fait que lâcher
la référence, l'appel en vol garde la sienne ») est devenu **faux** —,
`UI/SettingsWindow.Ai.cs:249,281,333,545,560,653`, `Services/PowerSelfTest.cs:92,108`.

Scénario : retouche au cran 5 (60-90 s) en cours, un cran de molette pendant l'attente →
client disposé sous la requête → `TaskCanceledException` classée « délai dépassé »
(`AnthropicApiProvider.cs:754-758`, `OpenAiCompatProvider.cs:740-745`) ou
`ObjectDisposedException` non rattrapée dans `PostAsync` (seuls `HttpRequestException`/OCE le
sont) → « Retouche impossible ». Idem pour une correction auto pendant l'enregistrement des
Paramètres.

**Correctif** : ne jamais disposer sous une requête — différer la libération de l'ancien client
(file vidée après le plus long délai possible, 120 s) ou `SocketsHttpHandler` partagé avec
`PooledConnectionLifetime` sans jamais disposer.

### C-SVC-2 · Réponse HTTP du prestataire compatible lue sans plafond

`Services/OpenAiCompatProvider.cs:681` (`ResponseContentRead`) puis `:708`
(`ReadAsStringAsync`) ; client `new HttpClient()` (`:204`) sans `MaxResponseContentBufferSize`
(défaut 2 Go).

Scénario : base URL « Personnalisé » pointant sur un proxy/portail qui répond 200 avec une
page de plusieurs dizaines de Mo → chaîne matérialisée intégralement (×2 en UTF-16), à chaque
dictée si la correction auto est active. Sur Anthropic, le SDK borne par `max_tokens` ; ici
rien.

**Correctif** : `MaxResponseContentBufferSize = 4 Mo` dans `Client()` et mapper l'exception de
dépassement en `Failed`.

### C-SVC-3 · Base URL enregistrée sans validation → exception hors `try` → état `Error`

`UI/SettingsWindow.Ai.cs:302,324` (`compat.BaseUrl = …Trim()` sans `IsAbsoluteHttpUrl`,
appliquée seulement au chargement, `Services/SettingsService.cs:243,265-268`).
`Services/OpenAiCompatProvider.cs:667` construit `HttpRequestMessage` hors du `try` (`:679`) ;
`:677` `AuthenticationHeaderValue` lève `FormatException` sur une clé avec saut de ligne ;
`:727-745` ne rattrapent que `HttpRequestException`/OCE.

Scénario : faute de frappe dans le champ URL → `UriFormatException` via `OnAiTestClick`
(`async void` sans `catch`, `UI/SettingsWindow.Ai.cs:658-698`) → `DispatcherUnhandledException`
(`App.xaml.cs:561-566`) → machine à états en `Error`. « Ne lève jamais » (`:470-471`) est faux.

**Correctif** : valider dans `OnCompatFieldCommitted` avec la même fonction pure ; construire
requête et en-tête sous le `try` ; rattraper `InvalidOperationException` /
`NotSupportedException` / `UriFormatException` / `FormatException` → `Failed`.

### C-SVC-4 · E3 : le dépassement de volume du CLI n'est signalé qu'à l'échéance

`Services/ClaudeCodeAgent.cs:809` : `Task.WhenAll(outTask, errTask).WaitAsync(deadline)`.
Quand stdout déborde, `ReadBoundedAsync` rend `(string.Empty, true)` (`:865`) et cesse de
vider le tube ; mais `errTask` ne finit que sur EOF de stderr. Le CLI, bloqué en écriture sur
un stdout plein, ne sort jamais → `WhenAll` attend `deadline` (20-600 s, `:417`), exactement le
retard que le commentaire `:806-808` prétend éviter. La borne **mémoire** tient.

**Correctif** : `WhenAny` sur les deux lecteurs + test du drapeau dès le premier retour, puis
`TryKillTree` immédiat.

### C-SVC-5 · L'écriture de stdin précède les lecteurs et échappe à l'échéance

`Services/ClaudeCodeAgent.cs:791-794` : `WriteAsync(stdin, ct)` avant `ReadBoundedAsync`
(`:800-801`) et avant la création de `deadline` (`:803`). Les flux `Process` sont des tubes
synchrones sous Windows : `ct` n'est consulté qu'à l'entrée. Si le CLI émet ≥ 4 Ko avant de
consommer stdin et que le prompt dépasse 4 Ko (appel 1 : note entière + catalogue,
`ActionService.cs:332-374`) : interblocage, ni `deadline` ni Échap ne libèrent.

**Correctif** : démarrer les lecteurs AVANT l'écriture ; écriture sous `deadline` sur sa
propre tâche.

### C-SVC-6 · Citation `cmd.exe` cassée si le chemin de `claude.cmd` contient un espace — à confirmer sur Windows

`Services/ClaudeCodeAgent.cs:756,767-772` : `cmd.exe /c "<exe>" <args>` via `ArgumentList`,
qui cite l'exe s'il contient un espace et le schéma JSON avec `\"`. Règle de `cmd /?` : plus de
deux guillemets sur la ligne → cmd retire le **premier et le dernier** → la commande devient
`C:\Users\Jean`. Seul l'appel 1 est touché (`JsonSchema` renseigné, `ActionService.cs:384`).
Déclencheur : `%APPDATA%` ou une entrée de PATH avec un espace (compte « Jean Dupont »). Les
tests terrain ont été faits sur un profil sans espace.

**Correctif** : `cmd /d /s /c ""<exe>" <args>"` (ligne entière re-citée), ou résoudre le shim
en `node.exe <script>` et se passer de cmd.

### C-SVC-7 · Inondation du journal si la création du tube MCP échoue durablement

`Services/McpPipeServer.cs:82-88` : `_log.Error(…, ex)` (~1 Ko avec la pile) puis
`Task.Delay(500)`, ×4 boucles ≈ 8 lignes/s ≈ **700 Mo/jour** ; `Logger.TryRotate`
(`Services/Logger.cs:223-236`) ne tourne qu'au démarrage et par âge. Déclencheur réel : le
mutex d'instance unique est `Local\` (`App.xaml.cs:119`, portée session) alors que le tube est
global par utilisateur (`McpPipeServer.cs:31`) → même compte ouvert deux fois (console + RDP)
= deux instances tray, la seconde bute sur `MaxServerInstances` à chaque tentative.

**Correctif** : recul exponentiel (500 ms → 60 s) et une ligne par changement d'état ; mutex
`Global\` ou nom de tube suffixé de l'identifiant de session.

### C-APP-1 · Les gestionnaires d'exceptions sont installés APRÈS le mutex et le journal ; un échec de `OnStartup` laisse un processus fantôme

`App.xaml.cs:119-127` vs `Services/Logger.cs:28`, `Services/SettingsService.cs:37`,
`Services/CredentialStore.cs:57`. `Logger` fait `Directory.CreateDirectory` hors `try`. Une
exception plus loin dans `OnStartup` est avalée par `DispatcherUnhandledException`
(`Handled = true`, `:561-566`) sans que la construction reprenne.

Scénario : `%LOCALAPPDATA%` en lecture seule → crash WPF nu sans journal ; `%APPDATA%\VoxLocal`
inaccessible → l'app « survit » **sans icône ni raccourci**.

**Correctif** : handlers en première instruction ; construction dans un `try` qui journalise,
notifie et `Shutdown(1)`.

### C-APP-2 · `DispatcherUnhandledException` force `Error` pendant une dictée → session orpheline, Échap inopérant

`App.xaml.cs:561-566` (`TryTransition(Error)` toujours permis) ; `:309-315` (le passage à
`Error` désinstalle `EscapeHook`) ; `Core/AppState.cs:53,87-89` (`Error → Idle` en 3 s).

Scénario : une exception UI quelconque pendant `Listening` : état `Error` puis `Idle` alors que
la capture tourne ; Échap ne fait plus rien ; le raccourci répond « Une session est déjà en
cours » ; les transitions de fin de session sont refusées. Se résorbe seul en ≤ 55 s.

**Correctif** : si `_session?.IsActive`, appeler `_session.Cancel()` plutôt que forcer `Error`.

### C-CORE-4 · Correctifs A3/A4 incomplets : quatre chemins abandonnent encore un `MMDevice`

- `Core/AudioCapture.cs:81-84` : `new WasapiCapture(device, …)` est **hors** du `try` (`:87`) ;
  le constructeur NAudio active le client COM et jette si le micro est bloqué par la
  confidentialité Windows → ni capture ni device libérés (trou dans A3).
- `App.xaml.cs:359-365` : la résolution de démarrage n'est jamais disposée.
- `Core/TranscriptionSession.cs:230-234` : retour anticipé (transition refusée),
  `resolution.Device` perdu.
- `Core/AudioDeviceManager.cs:98-99` et `:136-147` : si `State`/`FriendlyName` jette, `d` n'est
  pas disposé.

Ponctuel, non progressif — mais c'est le contrat « possession » de `AudioCapture.cs:72-76` qui
n'est pas tenu.

**Correctif** : englober le `new WasapiCapture` dans le `try` ; `using` dans `OnStartup` ;
disposer sur les retours anticipés.

## 4. Constats P1/P2 — distribution (ce qui sépare d'un produit tier 1)

| Sév. | Où | Constat | Correctif |
|---|---|---|---|
| **P1** | `App.xaml.cs:82`, `Services/UpdateService.cs:56-60` | **Auto-update toujours hors service** (dépôt privé → 404, fail-open `Warn` seulement). Aucun correctif n'atteint une installation déployée ; la panne est muette. Connu depuis le 29/07 (`PLAN-23`). | Trancher D-A de PLAN-23 (dépôt public), changer l'URL ; remonter un `Warn` au tray après N échecs. |
| P2 | `.github/` absent | **Aucune CI** : les 525 tests et `TreatWarningsAsErrors` ne s'exercent que sur un poste. Un push depuis le VPS (qui ne compile pas) casse `main` sans signal. | Workflow `windows-latest` : build + `dotnet test` sur push/PR. |
| P2 | `scripts/build-velopack.ps1:78-84`, `installer/VoxLocal.iss` | **Aucune signature Authenticode** (documentée requise dans les notes de commercialisation hors dépôt, TODO n° 3). SmartScreen « Éditeur inconnu » ; la MAJ silencieuse (`UpdateService.cs:72`) n'a que TLS comme barrière. | Certificat OV, `--signParams` vpk + `SignTool` Inno. |
| P2 | `installer/VoxLocal.iss:104-112`, `:49-53` | Deux chaînes d'installation pour la même 1.2.0 ; le désinstalleur Inno **efface la racine Velopack** ; deux clés `Run` possibles. | Retirer l'Inno de la distribution (ou le restreindre à `-DeployModel`). |
| P2 | `Services/ModelDownloader.cs:46-47,55-72` | Modèle téléchargé en HTTPS mais **sans empreinte SHA-256** : proxy TLS d'entreprise ou asset remplacé → ONNX arbitraire chargé par onnxruntime. | Épingler les SHA-256 des deux assets. |
| P2 | `VoxLocal.csproj:27-29` | Icône déclarée **« PLACEHOLDER temporaire (logo filigrané) »**. | Logo définitif avant release. |

## 5. Vérification des correctifs du plan 25 (lots A et E)

| Lot | Verdict | Preuve |
|---|---|---|
| A2 recognizer sous verrou | **OK** | `SpeechEngine.cs:313-326`, `:335-345`, libération `:391-400`. La course §3.2 disparaît structurellement. |
| A3 `Start` nettoie sa capture | **OK, incomplet** | `AudioCapture.cs:87-123` correct ; trou `:81-84` (C-CORE-4). |
| A4 `MMDevice` disposés | **OK sur les 5 sites du plan, KO sur 4 autres** | OK : `AudioDeviceManager.cs:57,71,103,147`, `AudioCapture.cs:119,160`. KO : C-CORE-4. |
| A5 minuteries de la bulle | **OK, avec réserve** | `NoteBubbleWindow.xaml.cs:884-899` : 4 minuteries à champ arrêtées. Réserve : rien n'empêche de les **réarmer** après `OnClosed` (C-UI-1) ; 2 `settle` locaux de 1,1 s non arrêtables (admis). |
| E2 ligne du tube 64 Ko + 10 s | **OK** | `McpPipeServer.cs:38-40,191-228` : blocs 4 Ko, `CancelAfter` réarmé, plafond testé avant `Add`. Réserve mineure `:215` (ligne partielle rendue à `n == 0`). |
| E3 sortie CLI 16 Mo | **OK mémoire, KO délai** | `ClaudeCodeAgent.cs:209,837-847,856-868` : budget partagé, `TryConsume` avant `Append`. Défaut C-SVC-4. |
| E4 `Load` ne retient rien | **OK** | `SpeechEngine.cs:204-205,262-263` sous verrous. |
| E5 plafonds au chargement | **OK** | `HistoryService.cs:73-80,89-95`, `FavoritesService.cs:255-262,271-278` ; ordre de composition vérifié (`App.xaml.cs:134-135` avant `:151`). |

## 6. Constats P3 — durcissements

### Cœur audio / session

| Réf. | Où | Constat | Correctif |
|---|---|---|---|
| CORE-P3-1 | `Core/AudioCapture.cs:49,181` | L'anneau de 60 s (`Ring`, 3,84 Mo en LOH) est écrit sous verrou à chaque rappel WASAPI et **n'est lu nulle part** (grep exhaustif : aucun appelant de `Ring`, `ReadLast`, `ReadFrom`, `TotalWritten`). Le plan 25 §2 le classait « anneau à copie » : il est mort. | Retirer `Ring` et `AudioRingBuffer` (amender §5.3 si normatif). |
| CORE-P3-2 | `Core/TranscriptionSession.cs:755,776-781` | `IsActive` reste vrai après la transition `Idle`, pendant `Array.Clear` + `CompactLohOnce()` → « Une session est déjà en cours » à tort sur deux dictées enchaînées ; élargit C-CORE-1. `CompactLohOnce()` court même sans allocation LOH (session annulée, silence). | `IsActive = false` avant `Idle` ; conditionner la compaction à `_speechSeen` (sans toucher à la cadence, lot C). |
| CORE-P3-3 | `Core/TranscriptionSession.cs:491,519` | Allocation LOH sous `_vadGate` sur le thread WASAPI à chaque segment clos (`vad.Front()` copie jusqu'à 1,9 Mo ; `new float[length]` idem). Absorbé par le tampon 5 s, mais c'est le motif corrigé pour les partiels (P4). | Ne relever que `Start`/`Length` sous verrou, copier dehors. |
| CORE-P3-4 | `Core/SpeechEngine.cs:228,234` | Recognizers **affectés hors verrou** dans `Load`. Seul conflit : `Dispose()` pendant le chargement de démarrage (~1,4 Go réalloués, personne ne libère ; sans effet puisque le processus sort). À traiter si le rechargement à chaud (lot D option 3) est retenu. | Affecter sous les verrous. |
| CORE-P3-5 | `App.xaml.cs:1322-1363` | `AnthropicApiProvider`, `OpenAiCompatProvider` (IDisposable, `HttpClient`) et `_broker._gate` non disposés au démontage. Sans effet (processus sort). | `using`/`Dispose` dans `TeardownOnce`. |

### UI / Glass

| Réf. | Où | Constat | Correctif |
|---|---|---|---|
| UI-P3-1 | `UI/BadgeWindow.xaml.cs:257-291` vs `:584` | **Badge désactivé** (§9.4) : `SetLiquid`, `SetAura`, `StartListeningPulse`, `SetCaret`, `_meterTimer` armés à chaque dictée, puis `ShowBadge()` sort sans `Show()`. Pulse 24 Hz + aura 20 Hz + vumètre 15 Hz + 6 animations `Forever` pour une fenêtre jamais montrée. | Dans `HandleState`, ne toucher ni horloges ni animations quand `!Badge.Enabled`. |
| UI-P3-2 | `Core/ClipboardImage.cs:33-37,72-79`, `Core/SelectionCapture.cs:297,333-336` | La borne « image refusée sans être décodée » (40 Mpx) est **illusoire** : `Clipboard.GetImage()` matérialise déjà tous les pixels (HBITMAP OLE + copie WIC, 2 × 4 o/px) avant `Compute()`. Une capture 8K = pic de 260-480 Mo. `OutOfMemoryException` rattrapée en `Illisible`, pas de crash. | Lire l'en-tête CF_DIB (`BITMAPINFOHEADER`) avant `GetImage()` ; à défaut corriger les commentaires. |
| UI-P3-3 | `App.xaml.cs:1062` | Vignette décodée en pleine résolution (≤ 1568 px ⇒ ~7 Mo BGRA) pour une `Image` de 30 × 20 px, retenue toute la dictée. | `BitmapImage` + `DecodePixelWidth = 60` + `Freeze()`. |
| UI-P3-4 | `UI/SettingsWindow.xaml.cs:988-989` | `DownloadProgress` passé en `Collapsed` sans `IsIndeterminate = false` → `Storyboard` `Forever` (`Theme.xaml:788-802`) tourne sur un élément invisible tant que Paramètres reste ouvert. | `IsIndeterminate = false` avant `Collapsed`. |
| UI-P3-5 | `UI/FavoritesWindow.xaml.cs:389,304-387` | Le plateau des favoris est **reconstruit intégralement à chaque frappe** de recherche (toutes les `BoardLane`/`BoardSlot` recréées, `DropShadowEffect` BlurRadius 30 par carte, ≤ 200 cartes) alors que la recherche ne fait qu'estomper. | Rendre `SearchOpacity` observable et la mettre à jour en place. |
| UI-P3-6 | `UI/NoteBubbleWindow.Reveal.cs:167` | Deux échantillonnages GDI bloquants (~13 ms `DwmFlush` + `StretchBlt` + 2 `BoxBlur`, fil UI) par passage de souris sur une bulle. Assumé §7.10.8. | Coalescer ou n'échantillonner qu'au repli. |
| UI-P3-7 | `UI/SettingsWindow.xaml.cs:287,874-892` | `RefreshServersAsync` (jusqu'à 60 s) et `RefreshModelInfo` écrivent dans les contrôles d'une fenêtre fermée. Inoffensif. | Garde `IsLoaded` comme `OnAiTestClick:693`. |
| UI-P3-8 | `Native/MonitorInfo.cs:294-320`, `Core/SpeechEngine.cs:49` | Code mort : `WorkAreaOfWindow` (plus d'appelant depuis Annexe D 166), `LoadCompleted` (aucun abonné). | Retirer. |

### Services

| Réf. | Où | Constat | Correctif |
|---|---|---|---|
| SVC-P3-1 | `Services/OpenAiCompatProvider.cs:204` | `new HttpClient()` à vie du processus sans `PooledConnectionLifetime` : un changement de DNS (VPN, Wi-Fi) n'est jamais repris. | `SocketsHttpHandler { PooledConnectionLifetime = 5 min }`. |
| SVC-P3-2 | `Services/OpenAiCompatProvider.cs:676-677`, `SettingsService.cs:265-268` | La clé `Bearer` part en clair sur `http://` vers un hôte **non local** (`Sanitize` accepte `http`). | Refuser ou avertir `http` hors boucle locale quand une clé existe. |
| SVC-P3-3 | `Services/McpPipeServer.cs:171` | `WaitForPipeDrain()` synchrone, non annulable : un client qui ne lit jamais la réponse bloque une des 4 boucles pour toujours. | Supprimer (`FlushAsync` suffit). |
| SVC-P3-4 | `Services/McpPipeServer.cs:264` | `req.TimeoutMs` non borné (≈ 24 jours) transmis au courtier. | `Math.Clamp(…, 1 000, 600 000)`. |
| SVC-P3-5 | `Services/McpPipeServer.cs:214-215` | Ligne partielle rendue à la déconnexion (contredit `:183-185`) → dictée démarrée pour un client parti, annulée aussitôt (micro ouvert/fermé, badge qui clignote). | `return null` quand `n == 0`. |
| SVC-P3-6 | `Services/McpPipeServer.cs:281-283` | `_cts.Dispose()` après attente bornée 2 s : une boucle encore vivante lève `ObjectDisposedException` non couverte. | Ne disposer que si `WaitAll` a rendu vrai. |
| SVC-P3-7 | `Services/Logger.cs:150-153,223-236` | Rotation seulement au démarrage et par âge, aucune borne de taille par fichier, niveau non réglable. | `TryRotate()` au changement de jour ; plafond 20 Mo. |
| SVC-P3-8 | `Core/TranscriptionSession.cs:221`, `SettingsService.cs:84-99` | `_settings.Save()` depuis `TryStart` atteignable sur un fil de pool (courtier MCP) pendant que le fil UI mute les `List<>` → « Collection was modified » avalé = **écriture perdue**. `CollectVocabularyTerms` (`AiRewriteService.cs:630`) énumère `Vocabulary.Rules` hors `try` (fail-open). | `Save()` toujours via le Dispatcher ; copier les listes avant énumération. |
| SVC-P3-9 | `Services/OpenAiCompatProvider.cs:279,296,670-674` | Image ≤ 3 Mo → base64 → `ToArray` → `GetString` → `StringContent` ré-encode : ~5 copies, ~25 Mo de pic par question. Borné et libéré. | `ByteArrayContent(flux.ToArray())` avec `Content-Type`. |
| SVC-P3-10 | `Services/AnthropicApiProvider.cs:288,437,630` | `ParseSchema` redésérialise le schéma constant à chaque appel. | `static readonly`. |
| SVC-P3-11 | `Services/HistoryService.cs:52,115-123`, `SettingsService.cs:139` | Plafond fichier 1..10 000 : à 10 000 entrées, chaque dictée réécrit ~20 Mo sur le fil de finalisation. | Aligner sur l'UI (1 000) ou écrire en différé. |
| SVC-P3-12 | `Services/ModelDownloader.cs:41,55-72` | `Timeout = 30 min` global, pas de délai par lecture, pas de reprise partielle. | CTS par `ReadAsync` (60 s) + reprise `Range`. |

### Transversal

| Réf. | Où | Constat | Correctif |
|---|---|---|---|
| X-P3-1 | `App.xaml.cs:545-566` | Aucun rapport de crash (ni minidump, ni boîte avec le chemin du journal). | `MessageBox` minimale sur `IsTerminating`. |
| X-P3-2 | `SettingsService.cs:95-97`, `HistoryService.cs:124-127`, `FavoritesService.cs:314` | Disque plein / dossier en lecture seule → `_log.Error` seulement, l'utilisateur n'est jamais prévenu. | Notification tray dédupliquée. |
| X-P3-3 | `VoxLocal.csproj` (absent), `build-velopack.ps1:65-66` | Pas de `DebugType` → PDB embarqué dans le paquet (TODO n° 2) ; pas de `PublishReadyToRun` → JIT complet à chaque démarrage à froid, jamais mesuré. | `-p:DebugType=none` ; `PublishReadyToRun` sur la chaîne Velopack, puis mesurer. |
| X-P3-4 | `Tests/LoggerTests.cs:137,141`, `DisposeSafetyTests.cs:49-144`, `McpPipeLineTests.cs:90` | Tests fondés sur `Thread.Sleep` / courses `WhenAny` → **flaky** sur un runner CI chargé. `DateTime.Now` non figé (`LoggerTests.cs:104,113,129`). | Signaux (`ManualResetEventSlim`) ou horloges injectées. |
| X-P3-5 | `app.manifest:4` | `assemblyIdentity version="1.0.0.0"` figé (produit en 1.2.0). Cosmétique. | Aligner. |
| INFO | NuGet (vérifié nuget.org le 02/09) | Anthropic 12.39.0 → **12.45.0** ; NAudio 2.2.1 → **3.0.1** (majeure, pas de CVE) ; H.NotifyIcon.Wpf 2.1.3 → 2.4.1 ; sherpa-onnx 1.13.4 → 1.13.5 (réévaluer les hotwords, issue 3267) ; SharpZipLib, Velopack à jour. `dotnet list package --vulnerable` non exécutable ici. | Monter sherpa-onnx et Anthropic ; NAudio 3 = migration à tester. |
| INFO | `CLAUDE.md:27`, `harness/BUGS.md`, `README.md:11` | Doc périmée : 269 / 630 / 525 tests selon la source ; « aucune requête réseau » contredit MAJ + 4 options IA. | Corriger. |

## 7. Ce qui a été soupçonné puis écarté (ne pas re-chercher)

- `CompositionTarget.Rendering` : absent du dépôt. `HwndSource.AddHook` : seulement `HotkeyManager`, apparié.
- `HttpClient` par appel : non, singleton sous verrou ; `HttpResponseMessage`/`HttpRequestMessage` en `using` ; `CancellationToken` propagé jusqu'à `SendAsync`/`ReadAsStringAsync`/`Messages.Create` ; rejeu 400 sans image borné structurellement.
- Clé API dans un journal, un message ou une exception : non (`SafeDetail`, `Classify` par type, `MaskModelForLog` sur les 4 sites, `Verifie` muet, DPAPI `CurrentUser` + entropie, id de prestataire borné avant de devenir un nom de fichier).
- Injection d'arguments via `cmd.exe` : non (prompt par stdin, outils validés par `McpToolPattern`, modèle/effort en liste close, session id `Guid`). Reste C-SVC-6, robustesse, pas sécurité.
- `Process` fuité / arbre orphelin : non (`using`, `Kill(entireProcessTree)`, registre vidé au démontage).
- ACL du tube : correcte (SID courant seul, 4 instances, `finally` par boucle). `McpStdioBridge` : `Inflight` nettoyé, stdout sérialisé, EOF ⇒ annulation.
- `Logger` : file bornée 10 000 avec perte plutôt que blocage, `TryAdd` non bloquant sur le thread audio, thread arrêté au `Dispose`, repli `-pid` conforme §10.3.
- `JsonSerializerOptions` : `static readonly` partout ; `JsonDocument` en `using`. `lock` + `await` : aucun. `SemaphoreSlim` : libéré en `finally`.
- Abonné synchrone à `StateChanged` : les 5 abonnés marshalent. `.Result`/`.Wait()` sur le fil UI : aucun.
- Threads STA de `TextInjector`/`SelectionCapture` : `IsBackground` et joints ; presse-papiers via WPF, aucun P/Invoke manuel.
- `CancellationTokenSource` : `_sessionCts`, `reg`, `delayCts`, `cts` de retouche tous disposés. `async void` : 3 au total, 2 sous `try/catch`, le 3e est C-SVC-3.
- Allocation par rappel WASAPI : aucune. `AppState.Allowed.Contains` : sans boxing. `RegisterSuspendResumeNotification` : désenregistré avant destruction du HWND. `Win32.INPUT` x64 = 40 octets, conforme.
- GDI de `BackdropSampler.Grab` : tout dans le `finally`. `TrayIconFactory` : 7 HICON à vie, volontaire. `GlassEnvironment.Changed` : symétrique partout. Fenêtres recréées retirées des listes. `BitmapSource` : tous gelés. `RenderTargetBitmap` : une seule, par glisser. Caches statiques bornés (`Squircle` 192, `ConicWheel` ≤ palettes). `DragLift.Cache` retiré au `Completed`.
- Au repos, badge caché et aucune bulle : **zéro** minuterie UI active (vérifié). Une bulle ouverte : pulse 24 Hz (pas 30 comme l'écrit le plan 25) + aura 20 Hz sur la plus récente (choix de spec §7.11.3).
- `TarFile.ExtractToDirectory` .NET 8 : refuse les entrées sortant du dossier (pas de zip slip). `SoundService` : disposé. Fonctions pures (`SelfTestGuard`, `AiPower`, `SettingsBounds`, vocabulaire) : sans état.
- Catch vides : 9 strictement vides + 13 commentés, tous sur des chemins de `Dispose`/nettoyage ; `catch (Exception) { }` : 0 ; `#pragma warning disable` : 0 ; `TODO/FIXME/HACK` : 0.

## 8. Ordre d'exécution proposé

| Lot | Contenu | Préalable | Risque |
|---|---|---|---|
| **F** | C-CORE-1 (courtier), C-CORE-3 (génération de session), CORE-P3-2 (`IsActive` avant `Idle`), C-UI-1 (bulle), C-CORE-4 (4 `MMDevice`) | aucun | faible — mécanique, testable en fonctions pures pour les ordres |
| **G** | C-SVC-1 (client HTTP différé), C-SVC-2 (plafond réponse), C-SVC-3 (URL validée + `try`), C-SVC-4/5 (lecteurs avant stdin, `WhenAny`), C-SVC-7 (recul du tube) | aucun | faible |
| **H** | C-CORE-2 (`Inject` hors fil UI, puis hooks sur thread dédié), C-APP-1/2 (ordre des handlers, `Cancel` au lieu d'`Error`) | amendement spec §6.7/§8 pour le thread des hooks | moyen |
| **I** | C-SVC-6 (citation `cmd`) | **reproduire sur Windows** avec un profil contenant un espace | faible |
| **J** | Distribution : MAJ (PLAN-23 D-A), CI `windows-latest`, signature, retrait Inno, SHA-256 du modèle, logo | décisions produit | — |
| **B/C/D** | inchangés depuis le plan 25 : mesures, cadence LOH, instance partielle | mesures + spec | moyen |

Les lots F et G sont exécutables tout de suite, indépendants, et portent tout ce qui touche à
la confidentialité ou à une rétention. **Jamais de divergence silencieuse** (règle n° 1) :
chaque correctif cite son § et s'inscrit en Annexe D.
