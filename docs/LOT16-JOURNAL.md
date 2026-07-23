# Lot 16 — Journal (Phase 0 + Phase A)

> Périmètre de la session : **Phase 0 (audit micro)** + **Phase A (post-traitement :
> wrapper, fuzzy, hésitations, UI, tests)**. Phases B (hotwords) et C (LLM) **gelées** 🧊.
> Source de vérité : [docs/PLAN-LOT16.md](PLAN-LOT16.md).

---

## Étape 0 — Lecture du code existant (avant toute modif)

Résumé factuel des cinq points d'accroche imposés par le brief, pour réutiliser
l'existant **tel quel** au lieu de le réécrire.

### `Services/VocabularyService.cs` — la couche déterministe (à réutiliser)
- `static string Apply(string text, IReadOnlyList<VocabularyRule> rules, out int replacements)`.
- Pour chaque règle `From → To` : `Regex.Replace` sur `\bFrom\b`, **insensible à la
  casse**, `From`/`To` échappés. Préserve la **majuscule initiale** (« Marge » →
  « Merge ») quand la source est capitalisée et la cible minuscule.
- Pur, sans état, sans dépendance native. **Verdict : je l'appelle inchangé depuis le
  nouveau wrapper.** Gère déjà le multi-mot (`\bfrom\b` accepte les espaces).

### `Core/TranscriptionSession.cs` — `FinalizeSession`, bloc ~554-565 (point d'accroche partagé)
- Après le **redécodage intégral** (≤ 20 s) et **avant** `_history.Add` / injection.
- Aujourd'hui : `if (text.Length > 0 && rules.Count > 0) text = VocabularyService.Apply(...)`,
  puis log du **nombre** de remplacements (jamais le texte, §10.3).
- Partagé par la **dictée manuelle** (App → `TryStart`) **et** les **sessions MCP**
  (DictationBroker → `TryStart`). `TryStart` porte déjà des paramètres optionnels du
  lot 14 (`initialSilenceTimeoutMs`, `forceAutoStop`) — même patron pour le `mode`.
- **Verdict : je remplace ce bloc par un appel `TranscriptPostProcessor.Process`,
  mode Prompt par défaut → sortie identique quand aucune nouvelle couche n'agit.**

### `Models/Settings.cs`
- `TranscriptionSettings` : `PartialIntervalMs`, `FinalThreads`, `ShowPartialText`,
  `LowMemoryMode`, `AutoStopEnabled`, `AutoStopSilenceMs`. → j'y ajoute `DefaultMode`
  et `RemoveHesitations`.
- `VocabularySettings { List<VocabularyRule> Rules }`. → j'y ajoute
  `List<string> TechnicalTerms`.
- `Settings.CreateDefault()` existe (borne `FinalThreads`). → le **seed** des termes
  techniques y sera injecté (donc **uniquement pour les nouvelles installations** ;
  un `settings.json` existant garde sa liste vide → **non-régression**).

### `UI/SettingsWindow.xaml.cs` — patron à réutiliser (§9.6)
- `RefreshVocabularyList()` : vide `VocabList`, ré-ajoute un `ListBoxItem` par règle.
- `OnVocabAddClick` : trim, dédup par `From` (OrdinalIgnoreCase), `Add`, `Save`,
  refresh, focus.
- `OnVocabRemoveClick` : retire l'item sélectionné, `Save`, refresh.
- Tous les réglages : `_initializing` garde-fou + `_settings.Save()` immédiat.
- **Verdict : je clone ce trio pour `TechnicalTerms`, plus un `ComboBox` mode + une
  case « retirer les hésitations ».**

