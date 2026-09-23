# Compilation de VoxLocal

Guide pas à pas, du code source à l'installeur. Compter 20 à 30 minutes la première fois, dont l'essentiel en téléchargements.

---

## 1. Prérequis (une seule fois)

### SDK .NET 8

Télécharger le **SDK** (pas seulement le Runtime) :
https://dotnet.microsoft.com/download/dotnet/8.0

Installeur classique, Suivant jusqu'au bout. Vérifier ensuite dans un terminal :

```powershell
dotnet --version
```

Doit afficher `8.0.x` ou supérieur.

### Inno Setup 6

https://jrsoftware.org/isdl.php

Installeur classique. Nécessaire uniquement pour produire le setup ; si tu veux juste tester l'application, tu peux sauter cette étape et t'arrêter à la section 4.

### Visual C++ Redistributable 2015-2022 (x64)

https://aka.ms/vs/17/release/vc_redist.x64.exe

Requis par ONNX Runtime. Souvent déjà présent sur une machine Windows à jour — l'installer par-dessus ne pose aucun problème.

### 7-Zip

https://www.7-zip.org/

Nécessaire pour décompresser l'archive `.tar.bz2` du modèle, que l'explorateur Windows ne sait pas ouvrir.

---

## 2. Récupérer le modèle IA

> **Changement (23/07/2026) — désormais optionnel.** Depuis le passage à l'installeur léger (§3.2 de la spec, `docs/PLAN-AUTOUPDATE.md`), le modèle **n'est plus embarqué dans l'installeur** : l'application le télécharge **au premier lancement**. Cette section n'est donc plus nécessaire pour produire l'installeur. Elle ne sert que si tu veux **tester localement sans passer par le téléchargement** (via `build.ps1 -DeployModel`) ou disposer du modèle hors ligne.

Le modèle n'est pas dans le dépôt : 650 Mo, c'est trop lourd pour Git.

### Téléchargement

Deux fichiers à récupérer :

```
https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2
https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/silero_vad.onnx
```

Ou en PowerShell :

```powershell
cd $env:USERPROFILE\Downloads

$base = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models"
Invoke-WebRequest "$base/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2" `
    -OutFile "parakeet.tar.bz2"
