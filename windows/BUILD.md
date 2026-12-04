# Compilation de Vox2AI (projet VoxLocal)

Guide pas à pas, du code source à l'installeur. **Toutes les commandes s'exécutent depuis le
dossier `windows/`** ; depuis la racine du monorepo, commencer par `cd windows`.

Deux chaînes de distribution coexistent, à ne pas mélanger :

- **Velopack** (actuelle) : installeur léger + mises à jour automatiques en delta. L'application
  est publiée **en dossier**. C'est ce que produit la release automatisée (section 6).
- **Inno Setup** (héritée) : exécutable single-file + installeur Inno. Conservée pour les
  installations anciennes et le test local (section 5).

---

## 1. Prérequis

### SDK .NET 8

Télécharger le **SDK** (pas seulement le Runtime) :
https://dotnet.microsoft.com/download/dotnet/8.0

La version est épinglée dans [`global.json`](global.json) (mises à jour de la ligne .NET 8
acceptées, pas de saut de version majeure). Vérifier :

```powershell
dotnet --version
```

### Visual C++ Redistributable 2015-2022 (x64)

https://aka.ms/vs/17/release/vc_redist.x64.exe

Requis par ONNX Runtime pour **exécuter** l'application. Souvent déjà présent sur une machine
Windows à jour ; l'installer par-dessus ne pose aucun problème.

### Selon l'usage

- **Velopack CLI** (`vpk`), pour la chaîne actuelle :
  `dotnet tool install --global vpk --version 1.2.0`
