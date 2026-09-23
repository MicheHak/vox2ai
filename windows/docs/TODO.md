# TODO — reste à faire, par ordre de priorité

Mis à jour le 11/09/2026. Le détail de chaque point est dans la spec (`§x.y`, Annexe D) ou le plan cité.

> **14/09/2026 — relecture de production du parcours de premier lancement : les 24 constats
> sont traités CÔTÉ CODE.** Une relecture indépendante de `60203bf..f58c706` avait conclu
> « non livrable » : 2 bloquants (la première dictée pouvait écraser le presse-papiers ou
> injecter ailleurs ; une installation neuve contactait le service de mise à jour pendant
> l'accueil), 12 graves, 7 à corriger, plus les 3 défauts du champ de clé. Tous fermés par
> un test qui **rougit sur le défaut réintroduit** — la correspondance constat → correction
> → preuve est dans `harness/PROGRESS.md`. Contrats au **§17.10** (17 raccordements),
> §10.1 point 2, §18.4, §3.4 ; **Annexe D 186**. Suite : 1381 → 1524.
>
> **Ce qui reste n'est pas du code** : la recette au micro réel, l'appui réel sur le
> raccourci global, la première dictée sur un vrai bureau, la relecture humaine de
> l'anglais, et le sort des deux maquettes périmées (`PanneReseau`, `Fin`) — laissées
> telles quelles, parce qu'une maquette retouchée pour masquer un écart ne fait plus foi
> sur rien. Le détail est dans `harness/BUGS.md`.

> **11/09/2026 — campagne « audit Astra » : les 14 constats sont traités CÔTÉ CODE.**
> Plan gelé [`PLAN-AUDIT-ASTRA-2026-09-08.md`](PLAN-AUDIT-ASTRA-2026-09-08.md) (08/09), corrections
> sur la branche `campagne-astra`, journal de bord dans `harness/PROGRESS.md`. Chaque constat
> AST-01 à AST-14 est fermé par **au moins un test qui échoue sans son correctif** ; les contrats
> définitifs sont dans la spec — §2.5, §3.4, §5.6.1, §7.14.5, §7.14.9, §7.18.4.1/.2, §8.7, §9.7,
> §10.1, §12.5 — et en **Annexe D 180 à 184**.
>
> Deux décisions produit prises en route, à connaître avant de rouvrir le sujet :
> **l'écriture MCP devient indisponible** tant qu'aucun contrôle *préventif* n'existe (§7.14.5 —
> la lecture reste entière ; une barrière qui se contente de constater après coup n'en est pas
> une), et **l'adresse du flux de mise à jour est configurée au build**, injectable, sans aucun
> secret embarqué (§12.5).
>
> **Ce qui reste n'est pas du code** : la recette Windows réelle du §6.2 du plan (point 12
> ci-dessous), les empreintes officielles du modèle (point 13), AST-04 en entier (point 3),
> l'hébergement du flux et la recette N ⇒ N+1 (point 1 — tant qu'elle manque, AST-13 reste
> « préparé », jamais « corrigé »), et les notes de release de la version qui portera tout ça.
> La mention historique « seul point bloquant » du point 1 n'a plus cours.

