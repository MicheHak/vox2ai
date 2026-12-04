# CLAUDE.md

Ce dépôt est le monorepo de Vox2AI. Chaque produit vit dans un dossier de
premier niveau et conserve ses propres choix techniques, commandes et
documentation.

- `windows/` : application WPF existante. Avant toute modification, lire
  `windows/CLAUDE.md` ; `windows/docs/SPEC.md` est normative pour ce produit.
- `ios/` : emplacement réservé à l'application iOS. Aucune pile technique n'est
  encore arrêtée.
- `landing-page/` : site public Laravel / Blade, Tailwind CSS, Alpine.js et
  Motion, compilé avec Vite. Lire `landing-page/README.md` pour le lancement
  local et les choix d'intégration.
  Ce projet hébergera aussi l'API IA du plan 33 (routes `/api/v1`, code sous
  `app/Ai/`), dont l'application Windows est cliente.
- `docs/CONTRAT-API-IA.md` : contrat partagé entre `windows/` et `landing-page/`
  (propriétaire : le serveur), avec ses exemples dans `docs/contrat-api-ia/exemples/`.
  Il fait foi pour tout ce qui traverse le réseau entre les deux produits.
- `harness/` et `.claude/commands/` : outillage transversal du dépôt,
  actuellement configuré pour la campagne de l'application Windows.

Les fichiers placés à la racine doivent être transversaux au monorepo. Les
commandes de build et de test s'exécutent depuis le dossier du produit concerné.
Ne pas introduire de dépendance entre produits sans documenter d'abord le
contrat partagé et son propriétaire.

Avant de travailler dans un sous-dossier, lire tout `CLAUDE.md` rencontré sur le
chemin. Les conventions locales complètent celles-ci.
