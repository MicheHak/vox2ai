# VoxLocal — Spécification technique complète (v1.4)

> **Objectif du document** : cette spécification est conçue pour être donnée telle quelle à un modèle de génération de code afin de produire une application fonctionnelle en une seule passe. Elle est exhaustive et normative : chaque décision technique est arrêtée, aucune n'est laissée à l'interprétation.
>
> **Changements depuis la v1.0** : correction de trois erreurs bloquant la compilation, ajout de la gestion complète des périphériques audio, ajout d'un installeur Inno Setup avec modèle embarqué, correction des cibles de performance, et six corrections de robustesse. Le détail figure en Annexe C.
>
> **Changements depuis la v1.1** : correction de la reprise après veille (une fenêtre message-only ne reçoit pas les broadcasts), résolution du dossier du modèle par motif, sémantique du silence à deux niveaux (fin de segment ≠ fin de session, comportement « mains libres »), suivi du périphérique par défaut sur le rôle `Console`, instance unique, icônes générées à l'exécution, versions NuGet et archive du modèle vérifiées en ligne. Le détail figure en Annexe D.
>
> **Changements depuis la v1.2** : bulles de notes (§7.9) — une dictée déclenchée sans champ de saisie focalisé rend son texte dans une bulle flottante persistante, glissable-déposable ou insérable d'un clic, plusieurs bulles pouvant coexister. Détection du champ de saisie par UI Automation, avec biais systématique en faveur de l'injection. Le détail figure en Annexe D.
>
> **Changements depuis la v1.3** : langage visuel « Liquid Glass » (§7.10) — refonte de l'interface sur les règles Apple transposées à WPF : coins continus, matériau à réfraction de bord avec fond réellement échantillonné et flouté, backdrop DWM Acrylic sur les fenêtres classiques, ressorts, ondulation de silhouette, et un mode dégradé qui reste présentable. Le détail figure en Annexe D.

---

## 1. Vue d'ensemble

**VoxLocal** est une application Windows de dictée vocale (speech-to-text) fonctionnant intégralement hors ligne. L'utilisateur appuie sur un raccourci clavier global, parle, réappuie sur le raccourci, et le texte transcrit est automatiquement inséré dans l'application active.

### 1.1 Principes directeurs

| Principe | Implication |
|---|---|
| **100 % local** | Aucune requête réseau au fonctionnement normal. Aucune télémétrie. |
| **100 % gratuit** | Toutes les dépendances sont sous licence permissive (MIT / Apache-2.0 / CC-BY-4.0). |
| **Latence perçue nulle** | Le texte apparaît pendant que l'utilisateur parle, et se corrige progressivement. |
| **Discret** | Pas de fenêtre principale. Icône dans la zone de notification + badge flottant. |
| **Ne vole jamais le focus** | Aucune fenêtre de l'application ne doit prendre le focus clavier. |
| **Robuste par défaut** | Aucune erreur ne doit provoquer un plantage. Tout échec a un chemin de reprise. |

### 1.2 Périmètre de la version 1.0

**Inclus :** capture micro avec sélection de périphérique, VAD, transcription pseudo-streaming, badge flottant déplaçable, raccourci global configurable, injection de texte, historique local, fenêtre de paramètres, installeur Windows.

**Exclus (hors périmètre v1) :** post-traitement LLM, modes par application, transcription de fichiers, synchronisation cloud, support macOS/Linux.

---

## 2. Stack technique imposée

### 2.1 Plateforme

- **Langage** : C# 12
- **Framework** : .NET 8.0 (`net8.0-windows`)
- **UI** : WPF
- **Cible** : Windows 10 version 1809 (build 17763) ou supérieur, x64 uniquement
- **Publication** : self-contained, single-file
- **Installeur** : Inno Setup 6.x

### 2.2 Dépendances NuGet

```xml
<ItemGroup>
  <PackageReference Include="org.k2fsa.sherpa.onnx" Version="1.13.4" />
  <PackageReference Include="NAudio" Version="2.2.1" />
  <PackageReference Include="H.NotifyIcon.Wpf" Version="2.1.3" />
  <PackageReference Include="SharpZipLib" Version="1.4.2" />
</ItemGroup>
```

**Justification de chaque dépendance :**

- `org.k2fsa.sherpa.onnx` — moteur d'inférence ASR. Fournit des binaires natifs précompilés pour Windows x64 ; aucune compilation C++ n'est requise. Licence Apache-2.0.
- `NAudio` — capture audio WASAPI et énumération des périphériques. Licence MIT.
- `H.NotifyIcon.Wpf` — icône de zone de notification en WPF (le `NotifyIcon` de WinForms est à éviter). Licence MIT.
- `SharpZipLib` — décompression bzip2. **Nécessaire uniquement pour le téléchargeur de secours** (§3.4). .NET 8 gère nativement gzip, deflate, zip, brotli et tar, mais **pas bzip2**, et l'archive du modèle est au format `.tar.bz2`. Licence MIT.

> `System.Text.Json` fait partie du framework .NET 8 et ne doit pas être référencé explicitement.
>
> **Vérification v1.2 (22/07/2026)** : les trois versions épinglées existent sur NuGet. `org.k2fsa.sherpa.onnx` 1.13.4 est la dernière version publiée. `H.NotifyIcon.Wpf` 2.1.3 et `NAudio` 2.2.1 ne sont pas les dernières (2.3.2 et 2.3.0 respectivement) mais sont conservées : versions éprouvées, aucune fonctionnalité manquante pour ce projet.

### 2.3 Configuration du projet

```xml
<PropertyGroup>
  <OutputType>WinExe</OutputType>
  <TargetFramework>net8.0-windows</TargetFramework>
  <UseWPF>true</UseWPF>
  <Nullable>enable</Nullable>
  <LangVersion>12.0</LangVersion>
  <Platforms>x64</Platforms>
  <RuntimeIdentifier>win-x64</RuntimeIdentifier>
  <SelfContained>true</SelfContained>
  <PublishSingleFile>true</PublishSingleFile>
  <IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>
  <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
  <ApplicationManifest>app.manifest</ApplicationManifest>
</PropertyGroup>
```

> `IncludeNativeLibrariesForSelfExtract` est **obligatoire** : sans lui, les DLL natives d'ONNX Runtime ne sont pas extraites du single-file et le chargement du modèle échoue.
>
> **Ajout v1.2 (mesuré à l'implémentation)** : `EnableCompressionInSingleFile` ramène l'exécutable publié d'environ 176 Mo à environ 77 Mo — sous la cible « < 80 Mo » de §14.2. Coût : une extraction un peu plus longue au tout premier lancement uniquement.

Le manifeste `app.manifest` doit déclarer :
- `dpiAwareness` en `PerMonitorV2` (voir §9.4)
- `requestedExecutionLevel` en `asInvoker` — l'application ne doit **pas** demander l'élévation
- `supportedOS` pour Windows 10 (`{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}`)

### 2.4 Prérequis système

**Visual C++ Redistributable 2015-2022 (x64)** est requis par les binaires natifs d'ONNX Runtime. L'installeur doit le vérifier et le proposer si absent (§12).

### 2.5 Instance unique

> **Ajout v1.2** : cas non couvert en v1.1. Sans garde, une seconde instance échouait sur `RegisterHotKey` puis ouvrait ses paramètres — comportement absurde pour l'utilisateur.

Au démarrage, l'application tente d'acquérir un `Mutex` nommé `Local\VoxLocal.SingleInstance`. Si le mutex est déjà détenu, la seconde instance se termine immédiatement et silencieusement (code de sortie 0). Le mutex est conservé dans un champ de `App` pour toute la durée de vie du processus et libéré à la sortie.

---

## 3. Modèle de reconnaissance vocale

### 3.1 Modèle retenu

**`sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8`**

- Base : NVIDIA Parakeet TDT 0.6B v3 (600 M paramètres, architecture Token-and-Duration Transducer)
- Quantification : INT8
- Langues : 25 langues européennes avec **détection automatique** — aucune sélection manuelle de langue n'est nécessaire ni proposée dans l'UI
  - **Limite connue (test terrain, 23/07/2026)** : le mélange de langues au sein d'une même phrase (code-switching) n'est pas supporté — la langue est détectée pour la passe entière. Un mot purement anglais dans une phrase française est rapproché du mot français le plus proche (« merge » → « marge »), tandis que les anglicismes francisés (« merger », « le repo ») et les expressions sans homophone proche (« slash review ») passent correctement. Atténuation livrée en v1 : dictionnaire personnel de remplacements (§9.6). Les hotwords sherpa-onnx (vraie polarisation du décodeur) restent une piste v2 : ils exigent `modified_beam_search`, qui hallucine sur ~20 % des requêtes avec ce modèle (issue n°3267) — à réévaluer aux prochaines versions.
- Ponctuation et capitalisation : **produites nativement par le modèle**. Aucun post-traitement n'est requis.
- Licence : CC-BY-4.0
- Exécution : **CPU uniquement**, via ONNX Runtime. Aucun GPU requis.
- Taille sur disque : environ 650 Mo décompressé

### 3.2 Distribution — modèle téléchargé au premier lancement

> **Changement v1.2 (commercialisation, 23/07/2026).** La v1.0–v1.1 **embarquait** le modèle dans l'installeur (~505 Mo). Pour la préparation à la vente, le modèle **n'est plus embarqué** : l'installeur ne contient que l'exécutable (~77 Mo) et le modèle est **téléchargé au premier lancement**. Justification : installeur léger ; prérequis de l'auto-update Velopack (ne pas repackager 650 Mo à chaque version) ; ouverture de la mise à jour du modèle à distance. Détails : `docs/PLAN-AUTOUPDATE.md` ; contexte : `docs/COMMERCIALISATION.md`. **Contrepartie assumée** : un état intermédiaire existe désormais (application installée, modèle en cours de téléchargement au premier lancement) — couvert par l'écran §3.4.

> **Correction v1.2 (auto-update, 23/07/2026).** Le modèle est désormais stocké **hors** de la racine que Velopack possède. Avec le packId `VoxLocal`, Velopack gère entièrement `%LOCALAPPDATA%\VoxLocal` (install, mises à jour et **désinstallation** — cette dernière efface toute la racine). Y laisser le modèle l'exposait à une suppression à la désinstallation (et à l'ancien uninstaller Inno, qui fait un `DelTree` de ce dossier). Le modèle vit donc dans un dossier **voisin** : `%LOCALAPPDATA%\VoxLocalData\models`. Il survit ainsi à install / update / désinstallation du logiciel. `SpeechEngine.MigrateLegacyModelIfNeeded` déplace une fois pour toutes un modèle laissé à l'ancien emplacement (renommage instantané, aucun retéléchargement). Détails : `docs/PLAN-AUTOUPDATE.md` ; journal : Annexe D.

Emplacement après téléchargement :

```
%LOCALAPPDATA%\VoxLocalData\models\parakeet-tdt-0.6b-v3-int8\
```

Le modèle VAD **`silero_vad.onnx`** (licence MIT, environ 2 Mo) est téléchargé au même moment :

```
%LOCALAPPDATA%\VoxLocalData\models\silero_vad.onnx
```

**Confidentialité : la seule requête réseau est le téléchargement (public) du modèle, au premier lancement ou lors d'un retéléchargement explicite.** Aucune donnée utilisateur — voix, audio, texte transcrit — n'est jamais envoyée. La promesse se formule « votre voix ne quitte jamais votre PC ».

### 3.3 Source de téléchargement du modèle

Le modèle et le VAD sont téléchargés (au premier lancement, §3.4) depuis les *releases* du dépôt k2-fsa/sherpa-onnx :

```
https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2
https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/silero_vad.onnx
```

`installer/payload/models/` n'est **plus requis** pour compiler l'installeur (le modèle n'y est plus embarqué). Ce dossier ne sert désormais qu'au test local via `build.ps1 -DeployModel`. **Dépendance à surveiller** : ces URL appartiennent à k2-fsa ; si elles changent, prévoir un hébergement propre (voir `docs/PLAN-AUTOUPDATE.md`, Phase 3).

### 3.4 Téléchargeur du modèle

Le téléchargeur est désormais utilisé dans **trois** cas :

1. **Premier lancement** (chemin nominal) : le modèle n'est pas encore présent après l'installation du setup léger (§3.2).
2. Le modèle est absent ou corrompu au démarrage (§3.5 échoue).
3. L'utilisateur clique sur « Retélécharger le modèle » dans les paramètres (§9.3).

Au premier lancement, un écran dédié (`ModelDownloadWindow`, §11) affiche l'avancement (« Téléchargement du modèle vocal… », barre de progression) pendant que l'application reste à l'état `Loading`. En cas d'échec ou d'annulation, l'écran propose **Réessayer** ou **Fermer** ; un message clair est affiché si la machine est hors ligne. Le téléchargeur vérifie l'intégrité après décompression via §3.5.

> **Changement v1.2 (commercialisation).** Ce téléchargeur, auparavant « de secours » et « jamais sur le chemin nominal », devient le mode d'installation **normal** du modèle. La reprise octet par octet (Range HTTP) d'un téléchargement interrompu n'est pas encore implémentée : un échec relance le téléchargement complet (voir `docs/PLAN-AUTOUPDATE.md`, Phase 1.3).

### 3.5 Validation du modèle au démarrage

Avant de tenter le chargement, l'application vérifie la présence des fichiers requis. **Les noms ne doivent pas être codés en dur** : l'implémentation énumère le dossier et fait correspondre par motif. Cette règle s'applique aussi au **nom du dossier** du modèle (voir l'ajout v1.2 plus bas).

```csharp
public sealed record ModelPaths(
    string Encoder, string Decoder, string Joiner, string Tokens);

static ModelPaths? ResolveModelPaths(string modelDir)
{
    if (!Directory.Exists(modelDir)) return null;

    string? Find(string pattern) => Directory
        .EnumerateFiles(modelDir, pattern, SearchOption.TopDirectoryOnly)
        .OrderBy(f => f.Length)   // privilégie le nom le plus court
        .FirstOrDefault();

    var encoder = Find("*encoder*.onnx");
    var decoder = Find("*decoder*.onnx");
    var joiner  = Find("*joiner*.onnx");
    var tokens  = Find("tokens.txt") ?? Find("*token*.txt");

    if (encoder is null || decoder is null || joiner is null || tokens is null)
        return null;

    return new ModelPaths(encoder, decoder, joiner, tokens);
}
```

Si `ResolveModelPaths` renvoie `null`, l'application affiche un message nommant **précisément** le ou les fichiers manquants, et propose le téléchargeur de secours.

