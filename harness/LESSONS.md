# LESSONS.md — l'historique des leçons qui ont façonné le moteur

> **Lecture humaine, hors du parcours de l'agent.** Ce fichier n'est cité par
> aucune consigne de tour : il archive, session par session, les leçons
> mesurées qui ont durci `loop.sh`. Les relire avant de « simplifier » un
> garde-fou — chacune a coûté des tours, des dollars ou les deux. Il vivait
> dans `CLAUDE.md`, que l'agent relit à chaque tour : ~10 Ko de contexte payés
> à chaque tour pour de l'histoire de moteur, d'où le déménagement (30/07).

## Leçons de la session 1 (29/07/2026, 3 tours, 1 seul productif)

Le moteur a été durci sur ces quatre points — ne pas les défaire :

1. Un 529 de 3 secondes brûlait un tour, +1 sur `fails`, +1 sur `stall`, et
   payait une minute de `--list-tests` pour un arbre intact. Triple peine pour
   un hoquet serveur → rejeu hors comptabilité + contrôles lourds sautés quand
   rien n'a bougé.
2. `AGENT_MAX_TURNS=30` a coupé un tour de code juste avant son `git commit`
   (tâche A2 faite, orpheline) → défaut porté à 50.
3. Un arbre sale n'était qu'un avertissement : le travail orphelin serait parti
   dans le commit de la tâche suivante → sauvetage (cf. README).
4. `claude -p` seul n'imprime que son message final : 29 octets pour le tour
   coupé, impossible de savoir où il en était → `stream-json` + `--debug-file`
   + `digest.py`. La ligne `HARNESS_RESULT` du digest donne le motif d'arrêt
   (`error_max_turns`…), les tours consommés et la durée : de quoi régler
   `AGENT_MAX_TURNS` sur des mesures plutôt qu'au doigt mouillé.

## Leçons de la session 2 (30/07/2026, 1 tour de validation sur A3)

Le tour a réussi (A3 commitée, 277/277) mais a mis au jour trois choses :

1. **`AGENT_MAX_TURNS` : les mesures, pas l'intuition.** A2 coupée à 30, A3
   coupée à **51** — la valeur de 50, pourtant relevée exprès, était encore
   trop basse. Défaut porté à 80. Un tour qui *reprend* un chantier déjà
   défriché tient, lui, en 24 tours. `turns.tsv` donne `num_turns` : s'y fier.
2. **Un motif de détection large est un piège.** `rate.?limit` dans
   `TRANSIENT_RE` matchait l'événement `rate_limit_event` que le flux émet en
   fonctionnement NORMAL : tout échec devenait « transitoire » et était rejoué
   jusqu'à 4 fois (5 $ perdus en un essai). Le `subtype` du résultat tranche
   désormais avant tout grep, et le motif est étroit. Le vérifier contre la
   trace d'un tour réussi avant de l'élargir.
3. **Rouge ≠ perdu, et l'agent reprend mieux que la boucle.** Le tour coupé
   l'a été *en pleine preuve de test* (appel commenté exprès pour vérifier que
   l'assertion était discriminante) : la suite était donc rouge, et le
   sauvetage seul aurait arrêté la campagne en code 9. Le tour suivant a repris
   le chantier via l'étape 0 de `prompt.md` et l'a terminé — il avait même
   trouvé le défaut réel (appel branché sur une seule des deux surcharges de
   `SetAura`, donc gel jamais armé). D'où la règle actuelle : un chantier rouge
   est laissé au tour suivant, et seul un **deuxième** échec d'affilée arrête.

Et trois optimisations tirées de la même trace, où **37 des 50 appels du tour
coupé étaient de la lecture ou de la recherche** (`Read×25`, `Grep×12`, contre
6 `Edit`) — un agent neuf repaie intégralement cette redécouverte :

4. **Reprendre plutôt que relancer** : un plafond d'outils atteint déclenche
   `--resume <session>` avec une consigne courte (« ne relis rien, termine et
   commite ») au lieu d'un agent amnésique. Vérifié : `--resume` fonctionne en
   mode `-p`, garde le contexte et repart avec un budget d'outils neuf.
5. **Injecter l'état volatil** dans la consigne (tâche courante isolée,
   3 derniers commits, chantier ouvert, budget réel) : autant d'appels d'outils
   économisés, et plus d'ambiguïté sur « quelle est ma tâche ».
