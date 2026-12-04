# CLAUDE.md

Vox2AI — application Windows (C# 12 / .NET 8 / WPF) de dictée vocale, **transcription 100 % hors ligne** (Parakeet TDT 0.6B v3 int8 via sherpa-onnx). Publiée : 1.4.2.

Ce fichier s'applique à tout le dossier `windows/`. Les commandes et les chemins
ci-dessous sont relatifs à ce dossier ; depuis la racine du monorepo, commencer
par `Set-Location windows`.

**Règle n° 1 : `docs/SPEC.md` est normative.** Chaque décision y est arrêtée, référencée dans le code par des commentaires `§x.y`, corrections journalisées en Annexe D. Toute divergence : documenter dans la spec **d'abord**, puis corriger le code. Jamais silencieusement.

Où chercher le reste :

- **Détail d'une fonctionnalité** : SPEC `§x.y` + `docs/PLAN-*.md` / `docs/LOT*-JOURNAL.md`. ⚠ `PLAN-19` : décision D1 **caduque** (lire l'encadré de tête) ; `PLAN-LOT14` : **déjà livré**, ne pas re-suivre.
- **Reste à faire** : `docs/TODO.md`. Le flux Laravel Object Storage, la publication automatisée et la recette réelle **1.4.0 ⇒ 1.4.1** sont opérationnels : proposition, progression, application et redémarrage ont été vérifiés le 24/09/2026 (run `35967750687`). Restent le rollback et la signature Authenticode avant ouverture publique (§12.5, `docs/PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md`). Le nettoyage Inno destructeur reste un blocage distinct (AST-04, point 3 du TODO).
- **Campagne d'audit en cours** : `harness/CLAUDE.md` ; le moteur de la boucle
  autonome (générique, portable sur un autre projet) : `harness/README.md`.
  Dernière en date, **« audit Astra »** (branche `campagne-astra`, plan gelé
  `docs/PLAN-AUDIT-ASTRA-2026-09-08.md`) : les 14 constats AST-01 à AST-14 sont traités
  **côté code**, chacun fermé par un test qui échoue sans son correctif — contrats dans la
  spec (§2.5, §3.4, §5.6.1, §7.14.5, §7.14.9, §7.18.4.1/.2, §8.7, §9.7, §10.1, §12.5) et
  **Annexe D 180 à 184**, journal de bord dans `harness/PROGRESS.md`. Rien n'a été vérifié
  au micro réel par la boucle : la recette Windows du §6.2 du plan reste à dérouler.
- **Confidentialité** : seule la **transcription** est 100 % locale ; cinq options réseau : la vérification des MAJ (§12.5), active par défaut et désactivable, et quatre options IA désactivées par défaut (retouche IA §7.12/§7.13, correction auto §7.15, pièce jointe image §7.13.9, **réponse lue à voix haute** §7.20) — **jamais l'audio du micro**. Du texte déjà transcrit partout, à une exception près : la **question dictée** peut porter une **image du presse-papiers** (§7.13.9) si le réglage, le consentement image et la capacité `SupportsImages` sont réunis ; l'image ne touche ni le disque, ni l'historique, ni le journal (§13). La **voix** (§7.20) est la seule qui fasse REVENIR de l'audio : elle renvoie le texte de la réponse au prestataire qui vient de l'écrire — même clé, même compte, aucun nouveau destinataire —, et le WAV reçu vit en mémoire le temps de la lecture, jamais sur disque. Réservée au préréglage **OpenAI** (`SupportsSpeech`) : sur `anthropic`, le défaut du parc, elle n'existe pas.
- **Version** : `<Version>` du csproj fait foi ; bumper de pair avec `installer/VoxLocal.iss` et `scripts/build-velopack.ps1` (BOM UTF-8 !).

## Commandes

SDK .NET et Inno Setup en install **utilisateur, hors PATH** :

