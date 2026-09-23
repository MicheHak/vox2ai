# CLAUDE.md

Ce dépôt est le monorepo de VoxLocal. Chaque produit vit dans un dossier de
premier niveau et conserve ses propres choix techniques, commandes et
documentation.

- `windows/` : application WPF existante. Avant toute modification, lire
  `windows/CLAUDE.md` ; `windows/docs/SPEC.md` est normative pour ce produit.
- `ios/` : emplacement réservé à l'application iOS. Aucune pile technique n'est
  encore arrêtée.
- `landing-page/` : site public Laravel / Blade, Tailwind CSS, Alpine.js et
  Motion, compilé avec Vite. Lire `landing-page/README.md` pour le lancement
  local et les choix d'intégration.
- `harness/` et `.claude/commands/` : outillage transversal du dépôt,
  actuellement configuré pour la campagne de l'application Windows.

Les fichiers placés à la racine doivent être transversaux au monorepo. Les
commandes de build et de test s'exécutent depuis le dossier du produit concerné.
Ne pas introduire de dépendance entre produits sans documenter d'abord le
contrat partagé et son propriétaire.

Avant de travailler dans un sous-dossier, lire tout `CLAUDE.md` rencontré sur le
chemin. Les conventions locales complètent celles-ci.
