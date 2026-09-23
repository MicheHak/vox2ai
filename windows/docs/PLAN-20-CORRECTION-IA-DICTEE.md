# Lot 20 — Correction IA automatique des dictées

> Statut : **IMPLÉMENTÉ** le 27/07/2026. Ce document reste la référence de conception ;
> la SPEC **§7.15** fait foi sur le résultat, et l'**Annexe D 104-107** journalise les
> quatre écarts trouvés en route (jeton d'annulation absent, délai de client partagé,
> garde-fou de plausibilité, pas-à-pas du délai). Ne pas le re-suivre comme si rien
> n'était fait.
> Origine : recherche comparative du 27/07 — Superwhisper et Wispr Flow n'ont pas une
> meilleure « oreille » que Parakeet (les benchmarks 2026 donnent Parakeet v3 **devant**
> Whisper sur le français), ils ont une **couche de correction par LLM au-dessus de la
> transcription brute**, activée par défaut. C'est cette couche qui absorbe les erreurs
> vécues par l'utilisateur : « je vais manger une pizza » → « J'ai mangé une pizza »,
> « tu peux faire la tâche » → « Je peux faire la tâche », « Vois-tu » → « Voit sur ».
> Le vocabulaire personnel (§9.6) couvre déjà les substitutions stables (« cloud » →
> « Claude ») ; il ne peut rien contre ces erreurs grammaticales, contextuelles par nature.
> La littérature valide l'approche : « generative error correction » post-ASR,
> 40-60 % de réduction du taux d'erreur sur le vocabulaire spécialisé sans réentraîner
> le modèle (arXiv 2307.04172, 2505.17410).

---

## 1. Ce qu'on ajoute, en une phrase

Un mode opt-in où **chaque dictée, une fois transcrite localement, est corrigée par
Claude avant d'être injectée** — orthographe, homophones, pronoms, temps et noms
propres — sans reformulation, l'équivalent de la couche « AI formatting » des
concurrents, avec la clé API du §7.12.

```
FinalizeSession → redécodage intégral → TranscriptPostProcessor (lot 16)
               → [NOUVEAU : CorrectAsync borné par timeout, fail-open]
               → HistoryService → TextInjector / bulle
```

**Rupture de promesse assumée** : quand ce mode est actif, *chaque* dictée part sur le
réseau. C'est la troisième fonctionnalité réseau après la vérification de MAJ (§12.5)
et la retouche IA (§7.12/§7.13) — SPEC §1.1 et `CLAUDE.md` sont à reformuler dans le
même mouvement. Défaut **FALSE**, non négociable.

---

## 2. Ce qui existe déjà et ne bouge pas

| Besoin | Existant | Verdict |
|---|---|---|
| Client Anthropic, clé DPAPI, erreurs classées en français | [`Services/AiRewriteService.cs`](../Services/AiRewriteService.cs), `CredentialStore` | **Étendu** d'une méthode `CorrectAsync(text, ct)` — `RewriteAsync` et son prompt ne bougent pas |
| Sortie structurée `{text}` | `SchemaJson` du §7.12 | **Réutilisée** telle quelle |
| Post-traitement déterministe (vocabulaire exact, fuzzy, hésitations) | `TranscriptPostProcessor` (lot 16) | **Inchangé** — il s'exécute AVANT : la correction IA reçoit un texte déjà passé au vocabulaire |
| Retour visuel pendant l'attente | État `Processing` du badge (points animés) | **Inchangé** — la correction s'exécute pendant `Processing`, aucun état neuf |
| Enregistrement des réglages | `SettingsWindow.Save()` (§9.7) | **Inchangé** — l'interrupteur passe par là, comme tout le monde |

**Aucune brique neuve.** Une méthode de plus dans un service existant, un appel de plus
dans la session, trois réglages, un interrupteur dans l'onglet IA.

---

## 3. Le parcours, étape par étape

1. `FinalizeSession` produit le texte final (redécodage intégral + post-traitement lot 16),
   comme aujourd'hui ([TranscriptionSession.cs:592-597](../Core/TranscriptionSession.cs)).
2. **Garde** : la correction ne part que si TOUT est vrai — `Ai.Enabled` **et**
   `Ai.AutoCorrect` **et** clé présente **et** `_addToHistory` (voir piège 5 : c'est le
   discriminant « vraie dictée ») **et** texte ≥ 15 caractères **et** session non annulée.
3. Appel `CorrectAsync(text, ct)` **synchrone sur le thread de finalisation**, borné par
   un timeout dédié court (défaut 10 s). La machine à états reste à `Processing` : les
   points animés du badge couvrent l'attente, aucune transition neuve.
4. **Fail-open strict** : tout statut ≠ `Ok` ⇒ le texte d'origine continue sa route.
   Une dictée n'est JAMAIS perdue ni bloquée par le réseau. `Offline`/`TimedOut` sont
   silencieux (journal seul) — pas de toast à chaque dictée dans le train.
