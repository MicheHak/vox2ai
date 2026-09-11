# Objectif gelé — campagne « audit Astra »

> Ce fichier est IMMUABLE (son empreinte est vérifiée par `loop.sh` à chaque
> tour ; le réécrire arrête la campagne en code 2). Il définit le « fini ».

## Périmètre

Corriger les constats **AST-01 à AST-14** de `docs/PLAN-AUDIT-ASTRA-2026-09-08.md`,
dans l'ordre de dépendances de son §3, avec pour chacun un test qui échoue sans le
correctif et passe avec.

Le plan est **GELÉ** : ses fiches du §4 donnent les preuves, les entrelacements et les
tests d'acceptation ; son §5 liste les demi-corrections à ne pas livrer ; son §1.3 liste
les invariants du produit que rien ne doit casser. Aucune tâche ne le réécrit.

**Quatre décisions d'architecture ont été tranchées le 11/09/2026, avant le premier
tour. Elles priment sur toute meilleure idée trouvée en route :**

1. **AST-02** — l'écriture MCP devient **indisponible**, avec une explication produit,
   tant qu'aucun contrôle préventif n'existe. La lecture reste. La passerelle à
   autorisation éphémère et l'adaptateur déterministe sont écartés de CETTE campagne :
   tous deux supposent un transport ou un mécanisme de permission qu'il faut d'abord
   vérifier sur la documentation du CLI réellement installé, ce que l'agent ne peut
   pas faire sans réseau. La décision « visible, pas impossible » du §7.14.5 est révisée.
2. **AST-05** — quand un worker natif dépasse l'attente de finalisation, la session
   **reste en finalisation** et le recognizer concerné **refuse temporairement** un
   nouveau travail. Écartés : le processus d'inférence remplaçable (refonte hors
   d'un tour, non vérifiable sans recette réelle) et l'appartenance par identifiant
   seule (elle ferme le mélange d'état, pas la latence).
3. **AST-08** — l'écriture et la fin de connexion du pipe sont **bornées** par un jeton
   lié à l'arrêt global, et le drainage natif est **retiré**. Aucun changement de
   protocole : un serveur neuf reste compatible avec un pont déjà lancé. L'ACK versionné
   est écarté.
4. **AST-04 et AST-13** — la distribution ne rentre dans la boucle que par sa part
   purement code : configuration de flux injectable et état de vérification observable
   (AST-13). Le script Inno (`BOM_REQUIRED_FILES`), la migration du parc installé et
   toute recette N⇒N+1 sont **hors périmètre** et vivent dans `BUGS.md`.

## Critères d'acceptation (tous nécessaires pour `COMPLETE`)

1. Toutes les cases de `TODO.md` sont cochées.
2. La suite de tests passe à 100 %, avec un nombre de tests **strictement supérieur**
   au départ (mesuré le 11/09/2026 sous un profil DPAPI sain : **856**, 0 échec).
3. La compilation `Release` ne produit **aucun avertissement**, sans affaiblir les
   analyseurs ni `TreatWarningsAsErrors`.
4. Chaque constat traité (AST-01, 02, 03, 05, 06, 07, 08, 09a, 09b, 10, 11, 12, 14, et
   la part code d'AST-13) est fermé par **au moins un test qui échoue sans le
   correctif**. Aucun « corrigé » fondé seulement sur un journal ou sur un état
   `Failed=false`.
5. `docs/SPEC.md` porte les contrats définitifs des comportements changés et une entrée
   neuve en **Annexe D**, au prochain numéro réellement libre, vérifié dans l'Annexe D
   elle-même. Aucune section contradictoire ne subsiste.
6. Tout nouvel assistant de persistance, de preuve d'exécution ou de validation d'URL
   est **branché dans les appels de production**, pas seulement disponible : un test le
   prouve sur le vrai chemin, pas sur un double isolé.
7. Aucune donnée utilisateur dans les fixtures, les rapports, les journaux ou les
   commits. Aucun téléchargement réel, aucun appel réseau, aucune écriture chez un
   tiers : les transports externes passent par des doubles.
8. Aucun fichier interdit touché (cf. `PROTECTED_FILES` et `BOM_REQUIRED_FILES` de
   `project.sh`).

## Ce que « fini » ne couvre PAS (reste humain, voir `BUGS.md`)

- **AST-04 en entier** : la correction du `installer/VoxLocal.iss` et le traitement du
  parc déjà installé (inventaire en lecture seule, migration validée sur VM, rollback,
  neutralisation des anciens désinstallateurs).
- **AST-13 au-delà de la préparation** : l'état réel de l'hébergement, le choix du canal,
  la recette N⇒N+1, le rollback et la migration des clients qui ne peuvent plus
  apprendre la nouvelle URL. Tant que cette recette manque, le constat reste
  « **préparé** », jamais « corrigé ».
- **Les empreintes officielles des modèles** (AST-09b) : l'agent implémente la
  vérification, mais les empreintes de référence doivent être relevées par un humain
  sur une source fiable. Ne pas inventer un hash.
- **Toute la recette Windows réelle du §6.2 du plan** : dictée courte/longue, dictée
  continue > 55 s, veille système, retouches successives, double-Ctrl, Échap, molette,
  deux sollicitations MCP concurrentes, réseau lent/coupé, recette pipe réelle,
  annulation d'installation de modèle.
- La transcription du journal §7 du plan Astra : le plan est gelé, l'agent consigne ses
  preuves dans `PROGRESS.md` et un humain les reporte à la clôture.
- Les notes de release et la synchronisation des plans 23/25 avec les preuves de
  correction.
