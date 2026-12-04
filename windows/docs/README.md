# Documentation de l'application Windows

Ce dossier est la trace du processus d'ingénierie : la **spécification** fixe chaque décision,
un **plan** est figé avant chaque lot, l'implémentation suit (souvent par la boucle autonome de
[`../../harness/`](../../harness/)), puis viennent les **audits** et les **recettes** au micro
réel. Les documents d'étape ne sont pas réécrits après coup : un plan dépassé le dit dans son
encadré de tête. En cas de divergence, [`SPEC.md`](SPEC.md) fait foi.

Pour une première lecture : [`../CLAUDE.md`](../CLAUDE.md) (architecture et pièges vérifiés),
puis les §1 et §4 de la spec.

## Référence

| Document | Rôle |
|---|---|
| [`SPEC.md`](SPEC.md) | Spécification normative. Le code cite ses sections (`§x.y`) ; toute correction y entre d'abord, journalisée en **Annexe D** |
| [`TODO.md`](TODO.md) | Reste à faire par priorité, dont ce qui attend une recette humaine |
| [`liquid-glass-regles.md`](liquid-glass-regles.md) | Règles du langage visuel « Liquid Glass » transposées en WPF (§7.10, §7.11) |
| [`maquettes/`](maquettes/) | Maquettes HTML du parcours de premier lancement, qui font foi sur son rendu (§17) |

## Plans — un par lot, figés avant l'implémentation

| Document | Sujet |
|---|---|
| [`PLAN-AUTOUPDATE.md`](PLAN-AUTOUPDATE.md) | Installeur léger, modèle téléchargé, mises à jour Velopack — historique, l'état actuel est au §12.5 |
| [`PLAN-LOT14-MCP.md`](PLAN-LOT14-MCP.md) | Serveur MCP `ask_user` : un agent pose une question, l'utilisateur répond à l'oral (livré) |
| [`PLAN-LOT16.md`](PLAN-LOT16.md) | Post-traitement du transcript : vocabulaire approché, hésitations |
| [`PLAN-LOT17-RETOUCHE-IA.md`](PLAN-LOT17-RETOUCHE-IA.md) | Retouche IA d'une bulle de note (§7.12) |
| [`PLAN-18-RETOUCHE-SELECTION.md`](PLAN-18-RETOUCHE-SELECTION.md) | Retouche de la sélection au raccourci (§7.13) |
| [`PLAN-19-ACTIONS-MCP.md`](PLAN-19-ACTIONS-MCP.md) | Actions dictées (§7.14) ; sa décision D1 a été abandonnée après un test terrain |
| [`PLAN-20-CORRECTION-IA-DICTEE.md`](PLAN-20-CORRECTION-IA-DICTEE.md) | Correction IA automatique des dictées (§7.15) |
| [`PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md`](PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md) | Flux de mise à jour après le passage du dépôt en privé, protection du binaire |
| [`PLAN-24-AUDIT-PARAMETRES.md`](PLAN-24-AUDIT-PARAMETRES.md) | Audit de la fenêtre des Paramètres et lot de correctifs |
| [`PLAN-25-AUDIT-MEMOIRE-PERF.md`](PLAN-25-AUDIT-MEMOIRE-PERF.md) | Audit mémoire et performance, avec contre-audit croisé |
| [`PLAN-26-IA-SANS-CLE-API.md`](PLAN-26-IA-SANS-CLE-API.md) | IA via le compte de l'utilisateur — **caduc** le jour même, remplacé par le plan 27 |
| [`PLAN-27-MULTI-PRESTATAIRES-IA.md`](PLAN-27-MULTI-PRESTATAIRES-IA.md) | Prestataire d'IA enfichable : Anthropic ou compatible OpenAI (§7.18) |
| [`PLAN-28-PIECE-JOINTE-IMAGE-QUESTION.md`](PLAN-28-PIECE-JOINTE-IMAGE-QUESTION.md) | Image du presse-papiers jointe à la question dictée (§7.13.9) |
| [`PLAN-31-ONBOARDING.md`](PLAN-31-ONBOARDING.md) | Parcours de premier lancement (§17) et interface en deux langues (§18) |
| [`PLAN-AUDIT-ASTRA-2026-09-08.md`](PLAN-AUDIT-ASTRA-2026-09-08.md) | Correction des 14 constats de l'audit « Astra » (AST-01 à AST-14) |

## Journaux de lot

| Document | Contenu |
|---|---|
| [`LOT14-JOURNAL.md`](LOT14-JOURNAL.md) | Implémentation autonome du lot 14 : chaque décision prise sans supervision, justifiée |
| [`LOT16-JOURNAL.md`](LOT16-JOURNAL.md) | Audit du micro et post-traitement du lot 16 |

Les journaux des campagnes suivantes vivent dans [`../../harness/PROGRESS.md`](../../harness/PROGRESS.md)
et dans les messages de commit (`ia : … (§x.y) [ID]`).

## Audits

| Document | Contenu |
|---|---|
| [`AUDIT-2026-07-29.md`](AUDIT-2026-07-29.md) | Audit global : performance, organisation, dette |
| [`AUDIT-2026-09-02-MEMOIRE-PERF.md`](AUDIT-2026-09-02-MEMOIRE-PERF.md) | Audit statique mémoire, performance et préparation à la production |

## Prompts — les consignes données aux agents

| Document | Usage |
|---|---|
| [`PROMPT.md`](PROMPT.md) | Prompt de démarrage d'origine : générer l'application à partir de la spec |
| [`PROMPT-AUDIT-GLOBAL.md`](PROMPT-AUDIT-GLOBAL.md) | A produit l'audit du 29/07/2026 |
| [`PROMPT-ACTIONS-MCP.md`](PROMPT-ACTIONS-MCP.md) | Audit puis plan du lot « Actions » |
| [`PROMPT-AUDIT-LOT19.md`](PROMPT-AUDIT-LOT19.md) | Audit du lot 19 (actions dictées) |
| [`PROMPT-LOT20.md`](PROMPT-LOT20.md) | Implémentation du lot 20 (correction automatique) |

## Recettes

| Document | Contenu |
|---|---|
| [`RECETTE-20-CORRECTION-IA-DICTEE.md`](RECETTE-20-CORRECTION-IA-DICTEE.md) | Audit d'état et protocole de recette terrain du lot 20 |