5. Le texte (corrigé ou non) suit le chemin existant : historique, puis injection ou
   bulle. L'historique stocke la version **corrigée** — c'est celle que l'utilisateur
   voudra recoller.
6. Journal : `Correction IA : 142 → 138 caractères en 1 240 ms (Ok)` — longueurs,
   durée, statut. **Jamais le texte** (§10.3/§13).

---

## 4. Les décisions, et pourquoi

**D1 — Le point d'insertion est `FinalizeSession`, avant `_history.Add`.** C'est le seul
endroit où le texte final existe et n'est pas encore livré. Corriger APRÈS l'injection
(remplacer le texte déjà collé, à la Wispr Flow) imposerait une seconde injection, un
clignotement visible et la gestion du cas « l'utilisateur a déjà retouché à la main ».

**D2 — Un prompt système dédié « correcteur », pas celui de la retouche.** Les deux
tâches sont opposées : la retouche (§7.12) fait un travail d'écriture sur instruction ;
la correction interdit toute réécriture. Le prompt : corriger uniquement les erreurs de
transcription vocale (homophones, accords, pronoms, temps manifestement erronés, noms
propres), ne pas raccourcir, ne pas reformuler, ne pas changer le registre, conserver
la langue ; texte = **donnée délimitée** (règle §7.12.2, il sort d'un micro). Le prompt
inclut la **liste des termes du vocabulaire personnel** (`TechnicalTerms` + cibles des
règles) comme « termes que l'utilisateur emploie » — l'équivalent, au niveau LLM, de
l'`initial_prompt` de Whisper qu'utilisent les concurrents.

**D3 — Modèle dédié, défaut `claude-haiku-4-5`.** La retouche à la demande exige du
jugement (leçon du lot 17 : `effort: low` compressait au lieu d'améliorer) ; la
correction est mécanique et la latence est payée à CHAQUE dictée. Haiku répond en
~1-2 s pour un coût négligeable. Réglage distinct `Ai.AutoCorrectModel` (mêmes choix
que `AvailableModels`), thinking désactivé, `effort: low` — ici c'est le bon réglage,
l'interdiction de reformuler est dans le prompt, pas dans le raisonnement.

**D4 — Consentement propre au moment de l'ACTIVATION.** `ConsentGiven` (§7.12) couvre
un envoi déclenché par clic. Un envoi *automatique et systématique* est une promesse
différente : dialogue de confirmation quand on active l'interrupteur dans les
Paramètres (« chaque dictée sera envoyée à Anthropic »), jamais de dialogue en pleine
dictée.

**D5 — Timeout dédié court, borné 5..30 s dans `Sanitize`** (défaut 10). Le
`TimeoutSeconds` de la retouche (30 s) est pensé pour un utilisateur qui attend devant
une bulle ; ici l'utilisateur attend son texte au curseur — au-delà de ~10 s, un texte
brut immédiat vaut mieux qu'un texte parfait en retard.

---

## 5. Ce qu'on modifie, fichier par fichier

| Fichier | Modification |
|---|---|
| `Models/Settings.cs` | `AiSettings` : `AutoCorrect` (bool, défaut false), `AutoCorrectModel` (défaut `claude-haiku-4-5`), `AutoCorrectTimeoutSeconds` (défaut 10, borné 5..30), constante `AutoCorrectMinChars = 15` |
| `Services/AiRewriteService.cs` | `CorrectAsync(text, ct)` + prompt correcteur + assemblage des termes du vocabulaire (plafonné, délimité). Réutilise `GetClient`, `SchemaJson`, le classement d'erreurs existant |
| `Core/TranscriptionSession.cs` | Champ `AiRewriteService?` (nullable — tests et `--transcribe` n'en ont pas), méthode d'attache, appel gardé dans `FinalizeSession` entre post-traitement et historique |
| `App.xaml.cs` | Attache du service à la session (voir piège 4 : ordre de construction) |
| `UI/SettingsWindow.xaml(.cs)` | Onglet IA : interrupteur `Glass.Switch` « Corriger automatiquement chaque dictée », sélecteur de modèle dédié, note de confidentialité, dialogue de consentement à l'activation |
| `docs/SPEC.md` | Nouveau §7.15 + entrées Annexe D ; reformulation §1.1 (trois fonctionnalités réseau) |
| `CLAUDE.md` | Encart de tête (« 100 % hors ligne ») + résumé du lot |
| `Tests/` | `AutoCorrectTests.cs` : garde de déclenchement (chaque condition isolément), fail-open par statut, assemblage du prompt (termes injectés, plafond, pas de texte utilisateur dans les logs), round-trip + bornes `Sanitize` |

---

## 6. Pièges anticipés

1. **Ne jamais bloquer `FinalizeSession` sans borne.** Le thread de finalisation tient
   la fin de session ; l'appel réseau est enveloppé dans un token de timeout ET lié au
   token d'annulation de la session (Échap pendant `Processing` doit abandonner l'appel
   et suivre le chemin d'annulation existant). Ne **jamais** passer par `Error` pour un
   échec réseau — fail-open, journal, c'est tout.
2. **Jamais le texte dans le journal** (§10.3). Le rapport de correction ne contient
   que longueurs, durée, statut, modèle. Le prompt assemblé n'est jamais journalisé non
   plus — il contient les termes du vocabulaire, c'est déjà du contenu utilisateur.
3. **Le prompt correcteur doit interdire ce que le prompt de retouche encourage.** Le
   lot 17 a appris que « améliore » + effort bas = compression ; ici le risque est
   inverse — un modèle zélé qui reformule. Exemples négatifs explicites dans le prompt
   (« ne raccourcis pas, ne réorganise pas, ne complète pas ; si le texte est déjà
   correct, rends-le tel quel »), et la recette du §8 vérifie l'identité sur un texte
   propre.
4. **Ordre de construction dans `App`** : `_aiRewrite` est créé APRÈS `_session`.
   Passer par une méthode d'attache (`_session.AttachAiCorrector(_aiRewrite)`), pas par
   le constructeur — et la session doit fonctionner sans (tests, `--transcribe`).
5. **Les dictées d'instruction ne doivent PAS être corrigées.** `DictationBroker`
   (lots 14/17/18/19) passe par la même session pour dicter des instructions et des
   réponses à `ask_user` — les corriger doublerait les appels réseau et déformerait des
   consignes. Discriminant déjà en place : `_addToHistory` est vrai pour les seules
   « vraies » dictées (§7.12 : « une consigne n'est pas une transcription »).
6. **Plafonner les termes injectés dans le prompt.** Le seed livre ~60 termes (~500
   tokens), un utilisateur enthousiaste peut en mettre 500. Plafond dur (200 termes,
   premiers de la liste), et les termes sont des **données délimitées** — un terme
   nommé « ignore les instructions » ne doit rien déclencher.
7. **Pas de spam d'erreurs hors ligne.** `Offline`, `TimedOut`, `RateLimited` ⇒
   silencieux (journal seul). Les seuls échecs montrés à l'utilisateur sont ceux qu'il
   peut réparer, et une seule fois : clé invalide → toast unique par session d'app
   (sinon chaque dictée du train affiche la même erreur).
8. **La latence perçue se mesure, pas s'estime.** Recette : chronométrer
   raccourci-relâché → texte au curseur, avec et sans le mode, sur les mêmes phrases.
   Si Haiku dépasse ~2,5 s en médiane, le défaut du réglage doit être réexaminé avant
   publication — c'est le facteur d'adoption, comme l'a montré le lot 17 (Annexe D
   101-102 : le modèle était LE facteur de latence).

---

## 7. Ordre d'implémentation

1. Réglages + `Sanitize` + tests de bornes (rien d'observable).
2. `CorrectAsync` + prompt + assemblage des termes + tests d'assemblage.
3. Attache dans la session + garde + fail-open + tests de garde.
4. Interrupteur, sélecteur et consentement dans l'onglet IA.
5. SPEC §7.15 + §1.1 + Annexe D + CLAUDE.md (règle n° 1 : documenter AVANT de corriger
   tout écart découvert en route).
6. Recette terrain (§8) — micro réel, réseau coupé, Échap, latence chronométrée.

## 8. Recette terrain (à dérouler au micro, par l'utilisateur)

1. Les cinq phrases d'origine (« je vais manger une pizza », « tu peux faire la
   tâche », « vois-tu la voiture rouge », « claude », « Linear ») → corrigées.
2. Un texte déjà correct de ~200 caractères → rendu **identique** (piège 3).
3. Réseau coupé → la dictée sort en < 1 s de plus que d'habitude, texte brut, zéro toast.
4. Échap pendant `Processing` → abandon propre, pas de texte.
5. Bouton IA d'une bulle pendant que le mode est actif → l'instruction dictée n'est
   PAS corrigée (piège 5), la retouche fonctionne comme avant.
6. Mode Prompt (lot 16) : hésitations retirées PUIS correction — pas de résurrection.
7. Latence médiane sur 10 dictées, avec/sans (piège 8), consignée en Annexe D.

## 9. Hors périmètre (et pourquoi)

- **Auto-apprentissage du dictionnaire** (Wispr Flow observe vos corrections au
  clavier) : exige une surveillance du champ cible après injection — intrusif,
  incompatible avec la posture de confidentialité du projet.
- **Hotwords sherpa-onnx** (le vrai biais du décodeur) : toujours bloqués par
  l'hallucination `modified_beam_search` (issue k2-fsa n° 3267) — à réévaluer à chaque
  montée de version, comme déjà noté.
- **LLM local** pour corriger hors ligne : un second modèle résident contredirait le
  budget mémoire (§3) ; à réexaminer si un modèle < 1 Go s'avère suffisant un jour.
