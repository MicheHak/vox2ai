---
description: Arrête proprement la boucle du harness en cours (processus + verrou), en ne perdant au pire que le tour en cours
---

Tu arrêtes la boucle du harness qui tourne. Le travail déjà commité est acquis ; seul le tour en cours peut être perdu, et le prompt du harness sait reprendre un chantier coupé.

## 1. Identifier ce qui tourne

- Pas de `harness/.lock` : a priori rien ne tourne. Vérifie quand même les processus (ci-dessous) ; si rien, dis-le et arrête-toi.
- Processus à chercher (PowerShell `Get-CimInstance Win32_Process`, en lisant TOUJOURS `CommandLine`) : le `bash` qui exécute `loop.sh`, et son agent `claude -p … --dangerously-skip-permissions`. **Ne touche JAMAIS** à la session Claude interactive de l'utilisateur ni au pont MCP de VoxLocal (`--mcp-stdio`, §2.5 du dépôt) — la ligne de commande discrimine, pas le nom.
- Si la boucle avait été lancée par `/start-harness-loop` dans CETTE session : préfère `TaskStop` sur la tâche d'arrière-plan, puis passe au §3.
- `.lock` présent mais aucun processus : verrou orphelin — passe directement au §3.

## 2. Avertir, confirmer, tuer

Avant d'agir, rappelle (AskUserQuestion) : tuer en plein tour abandonne le travail non commité du tour en cours (récupérable — le prochain tour applique la procédure « chantier ouvert » : terminer si les tests passent, sinon `git checkout -- .`) ; l'alternative douce est d'attendre la fin du tour (jusqu'à 30 min).

Après confirmation : `taskkill /PID <pid du bash de loop.sh> /T /F` — le `/T` emporte tout l'arbre (`timeout`, `claude`, `node`).

## 3. Nettoyer et rendre compte

- `rmdir harness/.lock` (le trap de `loop.sh` ne joue pas sur un kill brutal).
- `git status --porcelain` : s'il reste un chantier ouvert, dis-le — ne le résous PAS toi-même, le prochain tour de la boucle tranchera.
- Bilan : dernières lignes de `PROGRESS.md`, dernier log, commits produits. Rappelle que `/start-harness-loop` reprendra exactement où la campagne s'est arrêtée, et que VoxLocal est probablement arrêté (le relancer s'il faut dicter : `bin/Release/net8.0-windows/win-x64/VoxLocal.exe`).
