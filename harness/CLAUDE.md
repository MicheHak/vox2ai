# harness/ — pilotage de la campagne de correction (audit du 29/07/2026)

Ce dossier pilote l'exécution en boucle autonome des lots de
`docs/AUDIT-2026-07-29.md` (§3 : plan ; §6 : mode d'emploi par lot). Il est
volontairement **hors** de l'arborescence §4.1 de la spec : c'est de
l'outillage de campagne, pas du produit — à retirer une fois la campagne finie.

## Les fichiers

| Fichier | Rôle | Qui écrit |
|---|---|---|
| `SPEC.md` | l'objectif GELÉ et ses critères d'acceptation | personne (sha vérifié) |
| `TODO.md` | les tâches, ordonnées, à cocher | l'agent (coche, ajoute — ne supprime jamais) |
| `PROGRESS.md` | journal de bord, une ligne par tour | l'agent |
| `DECISIONS.md` | décisions d'architecture prises en route | l'agent |
| `BUGS.md` | défauts hors tâche + reste-à-faire humain | l'agent |
| `status.txt` | `IN_PROGRESS` ou `COMPLETE` (revendication, vérifiée par la boucle) | l'agent |
| `prompt.md` | la consigne envoyée à chaque tour | personne |
| `loop.sh` | le moteur (Git Bash) | personne |
| `logs/` | sortie de chaque tour (`*.log`, hors git) | la boucle |

## Lancer

```bash
# Git Bash, depuis la racine du dépôt (ou n'importe où) :
./harness/loop.sh --check      # préflight seul (outils, tests jouables)
./harness/loop.sh              # la campagne
MODEL=opus ./harness/loop.sh   # avec Opus
MAX_TURNS=6 ./harness/loop.sh  # une session courte
```

Six commandes Claude Code pilotent ce dossier (`.claude/commands/`), dans
l'ordre du cycle de vie :

| Commande | Rôle |
|---|---|
| `/prepare-plan-to-harness-loop <plan>` | convertit un `docs/PLAN-*.md` en lot compatible (décisions tranchées d'abord, étapes humaines dans `BUGS.md`, lot ajouté en fin de `TODO.md`) |
| `/start-harness-loop` | état des lieux, avertissements, préflight, lancement en arrière-plan, bilan de fin |
| `/harness-status` | tableau de bord en lecture seule + diagnostic d'arrêt |
| `/stop-harness-loop` | arrêt propre (processus + verrou) — au pire le tour en cours est perdu |
| `/finish-harness-campaign` | clôture : vérification du fini, relecture des commits par lot, reste-à-faire humain |
| `/new-harness-campaign` | réamorce le harness pour un nouvel objectif (archive git, SPEC/TODO neufs, `PROTECTED` et `prompt.md` ajustés) |

⚠ Chaque tour **tue VoxLocal.exe** pour compiler (instance unique + verrous).
Lancer quand on ne dicte pas ; relancer l'app à la fin
(`bin/Release/net8.0-windows/win-x64/VoxLocal.exe`).

## Invariants tenus par la boucle

- `harness/SPEC.md` et `docs/AUDIT-2026-07-29.md` sont immuables (sha).
- Le nombre de tests découverts ne descend jamais.
- Le nombre de lignes-cases de `TODO.md` ne descend jamais.
- BOM UTF-8 intact sur `scripts/*.ps1` et `installer/VoxLocal.iss`.
- 3 tours sans commit ⇒ arrêt. `COMPLETE` ⇒ re-vérifié par la boucle.
- L'agent tourne avec un refus nominal des outils réseau/MCP (`DISALLOWED`
  dans `loop.sh`) — la denylist est la seule barrière (§7.14.4 du dépôt).

## À la fin de la campagne

1. Relire les commits lot par lot (`git log --oneline`, identifiants `[A2]`…).
2. Dérouler le reste-à-faire humain listé dans `BUGS.md` (lots H et I,
   vérifications manuelles).
3. Relancer VoxLocal, dérouler une recette rapide au micro.
4. Supprimer `harness/` (ou le garder pour une campagne future).
