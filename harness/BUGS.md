# Défauts hors tâche et reste-à-faire HUMAIN

> L'agent y note ce qu'il découvre sans le corriger (hors périmètre de sa
> tâche). Les entrées « humain » ci-dessous sont posées d'avance : la boucle ne
> doit PAS les traiter.

## Reste-à-faire humain (posé au lancement de la campagne — ne pas traiter)

- [ ] **Lot H — la veille** (C4) : ✅ **CODE LIVRÉ le 30/07/2026** (§5.1.8 v1.3,
      Annexe D 154 ; `PBT_APMSUSPEND` → `SystemSuspending` → `Cancel()`, plus le
      `try/catch` manquant sur le handler de reprise `async void`). Reste la
      **recette au micro**, qui exige un humain : dicter quelques mots, mettre en
      veille SANS arrêter la dictée, reprendre. Attendu — **aucun texte injecté
      nulle part**, badge revenu au repos, et dans le journal du jour la ligne
      « Suspension du système — dictée en cours ANNULÉE ». Si la ligne manque,
      c'est que `PBT_APMSUSPEND` n'a pas été livré sur cette machine (veille
      hybride) : le filet de reprise annule alors quand même, chercher « une
      dictée était encore active ».
- [ ] **Lot I — presse-papiers Windows** (S6) : ✅ **CODE LIVRÉ le 30/07/2026**
      (§8.4 + §1.1 v1.3, Annexe D 155 ; `Core/ClipboardPrivacy.cs`, les trois
      formats d'exclusion sur toute écriture de texte issu de VoxLocal).
      **Décision produit prise : exclusion INCONDITIONNELLE, sans réglage** — à
      contre-pied de la recommandation de l'audit (§6 lot I proposait
      `behavior.excludeFromClipboardHistory`, défaut vrai) ; motif dans
      l'Annexe D 155. Reste la **recette à la main** : activer l'historique
      (Win+V), dicter, ouvrir Win+V → le texte ne doit PAS y figurer, alors
      qu'un Ctrl+C ordinaire dans le Bloc-notes, lui, doit toujours s'y voir.
      Vérifier aussi le **piège du lot 18** : la retouche de sélection
      (Ctrl+Alt+², §7.13.3) doit continuer à dire « aucun texte sélectionné »
      quand rien n'est sélectionné — c'est la sentinelle
      `GetClipboardSequenceNumber`, dont dépend tout ce chemin.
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

> ✅ **TOUS TRAITÉS le 30/07/2026** (commit « passe d'hygiène », spec §2.3/§9.6/§10.3/§13,
> Annexe D 156). Les huit entrées ci-dessous sont conservées comme journal : six étaient
> des correctifs réels, deux n'appelaient aucune action (le heads-up CA1707, réglé par L3
> lui-même ; et la prémisse CA1001 de l'audit, réfutée — une correction du raisonnement,
> pas du code). Deux surprises à l'instruction : le CTS de `ModelDownloadWindow` fuyait à
> CHAQUE téléchargement réussi (le `return` du succès sautait la libération), et non
> seulement « si le dispatcher meurt » ; et la dette de style des tests comptait 11 sites
> réels, pas 22 — le décompte de L3 doublait par la passe WPF. Aucune action humaine
> restante sur cette section.

- **`VocabularyService` : appariement de casse dépendant de la locale** (découvert
  en L2b, NON flaggé par les analyseurs) : `Regex.Replace(text, @"\b…\b", …,
  RegexOptions.IgnoreCase)` sans `RegexOptions.CultureInvariant` utilise la casse
  de la culture COURANTE. Sous une locale turque (tr-TR/az), « I » et « i » ne
  s'apparient pas (le turc a « ı » sans point et « İ » pointé) → une règle de
  vocabulaire « ix→… » ne matcherait PAS « Ix ». C'est le même écueil que le
  CA1304 corrigé ce tour, côté MATCHING plutôt que côté casse de sortie, mais
  aucun analyseur ne le signale (pas de règle CA sur `Regex.IgnoreCase`). Le
  test L2b a dû choisir un mot source sans « i »/« I » pour le contourner. Enjeu
  RÉEL mais faible sur cette machine (locale française) ; correctif propre =
  ajouter `RegexOptions.CultureInvariant` (le vocabulaire est déterministe,
  §9.6, exactement l'argument du CA1304). Laissé hors périmètre L2b (traite les
  avertissements listés, pas les défauts culture non flaggés — règle 4). Un
  humain tranchera ; à évaluer avec L3 ou un futur lot texte.

