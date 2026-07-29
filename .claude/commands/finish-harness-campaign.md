---
description: Clôture guidée d'une campagne du harness — vérification du fini, relecture des commits par lot, restes humains, rangement
---

Tu déroules la clôture d'une campagne du harness (la liste « À la fin de la campagne » de `harness/CLAUDE.md`), en vérifiant au lieu de croire sur parole.

## 1. Vérifier la réalité du « fini »

- Toutes les cases de `harness/TODO.md` cochées ? `harness/status.txt` à COMPLETE ? Sinon : dis précisément ce qui manque et renvoie vers `/harness-status` ou `/start-harness-loop` — ne clôture pas une campagne inachevée sans accord explicite.
- Propose de re-vérifier les tests toi-même (avec confirmation — ça tue VoxLocal) :
  `Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue` puis
  `& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test Tests\VoxLocal.Tests.csproj`.
  Compare le nombre de tests au point de départ noté dans `harness/SPEC.md` : il doit avoir AUGMENTÉ.

## 2. Relecture des commits, lot par lot

- `git log --oneline --reverse` depuis le début de la campagne ; regroupe par identifiant de tâche (`[A2]`, `[B3]`…). Pour chaque lot : les commits, les tests ajoutés, les entrées d'Annexe D consommées.
- Vérifie dans `docs/SPEC.md` que la numérotation d'Annexe D est continue (sans trou ni collision) et que chaque lot livré a son encadré de correction — c'est un critère d'acceptation de la campagne.
- Signale tout commit de la période sans identifiant de tâche : il doit s'expliquer.

## 3. Le reste-à-faire humain

Extrais de `harness/BUGS.md` la liste « Reste-à-faire humain » ET les défauts découverts en route ; rends-en une liste d'actions claire et ordonnée pour l'utilisateur (vérifications au micro, décisions produit en attente, mesures). C'est le livrable principal de la clôture : rien ne doit s'y perdre.

## 4. Rangement (chaque étape avec accord explicite)

- Relancer VoxLocal : `bin/Release/net8.0-windows/win-x64/VoxLocal.exe`, et rappeler la recette rapide au micro (une dictée, une bulle, une retouche).
- Proposer : garder `harness/` pour une campagne future (`/new-harness-campaign`) ou le supprimer. La suppression est une décision de l'utilisateur — jamais d'office ; rappeler que l'historique git conserve tout.
- Proposer un commit de clôture si des fichiers de `harness/` restent modifiés non commités.

## 5. Bilan final

Chiffres : tours joués, commits produits, tests avant/après, entrées d'Annexe D consommées — puis la liste des actions humaines restantes (§3).