> **Correction v1.1** : la v1.0 omettait la validation de `tokens.txt`, ce qui produisait un échec de chargement avec un message d'erreur natif incompréhensible.
>
> **Ajout v1.2 — résolution du dossier lui-même.** L'archive officielle se décompresse en `sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8\` (vérifié sur le dépôt k2-fsa), alors que §3.2 nomme le dossier cible `parakeet-tdt-0.6b-v3-int8\`. Pour qu'une copie non renommée fonctionne, la résolution procède ainsi : essayer d'abord `models\parakeet-tdt-0.6b-v3-int8`, puis, en cas d'échec, énumérer les sous-dossiers de `models\` et retenir le premier pour lequel `ResolveModelPaths` réussit. Le sous-dossier `test_wavs` livré dans l'archive est ignoré par la résolution ; il peut être supprimé pour alléger l'installation.

### 3.6 Note d'architecture importante

Parakeet v3 est un modèle **non-streaming** (`OfflineRecognizer` dans la terminologie sherpa-onnx). Il n'existe pas de variante streaming native utilisable ici.

Le comportement « temps réel » est obtenu par **pseudo-streaming** : on redécode périodiquement l'intégralité du buffer audio courant. Le modèle étant très rapide, cette approche est viable. La section §5.5 décrit la stratégie précise, y compris le garde-fou contre l'explosion du coût de décodage sur les segments longs.

---

## 4. Architecture logicielle

### 4.1 Arborescence du projet

```
VoxLocal/
├── VoxLocal.csproj
├── app.manifest
├── App.xaml / App.xaml.cs
├── Core/
│   ├── AudioCapture.cs          // WASAPI, rééchantillonnage 16 kHz mono
│   ├── AudioDeviceManager.cs    // énumération, hotplug, suivi du défaut
│   ├── SpeechEngine.cs          // sherpa-onnx : VAD + OfflineRecognizer
│   ├── TranscriptionSession.cs  // orchestration, machine à états
│   ├── TextInjector.cs          // presse-papiers + SendInput
│   ├── HotkeyManager.cs         // RegisterHotKey + boucle de messages
│   ├── EscapeHook.cs            // WH_KEYBOARD_LL temporaire
│   ├── PowerMonitor.cs          // reprise après veille
│   ├── FocusProbe.cs            // UIA : y a-t-il un champ de saisie ? (§7.9.2)
│   └── AppState.cs              // enum d'états + événements
├── Models/
│   ├── Settings.cs
│   ├── AudioDeviceInfo.cs
│   └── HistoryEntry.cs
├── Services/
│   ├── SettingsService.cs       // persistance JSON atomique
│   ├── HistoryService.cs
│   ├── ModelDownloader.cs       // secours uniquement
│   └── Logger.cs
├── UI/
│   ├── BadgeWindow.xaml
│   ├── NoteBubbleWindow.xaml    // bulle de note glissable (§7.9.3)
│   ├── NoteBubbleManager.cs     // empilement, plafond, reflux (§7.9.6)
│   ├── SettingsWindow.xaml
│   ├── Glass/                   // langage visuel Liquid Glass (§7.10)
│   │   ├── Theme.xaml           // styles des contrôles (fills, pas de matériau)
│   │   ├── GlassTheme.cs        // jetons de couleur, clair/sombre
│   │   ├── GlassEnvironment.cs  // capacités + accessibilité + réglage utilisateur
│   │   ├── GlassSurface.cs      // LE matériau : givre, réfraction, brillance
│   │   ├── BackdropSampler.cs   // capture/flou/saturation du fond (§7.10.8)
│   │   ├── WindowBackdrop.cs    // backdrop DWM des fenêtres classiques (§7.10.7)
│   │   ├── SquircleBorder.cs    // conteneur à coins continus
│   │   ├── Squircle.cs          // géométrie superellipse + ondulation (§7.10.9)
│   │   ├── SpringEase.cs        // oscillateur amorti
│   │   └── PressEffect.cs       // retour d'appui + lueur au contact
│   └── Controls/
│       ├── HotkeyRecorder.cs
│       └── LevelMeter.cs
├── Native/
│   ├── Win32.cs                 // P/Invoke centralisés
│   └── MonitorInfo.cs           // EnumDisplayMonitors (§7.5)
└── installer/
    ├── VoxLocal.iss             // script Inno Setup
    └── payload/
        └── models/              // modèle décompressé, préparé manuellement
```

### 4.2 Flux de données

```
[Raccourci global]  ──debounce 250 ms──┐
                                       ▼
[AudioDeviceManager] ──sélection──▶ [AudioCapture]
                                       │  WASAPI shared → 16 kHz mono float32
                                       ▼  (blocs de 32 ms)
                              [Anneau circulaire 60 s]
                                       │
                    ┌──────────────────┴──────────────────┐
                    ▼                                     ▼
            [Silero VAD]                          [Timer partiels]
          détecte fin de segment                        │
                    │                                    ▼
                    │                          [Recognizer PARTIEL]
                    │                            1-2 threads
                    │                            → texte gris → Badge
                    ▼
        [Accumulateur de segments]  ◀── concatène si multi-segments
                    │
                    ▼
          [Recognizer FINAL]  N threads
                    │
                    ▼
            [TextInjector]  presse-papiers + Ctrl+V
                    │
                    ▼
            [HistoryService]
```

### 4.3 Machine à états

```csharp
public enum AppState
{
    Loading,     // chargement du modèle au démarrage
    Idle,        // au repos, micro fermé
    Listening,   // capture active, VAD n'a pas encore détecté de parole
    Speaking,    // parole détectée, décodages partiels en cours
    Processing,  // décodage final en cours
    Injecting,   // insertion du texte
    Error        // erreur affichée 3 s puis retour à Idle
}
```

**Transitions autorisées :**

| Depuis | Vers | Déclencheur |
|---|---|---|
| `Loading` | `Idle` | Modèle chargé avec succès |
| `Loading` | `Error` | Modèle absent ou invalide |
| `Idle` | `Listening` | Appui sur le raccourci (après debounce) |
| `Listening` | `Speaking` | VAD détecte le début de parole |
| `Listening` | `Idle` | Raccourci (annulation), `Échap`, ou timeout §4.4 |
| `Speaking` | `Speaking` | Fin de segment VAD — silence ≥ `SilenceDurationMs` **ou** segment atteignant `MaxSpeechDuration` — avec poursuite de session (§5.6) |
| `Speaking` | `Processing` | Raccourci, silence continu ≥ `AutoStopSilenceMs` (si l'arrêt automatique est activé), ou `MaxSessionDuration` |
| `Speaking` | `Idle` | `Échap` (annulation, audio jeté) |
| `Processing` | `Injecting` | Décodage final terminé, texte non vide |
| `Processing` | `Idle` | Décodage final terminé, texte vide |
| `Injecting` | `Idle` | Injection terminée |
| `*` | `Error` | Exception non gérée dans le pipeline |
| `Error` | `Idle` | Après 3 secondes |

Toute transition lève un événement `StateChanged` consommé par `BadgeWindow` et par l'icône de notification. Les transitions doivent être sérialisées sur un seul thread (utiliser un `SynchronizationContext` ou un verrou) pour éviter les états incohérents.

### 4.4 Hiérarchie des limites de durée

> **Correction v1.1** : la v1.0 comportait trois valeurs de timeout sans hiérarchie explicite, ce qui rendait leur interaction ambiguë.
>
> **Correction v1.2 — silence à deux niveaux.** La v1.1 faisait du silence de `SilenceDurationMs` (400 ms) la fin de la dictée, ce qui contredisait le critère d'acceptation 20 (une dictée de 45 s en une seule injection) et coupait la dictée à la moindre pause de réflexion. Désormais un silence de `SilenceDurationMs` **clôt un segment** — décodé et accumulé, la session continue (§5.6) — et seul un silence prolongé de `AutoStopSilenceMs` **termine la session**. C'est le comportement « mains libres » de Superwhisper. L'arrêt par raccourci reste disponible à tout moment et est immédiat.

Cinq limites distinctes :

| Limite | Valeur | Portée | Comportement au dépassement |
|---|---|---|---|
| `SilenceDurationMs` | 400 ms (configurable 200–1500) | Pause pendant la parole (= `MinSilenceDuration` du VAD) | Segment clos, décodé et accumulé, **la session continue** (§5.6) |
| `AutoStopSilenceMs` | 2 000 ms (configurable 1000–5000, désactivable) | Silence continu depuis la dernière parole, état `Speaking` | Fin de session : décodage final, injection du texte accumulé |
| `InitialSilenceTimeoutMs` | 15 000 ms | État `Listening` uniquement — silence avant la première parole | Retour à `Idle`, badge « Aucune parole détectée » |
| `MaxSpeechDuration` | 30 s | Un segment VAD continu | Segment clos, **la session continue** (§5.6) |
| `MaxSessionDuration` | 55 s | Session complète, tous segments confondus | Arrêt forcé, transcription de ce qui existe, badge « Dictée trop longue » |

`MaxSessionDuration` est volontairement inférieur à la capacité de l'anneau (60 s, §5.3) pour garantir qu'aucun échantillon n'est écrasé avant décodage.

Contraintes de cohérence : `AutoStopSilenceMs` doit rester strictement supérieur à `SilenceDurationMs` (l'UI l'impose). Si l'arrêt automatique est désactivé, seuls le raccourci, `Échap` et `MaxSessionDuration` terminent la session.

---

## 5. Pipeline audio et transcription

### 5.1 Gestion des périphériques audio

> **Ajout v1.1** : cette section n'existait pas en v1.0, qui se contentait de mentionner une liste déroulante.

#### 5.1.1 Modèle de données

```csharp
public sealed record AudioDeviceInfo(
    string  Id,            // MMDevice.ID — identifiant WASAPI
    string  FriendlyName,  // « Microphone (Realtek Audio) »
    bool    IsDefault,
    bool    IsAvailable);
```

#### 5.1.2 Énumération

Via `MMDeviceEnumerator` de NAudio, filtré sur `DataFlow.Capture` et `DeviceState.Active`.

La liste présentée à l'utilisateur comporte **toujours** une première entrée « Périphérique par défaut de Windows » (valeur `deviceId = null`), suivie des périphériques nommés.

#### 5.1.3 Persistance résiliente

**Les identifiants WASAPI ne sont pas stables** — ils peuvent changer après une mise à jour de pilote ou un changement de port USB. La configuration stocke donc **deux** champs :

```json
"audio": {
  "deviceId": "{0.0.1.00000000}.{a1b2c3d4-...}",
  "deviceName": "Microphone (Blue Yeti)",
  "silenceDurationMs": 400
}
```

Résolution au démarrage, dans cet ordre :

1. `deviceId` est `null` → utiliser le périphérique par défaut Windows, activer le suivi (§5.1.4)
2. `deviceId` résout vers un périphérique actif → l'utiliser
3. `deviceId` ne résout pas, mais `deviceName` correspond exactement à un périphérique actif → l'utiliser et **mettre à jour `deviceId`** dans les paramètres
4. Aucune correspondance → basculer sur le défaut, notifier l'utilisateur (« Micro *nom* introuvable, utilisation du périphérique par défaut »), **ne pas écraser** la configuration sauvegardée

Le point 4 est important : si l'utilisateur rebranche son micro plus tard, la configuration doit encore le désigner.

#### 5.1.4 Suivi du périphérique par défaut

Quand `deviceId` est `null`, l'application suit les changements de périphérique par défaut de Windows. Implémenté via `IMMNotificationClient` (exposé par NAudio sous `MMDeviceEnumerator.RegisterEndpointNotificationCallback`) :

- `OnDefaultDeviceChanged` avec `DataFlow.Capture` et `Role.Console` → recréer la capture

> **Correction v1.2** : la v1.1 filtrait sur `Role.Communications`. Or le « périphérique d'entrée par défaut » que l'utilisateur choisit dans les Paramètres son de Windows correspond au rôle `Console`/`Multimedia` ; `Communications` est un réglage distinct (« périphérique de communication par défaut ») qui peut désigner un autre micro. La résolution du périphérique par défaut utilise le même rôle : `GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console)`. Filtrer sur un seul rôle sert aussi de déduplication : Windows notifie une fois par rôle lors d'un changement global.

Si `deviceId` est explicite, aucun suivi n'est effectué : le choix de l'utilisateur prime.

#### 5.1.5 Branchement et débranchement à chaud

`IMMNotificationClient` notifie également `OnDeviceAdded`, `OnDeviceRemoved` et `OnDeviceStateChanged`. Comportement requis :

| Événement | État `Idle` | États `Listening` / `Speaking` |
|---|---|---|
| Périphérique ajouté | Rafraîchir la liste dans les paramètres si ouverts | Rafraîchir la liste, ne pas interrompre |
| Périphérique actif retiré | Basculer sur le défaut, notifier | **Arrêter proprement**, transcrire l'audio déjà capturé, notifier |
| Périphérique inactif retiré | Rafraîchir la liste | Rafraîchir la liste |

Les callbacks `IMMNotificationClient` arrivent sur un thread COM arbitraire. **Toute action sur l'UI doit être marshalée** via `Dispatcher.BeginInvoke`.

#### 5.1.6 Changement de périphérique par l'utilisateur

Depuis la fenêtre de paramètres, à chaud :

- En état `Idle` : la nouvelle sélection est appliquée immédiatement et persistée
- En états `Listening` / `Speaking` : la liste déroulante est **désactivée** avec l'info-bulle « Terminez la dictée en cours pour changer de micro »

Changer de périphérique ne nécessite jamais de redémarrer l'application.

#### 5.1.7 Test du micro

Bouton « Tester » dans les paramètres : ouvre une capture temporaire sur le périphérique sélectionné pendant 5 secondes et affiche un vumètre. N'utilise ni le VAD ni le reconnaisseur. S'arrête automatiquement, ou à la fermeture de la fenêtre, ou si une dictée est déclenchée.

#### 5.1.8 Reprise après veille

> **Ajout v1.1** : cas non couvert en v1.0.

À la sortie de veille prolongée, les périphériques WASAPI sont fréquemment invalidés. Sans traitement, la première dictée après réveil échoue silencieusement.

`PowerMonitor` écoute la reprise du système. À la réception de `PBT_APMRESUMEAUTOMATIC` ou `PBT_APMRESUMESUSPEND` : attendre 2 secondes (le temps que les pilotes se réinitialisent), puis réénumérer les périphériques et recréer la capture si nécessaire.

> **Correction v1.2** : la v1.1 proposait d'écouter `WM_POWERBROADCAST` « sur la fenêtre message-only ». C'était inopérant : une fenêtre `HWND_MESSAGE` **ne reçoit pas les messages diffusés** (broadcasts), et `WM_POWERBROADCAST` en est un. La reprise après veille aurait silencieusement cessé de fonctionner.

Implémentation retenue, toujours sans WinForms ni `SystemEvents` :

1. Au démarrage, appeler `RegisterSuspendResumeNotification(hwnd, DEVICE_NOTIFY_WINDOW_HANDLE)` sur la fenêtre message-only. Cet enregistrement force la **livraison ciblée** de `WM_POWERBROADCAST` (`PBT_APMSUSPEND`, `PBT_APMRESUMEAUTOMATIC`, `PBT_APMRESUMESUSPEND`) au handle fourni, y compris pour une fenêtre message-only.
2. `UnregisterSuspendResumeNotification` à la sortie de l'application.
3. Si l'enregistrement échoue (retour `NULL`, journaliser l'erreur), repli : traiter `WM_POWERBROADCAST` sur le HWND de `BadgeWindow`, fenêtre top-level qui reçoit les broadcasts même masquée.

### 5.2 Capture audio

```csharp
var capture = new WasapiCapture(device)
{
    ShareMode = AudioClientShareMode.Shared
};
```

**Le mode partagé est impératif** : le mode exclusif prendrait le contrôle du périphérique et couperait le son des autres applications.

Le format natif du périphérique est presque toujours 44,1 kHz ou 48 kHz stéréo. Traitement requis :

1. **Conversion en mono par moyenne des canaux** — ne jamais prendre le seul canal gauche, ce qui perdrait la moitié du signal sur un micro stéréo
2. **Rééchantillonnage en 16 000 Hz** via `MediaFoundationResampler` (qualité 60) ou `WdlResamplingSampleProvider`
3. **Conversion en `float[]`** normalisé dans l'intervalle `[-1.0, 1.0]`
4. **Contrôle automatique de gain** — ajout v1.2 (test terrain) : le micro-réseau du portable de test sortait un signal à 1-3 % de l'amplitude utile (RMS ≈ 0,01) ; le VAD ratait la parole et le modèle recevait un chuchotement halluciné en anglais. Gain par bloc suivant l'enveloppe de crête : cible 0,4 de crête, borné à ×15, montée progressive (~0,4 s), descente rapide, gelé sous le plancher de bruit (0,006) pour ne pas amplifier le silence, écrêtage doux à ±1. Le gain persiste entre les sessions. Le RMS affiché (vumètre, journaux) est mesuré **après** le gain.

Le buffer de capture est dimensionné à **32 ms** pour garantir une granularité fine côté VAD.

### 5.3 Anneau circulaire

Buffer circulaire de `float`, capacité **60 secondes** à 16 kHz = 960 000 échantillons (3,84 Mo).

Accès protégé par un `lock` : le thread de capture WASAPI écrit, les threads de décodage lisent. Les lectures se font par copie vers un tableau local avant décodage, jamais par référence directe sur l'anneau.

`MaxSessionDuration` (55 s) garantit qu'aucun échantillon n'est écrasé avant d'avoir été décodé.

### 5.4 Détection d'activité vocale

```csharp
var vadConfig = new VadModelConfig();
vadConfig.SileroVad.Model              = sileroVadPath;
vadConfig.SileroVad.Threshold          = 0.4f;   // 0,5 en v1.1 — voir note
vadConfig.SileroVad.MinSilenceDuration = settings.SilenceDurationMs / 1000.0f;
vadConfig.SileroVad.MinSpeechDuration  = 0.25f;
vadConfig.SileroVad.MaxSpeechDuration  = 30.0f;
vadConfig.SileroVad.WindowSize         = 512;
vadConfig.SampleRate                   = 16000;
vadConfig.NumThreads                   = 1;

