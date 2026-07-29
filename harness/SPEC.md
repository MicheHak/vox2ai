# Objectif gelé — campagne de correction de l'audit du 29/07/2026

> Ce fichier est IMMUABLE (sha vérifié par `loop.sh`). Il définit le « fini ».
> Le mode d'emploi détaillé de chaque lot vit dans `docs/AUDIT-2026-07-29.md`
> §6 (immuable aussi) ; les constats et preuves au §2 du même fichier.

## Périmètre

Exécuter les lots **A, B, C, D, E, F, G, J, K, L, M** du plan §3 de l'audit,
dans l'ordre de `TODO.md`. Les lots **H** (veille — vérification manuelle au
micro) et **I** (presse-papiers Windows — décision produit en attente) sont
**exclus** : ils appartiennent à un humain et sont consignés dans `BUGS.md`.

## Critères d'acceptation (tous nécessaires pour `COMPLETE`)

1. Toutes les cases de `TODO.md` sont cochées.
2. `dotnet build VoxLocal.csproj -c Release` : **0 avertissement** — et après le
   lot L, avec les analyseurs actifs et `TreatWarningsAsErrors`.
3. `dotnet test Tests/VoxLocal.Tests.csproj` : **100 % vert**, avec un nombre de
   tests **strictement supérieur** au départ (273) — chaque lot ajoute les siens.
4. `docs/SPEC.md` porte, pour chaque lot livré, son encadré de correction et son
   entrée d'Annexe D (numérotation continue à partir de 141, sans trou ni
   collision — le numéro réellement pris est consigné dans `PROGRESS.md`).
5. Aucun fichier interdit touché : `scripts/*.ps1`, `installer/*.iss`,
   `harness/SPEC.md`, `docs/AUDIT-2026-07-29.md`.
6. Aucun appel réseau effectué, aucun auto-test facturé lancé.

## Acceptation par lot (résumé — le détail fait foi au §6 de l'audit)

- **A** : les horloges d'une bulle non-récente au repos s'arrêtent après la
  transition (dégel au survol / `SetLiving(true)` / retouche, ré-armement après
  un déplacement) ; `StartPulse` ne démarre plus en mouvement réduit ; test
  d'horloges arrêtées/reparties.
- **B** : journal tolérant à la fermeture ; dispose du moteur sous ses verrous
  avec attente bornée de la finalisation ; `TeardownOnce` joué aussi sur
  `OnExit`/`SessionEnding` ; garde du retéléchargement ; processus agents
  enregistrés et tués ; `_flashTimer` arrêté.
- **C** : dialogue de consentement à l'activation de la retouche IA (motif du
  lot 20, refus = aucun changement d'état) ; migration `Sanitize` pour les
  installations déjà activées.
- **D** : `Logger.Error` n'inclut le message d'exception que pour une liste
  close de familles sûres ; plus aucun `ex.Message` brut à l'écran (6 sites).
- **E** : délimiteurs à nonce pour texte/instruction (construction extraite en
  fonctions pures testées) ; descriptions d'outils MCP assainies façon
  `SanitizeTerm`.
- **F** : cinq décisions extraites pures et testées — cascade §7.13.4,
  `VerifyOutcome`/`DivergingFields`, `TryReadJson`, `IsTextEntry`,
  `LocateCandidates` — sans changement de comportement.
- **G** : copie des partiels hors verrou ; drain hors de la boucle par bloc ;
  compaction LOH en fin de session ; sons marshalés hors du fil audio.
- **J** : helper d'échelle unique ; `MakeNoActivateToolWindow` ;
  `SettingsBounds` (doublons seulement, jamais les divergences voulues) ;
  trois pièges de lecture retirés.
- **K** : découpe en `partial class` par régions — déplacement pur,
  constructeurs intacts, commentaires Annexe D transportés.
- **L** : `.sln`, `global.json`, `Directory.Build.props`, `.editorconfig` ;
  54 sites d'analyseurs traités ; `TreatWarningsAsErrors` actif.
- **M** : message post-mortem exact de la garde d'invocation ; refus nominal
  des outils d'écriture connus pendant la découverte ; `ActionsBarrierTests`
  verts + tests neufs.

## Ce que « fini » ne couvre PAS (reste humain, voir `BUGS.md`)

Lot H (veille/reprise au micro), lot I (décision + Win+V), la mesure mémoire
P5 après le lot G, la relecture des commits lot par lot, la recette au micro,
et la relance de VoxLocal.
