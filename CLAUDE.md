# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Le projet en une phrase

VoxLocal est une application Windows (C# 12 / .NET 8 / WPF) de dictée vocale 100 % hors ligne — équivalent libre de Superwhisper — construite sur Parakeet TDT 0.6B v3 int8 via sherpa-onnx. La v1.0 est complète (tag `v1.0.0`).

## Règle n° 1 : la spec est normative

**`docs/SPEC.md` (v1.2) fait autorité sur toute décision technique.** Chaque choix y est arrêté et référencé dans le code par des commentaires `§x.y`. Le flux de travail établi : toute divergence découverte à l'implémentation ou au test terrain est d'abord **documentée dans la spec** (encadré « Correction v1.2 (test terrain) » avec justification), puis appliquée au code. Ne jamais corriger silencieusement. `docs/PROMPT.md` liste les pièges historiques ; l'Annexe D de la spec journalise toutes les corrections.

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

# Chaîne complète exe + installeur (505 Mo, ~4 min de compression LZMA2)
.\scripts\build.ps1              # options : -SkipInstaller, -DeployModel

# Installeur seul
& $iscc installer\VoxLocal.iss   # → installer\Output\VoxLocal-Setup-1.0.0.exe
```

Il n'y a **pas de suite de tests automatisés**. La validation se fait par :

```powershell
# Transcription d'un WAV sans micro ni UI (sortie dans un fichier texte)
.\bin\Release\net8.0-windows\win-x64\VoxLocal.exe --transcribe `
  "$env:LOCALAPPDATA\VoxLocal\models\sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8\test_wavs\fr.wav" sortie.txt

# Journal du jour — transitions d'état, métriques, RMS micro, gain AGC ; JAMAIS de texte transcrit
Get-Content "$env:LOCALAPPDATA\VoxLocal\logs\voxlocal-$(Get-Date -Format 'yyyy-MM-dd').log"
```

Emplacements de données : modèle dans `%LOCALAPPDATA%\VoxLocal\models\` (~650 Mo, **hors git** — voir BUILD.md §2 ; payload installeur dans `installer/payload/models/`, hors git aussi) ; réglages dans `%APPDATA%\VoxLocal\settings.json` ; historique dans `%APPDATA%\VoxLocal\history.json`.

Particularité réseau de cette machine : `curl.exe` échoue en TLS sans `--ssl-no-revoke`.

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

## Corrections issues des tests terrain (comprendre avant de « simplifier »)

Trois mécanismes du pipeline ont l'air d'être de la sur-ingénierie mais corrigent des défauts observés au micro réel (journalisés en Annexe D de la spec) :

1. **AGC logiciel** (AudioCapture) : le micro de la machine de test sort ~1-3 % de l'amplitude utile ; sans gain, le VAD rate la parole et le modèle hallucine en anglais.
2. **Redécodage intégral en fin de session** (≤ 20 s de parole) : les segments décodés isolément produisent une ponctuation hachée (« Le nouveau. Repertoire. ») et perdent les mots courts aux frontières. Le texte final vient d'une passe unique sur tout l'audio ; la concaténation de segments (rembourrés 250/150 ms) ne sert qu'au-delà de 20 s.
3. **Silence à deux niveaux** : 400 ms clôt un segment (la session continue), seul `AutoStopSilenceMs` (2 s, désactivable) termine la dictée. Revenir au « 400 ms = fin » couperait la dictée à chaque respiration.

Limite connue, côté modèle et non côté code : le mélange FR/EN dans une phrase (« merge » → « marge », charabia sur les enchaînements anglais). Atténuation livrée : le **vocabulaire personnel** (§9.6, onglet Paramètres → Vocabulaire) corrige les erreurs stables. Les hotwords sherpa-onnx (vraie polarisation du décodeur) sont **bloqués** : `modified_beam_search` hallucine sur ~20 % des requêtes avec ce modèle (issue k2-fsa/sherpa-onnx n°3267) — réévaluer à chaque montée de version de sherpa-onnx.

## Travaux planifiés

`docs/PLAN-LOT14-MCP.md` : plan détaillé (non implémenté) d'un lot 14 — serveur MCP `ask_user` pour que les agents Claude Code posent des questions et reçoivent la réponse à l'oral via VoxLocal. Si ce lot est lancé, suivre ce plan étape par étape : ses six pièges (stdout sacré, silence initial 15 s → 45 s, `forceAutoStop`, stdio obligatoire, description d'outil = prompt, ACL du pipe) ont été audités contre le code réel.

## Conventions

- **Tout est en français** : commentaires, journaux, UI, messages de commit. Les commentaires citent la section de spec concernée (`§5.6`) plutôt que de paraphraser.
- Versions NuGet épinglées (sherpa-onnx 1.13.4 minimum impératif : les versions antérieures à 09/2025 ont un bug de décodage TDT qui avale des mots).
- L'arborescence suit le §4.1 de la spec ; ne pas créer de nouveaux fichiers hors de cette structure sans le documenter.