var vad = new VoiceActivityDetector(vadConfig, bufferSizeInSeconds: 60.0f);
```

> **Correction v1.2 (test terrain)** : au seuil de 0,5, le micro-réseau d'un portable de test passait sous le seuil de détection et la parole était ignorée. Seuil abaissé à **0,4**. Le journal consigne le RMS maximal de chaque session pour diagnostiquer les niveaux faibles (< 0,01 : micro muet ou quasi muet ; parole normale : 0,02 à 0,3).

Le VAD est alimenté par blocs de **exactement 512 échantillons** (32 ms à 16 kHz), taille de fenêtre attendue par Silero. **Ne jamais lui passer des blocs de taille différente** : le comportement devient erratique.

Un accumulateur en amont garantit cette taille : les blocs WASAPI de 32 ms produisent 512 échantillons après rééchantillonnage, mais les arrondis peuvent créer des écarts de quelques échantillons. Bufferiser et découper strictement.

Consommation des segments (API C# sherpa-onnx) :

```csharp
vad.AcceptWaveform(chunk512);              // exactement 512 échantillons
bool speech = vad.IsSpeechDetected();      // pour la transition Listening → Speaking
while (!vad.IsEmpty())                     // segments clos disponibles
{
    SpeechSegment segment = vad.Front();   // segment.Samples : float[]
    vad.Pop();
    // → décodage final du segment + accumulation (§5.6)
}
```

À la fin de session (raccourci, arrêt automatique ou `MaxSessionDuration`), appeler `vad.Flush()` pour forcer la clôture du segment en cours, puis vider la file comme ci-dessus.

Rappel de la sémantique (§4.4) : `MinSilenceDuration` (= `SilenceDurationMs`) clôt un **segment** ; la fin de **session** obéit à `AutoStopSilenceMs`, mesurée depuis le dernier bloc où le VAD détectait de la parole.

### 5.5 Pseudo-streaming

C'est le cœur de l'expérience utilisateur. Deux boucles en parallèle, sur **deux instances distinctes** de `OfflineRecognizer`.

#### 5.5.1 Boucle A — décodages partiels (affichage seulement)

Timer déclenché toutes les `PartialIntervalMs` (défaut 400 ms) pendant l'état `Speaking`. À chaque tick :

1. Copier le contenu de l'anneau depuis le début du segment courant
2. Décoder via le reconnaisseur **partiel**
3. Envoyer le texte au badge, affiché en **gris atténué**

**Garde-fou de durée — obligatoire.** Le coût du décodage croît linéairement avec la longueur du buffer. Sans dégradation, la boucle partielle sature le CPU sur les longues dictées et retarde le décodage final.

| Durée de parole écoulée | Intervalle des partiels |
|---|---|
| 0 – 12 s | `PartialIntervalMs` (400 ms) |
| 12 – 25 s | 1 000 ms |
| > 25 s | Partiels désactivés |

Cette dégradation est **silencieuse** : aucun message à l'utilisateur.

**Non-réentrance.** Si un décodage partiel est encore en cours quand le timer se redéclenche, le tick est **ignoré** — jamais mis en file d'attente. Utiliser un `Interlocked.CompareExchange` sur un drapeau plutôt qu'un verrou bloquant.

**Priorité de thread.** Le thread des partiels tourne en `ThreadPriority.BelowNormal` pour ne jamais concurrencer le décodage final.

#### 5.5.2 Boucle B — décodage final (source de vérité)

Déclenché par la fin de segment VAD ou par l'appui sur le raccourci. Décode le segment complet via le reconnaisseur **final**, sur un thread dédié en priorité normale. Ce résultat écrase le texte provisoire et devient le texte injecté.

Au démarrage du décodage final, la boucle partielle est **immédiatement arrêtée** pour libérer le CPU.

#### 5.5.3 Deux instances — justification et coût

Une instance sherpa-onnx n'est pas conçue pour des appels concurrents, et le décodage final ne doit jamais attendre qu'un partiel se termine.

**Coût mémoire** : deux instances Parakeet int8 résidentes représentent **1,1 à 1,4 Go**. C'est le compromis assumé pour la réactivité. Les cibles de §13.2 sont ajustées en conséquence.

> **Correction v1.1** : la v1.0 imposait deux instances tout en annonçant une empreinte inférieure à 800 Mo, ce qui était faux d'un facteur ~1,7.

**Option de repli** — si l'empreinte pose problème sur une machine à 8 Go de RAM, un paramètre `LowMemoryMode` (défaut désactivé) désactive les décodages partiels et n'instancie qu'un seul reconnaisseur. L'application reste pleinement fonctionnelle, sans l'affichage progressif.

### 5.6 Segments multiples dans une session

> **Ajout v1.1** : comportement non défini en v1.0.
>
> **Révision v1.2** : un segment se clôt désormais aussi sur une pause de `SilenceDurationMs` (§4.4), pas seulement sur `MaxSpeechDuration`. La session continue dans les deux cas.

Le VAD clôt un segment dans deux cas : pause de `SilenceDurationMs` (400 ms), ou parole continue atteignant `MaxSpeechDuration` (30 s). Dans les deux cas, la session **ne s'arrête pas**.

Comportement requis :

1. Chaque segment clos est décodé par le reconnaisseur **final** et son texte est ajouté à un **accumulateur de session**. Les décodages de segments clos sont **sérialisés** sur le thread du décodage final (file FIFO), jamais concurrents.
2. L'état reste `Speaking`, la capture continue
3. Le badge affiche le texte accumulé (blanc), suivi du provisoire du segment en cours (gris)
4. À la fin de la session (raccourci, arrêt automatique ou `MaxSessionDuration`), la file est drainée, le segment encore ouvert est clos via `vad.Flush()` et décodé, puis tous les textes sont **concaténés avec un espace** et injectés **en une seule fois**
5. `Échap` jette l'audio **et** l'accumulateur : rien n'est injecté

Sans ce mécanisme, une dictée longue produirait plusieurs collages distincts au milieu de la phrase de l'utilisateur.

Bénéfice de latence : les segments antérieurs étant décodés pendant que la session se poursuit, l'arrêt ne paie que le décodage du dernier segment.

> **Révision v1.2 (test terrain du 22/07/2026)** — deux défauts observés avec la concaténation pure :
> le modèle, décodant chaque segment isolément, ponctue chaque fragment comme une phrase
> (« Le nouveau. Repertoire. ») et perd les mots courts en début de segment (« dans » rogné
> par la latence de détection du VAD). Deux correctifs :
>
> 1. **Rembourrage des segments** : chaque segment décodé est extrait de l'audio de session
>    avec 250 ms en amont et 150 ms en aval de ses bornes VAD.
> 2. **Redécodage intégral en fin de session** : si la portion parlée fait au plus **20 s**,
>    l'audio complet (depuis 0,5 s avant la première parole) est redécodé **en une seule passe**
>    et ce texte remplace la concaténation — ponctuation cohérente, aucune frontière.
>    Au-delà de 20 s, la concaténation (rembourrée) est conservée pour tenir la latence.
>
> L'audio de session (≤ 56 s, ~3,6 Mo) reste exclusivement en mémoire et est effacé à chaque
> fin de session, conformément au §10.2.

### 5.7 Configuration des reconnaisseurs

```csharp
static OfflineRecognizer CreateRecognizer(ModelPaths paths, int numThreads)
{
    var config = new OfflineRecognizerConfig();
    config.ModelConfig.Transducer.Encoder = paths.Encoder;
    config.ModelConfig.Transducer.Decoder = paths.Decoder;
    config.ModelConfig.Transducer.Joiner  = paths.Joiner;
    config.ModelConfig.Tokens             = paths.Tokens;
    config.ModelConfig.ModelType          = "nemo_transducer";
    config.ModelConfig.NumThreads         = numThreads;
    config.ModelConfig.Provider           = "cpu";
    config.ModelConfig.Debug              = 0;
    config.DecodingMethod                 = "greedy_search";
    return new OfflineRecognizer(config);
}
```

**Répartition des threads** — les deux instances ne doivent pas demander le même nombre de threads.

> **Correction v1.1** : la v1.0 appliquait `NumThreads` identiquement aux deux instances, saturant tous les cœurs lors d'un chevauchement.

```csharp
int cores       = Environment.ProcessorCount;
int finalThreads   = Math.Clamp(cores / 2, 1, 8);   // configurable
int partialThreads = Math.Clamp(cores / 4, 1, 2);   // plafonné à 2
```

Décodage d'un buffer :

```csharp
using var stream = recognizer.CreateStream();
stream.AcceptWaveform(16000, samples);
recognizer.Decode(stream);
string text = stream.Result.Text;
```

### 5.8 Chargement du modèle

Le modèle est chargé **une seule fois au démarrage**, sur un thread d'arrière-plan, et **reste résident** pendant toute la durée de vie de l'application. Le chargement prend 2 à 5 secondes par instance ; le recharger à chaque dictée détruirait l'expérience.

Les deux instances sont créées **séquentiellement**, pas en parallèle : deux chargements simultanés provoquent un pic mémoire et une contention disque inutiles.

Pendant l'état `Loading`, l'icône de notification affiche « Chargement du modèle… » et le raccourci est inopérant — avec un retour visuel (info-bulle) si l'utilisateur l'active.

**Premier lancement (§3.2, §3.4).** Si la validation §3.5 échoue au démarrage parce que le modèle n'a jamais été téléchargé (installeur léger), l'application lance d'abord le téléchargement du modèle (écran dédié), puis enchaîne sur le chargement décrit ici. L'état reste `Loading` pendant toute l'opération.

---

## 6. Raccourci clavier global

### 6.1 Comportement

- **Deux touches** : un modificateur + une touche normale
- **Mode bascule** : premier appui = démarrer, second appui = arrêter et transcrire
- **Défaut : `Ctrl + ²`** (code virtuel `0xDE`, `VK_OEM_7` sur AZERTY français)

**Justification du défaut** : la touche `²` n'est utilisée par pratiquement aucune application, elle est immédiatement accessible de la main gauche, et ne présente aucun conflit connu. `Ctrl + Espace` est explicitement rejeté comme défaut : capturé par le sélecteur de méthode de saisie Windows et par l'autocomplétion de Visual Studio et VS Code.

Sur clavier QWERTY (détecté via `GetKeyboardLayout`), le défaut est `Ctrl + ù` (backtick, `0xC0`).

### 6.2 Implémentation

```csharp
[DllImport("user32.dll", SetLastError = true)]
static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

[DllImport("user32.dll", SetLastError = true)]
static extern bool UnregisterHotKey(IntPtr hWnd, int id);

const uint MOD_ALT      = 0x0001;
const uint MOD_CONTROL  = 0x0002;
const uint MOD_SHIFT    = 0x0004;
const uint MOD_WIN      = 0x0008;
const uint MOD_NOREPEAT = 0x4000;

const int WM_HOTKEY = 0x0312;
const int HOTKEY_ID = 0xA001;
```

**`MOD_NOREPEAT` est obligatoire.** Sans ce drapeau, maintenir la combinaison une demi-seconde génère une rafale de `WM_HOTKEY`.

Le message est capté par un `HwndSourceHook` attaché à une **fenêtre message-only** créée au démarrage (`HWND_MESSAGE`), et non à `BadgeWindow` qui peut être masquée.

### 6.3 Debounce

> **Ajout v1.1** : `MOD_NOREPEAT` empêche la répétition sur maintien, mais pas le double-appui rapide. Deux `WM_HOTKEY` à 80 ms d'intervalle produisaient `Idle → Listening → Processing` avec zéro échantillon audio.

Tout `WM_HOTKEY` arrivant moins de **250 ms** après le précédent est ignoré :

```csharp
private long _lastHotkeyTicks;

