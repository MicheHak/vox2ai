# PLAN 25 — Audit mémoire et performance : constats et plan d'action

> **Statut au 27/08/2026 : AUDIT STATIQUE FAIT + CONTRE-AUDIT CROISÉ (Codex) INTÉGRÉ, RIEN DE CODÉ.**
> Lecture intégrale des chemins chauds, mesures prises sur l'instance vivante du soir, puis
> contre-vérification adversariale par un second agent — chaque point du contre-audit a été
> **revérifié sur pièce** avant d'entrer ici (§6). Ce document est autoportant. Déclencheur :
> signalement utilisateur — « 5 instances de VoxLocal, dont une à 881 Mo ; ça ressemble à une
> fuite mémoire doublée de lancements en doublon ».

> **Décisions du 27/08/2026** (tranchées avant l'armement de la campagne harness —
> l'agent en boucle ne décide rien) : les constantes du §3.4 sont GELÉES à
> **64 Ko** par ligne du pipe MCP, **10 s** d'inactivité de lecture par
> connexion, **16 Mo** cumulés pour stdout+stderr du CLI (dépassement ⇒ arbre
> tué + échec explicite de l'action) ; la troncature au chargement (§3.7)
> conserve les `max` PREMIÈRES entrées de l'ordre du fichier. Campagne :
> lots A et E seulement (branche `campagne-memoire-perf`) ; B/C/D hors
> périmètre (§5).

> **Suite (11/09/2026) — ce que l'audit Astra a fermé par-dessus, sans rien réécrire ici.**
> Le §3.4 point 1 avait borné la **lecture** du pipe MCP (64 Ko par ligne, 10 s d'inactivité —
> `McpPipeServer.MaxLineBytes`, Annexe D 160). L'audit Astra a montré que le **sens retour** ne
> l'était pas : l'écriture se terminait par un `WaitForPipeDrain()` natif et synchrone, et quatre
> clients qui envoient une requête valide puis cessent de lire immobilisaient les quatre boucles
> d'acceptation. C'est **AST-08** : drainage **retiré** (pas enveloppé), écriture et fin de
> connexion bornées par un jeton lié à l'arrêt, **protocole inchangé** — spec §2.5, Annexe D 181,
> journal `harness/PROGRESS.md` entrée `[E1]`. La borne de sortie du CLI du §3.4 point 2 (16 Mo
> cumulés) reste celle décidée ci-dessus.
> **Ce qu'Astra n'a pas touché** : le protocole de mesure du §4 et les lots C/D qui en dépendent
> restent à dérouler tels qu'écrits ici, par un humain, sur l'instance vivante.

---

## 1. Le signalement — verdict : ni fuite, ni doublon (mesuré, non réfuté par le contre-audit)

**Mesuré le 27/08/2026 à ~21h45**, `Get-CimInstance Win32_Process` (la méthode du §2.5) :

| PID | Ligne de commande | Privé | Working set | Parent |
|---|---|---|---|---|
| 15004 | *(aucun argument)* — **l'instance tray** | **1 445 Mo** | 78-90 Mo | explorer.exe |
| 5296, 804, 7736, 24320, 25516 | `--mcp-stdio` — ponts MCP | 8-9 Mo | 6-31 Mo | claude.exe (×5, tous **vivants**) |

- **Les « 5 instances »** sont 5 ponts MCP : un par session Claude Code ouverte dans VS Code.
  C'est le fonctionnement nominal du §2.5 (Annexe D 134). Chaque pont sort proprement sur EOF
  de stdin ([`McpStdioBridge.cs:85`](../Services/McpStdioBridge.cs#L85)) : parent mort ⇒ pont mort.
  Vérifié : les 5 parents étaient vivants. **Aucun orphelin.**
- **Les « 881 Mo »** (et les 1 445 Mo privés relevés) sont le **coût nominal documenté** de
  l'instance tray : deux `OfflineRecognizer` sherpa-onnx résidents (§5.5.3, §5.8) — final
  8 threads + partiel 2 threads, ~600-700 Mo chacun de poids int8. Le CLAUDE.md annonce ~1,3 Go.
  Le working set retombe à ~80 Mo au repos (Windows pagine le modèle inactif) : c'est l'inverse
  d'une fuite.

**Compteurs système de la même instance après 1h45 d'exécution et 4 dictées** (référence à
comparer lors de toute enquête future) :

| Compteur | Valeur | Lecture |
|---|---|---|
| Objets GDI | **57** | une fuite GDI en afficherait des centaines (plafond 10 000 = crash) |
| Objets USER | **37** | idem |
| Handles | **1 040** | normal pour WPF + ONNX + pipes |
| Threads | **55** | pools ONNX (8+2 + intra-op ×2 instances), WPF, audio, 4 boucles pipe, logger |

**Verdict global maintenu après contre-audit** : aucune fuite *progressive à l'usage courant*
n'a été trouvée par aucun des deux audits. Le contre-audit a en revanche confirmé des défauts
**bornés ou conditionnels** (rétention sur échec, volume non plafonné, une course au
démontage) — intégrés aux §3 et §6.

## 2. Ce qui est SAIN (vérifié ligne à ligne — ne pas re-diagnostiquer)

Les mécanismes classiques de fuite WPF/C# sont correctement traités. Deux lignes de la
première version de ce tableau ont été **corrigées** après contre-audit (marquées ⚠) :

| Mécanisme à risque | Où | Pourquoi c'est propre |
|---|---|---|
| `CompositionTarget.Rendering` | nulle part | jamais utilisé — la fuite WPF n° 1 est structurellement absente |
| Événement statique `GlassEnvironment.Changed` | `AuraLayer`, `GlassSurface`, `SettingsWindow`, `GlassTheme` | désabonnement systématique sur `Unloaded` / `OnClosed` ([`AuraLayer.cs:130`](../UI/Glass/AuraLayer.cs#L130), [`GlassSurface.cs:928`](../UI/Glass/GlassSurface.cs#L928), [`SettingsWindow.xaml.cs:1017`](../UI/SettingsWindow.xaml.cs#L1017)) |
| Fenêtres recréées (bulles, favoris, paramètres) | `NoteBubbleManager`, `App` | retirées des listes sur `Closed`, `OnClosed` détache timers et événements de service ([`BadgeWindow.xaml.cs:872`](../UI/BadgeWindow.xaml.cs#L872), [`FavoritesWindow.xaml.cs:261`](../UI/FavoritesWindow.xaml.cs#L261)) |
| `DispatcherTimer` (18 dans le produit) | partout | chacun soit arrêté dans `OnClosed`, soit auto-arrêté ≤ 1,1 s (one-shot, garde `_closing`) |
| Animations `RepeatBehavior.Forever` du badge | pulse, égaliseur, caret | retirées par `BeginAnimation(prop, null)` à la sortie d'état ; badge masqué = `Visibility.Hidden` après fondu ([`BadgeWindow.xaml.cs:621`](../UI/BadgeWindow.xaml.cs#L621)) → plus aucun rendu |
| ⚠ Horloges d'aura (20 Hz) et de pulse (30 Hz) | `AuraLayer`, `GlassSurface` | s'auto-arrêtent quand l'énergie retombe ([`AuraLayer.cs:575`](../UI/Glass/AuraLayer.cs#L575)) — **MAIS** la bulle **la plus récente** est maintenue « vivante » à 0,44 d'énergie, au-dessus du seuil de gel 0,30 : ses **deux horloges tournent en continu tant qu'elle est à l'écran** ([`NoteBubbleWindow.xaml.cs:301-306`](../UI/NoteBubbleWindow.xaml.cs#L301-L306)). Choix de spec (§7.11.3, « une seule aura entretenue »), pas un oubli — mais c'est un coût CPU permanent quand une bulle reste ouverte. Voir §3.5. « Rien ne tourne au repos » n'est vrai que badge caché ET aucune bulle ouverte. |
| Handles GDI de l'échantillonneur de fond | `BackdropSampler.Grab` | tous libérés dans le `finally` ([`BackdropSampler.cs:219`](../UI/Glass/BackdropSampler.cs#L219)) ; confirmé par les 57 objets GDI mesurés |
| ⚠ Objets natifs sherpa-onnx | `SpeechEngine`, `TranscriptionSession` | streams en `using`, VAD disposé par session ET à `Dispose`, recognizers libérés sous verrou (§C1, Annexe D 144) — **MAIS** une course résiduelle subsiste au démontage forcé (§3.2 ci-dessous) et l'échec *partiel* de `Load` retient le recognizer final (§3.6) |
| Buffers audio | `AudioCapture`, session | `_readBuffer` et `_sessionAudio` (3,6 Mo) **réutilisés**, anneau à copie, audio effacé en fin de session (§10.2) |
| Hooks globaux | `WheelHook`, `CtrlTapHook`, `EscapeHook` | référence forte au délégué, test le moins cher en premier, aucune allocation par événement |
| Processus enfants des actions | `ClaudeCodeAgent` | `using`, `Kill(entireProcessTree)` sur timeout, `KillLiveProcesses()` au démontage (C5) — la **durée** est bornée ; le **volume** de sortie ne l'est pas (§3.4) |
| Icônes de la zone de notification | `TrayIconFactory` | 7 `HICON` mis en cache à vie, **volontairement** ([`TrayIconFactory.cs:14`](../UI/TrayIconFactory.cs#L14)) — pas une fuite |
| `HttpClient` / client Anthropic | `ModelDownloader`, `AiRewriteService` | l'un en `using` ponctuel, l'autre singleton recréé seulement au changement de clé |
| Historique, favoris, journal | `HistoryService`, `FavoritesService`, `Logger` | bornés à l'ÉCRITURE (MaxEntries ; file de 10 000 lignes, rotation 7 jours) — pas au CHARGEMENT (§3.7, mineur) |
| Démontage | `App.TeardownOnce` | tout est disposé, une seule fois, par les trois portes de sortie (C3) |

## 3. Les constats qui méritent une action

Classés par rapport gain/risque. Les items 3.2 à 3.7 viennent du contre-audit croisé,
**revérifiés sur pièce** (§6). Aucun n'est une fuite progressive à l'usage courant ; ce sont
des coûts évitables, des rétentions conditionnelles ou des durcissements.

### 3.1 — P1 · Les `MMDevice` (COM NAudio) ne sont jamais disposés — VALIDÉ contre NAudio 2.2.1

[`AudioDeviceManager`](../Core/AudioDeviceManager.cs) : `EnumerateCaptureDevices()` (l.56, l.65),
`GetDeviceById()` (l.91 — le wrapper non-actif est abandonné), `Resolve()` (l.124 — chaque
périphérique énuméré non retenu), et le périphérique remis à `AudioCapture.Start()` (jamais
disposé après `Stop()`).

**Contrat NAudio 2.2.1 vérifié par réflexion sur les DLL du build** (le contre-audit demandait
cette validation) : `MMDevice` **implémente** `IDisposable` ; `MMDeviceCollection` ne
l'implémente **pas** (disposer chaque élément individuellement) ; `WasapiCapture.Dispose()`
ne libère pas le `MMDevice` reçu au constructeur.

**Action** : disposer tout wrapper non retourné/retenu ; dans `AudioCapture.Stop()`, disposer
le périphérique **après** `capture.Dispose()` (jamais avant : l'audio client en dépend).
Petit, local, testable.

### 3.2 — P1 · Course au démontage : le recognizer est capturé HORS du verrou (contre-audit, confirmé)

[`SpeechEngine.DecodeFinal`](../Core/SpeechEngine.cs#L296) (et `DecodePartial`) lisent
`_finalRecognizer` **avant** d'entrer dans `lock (_finalGate)`. Or l'invariant §C1 (« aucun
décodage en vol quand `Dispose` prend les verrous ») repose sur
[`TranscriptionSession.Dispose`](../Core/TranscriptionSession.cs#L848) qui n'attend
`FinalizeSession` que **2 s** — alors que `FinalizeSession` peut légitimement durer plus
(attente de la chaîne de décodage : 30 s ; appel réseau de correction). Passé 2 s (« libération
forcée », le journal le dit), `App.TeardownOnce` dispose le moteur : si un décodage a capturé
la référence mais n'a pas encore pris le verrou, il appelle `CreateStream()` sur un objet natif
libéré → **AccessViolationException non rattrapable**, sans une ligne de journal.

Fenêtre étroite (quitter pendant Processing + malchance d'ordonnancement), mais c'est
précisément le crash indiagnosticable que §C1 voulait éliminer.

**Action** : déplacer la lecture du champ **sous** le verrou (`lock { var r = _finalRecognizer;
if (r is null) … }`) dans `DecodeFinal` et `DecodePartial`. `Dispose` met le champ à null sous
le même verrou : la course disparaît structurellement. Quatre lignes, aucun coût.

### 3.3 — P1 · `AudioCapture.Start` qui échoue laisse un `WasapiCapture` abonné, non disposé (contre-audit, confirmé)

[`AudioCapture.Start`](../Core/AudioCapture.cs#L70) : si `StartRecording()` (ou une étape
antérieure) jette, la variable locale `capture` — événements déjà attachés — n'est jamais
disposée, et `_buffered`/`_pipeline` (~2 Mo de tampon 5 s) restent en place. Le `catch` de
`TryStart` détache SES abonnés, pas ceux-là. Ponctuel (micro occupé/retiré), pas progressif.

**Action** : `try/catch` dans `Start` — sur échec, détacher les deux handlers, disposer
`capture`, remettre `_buffered`/`_pipeline` à null, relancer l'exception.

### 3.4 — P2 · Entrées/sorties non plafonnées en VOLUME : pipe MCP et sortie du CLI (contre-audit, confirmé)

Deux canaux dont la **durée** est bornée mais pas le **volume** :

1. [`McpPipeServer.ReadLineRawAsync`](../Services/McpPipeServer.cs#L173) : lecture octet par
   octet dans une `List<byte>` sans plafond ni délai de lecture propre (le jeton passé ne
   tombe qu'à l'arrêt du serveur). Un processus local **du même utilisateur** (l'ACL du pipe
   limite à ça — c'est la vraie borne de sévérité) peut ouvrir les 4 instances, ne jamais
   envoyer `\n`, faire croître 4 tampons indéfiniment et priver les vrais ponts MCP de toute
   acceptation. Une requête nominale fait ~100 octets.
   **Action** : plafond de ligne (64 Ko largement suffisant) + délai d'inactivité de lecture
   (p. ex. 10 s) → déconnexion. Au passage, lire par blocs plutôt qu'octet par octet.
2. [`ClaudeCodeAgent.RunProcessAsync`](../Services/ClaudeCodeAgent.cs#L774) : stdout et stderr
   accumulés intégralement (`ReadToEndAsync`) pendant jusqu'à 600 s, puis
   [`ReadStream`](../Services/ClaudeCodeAgent.cs#L594) re-`Split('\n')` et reconstruit — pic
   transitoire à ~2-3× le volume. Un CLI ou connecteur MCP bavard peut faire grossir deux
   chaînes sans borne. Rétention transitoire (libérée après l'action), pas une fuite.
   **Action** : lecteur borné (p. ex. 16 Mo cumulés ; au-delà : kill de l'arbre + résultat
   d'erreur explicite « sortie de l'agent trop volumineuse »).

### 3.5 — P2 · Le poste mémoire n° 1 est un choix produit : l'instance partielle (~600-700 Mo)

Le levier « moins gourmande » n'est pas une fuite à colmater, c'est le **reconnaisseur
partiel** (aperçu en direct, §5.5) : ~la moitié des 1,4 Go, chargé au démarrage (3,8 s sur
cette machine) même si aucune dictée ne vient. Le réglage existe déjà : **mode mémoire réduite**
(§5.5.3, `LowMemoryMode`) — une seule instance, aperçu sacrifié. Arithmétique confirmée par un
second audit indépendant le 27/08 : encoder int8 622 Mo × 2 + decoder/joiner ≈ 1 278 Mo +
surcharge .NET ≈ les 1 445 Mo mesurés. Même audit : RAM machine à **99 %** ce soir-là — le
modèle inactif part au fichier d'échange (WS 75 Mo pour 1 445 Mo privés), et son
**rechargement depuis le disque ajoute de la latence à la reprise de dictée**. C'est un
argument mesuré de plus pour les options 2 et 3 ci-dessous.

**Action (décisions de spec, pas de code sans elles)** — trois options à arbitrer :
1. *Ne rien faire* : 1,4 Go est le prix annoncé de l'aperçu, le réglage existe pour qui n'en veut pas ;
2. *Chargement paresseux* : créer l'instance partielle à la **première** session au lieu du
   démarrage (gagne 3,8 s de CPU au boot et ~700 Mo tant qu'on ne dicte pas ; première
   dictée sans aperçu ou avec aperçu retardé — à trancher) ;
3. *Déchargement sur inactivité* : libérer l'instance partielle après N minutes sans dictée,
   recharger à la demande. Le plus économe, le plus complexe (§5.8 dit « résidentes » — il
   faudrait l'amender, et sérialiser recréation vs. décodage en cours, cf. §C1 et §3.2).

**S'y rattache (même décision de spec)** : les deux horloges de rendu de la bulle la plus
récente (§2, ligne ⚠) — envisager de geler AUSSI la bulle vivante après N minutes sans
interaction (amendement §7.11.3), pour qu'une bulle oubliée à l'écran ne coûte pas 20+30 Hz
de `BlurEffect` en continu.

### 3.6 — P2 · `CompactLohOnce()` et rétention sur échec partiel de `Load`

1. [`TranscriptionSession.cs:385`](../Core/TranscriptionSession.cs#L385) : le correctif P3 du
   §5.5.1 est justifié (fragmentation LOH réelle), mais déclenche un `GC.Collect()` gen2
   bloquant sur un tas de ~1,4 Go **après chaque dictée** — potentiellement plusieurs dizaines
   à centaines de ms. Hors chemin chaud, mais poste GC n° 1.
   **Action (mesurer AVANT, spec ensuite)** : instrumenter la durée sur 20 dictées ; candidats :
   compacter toutes les N sessions, ou seulement si `GC.GetGCMemoryInfo().FragmentedBytes`
   dépasse un seuil.
2. [`SpeechEngine.Load`](../Core/SpeechEngine.cs#L198) (contre-audit, confirmé avec nuance) :
   si le chargement du **partiel** échoue après un **final** réussi, le `catch` renvoie false,
   `IsLoaded` reste faux… et `_finalRecognizer` (~600-700 Mo) reste alloué, retenu en état
   Error sans aucune utilité. **Nuance vérifiée** : le seul chemin de re-`Load`
   ([`SettingsWindow.xaml.cs:895`](../UI/SettingsWindow.xaml.cs#L895)) dispose le moteur
   d'abord — la « fuite par double Load » n'est PAS atteignable aujourd'hui ; c'est la
   rétention en état d'échec qui l'est.
   **Action** : dans le `catch` de `Load`, disposer (sous verrous) les instances déjà créées ;
   par sûreté structurelle, disposer aussi tout résidu à l'ENTRÉE de `Load`.

### 3.7 — P3 · Durcissements mineurs, sans urgence

| Constat | Où | Détail |
|---|---|---|
| Plafonds non appliqués au CHARGEMENT (contre-audit, confirmé) | [`HistoryService.Load`](../Services/HistoryService.cs#L68), [`FavoritesService.Load`](../Services/FavoritesService.cs#L251) | un fichier issu d'un ancien réglage élevé (ou édité à la main) est conservé intégralement en mémoire et réécrit tel quel ; la borne ne s'applique qu'au prochain `Add`/`Pin`. Tronquer après désérialisation : 2 lignes chacun. |
| Timers de bulle non arrêtés dans `OnClosed` | [`NoteBubbleWindow.xaml.cs:863`](../UI/NoteBubbleWindow.xaml.cs#L863) | `_stageClock`, `_restTimer`, `_actionsTimer` et les « settle » s'auto-arrêtent en ≤ 1,1 s (garde `_closing` / one-shot) — la fenêtre fermée survit au pire ~1 s. Les arrêter explicitement coûte 4 lignes et ferme le sujet. |
| Décodage partiel en O(n²) | [`TranscriptionSession.PartialLoop`](../Core/TranscriptionSession.cs#L301) | chaque tick redécode le segment ouvert ENTIER. Borné par conception (400 ms → 1 s → coupé à 25 s de parole, §5.5.1) : coût CPU pendant la dictée seulement. Mesurer avant d'envisager quoi que ce soit. |
| `history.json` réécrit en entier à chaque dictée | [`HistoryService.cs:95`](../Services/HistoryService.cs#L95) | borné par `MaxEntries`, sur le thread de finalisation — acceptable. |
| `FinalThreads = 8` | réglage, journal du 27/08 | choix vitesse assumé pendant la finalisation. RAS, consigné pour mémoire. |

## 4. Protocole de mesure — à dérouler AVANT les lots C et D

L'audit statique ne remplace pas une mesure dans le temps. Pour prouver (ou réfuter) toute
dérive lente :

**4.1 Surveillance longue (2-3 h d'usage réel, une ligne par minute)** :

```powershell
Add-Type -Namespace VoxAudit -Name NativeMethods -MemberDefinition '[DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);'
while ($true) {
  $p = Get-Process VoxLocal -ErrorAction SilentlyContinue | Where-Object { (Get-CimInstance Win32_Process -Filter "ProcessId=$($_.Id)").CommandLine -notmatch 'mcp-stdio' }
  if ($p) { "{0:HH:mm:ss} Priv={1:N0}Mo WS={2:N0}Mo Handles={3} Threads={4} GDI={5} USER={6}" -f (Get-Date), ($p.PrivateMemorySize64/1MB), ($p.WorkingSet64/1MB), $p.HandleCount, $p.Threads.Count, [VoxAudit.NativeMethods]::GetGuiResources($p.Handle,0), [VoxAudit.NativeMethods]::GetGuiResources($p.Handle,1) | Tee-Object -Append "$env:TEMP\voxlocal-mem.log" }
  Start-Sleep 60
}
```

**Critères de verdict** : `Priv` doit revenir à ±50 Mo de sa base après chaque dictée ;
`GDI`/`USER` doivent rester < 200 ; `Handles` < 2 000 ; `Threads` stable à ±5. Une pente
corrélée au NOMBRE de dictées (croiser avec « Session de dictée démarrée » du journal) = vraie
piste de fuite ; une pente sans activité = piste côté timers/hotplug.

**4.2 Zoom GC (lot C)** : `dotnet-counters monitor -p <pid> System.Runtime` pendant 10
dictées — suivre `gen-2-gc-count`, `loh-size`, `time-in-gc`, `gc-pause-time`.

**4.3 Zoom CPU au repos** : Process Explorer, cycles CPU de l'instance tray sur 5 min sans
dictée, badge caché, **en deux passes : sans bulle ouverte** (attendu ~0 %) **puis avec une
bulle laissée à l'écran** (mesure le coût réel des deux horloges de la bulle vivante, §3.5 —
c'est la donnée qui manque pour arbitrer le gel).

## 5. Ordre d'exécution proposé

| Lot | Contenu | Préalable | Risque |
|---|---|---|---|
| **A** | 3.1 (dispose des `MMDevice`) + 3.2 (lecture du recognizer sous verrou) + 3.3 (échec de `Start` nettoyé) + timers de bulle (3.7) | aucun | faible — mécanique, testable |
| **B** | protocole §4.1 + §4.3 (mesures, aucune ligne de code produit) | aucun | nul |
| **E** | 3.4 (bornes de volume : ligne du pipe MCP, sortie du CLI) + 3.7 (plafonds au chargement) + 3.6.2 (dispose sur échec partiel de `Load`) | aucun | faible |
| **C** | 3.6.1 (cadence de la compaction LOH) | mesures B + amendement spec §5.5.1 | moyen |
| **D** | 3.5 (politique mémoire de l'instance partielle + gel de la bulle vivante) | décision utilisateur + amendement spec §5.5.3/§5.8/§7.11.3 | moyen |

Les lots A, B et E sont exécutables tout de suite et indépendants. C et D attendent leurs
mesures et leurs décisions de spec — **jamais de divergence silencieuse** (règle n° 1).

## 6. Contre-audit croisé (Codex, 27/08/2026) — verdicts après revérification sur pièce

Chaque affirmation du contre-audit a été revérifiée dans le code avant intégration — aucune
n'est entrée ici sur parole. Bilan :

| Affirmation du contre-audit | Verdict après revérification | Intégré en |
|---|---|---|
| Lecture du pipe MCP non bornée (taille/délai), ×4 instances | **CONFIRMÉ** ([`McpPipeServer.cs:173-187`](../Services/McpPipeServer.cs#L173-L187)) ; sévérité tempérée par l'ACL même-utilisateur du pipe | §3.4 (lot E) |
| stdout/stderr de Claude Code accumulés sans plafond | **CONFIRMÉ** ([`ClaudeCodeAgent.cs:774-775`](../Services/ClaudeCodeAgent.cs#L774-L775)) ; rétention transitoire, durée déjà bornée (600 s) | §3.4 (lot E) |
| Plafonds historique/favoris non appliqués au chargement | **CONFIRMÉ** (mineur) | §3.7 (lot E) |
| « Course de démontage native » | **CONFIRMÉ** — capture du recognizer hors verrou + attente §C1 bornée à 2 s ; fenêtre étroite, conséquence maximale (AV natif) | §3.2 (lot A) |
| « Échec non nettoyé d'`AudioCapture.Start` » | **CONFIRMÉ** (ponctuel, pas progressif) | §3.3 (lot A) |
| « Chargement partiellement échoué » retient le recognizer final | **CONFIRMÉ avec nuance** : rétention réelle en état Error ; la « fuite par double Load » n'est PAS atteignable (le seul re-`Load`, [`SettingsWindow.xaml.cs:895`](../UI/SettingsWindow.xaml.cs#L895), dispose d'abord) | §3.6.2 (lot E) |
| « Horloges permanentes de la dernière bulle » | **CONFIRMÉ** — comportement de spec (§7.11.3), pas un oubli, mais coût CPU continu tant qu'une bulle est ouverte ; la formule « rien ne tourne au repos » de la v1 de ce plan était trop large | §2 (⚠) + §3.5 + §4.3 (lot D) |
| « Le lot MMDevice doit être redéfini selon NAudio 2.2.1 » | **RÉFUTÉ** — vérifié par réflexion sur les DLL du build : `MMDevice` EST `IDisposable` en 2.2.1, `MMDeviceCollection` ne l'est pas (disposer par élément), `WasapiCapture.Dispose` ne libère pas le périphérique reçu. Le lot 3.1 est valide tel quel, avec l'ordre capture puis device | §3.1 (lot A) |
| « Le verdict “aucune fuite, rien ne tourne au repos” ne tient pas » | **PARTIELLEMENT** — le verdict central (1,4 Go = nominal, 5 instances = normal, pas de fuite progressive à l'usage) tient ; deux formulations du §2 étaient trop absolues et sont corrigées (⚠) | §1, §2 |
