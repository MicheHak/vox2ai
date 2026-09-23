# VoxLocal

Dictée vocale locale pour Windows. Raccourci clavier, on parle, le texte s'écrit dans l'application active. Rien ne sort de la machine.

Ce projet constitue la version Windows du monorepo. Les commandes ci-dessous
s'exécutent depuis le dossier `windows/`.

---

## Ce que c'est

Un équivalent libre de Superwhisper, construit sur **Parakeet TDT v3** de NVIDIA via sherpa-onnx.

- **Hors ligne intégral** — aucune requête réseau en fonctionnement
- **Rapide** — le texte apparaît pendant qu'on parle et se corrige en direct
- **Français natif** — ponctuation et majuscules produites par le modèle, détection automatique parmi 25 langues
- **Discret** — icône de zone de notification et badge flottant déplaçable
- **Gratuit** — toutes les dépendances sous licence permissive

## État

✅ **v1.0** — les 13 étapes de la spécification sont implémentées et testées : dictée par `Ctrl + ²`, badge flottant avec texte en direct, arrêt automatique mains libres, sons de début/fin, **vocabulaire personnel** (corrections « marge » → « merge » pour le franglais), fenêtre de paramètres, annulation par `Échap`, reprise après veille. Distribution : **installeur léger** (le modèle vocal se télécharge au premier lancement) et **mises à jour automatiques et silencieuses** via Velopack (flux publié sur GitHub Releases — voir [`docs/PLAN-AUTOUPDATE.md`](docs/PLAN-AUTOUPDATE.md)).

Limite connue : le mélange français/anglais dans une même phrase (code-switching) reste fragile — c'est une limite du modèle Parakeet v3, atténuée par le vocabulaire personnel (spec §9.6).

Pistes suivantes : serveur MCP `ask_user` pour répondre à l'oral aux agents Claude Code ([plan détaillé](docs/PLAN-LOT14-MCP.md)), hotwords sherpa-onnx (bloqués par un bug amont de `modified_beam_search`), push-to-talk maintenu, icône dédiée.

## Documents

| Fichier | Rôle |
|---|---|
| [`docs/SPEC.md`](docs/SPEC.md) | Spécification technique complète et normative |
| [`docs/PROMPT.md`](docs/PROMPT.md) | Prompt de démarrage pour la génération de code |
| [`BUILD.md`](BUILD.md) | Compilation, du source à l'installeur |
| [`docs/PLAN-AUTOUPDATE.md`](docs/PLAN-AUTOUPDATE.md) | Auto-update Velopack : état, point de reprise, pièges (installeur léger + MAJ automatiques) |

## Démarrage rapide

```powershell
# 1. Récupérer le modèle (voir BUILD.md section 2)
# 2. Compiler et déployer pour test
.\scripts\build.ps1 -SkipInstaller -DeployModel

# 3. Lancer
.\bin\Release\net8.0-windows\win-x64\publish\VoxLocal.exe
```

Puis `Ctrl + ²` pour dicter.

## Stack

| Composant | Choix |
|---|---|
| Langage | C# 12 / .NET 8 |
| Interface | WPF |
| Moteur ASR | Parakeet TDT 0.6B v3 (int8) via sherpa-onnx |
| Détection de parole | Silero VAD |
| Audio | NAudio / WASAPI |
| Installeur / MAJ | Velopack (installeur léger + auto-update) — l'ancien Inno Setup 6 reste dans le dépôt mais est **déprécié** |

Exécution **CPU uniquement**. Aucun GPU requis.

## Configuration requise

- Windows 10 build 17763 ou supérieur, x64
- Processeur Intel 6ᵉ génération (Skylake) ou équivalent AMD
- 8 Go de RAM minimum, 16 Go confortable
- 1,5 Go d'espace disque
- Visual C++ Redistributable 2015-2022 (x64)

## Licences

| Élément | Licence |
|---|---|
| sherpa-onnx | Apache-2.0 |
| Parakeet TDT v3 | CC-BY-4.0 |
| Silero VAD | MIT |
| NAudio | MIT |
| H.NotifyIcon.Wpf | MIT |
| SharpZipLib | MIT |

## Voir aussi

[Handy](https://github.com/cjpais/Handy) — projet équivalent en Rust/Tauri, MIT, multiplateforme. Couvre environ 70 % du même périmètre. À considérer avant de repartir de zéro.
