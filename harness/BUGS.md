# Défauts hors tâche et reste-à-faire HUMAIN

> L'agent y note ce qu'il découvre sans le corriger (hors périmètre de sa
> tâche). Les entrées « humain » ci-dessous sont posées d'avance : la boucle ne
> doit PAS les traiter.

## Reste-à-faire humain (posé au lancement de la campagne — ne pas traiter)

- [ ] **Lot H — la veille** (C4) : correctif + vérification MANUELLE au micro
      (dicter, mettre en veille, reprendre — aucun texte injecté). Voir §6.
- [ ] **Lot I — presse-papiers Windows** (S6) : décision produit en attente
      (exclure les dictées de Win+V par défaut, oui/non), puis correctif +
      vérification Win+V à la main. Voir §6.
- [ ] **Banc de recette du lot A** (§6 lot A → §5-1 de l'audit) : le code est
      livré et testé (A1-A3, 277 tests verts), mais le GAIN n'est pas mesuré.
      Protocole : une dictée volontaire sans champ focalisé → bulle, attendre
      1 s, fenêtres de 30 s badge caché, avec 1 puis 5 bulles, aura active puis
      coupée. Exige le micro réel, donc un humain — et l'audit signale qu'un
      déclenchement synthétique a déjà contaminé un banc (texte injecté, appel
      IA facturé, bulles parasites) : couper `ai.autoCorrect` avant.
      ⚠ Cet item manquait à la liste : le harness aurait pu revendiquer
      `COMPLETE` sans que la performance visée par le lot A soit vérifiée.
- [ ] **Mesure P5 après le lot G** : N × 20 dictées, relevé `PrivateMemorySize64`
      (protocole au §2-P5 de l'audit).
- [ ] **Relecture des commits lot par lot** à la fin de la campagne.
- [ ] **Recette au micro** après la campagne (une dictée, une bulle, une
      retouche) et **relance de VoxLocal**.
- [ ] Facultatif (écarté du lot K par prudence) : extraction
      `Core/SelectionRewriteFlow.cs` (§2-O2 de l'audit, « second temps »).

## Défauts découverts en route par l'agent

(aucun pour l'instant)