```powershell
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"

# Compiler (arrêter d'abord l'app : instance unique + verrous)
Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue
& $dotnet build VoxLocal.csproj -c Release --no-restore

& $dotnet test Tests\VoxLocal.Tests.csproj        # xUnit ; le compte de tests bouge, cette commande fait foi

.\scripts\build.ps1                               # exe single-file + installeur Inno léger (§3.2)
.\scripts\build-velopack.ps1 -Version X.Y.Z       # packaging auto-update (§12.5), publie EN DOSSIER

# Sans micro ni UI :
#   --transcribe fichier.wav sortie.txt            (les WAV de test : modèle, dossier test_wavs\)
#   --selftest-correction rapport.md               (lot 20, appels réseau réels)
#   --selftest-puissance rapport.md                (lot 22, appels réseau réels)
#   ^ les deux exigent le prestataire Anthropic : ailleurs, refus en une ligne et
#     code 2 SANS réseau (SelfTestGuard.IsSupported, §7.18.8)

# Journal du jour — états, métriques, RMS, gain AGC ; JAMAIS de texte transcrit
Get-Content "$env:LOCALAPPDATA\VoxLocal\logs\voxlocal-$(Get-Date -Format 'yyyy-MM-dd').log"

# « Plusieurs VoxLocal.exe » : TOUJOURS regarder la ligne de commande (§2.5) — un pont MCP
# porte --mcp-stdio (~31 Mo), l'instance tray n'a aucun argument (~1,3 Go). `Responding` ne
# discrimine rien.
Get-CimInstance Win32_Process -Filter "Name='VoxLocal.exe'" | Select ProcessId, CommandLine
```

