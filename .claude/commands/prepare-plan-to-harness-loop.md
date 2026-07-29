---
description: Convertit un plan (docs/PLAN-*.md) en lot de tâches compatibles avec la boucle du harness
argument-hint: <chemin du plan, ex. docs/PLAN-20-CORRECTION-IA-DICTEE.md>
---

Tu convertis un plan du dépôt en lot de tâches exécutables par la boucle autonome du harness (`harness/loop.sh`). Plan visé : `$ARGUMENTS` (si vide : liste les `docs/PLAN-*.md` et demande lequel préparer).

## 0. Garde-fous avant tout

- Si `harness/.lock` existe : une boucle tourne — ne modifie AUCUN fichier de `harness/`. STOP.
- Lis, dans l'ordre : le plan visé, `harness/CLAUDE.md`, `harness/SPEC.md`, `harness/prompt.md`, `harness/TODO.md`, puis le `CLAUDE.md` racine. Le format et les invariants du harness font foi.
- ⚠ Certains plans sont caducs ou déjà livrés (lis l'encadré de tête du plan — ex. PLAN-19 décision D1 caduque, PLAN-LOT14 déjà livré). Vérifie le statut avant de convertir quoi que ce soit.

## 1. La grille de compatibilité

Une étape du plan est COMPATIBLE harness seulement si TOUTES ces conditions tiennent :

- c'est une modification de code (C#, XAML, tests) ou de documentation (`docs/SPEC.md`, commentaires) du dépôt ;
- elle est vérifiable dans le tour même par `dotnet build` (0 avertissement) + `dotnet test` — idéalement un test qui échoue sans le changement et passe avec ;
- elle tient en un tour d'agent (~30 échanges max) — sinon découpe-la en sous-tâches qui tiennent chacune en un tour ;
- aucune décision produit non tranchée dedans — une tâche n'est jamais un choix ouvert ;
- AUCUN appel réseau (`gh`, `vpk`, `curl`, API, MCP), AUCUN lancement de `VoxLocal.exe`, aucune frappe ni dictée réelle ;
- elle ne touche NI `scripts/*.ps1` NI `installer/*.iss` (BOM vital) NI `harness/SPEC.md` NI `docs/AUDIT-*.md` (gelés).

Tout le reste est HUMAIN : décisions, commandes réseau et de release, vérifications manuelles (micro, réinstallation, journal en conditions réelles), toute édition des `.ps1`/`.iss`.

## 2. Trancher les décisions d'abord

Extrais toutes les décisions en attente du plan (sections « décisions », options a/b/c, arbitrages ouverts). Fais-les trancher par l'utilisateur (AskUserQuestion) AVANT d'écrire la moindre tâche, et consigne chaque choix dans le plan lui-même (encadré « Décision du <date> : … »). L'agent en boucle ne peut poser aucune question : une tâche qui embarque un choix ouvert le fera décider à la place de l'utilisateur.

## 3. Trier et rendre le verdict

Classe chaque étape du plan : compatible / humaine. Présente le tri à l'utilisateur AVANT d'écrire :

- Si RIEN n'est compatible (cas des plans purement opérationnels, ex. PLAN-23) : dis-le, propose l'exécution interactive en session normale, et n'écris RIEN.
- Sinon, demande confirmation d'écrire le lot. Si `TODO.md` contient déjà des tâches non cochées d'une autre campagne, signale que les nouvelles passeront APRÈS (l'ordre est contractuel) et propose l'alternative d'attendre la fin de la campagne en cours.

## 4. Écrire le lot (après accord seulement)

- **`harness/TODO.md`** : ajoute une section À LA FIN, sans modifier ni supprimer aucune ligne existante (invariant de la boucle : le nombre de cases ne descend jamais). Prends la première lettre de lot libre (l'audit occupe A–M). En-tête : `## Lot <lettre> — <titre> (mode d'emploi : <chemin du plan> §x — HORS audit, ne pas chercher ce lot dans docs/AUDIT-*.md)`. Tâches numérotées `<lettre>1`, `<lettre>2`… Chaque ligne est autoportante : le § précis du plan, les fichiers touchés, le critère de vérification (le test). Si le lot change un comportement observable : la première tâche est l'amendement de `docs/SPEC.md` + entrée d'Annexe D au prochain numéro libre (règle n° 1 du dépôt).
- **`harness/BUGS.md`** : ajoute les étapes humaines dans « Reste-à-faire humain », avec renvoi au plan — la boucle ne doit PAS les traiter.
- **`harness/SPEC.md`** : n'y touche QUE si la campagne n'a pas commencé (`PROGRESS.md` encore vide) ET avec l'accord explicite de l'utilisateur (ajouter le lot au périmètre et aux critères d'acceptation). Si la campagne a déjà tourné : n'y touche pas — le critère « toutes les cases de TODO.md cochées » couvre mécaniquement le nouveau lot ; note-le dans le rapport.
- Optionnel (le proposer) : ajouter le plan au tableau `PROTECTED` de `harness/loop.sh`, pour qu'il soit gelé par sha pendant la campagne comme l'audit l'est.

## 5. Rapport final

Un tableau en trois parties : tâches ajoutées (avec leur critère de vérification) / restes humains consignés dans `BUGS.md` / décisions tranchées et où elles sont consignées. Rappelle que la campagne se lance ensuite avec `/start-harness-loop`.
