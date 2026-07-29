---
description: Reconfigure le harness pour une NOUVELLE campagne (objectif gelé, TODO neuf, archivage de l'ancien), sans toucher au moteur
argument-hint: [document de référence, ex. docs/PLAN-XX.md ou docs/AUDIT-YYYY-MM-DD.md]
---

Tu prépares le harness pour une nouvelle campagne. Document de référence proposé : `$ARGUMENTS` (si vide, demande : un plan, un audit, ou une description de l'objectif).

## 0. Garde-fous

- `harness/.lock` présent : une boucle tourne — STOP, ne touche à rien.
- Si la campagne actuelle n'est PAS terminée (cases non cochées dans `harness/TODO.md`) : le dire, et n'écraser qu'avec un accord explicite de l'utilisateur (l'état abandonné restera dans git). Sinon, suggérer d'abord `/finish-harness-campaign` si la clôture n'a pas été faite.

## 1. Recueillir et durcir l'objectif

- L'objectif doit se traduire en critères d'acceptation **vérifiables par la boucle** : `dotnet build` (0 avertissement) + `dotnet test` (100 % vert, nombre de tests en hausse). Passe chaque élément par la grille de compatibilité de `/prepare-plan-to-harness-loop` (§1) : ce qui ne la passe pas va d'avance dans le « reste-à-faire humain » de `BUGS.md`, pas dans `TODO.md`.
- Toute décision ouverte se tranche MAINTENANT avec l'utilisateur (AskUserQuestion) — l'agent en boucle ne peut poser aucune question.

## 2. Archiver l'existant

Commiter l'état courant de `harness/` avant toute réécriture : `git add harness && git commit -m "harness : clôture de la campagne <nom> avant réamorçage"`. C'est l'archive — pas de copie de fichiers à côté.

## 3. Réécrire les fichiers de pilotage (mêmes formats que l'existant)

- `SPEC.md` : le nouvel objectif GELÉ — périmètre, critères d'acceptation numérotés (dont le nombre de tests de départ mesuré), ce que « fini » ne couvre pas.
- `TODO.md` : les nouvelles tâches, ordonnées (mêmes règles d'écriture que `/prepare-plan-to-harness-loop` §4 : tâches autoportantes, une par tour, spec d'abord si le comportement change).
- `PROGRESS.md`, `DECISIONS.md`, `BUGS.md` : repartir des gabarits vides (mêmes en-têtes), en posant D'AVANCE le reste-à-faire humain connu dans `BUGS.md`.
- `status.txt` : `IN_PROGRESS`.

## 4. Ajuster le moteur — UNIQUEMENT deux points, rien d'autre

- Le tableau `PROTECTED` de `harness/loop.sh` : `harness/SPEC.md` + le nouveau document de référence gelé (le préflight exige que chaque fichier protégé EXISTE — retirer l'ancien s'il n'a plus de rôle).
- `harness/prompt.md` : remplacer les références au document de l'ancienne campagne (ex. `docs/AUDIT-2026-07-29.md` et ses §) par le nouveau document de référence. Ne change rien à la procédure elle-même.

## 5. Rendu

Périmètre et critères du nouvel objectif, nombre de tâches, restes humains posés dans `BUGS.md`, fichiers modifiés — puis rappeler : `/start-harness-loop --check` d'abord (préflight), `/start-harness-loop` ensuite.