private bool AcceptHotkey()
{
    long now = Environment.TickCount64;
    if (now - _lastHotkeyTicks < 250) return false;
    _lastHotkeyTicks = now;
    return true;
}
```

### 6.4 Gestion des conflits

Si `RegisterHotKey` renvoie `false` :

1. Restaurer immédiatement le raccourci précédent
2. Afficher : « Ce raccourci est déjà utilisé par une autre application. Choisissez-en un autre. »
3. Ne **jamais** échouer silencieusement

Au démarrage, si le raccourci enregistré ne peut être pris : notification + ouverture des paramètres sur l'onglet Général.

### 6.5 Contrôle de capture de raccourci

`HotkeyRecorder` doit :

- Capturer sur `PreviewKeyDown` avec `e.Handled = true`
- Résoudre `Key.System` en `e.SystemKey` (nécessaire pour les combinaisons avec Alt)
- **Ignorer les modificateurs seuls** (`LeftCtrl`, `RightCtrl`, `LeftAlt`, `RightAlt`, `LWin`, `RWin`, `LeftShift`, `RightShift`)
- Refuser une combinaison sans modificateur : « Ajoutez un modificateur (Ctrl, Alt ou Win). »
- Tester l'enregistrement **avant** de sauvegarder
- Afficher la combinaison lisiblement (« Ctrl + ² »)

### 6.6 Annulation par Échap

Pendant `Listening` et `Speaking`, la touche **`Échap`** annule : audio jeté, aucun texte injecté, retour à `Idle`.

`Échap` ne peut pas être enregistrée via `RegisterHotKey`. Elle est captée par un hook `WH_KEYBOARD_LL` **installé uniquement pendant la capture** et retiré dès le retour à `Idle`.

Contraintes du hook :
- Toujours appeler `CallNextHookEx` — ne jamais consommer l'événement
- Le callback doit retourner en moins de 300 ms, sinon Windows désinstalle le hook silencieusement. Ne faire qu'un `PostMessage` vers la fenêtre message-only, jamais de traitement direct.
- Conserver une référence forte au délégué (`GCHandle` ou champ statique), sinon le GC le collecte et le hook plante

---

## 7. Badge flottant

### 7.1 Propriétés de la fenêtre

```xml
<Window x:Class="VoxLocal.UI.BadgeWindow"
        WindowStyle="None"
        AllowsTransparency="True"
        Background="Transparent"
        Topmost="True"
        ShowInTaskbar="False"
        ShowActivated="False"
        Focusable="False"
        ResizeMode="NoResize"
        SizeToContent="Width"
        Height="52"
        MinWidth="140"
        MaxWidth="520">
```

### 7.2 Ne jamais voler le focus — impératif absolu

Point le plus critique de l'interface. Si le badge prend le focus, l'injection de texte atterrit dans le badge au lieu de l'application cible.

Trois mesures **cumulatives** :

**a)** Styles étendus dans `OnSourceInitialized` :

```csharp
protected override void OnSourceInitialized(EventArgs e)
{
    base.OnSourceInitialized(e);
    var hwnd = new WindowInteropHelper(this).Handle;
    int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
    SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
}

const int GWL_EXSTYLE      = -20;
const int WS_EX_NOACTIVATE = 0x08000000;
const int WS_EX_TOOLWINDOW = 0x00000080;
```

**b)** `Focusable="False"` sur la fenêtre **et sur tous ses éléments enfants**.

**c)** `ShowActivated="False"`, et ne jamais appeler `Activate()` ni `Focus()`.

`WS_EX_TOOLWINDOW` retire également le badge de l'alternateur Alt+Tab.

### 7.3 Déplacement

```csharp
private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
{
    if (e.ButtonState != MouseButtonState.Pressed) return;
    try { DragMove(); }
    catch (InvalidOperationException) { /* bouton relâché pendant l'appel */ }
}
```

Après déplacement, `Left` et `Top` sont persistés (avec un délai de 500 ms pour éviter d'écrire à chaque pixel).

### 7.4 Restauration de position

> **Correction v1.1** : la v1.0 utilisait `System.Windows.Forms.Screen` et `System.Drawing.Rectangle`, indisponibles dans un projet WPF pur. Le code ne compilait pas.

Validation par P/Invoke, sans dépendance WinForms :

```csharp
[DllImport("user32.dll")]
static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip,
    MonitorEnumProc lpfnEnum, IntPtr dwData);

delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc,
    ref RECT lprcMonitor, IntPtr dwData);

[StructLayout(LayoutKind.Sequential)]
struct RECT { public int Left, Top, Right, Bottom; }

static List<RECT> GetMonitorRects()
{
    var rects = new List<RECT>();
    EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
        (IntPtr h, IntPtr dc, ref RECT r, IntPtr d) => { rects.Add(r); return true; },
        IntPtr.Zero);
    return rects;
}

static bool IsVisible(double left, double top, double w, double h)
{
    foreach (var m in GetMonitorRects())
        if (left < m.Right && left + w > m.Left &&
            top  < m.Bottom && top + h > m.Top) return true;
    return false;
}
```

Si le badge se retrouverait hors de tout écran (moniteur débranché, résolution changée), il est repositionné au centre bas de l'écran principal.

Position par défaut au premier lancement : centré horizontalement, 120 px au-dessus du bas de l'écran principal.

### 7.5 États visuels

| État | Pastille | Animation | Texte |
|---|---|---|---|
| `Loading` | Bleu `#3B82F6` | pulsation lente | Badge masqué (info-bulle sur l'icône) |
| `Idle` | — | — | Badge masqué |
| `Listening` | Ambre `#F59E0B` | pulsation d'opacité 1 s | « À l'écoute… » |
| `Speaking` | Rouge `#EF4444` | vumètre temps réel | Texte provisoire, gris `#9CA3AF` |
| `Processing` | Bleu `#3B82F6` | trois points animés | Dernier texte provisoire |
| `Injecting` | Vert `#22C55E` | — | Texte final, blanc |
| `Error` | Rouge `#DC2626` | — | Message d'erreur |

**Vumètre** — barre horizontale reflétant le niveau RMS des 100 dernières ms.

> **Correction v1.1** : la v1.0 spécifiait 20 Hz sur le thread UI sans contrainte de priorité, ce qui produisait des saccades précisément pendant le décodage.

Contraintes :
- Rafraîchissement **15 Hz** via `DispatcherTimer` en `DispatcherPriority.Background`
- Le calcul RMS s'effectue sur le thread audio ; l'UI ne lit qu'une valeur `volatile float`
- Aucune allocation dans la boucle de rendu
- Si l'état passe à `Processing`, le vumètre s'arrête immédiatement

**Transition provisoire → final** : opacité du gris au blanc sur 150 ms. Cette micro-animation donne la sensation de correction en direct.

### 7.6 Apparence

- Fond `#1F2937` à 92 % d'opacité, coins arrondis 26 px
- Ombre : `DropShadowEffect`, `BlurRadius="16"`, `ShadowDepth="2"`, `Opacity="0.35"`
- Police Segoe UI Variable, 13 px
- Marges internes : 16 px horizontal, 10 px vertical
- Texte tronqué à droite (`TextTrimming="CharacterEllipsis"`) au-delà de `MaxWidth`
- Fondu 120 ms à l'apparition, 250 ms à la disparition
- Après `Injecting`, reste visible 800 ms puis disparaît

### 7.7 Gestion du DPI

`PerMonitorV2` dans le manifeste. Gérer `DpiChanged` sur `BadgeWindow` : recalculer la position pour que le badge reste au même emplacement visuel lors du passage entre un écran 100 % et un écran 150 %.

### 7.8 Retour sonore

> **Ajout v1.2 (demande utilisateur, 23/07/2026).**

Deux sons courts (WAV PCM fournis par l'utilisateur, embarqués en ressources WPF dans l'exécutable) :

- `Assets\recording_sound.wav` — joué à l'**entrée en `Listening`** (l'enregistrement démarre : « vous pouvez parler »)
- `Assets\end_sound.wav` — joué à la **fin de l'enregistrement** : transitions `Listening`/`Speaking` → `Processing`, `Idle` ou `Error` (arrêt, annulation, timeout). Jamais sur les transitions internes (`Speaking → Speaking`) ni à la fin de l'injection.

Lecture asynchrone (`SoundPlayer`), jamais bloquante, échec silencieusement journalisé. Désactivable : Paramètres → Général → « Sons de début et de fin de dictée » (`behavior.soundFeedback`, défaut activé).

### 7.9 Bulles de notes — dictée sans champ de saisie

> **Ajout v1.3 (demande utilisateur, 24/07/2026).**

