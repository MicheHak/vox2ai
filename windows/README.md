# Vox2AI pour Windows

Dictée vocale pour Windows. Raccourci clavier, on parle, le texte s'écrit dans l'application
active. **La transcription est 100 % locale** : la voix ne quitte jamais la machine.

Anciennement **VoxLocal** : le projet (`VoxLocal.csproj`), l'exécutable (`VoxLocal.exe`), les
espaces de noms et les dossiers de données gardent ce nom. Les commandes ci-dessous
s'exécutent depuis le dossier `windows/`.

---

## Ce que c'est

Une application de zone de notification construite sur **Parakeet TDT 0.6B v3** de NVIDIA via
sherpa-onnx.

- **Transcription hors ligne** — aucun audio, aucun texte n'est envoyé pour être transcrit ;
  aucune télémétrie
- **Rapide** — le texte apparaît pendant qu'on parle et se corrige en direct
- **Français natif** — ponctuation et majuscules produites par le modèle, détection
  automatique parmi 25 langues européennes
- **Discret** — icône de zone de notification et badge flottant déplaçable
- **IA optionnelle, désactivée par défaut** — retouche de la sélection ou d'une note à la voix,
  question dictée, correction automatique des dictées, réponse lue à voix haute ; chez le
  prestataire choisi (Anthropic ou service compatible OpenAI), avec la clé API de
  l'utilisateur (§7.12 à §7.20)

## Confidentialité

Seule la **transcription** est garantie locale. Les requêtes réseau se limitent au
téléchargement du modèle (premier lancement), à la vérification des mises à jour
(désactivable dans les Paramètres) et aux options d'IA, désactivées par défaut. Ces options
envoient du **texte**, jamais l'audio du micro ; seule exception : une question dictée peut
joindre une image du presse-papiers si ce réglage est activé (§7.13.9). Le détail fait foi au
§1.1 de [`docs/SPEC.md`](docs/SPEC.md).

## État

Version publiée : celle de `<Version>` dans [`VoxLocal.csproj`](VoxLocal.csproj) (1.4.2 à ce
jour). Fonctions : dictée par `Ctrl + ²`, badge avec texte en direct, arrêt automatique sur
silence, annulation par `Échap`, sons de début/fin, **vocabulaire personnel**
(« marge » → « merge » pour le franglais), dictée continue, palette de favoris, reprise après
veille, parcours de premier lancement en sept écrans, interface en français et en anglais.

Distribution : **installeur léger Velopack** (le modèle vocal se télécharge au premier
lancement) et **mises à jour en delta proposées dans l'application**, publiées sur Laravel
Object Storage par
[`../.github/workflows/windows-release.yml`](../.github/workflows/windows-release.yml) à chaque
tag `vX.Y.Z`. Restent avant l'ouverture publique : la signature Authenticode et la recette du
rollback de mise à jour ([`docs/TODO.md`](docs/TODO.md)).

Limite connue : le mélange français/anglais dans une même phrase (code-switching) reste
fragile — c'est une limite du modèle Parakeet v3, atténuée par le vocabulaire personnel
(§9.6).

## Documents

| Fichier | Rôle |
|---|---|
| [`docs/SPEC.md`](docs/SPEC.md) | Spécification technique complète et normative |
| [`docs/README.md`](docs/README.md) | Index de la documentation : spec, plans, audits, journaux |
| [`docs/TODO.md`](docs/TODO.md) | Reste à faire, par ordre de priorité |
| [`CLAUDE.md`](CLAUDE.md) | Architecture, commandes et pièges vérifiés |
| [`BUILD.md`](BUILD.md) | Compilation, du source à l'installeur |

## Démarrage rapide

```powershell
dotnet build VoxLocal.csproj -c Release
dotnet test Tests\VoxLocal.Tests.csproj
.\bin\Release\net8.0-windows\win-x64\VoxLocal.exe
```

Au premier lancement, le parcours d'accueil télécharge le modèle. Puis `Ctrl + ²` pour
dicter. Pour un modèle installé sans téléchargement ou pour produire l'installeur, voir
[`BUILD.md`](BUILD.md).

## Stack

| Composant | Choix |
|---|---|
| Langage | C# 12 / .NET 8 |
| Interface | WPF |
| Moteur ASR | Parakeet TDT 0.6B v3 (int8) via sherpa-onnx |
| Détection de parole | Silero VAD |
| Audio | NAudio / WASAPI |
| IA (optionnelle) | Anthropic ou service compatible OpenAI (§7.18) |
| Installeur / MAJ | Velopack (installeur léger + mises à jour delta) — le script Inno Setup 6 reste dans le dépôt, **hérité** |

Exécution **CPU uniquement**. Aucun GPU requis.

## Configuration requise

- Windows 10 version 1809 (build 17763) ou supérieur, x64
- 8 Go de RAM minimum, 16 Go confortable
- Visual C++ Redistributable 2015-2022 (x64)

## Licences

Le code est publié sous [PolyForm Strict 1.0.0](../LICENSE) : source consultable, pas open
source. Vox2AI est un produit commercial.

Principaux composants tiers (liste complète dans
[`../THIRD-PARTY-NOTICES.md`](../THIRD-PARTY-NOTICES.md)) :

| Élément | Licence |
|---|---|
| sherpa-onnx | Apache-2.0 |
| Parakeet TDT v3 | CC-BY-4.0 |
| Silero VAD | MIT |
| NAudio | MIT |
| H.NotifyIcon.Wpf | MIT |
| SharpZipLib | MIT |
