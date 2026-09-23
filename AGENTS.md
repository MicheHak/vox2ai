# AGENTS.md

Ce fichier est le point d'entrée de Codex pour tout le monorepo. La
documentation existante de Claude reste la source de vérité partagée entre les
deux agents.

- Avant toute intervention, lire intégralement [CLAUDE.md](CLAUDE.md) à la racine
  et appliquer ses consignes comme les instructions de projet de Codex.
- Suivre les renvois de ce fichier selon la tâche. Pour l'application Windows,
  lire ensuite [windows/CLAUDE.md](windows/CLAUDE.md) et respecter notamment la
  priorité normative de [windows/docs/SPEC.md](windows/docs/SPEC.md).
- Avant de travailler dans un sous-dossier, lire et appliquer les éventuels
  `CLAUDE.md` présents sur le chemin depuis la racine jusqu'à ce dossier ; leurs
  consignes locales complètent celles de la racine. Pour le harness ou sa campagne,
  lire [harness/CLAUDE.md](harness/CLAUDE.md).
- Lorsqu'une procédure de `.claude/commands/` est pertinente pour la demande,
  lire son fichier et suivre la procédure avec les outils disponibles dans Codex.
  Une commande propre à Claude Code n'est pas automatiquement disponible dans Codex.
- Maintenir les règles, décisions et connaissances dans les documents sources
  existants (`CLAUDE.md` et les documents auxquels il renvoie). Ne pas en recopier
  ou résumer le contenu ici et ne pas créer de documentation parallèle pour Codex.

`AGENTS.md` reste uniquement une passerelle de lecture ; ne le modifier que si
les chemins ou le mécanisme de cette passerelle changent.
