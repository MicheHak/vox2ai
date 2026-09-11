# Défauts trouvés hors tâche & reste-à-faire humain — « pièce jointe image »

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

- [ ] **Recette au micro** — dérouler les onze étapes du §3 de
      `docs/PLAN-28-PIECE-JOINTE-IMAGE-QUESTION.md` avec presse-papiers réel, micro réel et
      appels facturés : capture fraîche jointe d'office, croix pendant la dictée, image
      ancienne (aperçu grisé + clic « Joindre »), et les trois refus (pas d'image, capacité
      absente, image illisible).
- [ ] **Non-régression du parcours retouche au micro** — sélectionner du texte avec une image
      dans le presse-papiers, vérifier que la retouche se comporte exactement comme avant, y
      compris le message §8.4 sur le contenu non textuel non préservé.
- [ ] **Rendu de l'aperçu à l'œil** — vignette, croix, état grisé, ligne d'avertissement ; en
      thème clair ET sombre, sur écran secondaire, et badge désactivé. Le test de rendu hors
      écran prouve la structure, jamais la lisibilité.
- [ ] **Confirmer le seuil de 60 s** à l'usage, et l'ajuster si les captures « fraîches »
      arrivent souvent au-delà.
- [ ] **Préréglages autres qu'OpenAI** (Mistral, Groq, OpenRouter, Ollama) — la case
      d'attestation est renseignée par l'utilisateur : vérifier qu'une attestation juste donne
      un envoi qui marche, et qu'une attestation fausse tombe proprement sur la reprise sans
      image. L'agent n'a pas le réseau et n'a rien pu vérifier de ces fournisseurs.
- [ ] **Veille / reprise** — vérifier que l'écouteur de presse-papiers survit à une mise en
      veille (interaction possible avec `PowerMonitor`, §5.1.8), ou qu'un âge redevenu inconnu
      se comporte bien comme « clic requis ».
- [ ] **Coût réel d'une question avec image** — mesurer une fois le surcoût en jetons, et le
      consigner dans la spec s'il change la façon de régler la puissance.

## Défauts découverts hors tâche

- [ ] **`CLAUDE.md` annonce « 590 tests »** alors que la base réelle est de 630 (préflight du
      31/08/2026). Corrigé par la tâche `[S2]` — laissé ici comme trace de l'écart trouvé.
- [ ] **Le `§4.1` de `docs/SPEC.md` n'énumère pas `Core/ClipboardFreshness.cs`** (posé par la
      tâche `[F1]`), alors que l'arborescence semble exhaustive pour `Core/`. `Core/ClipboardImage.cs`
      (tâche `[I1]`) tombera dans le même trou. Hors tâche `[F2]`, non corrigé : une ligne à
      ajouter au §4.1 quand un humain relira le lot.