**Problème.** Une dictée déclenchée alors qu'aucun champ de saisie n'a le focus (bureau, Explorateur, PDF, déclenchement depuis l'icône) n'a nulle part où aller. Le comportement v1.2 — copie dans le presse-papiers + notification — perd la note dès la copie suivante et n'offre aucun geste pour la placer.

**Comportement retenu.** Le texte final apparaît dans une **bulle flottante** persistante, que l'utilisateur peut **glisser-déposer** dans n'importe quel champ, ou insérer d'un clic. Plusieurs dictées successives produisent **plusieurs bulles empilées** : la bulle est un artefact durable, pas un état transitoire.

La bulle est une fenêtre **distincte du badge** (`NoteBubbleWindow`). Le badge reste le HUD d'état lié à la machine à états (§7.5), mono-instance et éphémère ; les bulles sont N fenêtres porteuses de texte, sans lien avec l'état courant. Ne pas fusionner les deux : les cycles de vie sont opposés.

#### 7.9.1 Déclenchement

Une bulle est créée en fin de session, si `bubble.enabled`, quand le texte final n'a pas pu être inséré :

| Cas | Détecté par | v1.2 | v1.3 |
|---|---|---|---|
| Bureau / barre des tâches | `Win32.IsShellWindow` (§8.6, cas 3) | presse-papiers + notification | **bulle** |
| Fenêtre au premier plan sans champ de saisie | `FocusProbe` (§7.9.2) | Ctrl+V dans le vide | **bulle** |
| Cible disparue ou irrécupérable | `InjectionOutcome.TargetLost` (§8.6, cas 1) | presse-papiers + notification | **bulle** |

La copie dans le presse-papiers est **conservée** dans les trois cas (repli inchangé, non-régression) ; seule la notification est remplacée par la bulle.

> **Correction v1.3 (test terrain du 25/07/2026)** : une dictée qui ne produit **aucun texte** (parole détectée mais zéro caractère décodé) ne déclenchait alors plus rien du tout — ni bulle, ni notification, puisque la bulle avait remplacé cette dernière. L'utilisateur n'avait aucun moyen de distinguer « pas de bulle faute de texte » de « pas de bulle parce qu'un champ a été détecté », et a légitimement conclu à une panne. Toute session non annulée se terminant sur un texte vide et sans avis existant émet désormais **« Aucun texte n'a été transcrit. »**. Le silence n'est jamais une réponse acceptable. Le texte est de toute façon déjà dans l'historique — `HistoryService.Add` précède toujours la remise du texte (§4.2), une bulle fermée par erreur ne perd donc jamais rien.

#### 7.9.2 Détection du champ de saisie — `Core/FocusProbe.cs`

**Règle de conception, non négociable : en cas de doute, répondre « il y a un champ ».** Un faux négatif casse la fonction principale (dictée transcrite mais non insérée) ; un faux positif ne fait que reproduire le comportement v1.2. Le biais est donc systématiquement en faveur de l'injection.

Sonde par **UI Automation** (`System.Windows.Automation`, fourni par le runtime Windows Desktop — aucun paquet NuGet). `GetGUIThreadInfo`/`hwndCaret` a été **écarté** : WPF, Chromium et Electron ne créent pas de caret Win32, la sonde répondrait « pas de champ » sur Chrome et VS Code — exactement les cibles les plus fréquentes.

Élément testé : `AutomationElement.FocusedElement`.

> **Correction v1.3 (test terrain du 25/07/2026)** : la première rédaction posait deux règles fourre-tout — « `ControlType == Document` ⇒ vrai » et surtout « `TextPattern` présent ⇒ vrai ». Mesuré en usage réel : les applications Chromium/Electron exposent `TextPattern` sur à peu près n'importe quoi, y compris des `ControlType.Group`. Résultat observé dans le journal : la sonde ne répondait **jamais** « pas de champ », la bulle n'apparaissait donc jamais et la fonctionnalité était morte. Le biais de sécurité était si large qu'il annulait la fonction.
>
> La même rédaction affirmait qu'aucune propriété UIA fiable ne distingue un `Document` éditable (Word) d'un `Document` en lecture seule (page web). **C'est faux** : Chrome expose `ValuePattern` avec `IsReadOnly = true` sur le document d'une page. Mesures (25/07/2026) :
>
> | Cas | ControlType | ValuePattern | IsReadOnly | TextPattern |
> |---|---|---|---|---|
> | Bloc-notes (zone de texte) | Document | oui | faux | oui |
> | VS Code (champ de saisie) | Edit | oui | faux | oui |
> | Windows Terminal | Text | non | — | oui |
> | Calculatrice (bouton) | Text | non | — | non |
> | Chrome, corps de page | Document | oui | **vrai** | oui |

Table de décision retenue — **`ValuePattern` est le signal décisif, dans les deux sens** :

```
ValuePattern présent :
    IsReadOnly faux                          → vrai   (Bloc-notes, VS Code, toute zone de saisie,
                                                        liste déroulante éditable)
    IsReadOnly vrai                          → FAUX   (corps de page web — décisif, prime sur
                                                        le ControlType)
Sinon (aucun ValuePattern) :
    ControlType == Edit                      → vrai   (zones de texte n'exposant pas Value)
    ControlType ∈ {Document, Text} + TextPattern → vrai   (Word, Windows Terminal)
    sinon                                    → faux   (Group, Button, List, Pane, bureau…)
```

`TextPattern` n'est plus consulté que sur un `Document` ou un `Text` : sur un `Group`, il signifie « ce groupe contient du texte », jamais « on peut y taper ».

Le biais sûr **demeure sur les échecs** : timeout, exception ou élément indisponible ⇒ « il y a un champ ». Il ne s'applique plus à un verdict UIA obtenu et lisible.

Contraintes d'exécution :

- Lancée **au démarrage de la session**, pas à la fin : la sémantique est la même que celle de la fenêtre cible (§8.6 — l'état au moment du déclenchement fait foi).
- Exécutée sur un thread du pool (UIA client depuis un thread MTA), **jamais sur le thread UI** : un appel UIA peut bloquer plusieurs secondes sur une application qui ne répond pas.
- **Timeout 400 ms.** Dépassement, exception, ou élément indisponible → verdict « champ présent ». Une session dure au minimum ~1 s, le résultat est donc toujours disponible avant la fin.
- Le verdict journalisé (§10.3) porte le `ControlType`, **le nom du processus, l'état de `ValuePattern`/`TextPattern` et la règle qui a tranché** — sans quoi une application qui se déclare mal est indiagnosticable. Jamais de nom d'élément (il peut contenir du contenu utilisateur), jamais de texte transcrit.

**Limite connue et acceptée** : une application dont la zone éditable n'expose ni `ValuePattern` ni un `ControlType` textuel (contrôle entièrement personnalisé annoncé en `Custom` ou `Group`) sera vue comme « sans champ » et produira une bulle au lieu d'une injection. Le journal nomme alors le processus et la règle appliquée, ce qui permet de trancher sur pièce ; la porte de sortie immédiate reste le décochage de `bubble.enabled` (§7.9.7).

#### 7.9.3 Fenêtre `NoteBubbleWindow`

Mêmes propriétés que le badge (§7.1) et **mêmes trois mesures cumulatives contre le vol de focus (§7.2)** : `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`, `Focusable="False"` sur la fenêtre et tous ses enfants (boutons compris), `ShowActivated="False"`, aucun appel à `Activate()`/`Focus()`.

`WS_EX_NOACTIVATE` est ici doublement utile : cliquer sur une bulle ne change pas la fenêtre de premier plan. C'est ce qui rend « Insérer » (§7.9.5) trivial — au moment du clic, `GetForegroundWindow()` est encore l'application de l'utilisateur, focus intact dans son champ.

Apparence alignée sur le badge (§7.6) : fond `#1F2937`, coins arrondis 16 px, `DropShadowEffect`, Segoe UI Variable 13 px, largeur 300 px, texte sur 3 lignes maximum (`TextWrapping="Wrap"`, `TextTrimming="CharacterEllipsis"`), texte intégral en info-bulle.

Contenu, de gauche à droite : **poignée** `⠿` (déplacement), **texte** (source du glisser-déposer), puis **Insérer** / **Copier** / **✕**.

#### 7.9.4 Deux gestes de glissement, jamais ambigus

Le badge confond aujourd'hui « glisser » et « déplacer la fenêtre » (§7.3). Une bulle doit faire les deux ; l'arbitrage est **spatial**, jamais modal :

- **Glisser depuis la poignée `⠿`** → `DragMove()` : déplace la bulle. Elle devient alors **détachée** et sort de l'empilement automatique (§7.9.6) — le reflux ne doit jamais reprendre une bulle que l'utilisateur a placée lui-même.
- **Glisser depuis le texte** → `DragDrop.DoDragDrop` : sort le texte de l'application.

Le glisser-déposer est armé sur `MouseLeftButtonDown` et déclenché au-delà de `SystemParameters.MinimumHorizontal/VerticalDragDistance`, afin qu'un simple clic ne démarre pas un drag. `DataObject` alimenté en `UnicodeText` **et** `Text` (les applications anciennes ne demandent que `Text`), effet `Copy`.

Si `DoDragDrop` retourne `Copy` — le dépôt a réussi — la bulle se ferme (`bubble.closeAfterUse`). Retour `None` : rien ne s'est passé, la bulle reste.

> **Limite assumée** : le dépôt de texte n'est pas universel. Navigateurs, Word, VS Code et Slack l'acceptent ; Windows Terminal, certains contrôles personnalisés et quelques applications Electron l'ignorent silencieusement. C'est précisément pourquoi « Insérer » existe : `Ctrl+V`, lui, fonctionne partout. Les deux gestes sont proposés côte à côte, jamais l'un sans l'autre.

#### 7.9.5 Boutons

- **Insérer** — cible = `GetForegroundWindow()` au moment du clic (voir §7.9.3), rejetée si `IsShellWindow`. Réutilise `TextInjector.Inject` tel quel : la réactivation de cible, l'attente de relâchement des modificateurs et la préservation du presse-papiers (§8.2-§8.6) sont déjà éprouvées. Bulle fermée si l'injection réussit et `bubble.closeAfterUse`.
- **Copier** — `TextInjector.CopyToClipboard`. La bulle **reste ouverte** : copier n'est pas consommer.
- **✕** — ferme la bulle. Le texte reste dans l'historique.

#### 7.9.6 Empilement de plusieurs bulles — `UI/NoteBubbleManager.cs`

- Ancrage **en bas à droite** de `SystemParameters.WorkArea`, marge 16 px, écart 8 px entre bulles, la plus récente **en bas**.
- Position calculée uniquement pour les bulles **non détachées** ; recalcul (reflux) à chaque fermeture.
- Plafond `bubble.maxVisible` (défaut **5**, borné 1..12), appliqué au **nombre total** de bulles, détachées comprises. Au-delà, la bulle **non détachée la plus ancienne** est fermée automatiquement — à défaut (toutes détachées), la plus ancienne tout court. Son texte reste dans l'historique (§10.2) ; la fermeture est journalisée. Sans plafond, une série de dictées noierait l'écran de fenêtres `Topmost`.
- Toutes les bulles sont fermées à l'arrêt de l'application. Aucune persistance sur disque : l'historique joue déjà ce rôle.

#### 7.9.7 Réglages

Paramètres → onglet « Apparence » (§9.4, ex-« Badge »), groupe « Bulles de notes » :

- « Afficher une bulle quand aucun champ de saisie n'a le focus » (`bubble.enabled`, défaut **activé**)
- « Nombre maximum de bulles affichées » (`bubble.maxVisible`, défaut 5)
- « Fermer la bulle après insertion ou dépôt » (`bubble.closeAfterUse`, défaut **activé**)

Décocher `bubble.enabled` rétablit exactement le comportement v1.2 (presse-papiers + notification) — porte de sortie si la sonde §7.9.2 se trompait sur une application donnée.

---

### 7.10 Langage visuel « Liquid Glass »

> **Ajout v1.4 (26/07/2026).** Référence normative : `docs/liquid-glass-regles.md` (règles
> Apple iOS 26 → 27 transposées à WPF). Les commentaires du code citent ces règles par
> leur numéro (« règle 2.3 ») et les points ci-dessous par leur section (« §7.10.4 »).

#### 7.10.1 Où le verre a le droit d'exister

Deux couches, jamais mélangées (règle 1.1) :

| Couche | Éléments | Matériau |
|---|---|---|
| **Verre** | badge flottant (§7), bulles de notes (§7.9), backdrop des fenêtres | `GlassSurface` / DWM |
| **Contenu** | onglets, cartes, listes, champs, boutons | fills translucides (`SquircleBorder`) |

Trois interdits qui découlent des règles 1.2, 12.1 et 12.2 et qu'aucune évolution ne doit
lever : **jamais de verre sur du verre** (les boutons d'une bulle sont des fills), **jamais
de verre dans une zone qui défile**, **au plus une surface de matériau par fenêtre**.

> Écart assumé à la règle 12.1 (« 3 à 4 surfaces de verre par écran ») : le plafond de
> bulles est de 5 (§7.9.6). Ces surfaces sont statiques et n'invalident rien au repos ;
> le budget visé par la règle concerne des backdrops recalculés en continu.

#### 7.10.2 Jetons de couleur

`GlassTheme` écrit ~30 jetons `Glass.*` dans `Application.Resources` ; les styles ne les
consomment qu'en `DynamicResource`, si bien qu'un changement de thème système ou
d'accessibilité les réécrit **à chaud**. Le thème clair/sombre suit Windows.

> Écart assumé à la règle 3.2 (« les petits éléments basculent clair/sombre selon le
> contenu derrière ») : le badge et les bulles suivent le thème système, pas leur fond.
> Faire basculer une surface indépendamment obligerait à basculer aussi la couleur des
> textes et des contrôles qu'elle porte, alors que ceux-ci sont pilotés par des jetons
> globaux — le risque de texte illisible dépasse le gain.

#### 7.10.3 Géométrie

Coins **continus** obligatoires (règle cardinale n° 2) : `Squircle` génère une
approximation de superellipse (n = 4) par Béziers — extrémités à 1,5 × r du sommet,
points de contrôle à 0,091 × a, valeur dérivée et non tâtonnée. Un rayon ≥ la moitié du
petit côté produit une **capsule** (arcs exacts), forme distincte réservée aux actions
qui doivent ressortir (règle 6.5). Géométries figées et mises en cache par
(largeur, hauteur, rayon) au quart d'unité. `Border.CornerRadius` de WPF est **proscrit**
dans toute l'interface : il ne sait faire que des arcs de cercle.

#### 7.10.4 Le matériau (`GlassSurface`)

Couches, du fond vers la surface :

1. **fond échantillonné** (§7.10.8), net au centre — aucune déformation (règle 2.1) ;
2. **deux anneaux de réfraction** : le même fond redessiné agrandi (×1,12 et ×1,30) le
   long du bord, tracés comme des traits épais et non comme des géométries booléennes ;
3. **givre** : dégradé vertical de la teinte de base, minoritaire (~35 → 50 % au réglage
   par défaut) — c'est ce qui sépare une vitre d'un calque blanchâtre ;
4. **voile** blanc (règle 7), **brillance** diagonale permanente, **ombre interne** en pied ;
5. **teinte** éventuelle (règle 7.2), jamais un aplat opaque ;
6. **biseau** : trois anneaux d'alpha décroissant vers l'intérieur ;
7. **les deux bordures** (règle 2.3) : liseré externe sombre puis highlight interne
   diagonal — la lumière entre par le coin supérieur gauche et rebondit en bas à droite ;
8. **spéculaire** suivant le curseur et **lueur** au point de contact (règles 2.4 et 2.6).

L'ordre 2 → 3 est structurant : dessiner les anneaux **après** le givre affiche le décor
brut sur le bord, qui se lit comme un cadre sombre et non comme une déformation.

Densité (règle 3.1) : `Thin` pour le badge (petit, plus transparent), `Thick` pour les
bulles (plus épais, ombre plus profonde, réfraction plus marquée).

#### 7.10.5 Mouvement

`SpringEase` (oscillateur amorti) partout — réponse 0,35 s / amortissement 0,8 pour les
morphs, 0,15 / 0,55 pour l'appui (règle 10.2). Aucune animation linéaire ni ease-in-out.
L'apparition module la **réfraction** et l'échelle, pas l'opacité (règle 2.7) ; l'opacité
de fenêtre reste nécessaire — une fenêtre à couches n'existe pas à opacité nulle — mais
elle est expédiée en ~120 ms pendant que le biseau se forme sur 380 ms.

Les `Freezable` déclarés dans un `ControlTemplate` sont figés par WPF : animer un
`ScaleTransform` de template lève une exception. Le retour d'appui passe donc par
`PressEffect`, qui crée la transformation sur l'élément lui-même.

#### 7.10.6 Accessibilité et capacités

| Réglage Windows | Effet |
|---|---|
| `EnableTransparency` = 0 | surfaces opaques, pas de fond échantillonné, pas de backdrop DWM |
| `SystemParameters.HighContrast` | surfaces système opaques + bordure contrastée, **jamais contournable** |
| `ClientAreaAnimation` = false | ressorts amortis à ζ = 1, ondulation coupée |
| Tier de rendu < 1 | spéculaire et lueur coupés |

Le mode dégradé conserve **toute la signature optique** — biseau, double bordure,
brillance — et ne perd que la transparence (règle 11.7 : il doit être beau, pas cassé).

**Réglage propre à l'application** (`appearance.glassEffects`, §9.4) : `Auto` (défaut,
suit Windows), `Toujours` (conserve le verre malgré des effets de transparence coupés au
niveau système — cas fréquent sur les machines réglées pour les performances), `Jamais`.
Le contraste élevé reste prioritaire dans les trois cas.

#### 7.10.7 Backdrop des fenêtres classiques (niveau A)

Paramètres et téléchargement du modèle obtiennent un **vrai** flou par DWM :
`DWMWA_SYSTEMBACKDROP_TYPE` = `DWMSBT_TRANSIENTWINDOW` (Acrylic), plus coins arrondis et
barre de titre selon le thème. Acrylic et non Mica : **Mica ne floute que le fond
d'écran**, donc au-dessus d'autres fenêtres il ne se voit pas — une dalle grise uniforme.

Le fond WPF n'est rendu transparent **que si DWM a accepté** l'attribut ; sinon la fenêtre
serait un trou transparent inutilisable (Windows 10, RDP). Si la transparence est coupée
alors que le backdrop était actif, la fenêtre reprend un fond opaque.

#### 7.10.8 Fond échantillonné (niveau B) — badge et bulles

Le badge et les bulles sont des fenêtres à couches (`AllowsTransparency=True`), que DWM
**refuse** de flouter : le niveau A leur est inaccessible. `BackdropSampler` copie donc
le rectangle couvert par la surface (`StretchBlt` réduit ×6, ce qui est déjà un flou de
boîte), applique deux passes de flou et +70 % de saturation (règle 2.2) sur l'image
réduite — quelques milliers de pixels, de l'ordre de la milliseconde — et en tire la
luminance moyenne, qui module l'ombre portée (règle 2.5).

**La capture a lieu pendant que la fenêtre est affichée mais à opacité 0** : une fenêtre à
couches entièrement transparente ne contribue pas à l'écran, la copie est donc propre —
ni rétroaction, ni clignotement. Après un déplacement, la surface s'efface le temps d'une
image, rééchantillonne et se rematérialise.

**Confidentialité (§1.1).** La promesse de VoxLocal porte sur la voix et le texte : rien
ne sort de la machine, rien n'est écrit sur disque. Cette copie suit la même règle — elle
vit en mémoire le temps d'un affichage, se limite au rectangle de la fenêtre, n'est ni
persistée ni transmise, et n'existe pas si la transparence est désactivée.

#### 7.10.9 Le « liquide »

La silhouette **ondule** : chaque point est repoussé le long de sa normale par une somme
de deux sinusoïdes (3 et 2 lobes) dont les phases dérivent, si bien que le motif ne se
répète pas à l'œil. Amplitude sous 2 % du petit côté — au-delà, ce n'est plus du verre.

Le coût est un rendu à 30 Hz (plafond de la règle 12.4), donc l'ondulation est **rare par
construction** : onde amortie à l'apparition et au contact, entretenue seulement pendant
l'écoute et la parole (badge) ou pendant le survol. Une bulle posée sur le bureau
n'anime rien. Coupée en « mouvement réduit » (règle 11.5).

#### 7.10.10 Lisibilité — le point qui coûte le plus cher

C'est la contrainte qui gouverne tous les réglages du matériau, et le premier retour
utilisateur l'a confirmé : un verre réussi mais illisible est un échec.

**Trois leviers, dans cet ordre.**

1. **La graisse avant la couleur.** Le guide Apple est explicite : le texte posé sur un
   matériau monte d'un cran — Regular → **Medium** pour le petit texte, Regular → **Bold**
   pour les titres. Appliqué à tous les contrôles de `Theme.xaml` et aux textes du badge
   et des bulles. *Non appliqué* : l'ouverture du crénage, WPF n'exposant pas de
   letter-spacing sur `TextBlock`.
2. **Le givre piloté par le contraste** (`GlassSurface.RequiredFrost`). La part de givre
   nécessaire est **calculée** à partir de la luminance mesurée du fond échantillonné,
   pour que la surface reste assez loin de la couleur du texte. Le réglage d'opacité de
   l'utilisateur devient un **plancher**, jamais un plafond : la règle 11.1 n'est pas
   négociable, y compris contre une préférence.
3. **Des couleurs mesurées, pas choisies à l'œil.** `Glass.Text.Secondary` valait
   `#394453` — une valeur d'aspect parfaitement raisonnable, qui mesurait **4,00:1** sur
   la fenêtre de réglages au-dessus d'un fond d'écran sombre, donc sous le seuil. Ramenée
   à `#2A3341`, avec un scrim renforcé.

**Vérification** (capture d'écran réelle, ratio WCAG calculé sur les pixels, fond
d'écran chargé derrière) : bulle 17,8:1 · badge 13,9:1 · titres de section 12,3:1 ·
légendes secondaires ≥ 5:1. À refaire après toute retouche des jetons ou du givre —
l'œil se trompe systématiquement sur un fond flouté.

---

## 8. Injection du texte

### 8.1 Méthode : presse-papiers + Ctrl+V

Méthode la plus fiable. La saisie caractère par caractère via `SendInput` est lente sur les textes longs et échoue avec de nombreuses applications sur les caractères accentués — rédhibitoire en français.

### 8.2 Séquence

```
1. Mémoriser le contenu texte actuel du presse-papiers
2. Placer le texte transcrit dans le presse-papiers
3. Attendre 40 ms   (propagation du presse-papiers)
4. Envoyer Ctrl+V via SendInput
5. Attendre 120 ms  (traitement du collage par l'application cible)
6. Restaurer le contenu initial
```

### 8.3 Accès résilient au presse-papiers

Le presse-papiers est une ressource partagée dont l'accès échoue régulièrement (verrouillé par une autre application). Toute opération est encapsulée dans une boucle de réessai :

```csharp
static bool TryClipboard(Action action, int attempts = 5, int delayMs = 20)
{
    for (int i = 0; i < attempts; i++)
    {
        try { action(); return true; }
        catch (COMException) { Thread.Sleep(delayMs); }
        catch (ExternalException) { Thread.Sleep(delayMs); }
    }
    return false;
}
```

En cas d'échec définitif : afficher l'erreur sur le badge, conserver le texte dans l'historique, ne pas planter.

### 8.4 Préservation du presse-papiers

Ne restaurer que si le contenu initial était **du texte**. Le contenu binaire (images, fichiers) n'est pas restaurable de façon fiable.

> **Correction v1.2 (test terrain du 22/07/2026)** : la rédaction initiale renonçait à l'injection quand le presse-papiers contenait un contenu non textuel et que `PreserveClipboard` était actif. Résultat au premier essai réel : dictée transcrite mais rien d'inséré — la fonction principale semblait en panne parce qu'une image avait été copiée plus tôt. Comportement retenu : **l'injection a toujours lieu**. Le contenu non textuel est écrasé et une notification prévient qu'il n'a pas pu être préservé. `PreserveClipboard` ne gouverne que la restauration d'un contenu **textuel**.

**Gestionnaires de presse-papiers** — Ditto, Windows+V et équivalents captureront le texte injecté. C'est inhérent à la méthode ; à mentionner dans la documentation utilisateur.

### 8.5 Séquence SendInput

```csharp
const ushort VK_CONTROL = 0x11;
const ushort VK_V       = 0x56;
// Ordre strict : Ctrl↓, V↓, V↑, Ctrl↑
```

Utiliser la structure `INPUT` avec `KEYEVENTF_KEYUP` pour les relâchements. Ne pas utiliser `keybd_event`, obsolète.

**Nettoyage des modificateurs** — si l'utilisateur maintient encore une touche du raccourci au moment de l'injection, le collage peut être altéré. Avant d'envoyer Ctrl+V, vérifier via `GetAsyncKeyState` que Shift, Alt et Win ne sont pas enfoncés ; si c'est le cas, attendre jusqu'à 200 ms leur relâchement.

### 8.6 Cible de l'injection

Le texte est injecté dans la fenêtre qui avait le focus **au moment du déclenchement du raccourci**.

- Mémoriser `GetForegroundWindow()` à l'entrée dans `Listening`
- Avant injection, vérifier `IsWindow(hwnd)` **et** que la fenêtre est toujours au premier plan
- Si elle ne l'est plus : ne pas injecter, placer le texte dans le presse-papiers et l'historique, l'indiquer sur le badge (« Fenêtre cible perdue — texte copié »)

> **Correction v1.2 (test terrain du 22/07/2026)** : appliqué à la lettre, ce repli se déclenchait dès que l'utilisateur cliquait ailleurs pendant la dictée — premier réflexe naturel — et l'application semblait ne rien écrire. Comportement retenu :
>
> 1. Cible disparue (`IsWindow` faux) → repli « texte copié », inchangé.
> 2. Cible existante mais plus au premier plan → **la réactiver** : entrée synthétique neutre (levée de la restriction `SetForegroundWindow`), `ShowWindow(SW_RESTORE)` si minimisée, `SetForegroundWindow`, attendre 150 ms. Si elle n'est toujours pas au premier plan → repli « texte copié ».
> 3. Déclenchement depuis l'icône de notification : la fenêtre au premier plan est alors la barre des tâches (`Shell_TrayWnd` et variantes) — ce n'est pas une cible. Le texte est copié dans le presse-papiers avec la notification « aucune fenêtre cible ».

> **Ajout v1.3 (24/07/2026)** : quatrième cas — la fenêtre est une cible valide mais **aucun champ de saisie n'y a le focus** (Explorateur, PDF, lecteur multimédia). Détecté par `FocusProbe` (§7.9.2) au démarrage de la session, avec biais systématique en faveur de l'injection. La cible est alors annulée en amont (`IntPtr.Zero`), comme pour la barre des tâches. Dans ce cas et dans les cas 1 et 3, le texte est remis via une **bulle de notes** (§7.9) en plus de la copie presse-papiers.

**Applications élevées** — si l'application cible tourne en administrateur et pas VoxLocal, `SendInput` est bloqué par l'UIPI. Le texte reste disponible dans le presse-papiers et l'historique. À documenter.

---

## 9. Interface de paramètres

### 9.1 Accès

Clic droit sur l'icône de notification → « Paramètres ». Fenêtre normale (bordure, focusable, dans la barre des tâches). Contrairement au badge, cette fenêtre **peut** prendre le focus.

### 9.2 Onglet « Général »

- Raccourci d'activation (`HotkeyRecorder`)
- Démarrer avec Windows (clé `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`)
- **Périphérique d'entrée** — liste déroulante avec « Périphérique par défaut de Windows » en tête, rafraîchie automatiquement au branchement/débranchement (§5.1.5), désactivée pendant une dictée (§5.1.6)
- **Tester le micro** — vumètre 5 secondes (§5.1.7)

### 9.3 Onglet « Transcription »

- Durée de silence avant fin de segment — 200 à 1500 ms, défaut **400 ms**
  - Aide : « Une pause de cette durée termine une phrase, sans arrêter la dictée. »
- **Arrêt automatique après silence** (défaut activé) — mode mains libres (§4.4)
- Durée de silence avant arrêt automatique — 1000 à 5000 ms, défaut **2000 ms**, toujours supérieure à la durée de fin de segment (l'UI l'impose)
  - Aide : « Restez silencieux aussi longtemps et la dictée se termine toute seule. Le raccourci reste utilisable pour terminer immédiatement. »
- Intervalle des aperçus — 200 à 1000 ms, défaut **400 ms**
- Threads du décodage final — 1 à 8, défaut `ProcessorCount / 2`
- Afficher le texte provisoire (défaut activé)
- **Mode mémoire réduite** (défaut désactivé) — une seule instance, pas d'aperçus (§5.5.3)

### 9.4 Onglet « Apparence »

> **Renommé en v1.4** (ex-« Badge ») : l'onglet couvre désormais le matériau de toute
> l'interface, pas seulement le badge.

- **Effets de verre** — Automatique (défaut, suit Windows) / Toujours activés / Désactivés
  (§7.10.6). Un libellé sous la liste indique l'état effectif et, le cas échéant, que les
  effets de transparence sont coupés au niveau de Windows.
- Afficher le badge (défaut activé)
- Réinitialiser la position
- **Opacité du matériau** — 40 à 100 %, défaut **72 %** (règle 11.6). S'applique au badge
  et aux bulles ; à 100 % la surface devient dépolie et opaque.
- Taille du texte — Petite / Normale / Grande

> **Migration v1.4** (`settings.version` 1 → 2) : l'ancien défaut d'opacité (92 %) rendait
> le matériau quasi opaque, donc le verre invisible. Il est ramené à 72 % **uniquement**
> s'il vaut exactement l'ancien défaut — un réglage choisi par l'utilisateur est conservé.

**Groupe « Bulles de notes » (v1.3, §7.9.7)**

- Afficher une bulle quand aucun champ de saisie n'a le focus (défaut activé)
- Nombre maximum de bulles affichées — 1 à 12, défaut 5
- Fermer la bulle après insertion ou dépôt (défaut activé)

### 9.5 Onglet « Avancé »

- Préserver le presse-papiers (défaut activé)
- Dossier du modèle (lecture seule + bouton « Ouvrir »)
- Historique : nombre d'entrées (défaut 100), bouton « Effacer »
- **Retélécharger le modèle** — déclenche le téléchargeur de secours (§3.4)
- Ouvrir le dossier des journaux

### 9.6 Onglet « Vocabulaire »

> **Ajout v1.2 (23/07/2026)** — réponse pragmatique à la limite de code-switching du modèle (§3.1), tant que les hotwords sherpa-onnx restent inutilisables sur Parakeet v3 (issue k2-fsa/sherpa-onnx n°3267 : ~20 % d'hallucinations en `modified_beam_search`).

Dictionnaire personnel de remplacements, appliqué au **texte final uniquement** (jamais aux aperçus), juste avant l'historique et l'injection :

- Règles « mot entendu → mot voulu » (ex. « marge » → « merge »), mots ou expressions entiers, insensibles à la casse, majuscule initiale préservée
- Une seule règle par mot source ; ajout, remplacement et suppression immédiats
- Déterministe et sans coût mesurable ; le journal ne consigne que le **nombre** de remplacements
- Limite assumée : c'est du remplacement textuel — une règle « marge → merge » s'applique aussi au sens français de « marge ». L'utilisateur ne crée que les règles sans ambiguïté pour son propre usage.

---

## 10. Persistance

### 10.1 Fichier de paramètres

`%APPDATA%\VoxLocal\settings.json`

```json
{
  "version": 1,
  "hotkey": { "modifiers": 2, "virtualKey": 222, "display": "Ctrl + ²" },
  "audio": {
    "deviceId": null,
    "deviceName": null,
    "silenceDurationMs": 400
  },
  "transcription": {
    "partialIntervalMs": 400,
    "finalThreads": 4,
    "showPartialText": true,
    "lowMemoryMode": false,
    "autoStopEnabled": true,
    "autoStopSilenceMs": 2000
  },
  "badge": {
    "enabled": true,
    "left": 760.0,
    "top": 880.0,
    "opacity": 0.72,
    "textSize": "Normal"
  },
  "bubble": {
    "enabled": true,
    "maxVisible": 5,
    "closeAfterUse": true
  },
  "appearance": { "glassEffects": "Auto" },
  "behavior": { "startWithWindows": false, "preserveClipboard": true, "soundFeedback": true },
  "history": { "maxEntries": 100 },
  "vocabulary": { "rules": [ { "from": "marge", "to": "merge" } ] }
}
```

**Écriture atomique** : écrire dans un fichier temporaire puis `File.Replace`. Cas particulier de la première écriture : `File.Replace` exige que la destination existe déjà — si `settings.json` n'existe pas encore, utiliser `File.Move`. Un fichier corrompu ne doit **jamais** empêcher le démarrage — en cas d'échec de désérialisation, repartir des valeurs par défaut et renommer le fichier fautif en `.bak`.

Le champ `version` permet la migration des schémas futurs.

### 10.2 Historique

`%APPDATA%\VoxLocal\history.json` — N dernières transcriptions avec horodatage, texte et durée. Accessible via le menu de l'icône (« Historique récent » → 10 dernières, clic pour recopier).

**L'audio n'est jamais écrit sur disque.** Il reste exclusivement en mémoire et est libéré à la fin de chaque session. Engagement de confidentialité sans exception.

### 10.3 Journalisation

`%LOCALAPPDATA%\VoxLocal\logs\voxlocal-{yyyy-MM-dd}.log`

- Rotation : suppression des fichiers de plus de 7 jours au démarrage
- **Aucune donnée transcrite dans les journaux** — uniquement les transitions d'état, les erreurs et les métriques de durée
- Écriture asynchrone, non bloquante

---

## 11. Icône de zone de notification

### 11.1 États de l'icône

Grise au repos, bleue pendant le chargement, ambre à l'écoute, rouge pendant la parole, bleue pendant le traitement, rouge sombre en erreur.

> **Précision v1.2** : aucun fichier `.ico` n'est livré dans le dépôt. Les icônes d'état sont **générées à l'exécution** — pastille circulaire dessinée via **`System.Drawing`** (fourni transitivement par `H.NotifyIcon.Wpf`) et affectée à la propriété `Icon` du `TaskbarIcon`. **Ne pas passer par `IconSource`** : le convertisseur de H.NotifyIcon 2.1.3 n'accepte que des images adossées à une URI et rejette `RenderTargetBitmap` avec une `NotImplementedException` (constaté à l'implémentation). L'exécutable conserve l'icône par défaut en v1 ; un `.ico` dédié pourra être ajouté plus tard sans impact sur le code.

### 11.2 Menu contextuel

```
VoxLocal
─────────────────────
Démarrer la dictée        Ctrl + ²
─────────────────────
Historique récent         ▸
Paramètres…
─────────────────────
À propos
Quitter
```

Double-clic sur l'icône = déclencher une dictée.

---

## 12. Installeur

> **Section entièrement nouvelle en v1.1.**

### 12.1 Choix : Inno Setup, installeur léger (modèle téléchargé)

**Inno Setup 6.x** (gratuit, licence propre à l'usage commercial et personnel). Le modèle **n'est plus inclus** dans le setup : il est téléchargé au premier lancement (§3.2). Le setup ne contient que l'exécutable (~77 Mo).

> **Changement v1.2 (commercialisation).** Le choix initial « modèle embarqué » (fiabilité, aucun état intermédiaire) est abandonné au profit d'un installeur léger, prérequis de l'auto-update. **Migration planifiée** : Inno Setup sera à terme remplacé par **Velopack** pour les mises à jour silencieuses (`docs/PLAN-AUTOUPDATE.md`, Phase 2). Tant que Velopack n'est pas en place, Inno Setup reste l'installeur.

### 12.2 Script

```pascal
[Setup]
AppName=VoxLocal
AppVersion=1.0.0
AppPublisher=VoxLocal
DefaultDirName={autopf}\VoxLocal
DefaultGroupName=VoxLocal
UninstallDisplayIcon={app}\VoxLocal.exe
OutputBaseFilename=VoxLocal-Setup-1.0.0
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
DisableProgramGroupPage=yes
WizardStyle=modern

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Files]
Source: "..\bin\Release\net8.0-windows\win-x64\publish\VoxLocal.exe"; \
  DestDir: "{app}"; Flags: ignoreversion

; Le modèle n'est plus embarqué : téléchargé au premier lancement (§3.2, §3.4).

[Icons]
Name: "{group}\VoxLocal"; Filename: "{app}\VoxLocal.exe"
Name: "{group}\Désinstaller VoxLocal"; Filename: "{uninstallexe}"
Name: "{autodesktop}\VoxLocal"; Filename: "{app}\VoxLocal.exe"; \
  Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le Bureau"; \
  Flags: unchecked
Name: "startup"; Description: "Lancer VoxLocal au démarrage de Windows"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; \
  ValueType: string; ValueName: "VoxLocal"; \
  ValueData: """{app}\VoxLocal.exe"""; \
  Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\VoxLocal.exe"; \
  Description: "Lancer VoxLocal"; \
  Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\VoxLocal"
```

### 12.3 Vérification du Visual C++ Redistributable

ONNX Runtime nécessite VC++ 2015-2022 x64. Vérification en `[Code]` :

```pascal
function VCRedistInstalled: Boolean;
var
  Version: String;
begin
  Result := RegQueryStringValue(HKLM,
    'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64',
    'Version', Version);
end;

function InitializeSetup: Boolean;
begin
  Result := True;
  if not VCRedistInstalled then
    if MsgBox('Le composant Microsoft Visual C++ Redistributable est requis '
            + 'et ne semble pas installé.' + #13#10#13#10
            + 'Voulez-vous ouvrir la page de téléchargement ?',
            mbConfirmation, MB_YESNO) = IDYES then
    begin
      ShellExec('open',
        'https://aka.ms/vs/17/release/vc_redist.x64.exe',
        '', '', SW_SHOW, ewNoWait, ErrorCode);
      Result := False;
    end;
end;
```

### 12.4 Points de vigilance

- **`PrivilegesRequired=lowest`** — l'installation se fait par utilisateur, sans UAC. Cohérent avec `asInvoker` (§2.3) et avec le stockage du modèle dans `%LOCALAPPDATA%`.
- **Désinstallation** — `[UninstallDelete]` supprime le modèle et les données. Proposer une confirmation avant, le modèle représentant 650 Mo à retélécharger.
- **Compilation** — l'installeur ne contenant plus le modèle (~77 Mo d'exécutable seul), la compression `lzma2/max` est désormais rapide.
- **Mise à jour** — réinstaller le setup léger par-dessus met à jour l'exécutable ; le modèle déjà téléchargé dans `%LOCALAPPDATA%` est conservé. L'auto-update silencieux (Velopack) est décrit au §12.5.

### 12.5 Mises à jour automatiques (Velopack) — Phase 2

> **Ajout v1.2 (commercialisation).** Intégration de **Velopack** (paquet NuGet `Velopack` 1.2.0) pour des mises à jour **silencieuses**. Statut : **intégration applicative faite** ; le packaging `vpk` (qui remplacera Inno Setup) et la publication sur GitHub Releases sont finalisés à l'étape de packaging (`docs/PLAN-AUTOUPDATE.md`, Phase 2).

**Comportement (l'utilisateur n'a rien à faire) :**
- `VelopackApp.Build().Run()` est la **première instruction** de `Program.Main` (gère les hooks d'installation/mise à jour puis rend la main ; no-op au lancement normal).
- Au démarrage, une fois le moteur prêt, si `Behavior.CheckForUpdates` est actif (défaut **oui**, désactivable dans les Paramètres), `UpdateService` vérifie puis **télécharge** la nouvelle version en arrière-plan (`CheckForUpdatesAsync` → `DownloadUpdatesAsync`).
- La mise à jour est **appliquée à la fermeture**, sans redémarrage forcé (`WaitExitThenApplyUpdates(..., restart: false)`) : jamais d'interruption en pleine dictée. Une notification discrète informe qu'elle s'installera à la fermeture.
- **Garde-fou** : `UpdateManager.IsInstalled` est faux sur un build de développement ou installé par Inno Setup → la vérification est un **no-op**. Toute erreur réseau est avalée (une MAJ ne bloque jamais l'app, §13).

**Confidentialité :** un contrôle de mise à jour est une requête réseau, mais **aucune donnée utilisateur n'est envoyée** ; d'où le réglage désactivable et la formulation « votre voix ne quitte jamais votre PC » (§3.2).

---

## 13. Gestion des erreurs

| Situation | Comportement attendu |
|---|---|
| Modèle absent au premier lancement | Écran de téléchargement du modèle (§3.4), puis chargement ; en cas d'échec ou d'annulation, message clair + réessai possible |
| Modèle corrompu | Idem, avec bouton « Retélécharger » |
| VC++ Redistributable manquant | Message explicite au premier échec de chargement natif |
| Aucun périphérique d'entrée | `Error` : « Aucun micro détecté » |
| Périphérique sauvegardé introuvable | Bascule sur le défaut + notification, config préservée (§5.1.3) |
| Périphérique retiré pendant la dictée | Arrêt propre, transcription de l'audio capturé, notification |
| Sortie de veille | Réénumération après 2 s (§5.1.8) |
| Raccourci déjà pris au démarrage | Notification + ouverture des paramètres |
| Presse-papiers inaccessible | 5 réessais, puis message, texte conservé dans l'historique |
| Fenêtre cible perdue | Pas d'injection, texte dans presse-papiers + historique, badge informe |
| Dictée dépassant `MaxSessionDuration` | Arrêt forcé, transcription de l'existant, badge « Dictée trop longue » |
| Segment dépassant `MaxSpeechDuration` | Segment clos, session poursuivie (§5.6) |
| Exception non gérée | Journaliser, `Error`, retour à `Idle` — **ne jamais planter** |

Un `AppDomain.CurrentDomain.UnhandledException` et un `DispatcherUnhandledException` doivent être installés : journaliser, afficher une notification, et tenter de poursuivre.

---

## 14. Performance attendue

### 14.1 Latence

Entre le dernier mot prononcé et l'apparition du texte, pour un énoncé de 5 secondes.

**Arrêt par raccourci** — le segment en cours est clos immédiatement par `vad.Flush()`, aucune attente de silence :

| Configuration | Décodage final | Injection | **Total** |
|---|---|---|---|
| i5 milieu de gamme | ~1000 ms | ~160 ms | **~1,16 s** |
| i7 / Ryzen 7 récent | ~400 ms | ~160 ms | **~0,56 s** |

**Arrêt automatique sur silence** (mains libres) — ajouter `AutoStopSilenceMs` (2 s par défaut). Le dernier segment ayant généralement été clos et décodé dès 400 ms après la dernière parole (§5.6), il ne reste presque rien à décoder à l'arrêt : total typique **~2,2 s** après le dernier mot.

> **Correction v1.1** : la v1.0 comptait 50 ms pour l'injection, en omettant les délais de 40 ms et 120 ms de la séquence presse-papiers (§8.2).
>
> **Correction v1.2** : la table v1.1 comptait 400 ms de « Silence VAD » y compris pour l'arrêt par raccourci ; les deux scénarios sont désormais distingués.

La latence **perçue** est bien inférieure : les aperçus affichent l'essentiel du texte avant même la fin de la phrase.

### 14.2 Empreinte

| Métrique | Cible |
|---|---|
| Mémoire, mode normal (2 instances) | **1,1 – 1,4 Go** |
| Mémoire, mode mémoire réduite (1 instance) | 600 – 800 Mo |
| CPU au repos | < 1 % |
| CPU pendant la dictée, 4 cœurs | < 55 % |
| Démarrage à froid (2 instances séquentielles) | < 10 s |
| Exécutable publié | < 80 Mo |
| Setup complet | ~700 Mo |
| RAM minimale recommandée | 8 Go (16 Go confortable) |

> **Correction v1.1** : la v1.0 annonçait « < 800 Mo » avec deux instances, ce qui était irréaliste.

---

## 15. Critères d'acceptation

1. L'installeur pose l'application et le modèle sans intervention réseau.
2. L'installeur détecte l'absence du Visual C++ Redistributable et le signale.
3. L'application démarre sans fenêtre visible, seule l'icône de notification apparaît.
4. Le modèle se charge en moins de 10 s ; l'état `Loading` est visible pendant ce temps.
5. `Ctrl + ²` démarre la capture ; le badge apparaît avec une pastille ambre.
6. Dès les premiers mots, le badge affiche du texte gris qui se met à jour et se corrige.
7. Un second appui finalise et injecte le texte dans l'application active.
8. La ponctuation et les majuscules sont présentes sans post-traitement.
9. Le français est reconnu sans sélection de langue.
10. Le badge se déplace au glisser-déposer et retrouve sa position après redémarrage.
11. Le badge ne prend jamais le focus : l'injection atteint toujours la cible.
12. Le raccourci est modifiable, avec détection des conflits.
13. Un double-appui rapide sur le raccourci ne produit pas de dictée vide.
14. `Échap` annule proprement une dictée en cours.
15. Le presse-papiers est restauré après injection.
16. La liste des micros se rafraîchit au branchement d'un périphérique USB.
17. Changer de micro dans les paramètres prend effet sans redémarrer.
18. Débrancher le micro actif pendant une dictée ne provoque pas de plantage.
19. Après une veille prolongée, la première dictée fonctionne.
20. Une dictée de 45 s comportant des pauses courtes est transcrite intégralement, en **une seule** injection.
21. Une dictée de 45 s ne sature pas le CPU (aperçus dégradés puis désactivés).
22. L'application fonctionne en mode avion.
23. Aucun fichier audio n'est écrit sur disque.
24. Un `settings.json` corrompu n'empêche pas le démarrage.
25. La désinstallation retire l'application, le modèle et les données.
26. Une pause de moins de 2 s n'interrompt pas la dictée ; un silence de 2 s la termine et injecte le texte (arrêt automatique, activé par défaut, désactivable).
27. Lancer l'exécutable alors que l'application tourne déjà ne crée pas de seconde instance.

---

## 16. Recommandations d'implémentation

### 16.1 Ordre de développement

1. **Socle** — projet, icône de notification, paramètres JSON atomiques, machine à états à vide, journalisation
2. **Périphériques** — énumération, résolution résiliente, `IMMNotificationClient`
3. **Audio** — capture WASAPI, mono par moyenne, rééchantillonnage, anneau, RMS
4. **Moteur** — résolution des chemins (§3.5), chargement, décodage d'un WAV de test
5. **VAD** — blocs de 512, segmentation, décodage final d'un segment
6. **Raccourci** — `RegisterHotKey`, fenêtre message-only, debounce, bascule
7. **Injection** — presse-papiers résilient, `SendInput`, sauvegarde/restauration
8. **Badge** — fenêtre, `WS_EX_NOACTIVATE`, états, déplacement, position multi-écrans
9. **Pseudo-streaming** — deux instances, boucle partielle, garde-fous, transition visuelle
10. **Multi-segments** — accumulateur, concaténation, injection unique
11. **Paramètres** — fenêtre complète, `HotkeyRecorder`, test micro
12. **Robustesse** — veille, hook Échap, gestionnaires d'exception globaux
13. **Installeur** — script Inno Setup, vérification VC++, test d'installation propre

Les étapes 1 à 7 constituent déjà un produit utilisable.

### 16.2 Pièges à éviter

**Bloquants à la compilation**
- `System.Windows.Forms.Screen` n'existe pas en WPF pur → utiliser `EnumDisplayMonitors` (§7.4)
- .NET 8 ne décompresse pas bzip2 nativement → `SharpZipLib` (§2.2)
- Sans `IncludeNativeLibrariesForSelfExtract`, les DLL ONNX ne sont pas extraites (§2.3)

**Bloquants à l'exécution**
- Ne pas valider `tokens.txt` → erreur native incompréhensible (§3.5)
- Ne pas coder en dur les noms de fichiers `.onnx` (§3.5)
- Oublier `WS_EX_NOACTIVATE` → le texte atterrit dans le badge (§7.2)
- Perdre la référence au délégué du hook clavier → plantage au GC (§6.6)
- Écouter `WM_POWERBROADCAST` sur la fenêtre message-only sans `RegisterSuspendResumeNotification` → reprise après veille inopérante (§5.1.8)
- Coder en dur le nom du **dossier** du modèle → « modèle absent » si le dossier n'a pas été renommé (§3.5)

**Dégradations silencieuses**
- Oublier `MOD_NOREPEAT` → rafale de bascules (§6.2)
- Oublier le debounce → dictées vides sur double-appui (§6.3)
- Partager une instance `OfflineRecognizer` entre partiels et final (§5.5.3)
- Appliquer le même `NumThreads` aux deux instances → saturation (§5.7)
- Alimenter Silero avec des blocs ≠ 512 échantillons (§5.4)
- Prendre le canal gauche seul en conversion mono (§5.2)
- Utiliser le mode exclusif WASAPI (§5.2)
- Laisser la boucle partielle sans borne de durée (§5.5.1)
- Rafraîchir le vumètre en priorité normale (§7.5)
- Ne pas gérer les segments multiples → collages fragmentés (§5.6)
- Recharger le modèle à chaque dictée (§5.8)
- Faire du silence de 400 ms la fin de session → dictée coupée à chaque pause de réflexion (§4.4)

### 16.3 Alternative à considérer avant de coder

Le projet open source **Handy** (`github.com/cjpais/Handy`, MIT, Rust + Tauri) implémente déjà environ 70 % de cette spécification : Parakeet v3 via ONNX, VAD Silero, raccourci global, injection dans l'application active, post-traitement LLM optionnel. Il lui manque principalement le badge flottant déplaçable et l'affichage provisoire qui se corrige.

Forker Handy et y ajouter ces deux éléments est probablement plus rapide que de repartir de zéro. Cette spécification reste valable comme cahier des charges d'une implémentation .NET native, qui offre un meilleur contrôle sur l'intégration Windows et sur le rendu du badge.

---

## Annexe A — Références

| Ressource | URL |
|---|---|
| sherpa-onnx (dépôt) | https://github.com/k2-fsa/sherpa-onnx |
| Documentation API C# | https://k2-fsa.github.io/sherpa/onnx/csharp-api/index.html |
| Exemples .NET | https://github.com/k2-fsa/sherpa-onnx/tree/master/dotnet-examples |
| Paquet NuGet | https://www.nuget.org/packages/org.k2fsa.sherpa.onnx |
| Modèle Parakeet v3 (NVIDIA) | https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3 |
| Handy (référence) | https://github.com/cjpais/Handy |
| Inno Setup | https://jrsoftware.org/isinfo.php |

## Annexe B — Codes de touches virtuelles

| Touche | Code | Note |
|---|---|---|
| `²` (AZERTY) | `0xDE` | `VK_OEM_7` — défaut recommandé |
| `` ` `` (QWERTY) | `0xC0` | `VK_OEM_3` — défaut sur QWERTY |
| `Espace` | `0x20` | conflit IME probable |
| `F13`–`F24` | `0x7C`–`0x87` | inaccessibles sans clavier programmable |

La disposition influence le code virtuel. `HotkeyRecorder` capturant le code réellement émis, ce point est transparent à l'usage. La valeur **par défaut** est choisie selon `GetKeyboardLayout` au premier lancement.

## Annexe C — Journal des corrections v1.0 → v1.1

**Erreurs bloquant la compilation**

| # | Correction | Section |
|---|---|---|
| 1 | `tokens.txt` désormais validé au même titre que les `.onnx` | §3.5 |
| 2 | `Screen.AllScreens` (WinForms) remplacé par `EnumDisplayMonitors` | §7.4 |
| 3 | `SharpZipLib` ajouté — .NET 8 ne gère pas bzip2 | §2.2 |
| 4 | `IncludeNativeLibrariesForSelfExtract` ajouté | §2.3 |

**Manques fonctionnels**

| # | Correction | Section |
|---|---|---|
| 5 | Comportement des segments multiples défini (accumulation + injection unique) | §5.6 |
| 6 | Debounce de 250 ms sur le raccourci | §6.3 |
| 7 | Hiérarchie des trois limites de durée clarifiée | §4.4 |
| 8 | Reprise après veille via `WM_POWERBROADCAST` | §5.1.8 |
| 9 | Gestion complète des périphériques audio (7 sous-sections) | §5.1 |
| 10 | Installeur Inno Setup avec modèle embarqué | §12 |
| 11 | Vérification du Visual C++ Redistributable | §12.3 |
| 12 | Contraintes du hook clavier (durée, référence GC) | §6.6 |
| 13 | Nettoyage des modificateurs avant injection | §8.5 |

**Corrections de performance**

| # | Correction | Section |
|---|---|---|
| 14 | Empreinte mémoire corrigée : 1,1–1,4 Go au lieu de « < 800 Mo » | §14.2 |
| 15 | Threads différenciés entre instance partielle et finale | §5.7 |
| 16 | Vumètre en 15 Hz priorité `Background` au lieu de 20 Hz | §7.5 |
| 17 | Latence d'injection corrigée : 160 ms au lieu de 50 ms | §14.1 |
| 18 | Mode mémoire réduite ajouté comme repli | §5.5.3 |
| 19 | Chargement séquentiel des deux instances | §5.8 |
| 20 | Priorité `BelowNormal` sur le thread des aperçus | §5.5.1 |

## Annexe D — Journal des corrections v1.1 → v1.2

Corrections issues de la revue d'implémentation du 22/07/2026, avec vérifications sur les sources en ligne (NuGet, dépôt k2-fsa/sherpa-onnx, documentation Microsoft, superwhisper.com).

**Erreurs corrigées**

| # | Correction | Section |
|---|---|---|
| 1 | Reprise après veille : une fenêtre message-only ne reçoit pas les broadcasts, donc jamais `WM_POWERBROADCAST` ; passage à `RegisterSuspendResumeNotification` | §5.1.8 |
| 2 | Résolution du **dossier** du modèle par motif — l'archive officielle se décompresse en `sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8`, pas sous le nom attendu par §3.2 | §3.5 |
| 3 | Suivi du périphérique par défaut sur `Role.Console` (le rôle que règlent les Paramètres son de Windows), au lieu de `Communications` | §5.1.4 |
| 4 | `File.Replace` échoue si la destination n'existe pas : `File.Move` pour la première écriture | §10.1 |
| 5 | Latence : distinction arrêt-raccourci / arrêt automatique (la v1.1 comptait 400 ms de silence VAD dans tous les cas) | §14.1 |

**Changement de comportement**

| # | Changement | Section |
|---|---|---|
| 6 | Silence à deux niveaux : `SilenceDurationMs` (400 ms) clôt un segment et la session continue ; `AutoStopSilenceMs` (2 s, désactivable) termine la session. Résout la contradiction entre §4.3 v1.1 (silence de 400 ms = fin de dictée) et le critère d'acceptation 20 (dictée de 45 s en une injection), et aligne le mode « mains libres » sur Superwhisper | §4.3, §4.4, §5.6, §9.3, §10.1 |

**Ajouts**

| # | Ajout | Section |
|---|---|---|
| 7 | Instance unique par mutex nommé | §2.5 |
| 8 | Icônes de zone de notification générées à l'exécution — aucun binaire dans le dépôt | §11.1 |
| 9 | Esquisse de consommation des segments VAD (`IsEmpty`/`Front`/`Pop`/`Flush`) | §5.4 |
| 10 | Sérialisation FIFO des décodages de segments clos | §5.6 |
| 11 | Critères d'acceptation 26 et 27 | §15 |
| 12 | Annexe E — positionnement face à Superwhisper | Annexe E |

**Vérifications en ligne (22/07/2026)**

- `org.k2fsa.sherpa.onnx` **1.13.4** : existe sur NuGet, dernière version publiée — épinglage inchangé.
- `H.NotifyIcon.Wpf` **2.1.3** : existe (dernière stable 2.3.2) — inchangé.
- `NAudio` **2.2.1** : existe (dernière stable 2.3.0) — inchangé.
- Archive `sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2` : URL et contenu confirmés — `encoder.int8.onnx` (622 Mo), `decoder.int8.onnx` (12 Mo), `joiner.int8.onnx` (6,1 Mo), `tokens.txt` (92 Ko), dossier `test_wavs` (superflu, ignoré par la résolution §3.5).
- `RegisterSuspendResumeNotification` : API documentée par Microsoft pour la livraison ciblée de `WM_POWERBROADCAST` à un handle donné.
- Bug « mots manquants » du décodage TDT (issue k2-fsa/sherpa-onnx n°2605) : corrigé par la PR n°2606 (« Fix TDT decoding for NeMo TDT transducers »), fusionnée le 18/09/2025. La version épinglée 1.13.4 (publiée le 08/07/2026) inclut le correctif. **Ne pas épingler de version antérieure à septembre 2025.**
- API C# vérifiée sur les exemples officiels `dotnet-examples` : `OfflineRecognizer`/`OfflineRecognizerConfig` (§5.7) et `VoiceActivityDetector` (§5.4) conformes.

**Retours d'implémentation (lot 1-3, 22/07/2026)**

- `H.NotifyIcon.Wpf` 2.1.3 : `IconSource` rejette les images générées en mémoire (`RenderTargetBitmap`) — utiliser la propriété `Icon` avec une icône `System.Drawing` (§11.1).
- Exécutable publié : 176 Mo sans compression, 77 Mo avec `EnableCompressionInSingleFile` — réglage ajouté au csproj de référence (§2.3).
- Le chemin de sortie `bin\Release\net8.0-windows\win-x64\publish\` attendu par build.ps1 et l'installeur est confirmé avec `<Platforms>x64</Platforms>`.

**Corrections et ajouts issus des tests terrain (lots 4-13, 22-23/07/2026)**

| # | Changement | Section |
|---|---|---|
| 13 | Seuil VAD abaissé à 0,4 ; RMS max et gain journalisés à chaque session | §5.4 |
| 14 | Contrôle automatique de gain — micro de test à 1-3 % de l'amplitude utile | §5.2 |
| 15 | Injection systématique, même si le presse-papiers contenait du non-texte | §8.4 |
| 16 | Réactivation de la fenêtre cible avant collage ; barre des tâches exclue des cibles | §8.6 |
| 17 | Rembourrage des segments (250/150 ms) et redécodage intégral ≤ 20 s de parole | §5.6 |
| 18 | Retour sonore de début et de fin de dictée (WAV utilisateur embarqués) | §7.8 |
| 19 | Vocabulaire personnel — dictionnaire de remplacements du texte final | §9.6 |
| 20 | Transition `Idle → Loading` autorisée pour le retéléchargement du modèle | §4.3, §3.4 |

**Préparation à la commercialisation (23/07/2026) — voir `docs/PLAN-AUTOUPDATE.md` et `docs/COMMERCIALISATION.md`**

| # | Changement | Section |
|---|---|---|
| 21 | Installeur allégé : le modèle n'est plus embarqué (~505 Mo → ~77 Mo) mais **téléchargé au premier lancement** via un écran dédié (`ModelDownloadWindow`). Prérequis de l'auto-update et de la MAJ de modèle à distance. **Contrepartie** : attente au premier lancement, connexion réseau requise à ce moment | §3.2, §3.3, §3.4, §5.8, §12, §13 |
| 22 | **Auto-update Velopack — intégration applicative faite** (paquet `Velopack` 1.2.0, hook `Program.Main`, `UpdateService`, réglage `CheckForUpdates`, application à la fermeture). Reste : packaging `vpk` (remplace Inno Setup) + publication GitHub Releases ; Phase 3 (modèle à distance) | §12.5, `docs/PLAN-AUTOUPDATE.md` |
| 23 | **Auto-update RÉEL (23/07/2026)** : flux Velopack publié sur GitHub Releases (`v1.0.0` + `v1.0.1`, `vpk upload github`) ; boucle complète prouvée de bout en bout sur cette machine (1.0.0 → détecte 1.0.1 → télécharge le delta de 160 Ko → applique → rouvre en 1.0.1). **Emplacement du modèle déplacé** hors de la racine Velopack (`%LOCALAPPDATA%\VoxLocal` → `%LOCALAPPDATA%\VoxLocalData\models`) pour survivre à install/update/désinstall ; migration auto (`SpeechEngine.MigrateLegacyModelIfNeeded`). Reste : retirer l'install Inno (uninstaller devenu dangereux — `DelTree` de la racine Velopack), migrer « démarrer avec Windows » / VC++, signer | §3.2, §12.5, `docs/PLAN-AUTOUPDATE.md` |

**Bulles de notes (24/07/2026, demande utilisateur) — v1.2 → v1.3**

| # | Ajout | Section |
|---|---|---|
| 24 | Une dictée sans champ de saisie ne se contente plus d'une copie presse-papiers : le texte apparaît dans une **bulle flottante persistante**, glissable-déposable dans n'importe quel champ ou insérable d'un clic. Plusieurs dictées successives = **plusieurs bulles empilées** (plafond 5, la plus ancienne cède). Nouveaux fichiers : `Core/FocusProbe.cs`, `UI/NoteBubbleWindow.xaml`, `UI/NoteBubbleManager.cs` | §7.9 |
| 25 | Quatrième cas de cible invalide : fenêtre valide mais **sans champ de saisie focalisé**, détecté par UI Automation. **Biais systématique en faveur de l'injection** — doute, timeout ou exception ⇒ « il y a un champ » : un faux négatif casserait la fonction principale, un faux positif ne fait que reproduire la v1.2 | §7.9.2, §8.6 |
| 26 | Réglages `bubble.enabled` / `maxVisible` / `closeAfterUse`. Décocher `enabled` rétablit exactement le comportement v1.2 | §9.4, §10.1 |
| 27 | **Correction du 25/07/2026 (test terrain, la fonctionnalité était morte)** — les deux règles fourre-tout de la sonde (`Document ⇒ vrai`, `TextPattern ⇒ vrai`) rendaient le verdict toujours positif : Chromium/Electron exposent `TextPattern` jusque sur des `Group`. Journal utilisateur à l'appui, aucune bulle n'est jamais apparue en une journée d'usage. `ValuePattern` devient le signal décisif **dans les deux sens** — `IsReadOnly` vrai sur le corps d'une page web tranche le cas que la spec déclarait à tort indécidable. `TextPattern` n'est plus consulté que sur `Document`/`Text`. Le biais sûr ne s'applique plus qu'aux **échecs** (timeout, exception), pas à un verdict lisible. Journal enrichi : processus + règle appliquée. Vérifié sur Bloc-notes / VS Code / Windows Terminal (vrai) et Calculatrice / corps de page Chrome (faux) | §7.9.2 |

**Langage visuel « Liquid Glass » (26/07/2026, demande utilisateur) — v1.3 → v1.4**

| # | Ajout | Section |
|---|---|---|
| 28 | Refonte visuelle complète sur les règles Apple de `docs/liquid-glass-regles.md` : coins continus partout (`Border.CornerRadius` proscrit), matériau à réfraction de bord sur le badge et les bulles, backdrop DWM Acrylic sur les fenêtres classiques, ressorts à la place des easings, grille 8 pt, échelle typographique. Nouveau dossier `UI/Glass/` | §7.10, §4.1 |
| 29 | **Le flou est réel, pas simulé.** Deux niveaux distincts, imposés par WPF : les fenêtres classiques passent par DWM (`DWMWA_SYSTEMBACKDROP_TYPE`), les fenêtres à couches (badge, bulles) — que DWM refuse de flouter — échantillonnent elles-mêmes le fond via GDI, en mémoire uniquement, pendant qu'elles sont encore à opacité 0 | §7.10.7, §7.10.8 |
| 30 | **Acrylic et non Mica** pour les fenêtres classiques : Mica ne floute que le fond d'écran, donc au-dessus d'une autre fenêtre il ne produit qu'une dalle grise uniforme — le matériau était invisible | §7.10.7 |
| 31 | **Piège vécu** : les anneaux de réfraction dessinés *après* le givre affichent le décor brut sur le bord — la surface se lit comme un cadre sombre autour d'une carte claire, pas comme du verre. L'ordre fond → réfraction → givre est structurant | §7.10.4 |
| 32 | **Piège WPF** : les `Freezable` d'un `ControlTemplate` sont figés ; animer un `ScaleTransform` déclaré en template lève « Cannot animate on an immutable object instance ». Le retour d'appui passe par `PressEffect`, qui pose la transformation sur l'élément | §7.10.5 |
| 33 | Réglage `appearance.glassEffects` (Auto / Toujours / Jamais) : sans lui, une machine dont les effets de transparence Windows sont coupés — cas fréquent — n'affiche jamais que le mode dégradé opaque, sans que rien ne l'explique. Le contraste élevé reste prioritaire | §7.10.6, §9.4 |
| 34 | Migration `settings.version` 1 → 2 : opacité du badge 92 % → 72 % **seulement** si elle vaut exactement l'ancien défaut. À 92 %, le nouveau matériau reste quasi opaque et tout le travail optique est invisible | §9.4, §10.1 |
| 35 | Onglet « Badge » renommé « Apparence » — il couvre désormais le matériau de toute l'interface | §9.4 |

## Annexe E — Positionnement face à Superwhisper

VoxLocal vise l'équivalent libre et gratuit de Superwhisper (macOS/Windows/iOS, abonnement). État de la comparaison, fonctionnalité par fonctionnalité :

| Fonctionnalité Superwhisper | VoxLocal v1 |
|---|---|
| Dictée par raccourci global, indicateur flottant | ✔ Inclus |
| Arrêt automatique sur silence (mains libres) | ✔ Inclus (§4.4) |
| Texte affiché pendant la parole | ✔ Inclus — pseudo-streaming (§5.5) |
| Insertion automatique dans l'application active | ✔ Inclus (§8) |
| Historique des transcriptions | ✔ Inclus (§10.2) |
| Fonctionnement 100 % hors ligne | ✔ Inclus — et imposé, là où Superwhisper le propose en option |
| Maintien du raccourci en « push-to-talk » (parler tant que la touche est tenue) | ✘ Piste v2 — demande un hook clavier permanent pour détecter le relâchement, que la v1 évite |
| Modes par contexte (message, e-mail…), reformulation LLM | ✘ Hors périmètre v1 (§1.2) |
| Vocabulaire personnalisé | ✘ Piste v2 — réalisable via les « hotwords » de sherpa-onnx |
| Transcription de fichiers audio/vidéo, notes de réunion | ✘ Hors périmètre v1 (§1.2) |
