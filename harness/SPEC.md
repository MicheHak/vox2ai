# Objectif gelé — campagne « onboarding »

> Ce fichier est IMMUABLE (son empreinte est vérifiée par `loop.sh` à chaque
> tour ; le réécrire arrête la campagne en code 2). Il définit le « fini ».

## Périmètre

Livrer le **parcours de premier lancement** de `windows/docs/PLAN-31-ONBOARDING.md` — sept
écrans plus un écran d'attente conditionnel et trois écrans de panne — et, avec lui,
la **localisation réelle de l'interface en français et en anglais**, ainsi que la
**reprise par en-tête `Range`** d'un téléchargement de modèle interrompu.

Le plan est **GELÉ**. Lire, et rien d'autre : son **§2** (les décisions, elles priment
sur toute meilleure idée trouvée en route), le **§ de la fiche que la tâche cite**, le
**§4** (ce qui a été écarté — ne pas y revenir), le **§5** (les points durs) et le
**§7** (ce que le plan ne fait pas). Les maquettes font foi sur le rendu :
`windows/docs/maquettes/onboarding/`.

**Quatre décisions ont été tranchées par l'utilisateur le 13/09/2026, avant le premier
tour. Elles priment sur tout :**

1. **La langue** — l'interface passe réellement en deux cultures, `fr` neutre et `en`.
   Ni le sélecteur retiré, ni une langue de dictée. Les **journaux, commentaires,
   commits et noms de tests restent en français** : la convention du dépôt n'est
   amendée que pour les chaînes **visibles** (§2.2 du plan).
2. **L'écran ④** — la première dictée est démontrée par **écoute de la session**,
   sans injection. `TextInjector`, le presse-papiers et `FocusProbe` ne sont pas sur
   ce chemin. Écartée : l'injection réelle dans un champ de l'écran, parce que sa
   preuve serait une recette humaine (§2.8).
3. **L'écran ⑤** — le parcours va jusqu'à la **saisie de la clé API**, chiffrée par
   `CredentialStore.Save(providerId, cle)`. **Aucun appel réseau** depuis le parcours,
   donc aucun bouton « Vérifier la clé » : la validation se fait au premier usage réel
   (§2.7).
4. **La reprise `Range`** entre dans le périmètre, avec le partiel logé **hors des
   stagings**, dans `models\.partial\` — pour que le contrat transactionnel d'AST-09b
   (§3.4, Annexe D 184) reste littéralement inchangé (§2.6).

## Critères d'acceptation (tous nécessaires pour `COMPLETE`)

1. Toutes les cases de `TODO.md` sont cochées.
2. La suite de tests passe à 100 %, avec un nombre de tests **strictement supérieur**
   au départ (base du 13/09/2026 : **1087**, 0 échec — scellée par `loop.sh --check`).
3. La compilation `Release` ne produit **aucun avertissement**, sans affaiblir les
   analyseurs ni `TreatWarningsAsErrors`.
4. **Deux tests-gardes de localisation existent et passent** : (a) parité des clés
   entre `fr` et `en`, aucune valeur vide, aucune clé orpheline ; (b) **aucun littéral
   visible en dur** ne subsiste dans `UI/*.xaml` ni dans les appels d'interface
   recensés. Sans (b), la localisation se défait au premier lot suivant.
5. Chaque écran du parcours est fermé par **au moins un test qui échoue sans son
   code** : la décision de chaque écran est une **fonction pure** (`NextStep`,
   `MicCheck.Verdict`, `TrialVerdict`, parité du catalogue, classement de la reprise),
   testée sans micro, sans réseau et sans fenêtre.
6. **Aucun appel réseau, aucun téléchargement réel, aucune écriture chez un tiers** :
   les transports passent par des doubles. Aucune clé API réelle dans une fixture, un
   test, un journal ou un commit.
7. `windows/docs/SPEC.md` porte les contrats définitifs — **§17** (parcours de premier
   lancement), **§18** (langues de l'interface), l'**exception bornée** au langage
   Glass du §7.10, le contrat de reprise au §3.4, le nœud `onboarding` au §10.1 — et
   une entrée neuve en **Annexe D**, au prochain numéro **réellement libre**, vérifié
   dans l'Annexe D elle-même (la 184 est prise). Aucune section contradictoire.
8. **Le chemin « modèle absent alors que le parcours est terminé » reste distinct** du
   parcours de premier lancement, et un test le prouve : une installation déjà faite
   dont le modèle a disparu ne revoit pas les sept écrans.
9. `onboarding.completed` ne s'écrit **jamais** sans un `PersistResult` réussi : un
   test prouve qu'une écriture ratée ne s'annonce pas « c'est prêt ».
10. Aucun fichier interdit touché (cf. `PROTECTED_FILES` et `BOM_REQUIRED_FILES` de
    `project.sh`).

## Ce que « fini » ne couvre PAS (reste humain, voir `BUGS.md`)

- **La qualité de la traduction anglaise.** La boucle garantit la parité des clés et
  l'absence de valeur vide ; elle ne garantit pas que l'anglais est juste. ~700
  chaînes à relire.
- **Toute la recette réelle** : micro réel, refus de confidentialité Windows, touche
  captée par une autre application, coupure de connexion à mi-téléchargement, reprise
  `Range` sur une vraie coupure, disque plein, rendu du dégradé animé à l'œil.
- **La transposition visuelle** : les maquettes sont du HTML, la cible est WPF. La
  boucle livre la structure et le comportement ; l'accord fin du rendu est humain.
- **`installer/VoxLocal.iss` et le parc installé** — AST-04, toujours ouvert.
- **Les empreintes officielles du modèle** (§3.4 point 4) : ne jamais inventer un hash.
- **Le sort du sélecteur de langue dans Paramètres › Apparence** et celui de
  `ModelDownloadWindow` : décisions produit, à trancher après la recette.
