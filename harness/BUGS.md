# Défauts trouvés hors tâche & reste-à-faire humain — « onboarding »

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

> Le **reste-à-faire humain** des campagnes antérieures n'est pas repris ici : il
> vit dans `windows/docs/TODO.md` (auto-update et hébergement, AST-04 et le parc
> installé, empreintes officielles du modèle, recette Windows du plan Astra).
> Ne pas le dupliquer — l'y laisser. Les **défauts hors tâche**, eux, n'étaient
> consignés nulle part ailleurs : ils sont reportés ci-dessous.

## Relecture de production du 14/09/2026 — traitée

Une relecture indépendante de `60203bf..f58c706` a conclu que le parcours n'était pas
livrable : 2 bloquants, 12 graves, 7 à corriger, plus les 3 défauts du champ de clé déjà
établis. **Les 24 sont traités**, chacun par un test qui rougit sur le défaut réintroduit.
La correspondance constat → correction → preuve est dans `harness/PROGRESS.md`, section
« Relecture de production du 14/09/2026 » ; les contrats sont au **§17.10** de la spec et
en **Annexe D 186**.

Ce que la relecture laisse ouvert, et qui ne se ferme pas par du code :

- [ ] **Relire les 4 mockups par rapport à ce que le code rend.** `PanneReseau.dc.html` nie
      la reprise `Range`, qui existe ; `Fin.dc.html` montre un « Démarrer avec Windows »
      qui n'est pas dans la spec. Elles n'ont **pas** été retouchées — une maquette
      corrigée pour masquer un écart ne fait plus foi sur rien —, et le §17.10 point 17
      arbitre les divergences. À trancher : mettre les maquettes à jour, ou les archiver.
- [ ] **Recette au micro RÉEL de l'écran ②.** Ce qui est prouvé sans matériel : le verdict,
      la persistance du choix, l'invalidation sur arrêt, le rafraîchissement de la liste,
      l'issue du micro faible. Ce qui ne l'est pas : qu'un vrai débranchement lève bien
      `CaptureStopped`, qu'un vrai branchement lève `DevicesChanged`, et que l'AGC donne
      les niveaux attendus sur le micro AMD très faible de la machine de référence.
- [ ] **Recette de l'appui RÉEL sur le raccourci global** aux écrans ③ et ④. Le routage est
      prouvé (`SignalerAppui` sur la vraie fenêtre), l'arrivée de `WM_HOTKEY` ne l'est pas :
      aucune suite de tests n'enregistre un raccourci système-wide sur la machine.
- [ ] **Recette de la première dictée** : que la session d'essai livre bien son texte à
      l'écran ④ sans rien injecter ailleurs. Les ARGUMENTS sont prouvés (cible nulle, pas de
      repli, pas de sonde) ; l'absence d'effet chez le voisin demande un vrai bureau.
- [ ] **Relecture humaine des 24 chaînes anglaises neuves** de cette série, dans la
      continuité de la relecture des 528 déjà en attente ci-dessous.
- [ ] **Décider du sort de l'appartenance de la capture à l'exécution.** « Ne fermer que ce
      qu'on a ouvert » est prouvé côté vue et par lecture de code côté `MicroDuParcours` ;
      l'éprouver autrement demanderait un vrai micro tenu par une vraie session.

## Dette reportée de la campagne « audit Astra » (11/09/2026)

Quatre défauts consignés par l'agent, **non corrigés**, et qui ne figurent dans
aucun autre fichier de l'arbre. Deux touchent le périmètre de cette campagne :
ils sont signalés comme tels aux tâches concernées.