- **7ᵉ surface écran d'`ex.Message` non listée par S3** (découvert en D3) :
  `SpeechEngine.cs:241` construit `LoadFailureMessage = $"Échec du chargement du
  modèle : {ex.Message}"`, affiché à l'écran via `TryStart` (`error =
  _engine.LoadFailureMessage`, `App.xaml.cs:198`) puis `ShowTrayNotification`
  (`App.xaml.cs:625` et `:367`). L'audit §2-S3 n'énumère que 6 surfaces et
  l'omet ; D3 s'en tient donc à sa liste. Défaut cosmétique (message
  chargement modèle : chemin/format, pas de donnée personnelle). Un humain
  décidera de l'aligner sur le libellé fixe des 6 autres.
- **3ᵉ « 1.2.0 » non-produit dans `scripts/build-velopack.ps1` — non commenté (H2, J3)** :
  H2 demande de désamorcer les trois « 1.2.0 » homonymes (produit, paquet NuGet
  Velopack, outil `vpk`). J3 a commenté les deux atteignables — le paquet Velopack
  dans `VoxLocal.csproj:41` — et laissé le troisième, la version de l'outil `vpk`
  dans `scripts/build-velopack.ps1:41`, **intact** : la campagne interdit de toucher
  aux `*.ps1` (leur BOM UTF-8 vital que l'outillage d'édition retire). Un humain
  ajoutera le commentaire à la main (éditeur préservant le BOM). Le commentaire
  csproj de J3 pointe déjà cet item.
- **Heads-up L3 : le projet de TESTS émet des CA1707 hors des 54 sites (L1)** :
  une fois les analyseurs activés (L1), `dotnet test` remonte des `CA1707`
  (« supprimez les traits de soulignement du nom de membre ») sur les noms de
  test français à underscores (`Un_outil_jamais_appele_rend_ToolFailed`…) — la
  convention de nommage voulue du dépôt. Ces avertissements sont dans
  `Tests/VoxLocal.Tests.csproj`, PAS dans les 54 sites de production que L2
  traite ; ils sont inoffensifs tant que `TreatWarningsAsErrors` n'est pas posé.
  **Avant L3**, il faudra les neutraliser côté projet de tests (p. ex.
  `<NoWarn>CA1707</NoWarn>` ou `dotnet_diagnostic.CA1707.severity = none` sous
  un bloc `[**/Tests/**.cs]` de l'`.editorconfig`) — sans quoi
  `TreatWarningsAsErrors=true` casserait la compilation des tests. Noté ici, non
  traité (hors périmètre L1/L2).
- **Prémisse « CA1001 recoupe le lot B » de l'audit RÉFUTÉE (L2a)** : le §2-H1
  décrit les 5 CA1001 comme « champs non disposés … recoupe l'axe 3 » et le §6
  lot L attend que « si B est passé, plusieurs tombent d'eux-mêmes ». Faux sur
  pièces : CA1001 tire sur l'ABSENCE d'`IDisposable` sur le TYPE, pas sur le fait
  de disposer les champs — or App (`TeardownOnce`, lot B) et les deux fenêtres
  (fin de flux de téléchargement) disposent DÉJÀ leurs champs. Le lot B ne
  pouvait donc rien y faire tomber ; les 5 étaient toujours là au L2a. Traités
  par suppression justifiée (DECISIONS T36). Aucune action humaine requise —
  simple correction du modèle mental de l'audit, notée pour la relecture.
- **Petites fuites réelles laissées hors périmètre L2a (règle 4)** : deux fuites
  mineures, distinctes de CA1001, non corrigées ce tour (L2a ne traite que
  l'avertissement) : (a) `AiRewriteService.GetClient` (`:278-308`) remplace
  `_client` sans disposer l'ancien quand la clé change (`InvalidateClient` pose
  aussi `_client = null` sans `Dispose`) — fuite d'un `AnthropicClient`/pool HTTP
  à chaque changement de clé (rare) ; (b) fenêtres fermées PENDANT un
  téléchargement : si le dispatcher meurt avant la ligne de `Dispose()` linéaire
  (l.895 / l.99), le CTS n'est pas disposé (cas étroit). Disposer dans `OnClosed`
  frapperait un token en vol → écarté. Un humain décidera si ça vaut un correctif
  (p. ex. `try/finally` autour du flux de téléchargement pour (b), dispose de
  l'ancien client pour (a)). Faible enjeu (durée de vie processus, cas rares).
- **Journaux pré-formatés avec `ex.Message`, hors filtre S2** (constaté en D3,
  non flaggé par l'audit) : ~7 appels `_log.Warn($"…{ex.Message}")` / `LogErr(…
  + ex.Message)` (App.xaml.cs:959/988/1000, SpeechEngine.cs:94,
  McpStdioBridge.cs:62/81/312) baignent le message dans la chaîne AVANT le
  logger, donc le filtre S2 de `Logger.Error` (D2) ne peut pas s'appliquer. S2
  ne visait que `Logger.Error` et le « grep final » du §6 lot D n'est donc pas
  littéralement propre. Exceptions IO/COM/système à ces sites (peu de risque de
  texte), mais un `Logger.Warn(msg, ex)` filtré fermerait la porte pour de bon.

- **Dette de style du projet de tests, révélée par TWAE (L3) — laissée VISIBLE
  hors périmètre** : le heads-up L1 ne prévoyait que CA1707 (noms de tests à
  underscores) comme obstacle à `TreatWarningsAsErrors`. En réalité, une fois TWAE
  actif, `Tests/VoxLocal.Tests.csproj` déclenche **22 sites de plus**, hors des 54
  sites de PRODUCTION du §2-H1 : **CA1861 ×12** (arguments de tableau constant dans
  les `[InlineData]`/`[MemberData]` → préférer un `static readonly`), **CA1310 ×4**
  (`string.StartsWith(string)` sans `StringComparison` — ActionsBarrierTests:38,
  AutoCorrectTests:224…), **CA1816 ×4** (`Dispose()` de fixture sans
  `GC.SuppressFinalize` — CredentialStoreTests:22/155…), **CA1305 ×2**
  (`int.ToString(format)` sans `IFormatProvider` — SettingsWindowSmokeTests:136…).
  L3 a SCOPÉ TWAE à la production (le projet de tests pose `TreatWarningsAsErrors=false`
  + `NoWarn CA1707`), donc ces avertissements restent VISIBLES et non bloquants dans
  la sortie de `dotnet test`. C'est de la vraie dette de style (contrairement à
  CA1707 qui est la convention de nommage voulue), mais côté code NON livré : la
  corriger est un choix humain, pas un correctif de sécurité. Un humain pourra, s'il
  le souhaite, faire une passe « hygiène des tests » (les fixes sont mécaniques et
  behavior-preserving pour CA1861/CA1816 ; CA1305/CA1310 demandent de choisir une
  culture/comparaison — `Ordinal` et `InvariantCulture` conviennent partout ici) puis
  réactiver TWAE sur le projet de tests. Non traité en L3 (règle 4 : hors périmètre
  de la tâche « TreatWarningsAsErrors + spec + Annexe D »).

- [ ] **Relire le commit de sauvetage `f642caa`** (tour 2) : commité par la
      boucle, tests verts mais tâche non relue — vérifier que la case cochée
      correspond à un travail réellement fini.
      (Le sha inscrit à l'origine, `0a35324`, était celui d'AVANT l'`--amend`
      de la boucle : orphelin, absent de `git log`. Défaut corrigé dans
      `loop.sh` — la dette est désormais un second commit, pas un amend.
      Contenu réel de `f642caa` : `harness/BUGS.md` + `harness-monitor.html`,
      aucun code produit ni test — M2 restait donc entièrement à faire, ce que
      le tour suivant a confirmé.)
