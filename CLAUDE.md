# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Le projet en une phrase

VoxLocal est une application Windows (C# 12 / .NET 8 / WPF) de dictée vocale 100 % hors ligne — équivalent libre de Superwhisper — construite sur Parakeet TDT 0.6B v3 int8 via sherpa-onnx. La v1.0 est complète (tag `v1.0.0`) ; version courante **1.1.0** (refonte visuelle Liquid Glass).

> **Version** : `<Version>` dans `VoxLocal.csproj` fait foi (elle était absente jusqu'en 1.1.0 — l'exe s'annonçait en 1.0.0.0 quelles que soient les versions publiées, Velopack lisant la sienne dans le paquet). À bumper de pair avec `installer/VoxLocal.iss` (`AppVersion`) et le défaut de `scripts/build-velopack.ps1` — **ces deux fichiers exigent le BOM UTF-8**, à restaurer après édition.

## État actuel (mis à jour le 26/07/2026)

Tout est **mergé dans `main`** (branche `auto-update` fusionnée en fast-forward, poussée sur `origin`). Livré : les 13 lots de la spec, le **lot 14** (serveur MCP `ask_user`, `docs/LOT14-JOURNAL.md`), le **lot 16** (post-traitement : fuzzy + hésitations + modes, `docs/LOT16-JOURNAL.md`), puis :

- **Audit de commercialisation** → `docs/COMMERCIALISATION.md` : licences = feu vert (modèle Parakeet CC-BY-4.0, VAD MIT, sherpa-onnx Apache-2.0, NuGet/.NET MIT → usage commercial OK, seule obligation = fichier d'attributions). Couvre aussi signature de code (Certum ~150 €/an), distribution (Merchant of Record : Paddle/Gumroad), clés de licence offline, juridique.
- **Installeur léger** (§3.2) : le modèle **n'est plus embarqué** (installeur ~72 Mo au lieu de 505). Il est **téléchargé au premier lancement** via `UI/ModelDownloadWindow` + `App.EnsureModelThenLoad` (réutilise `Services/ModelDownloader`, ex-« secours »).
- **Auto-update Velopack** (§12.5) : `Services/UpdateService` + hook `VelopackApp.Build().Run()` en tête de `Program.Main` + réglage `Behavior.CheckForUpdates`. Vérifie/télécharge en fond, applique à la fermeture sans redémarrage forcé.
- **Auto-update RÉEL et prouvé** (23/07/2026, soir) : flux Velopack **publié sur GitHub Releases** via `vpk upload github`. Boucle complète démontrée de bout en bout sur cette machine : 1.0.0 installée → détecte 1.0.1 → télécharge le **delta (~160 Ko)** → applique → rouvre en 1.0.1. `App.UpdateFeedUrl` = `.../releases/latest/download` (source web Velopack ; `releases.win.json` + nupkg servis à cette URL). **Publiées à ce jour : 1.0.0 → 1.0.3, puis 1.1.0 (26/07/2026).** Procédure : bumper la version (csproj + `.iss` + `build-velopack.ps1`), `.\scripts\build-velopack.ps1 -Version X.Y.Z`, puis `vpk upload github --outputDir installer\velopack-releases --repoUrl https://github.com/MicheHak/SpeachToText --token (gh auth token) --tag vX.Y.Z --releaseName "VoxLocal X.Y.Z" --merge true --publish true`. **Ne jamais vider `installer\velopack-releases\`** : c'est l'historique local dont `vpk` a besoin pour calculer les deltas.
- **Bulles de notes** (§7.9, 24/07/2026) : une dictée déclenchée sans champ de saisie focalisé ne se contente plus d'une copie presse-papiers — le texte s'affiche dans une bulle flottante persistante, glissable-déposable dans n'importe quel champ ou insérable d'un clic (« Insérer » réutilise `TextInjector`, seul chemin qui marche partout : le dépôt OLE n'est pas universel). Plusieurs dictées = plusieurs bulles empilées en bas à droite (plafond 5). `Core/FocusProbe.cs` (UI Automation) décide s'il y a un champ. **Piège vécu (25/07, corrigé en 1.0.3)** : la première règle acceptait « `TextPattern` présent ⇒ champ » — or Chromium/Electron l'exposent jusque sur des `ControlType.Group`, donc la sonde répondait *toujours* « champ » et aucune bulle n'est jamais apparue en une journée d'usage. Règle actuelle : **`ValuePattern` tranche dans les deux sens** (`IsReadOnly` faux ⇒ champ ; vrai ⇒ **pas** de champ — c'est ce qui identifie le corps d'une page web), `TextPattern` n'est plus consulté que sur `Document`/`Text` (Word, Windows Terminal). Le biais « dans le doute, on injecte » ne vaut plus que pour les **échecs** (timeout, exception). Vérifié sur Bloc-notes / VS Code / Windows Terminal (champ) et Calculatrice / page Chrome (pas de champ). Le journal donne processus + règle appliquée : s'en servir avant toute retouche. `UI/NoteBubbleWindow.xaml` + `UI/NoteBubbleManager.cs`. Désactivable (Paramètres → Badge) ⇒ retour exact au comportement v1.2.
- **Emplacement du modèle déplacé** (§3.2) : `SpeechEngine.ModelsRoot` = `%LOCALAPPDATA%\VoxLocalData\models` — **hors** de la racine que Velopack possède (`%LOCALAPPDATA%\VoxLocal`), pour survivre à install/update/**désinstall**. Migration auto une-fois via `SpeechEngine.MigrateLegacyModelIfNeeded` (appelée dans `App.EnsureModelThenLoad`).

- **Langage visuel « Liquid Glass »** (§7.10, 26/07/2026) : refonte complète de l'interface sur `docs/liquid-glass-regles.md`. Tout vit dans `UI/Glass/`. Les trois points qui comptent : (1) **le flou est réel** — les fenêtres classiques passent par DWM (`DWMWA_SYSTEMBACKDROP_TYPE` = **Acrylic**, pas Mica : Mica ne floute que le fond d'écran, donc au-dessus d'une autre fenêtre il ne rend qu'une dalle grise), tandis que le badge et les bulles, fenêtres à couches que DWM refuse de flouter, **échantillonnent eux-mêmes** le fond par GDI (`BackdropSampler`, en mémoire, jamais sur disque, jamais transmis) pendant qu'ils sont encore à opacité 0 — d'où l'absence de clignotement ; (2) `Border.CornerRadius` est **proscrit** (coins circulaires) au profit de `SquircleBorder` ; (3) l'ordre des couches du matériau est structurant — fond → anneaux de réfraction → givre : inverser les deux derniers donne un cadre sombre autour d'une carte claire, pas du verre. **Piège vécu** : une machine dont les effets de transparence Windows sont coupés ne voyait que le mode dégradé opaque (« c'est juste blanc avec des coins arrondis ») — d'où le réglage `appearance.glassEffects` (Auto / Toujours / Jamais, Paramètres → **Apparence**, onglet ex-« Badge »). **Piège WPF** : les `Freezable` d'un `ControlTemplate` sont figés, animer un `ScaleTransform` de template lève une exception → `PressEffect`.

**Reste à faire (voir `docs/PLAN-AUTOUPDATE.md`)** : **retirer l'ancienne install Inno** — ⚠️ son uninstaller est devenu **dangereux** (`DelTree` de `%LOCALAPPDATA%\VoxLocal`, qui est maintenant la racine Velopack) : le retirer chirurgicalement, pas via son uninstaller. Repointer la clé Run « démarrer avec Windows » (pointe encore vers l'exe Inno) vers le stub Velopack. Puis migrer vérif VC++ + « démarrer avec Windows » dans l'app, et **signer** (certificat Certum).

## Règle n° 1 : la spec est normative

**`docs/SPEC.md` (v1.4) fait autorité sur toute décision technique.** Chaque choix y est arrêté et référencé dans le code par des commentaires `§x.y`. Le flux de travail établi : toute divergence découverte à l'implémentation ou au test terrain est d'abord **documentée dans la spec** (encadré « Correction v1.2 (test terrain) » avec justification), puis appliquée au code. Ne jamais corriger silencieusement. `docs/PROMPT.md` liste les pièges historiques ; l'Annexe D de la spec journalise toutes les corrections.

## Commandes

Le SDK .NET et Inno Setup sont installés **en mode utilisateur, hors PATH** sur cette machine :

```powershell
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
$iscc   = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"

# Compiler (arrêter d'abord l'app : instance unique + verrou de fichiers)
Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue
& $dotnet build VoxLocal.csproj -c Release --no-restore

# Publier le single-file (sortie : bin\Release\net8.0-windows\win-x64\publish\VoxLocal.exe, ~77 Mo)
& $dotnet publish VoxLocal.csproj -c Release --no-restore

# Chaîne complète exe + installeur Inno LÉGER (~72 Mo : le modèle n'est plus embarqué,
# il se télécharge au premier lancement — §3.2). Options : -SkipInstaller, -DeployModel.
.\scripts\build.ps1

# Installeur Inno seul
& $iscc installer\VoxLocal.iss   # → installer\Output\VoxLocal-Setup-1.0.0.exe

# Packaging Velopack (auto-update, §12.5) : publie EN DOSSIER + vpk pack → installeur
# auto-updatable + flux RELEASES dans installer\velopack-releases\ (n'installe rien).
# Prérequis : dotnet tool install -g vpk --version 1.2.0
.\scripts\build-velopack.ps1 -Version 1.0.0
```

Il n'y a **pas de suite de tests automatisés**. La validation se fait par :

```powershell
# Transcription d'un WAV sans micro ni UI (sortie dans un fichier texte)
.\bin\Release\net8.0-windows\win-x64\VoxLocal.exe --transcribe `
  "$env:LOCALAPPDATA\VoxLocalData\models\sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8\test_wavs\fr.wav" sortie.txt

# Journal du jour — transitions d'état, métriques, RMS micro, gain AGC ; JAMAIS de texte transcrit
Get-Content "$env:LOCALAPPDATA\VoxLocal\logs\voxlocal-$(Get-Date -Format 'yyyy-MM-dd').log"
```

Emplacements de données : modèle dans `%LOCALAPPDATA%\VoxLocalData\models\` (~650 Mo, **hors git**, **hors racine Velopack** — §3.2, pour survivre à la désinstall ; **téléchargé au 1er lancement** ; `installer/payload/models/` n'est **plus embarqué** dans l'installeur, il ne sert plus qu'au test local `build.ps1 -DeployModel`) ; réglages dans `%APPDATA%\VoxLocal\settings.json` ; historique dans `%APPDATA%\VoxLocal\history.json`.

Particularités de cette machine :
- `curl.exe` échoue en TLS sans `--ssl-no-revoke`.
- **`git push`/`fetch` échoue en OpenSSL** (« unable to get local issuer certificate ») → backend **schannel** (déjà réglé en local : `git config --local http.sslBackend schannel` ; sur un nouveau clone, réappliquer). Remote : `origin` = `github.com/MicheHak/SpeachToText`.
- **`vpk`** (Velopack CLI 1.2.0, `%USERPROFILE%\.dotnet\tools\vpk.exe`) est framework-dependent : lui exposer `DOTNET_ROOT`=`%LOCALAPPDATA%\Microsoft\dotnet` + PATH avant appel (fait par `build-velopack.ps1`), sinon « You must install .NET ».
- **`gh`** (GitHub CLI) est authentifié comme `MicheHak` (scope `repo`) — utilisable pour les releases.

## Architecture — la vue qui demande de lire plusieurs fichiers

`App.xaml.cs` est la racine de composition (pas de conteneur DI) : il crée tout et câble les événements. Le pipeline d'une dictée :

```
HotkeyManager (fenêtre message-only, WM_HOTKEY + debounce 250 ms)
  → App.ToggleDictation (mémorise GetForegroundWindow = cible d'injection)
    → TranscriptionSession.TryStart          ← ORCHESTRATEUR CENTRAL
        AudioCapture : WASAPI partagé → mono (moyenne) → 16 kHz → AGC ×15 max → anneau 60 s
        VAD Silero : blocs de 512 échantillons EXACTEMENT, segments clos sur pause 400 ms ou 30 s
        Segments clos → décodage FIFO (instance « finale ») → accumulateur
        Boucle partielle (thread BelowNormal, instance « partielle ») → aperçus gris du badge
        Fin (raccourci / silence 2 s / Échap / 55 s) → redécodage intégral si ≤ 20 s de parole
        VocabularyService (§9.6) : règles de remplacement utilisateur sur le texte final
    → TextInjector (thread STA : presse-papiers + Ctrl+V, réactivation de la cible si besoin)
    → HistoryService (toujours AVANT l'injection : le texte n'est jamais perdu)
BadgeWindow et l'icône de zone de notification ne font qu'écouter StateChanged + les événements de texte.
```

Points structurants :

- **`StateMachine` (Core/AppState.cs)** sérialise les transitions sous verrou et lève `StateChanged` dans l'ordre ; le tableau des transitions autorisées est celui du §4.3. Tout le monde s'y abonne (badge, tray, sons, hook Échap).
- **Threading** : les événements de session/capture/périphériques arrivent sur des threads audio, COM ou de travail — tout abonné UI doit marshaler via `Dispatcher.BeginInvoke`. Le VAD et l'audio de session vivent sous `_vadGate` ; les décodages finaux sont sérialisés par chaînage de tâches (jamais deux appels concurrents sur une même instance sherpa-onnx).
- **Deux instances `OfflineRecognizer`** (SpeechEngine) : finale (threads = cœurs/2, borné 8) et partielle (cœurs/4, borné 2), chargées séquentiellement, résidentes. `LowMemoryMode` supprime la partielle.
- **Confidentialité, non négociable** : l'audio n'est jamais écrit sur disque (buffer de session effacé à chaque fin), le journal ne contient jamais de texte transcrit (uniquement des longueurs et durées).
- **Provisioning du modèle (§3.2)** : `App.EnsureModelThenLoad` (déclenché par `Dispatcher.BeginInvoke` en fin d'`OnStartup`) — si `SpeechEngine.Validate()` échoue (installeur léger, 1er lancement), `UI/ModelDownloadWindow` télécharge le modèle via `Services/ModelDownloader`, puis `App.StartModelLoad` charge le moteur. Sinon, chargement direct.
- **Auto-update (§12.5)** : `Services/UpdateService` (Velopack) — vérifie/télécharge en fond une fois le moteur prêt (si `Behavior.CheckForUpdates`), applique à la fermeture via `ApplyPendingOnExit`/`WaitExitThenApplyUpdates` (pas de redémarrage forcé). Garde `IsInstalled` → **no-op** hors installation Velopack (donc inactif sur un build de dev ou un install Inno).
- **La fenêtre message-only de HotkeyManager** est aussi le réceptacle d'Échap (PostMessage depuis le hook `WH_KEYBOARD_LL`) et de `WM_POWERBROADCAST` (via `RegisterSuspendResumeNotification`). C'est le seul HWND « système » de l'app.

## Pièges vérifiés à ne pas réintroduire

Chacun a réellement cassé quelque chose pendant le développement :

- `IncludeNativeLibrariesForSelfExtract` + `EnableCompressionInSingleFile` dans le csproj — sans eux : DLL ONNX absentes / exe de 176 Mo.
- H.NotifyIcon 2.1.3 : affecter la propriété **`Icon`** (System.Drawing) — `IconSource` rejette toute image générée en mémoire (`NotImplementedException`).
- Reprise de veille : **`RegisterSuspendResumeNotification`** obligatoire — un `WM_POWERBROADCAST` nu n'atteint jamais une fenêtre message-only.
- Résolution du modèle **par motif, y compris le nom du dossier** (l'archive se décompresse en `sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8`).
- Périphérique par défaut : rôle **`Console`** (celui des Paramètres son de Windows), pas `Communications`.
- Badge : `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` + `Focusable=False` partout — sinon l'injection atterrit dans le badge.
- Injection : la cible est **réactivée** (`SetForegroundWindow` après entrée synthétique) si elle a perdu le premier plan ; l'injection a **toujours** lieu même si le presse-papiers contenait du non-texte (seul le texte est restauré).
- VAD : blocs de 512 échantillons exactement (accumulateur amont), dernier bloc complété de zéros avant `Flush()`.
- Ne jamais appeler `_capture.Stop()` depuis le thread audio (interblocage WASAPI) — passer par un thread de travail, comme `FinalizeSession`.
- `File.Replace` échoue si la destination n'existe pas : `File.Move` à la première écriture.
- Hook clavier : référence forte au délégué, `CallNextHookEx` systématique, uniquement un `PostMessage` dans le callback.
- **BOM UTF-8 obligatoire** sur `scripts/*.ps1` (lus par Windows PowerShell 5.1) et `installer/*.iss` (lus par ISCC) : les outils d'édition retirent le BOM → parsing PowerShell cassé / accents mojibake. Restaurer après édition (lire en UTF-8, réécrire en UTF-8 **avec BOM** + CRLF).
- **Velopack ≠ single-file** : `build-velopack.ps1` publie **en dossier** (`-p:PublishSingleFile=false`) pour des mises à jour delta légères ; l'installeur Inno (`build.ps1`) reste en single-file. Deux chaînes de build distinctes, ne pas les mélanger.

## Corrections issues des tests terrain (comprendre avant de « simplifier »)

Trois mécanismes du pipeline ont l'air d'être de la sur-ingénierie mais corrigent des défauts observés au micro réel (journalisés en Annexe D de la spec) :

1. **AGC logiciel** (AudioCapture) : le micro de la machine de test sort ~1-3 % de l'amplitude utile ; sans gain, le VAD rate la parole et le modèle hallucine en anglais.
2. **Redécodage intégral en fin de session** (≤ 20 s de parole) : les segments décodés isolément produisent une ponctuation hachée (« Le nouveau. Repertoire. ») et perdent les mots courts aux frontières. Le texte final vient d'une passe unique sur tout l'audio ; la concaténation de segments (rembourrés 250/150 ms) ne sert qu'au-delà de 20 s.
3. **Silence à deux niveaux** : 400 ms clôt un segment (la session continue), seul `AutoStopSilenceMs` (2 s, désactivable) termine la dictée. Revenir au « 400 ms = fin » couperait la dictée à chaque respiration.

Limite connue, côté modèle et non côté code : le mélange FR/EN dans une phrase (« merge » → « marge », charabia sur les enchaînements anglais). Atténuation livrée : le **vocabulaire personnel** (§9.6, onglet Paramètres → Vocabulaire) corrige les erreurs stables. Les hotwords sherpa-onnx (vraie polarisation du décodeur) sont **bloqués** : `modified_beam_search` hallucine sur ~20 % des requêtes avec ce modèle (issue k2-fsa/sherpa-onnx n°3267) — réévaluer à chaque montée de version de sherpa-onnx.

## Travaux planifiés

- **Auto-update — Phase 2 finale** (`docs/PLAN-AUTOUPDATE.md`) : retirer Inno Setup au profit de Velopack (migrer vérif VC++ / « démarrer avec Windows » / nettoyage désinstall), décider l'emplacement du modèle vs racine Velopack `%LocalAppData%\VoxLocal`, **signer** (certificat Certum — `docs/COMMERCIALISATION.md` §2), puis **publier le flux Velopack** sur GitHub Releases (`vpk upload github`) pour que les MAJ deviennent automatiques côté utilisateurs. La Phase 3 (héberger le modèle en propre + manifeste pour MAJ du modèle à distance) est optionnelle.
- **Lot 14 (MCP `ask_user`)** : **IMPLÉMENTÉ et mergé dans `main`** (`docs/LOT14-JOURNAL.md`). `docs/PLAN-LOT14-MCP.md` reste comme référence de conception ; **ne pas le re-suivre comme si rien n'était fait** (ses six pièges — stdout sacré, silence initial 15 s → 45 s, `forceAutoStop`, stdio obligatoire, description d'outil = prompt, ACL du pipe — ont été traités).

## Conventions

- **Tout est en français** : commentaires, journaux, UI, messages de commit. Les commentaires citent la section de spec concernée (`§5.6`) plutôt que de paraphraser.
- Versions NuGet épinglées (sherpa-onnx 1.13.4 minimum impératif : les versions antérieures à 09/2025 ont un bug de décodage TDT qui avale des mots).
- L'arborescence suit le §4.1 de la spec ; ne pas créer de nouveaux fichiers hors de cette structure sans le documenter.
