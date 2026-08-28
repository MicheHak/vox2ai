# Défauts trouvés hors tâche & reste-à-faire humain — « multi-prestataires »

> Deux choses, volontairement au même endroit : c'est la file d'action de
> l'humain quand la campagne se termine.
>
> 1. **Défauts découverts hors tâche** — l'agent les CONSIGNE et ne les corrige
>    pas : une correction non demandée n'est ni testée ni relue.
> 2. **Reste-à-faire humain** — tout ce qui ne passe pas la grille d'une tâche
>    automatisable : vérification à l'œil, recette manuelle, décision produit,
>    appel réseau, publication. À poser D'AVANCE, avant de lancer la boucle.
>
> La boucle ajoute elle-même une ligne ici quand elle commite un **sauvetage**
> (travail d'un tour coupé, tests verts mais tâche non relue).

## Reste-à-faire humain

- [ ] **Recette réelle après la campagne** (PLAN-27 §6, lignes H) : sur Anthropic
      d'abord — retouche de bulle, question Ctrl+&, correction auto, « Tester la
      clé », molette — pour la NON-RÉGRESSION ; puis sur un prestataire compatible
      réel (clé OpenAI, Mistral ou Groq, ou Ollama local sans clé) : les mêmes
      gestes. L'agent n'a pas le réseau : rien de cela n'est vérifié par la boucle.
      **Fait le 28/08 (14 h 26 – 14 h 54) sur OpenAI**, clé seule collée, aucun autre
      réglage : correction auto ×2 (`gpt-5.6-luna`, 1,9 s et 2,7 s, Ok, injectées) et
      question Ctrl+& (`gpt-5.6-terra`, effort medium, 2,4 s, Ok). **Restent** : la
      retouche de sélection, la molette Ctrl+Alt, « Tester la clé » sur OpenAI ; et
      toute la non-régression Anthropic.
- [ ] **Vérifier les cinq base URL de préréglage** (PLAN-27 §2.1.1) au premier usage
      réel — elles sont écrites de mémoire, sans réseau. OpenAI vérifiée en réel le
      28/08 ; Mistral, Groq, Ollama, « personnalisé » restent à voir.
- [x] Relecture des commits de la campagne (`git log --oneline`, identifiants
      `[P2]`…), relecture ciblée des tours signalés SANS-TEST, relance de VoxLocal
      (`bin/Release/net8.0-windows/win-x64/VoxLocal.exe`). **Clôture du 28/08** :
      15 commits (13 tâches + armement + révision Annexe D 164), 0 SANS-TEST,
      0 sauvetage, 0 `essai2`, suite rejouée avant le merge dans `main`.
- [ ] **Décisions produit reportées** (PLAN-27 §7 et §2.1) : échelle de puissance
      par prestataire (§5.5 du plan) ; `response_format` json_schema en option pour
      les prestataires qui le supportent ; bouton « Actualiser » interrogeant
      `GET {base}/models` ; mise en avant d'Ollama (« retouche 100 % locale ») ;
      streaming des réponses ; backend VoxLocal portant la clé (question
      commerciale).
- [ ] **Hérités, hors campagne** : lot B du PLAN-25 (mesures 2-3 h, `dotnet-counters`,
      CPU au repos) puis lots C/D (décisions de spec après B) ; fuite unique du
      `MMDevice` au démarrage (`App.xaml.cs:343`, consignée le 27/08) ; relecture
      lot par lot + recette micro de la campagne d'audit du 29/07 ; la branche
      `campagne-parametres` (PLAN-24, armée, jamais lancée) est encore sur le
      moteur v1.1.0 — rejouer `init.sh --export` depuis la source avant de la
      reprendre.
- [ ] **Environnement** : un `VoxLocal.exe --mcp-stdio` lancé par une session Claude
      ÉLEVÉE (VS Code administrateur) résiste au `Stop-Process` du harness et
      verrouille l'exe — fermer cette session avant toute campagne (constaté le
      27/08). Vérifié sain le 28/08 avant ce lancement (trois ponts non élevés).

## Défauts découverts hors tâche

<!-- Format : - [ ] **titre** (fichier:ligne) — ce qui cloche, ce qu'on attendait -->
- [ ] **Test instable `NoteBubbleRestTests.UneBulleNonRecenteGeleSesHorlogesAuReposEtLesReprendAuSurvol`** (Tests/NoteBubbleRestTests.cs) — rouge une fois sur deux exécutions de la suite complète au tour [O1] (28/08), vert seul et vert à la reprise immédiate de la suite entière : horloges réelles, sensible à la charge de la machine. Hors périmètre du plan 27, non corrigé.
- [x] **CORRIGÉ le 28/08 en session interactive (Annexe D 164)** — défauts vérifiés par
      préréglage, échelle de puissance OpenAI, panneau « Avancé » qui refuse les saisies à
      forme de clé, `Sanitize` qui les vide, journal masqué (`MaskModelForLog`). L'entrée
      d'origine est conservée ci-dessous pour mémoire.
      **Le champ « Modèle » du prestataire compatible accepte une CLÉ** (recette du
      28/08, 13 h 39) — l'utilisateur a collé sa clé OpenAI dans `Compat.Model` ; elle
      s'est retrouvée en CLAIR dans `settings.json` (interdit, §10.4) pendant que le
      magasin restait vide, donc prestataire indisponible et Ctrl+& muet (seule une
      notification de zone de notification, aucune ligne de journal). Deux
      correctifs à trancher : `Sanitize` vide un modèle qui a la forme d'une clé
      (`sk-`, `sk-ant-`, longueur > 60…) et le journalise ; l'onglet IA distingue
      mieux les deux champs (libellé « Identifiant du modèle, ex. gpt-4.1-mini »,
      champ de clé masqué avec « Tester »). Et journaliser le refus de Ctrl+& pour
      indisponibilité (§13 : un motif, jamais un contenu).
      **AGGRAVATION constatée à 13 h 44 : `OpenAiCompatProvider` journalise
      `modèle {Compat.Model}` VERBATIM** (« Question IA démarrée (prestataire
      openai-compat, modèle sk-proj-…) ») — un champ LIBRE saisi par l'utilisateur
      est écrit tel quel au journal, donc la clé a fui dans `voxlocal-2026-08-28.log`.
      Violation directe du §13. Correctif prioritaire : ne journaliser pour ce
      prestataire qu'un modèle BORNÉ (≤ 40 car., sans `sk-`/`key`/`token`, sinon
      « (modèle masqué) »), et faire refuser par `Sanitize` tout modèle à forme de clé.
      La clé exposée a été régénérée par l'utilisateur (à confirmer).
- [ ] **`AiRewriteService.HasKey` sans usage depuis [O5]** (Services/AiRewriteService.cs:304) — la façade expose encore une propriété qui lit `credentials.HasKey()` SANS identifiant, donc toujours la clé `anthropic` : son dernier appelant (`TranscriptionSession`) est passé à `IsAvailable`. Piège pour les lots U : le laisser inviterait à câbler l'UI dessus. À retirer hors tâche.
