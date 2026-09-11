# Défauts trouvés hors tâche & reste-à-faire humain — « audit Astra »

> Deux choses, volontairement au même endroit : c'est la file d'action de
> l'humain quand la campagne se termine.
>
> 1. **Défauts découverts hors tâche** — l'agent les CONSIGNE et ne les corrige
>    pas : une correction non demandée n'est ni testée ni relue.
> 2. **Reste-à-faire humain** — tout ce qui ne passe pas la grille d'une tâche
>    automatisable : vérification à l'œil, recette manuelle, décision produit,
>    appel réseau, publication. À poser D'AVANCE, avant de lancer la boucle.
>
<!-- # lint-ignore-begin : la règle 4 DOIT nommer le dépôt du moteur — c'est son adresse de remontée, pas une dépendance au projet hôte. -->
> La boucle ajoute elle-même une ligne ici quand elle commite un **sauvetage**
> (travail d'un tour coupé, tests verts mais tâche non relue).
>
> ⚠ **Un défaut DU MOTEUR ne se range pas ici — ou pas seulement.** Ce fichier
> est la file de CE projet. Si ce qui cloche vient du harness lui-même (la
> boucle, le préflight, le banc, `init.sh`, une commande, un message trompeur),
> c'est la **règle 4** qui s'applique : ouvrir une **issue GitHub sur
> MicheHak/skill_agent_harness-**, tout de suite. Le corriger ici serait perdu au prochain
> portage (règle 3), et le taire condamne le projet suivant à le redécouvrir.
> Dire ce qui était attendu, ce qui s'est produit, et comment le reproduire.
<!-- # lint-ignore-end -->

## Reste-à-faire humain

Posé le 11/09/2026, avant le premier tour. Référence : `docs/PLAN-AUDIT-ASTRA-2026-09-08.md`.

### AST-04 — installeur et parc installé (hors boucle en entier)

- [ ] Corriger `installer/VoxLocal.iss` (§4, AST-04) : `CurUninstallStepChanged` supprime
      récursivement `{localappdata}\VoxLocal`, qui contient désormais la racine Velopack.
      Ne supprimer que les dossiers réellement possédés, et faire correspondre l'intitulé
      du dialogue aux chemins effectivement supprimés. **Hors boucle** : le fichier est
      dans `BOM_REQUIRED_FILES` (BOM UTF-8 + CRLF vitaux).
- [ ] Traiter le parc déjà installé : son ancien désinstallateur embarque encore le code
      dangereux, et corriger le `.iss` source n'y change rien. Inventaire en **lecture
      seule** d'abord (emplacements, versions, entrées de désinstallation, autostart,
      raccourcis), puis migration ciblée validée sur copie/VM, avec sauvegarde et
      manifeste des fichiers possédés. Ne pas supprimer une clé de registre par
      ressemblance de nom ni une racine partagée.
- [ ] Recette VM (§4, AST-04) : Inno seul, Velopack seul, les deux, installation
      partielle ; accepter puis refuser le nettoyage ; démarrage Windows et raccourcis
      visant le bon exécutable ; réexécution de la migration sans effet destructeur ;
      rollback essayé et documenté.

### AST-13 — hébergement et recette de mise à jour

- [ ] Constater l'état réel du flux en **lecture seule**, depuis un poste sans session
      GitHub : un 404 anonyme ne distingue pas dépôt privé, asset absent et mauvais
      chemin — vérifier chacun. La boucle ne fait que préparer le code ([C1]).
- [ ] Décider du canal de distribution des binaires (les sources peuvent rester privées).
      **Jamais de PAT GitHub embarqué** dans le binaire ou les réglages.
- [ ] Recette N ⇒ N+1 : installation N, découverte, téléchargement, fermeture, démarrage
      N+1 ; paquet interrompu/invalide et N toujours utilisable ; rollback avec
      compatibilité des réglages et des modèles. Tant qu'elle manque, AST-13 est
      « préparé », pas « corrigé ».
- [ ] Définir la migration des clients qui ne peuvent plus apprendre la nouvelle URL
      (installateur manuel de transition, ou ancien canal encore joignable).
- [ ] Vérifier les API de la version Velopack épinglée avant d'ajouter timeout,
      signature, rollback ou appel d'update — ne pas extrapoler depuis une version plus
      récente.

### Empreintes et vérifications qui exigent le réseau

- [ ] Relever sur une source fiable les empreintes officielles de Parakeet et de Silero
      et les figer dans le dépôt. La tâche [F2] pose le point d'accroche ; **l'agent n'a
      pas le droit d'inventer un hash**.