> **02/09/2026 — audit mémoire/perf/production readiness** : `AUDIT-2026-09-02-MEMOIRE-PERF.md`.
> 13 défauts P2 dans le code (lots F et G exécutables tout de suite, dont un de **confidentialité** :
> le courtier MCP peut remettre à l'agent une dictée humaine, `Core/DictationBroker.cs:90`), et les
> points 1 à 3 ci-dessous confirmés inchangés. Aucune fuite progressive.
> **Suite (11/09/2026)** : ce défaut de confidentialité est **fermé** — c'est AST-01 de l'audit
> Astra, corrigé par l'abonnement pris dans l'opération du dispatcher **et** l'identifiant de
> session immuable qui cible l'annulation (§5.6.1, Annexe D 180, tests de course).

1. **Rétablir l'auto-update** — ⚠️ toujours HORS SERVICE depuis le passage du dépôt en privé (§12.5, Annexe D 141) : le flux Velopack est lu **sans authentification** → 404, et aucune correction n'atteint une install déployée. **La part code est faite** (AST-13, §12.5, Annexe D 181) : l'adresse du flux est configurée au build et **injectable**, aucun PAT n'est embarqué, et la panne n'est plus **muette** — les Paramètres montrent la date de la dernière vérification, l'issue et la version prête. **Ce qui bloque n'est donc plus du code, et ce n'est plus le seul blocage de distribution** (le nettoyage Inno destructeur du point 3 en est un autre). Trancher l'hébergement (dépôt public dédié aux binaires ≈ 10 min et 0 € / Cloudflare R2 le jour où tu vends), puis dérouler la recette turnkey : `PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md` §5 et §7, **et la recette N ⇒ N+1 avec son rollback** — sans elle, AST-13 reste « préparé », jamais « corrigé ». Le `--repoUrl` de la procédure de release change avec.
2. **Retirer `VoxLocal.pdb` du paquet** — une ligne de `build-velopack.ps1`, risque nul (Annexe D 142 : les symboles rendent les noms de variables au décompilateur).
3. **Retirer l'ancienne install Inno chirurgicalement** — c'est **AST-04** de l'audit Astra, laissé **entièrement humain** (hors périmètre de la campagne : le script Inno porte un BOM UTF-8 que les outils d'édition retirent, et le parc déjà installé ne se migre pas sans VM ni recette). ⚠️ son uninstaller fait un `DelTree` de `%LOCALAPPDATA%\VoxLocal`, devenue la racine Velopack : **ne jamais le lancer**. Corriger le script ne suffit pas — les désinstallateurs historiques déjà posés chez l'utilisateur restent dangereux : inventaire en lecture seule, migration validée sur VM, rollback, neutralisation des anciens désinstallateurs. Repointer la clé Run « démarrer avec Windows » vers le stub Velopack, migrer vérif VC++ + démarrage Windows dans l'app, **signer** (Certum, `COMMERCIALISATION.md`). Détail : `PLAN-AUTOUPDATE.md`.
4. **Lot 29 (dictée continue, §7.19)** : recette au micro réel — armer/désarmer (**Ctrl + é**, Échap, veille système ; Ctrl + ² clôt la phrase sans désarmer), phrases collées dans la fenêtre active au fil de la parole, badge « Veille » calme, monologue > 55 s tranché en deux livraisons, micro débranché pendant la veille. Évolutions notées : enregistreur §6.5 sur le raccourci Ctrl + é (aujourd'hui : `settings.json` seulement), mot de réveil vocal (« VoxLocal, écoute / dors » — décodage sur l'instance partielle + correspondance floue, §7.19.8), mot d'envoi (« envoie » → collage + Entrée), pause/reprise de la veille autour de la retouche de sélection et des dictées MCP (aujourd'hui : refus nominal / `Busy`), badge sans clignement entre deux phrases.
5. **Lot 30 (réponse lue à voix haute, §7.20)** : **recette au micro et au haut-parleur — seul reste du lot, rien d'autre n'est ouvert.** Aucun octet n'est jamais parti vers `api.openai.com/v1/audio/speech` et personne n'a entendu la voix : tout ce qui est vert l'est sur faux transport. À vérifier dans l'ordre — (a) la case n'apparaît qu'au préréglage **OpenAI** et disparaît sur Mistral/Groq/OpenRouter/Ollama/Personnalisé et sur Anthropic ; (b) une question dictée sans sélection est **lue**, et la voix démarre 1 à 3 s après la bulle (aucune diffusion en continu, §7.20.4) ; (c) **Échap coupe la voix**, et le badge affiche « Lecture… (Échap pour arrêter) » pendant qu'elle dure (§7.20.8) ; (d) **demi-duplex** : ouvrir une dictée pendant la lecture doit la couper NET — c'est le point critique, un haut-parleur non coupé fait transcrire à VoxLocal sa propre voix et la session ne se termine jamais (§7.20.5) ; (e) une réponse > 4 000 caractères n'est pas lue du tout (jamais tronquée) ; (f) le journal ne porte que des longueurs, jamais le texte. **Évolutions notées, toutes hors périmètre assumé (§7.20.7)** : choix de la voix et vitesse de lecture (aujourd'hui `alloy` en dur) ; bouton « relire » sur la bulle ; diffusion en continu pour supprimer l'attente ; passage du WAV au MP3 (~10× moins de données, mais dépend d'un ACM installé — **premier levier si la latence gêne**) ; et surtout la **synthèse LOCALE** (`OfflineTts` de sherpa-onnx, déjà référencé, voix Piper `vits-piper-fr_FR-tom-medium-int8`, 20 Mo, 0 €, zéro réseau) — c'est **le seul chemin vers une voix qui fonctionne sur `anthropic`**, donc sur la configuration par défaut du parc, où la fonctionnalité n'existe aujourd'hui pas du tout.
6. **Lot 22 (puissance à la molette)** : dérouler `VoxLocal.exe --selftest-puissance rapport.md` (appels réels et facturés) pour trancher les deux questions du §7.16.10 — le cran 1 comprime-t-il ? le cran 5 se cogne-t-il au délai ? — puis les vérifications à la souris (molette sur bulle/badge, synchro du pas-à-pas, survie du cran à un redémarrage).
7. **Lot 20 (correction auto)** : les 4 tests du bureau restants (`RECETTE-20-CORRECTION-IA-DICTEE.md` §4 — réseau coupé, Échap pendant `Processing`, bouton IA, mode Prompt). Les tests 1, 2 et 7 sont verts via `--selftest-correction`.
8. **Lot 19 (actions dictées)** : le raccourci d'action dictée **sans sélection** (dernière étape du plan).
9. **Aura** : couper les horloges des bulles au repos — brancher `SetLiving(false)` après la transition d'énergie, relâcher au survol (constat non corrigé, §7.11.3, Annexe D 116).
10. **`docs/COMMERCIALISATION.md`** : reprendre la formulation « 100 % hors ligne » (elle ne vaut que pour la transcription depuis le lot 17).
11. *(reporté)* **Obfuscation** — ordre réel de protection : EULA → signature → clé de licence → obfuscation (`PLAN-23` §6).
12. **Recette Windows réelle de l'audit Astra** (§6.2 du plan, à faire **avant** de publier la version qui porte ces corrections) : rien de ce que la campagne a corrigé n'a été vu tourner sur la machine — tout est vert sur doubles. Dans l'ordre : dictée courte/longue, annulation en `Processing`, micro débranché ; dictée continue sur plusieurs phrases, > 55 s, arrêt et veille système ; retouches successives avec **hooks encore vivants après chacune** (c'est là que se vérifie AST-07 : molette, double-Ctrl et Échap ne doivent plus jamais geler) et changement de cible ; **deux sollicitations MCP concurrentes d'une dictée humaine**, plus l'annulation du client (AST-01, AST-05) ; réseau lent ou coupé — le texte original revient, l'UI répond (§7.15) ; modèle : annulation, interruption d'installation, reprise et **rollback** (AST-09) ; écriture de réglages/historique refusée, UI honnête, reprise après rétablissement (AST-10) ; recette pipe réelle **avec un pont déjà lancé** (AST-08 : le protocole n'a pas changé, un serveur neuf doit le servir).
13. **Empreintes officielles du modèle** (AST-09b, Annexe D 184) : le code calcule et compare le SHA-256, mais la table `ModelIntegrity.ReferenceHashes` est **VIDE** — le journal dit alors « intégrité non vérifiée ». Relever les empreintes sur une source fiable et les poser. ⚠️ **ne jamais inventer un hash** : ce serait une panne silencieuse, la même faute que le §7.18.6 interdit pour les identifiants de modèle.
14. **Notes de release** de la version qui portera l'audit Astra : effets visibles pour l'utilisateur (écriture MCP indisponible et pourquoi, refus d'une adresse de prestataire en `http` non-loopback, sauvegardes qui s'annoncent honnêtement, état de mise à jour dans les Paramètres), compatibilité et migrations nécessaires. Le §7 du plan Astra attend par ailleurs sa transcription : le plan est gelé, les preuves de la campagne vivent dans `harness/PROGRESS.md` et les messages de commit, un humain les y reporte à la clôture.
