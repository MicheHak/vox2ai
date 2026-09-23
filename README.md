# VoxLocal

Monorepo du produit de transcription vocale VoxLocal.

| Dossier | Contenu | État |
|---|---|---|
| [`windows/`](windows/) | Application Windows WPF, tests, installeur et documentation | Existant |
| [`ios/`](ios/) | Future application iOS | Squelette |
| [`landing-page/`](landing-page/) | Future landing page | Squelette |

Le dossier [`harness/`](harness/) contient l'outillage de campagne du dépôt ;
il cible actuellement le projet Windows.

## Version Windows

Depuis la racine du dépôt :

```powershell
Set-Location windows
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" build VoxLocal.csproj -c Release --no-restore
& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test Tests\VoxLocal.Tests.csproj
```

Les détails de compilation et les décisions techniques sont dans
[`windows/README.md`](windows/README.md) et
[`windows/docs/SPEC.md`](windows/docs/SPEC.md).
