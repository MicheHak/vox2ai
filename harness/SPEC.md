# Objectif gelé — campagne « pièce jointe image »

> Ce fichier est IMMUABLE (son empreinte est vérifiée par `loop.sh` à chaque
> tour ; le réécrire arrête la campagne en code 2). Il définit le « fini ».

## Périmètre

Livrer la fonctionnalité décrite par `docs/PLAN-28-PIECE-JOINTE-IMAGE-QUESTION.md` :
**joindre l'image du presse-papiers à la question dictée** du §7.13.7, avec aperçu
retirable, fraîcheur mesurée, et dégradation explicite quand le prestataire ou l'API
n'accepte pas l'image.

Le **§2 du plan est GELÉ** : ses 21 décisions priment sur tout le reste, y compris sur une
meilleure idée trouvée en cours de route. Elles sortent d'un débat contradictoire mené le
31/08/2026 et d'un arbitrage humain. Le §4 du plan liste ce qui a été **écarté** et
pourquoi : ne pas y revenir. Le §6 donne le découpage en lots, le §7 ce que le plan ne fait
pas.

Hors périmètre, sans exception : la capture d'écran prise par VoxLocal lui-même, l'image sur
la dictée `Ctrl+²`, sur la correction automatique (§7.15) et sur la retouche de sélection,
les PDF, les fichiers, les images multiples, la scission du statut `NonTextual`, et toute
modification de `SelectionCaptureResult.ShouldAskInstead`.

## Critères d'acceptation (tous nécessaires pour `COMPLETE`)

1. Toutes les cases de `TODO.md` sont cochées.
2. La suite de tests passe à 100 %, avec un nombre de tests **strictement supérieur** au
   départ (mesuré au lancement : 630).
3. La compilation `Release` ne produit **aucun avertissement**.
4. `docs/SPEC.md` porte une section **`#### 7.13.9`** décrivant la fonctionnalité, et une
   entrée neuve en Annexe D — au prochain numéro réellement libre, vérifié dans l'Annexe D
   elle-même.
5. Un test prouve que le corps de requête **sans image** est inchangé, octet à octet, sur le
   prestataire compatible : c'est la non-régression du §7.18.4.
6. Un test prouve que `SelectionCaptureResult.ShouldAskInstead` rend exactement le même
   verdict qu'aujourd'hui sur ses six statuts : le parcours retouche ne bouge pas.
7. Aucun fichier interdit touché (cf. `PROTECTED_FILES` de `project.sh`).

## Ce que « fini » ne couvre PAS (reste humain, voir `BUGS.md`)

- La recette au micro : les onze étapes du §3 du plan et les trois refus, avec presse-papiers
  réel, micro réel et appels réseau facturés.
- Le rendu de l'aperçu à l'œil (vignette, croix, état grisé, thème sombre) : un test de rendu
  hors écran prouve la structure, jamais la lisibilité.
- La confirmation du seuil de **60 s** à l'usage.
- Tout préréglage autre qu'OpenAI (Mistral, Groq, OpenRouter, Ollama) : l'agent n'a pas le
  réseau et ne peut vérifier aucune documentation de fournisseur. La seule vérification
  admise est celle **déjà portée** par le plan (§2.4, décision 15, datée du 31/08/2026).
- L'interaction de l'écouteur de presse-papiers avec la veille / reprise (`PowerMonitor`).