- **Inno Setup 6** (https://jrsoftware.org/isdl.php), uniquement pour l'installeur hérité.
- **7-Zip** (https://www.7-zip.org/), uniquement pour installer le modèle à la main
  (section 2) : l'explorateur Windows n'ouvre pas les `.tar.bz2`.

---

## 2. Le modèle vocal (optionnel)

Le modèle (environ 650 Mo) n'est ni dans le dépôt ni dans l'installeur : **l'application le
télécharge au premier lancement** (§3.2 à §3.4 de la spec). Cette section ne sert que pour
tester localement sans passer par ce téléchargement (`build.ps1 -DeployModel`) ou pour
disposer du modèle hors ligne.

### Téléchargement

```powershell
$base = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models"
Invoke-WebRequest "$base/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2" -OutFile "parakeet.tar.bz2"
Invoke-WebRequest "$base/silero_vad.onnx" -OutFile "silero_vad.onnx"
```

### Décompression

Le `.tar.bz2` est une double archive (bz2 contenant un tar) : deux passes avec 7-Zip.

```powershell
& "C:\Program Files\7-Zip\7z.exe" x parakeet.tar.bz2
& "C:\Program Files\7-Zip\7z.exe" x parakeet.tar
```

### Mise en place

Placer le résultat dans le dossier de payload (ignoré par git) :

```
installer/payload/models/
├── parakeet-tdt-0.6b-v3-int8/
│   ├── encoder.int8.onnx
│   ├── decoder.int8.onnx
│   ├── joiner.int8.onnx
│   └── tokens.txt
└── silero_vad.onnx
```

> Les noms exacts des `.onnx` et du dossier peuvent varier : l'application les résout par
> motif (§3.5), garder le nom d'origine `sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8` fonctionne
> aussi. Il faut un fichier contenant `encoder`, un `decoder`, un `joiner`, et `tokens.txt`.
> Le dossier `test_wavs` de l'archive est inutile à l'application.

L'application lit le modèle dans `%LOCALAPPDATA%\VoxLocalData\models\`, **hors** de la racine
`%LOCALAPPDATA%\VoxLocal` gérée par Velopack (sinon la désinstallation l'effacerait, §3.2).
Pour l'y copier à la main :

```powershell
$dest = "$env:LOCALAPPDATA\VoxLocalData\models"
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Copy-Item -Recurse -Force "installer\payload\models\*" $dest
```

---

## 3. Compiler et tester

Arrêter d'abord une instance en cours (instance unique et fichiers verrouillés) :

```powershell
Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue
dotnet build VoxLocal.csproj -c Release
dotnet test Tests\VoxLocal.Tests.csproj
```

Le build est strict (`TreatWarningsAsErrors`, analyseurs `latest-recommended`, voir
[`Directory.Build.props`](Directory.Build.props)) : un avertissement casse la compilation.
La suite de tests n'utilise ni le réseau, ni le micro, ni de processus externe.

---

## 4. Lancer sans installeur

```powershell
.\bin\Release\net8.0-windows\win-x64\VoxLocal.exe
```

Sans modèle, le parcours de premier lancement le télécharge. Ensuite `Ctrl + ²`, parler,
réappuyer. C'est le moyen le plus rapide d'itérer pendant le développement.

Mode utilitaire sans interface, une fois le modèle en place :

```powershell
.\bin\Release\net8.0-windows\win-x64\VoxLocal.exe --transcribe entree.wav sortie.txt
```

---

## 5. Chaîne héritée : exécutable single-file et installeur Inno

```powershell
.\scripts\build.ps1                  # publish single-file + installeur Inno
.\scripts\build.ps1 -SkipInstaller   # exécutable seul
.\scripts\build.ps1 -DeployModel     # copie aussi le modèle de la section 2 vers %LOCALAPPDATA%
```

L'exécutable est publié dans `bin\Release\net8.0-windows\win-x64\publish\VoxLocal.exe`
(runtime .NET embarqué, moins de 80 Mo). L'installeur sort dans
`installer\Output\Vox2AI-Setup-<version>.exe`. Les scripts `.ps1` et `installer\VoxLocal.iss`
doivent garder leur **BOM UTF-8** : certains éditeurs le retirent et le build casse.

---

## 6. Chaîne actuelle : release Velopack

```powershell
.\scripts\build-velopack.ps1 -Version X.Y.Z
```

Le script publie l'application en dossier, puis `vpk pack` produit dans
`installer\velopack-releases\` le Setup, les paquets complets et delta et l'index des
versions. Il n'installe rien. Ce dossier porte l'historique des deltas : ne pas le vider.

La publication réelle ne se fait pas à la main : pousser un tag `vX.Y.Z` déclenche
[`../.github/workflows/windows-release.yml`](../.github/workflows/windows-release.yml), qui
vérifie la concordance avec `<Version>` du csproj, rejoue les tests, signe si un certificat
est configuré et publie sur le stockage objet. Avant de tagger, la version se monte **de
pair** dans `VoxLocal.csproj`, `installer/VoxLocal.iss` et le défaut de
`scripts/build-velopack.ps1`.

---

## Problèmes courants

**`dotnet` introuvable ou mauvaise version**
Le SDK n'est pas installé, ou le terminal a été ouvert avant l'installation : rouvrir
PowerShell. `global.json` refuse un SDK d'une autre version majeure.

**`ISCC.exe` introuvable** (chaîne héritée)
Chemin d'Inno Setup différent. Le chercher avec :
```powershell
Get-ChildItem "C:\Program Files*" -Recurse -Filter ISCC.exe -ErrorAction SilentlyContinue
```

**`Outil 'vpk' introuvable`**
Installer le CLI Velopack (section 1).

**L'application démarre puis se ferme immédiatement**
Presque toujours le Visual C++ Redistributable manquant. Consulter le journal :
`%LOCALAPPDATA%\VoxLocal\logs\`.

**« Fichier de modèle manquant » au démarrage**
Le dossier `%LOCALAPPDATA%\VoxLocalData\models\` est vide ou incomplet : laisser
l'application le retélécharger, ou reprendre la fin de la section 2.

**`DllNotFoundException` sur `sherpa-onnx-c-api.dll`**
`IncludeNativeLibrariesForSelfExtract` est absent du csproj (§2.3 de la spec).

**Le raccourci `Ctrl + ²` ne fait rien**
Une autre application l'a pris : changer le raccourci dans l'onglet Général des Paramètres
(§6.4).

**Le texte s'écrit dans le badge au lieu de l'éditeur**
Le badge a pris le focus : `WS_EX_NOACTIVATE` n'est plus appliqué. Voir §7.2 de la spec
(« Ne jamais voler le focus »).