6. **Ne compter les tests que si ça peut avoir changé** : `--list-tests` impose
   un build (~1 min). Un test ne disparaît que via `Tests/**` ou un `.csproj` ;
   un tour « spec seulement » comme A1 ne paie plus cette minute.

## Leçons de la session 4 (30/07/2026, B2-B3-B4 — 3 tours sans incident)

Une série parfaite (3 commits, 25/36/27 appels d'outils, 7,21 $) a pourtant
révélé un trou et une régression que j'avais moi-même introduite :

7. **La boucle ne jouait JAMAIS les tests sur un tour normal** — seulement au
   sauvetage et à la revendication finale. Trois tours commités d'affilée sur
   la seule parole de l'agent. Elle joue désormais `TEST_CMD` après tout tour
   qui a modifié le dépôt ; rouge deux tours de suite ⇒ code 11. Une régression
   commitée ne peut plus s'enfoncer sous cinq tâches suivantes.
8. **L'optimisation « comptage inutile » avait emporté la seule compilation de
   vérification** : un tour de code ne touchant pas `Tests/**` (B4, 39 lignes
   d'`App.xaml.cs`) n'était même pas compilé par la boucle. Corrigé par le
   point 7 — `TEST_CMD` compile ET exécute ; le *comptage* seul reste
   conditionné aux chemins de test.
9. **Un tour peut livrer du code sans aucun test** et personne ne le voyait
   (B4 : 280 → 280). Ce n'est pas toujours illégitime — le cycle de vie WPF
   n'est pas testable unitairement — donc c'est un **signal, jamais un
   blocage** : avertissement en console et ligne `SANS-TEST` dans `turns.tsv`,
   pour que la relecture humaine sache où regarder.

Rappel de méthode : ces trois points ont été vérifiés sur le banc à faux agent
(commit vert avec test, commit vert sans test, suite cassée, suite rouge deux
fois de suite ⇒ 11) avant d'être commités. Aucun quota consommé.

## Leçons de la session 5 (30/07/2026, fin de campagne — 42/42, code 0)

La campagne s'est terminée sans incident, mais la **visibilité** pendant qu'elle
tournait a montré deux trous — l'un dans ce que la boucle raconte, l'autre dans
ce qu'elle crie :

10. **Ce que la boucle décide n'était écrit nulle part.** Sauvetages, verdict de
    la suite après chaque tour, rejeux d'API, reprises de session, motif d'arrêt :
    tout partait sur la sortie standard, que personne ne lit quand le lancement
    est détaché. Les `.jsonl` ne montrent que l'agent. D'où `say()` et
    `logs/loop.log` — la couche de SUPERVISION, horodatée, en append avec un
    bandeau par session. Les `echo` restants du moteur **écrivent un fichier**
    (consigne du tour, digest, `status.txt`) : ne pas les convertir.
11. **Un signal qui crie tout le temps ne se lit plus.** `SANS-TEST` s'est
    déclenché sur 15 des 28 tours, dont 5 purement documentaires ou de fichiers
    de build — qui n'ont évidemment aucun test à fournir. Il est désormais filtré
    par `CODE_PATHS_RE` (code produit, chemins de test retranchés) ; vide ⇒
    ancien comportement. La file de relecture redevient une file, pas du bruit.

12. **La dette de relecture pointait sur un commit fantôme.** Le sauvetage
    inscrivait le sha dans `BUGS.md` **puis** faisait `git commit --amend` — qui
    change ce sha. La ligne « relire `0a35324` » désignait un commit orphelin,
    visible par `git show` (le reflog le garde) mais absent de `git log` : la
    seule dette que la boucle sait produire d'elle-même était intraçable. C'est
    désormais un **second commit**, jamais un amend.

Corollaire de portage : le verrou est maintenant pris **avant** le préflight
(qui compile, ~1 min) — deux lancements coup sur coup ne peuvent plus se croiser
pendant ce temps, et un préflight rouge rend le verrou par le trap.

Vérifié sur le banc à faux agent (code produit ⇒ signal, tour documentaire ⇒
silence, sauvetage, suite rouge, verrou déjà pris, préflight rouge).

## Leçons de la session 6 (30/07/2026, portage — aucun quota consommé)

Le moteur a été rendu réellement copiable, et le banc **versionné** (`selftest.sh`
+ `fake-agent.sh`, 25 cas). Trois choses en sont sorties :

13. **Un garde-fou peut être muet sans que rien ne le dise.** Le refus de
    sauvetage quand un fichier de test a été supprimé était ancré sur `Tests/`
    **en dur** : hors .NET, il ne se déclenchait jamais. Il passe par
    `TEST_PATHS_RE`. Le même défaut existait dans le `project.sh` généré pour
    node/go/maven — des guillemets imbriqués mutilaient le motif de comptage
    sans la moindre erreur. Morale : tout garde-fou dont on n'a pas *vu* le
    déclenchement au banc est à considérer comme inerte.
14. **Le banc a trouvé ce que la relecture avait laissé passer.** Écrire la
    sortie des tests DANS le dépôt de test rendait l'arbre sale à chaque tour :
    dix sauvetages parasites, et le garde-fou « aucun commit » masqué. Le banc
    l'a vu au premier passage ; la relecture, non.
15. **Ce qui est « campagne » ne doit pas vivre dans le moteur.** Les commandes
    de build et de test étaient recopiées dans `prompt.md` : deux endroits à
    tenir à jour. Elles sont maintenant injectées depuis `project.sh`, comme
    l'état volatil l'était déjà. Le préfixe de commit (`COMMIT_PREFIX`) et les
    notes de projet (`PROJECT_NOTES`) ont suivi le même chemin.
16. **Le vert doit se dire, pas seulement le rouge.** La boucle ne journalisait
    un verdict de suite QUE lorsqu'elle échouait : `loop.log` ne parlait donc
    des tests que les jours de casse, et le tableau de bord ne pouvait pas
    distinguer « suite verte » de « pas encore vérifié ». Une ligne
    `✔ suite verte` à chaque tour règle la question — et c'est le seul verdict
    qui fasse foi, puisque c'est la BOUCLE qui a lancé l'exécution.
17. **Une règle qui n'est pas vérifiée n'existe pas.** Les deux règles absolues
    (générique, portable) ont été violées trois fois le jour même où elles ont
    été écrites — par moi. `lint.sh` les vérifie maintenant, et le banc vérifie
    que `lint.sh` *sait échouer* en lui injectant chaque violation : un linter
    toujours vert est pire que pas de linter, il donne une garantie fausse.
18. **`grep -iF` fait tomber le grep de Git Bash en core dump.** Découvert
    parce que le contrôle « le nom du projet n'apparaît pas dans le moteur »
    restait vert sur un fichier qui contenait pourtant le nom : le `|| true`
    avalait aussi bien « rien trouvé » (code 1) qu'un plantage (code 134). D'où
    la règle : **un contrôle qui ne peut pas s'exécuter doit crier**, jamais
    passer pour vert. C'est le troisième garde-fou muet trouvé en un jour.
19. **Un front qui lit des messages est lié au moteur par un contrat.** Quand
    `say()` change une phrase, `harness-monitor.html` devient muet SANS erreur :
    il affiche « — » et personne ne remarque rien. C'est ce qui s'était produit
    pour le verdict `.NET`, dont le motif attendait `Passed:` avant `Failed:`
    alors que `dotnet test` imprime l'inverse — le KPI n'avait jamais rien
    montré de juste. D'où `monitor-test.js`, joué par le banc.

## Leçon de l'audit du harness (30/07/2026, revue + bonnes pratiques publiées)

20. **Ce que l'agent relit à chaque tour doit rester maigre.** Les leçons
    ci-dessus vivaient dans `CLAUDE.md`, relu (et re-chargé automatiquement)
    à chaque tour : ~10 Ko d'histoire de moteur payés 42 fois, pour rien.
    Même mécanique côté campagne : des entrées de `PROGRESS.md` de 3 Ko
    (la règle « 40 lignes » se comptait en lignes, pas en volume) et des cases
    de `TODO.md` annotées de bilans ont fait grossir la lecture obligatoire
    d'un tour jusqu'à ~55 k tokens — et le coût des tours a suivi (2 $ au
    début de la campagne, 6-10 $ à la fin). Corrections : leçons déménagées
    ici, entrées de journal bornées en volume, cases cochées figées, et les
    `CLAUDE.md` retirés de la liste de lecture (ils sont auto-chargés).
    Référence : « Effective context engineering for AI agents » (Anthropic) —
    « the smallest possible set of high-signal tokens ».
    Et parce qu'« une règle non vérifiée n'existe pas » (leçon 17), la boucle
    porte depuis un capteur : `CONTEXT_BUDGET` pèse le chemin de lecture à
    chaque tour et nomme les fichiers à résumer quand il enfle — signal jamais
    bloquant, éprouvé au banc dans les deux sens (il crie au-dessus du budget,
    se tait en dessous).
