---
description: Tableau de bord de la campagne du harness — lecture seule, diagnostic si la boucle s'est arrêtée en erreur
---

Tu rends compte de l'état de la campagne du harness. **Strictement en lecture seule** : tu ne lances rien, ne modifies rien, ne tues aucun processus.

## 1. Collecte

- `harness/.lock` présent ? Si oui, vérifie qu'une boucle tourne VRAIMENT : processus dont la ligne de commande contient `loop.sh` ou `claude -p … --dangerously-skip-permissions` (PowerShell : `Get-CimInstance Win32_Process`, toujours lire `CommandLine` — jamais le seul nom du processus, cf. §2.5 du dépôt). Verrou sans processus = verrou orphelin : le signaler (levée via `/stop-harness-loop`).
- `harness/status.txt` ; compte des cases de `harness/TODO.md` par lot (cochées / total) ; dernières lignes de `harness/PROGRESS.md` ; section « Défauts découverts en route » de `harness/BUGS.md` ; `harness/DECISIONS.md`.
- Dernier log : le `harness/logs/turn-N.log` au N le plus élevé — ses ~30 dernières lignes.
- Commits de la campagne : `git log --oneline` filtré sur les messages portant un identifiant de tâche (`[A2]`, `[B3]`…) ; compte par lot.
- `git status --porcelain` : chantier ouvert (tour coupé) ?

## 2. Rendu

Un tableau de bord bref : statut global (jamais lancée / EN COURS avec processus vivant / arrêtée / COMPLETE), progression par lot (n cochées / total), derniers événements de `PROGRESS.md`, défauts découverts, chantier ouvert éventuel.

## 3. Diagnostic si la boucle s'est arrêtée

Si le dernier log se termine par une ligne `❌` ou que le verrou est orphelin, identifie la cause et la marche à suivre : fichier protégé réécrit → `git checkout --` ; tests ou tâches disparus → inspecter le dernier commit ; 3 tours sans commit → lire le log, la tâche est bloquée ou ambiguë (la découper ou la passer en « humain » dans `BUGS.md`) ; plantages agent → quota/réseau/auth ; BOM perdu → restaurer UTF-8 BOM + CRLF. Le détail des codes est au §4 de `/start-harness-loop`.

## 4. Actions possibles

Termine par ce qui a du sens selon l'état : `/start-harness-loop` (lancer ou reprendre — la boucle repart où elle s'était arrêtée), `/stop-harness-loop` (arrêter proprement), `/finish-harness-campaign` (si tout est coché), `/prepare-plan-to-harness-loop` (ajouter un lot).
