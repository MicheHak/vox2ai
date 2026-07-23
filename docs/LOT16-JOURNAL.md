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

### ✅ Résultat MESURÉ (23/07, journal réel — mesure faite par l'utilisateur)

Analyse du journal du jour sur ~40 sessions de dictée réelles :

- **RMS max quand parole détectée : 0,12 à 0,28** (typiquement 0,18–0,26) → **sain**
  (plage parole normale 0,02–0,3).
- **Gain AGC : le plus souvent ×15** (plafond), parfois ×7–11 sur les passages plus forts.

**Verdict Phase 0 confirmé par les données : rien à corriger.** Le micro AMD est bien
faible (l'AGC pousse au plafond ×15), **mais l'AGC compense correctement** et atteint un
niveau sain à chaque session. Le correctif « gain fixe / AgcMode » spécifié ci-dessus est
donc **inutile** en l'état ; il ne le deviendrait que si un jour le gain plafonnait à ×15
**sans** atteindre ~0,1 de RMS. Le casque micro n'est pas urgent. **Aucune action.**

---

## Phase A — Ce qui est livré

**Statut : A1 → A5 livrés, verts (build + 44 tests). A6 reporté (voir plus bas).**

### Fichiers touchés

| Fichier | Action |
|---|---|
| `Core/TranscriptPostProcessor.cs` | **créé** — wrapper des couches (exact / fuzzy / hésitations) |
| `Services/FuzzyVocabularyService.cs` | **créé** — matching fuzzy normalisé + Levenshtein borné |
| `Core/HesitationFilter.cs` | **créé** — retrait « euh / heu / hum » isolés |
| `Models/Settings.cs` | +`enum TranscriptionMode`, +`DefaultMode`, +`RemoveHesitations`, +`TechnicalTerms` + seed |
| `Core/TranscriptionSession.cs` | bloc §9.6 remplacé par l'appel wrapper ; +param `mode` sur `TryStart` |
| `Core/DictationBroker.cs` | les sessions MCP passent `mode: Prompt` |
| `Services/SettingsService.cs` | `Sanitize` nettoie/déduplique `TechnicalTerms` |
| `UI/SettingsWindow.xaml(.cs)` | mode + hésitations + termes techniques (onglet Vocabulaire) |
| `VoxLocal.csproj` | `<Compile Remove="Tests\**">` (le projet racine globalise `**/*.cs`) |
| `Tests/` | **créé** — xUnit isolé, exclu du build de prod et de l'installeur |
| `Services/VocabularyService.cs` | **inchangé** (réutilisé tel quel) |

### Le pipeline (cible du plan, réalisée)

```
redécodage intégral → texte
  └─ TranscriptPostProcessor.Process(text, mode, settings, out report)
       ├─ exact (VocabularyService.Apply)   — TOUS les modes
       ├─ fuzzy technique                    — mode Prompt, si TechnicalTerms non vide
       └─ retrait hésitations                — mode Prompt, si RemoveHesitations = true
            └─ _history.Add → injection
```

### Comment activer / tester (sans micro)

```powershell
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue
& $dotnet build VoxLocal.csproj -c Release --no-restore     # doit être vert
& $dotnet test Tests/VoxLocal.Tests.csproj -c Release       # 44 tests verts
```

Réglages (onglet **Vocabulaire**) : mode par défaut, case « Retirer les hésitations »,
liste des termes techniques. Tout est persisté dans `settings.json` à chaque changement.

---

## Décisions autonomes + justifications (à relire — certaines touchent le comportement)

> Ces choix relèvent des « détails techniques » que tu m'as délégués, **mais** deux
> d'entre eux effleurent tes décisions n° 1/n° 2 : je les ai tranchés dans le sens
> **« préserve le comportement d'aujourd'hui »** (ta règle) et je te les signale pour
> veto éventuel.

1. **Retrait des hésitations : défaut OFF.** Le plan le voit actif en mode Prompt, mais
   l'activer par défaut *altère la sortie actuelle* (les « euh » disparaîtraient) → c'est
   ta **décision n° 2**, et ta règle « tout nouveau réglage défaut = préserve le
   comportement d'aujourd'hui » impose OFF. J'ai donc livré le mécanisme + le réglage,
   **défaut OFF**. Le garde-fou de non-régression (« Prompt sans nouveau terme = sortie
   identique ») ne tient que si ce retrait est OFF — le test le prouve. **Si tu veux le
   défaut ON, dis-le : c'est un one-liner (`RemoveHesitations = true`) + ajuster le test.**

2. **Seed des termes techniques : fortement trié pour la sécurité.** Le seed suggéré au
   plan (`git rebase`, `async await`, `Claude Code`, `pull request`, `MCP`, `npm`…)
   contient des termes **dangereux en fuzzy** : leur voisin français est à distance 1-2.
   J'ai exclu du seed par défaut :

   | Terme écarté | Voisin français | Distance | Conséquence si gardé |
   |---|---|---|---|
   | `await` | **avait** | 1 | « il avait » → « il await » |
   | `code` | **coder** | 1 | « il faut coder » → « il faut code » |
   | `Claude` | **chaude** | 1 | « eau chaude » → « eau Claude » |
   | `commit` | **commet** | 1 | « il commet » → « il commit » |
   | `merge` | **marge** | 1 | (déjà une règle exacte de l'user) |
   | `Linux` | **lieux** | 1 | « les lieux » → « les Linux » |
   | `request` | **requête** | 2 | « une requête » → « une request » |
   | `base` (via rebase, protégé) | **base** | 2 | protégé par le seuil ≤1 |

   Seed livré (long, distinctif, **aucun voisin français proche**) :
   `TypeScript, JavaScript, Parakeet, VoxLocal, useState, Kubernetes, rebase`.
   Le seed n'est injecté **que pour une nouvelle installation** (`CreateDefault`) : un
   `settings.json` existant garde sa liste vide → **aucune régression pour toi**.
   L'UI prévient l'utilisateur d'éviter les termes proches du français.

3. **Fuzzy : seuils conservateurs (≤ 1 pour 4-6 car., ≤ 2 pour ≥ 7).** Volontairement.
   Les tests montrent qu'ils protègent « base », « comité », « commet », « lieux ». Ils
   ont un **coût assumé** : le cas emblématique du plan **« ribeïse » → « rebase » (distance
   d'édition = 3) n'est PAS corrigé**. Le rendre corrigeable exigerait un seuil qui
   accepterait aussi des collisions françaises à distance 2-3 (« base » → « rebase »,
   « requête » → « request »). Conformément au garde-fou « abîmer du texte correct est
   PIRE », j'ai **choisi la sûreté**. Pour un mot systématiquement mal transcrit comme
   « ribeïse », **l'outil juste est une règle EXACTE** (`ribeïse → rebase`), déjà
   disponible. Documenté par un test explicite.

4. **Répétitions immédiates de mots : NON retirées** (le plan les listait). En français
   elles abîment du texte correct : réfléchis (« nous nous préparons »), emphases (« très
   très bien »), noms propres, nombres. Même derrière le réglage opt-in, le risque
   « abîmer » est réel. **Reporté** (design allowlist noté ci-dessous). Seul le retrait
   des « euh » isolés — sûr grâce aux limites de mot — est livré.

5. **`TranscriptionMode.Prompt = 0`** (première valeur de l'enum) : défense en profondeur
   — un `settings.json` où le champ manque retombe sur Prompt (= comportement historique),
   même si la désérialisation ignorait l'initialiseur.

6. **Fuzzy = mots simples uniquement.** Les termes multi-mots (`git rebase`) et l'exact
   restent du ressort des **règles** de `VocabularyService` (qui gèrent déjà le multi-mot).
   Un terme multi-mots saisi dans « Termes techniques » est ignoré par le fuzzy (testé).

7. **Journalisation §10.3 respectée.** Le wrapper ne logge que des **comptes**
   (`exacts=…, fuzzy=…, hésitations=…`), jamais le texte transcrit.

---

## 📋 Recette manuelle (à dérouler avec ton micro, §9 du plan)

- [ ] **Non-régression.** Dicte une phrase FR normale en mode Prompt (défaut) →
      **identique à avant**. (Le retrait des hésitations est OFF, aucun terme perso.)
- [ ] **Fuzzy positif.** Ajoute/garde `rebase` ; dicte « fais un rebaze de la branche » →
      « rebase ». Dicte « du typescrit » → « TypeScript ».
- [ ] **Anti-régression FR.** Dicte « le comité se réunit » et « range ça dans la marge »
      → **ni « commit » ni « merge »** (mots français intacts).
- [ ] **`commit` correct.** Dicte « puis un commit » → « commit » **inchangé** (le modèle
      le transcrit bien ; on ne le touche pas).
- [ ] **Mode Littéral.** Bascule en Littéral, dicte du code (`useState`, `git`) →
      **aucune correction fuzzy**, aucun mot mangé. (Les règles exactes, elles, s'appliquent.)
- [ ] **Hésitations (opt-in).** Coche « Retirer les hésitations », dicte « euh je pense euh
      que oui » → « je pense que oui ». Dicte « euhorie » → **intact**.
- [ ] **Persistance.** Ajoute un terme technique, ferme/rouvre les réglages → **présent**.
      Change le mode par défaut → **conservé**.
- [ ] **Phase 0 (rappel).** Déroule la *recette de mesure RMS* plus haut avant de conclure
      quoi que ce soit sur le micro.

---

## Risques / points en suspens

1. **Défaut du retrait d'hésitations (décision n° 2)** — livré OFF pour la non-régression ;
   à toi de dire si tu le veux ON par défaut.
2. **Seed par défaut actif sur les nouvelles installs** — fuzzy déclenché d'emblée pour un
   nouvel utilisateur. Seed trié pour être sûr, mais **je n'ai pas pu le valider au micro**.
   Si tu préfères un seed **vide** par défaut (opt-in total), c'est une ligne à retirer.
3. **« ribeïse » non corrigé** — choix de sûreté assumé ; règle exacte comme échappatoire.
4. **Micro (Phase 0)** — verdict « rien à corriger à l'aveugle » **conditionné à ta mesure
   RMS**. Le vrai levier reste peut-être un casque micro.
5. **UI non exécutée** — le XAML **compile** ; le rendu visuel et la persistance sont dans
   la recette manuelle (je ne peux pas piloter la fenêtre ici).
6. **Fuzzy mono-mot** — « use state » (deux mots) ne devient pas « useState ». Contournement :
   règle exacte. Le contexte auto (A6) adresserait mieux ce genre de cas.

---

## A6 — Contexte auto : REPORTÉ au lot 17 (design)

Non livré ce soir : le maillon dur n'est pas le fuzzy (déjà là) mais **détecter le repo de
l'application cible** depuis une fenêtre au premier plan quelconque (VS Code, terminal…),
ce qui demande du Win32/WMI fragile (process de la fenêtre → répertoire de travail), plus
risqué que rentable dans une nuit courte. Injecter des noms de fichiers en termes fuzzy
éphémères **peut abîmer du texte** s'ils sont courts ou proches du français → à border
soigneusement. Design retenu pour le lot 17 :

- Résoudre le dossier de travail de la fenêtre cible (titre de fenêtre → chemin, ou
  process → `GetCurrentDirectory` via WMI), avec repli silencieux si indéterminé.
- En dériver des **cibles fuzzy éphémères** (jamais persistées, mode Prompt) : **branche
  git**, **noms de fichiers ≥ 5 car. et sans voisin français**, quelques **symboles**
  fréquents. Réutiliser `FuzzyVocabularyService.Apply` en lui passant `TechnicalTerms ∪
  contexte` — l'algorithme est déjà prêt, il ne manque que la source des termes.
- Garde-fou identique : seuils stricts, ≥ 4 car., tout journalisé en compte.