### `Core/AudioCapture.cs` — cible de la Phase 0 (voir ci-dessous)
- AGC par bloc : enveloppe de crête (`_agcEnvelope = max(peak, env*0.98)`), gain visé
  `clamp(AgcTargetPeak / env, 1, AgcMaxGain)`, montée douce (×0,25/bloc), descente
  rapide (×0,5/bloc), **gain gelé sous `AgcNoiseFloor`**. Constantes :
  `AgcTargetPeak=0.40`, `AgcMaxGain=15`, `AgcNoiseFloor=0.006`. `CurrentAgcGain` exposé.
- Anti-écrêtage : `Math.Clamp(buffer[i]*gain, -1, 1)`.
- Seuil VAD : `SileroVad.Threshold = 0.4f` ([Core/SpeechEngine.cs:236](../Core/SpeechEngine.cs#L236)),
  déjà abaissé de 0,5 pour le micro faible.

**Autres faits utiles :** pas de `.sln`, pas de `Directory.Build.props`. `build.ps1` et
l'installeur ne touchent **que** `VoxLocal.csproj` (racine) ; `dotnet publish`/`restore`
sont lancés depuis la racine sans argument projet → ils ne voient qu'un seul `.csproj`.
Un projet de tests dans un sous-dossier `Tests/` est donc **naturellement exclu** du
build de prod et de l'installeur (qui ne package que `VoxLocal.exe`).

---

## Phase 0 — Audit micro (AGC / VAD)

**Contrainte honnête d'emblée :** la mesure décisive (dicter, lire le `RMS max` du
journal) exige un micro humain. **Je ne peux pas la faire ni la simuler.** Ci-dessous :
(1) l'audit du code, (2) le verdict, (3) **la recette de mesure à dérouler toi-même**.
Conformément au brief, **je ne change aucun défaut micro dans cette session** — tout
correctif d'AGC/gain par défaut relève de ta décision (décision n° 1).

### Audit du code AGC ([Core/AudioCapture.cs:157-178](../Core/AudioCapture.cs#L157))

Le design est **plus soigné que « une AGC naïve »** :

| Risque théorique évoqué au plan | Ce que fait réellement le code | Verdict |
|---|---|---|
| « pompe le bruit de fond entre les mots » | **Gain gelé** sous `AgcNoiseFloor=0.006` (silence brut) → il ne monte pas dans les blancs | **Mitigé** — sauf si le bruit ambiant dépasse 0,006 (pièce bruyante / souffle élevé du micro AMD) |
| « écrase les attaques » | L'enveloppe saute à la crête **immédiatement** (`Math.Max(peak, …)`), la cible baisse, le gain **descend vite** (×0,5) ; `Clamp(±1)` empêche l'écrêtage | **Non observé dans le code** — les attaques ne sont ni saturées ni comprimées |
| « gain max insuffisant » | `AgcMaxGain=15` : un micro à 2 % de crête (0,02) → 0,30, proche de la cible 0,40 | **Correct** pour un micro à 1-3 % ; **insuffisant** en-dessous de ~1 % |

**Point d'attention réel #1 — le plancher de bruit `0.006`.** Sur le micro AMD faible
(cf. mémoire projet), si la parole utile sort à ~1 % (crête 0,01), elle n'est que
**légèrement au-dessus** du plancher. Une attaque de mot qui démarre doucement peut
commencer *sous* 0,006 : le gain reste gelé (à sa dernière valeur) le temps que
l'énergie repasse au-dessus. Conséquence possible : **premiers phonèmes sous-amplifiés**.
C'est cohérent avec le symptôme « le modèle hallucine en anglais » quand l'entrée est trop
faible. Mais **c'est une hypothèse** : seule la mesure du `RMS max` tranchera.

**Point d'attention réel #2 — le gain démarre à 3 et persiste dans la session.** `_agcGain`
initial = 3, il ne se réinitialise pas entre deux dictées (champ d'instance du singleton
`AudioCapture`). Après une phrase forte, il redescend ; au début de la dictée suivante il
peut être trop bas ~0,4 s. Effet de bord mineur (le premier segment est rembourré 250 ms).

### Audit du seuil VAD (`Threshold = 0.4f`)

Déjà abaissé de 0,5 → 0,4 **spécifiquement** pour ce micro faible (commentaire en place).
Le **baisser encore** (0,3) attraperait plus de débuts de mots **mais** augmenterait les
faux positifs (souffle/bruit détecté comme parole → segments parasites, hallucinations sur
du bruit). `MinSpeechDuration = 0.25 s` filtre déjà les micro-déclenchements.
**Verdict : ne pas toucher 0,4 sans mesure.** Le rembourrage amont de 250 ms
([TranscriptionSession](../Core/TranscriptionSession.cs#L348)) récupère déjà l'attaque
rognée par le VAD — c'est le bon levier, et il est déjà là.

### Verdict Phase 0

**« Le front-end micro est sainement conçu ; il n'y a pas de bug à corriger à l'aveugle. »**
L'AGC a un gate anti-bruit, un anti-écrêtage, une descente rapide ; le VAD est déjà
tuné et compensé par le rembourrage. Le **seul gain potentiel** est de relever le plancher
d'un micro qui sortirait franchement trop faible (< 1 %) — et **ça se décide sur mesure**,
pas sur intuition. Je **ne modifie donc aucun défaut** et je te livre :

- la **recette de mesure** ci-dessous (déjà instrumentée : le `RMS max` + `gain AGC`
  sont journalisés en fin de chaque session, aucune build nouvelle requise) ;
- le **correctif réversible que je recommande *si et seulement si* la mesure montre un
  micro trop faible** (décision n° 1, à ton accord) — spécifié ci-dessous mais **non
  implémenté**.

### 📋 Recette de mesure Phase 0 (à faire avec ton micro)

1. Lance VoxLocal, dicte **3 phrases françaises normales** à volume de parole habituel.
2. Ouvre le journal du jour :
   ```powershell
   Get-Content "$env:LOCALAPPDATA\VoxLocal\logs\voxlocal-$(Get-Date -Format 'yyyy-MM-dd').log"
   ```
3. Repère les lignes `RMS max de la session : X (gain auto ×G) …`.
4. **Lis `X` (RMS max) :**
   - `X ≥ 0,05` → micro **correct**, l'AGC fait son travail. **Rien à gagner ici.** Passe à la Phase A.
   - `0,02 ≤ X < 0,05` → **acceptable**, marge basse. La Phase A (fuzzy) apporte plus.
   - `X < 0,02` → micro **trop faible**. Regarde `G` :
     - `G` proche de 15 (plafond) → l'AGC est **saturée** et n'arrive pas à la cible → un
       **casque micro à ~20 €** est le meilleur « quick win » de tout le lot (cf. encadré du plan).
     - `G` bas malgré `X` faible → le plancher `0.006` gèle le gain → le **correctif réversible**
       ci-dessous peut aider.

### 🔧 Correctif réversible recommandé (spec, NON implémenté — décision n° 1)

Si (et seulement si) la mesure donne `X < 0,02`, j'implémenterais un réglage micro
**réversible, défaut = comportement actuel** :

- `AudioSettings.AgcMode` (`Auto` par défaut = code actuel ; `Fixed` = gain manuel).
- `AudioSettings.FixedGain` (défaut `null`). En mode `Fixed`, applique un gain constant
  choisi (ex. ×8-12) sans gate ni enveloppe → utile pour un micro à niveau stable très bas.
- Alternative plus fine : abaisser `AgcNoiseFloor` à `0.003` **en option** (rattrape les
  attaques faibles) — mais risque d'amplifier le souffle ; à valider au casque.

**Défaut inchangé** dans tous les cas : `AgcMode=Auto`, comportement identique à aujourd'hui.
Je ne l'active pas sans ton accord et sans la mesure. Le construire à l'aveugle
contredirait « dans le doute, ne corrige pas » et alourdirait le chemin audio critique
pour un gain non prouvé.
