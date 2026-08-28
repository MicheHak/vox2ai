# Objectif gelé — campagne « multi-prestataires »

> Ce fichier est IMMUABLE (son empreinte est vérifiée par `loop.sh` à chaque
> tour ; le réécrire arrête la campagne en code 2). Il définit le « fini ».

## Périmètre

Exécuter les lots **S** (spec), **P** (interface, façade, clés), **O** (prestataire
compatible OpenAI), **U** (Paramètres) et **F** (finition) du plan
`docs/PLAN-27-MULTI-PRESTATAIRES-IA.md` : la retouche (§7.12), la question et la
retouche de sélection (§7.13) et la correction automatique (§7.15) passent par l'API
du **prestataire choisi**, Claude/Anthropic restant le **défaut** et le comportement
de référence. Les décisions techniques du **§2.1 du plan sont GELÉES** et priment sur
ses §4-§5. Le document de référence est PROTÉGÉ (`PROTECTED_FILES` de `project.sh`).

**HORS périmètre** — aucune tâche n'y touche : les Actions (§7.14 : `ClaudeCodeAgent`,
`ActionService`, l'UI Actions) et le serveur MCP `ask_user` (`McpStdioBridge`,
`McpPipeServer`), l'échelle de puissance par prestataire (§5.5 du plan, reportée), un
backend VoxLocal portant la clé, le streaming des réponses, la mise en avant d'Ollama.

## Critères d'acceptation (tous nécessaires pour `COMPLETE`)

1. Toutes les cases de `TODO.md` sont cochées.
2. La suite de tests passe à 100 %, avec un nombre de tests **strictement
   supérieur** au départ (mesuré au lancement : 459, suite verte 459/459 le
   28/08/2026).
3. La compilation ne produit aucun avertissement (analyseurs actifs,
   `TreatWarningsAsErrors`).
4. `docs/SPEC.md` porte la section « Prestataire d'IA enfichable » (tâche [S1]) et
   les encadrés « Correction (plan 27, 28/08/2026) » aux §7.12, §7.13, §7.15, §7.16 et
   au § des Paramètres IA (tâche [S2]), chacun avec son entrée d'Annexe D.
5. Non-régression du parc : aucun test existant n'est modifié ni supprimé pour
   verdir la suite ; un `settings.json` d'avant la campagne (sans `Provider`) se
   charge en prestataire `anthropic` et produit le même câblage qu'avant (test de
   la tâche [O4]).
6. Aucun fichier interdit touché (cf. `PROTECTED_FILES` de `project.sh`).

## Ce que « fini » ne couvre PAS (reste humain, voir `BUGS.md`)

- La **recette réelle** : retouche, question, correction et « Tester la clé » sur
  Anthropic (non-régression) ET sur un prestataire compatible réel (clé OpenAI,
  Mistral, Groq… ou Ollama local) — l'agent n'a pas le réseau.
- La vérification des cinq base URL de préréglage au premier usage réel.
- Relecture des commits, relance de VoxLocal, décisions produit reportées (§7 du
  plan).