- [ ] AST-02 : si la voie « écriture indisponible » doit un jour être levée, vérifier sur
      la documentation du CLI **réellement installé** qu'un mécanisme de permission
      préventif existe et est officiellement documenté. Aucun flag inventé. C'est la
      condition d'une passerelle ou d'un adaptateur déterministe.

### Recette Windows réelle (§6.2 du plan) — aucune de ces lignes n'est testable en boucle

- [ ] Dictée courte et longue, annulation en `Processing`, micro débranché.
- [ ] Dictée continue : plusieurs phrases, au-delà de 55 s, arrêt et veille système.
- [ ] Retouches successives, hooks toujours actifs après chacune, changement de cible ;
      double-Ctrl, Échap et molette encore vivants après la remise (contrôle d'AST-07).
- [ ] Deux sollicitations MCP et une dictée humaine concurrentes ; annulation du client
      (contrôle d'AST-01) ; recette pipe réelle avec des clients qui cessent de lire
      (contrôle d'AST-08, le seul moyen de prouver le contrat de livraison retenu).
- [ ] Réseau lent ou coupé : la correction restitue le texte d'origine, l'UI répond.
- [ ] Modèle : annulation, interruption d'installation, reprise et rollback.
- [ ] Paramètres et historique : écriture refusée, UI honnête, reprise après
      rétablissement du disque (contrôle d'AST-10).

### Clôture

- [ ] Reporter dans le §7 du plan Astra le journal de passage par AST (état, commit,
      test révélateur, preuve). Le plan est gelé pendant la campagne : les preuves
      s'accumulent dans `PROGRESS.md`.
- [ ] Notes de release : effets utilisateur, compatibilité et migration nécessaires —
      en particulier le retrait de l'écriture MCP (AST-02), qui est un changement de
      fonctionnalité visible.
- [ ] Vérifier qu'aucun résultat de test d'une autre session n'a été commité :
      `Tests/TestResults/` apparaissait non suivi après l'audit du 08/09.

## Défauts découverts hors tâche

<!-- Format : - [ ] **titre** (fichier:ligne) — ce qui cloche, ce qu'on attendait -->
- [ ] **Résidu d'[A3] : la position VAD reste sur l'objet session** (Core/TranscriptionSession.cs)
      — `_speechSeen`, `_firstSpeechSample` et `_currentSegmentStart` sont encore des champs
      réarmés par `TryStart`, et la boucle des aperçus les relit pour calculer son intervalle
      et ses bornes. Sans conséquence mémoire : les bornes sont bridées par le tampon du
      CONTEXTE (`ctx.Audio`, `ctx.AudioBase`, `ctx.SessionSamples`) et la publication est
      fermée par `ctx.CanPublishPartial`. Reste une lecture croisée à trancher en [A4], avec
      le reste du cycle de vie.
      **Tranché en [A4] : laissé tel quel, la lecture croisée n'est plus atteignable.** Le
      refus de `RefuseNewSession` interdit à `TryStart` de s'exécuter tant qu'un worker de la
      session précédente est en vol (`ctx.HasLiveWorkers`) : plus personne ne peut réarmer ces
      champs sous les pieds d'un aperçu ou d'une finalisation attardés. Les déplacer serait un
      refactor sans défaut à corriger — à revoir seulement si la règle du refus change.

- [ ] **Un refus VoxLocal `Blocked` se lit « issue indéterminée »** (Services/ClaudeCodeAgent.cs,
      propriété `Evidence`, §7.14.9) — relevé en [B3], hors tâche, non corrigé. `Evidence` ne
      reconnaît comme « rien n'a démarré » que `NotInstalled` et `NoServerList` ; un refus
      `Blocked` rendu AVANT tout lancement (barrière d'écriture AST-02) retombe donc sur
      `StartedOutcomeUnknown`. Sans conséquence aujourd'hui : `ConsumesRight` exclut déjà
      `Blocked`, `ClosesProposal` aussi, et la barrière ne laisse plus aucune proposition
      porter d'outil. Mais le statut couvre DEUX choses — le refus préalable et la garde
      d'invocation qui, elle, peut survenir après un départ : les séparer demanderait de
      toucher au contrat AST-03 figé en [B2]. À trancher par un humain.


- [x] **Relire le commit de sauvetage `24897f9`** (tour 15) : commité par la
      boucle, tests verts mais tâche non relue — vérifier sur pièces que le
      travail est réellement fini. — RELU au tour suivant : `TextInjector` (STA
      conservé, verrou de sérialisation, revalidation et annulation dans le worker)
      et la chaîne de retouche d'`App.xaml.cs` étaient bons et testés ; il manquait
      les cinq appelants restants et les ponts synchrones, faits en [D1].

- [ ] **Un ensemble de modèle HÉRITÉ n'est jamais purgé après une bascule**
      (Services/ModelDownloader.cs, `ModelSetLayout.ConfirmLoaded`, SPEC §3.4 point 6) —
      relevé en [F2], hors tâche, non corrigé. Les fichiers posés à plat sous
      `models` par une installation d'avant ce contrat n'ont pas de pointeur : après un
      retéléchargement réussi ils restent sur le disque à côté du nouvel ensemble, soit
      ~650 Mo perdus une fois pour toutes. Les purger reviendrait à supprimer des
      fichiers que la bascule n'a pas posés, sur un actif que l'utilisateur ne peut pas
      reconstituer hors ligne : c'est une décision produit (migration explicite, ou
      nettoyage proposé à l'utilisateur), pas un effet de bord de F2.

- [ ] **Trois numéros d'Annexe D sont pris deux fois** (docs/SPEC.md, Annexe D : 61, 121
      et 130) — relevé en [Z2], hors tâche, non corrigé. Antérieur à cette campagne : les
      six lignes sont déjà dans le commit de base `48d2aeb` (entrées du 28/07). Conséquence :
      une citation « Annexe D 121 » est ambiguë, et le dépôt en fait beaucoup (CLAUDE.md,
      commentaires de code). Renuméroter casserait les renvois déjà écrits : c'est une
      décision humaine (suffixer `121bis`, ou fusionner les paires). Les entrées de la
      campagne — 180 à 184 — sont uniques et suivent bien 179 : le critère 5 tient.

- [ ] **Examen non concluant sur G3** (tour 11, examen indisponible après correction) : 1 examen(s), retouches 1.
      Dernier rapport, à trancher à la main — corriger, ou décider que ce ne
      sont pas des retouches :
      ## Constat
      
      **Build** : réussi, 0 avertissement, 0 erreur.
      **Tests** : 1086/1086 verts (`dotnet test`).
      
      **Tâche annoncée** : `RepairNodes` couvre bien tous les nœuds de `Settings` (Audio, Badge, Bubble, Appearance, History, Favorites, Hotkey, Transcription+ContinuousHotkey, SelectionRewrite+Hotkey, Behavior, Ai+Compat, Actions+Servers, Vocabulary+Rules+TechnicalTerms), avec des fabriques dédiées là où le défaut dépend du contexte (Hotkey ×3 selon l'usage, Transcription selon la machine, Behavior selon « réparer n'arme pas »), et `Settings.CreateDefault()` n'est jamais appelée dans le chemin de réparation. `Sanitize` filtre les éléments nuls d'une collection sans perdre les entrées valides. Rien ne réarme un consentement ou une fonction réseau.
      
      J'ai vérifié le code au-delà de la simple lecture : j'ai temporairement retiré des lignes de garde de `RepairNodes` une par une et rejoué la suite complète pour voir ce qui casse réellement (fichier restauré ensuite, `git status` propre, rebuild confirmé identique).
      
      - Retirer les gardes `Ai.Compat`, `SelectionRewrite.Hotkey`, `Behavior` seul → j'ai écrit des cas ad hoc (`ai.compat: null` avec `ai` par ailleurs rempli, `selectionRewrite.hotkey: null`, `behavior: null` seul) : le code réel s'en sort sans crash. Ces chemins sont corrects même si peu testés par la suite committée.
      - Retirer les gardes `s.Bubble ??= new BubbleSettings();` et `s.Favorites ??= new FavoritesSettings();` → **les 1086 tests restent tous verts**. Aucun test, ni dans `SettingsRepairTests.cs` ni ailleurs dans `Tests/`, ne fait jamais passer `"bubble": null` ou `"favorites": null` par `Sanitize`/`Load` (même le fixture `JsonAbime`, pourtant conçu pour « abîmer un peu de tout », ne les inclut pas).
      
      Le code de réparation pour ces deux nœuds est vraisemblablement correct (garde `??=` triviale), mais la tâche exigeait explicitement une preuve « chaque section nulle séparément puis plusieurs à la fois » pour **chaque nœud** — et pour Bubble et Favorites, cette preuve n'existe pas : un régresseur qui supprimerait ces deux lignes ne serait détecté par rien dans la suite actuelle.
      
      AUDIT_VERDICT: RETOUCHES 1
      1. Tests/SettingsRepairTests.cs — `bubble: null` et `favorites: null` ne sont exercés par aucun test (vérifié empiriquement : en retirant `s.Bubble ??= new BubbleSettings();` et `s.Favorites ??= new FavoritesSettings();` de `RepairNodes`, les 1086 tests restent verts) — ajouter ces deux nœuds au fixture `JsonAbime` (ou un fait dédié) avec une assertion sur `s.Bubble`/`s.Favorites` non nuls après `Sanitize`.

