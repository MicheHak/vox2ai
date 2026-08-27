# Objectif gelé — campagne « mémoire-perf »

> Ce fichier est IMMUABLE (son empreinte est vérifiée par `loop.sh` à chaque
> tour ; le réécrire arrête la campagne en code 2). Il définit le « fini ».

## Périmètre

Exécuter les lots **A** (cycle de vie natif et COM) et **E** (bornes de volume
et rétentions conditionnelles) du plan `docs/PLAN-25-AUDIT-MEMOIRE-PERF.md`
(audit mémoire/performance du 27/08/2026, contre-audit croisé intégré — les
verdicts sont en §6 du plan). Le document de référence est GELÉ
(`PROTECTED_FILES` de `project.sh`).

Les lots **B** (protocole de mesure humain), **C** (cadence de la compaction
LOH) et **D** (politique mémoire de l'instance partielle, gel de la bulle
vivante) sont **HORS périmètre** : gelés derrière les mesures du lot B et des
amendements de spec (§5 du plan). Aucune tâche ne doit y toucher.

## Critères d'acceptation (tous nécessaires pour `COMPLETE`)

1. Toutes les cases de `TODO.md` sont cochées.
2. La suite de tests passe à 100 %, avec un nombre de tests **strictement
   supérieur** au départ (mesuré au lancement : 440, suite verte 440/440 le
   27/08/2026).
3. La compilation ne produit aucun avertissement (analyseurs actifs,
   `TreatWarningsAsErrors`).
4. Les amendements de spec des tâches [A1] et [E1] existent dans `docs/SPEC.md`
   (encadrés « Correction … (plan 25, 27/08/2026) ») avec leurs entrées
   d'Annexe D.
5. Aucun fichier interdit touché (cf. `PROTECTED_FILES` de `project.sh`).

## Ce que « fini » ne couvre PAS (reste humain, voir `BUGS.md`)

- Lot B du plan : surveillance mémoire 2-3 h d'usage réel, zoom GC
  (`dotnet-counters`), CPU au repos avec/sans bulle ouverte — micro et œil
  humain, jamais la boucle.
- Lots C et D : décisions de spec (§5.5.1, §5.5.3/§5.8, §7.11.3) et mesures
  préalables.
- Relecture des commits de la campagne, recette rapide au micro, relance de
  VoxLocal.