- [ ] **Un ensemble de modèle HÉRITÉ n'est jamais purgé après une bascule**
      (`Services/ModelDownloader.cs`, `ModelSetLayout.ConfirmLoaded`, §3.4 point 6) —
      relevé en [F2]. Les fichiers posés à plat sous `models\` par une installation
      d'avant le contrat transactionnel n'ont pas de pointeur : après un
      retéléchargement réussi ils restent sur le disque à côté du nouvel ensemble,
      soit **~650 Mo perdus** une fois pour toutes. Les purger reviendrait à
      supprimer des fichiers que la bascule n'a pas posés, sur un actif que
      l'utilisateur ne peut pas reconstituer hors ligne : **décision produit**
      (migration explicite, ou nettoyage proposé), pas un effet de bord.
      ⚠ **Touche le périmètre de [R1]** : ne pas en profiter pour purger au passage.
- [ ] **Trois numéros d'Annexe D sont pris deux fois** (`windows/docs/SPEC.md` : **61, 121,
      130**) — relevé en [Z2], antérieur à la campagne Astra. Une citation
      « Annexe D 121 » est donc ambiguë, et le dépôt en fait beaucoup. Renuméroter
      casserait les renvois déjà écrits : décision humaine (suffixer `121bis`, ou
      fusionner les paires). ⚠ **Touche [S1]** : raison de plus pour vérifier le
      prochain numéro libre DANS l'Annexe D, jamais en se fiant à un sommaire.
- [ ] **Un refus VoxLocal `Blocked` se lit « issue indéterminée »**
      (`Services/ClaudeCodeAgent.cs`, propriété `Evidence`, §7.14.9) — relevé en [B3].
      `Evidence` ne reconnaît comme « rien n'a démarré » que `NotInstalled` et
      `NoServerList` ; un refus `Blocked` rendu AVANT tout lancement retombe sur
      `StartedOutcomeUnknown`. Sans conséquence aujourd'hui (`ConsumesRight` et
      `ClosesProposal` excluent déjà `Blocked`), mais le statut couvre DEUX choses —
      le refus préalable et la garde d'invocation, qui peut survenir après un départ.
      Les séparer toucherait au contrat AST-03 figé en [B2]. À trancher par un humain.
- [ ] **Deux tests connus pour clignoter** (rouges au 1er passage, verts au 2nd),
      vus les 28/08 et 11/09 : `NoteBubbleRestTests.LaBullePlusRecenteNEstJamaisGelee`
      et `NoteBubbleSmokeTests.Le_clic_inserer_ne_gele_pas_la_boucle_de_messages`.
      Ce ne sont **pas** des régressions de cette campagne. Les stabiliser (ou
      documenter leur non-déterminisme) reste à faire.

- [ ] **Retouche d'examen restée ouverte sur [G3]** (`Tests/SettingsRepairTests.cs`) —
      `bubble: null` et `favorites: null` ne sont exercés par **aucun** test. Vérifié
      empiriquement le 11/09 : en retirant `s.Bubble ??= new BubbleSettings();` et
      `s.Favorites ??= new FavoritesSettings();` de `RepairNodes`, les 1086 tests
      restent verts — un régresseur qui supprimerait ces deux lignes ne serait détecté
      par rien. Correctif : ajouter les deux nœuds au fixture `JsonAbime` (ou un fait
      dédié) avec une assertion sur leur non-nullité après `Sanitize`.
      ⚠ **Voisin de [O1]**, qui ajoute le nœud `onboarding` au même `RepairNodes` et au
      même fichier de tests : la clôture y coûtera quelques lignes. Volontairement **hors**
      de la tâche (décision du 13/09) — une campagne ne porte que son propre périmètre.

> Le résidu VAD d'[A3] n'est pas repris : il a été **tranché en [A4]** — la lecture
> croisée n'est plus atteignable (`RefuseNewSession` / `ctx.HasLiveWorkers`), et le
> déplacer serait un refactor sans défaut à corriger.

## Reste-à-faire humain

### La traduction anglaise — la boucle prouve la forme, pas le fond

- [ ] **Relire l'intégralité de `Resources/Strings.en.resx`** — de l'ordre de 700 chaînes.
      Ce que la boucle garantit : parité des clés avec le français, aucune valeur vide,
      aucune clé orpheline, aucune valeur laissée identique au français hors liste
      blanche. Ce qu'elle ne garantit pas : que l'anglais est juste, idiomatique et
      cohérent d'un écran à l'autre. Zones à regarder en premier — les messages
      d'erreur des prestataires (§7.12.4), les sept causes de `ModelDownloader.Describe`
      (§3.4) et les bandeaux d'action (§7.14.9) : ce sont les phrases qu'on lit au pire
      moment. Compte réel après [L4] : **528** chaînes, pas 700.
      Quatre choix d'adaptation, faits faute de pouvoir demander, à confirmer :
      `Param_Ia_Correction_Aide` remplace l'exemple d'homophones français
      (« voit sur » / « vois-tu ») par un exemple anglais (*their* / *there*) ;
      `Param_Vocabulaire_Hesitations_*` **garde** les hésitations françaises
      (« euh », « heu », « hum ») puisque c'est ce que le code retire réellement ;
      `Param_Vocabulaire_Termes_Aide` et `Param_Vocabulaire_Remplacements_Aide` gardent
      de même leurs exemples français ; et les dates restent au format jj/mm/aaaa.
- [ ] **Décider du sort du sélecteur de langue dans Paramètres › Apparence** : le
      garder (et assumer le redémarrage annoncé du §18) ou le réserver au premier
      lancement. La campagne livre les deux moitiés ; l'arbitrage est produit.

### La recette réelle — aucune de ces lignes n'est jouable en boucle

- [ ] **Le parcours complet, sur une machine neuve ou un profil neuf**, dans les deux
      langues. Vérifier surtout ce que la boucle ne voit pas : les transitions, le
      rythme, et si l'on comprend quoi faire sans lire.
- [ ] **Écran ② avec un micro réel**, puis avec le **micro refusé par Windows**
      (Paramètres › Confidentialité › Microphone) : c'est la panne la plus fréquente et
      la plus muette. Vérifier que `ms-settings:privacy-microphone` ouvre bien la bonne
      page, et que « Continuer quand même » ne bloque pas la suite.
- [ ] **Écran ③ avec la touche réellement captée** par une autre application (lancer un
      concurrent qui prend `Ctrl + ²`), et le raccourci de remplacement choisi à
      `HotkeyRecorder` : vérifier qu'il survit au redémarrage.
- [ ] **Coupure de connexion à mi-téléchargement**, puis **reprise `Range` réelle** sur
      la vraie source (§3.3). La boucle l'éprouve sur un transport double : personne n'a
      encore vu le serveur de sherpa-onnx répondre `206`. Vérifier aussi le cas où il
      répond `200` (reprise ignorée), et le partiel de plus de 7 jours.
- [ ] **Disque plein** pendant le téléchargement, et **archive corrompue** : les deux
      causes doivent s'afficher telles quelles, sans parler de connexion Internet.
- [ ] **Écran ④ au micro réel** : la dictée d'essai pendant que `OnboardingWindow` est
      au premier plan (le badge ne doit pas voler le focus, Échap doit fonctionner).
- [ ] **Écran ⑤ avec une vraie clé**, Claude puis ChatGPT : vérifier que la clé atterrit
      chez le bon prestataire (`credentials.dat` pour `anthropic`,
      `credentials-openai-compat.dat` sinon) et qu'une retouche fonctionne juste après.
      ⚠ La campagne n'appelle jamais le réseau : c'est le seul moment où l'on saura si
      la clé saisie au premier lancement est réellement exploitable.
- [ ] **Le rendu, à l'œil.** Les maquettes sont du HTML, la cible est WPF : le dégradé
      animé à quatre masses, les capuchons de touche, l'onde du micro et le ruban
      d'attente ne se transposent pas tout seuls. Comparer écran par écran avec
      `windows/docs/maquettes/onboarding/preview.html`. Vérifier aussi le mode dégradé (§7.10)
      quand DWM refuse la transparence, et le rendu sur écran non HiDPI.
- [ ] **Un utilisateur existant met à jour** : vérifier qu'il ne revoit PAS le parcours
      (nœud `onboarding` absent de son `settings.json` ⇒ réparé en « terminé », §O1).
      C'est le seul défaut de cette campagne qui frapperait tout le parc d'un coup.

### Après la recette

- [ ] **Trancher le sort de `ModelDownloadWindow`** : elle garde un rôle (§2.10 point 42
      du plan — réparation d'un modèle disparu), mais son habillage date d'avant.
- [ ] **Décider si le parcours se rejoue à la demande** (Paramètres › « Revoir la
      présentation »). Rien ne l'empêche techniquement une fois `onboarding.step`
      persisté ; c'est un choix produit, pas une tâche.
- [ ] Clôturer la campagne (`/finish-harness-campaign`), relire les commits lot par lot,
      puis merger la branche `campagne-onboarding`.

## Défauts découverts hors tâche

<!-- Format : - [ ] **titre** (fichier:ligne) — ce qui cloche, ce qu'on attendait -->
- [ ] **`NoteBubbleRestTests` clignote en entier, pas seulement sur les deux tests connus**
      (Tests/NoteBubbleRestTests.cs) — au tour [O4], c'est
      `UneBulleNonRecenteGeleSesHorlogesAuReposEtLesReprendAuSurvol` qui a échoué au
      premier passage, puis `LaBullePlusRecenteNEstJamaisGelee` au suivant, les deux verts
      en rejouant la classe seule. Le clignotement est donc celui de la CLASSE (horloges
      WPF au premier rendu après compilation), pas de deux tests nommés. Hors campagne :
      rien de la bulle n'a été touché ici.
- [ ] **La maquette de la panne réseau annonce que la reprise n'existe pas**
      (windows/docs/maquettes/onboarding/PanneReseau.dc.html) — la note « Un nouvel essai repartira
      du début — la reprise n'existe pas encore » est devenue FAUSSE avec la tâche [R1]
      (reprise `Range`, §3.4). Elle n'a donc pas été transposée au tour [O6] : afficher une
      phrase fausse coûterait plus cher que l'absence de note. La maquette est gelée, sa
      retouche est humaine.
- [ ] **La maquette de la fin porte un « Démarrer avec Windows » que le §17.4 ⑦ ne
      demande pas** (windows/docs/maquettes/onboarding/Fin.dc.html) — ni la spec ni le §2.9 du
      plan ne mentionnent ce réglage sur l'écran ⑦ ; il n'a donc pas été transposé au
      tour [O9]. L'ajouter toucherait le démarrage Windows (stub Velopack), hors
      périmètre de la campagne : décision produit, humaine.
