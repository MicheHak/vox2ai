# TODO — reste à faire, par ordre de priorité

Mis à jour le 02/09/2026. Le détail de chaque point est dans la spec (`§x.y`, Annexe D) ou le plan cité.

> **02/09/2026 — audit mémoire/perf/production readiness** : `AUDIT-2026-09-02-MEMOIRE-PERF.md`.
> 13 défauts P2 dans le code (lots F et G exécutables tout de suite, dont un de **confidentialité** :
> le courtier MCP peut remettre à l'agent une dictée humaine, `Core/DictationBroker.cs:90`), et les
> points 1 à 3 ci-dessous confirmés inchangés. Aucune fuite progressive.

1. **Rétablir l'auto-update** — ⚠️ HORS SERVICE depuis le passage du dépôt en privé (§12.5, Annexe D 141) : le flux Velopack est lu **sans authentification** → 404, panne **muette** (fail-open §13). **Seul point bloquant** : aucune correction n'atteint plus une install déployée. Trancher l'hébergement (dépôt public dédié aux binaires ≈ 10 min et 0 € / Cloudflare R2 le jour où tu vends), puis dérouler la recette turnkey : `PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md` §5 et §7. Le `--repoUrl` de la procédure de release change avec.
2. **Retirer `VoxLocal.pdb` du paquet** — une ligne de `build-velopack.ps1`, risque nul (Annexe D 142 : les symboles rendent les noms de variables au décompilateur).
3. **Retirer l'ancienne install Inno chirurgicalement** — ⚠️ son uninstaller fait un `DelTree` de `%LOCALAPPDATA%\VoxLocal`, devenue la racine Velopack : **ne jamais le lancer**. Repointer la clé Run « démarrer avec Windows » vers le stub Velopack, migrer vérif VC++ + démarrage Windows dans l'app, **signer** (Certum, `COMMERCIALISATION.md`). Détail : `PLAN-AUTOUPDATE.md`.
4. **Lot 29 (dictée continue, §7.19)** : recette au micro réel — armer/désarmer (**Ctrl + é**, Échap, veille système ; Ctrl + ² clôt la phrase sans désarmer), phrases collées dans la fenêtre active au fil de la parole, badge « Veille » calme, monologue > 55 s tranché en deux livraisons, micro débranché pendant la veille. Évolutions notées : enregistreur §6.5 sur le raccourci Ctrl + é (aujourd'hui : `settings.json` seulement), mot de réveil vocal (« VoxLocal, écoute / dors » — décodage sur l'instance partielle + correspondance floue, §7.19.8), mot d'envoi (« envoie » → collage + Entrée), pause/reprise de la veille autour de la retouche de sélection et des dictées MCP (aujourd'hui : refus nominal / `Busy`), badge sans clignement entre deux phrases.
5. **Lot 22 (puissance à la molette)** : dérouler `VoxLocal.exe --selftest-puissance rapport.md` (appels réels et facturés) pour trancher les deux questions du §7.16.10 — le cran 1 comprime-t-il ? le cran 5 se cogne-t-il au délai ? — puis les vérifications à la souris (molette sur bulle/badge, synchro du pas-à-pas, survie du cran à un redémarrage).
6. **Lot 20 (correction auto)** : les 4 tests du bureau restants (`RECETTE-20-CORRECTION-IA-DICTEE.md` §4 — réseau coupé, Échap pendant `Processing`, bouton IA, mode Prompt). Les tests 1, 2 et 7 sont verts via `--selftest-correction`.
7. **Lot 19 (actions dictées)** : le raccourci d'action dictée **sans sélection** (dernière étape du plan).
8. **Aura** : couper les horloges des bulles au repos — brancher `SetLiving(false)` après la transition d'énergie, relâcher au survol (constat non corrigé, §7.11.3, Annexe D 116).
9. **`docs/COMMERCIALISATION.md`** : reprendre la formulation « 100 % hors ligne » (elle ne vaut que pour la transcription depuis le lot 17).
10. *(reporté)* **Obfuscation** — ordre réel de protection : EULA → signature → clé de licence → obfuscation (`PLAN-23` §6).