Invoke-WebRequest "$base/silero_vad.onnx" -OutFile "silero_vad.onnx"
```

### Décompression

Le `.tar.bz2` est une double archive : bz2 contenant un tar. Avec 7-Zip il faut donc **deux passes**.

Clic droit sur `parakeet.tar.bz2` → 7-Zip → Extraire ici. On obtient `parakeet.tar`.
Clic droit sur `parakeet.tar` → 7-Zip → Extraire ici. On obtient un dossier.

En ligne de commande :

```powershell
& "C:\Program Files\7-Zip\7z.exe" x parakeet.tar.bz2
& "C:\Program Files\7-Zip\7z.exe" x parakeet.tar
```

### Mise en place

Copier le contenu vers le dossier de payload du dépôt :

```
installer/payload/models/
├── parakeet-tdt-0.6b-v3-int8/
│   ├── encoder.int8.onnx
│   ├── decoder.int8.onnx
│   ├── joiner.int8.onnx
│   └── tokens.txt
└── silero_vad.onnx
```

> **Les noms exacts des `.onnx` — et le nom du dossier — peuvent varier.** L'application les résout par motif (§3.5 de la spec), donc ce n'est pas bloquant : garder le nom d'origine `sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8` fonctionne aussi, sans renommage. Vérifie simplement que tu as bien un fichier contenant `encoder`, un `decoder`, un `joiner`, et `tokens.txt`.
>
> L'archive contient aussi un dossier `test_wavs` (fichiers audio d'exemple) : inutile en production, tu peux le supprimer pour alléger le payload et l'installeur.

Pour tester l'application sans passer par l'installeur, copie aussi ce dossier `models` vers :

```
%LOCALAPPDATA%\VoxLocalData\models\
```

> **Changement 23/07/2026 (auto-update).** Le modèle vit désormais dans `VoxLocalData`, **hors** de la racine `%LOCALAPPDATA%\VoxLocal` que gère Velopack (sinon la désinstallation l'effacerait — voir SPEC §3.2). Un modèle laissé à l'ancien emplacement `%LOCALAPPDATA%\VoxLocal\models` est déplacé automatiquement au démarrage (`SpeechEngine.MigrateLegacyModelIfNeeded`), mais autant le mettre directement au bon endroit.

En une commande :

```powershell
$dest = "$env:LOCALAPPDATA\VoxLocalData\models"
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Copy-Item -Recurse -Force "installer\payload\models\*" $dest
```

---

## 3. Compiler l'application

Depuis la racine du dépôt :

```powershell
dotnet restore
dotnet publish -c Release -r win-x64 --self-contained true
```

L'exécutable se trouve dans :

```
bin\Release\net8.0-windows\win-x64\publish\VoxLocal.exe
```

Taille attendue : 60 à 80 Mo (le runtime .NET est embarqué).

---

## 4. Tester sans installeur

Double-clic sur `VoxLocal.exe`. Si le modèle est bien en place (fin de la section 2), l'application démarre, charge le modèle en quelques secondes, et son icône apparaît dans la zone de notification.

Appuie sur `Ctrl + ²`, parle, réappuie. C'est déjà pleinement fonctionnel.

**C'est le moyen le plus rapide d'itérer** pendant le développement. L'installeur ne sert qu'une fois l'application stabilisée.

---

## 5. Produire l'installeur

```powershell
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\VoxLocal.iss
```

Le setup apparaît dans `installer\Output\VoxLocal-Setup-1.0.0.exe`.

La compression est désormais rapide : l'installeur ne contient plus le modèle de 650 Mo, seulement l'exécutable (~77 Mo).

Taille attendue du setup : environ 77 Mo (le modèle est téléchargé au premier lancement, §3.2).

---

## 6. Tout enchaîner d'un coup

Le script `scripts\build.ps1` fait les sections 3 et 5 en une fois :

```powershell
.\scripts\build.ps1
```

Options :

```powershell
.\scripts\build.ps1 -SkipInstaller   # compile seulement l'exe
.\scripts\build.ps1 -DeployModel     # copie aussi le modèle vers %LOCALAPPDATA%
```

---

## Problèmes courants

**`dotnet: command not found`**
Le SDK n'est pas installé, ou le terminal a été ouvert avant l'installation. Ferme et rouvre PowerShell.

**`ISCC.exe` introuvable**
Chemin d'Inno Setup différent. Cherche-le avec :
```powershell
Get-ChildItem "C:\Program Files*" -Recurse -Filter ISCC.exe -ErrorAction SilentlyContinue
```

**L'application démarre puis se ferme immédiatement**
Presque toujours le Visual C++ Redistributable manquant. Consulte le journal :
```
%LOCALAPPDATA%\VoxLocal\logs\
```

**« Fichier de modèle manquant » au démarrage**
Le dossier `%LOCALAPPDATA%\VoxLocalData\models\` est vide ou incomplet. Reprends la fin de la section 2.

**`DllNotFoundException` sur `sherpa-onnx-c-api.dll`**
`IncludeNativeLibrariesForSelfExtract` est absent du csproj. Vérifie la section §2.3 de la spec.

**Le raccourci `Ctrl + ²` ne fait rien**
Une autre application l'a pris. L'app devrait ouvrir ses paramètres au démarrage dans ce cas ; sinon change le raccourci manuellement dans l'onglet Général.

**Le texte s'écrit dans le badge au lieu de mon éditeur**
`WS_EX_NOACTIVATE` n'a pas été appliqué. C'est le piège n°4 du prompt de démarrage — signale-le à Claude.
