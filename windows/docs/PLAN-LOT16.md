# Lot 16 — Post-traitement du transcript : audit + plan

> But : améliorer la qualité perçue sur le mélange français + termes techniques/anglais.
>
> **Contrainte cadre : machine modeste, CPU seul, offline.** On ne rivalise PAS
> avec les gros modèles (Nvidia & co) — on copie leur *couche pipeline* (biasing +
> contexte + formatage), qui est du **pur code à coût CPU ~nul** et pèse le plus
> dans la qualité perçue. Tout ce qui est lourd (LLM local, changement de moteur)
> est écarté. Cible = **quick wins** uniquement.
>
> Ordre de priorité retenu (meilleur rapport minutes/gain d'abord) :
> **Phase 0 (micro) → Phase A (fuzzy + modes + contexte) → [reporté] B, C.**

---

## 1. Verdict d'audit (à lire en premier)

L'audit du code change la stratégie que j'avais esquissée oralement. Trois faits :

1. **La couche « dictionnaire » existe déjà et fonctionne.**
   `Services/VocabularyService.cs` applique des remplacements déterministes sur le
   texte final ; c'est câblé dans `TranscriptionSession.FinalizeSession`
   (lignes ~554-565) et il y a déjà une UI (`SettingsWindow`, add/remove).
   → Le lot 16 **étend** ça, il ne le réécrit pas.

2. **Les hotwords ont DÉJÀ été étudiés et écartés par l'équipe.** En toutes
   lettres dans `VocabularyService.cs` (lignes 4-5) :
   > « la réponse pragmatique à la limite de code-switching du modèle (§3.1)
   > **tant que les hotwords sherpa-onnx ne sont pas fiables sur Parakeet v3**. »
   → On ne repart donc pas de zéro sur les hotwords : il faut **trancher cette
   question avec preuve**, pas la rouvrir naïvement.

3. **Le tokenizer confirme pourquoi les hotwords coincent.** `tokens.txt` (93 Ko)
   commence par des tokens de contrôle Canary/Parakeet-v3
   (`<|nospeech|>`, `<|pnc|>`, `<|timestamp|>`, `<|emo:...|>`) et **le dossier
   modèle ne contient AUCUN `bpe.model` / `bpe.vocab`** (seulement
   encoder/decoder/joiner.int8.onnx + tokens.txt). Or les hotwords sherpa-onnx en
   `modeling-unit=bpe` réclament ce fichier BPE. Sans lui, le biasing au décodage
   ne s'amorce pas. **C'est le vrai go/no-go.**

**Conséquence : on inverse l'ordre.** Ce qui est sûr, rentable et CPU-léger passe
en premier. Ce qui est lourd ou incertain est **reporté** — ce ne sont pas des
quick wins sur cette machine.

| Priorité | Couche | Coût CPU | État réel | Traitement lot 16 |
|---|---|---|---|---|
| 🥇 | Front-end micro (AGC/gain/VAD) | ~0 | à auditer | **Phase 0** — relève le plancher |
| 🥈 | Dictionnaire déterministe → fuzzy | ~0 | ✅ existe, câblé, UI | **Phase A** — fuzzy + modes + contexte |
| 🧊 reporté | Hotwords (décodage) | faible | ⚠️ écarté « non fiable », `bpe.model` absent | **Phase B** — spike go/no-go, plus tard |
| 🧊 reporté | LLM local | **élevé** | ❌ inexistant | **Phase C** — hors quick wins, plus tard |

Pourquoi cet ordre : le micro **relève le plancher** (aucun post-traitement ne
récupère de l'audio manquant) et rend le fuzzy plus efficace ; le fuzzy + contexte
attaquent directement le mal (termes techniques/anglais) pour un coût nul. Le LLM
est le seul vrai poids CPU → écarté tant que le reste n'est pas en place.

---

## 2. Point d'accroche (partagé, à ne pas casser)

Tout le post-traitement vit dans **une seule fonction** :
`TranscriptionSession.FinalizeSession`, sur le texte final, **après** le
redécodage intégral et **avant** `_history.Add` / injection (lignes 554-565
aujourd'hui). Cette fonction est partagée par la dictée manuelle **et** les
futures sessions MCP (lot 14). Toute régression ici casse la dictée normale.

Séquence actuelle :
```
redécodage intégral → texte
  └─ VocabularyService.Apply(text, rules)   ← couche déterministe exacte
       └─ _history.Add → injection
```
Séquence cible :
```
redécodage intégral → texte
  └─ TranscriptPostProcessor.Process(text, mode, settings)   ← NOUVEAU wrapper
       ├─ exact replacements (existant, tous modes)
       ├─ fuzzy technique     (NOUVEAU, mode Prompt uniquement)
       └─ retrait hésitations (NOUVEAU, mode Prompt uniquement)
            └─ _history.Add → injection
```

---

## 3. Les deux modes (littéral vs prompt)

Nouvel enum + réglage, **paramètre optionnel** sur `TryStart` (même patron que le
lot 14 : défaut = comportement actuel préservé).

```csharp
public enum TranscriptionMode { Literal, Prompt }
```

| Mode | Usage | Couches actives |
|---|---|---|
| **Literal** | dicter du code, des identifiants | exact replacements seulement (déterministe, voulu par l'utilisateur) |
| **Prompt** | parler à un agent, prose | exact + **fuzzy** + **retrait hésitations** |

Règle d'or (cf. recherche) : en mode prompt, on **ne compresse pas** la verbosité
naturelle — elle aide l'agent. On corrige le vocabulaire et on retire les « euh »,
rien de plus. Le fuzzy est **interdit** en mode littéral (il transformerait
`useState`, `TryStart`, `git` en autre chose).

- `TranscriptionSettings.DefaultMode` (défaut : `Prompt` → préserve le
  comportement actuel où le vocabulaire s'applique).
- Sessions MCP (lot 14, si présent) : passer `Prompt`.
- Un moyen de bascule rapide (réglage, et plus tard commande vocale / profil par
  app au lot 17).

---

## 3bis. PHASE 0 — Front-end micro (le meilleur rapport minutes/gain)

**~30 min d'audit, coût CPU nul, et ça rend tout le reste plus efficace.** Le micro
AMD est faible et l'AGC dessert (cf. mémoire projet). Aucun post-traitement ne
récupère de l'audio écrêté ou manquant : c'est le **plancher** qu'on remonte ici.

Auditer `Core/AudioCapture.cs` et vérifier, dans l'ordre :
- **AGC** : `_capture.CurrentAgcGain` existe déjà. Une AGC trop agressive pompe le
  bruit de fond entre les mots et écrase les attaques. Tester : gain fixe normalisé
  vs AGC, sur une phrase type. Exposer un réglage on/off si le gain fixe est meilleur.
- **Seuil VAD** : déjà abaissé à `0.4` ([SpeechEngine.cs:236](../Core/SpeechEngine.cs#L236),
  commenté « micro-réseau du portable de test »). Vérifier qu'il n'avale pas les
  débuts de mots ; ajuster si besoin.
- **Niveau réel** : le log de fin de session sort déjà `RMS max` + `gain AGC`
  (`FinalizeSession`). Dicter 3 phrases, lire ces chiffres : RMS max < 0,01 =
  micro muet/trop faible → agir sur le gain avant toute autre chose.

Livrable : soit un correctif micro simple (gain/AGC), soit une note « rien à
gagner ici, le micro est correct » dans le journal. Dans les deux cas, 30 min bien
investies avant la Phase A.

> Si l'audit révèle un vrai problème matériel (micro intégré médiocre), le meilleur
> « quick win » de tous reste **un micro casque à 20 €** — à noter pour l'utilisateur,
> ça peut rapporter plus que tout le lot 16 réuni.

---

## 4. PHASE A — le cœur shippable (sûre, testable seul, CPU nul)

### A1. Extraire le wrapper `TranscriptPostProcessor`
`Core/TranscriptPostProcessor.cs` : `Process(string text, TranscriptionMode mode,
Settings settings, out PostProcessReport report)`. Déplace l'appel
`VocabularyService.Apply` existant dedans, ajoute les nouvelles couches. Branche-le
dans `FinalizeSession` à la place du bloc actuel 554-565. **Comportement identique
si mode=Prompt et aucune nouvelle règle** → non-régression prouvable.

### A2. Dictionnaire fuzzy (le cœur de la valeur)
Nouveau `Services/FuzzyVocabularyService.cs` + extension du modèle :
- Nouvelle liste `VocabularySettings.TechnicalTerms : List<string>` (formes
  canoniques : `git rebase`, `MCP`, `async await`, `TypeScript`, `npm`, `Claude
  Code`, `VoxLocal`, `Parakeet`, `useState`, `pull request`…). Seed par défaut.
- Normalisation accents + casse pour comparer (« ribeïse » ≈ « rebase »).
- Correction d'un token/segment vers un terme canonique **seulement si** :
  - longueur ≥ 4 caractères (jamais les mots courts → collisions),
  - distance d'édition ≤ 1 (4-6 car.) ou ≤ 2 (plus long), sur la forme normalisée,
  - le token source n'est pas déjà un terme canonique.
- **Chaque correction est journalisée** (nombre, pas le texte) pour audit.
- Mode Prompt uniquement.

> Danger n°1, répété : un post-traitement qui **abîme du texte correct** est un bug
> plus grave que laisser passer une erreur. En cas de doute, ne pas corriger.
> Les collisions (ex. « comité » ≠ « commit ») sont la raison du seuil ≥ 4 car. et
> de la distance stricte.

### A3. Retrait des hésitations (déterministe, conservateur)
Dans le wrapper, mode Prompt : retirer « euh », « heu », « hum » **isolés**
(bordés d'espaces/ponctuation), répétitions immédiates d'un même mot, doubles
espaces. Rien d'autre. Pas de reformulation.

### A4. UI + persistance
- Étendre `SettingsWindow` : édition de `TechnicalTerms`, choix du `DefaultMode`.
  Réutiliser le patron `RefreshVocabularyList` / add / remove existant.
- `SettingsService.Sanitize` : nettoyer les entrées vides de `TechnicalTerms`
  (comme déjà fait pour `Vocabulary.Rules`).

### A5. Tests (ce qui rend la Phase A validable sans humain)
`Tests` sur `TranscriptPostProcessor` / `FuzzyVocabularyService` :
- mode Literal = identité (hors règles exactes),
- mode Prompt corrige les cas seed (`ribeïse`→`rebase`),
- **cas anti-régression** : « comité », « marge » (mot français) **non** touchés,
- « euh » isolé retiré, « euhorie » **non** amputé,
- règles exactes existantes toujours honorées.

### A6. Contexte auto → alimente le dico (quick win, coût CPU nul)
La « conscience du contexte » des tier-1, en version pauvre mais efficace. À la
frontière du lot 17, mais si petit qu'il rentre ici :
- Récupérer le **repo courant** (fenêtre active / dossier de travail) et injecter,
  en termes fuzzy éphémères pour la session : **noms de fichiers**, **branche git**,
  quelques **symboles** fréquents. Ça corrige les 80 % d'erreurs qui font mal
  (noms propres du projet) pour trois lignes de code.
- Purement additif, mode Prompt, jamais persistant. Si trop juste ce soir, le
  documenter comme première tâche du lot 17.

---

## 5. PHASE B — 🧊 REPORTÉ (spike hotwords, pas un quick win)

> **Hors périmètre quick win.** À garder pour plus tard : incertain (`bpe.model`
> absent, code déjà marqué « non fiable ») et sans gain garanti. Ne PAS entamer
> tant que Phase 0 + A ne sont pas livrées et éprouvées. Documenté ici pour ne pas
> reperdre l'analyse.

Objectif le jour où on l'ouvre : trancher par **preuve**.

Objectif : répondre par **preuve** à la question « les hotwords sont-ils
exploitables sur Parakeet v3 ? », que le code déclare aujourd'hui « non fiables ».

Protocole go/no-go, dans l'ordre — **s'arrêter au premier échec** et le consigner :

1. **API C#** : confirmer que `org.k2fsa.sherpa.onnx` 1.13.4 expose bien
   `OfflineRecognizerConfig.HotwordsFile` / `HotwordsScore` et
   `OfflineModelConfig.ModelingUnit` / `BpeVocab` (inspecter l'assembly ou les
   exemples C# officiels). Si absent → **no-go**, rester sur le fuzzy.
2. **Fichier BPE** : récupérer le `bpe.model` du release k2-fsa d'origine
   (`sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8`) — il n'est PAS dans le dossier
   déployé. S'il n'existe pas dans l'archive amont → **no-go probable** pour
   `modeling-unit=bpe`.
3. **Décodage** : passer une instance de test en `modified_beam_search`
   (`SpeechEngine.cs:217` est en `greedy_search`) et charger un `hotwords-file`.
   Vérifier que le décodage **ne casse pas** avec le tokenizer à tokens spéciaux.
4. **Mesure** : sur 10-15 phrases enregistrées mêlant français + termes techniques,
   comparer WER/exactitude des termes **avec vs sans** hotwords, et la latence
   (greedy vs beam). Consigner les chiffres.

Livrable : `docs/PLAN-LOT16B-HOTWORDS.md` avec la décision (go/no-go), les preuves,
et si go : le plan de câblage propre (instance dédiée ? impact latence sur ton CPU
faible ? liste hotwords dérivée de `TechnicalTerms`).

> Ne PAS basculer l'instance finale de production en `modified_beam_search` cette
> nuit : c'est un changement acoustique qui touche toutes les dictées. Spike sur
> une instance jetable seulement.

---

## 6. PHASE C — 🧊 REPORTÉ (LLM local, le seul vrai poids CPU)

> **Hors quick wins, et le plus coûteux sur ta machine.** Un LLM, même petit, en
> int4 sur CPU faible ajoute plusieurs secondes par dictée + de la RAM. À n'ouvrir
> qu'après avoir mesuré que Phase 0 + A ne suffisent pas. Et de toute façon non
> validable sans relecture humaine (risque de corruption silencieuse).

Le jour où on l'ouvre : flag **désactivé par défaut**, téléchargement à la demande
via `ModelDownloader` (jamais dans l'installeur), et un `docs/PLAN-LOT16B-LLM.md`
tranchant runtime (ONNX Runtime GenAI vs LLamaSharp), taille modèle vs latence CPU,
budget. Piste d'avenir plus propre que « Parakeet + LLM collés » : un **speech-LLM
compact** type Qwen3-ASR-0.6B quand sherpa-onnx / ONNX Runtime GenAI le supportera
en int4 CPU (remplacement de moteur, pas rustine).

---

## 7. Changements fichier par fichier

| Fichier | Action |
|---|---|
| `Core/TranscriptPostProcessor.cs` | **créer** — wrapper des couches |
| `Services/FuzzyVocabularyService.cs` | **créer** — matching fuzzy + normalisation |
| `Models/Settings.cs` | +`TechnicalTerms`, +`TranscriptionMode DefaultMode` |
| `Core/TranscriptionSession.cs` | remplacer bloc 554-565 par l'appel wrapper ; +param mode optionnel sur `TryStart` |
| `Services/SettingsService.cs` | `Sanitize` : nettoyer `TechnicalTerms` |
| `UI/SettingsWindow.xaml(.cs)` | UI termes techniques + choix du mode |
| `Tests/` | tests du wrapper + fuzzy |
| `Services/VocabularyService.cs` | **inchangé** (réutilisé tel quel) |

---

## 8. Garde-fous

- `dotnet build` vert après chaque étape ; jamais de commit rouge.
- **Non-régression** : mode Prompt + pas de nouveau terme = sortie identique à
  aujourd'hui. Le test A5 le prouve.
- Fuzzy **jamais** en mode littéral ; seuils conservateurs (≥ 4 car., distance
  stricte) ; tout est journalisé.
- Ne pas toucher `SpeechEngine` de production (Phase B = instance jetable).
- Ne pas alourdir l'installeur (Phase C = download-on-demand, désactivé).
- Ne pas réécrire `docs/SPEC.md`. Notes → `docs/LOT16-JOURNAL.md`.
- Principe : abîmer du texte correct > laisser passer une erreur, en gravité.

---

## 9. Recette manuelle (au réveil)

- [ ] Dicter une phrase FR normale en mode Prompt → identique à avant (non-régression).
- [ ] Dicter « fais un git rebase puis un commit » → « rebase »/« commit » corrects.
- [ ] Dicter un mot proche d'un terme technique mais français (« comité »,
      « marge ») → **non** transformé.
- [ ] Dicter du code en mode Literal → aucun mot mangé, aucune correction fuzzy.
- [ ] « euh » au milieu d'une phrase (mode Prompt) → retiré, le reste intact.
- [ ] Éditer la liste des termes techniques dans les réglages → persiste, s'applique.
- [ ] (Phase B) lire `PLAN-LOT16B-HOTWORDS.md` : décision go/no-go + chiffres.

---

## 10. Découpage horaire

**Périmètre quick wins de la nuit = Phase 0 + Phase A. B et C sont reportés.**

| # | Tâche | Durée |
|---|---|---|
| 0 | Audit micro (AGC/gain/VAD) + correctif ou note | 0 h 30 |
| A1 | Wrapper `TranscriptPostProcessor` + branchement | 1 h 00 |
| A2 | Fuzzy + normalisation + seed | 1 h 30 |
| A3 | Retrait hésitations | 0 h 30 |
| A4 | UI + persistance + sanitize | 1 h 00 |
| A5 | Tests | 1 h 00 |
| A6 | Contexte auto (si le temps) | 0 h 45 |
| | **Total quick wins** | **~6 h 15** |
| ~~B~~ | ~~Spike hotwords~~ | 🧊 reporté |
| ~~C~~ | ~~Spike LLM~~ | 🧊 reporté |

Nuit courte : **Phase 0 + A1→A5** suffisent pour un gain réel, sûr et shippable.
A6 en bonus. B et C ne s'ouvrent pas tant que ça n'est pas éprouvé.

---

## 11. Les pièges, rassemblés

1. **Ne pas réinventer le dictionnaire** — `VocabularyService` existe et marche,
   on l'étend.
2. **Le `bpe.model` est absent** — c'est le go/no-go des hotwords, à tester AVANT
   tout câblage. Le code dit déjà « non fiable » : preuve exigée.
3. **Fuzzy = collisions** — seuils stricts, mode prompt seulement, tout journalisé.
4. **Point d'accroche partagé** — `FinalizeSession` sert aussi la dictée manuelle ;
   non-régression obligatoire (test A5).
5. **Ne pas basculer l'instance de prod en beam search** cette nuit.
6. **LLM = corrupteur silencieux** — désactivé, spike seulement.
