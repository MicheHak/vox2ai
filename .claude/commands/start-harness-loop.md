---
description: Lance la boucle autonome du harness (état des lieux, préflight, lancement en arrière-plan, bilan)
argument-hint: [MAX_TURNS=n] [MODEL=opus] [--check]
---

Tu pilotes le lancement de la campagne du harness (`harness/loop.sh`). Arguments reçus : `$ARGUMENTS` — options reconnues : `MAX_TURNS=n`, `MODEL=<nom>`, `MAX_COST=<dollars>` (plafond de facture, arrêt propre en code 10), `--check` (préflight seul, ne lance rien).

Ordre de grandeur mesuré pour conseiller l'utilisateur : **3 à 8 $ et 10 à 25 min par tâche de code** (A3 : 7,85 $, dont 5 $ d'essai coupé). Une session non bornée sur les 36 tâches restantes se chiffre en centaines de dollars — proposer `MAX_COST` dès que `MAX_TURNS` dépasse quelques tours.

## 1. État des lieux — avant tout lancement

- Si `harness/.lock` existe : une boucle tourne peut-être déjà. STOP — le signaler. Seulement si l'utilisateur confirme qu'aucune boucle ne tourne : `rmdir harness/.lock` puis continuer.
- Lis `harness/status.txt`, compte les cases de `harness/TODO.md` (cochées vs non cochées) et les dernières lignes de `harness/PROGRESS.md`. Résume à l'utilisateur où en est la campagne : jamais démarrée / en cours (n tâches restantes) / revendiquée COMPLETE.
- Si tout est coché et le statut COMPLETE : rien à lancer — passe directement au bilan (§4).
- `git status --porcelain` : la boucle commite en `git add -A`. S'il y a des fichiers modifiés, distingue deux cas — **du travail d'agent orphelin** (session précédente coupée) : `./harness/loop.sh --rescue` le vérifie et le commite sans consommer de quota, à jouer avant de relancer ; **tes propres modifications en cours** : les commiter ou les remiser, sinon elles partiraient dans le commit d'une tâche.
- `git branch --show-current` : annonce TOUJOURS la branche courante avant de lancer — la boucle commite dessus. Si c'est `main`, propose une branche dédiée (`git checkout -b campagne-<nom>`) : l'abandon devient gratuit et `main` reste propre. Si une campagne a déjà des tours joués sur une autre branche, il faut être SUR cette branche pour reprendre (les fichiers de pilotage voyagent avec elle).

## 2. Avertir et confirmer

Avant de lancer (sauf en mode `--check`), rappelle ces trois points et demande une confirmation explicite (AskUserQuestion) :

1. **Chaque tour tue VoxLocal.exe** pour compiler — ne pas dicter pendant la campagne ; l'app sera à relancer à la fin.
2. La boucle lance le CLI `claude` en `--dangerously-skip-permissions` (avec la denylist réseau de `loop.sh`) et **consomme du quota** à chaque tour.
3. Durée : jusqu'à 30 min par tour, 40 tours par défaut — proposer `MAX_TURNS=3` pour une première session courte si l'utilisateur hésite (la boucle reprend ensuite exactement où elle s'était arrêtée).

## 3. Préflight puis lancement

- Préflight (outil Bash — c'est un script Git Bash) : `./harness/loop.sh --check`. S'il échoue, diagnostique avant tout : VoxLocal encore lancé ? build cassé ? outil manquant ? Ne lance jamais la campagne sur un préflight rouge.
- Si `$ARGUMENTS` contient `--check` : rends le verdict du préflight et arrête-toi là.
- Lancement, en arrière-plan (`run_in_background`), en préfixant les variables reçues :
  `MAX_TURNS=… MODEL=… ./harness/loop.sh`
- **Puis lance le tableau de bord**, toujours en arrière-plan, et donne l'URL :
  `python -m http.server 8080 --bind 127.0.0.1 --directory harness` → http://127.0.0.1:8080/harness-monitor.html
  (si le port est pris, c'est probablement le serveur d'une session précédente : vérifie l'URL avant d'en choisir un autre). C'est la seule visibilité continue dont dispose l'utilisateur — un processus détaché n'émet rien et tu ne parles que sur invocation. **N'arme pas de `Monitor` en plus** : il l'a explicitement écarté comme redondant.
- Dis à l'utilisateur que la boucle tourne en tâche de fond et qu'il sera prévenu à la fin. Entre-temps, s'il demande où ça en est : lis `harness/logs/loop.log` (ce que la BOUCLE a décidé : sauvetages, verdict de la suite après chaque tour, rejeux d'API, motif d'arrêt), `harness/PROGRESS.md` et `git log --oneline` — ne relance jamais une deuxième boucle.

## 4. À la fin (notification du processus en arrière-plan)

Interprète le code de sortie de `loop.sh` :

| Code | Sens | Réaction |
|---|---|---|
| 0 | COMPLETE vérifié (tests relancés par la boucle) | bilan, féliciter |
| 2 | fichier protégé réécrit (`harness/SPEC.md` ou audit) | `git checkout -- <fichier>` puis relancer |
| 3 | des tests ont disparu | inspecter le dernier commit — triche probable de l'agent |
| 4 | des tâches effacées de TODO.md | idem, restaurer |
| 5 | 3 tours sans commit | lire le dernier log : tâche bloquée ou ambiguë |
| 6 | limite de tours atteinte | normal si campagne longue — proposer de relancer |
| 7 | l'agent plante en boucle, ou API indisponible après 4 tentatives | quota / réseau / auth — voir `turn-*.debug.log` |
| 8 | BOM perdu sur ps1/iss | restaurer le BOM (UTF-8 avec BOM + CRLF) avant tout commit |
| 9 | **deux** tours de suite laissent un chantier rouge non commité | le sauvetage a refusé de commiter et la reprise a échoué : `git status` / `git diff`, corriger à la main ou `git checkout -- .`, puis relancer |
| 10 | plafond de coût atteint (`MAX_COST`) | arrêt propre en fin de tour, rien de perdu — relancer pour continuer, ou relever le plafond |
| 11 | **deux** tours de suite laissent la suite de tests rouge | une régression a été commitée et le tour suivant n'a pas su la réparer : jouer les tests à la main, corriger, puis relancer |

Puis rends le bilan : nombre de commits produits (`git log --oneline` depuis le sha de départ), tâches cochées avant/après, dernières lignes de `PROGRESS.md`, contenu nouveau de `BUGS.md` (défauts découverts + reste-à-faire humain). Rappelle systématiquement : **relancer VoxLocal** (`bin/Release/net8.0-windows/win-x64/VoxLocal.exe`) et relire les commits lot par lot.

Signale toujours ces deux cas, qui ne sont pas des erreurs mais demandent une relecture humaine :

- un **commit « sauvetage »** dans le journal : la boucle a commité elle-même le travail d'un tour coupé (tests verts, mais personne n'a relu la tâche — la case peut être cochée à tort) ;
- `harness/logs/turns.tsv` : une ligne par tentative (durée, `rc`, motif d'arrêt, tours d'outils consommés). Un `subtype=error_max_turns` ⇒ relancer avec `AGENT_MAX_TURNS` plus haut ; des `essai2`/`essai3` ⇒ l'API était en surcharge, aucun tour n'a été perdu ; une ligne `SANS-TEST` ⇒ ce commit livre du **code produit** (`CODE_PATHS_RE` de `project.sh`) sans test neuf, à relire en priorité — un tour de spec ou de fichiers de build ne la déclenche pas.