Release : bumper la version (csproj + `.iss` + défaut de `build-velopack.ps1`), committer,
puis pousser un tag strict `vX.Y.Z` sur ce commit. `.github/workflows/windows-release.yml`
vérifie la concordance tag/projet, rejoue les tests, recharge l'historique Velopack depuis
Laravel Object Storage, signe lorsqu'un certificat est configuré, empaquette et publie les
chemins versionnés, le flux `/velopack/` et le pointeur `/latest/`. Le job utilise l'environnement GitHub
`windows-release` et ses quatre secrets de stockage : `DOWNLOADS_AWS_ACCESS_KEY_ID`,
`DOWNLOADS_AWS_SECRET_ACCESS_KEY`, `DOWNLOADS_AWS_ENDPOINT`, `DOWNLOADS_AWS_BUCKET`.
Un couple `WINDOWS_SIGNING_PFX_BASE64` / `WINDOWS_SIGNING_PFX_PASSWORD` peut signer si
un certificat exportable existe ; ne jamais les mettre dans le dépôt ni dans une URL.
La variable d'environnement GitHub `WINDOWS_ALLOW_UNSIGNED_RELEASES=true` ne tolère une
prépublication non signée que si la CI reçoit elle-même un 401 de `https://www.vox2ai.com/fr`.
La retirer et intégrer le certificat Certum matériel/cloud avant d'ouvrir le site au public.
Le déclenchement manuel du workflow ne publie rien : il vérifie seulement, en lecture seule,
que les quatre secrets de stockage donnent accès au bucket.
État vérifié le 23/09/2026 : les quatre secrets sont configurés, la clé Laravel Cloud active
est `github_actions_2`, la clé d'essai `github_actions` a été supprimée, et le contrôle manuel
GitHub Actions est vert (run `35922968197`). `DOWNLOADS_AWS_BUCKET` contient obligatoirement
la valeur interne affichée après `AWS_BUCKET=` dans **View credentials**, jamais le nom visible
`vox2ai_downloads`. Ne consigner aucune valeur de clé ou d'endpoint dans le dépôt.
**Ne jamais vider le préfixe `velopack/` du bucket ni `installer\velopack-releases\`** :
c'est l'historique des deltas. La recette réelle N ⇒ N+1 et rollback du §12.5 reste
obligatoire avant d'annoncer le flux comme rétabli.

Données : modèle `%LOCALAPPDATA%\VoxLocalData\models\` (hors git, **hors racine Velopack** — §3.2) ; réglages/historique/clé API chiffrée dans `%APPDATA%\VoxLocal\`.

Outillage : derrière un proxy ou un antivirus qui intercepte TLS, `curl.exe` peut exiger `--ssl-no-revoke` et git le backend **schannel** (à réappliquer sur un nouveau clone) ; `vpk` exige `DOTNET_ROOT` (fait par `build-velopack.ps1`) ; les opérations GitHub passent par un `gh` authentifié.

## Architecture

`App.xaml.cs` est la racine de composition (pas de DI) : il crée tout et câble les événements.

```
HotkeyManager (fenêtre message-only, WM_HOTKEY + debounce 250 ms par raccourci — §6.7)
  → App.ToggleDictation (mémorise GetForegroundWindow = cible d'injection)
    → TranscriptionSession.TryStart          ← ORCHESTRATEUR CENTRAL
        Identifiant de session IMMUABLE réservé en tête ; tampon, segments, arrêt et
          chaîne vivent dans un SessionContext capturé par les workers (§5.6.1)
        AudioCapture : WASAPI → mono → 16 kHz → AGC ×15 max → anneau 60 s
        VAD Silero : blocs de 512 échantillons EXACTEMENT, segments clos sur pause 400 ms
        Segments → décodage FIFO (instance « finale ») ; boucle partielle → aperçus du badge
        Fin (raccourci / silence 2 s / Échap / 55 s) → redécodage intégral si ≤ 20 s de parole
        VocabularyService (§9.6) puis, si activée, correction IA (§7.15, fail-open)
    → TextInjector.InjectAsync (thread STA : presse-papiers SÉRIALISÉ + Ctrl+V, cible
        revalidée DANS le worker ; jamais d'attente sur le fil UI, qui héberge les hooks — §8.7)
    → HistoryService (toujours AVANT l'injection : le texte n'est jamais perdu)
Dictée continue (§7.19, réglage) : Ctrl+é (raccourci DÉDIÉ, §7.19.2) arme/désarme une
  veille — même cycle, relancé par App après chaque phrase (ShouldRearmContinuous) ;
  cible refixée au début de phrase ; Ctrl+² et la retouche COUPENT la veille.
BadgeWindow et le tray ne font qu'écouter StateChanged + les événements de texte.
```

- **`StateMachine`** (Core/AppState.cs) sérialise les transitions sous verrou (tableau §4.3) ; tout le monde s'y abonne.
- **Threading** : les événements arrivent sur des threads audio/COM/travail — tout abonné UI marshale via `Dispatcher.BeginInvoke` ; décodages finaux sérialisés (jamais deux appels concurrents sur une instance sherpa-onnx).
- **Deux instances `OfflineRecognizer`** : finale (cœurs/2) et partielle (cœurs/4), résidentes.
- **Une session finit chez elle** (§5.6.1) : le courtier MCP n'annule que la session dont il détient l'identifiant, et son abonnement à `SessionEnded` est pris DANS l'opération du dispatcher (sinon il capture la fin d'une dictée humaine). Un worker natif qui dépasse l'attente de finalisation laisse la session **en finalisation** et fait **refuser** un nouveau travail au recognizer concerné — jamais de `Dispose` natif ni d'annulation par délai : un timeout n'interrompt pas une opération native.
- **Confidentialité non négociable** : audio jamais écrit sur disque ; journal sans texte transcrit (longueurs et durées seulement).
- **La fenêtre message-only de HotkeyManager** est le seul HWND « système » : Échap (PostMessage du hook) et `WM_POWERBROADCAST` (via `RegisterSuspendResumeNotification`, obligatoire).

## Pièges vérifiés — chacun a réellement cassé quelque chose

Build et système :

- csproj : `IncludeNativeLibrariesForSelfExtract` + `EnableCompressionInSingleFile` — sans eux, DLL ONNX absentes / exe de 176 Mo.
- **Velopack ≠ single-file** : `build-velopack.ps1` publie en dossier, `build.ps1` en single-file — deux chaînes, ne pas mélanger.
- **BOM UTF-8 obligatoire** sur `scripts/*.ps1` et `installer/*.iss` — les outils d'édition le retirent ; restaurer après édition (UTF-8 avec BOM + CRLF).
- H.NotifyIcon : affecter `Icon` (System.Drawing), pas `IconSource`.
- Modèle résolu **par l'ensemble actif d'abord** (`current.txt`, puis `previous.txt`, puis la racine héritée), les sous-dossiers `set-*`/`staging-*` sautés ; la validation reste **par motif, y compris le nom du dossier** (§3.4, §3.5). Installation **transactionnelle** : staging par tentative, validation DANS le staging, bascule par pointeur atomique, rollback si `SpeechEngine.Load` échoue. La table `ModelIntegrity.ReferenceHashes` est **VIDE** tant qu'un humain n'a pas relevé les empreintes officielles — le journal dit « intégrité non vérifiée », ne jamais inventer un hash. Micro par défaut = rôle **`Console`**, pas `Communications`.
- VAD : blocs de 512 exactement, dernier complété de zéros avant `Flush()` ; jamais `_capture.Stop()` depuis le thread audio (interblocage WASAPI).
- `File.Replace` échoue si la destination n'existe pas → `File.Move` à la première écriture.
- Hooks : référence forte au délégué, `CallNextHookEx` systématique, uniquement `PostMessage` dans le callback ; `WheelHook` voit **chaque** mouvement de souris → test le moins cher en premier (§7.16). `CtrlTapHook` (§7.17) ne **consomme jamais** — avaler Ctrl casserait Ctrl+C partout.
- Fenêtre activable qui se ferme sur `Deactivated` : `Close()` désactive → drapeau `_closing` obligatoire, sinon `InvalidOperationException` à chaque fermeture (§7.17.6).
- Le style implicite **`ListBox`** de `Theme.xaml` peint `Glass.Fill.Subtle` **en dur** (pas de `TemplateBinding Background`) : poser `Background="Transparent"` sur l'instance ne sert à rien. Sur une surface sombre, ça donne un aplat gris (§7.17.3).
- Un **rendu hors écran** (`RenderTargetBitmap`) sans `GlassTheme.Initialize()` ne prouve rien : tous les `DynamicResource` y sont vides, donc les fonds à jetons n'apparaissent pas.
- Fenêtre ouverte par un **hook global** : `Show()`+`Activate()` ne donnent PAS le premier plan (Windows l'accorde au processus ayant reçu la dernière entrée). Sans entrée synthétique préalable (ruse du §8.6), la fenêtre s'affiche **sans focus clavier** et Échap ne la ferme pas — invisible en test de fumée (§7.17.6, piège 6).
- Injection : cible réactivée si elle a perdu le premier plan ; injection **toujours** effectuée même si le presse-papiers contenait du non-texte.

Produit — la justification est au § cité, ne pas « simplifier » sans le lire :

- Badge et bulles : `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` + `Focusable=False` partout ; **jamais de champ de saisie dans une bulle** (le focus clavier y est impossible — d'où l'instruction IA dictée, §7.9.3).
- `FocusProbe` : `ValuePattern` tranche, `TextPattern` seulement sur `Document`/`Text` (§7.9) — lire le journal avant toute retouche.
- Glass : `Border.CornerRadius` proscrit → `SquircleBorder` ; couches fond → réfraction → givre ; verre **achromatique**, seule l'aura change (§7.10-§7.11) ; badge et bulles toujours **clairs** (§7.10.11) ; jamais animer un transform de `ControlTemplate` (Freezable figés).
- Paramètres : toute écriture **déclenchée depuis la fenêtre** passe par `SettingsWindow.Save()`, jamais `_settings.Save()` ; les écrivains légitimes hors fenêtre (cran de puissance, glisser du badge, périphérique résilient §5.1.3, parcours §17) sont énumérés au §9.7. Une écriture rend un **résultat de persistance** (`PersistResult`) jusqu'à l'écran : ce qui a échoué ne s'annonce jamais « enregistré », et `Clear` persiste AVANT de publier (une dictée, elle, se rend quand même — on ne la jette pas). Un `null` dans un JSON **valide** est réparé nœud par nœud par sa fabrique, jamais par une remise à zéro globale (§10.1).
- **Prestataire d'IA enfichable (§7.18)** : `AiRewriteService` n'est plus qu'une **façade** — elle route sur `ai.provider` (`anthropic` par défaut et comportement de référence, `openai-compat` sinon) vers un `IAiProvider`. Trois fichiers : `Services/AiProvider.cs` (contrat + `AiProviderCapabilities`), `AnthropicApiProvider.cs`, `OpenAiCompatProvider.cs` ; prompts, schémas et fonctions pures restent sur la façade, partagés. On demande une **capacité** (`SupportsPowerScale`…), jamais « est-ce Anthropic ? ».
- **Aucun identifiant de modèle tiers *non vérifié* en dur** (§7.18.6) : un défaut de préréglage n'entre dans le binaire que vérifié sur la doc du fournisseur, date consignée dans la spec (OpenAI GPT-5.6 : §7.16.2). Le préréglage **OpenAI** a sa propre échelle de cinq crans (`ai.compat.model` + `ai.compat.effort`), `max_completion_tokens` et `reasoning_effort` ; les autres préréglages : `max_tokens`, pas d'effort, pas de molette. **Une saisie à forme de clé (préfixe `sk-`/`gsk_`/`AIza`, ou ≥ 32 car. sans séparateur) n'est jamais un modèle** : refusée par l'onglet, vidée par `Sanitize`, masquée au journal (`MaskModelForLog`) — vécu (Annexe D 164). Ni `response_format` ni `temperature` sur ce transport, lecture tolérante du premier objet `{…}` (§7.18.4).
- Clé API : DPAPI, **jamais** `settings.json` ; **une clé par prestataire** — `anthropic` (et les appels sans identifiant) gardent `credentials.dat` et son entropie, les autres vont dans `credentials-{id}.dat` / `VoxLocal.{id}.ApiKey.v1`, sans aucune migration (§7.18.7) ; déchiffrement raté = « pas de clé », pas une exception (§7.12.2).
- IA : le texte utilisateur est une **donnée délimitée**, jamais une consigne — seule l'INSTRUCTION a autorité ; une rédaction ne remplace jamais la sélection (§7.13, Annexe D 108) ; un prompt **dédié** par usage (retouche / question / correction).
- `TranscriptionSession.IsInstruction` = l'inverse d'`addToHistory` — pas de « mode action » séparé (§7.11.3) ; la correction auto ne corrige jamais une instruction (§7.15).
- Correction auto : **fail-open silencieux**, seule une clé refusée remonte, une fois par exécution (§7.15).
- Badge pendant un appel réseau : `ShowActivity`/`FlashActivity`, jamais `Error` ni `Processing` (§7.13.5) ; un refus s'affiche sur le badge, pas en notification.
- Pipe MCP (§2.5) : la lecture est bornée (64 Ko par ligne, 10 s d'inactivité) **et** l'écriture comme la fin de connexion le sont aussi, par un jeton lié à l'arrêt ; `WaitForPipeDrain()` est **retiré**, pas enveloppé (l'emballer déplacerait la fuite sur des workers). Le **protocole ne change pas** : un serveur neuf doit servir un pont déjà lancé — `Services/McpStdioBridge.cs` reste gelé.
- Transport IA (§7.18.4.1, §7.18.4.2) : base URL **HTTPS**, `http` seulement si `uri.IsLoopback` (jamais un nom qui *ressemble* à localhost), userinfo refusée — vérifiée aux **trois** points (chargement, UI, transport juste avant l'envoi, le seul qui protège d'un réglage muté en mémoire) ; redirections **refusées** ; réponse plafonnée à **4 MiB**, posés dans `Client()` avant le premier envoi, dépassement = échec contrôlé.
- Actions (§7.14) : **l'écriture MCP est INDISPONIBLE** (§7.14.5, révision audit Astra) — VoxLocal ne parle pas MCP, donc l'allowlist ne garantit ni les arguments ni l'unicité de l'appel, et un avertissement postérieur ne défait pas un effet acquis chez un tiers. `ClassifyTool` (fonction pure, le plus restrictif gagne) refuse la **proposition** ET l'**exécution** avant tout départ du CLI, et filtre jusqu'à l'allowlist de l'appel 1. La **lecture reste entière** : sa barrière est le **refus nominal** `--disallowedTools` (l'allowlist pré-approuve, le reçu `init` est aveugle au MCP) ; tout refusé sauf `ToolSearch` ; `mcp__voxlocal__*` jamais (interblocage) ; `claude` via `cmd.exe`, prompt par **stdin** ; jamais `--strict-mcp-config`.
- « Du texte rendu » ≠ « l'opération a eu lieu » (§7.14.9) : un `tool_use` a **trois** issues sans défaut optimiste, rattachées par identifiant exact ; aucun rejeu automatique quand un effet a pu être acquis (`Evidence`, le reçu `init` de la reprise) ; un verdict de clôture porte toujours son compte rendu, sinon la bulle garde le texte de la proposition sous le bandeau « ACTION EXÉCUTÉE ».
- Puissance et molette : **Anthropic seulement** (`Capabilities.SupportsPowerScale`) — ailleurs la molette ne consomme rien et l'échelle est masquée dans les Paramètres (§7.18.1, §7.16.4). Sur Anthropic : le cran n'est **jamais persisté** (déduit de `ai.model` + `ai.effort`) ; cran 3 = comportement d'avant ; `SupportsEffort` avant tout appel — **Haiku 4.5 refuse `effort`** (Annexe D 113).
- **Marque du prestataire (§7.18.11)** : `ProviderBrand.Of` (fonction pure) décide du logo sur le **couple** `ai.provider` + `ai.compat.preset` — jamais sur le seul prestataire, sinon la fleur d'OpenAI atterrit sur un Mistral (Annexe D 167) ; tout préréglage non vérifié prend le **repli neutre** (initiale sur pastille), et en ajouter un = une ligne dans la table. La marque est **figée à l'appel** et voyage avec le bandeau (`SelectionDelivery.Banner`), jamais relue à la peinture — sauf l'incrustation de puissance, qui parle du réglage courant. Peinte par `UI/Controls/BrandBadge.cs` (`FrameworkElement` + `OnRender`), **jamais** par un arbre visuel posé en `Content` d'un `ComboBoxItem` : un élément n'a qu'un parent et saute de la liste ouverte à la zone fermée. Les tracés sont gelés ; celui d'OpenAI exige `F1` (WPF remplit en EvenOdd, SVG en nonzero).
- **Dictée continue (§7.19)** : la veille EST l'état `Listening` — aucun état neuf, App relance après chaque phrase (`ShouldRearmContinuous`, pure). Une veille dure des HEURES : badge **calme** (aucune horloge, leçon Annexe D 116), hook Échap posé pendant `Speaking` seulement, sons PAR PHRASE (début à la parole détectée, fin à la clôture — les relances de veille restent muettes), notification « aucun texte » supprimée. Le tampon audio est **linéaire** (57 s) → rognage de veille (`ApplyStandbyTrim`, `_audioBase`) tant qu'aucune parole — ne pas « simplifier » : sans lui, plafond atteint et tampon débordé pendant la veille. Échap = phrase jetée ET mode désarmé (fail-safe).
- Journal : un refus d'ouverture est un **signal** → repli `…-pid{n}.log`, jamais `FileShare.ReadWrite` (§10.3).
- Ce qui décide d'un envoi réseau ou d'un écrasement de texte est une **fonction pure testée** (`BuildInvocation`, `ShouldAutoCorrect`, `TryReadOutput`, `WheelNotch`…) — la suite de tests n'atteint jamais le réseau, le micro ni un processus externe.

Trois mécanismes ont l'air de sur-ingénierie mais corrigent des défauts mesurés au micro réel (Annexe D) : l'**AGC** (le micro de test sort 1-3 % de l'amplitude utile), le **redécodage intégral** en fin de session (sinon ponctuation hachée, mots courts perdus), le **silence à deux niveaux** (400 ms clôt un segment, seul 2 s termine la dictée). Les hotwords sherpa-onnx restent **bloqués** (hallucinations, issue k2-fsa nº 3267) — réévaluer à chaque montée de version.

## Conventions

- **Tout en français** : commentaires, journaux, commits, noms de tests, rapports d'auto-test — **sauf les chaînes VISIBLES de l'interface**, qui vivent dans `Resources/Strings.resx` (français, culture **neutre**) et `Resources/Strings.en.resx` (§18). Traduire un journal ou un commentaire serait une régression, pas un oubli (§18.2). Les commentaires citent la spec (`§5.6`) plutôt que de paraphraser.
- NuGet épinglés (sherpa-onnx ≥ 1.13.4 impératif : bug TDT avant).
- Arborescence : §4.1 de la spec ; pas de nouveaux fichiers hors structure sans le documenter (`harness/` est une exception temporaire).
