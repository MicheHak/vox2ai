# Décisions d'architecture prises pendant la campagne

> Une entrée par décision non triviale : le choix, l'alternative écartée, la
> raison. Les décisions déjà arbitrées par l'audit (§6) n'ont pas à être
> re-consignées ici — seulement celles prises en route.

## T2 (A2) — Simuler « mouvement réduit » dans un test sans nouvelle API produit

`GlassEnvironment.AllowMotion` n'a pas de setter accessible (get interne, set
privé) et son état est statique/partagé. Pour prouver P2 il faut pourtant forcer
`AllowMotion = false`.

- **Choix** : réflexion sur le setter privé (`GetSetMethod(nonPublic:true)`),
  encadrée par sauvegarde/restauration en `finally`, et test placé dans la
  collection `[Collection("WPF")]` (sérialisée) pour qu'aucune autre classe ne
  lise l'état muté en parallèle. Observation de l'horloge par une sonde interne
  `GlassSurface.IsPulseRunning` (modèle d'`AuraLayer.IsPulsing`, déjà en place).
- **Alternative écartée** : ajouter un setter de test à `GlassEnvironment`.
  Refusé : c'est de l'API produit créée pour les tests, sur un état global
  sensible qui a déjà `SetMode/SetAura/SetTheme` publics — un quatrième mutateur
  brouillerait la frontière. La réflexion reste confinée au projet de tests.
- **À réutiliser** au lot A3 (mêmes fichiers, mêmes horloges à observer).

## T3 (A3) — Un point de décision UNIQUE du repos plutôt qu'un branchement sur `SetLiving`

L'audit (§6, lot A, étape 3) prescrit littéralement d'armer/relâcher la
suspension « sur `SetLiving(false)` / `SetLiving(true)` / survol / retouche ».

- **Choix** : une seule fonction `UpdateRestMotion(energy)` appelée en tête des
  DEUX surcharges de `SetAura` (la simple `AuraNote` et celle à palette). Elle
  arme le gel si `!IsNewest && energy < 0,30`, le relâche sinon. Comme *toute*
  pose d'aura passe par une `SetAura`, tous les chemins visés par l'audit
  (`SetLiving`, `OnSurfaceEnter/Leave`, retouche/action) sont couverts sans
  disperser des appels d'arm/wake. La garde « jamais la plus récente » vit alors
  en un seul endroit. `OnDragCompleted` ré-arme explicitement (ce chemin ne
  repose pas d'aura — `DragLift.Release()` relâche la suspension pour tout le
  monde, §7.10.13-3).
- **Alternative écartée** : brancher arm/wake directement dans `SetLiving`,
  `OnSurfaceEnter`, `OnSurfaceLeave` et chaque flux IA. Refusé : quatre points de
  décision à garder synchrones, et le prochain état d'aura ajouté oublierait le
  sien — exactement le défaut que `RefreshActions`/`SetStatus` évitent déjà par
  un point unique dans ce fichier.
- **Le seuil 0,30** sépare le seul repos figé (0,16) des états vivants (0,44 de
  la plus récente, 0,78 du survol, 0,85+ des actions) ; il ne tombe jamais entre
  deux repos.
- **Piège rencontré** : le tour coupé avait branché l'appel sur la surcharge
  palette seulement et laissé la surcharge simple en commentaire
  (`// DISCRIMINATION TEMPORAIRE`). Or `SetLiving` et le survol empruntent la
  surcharge simple : le gel n'était jamais armé. La soudure manquante était
  cette seconde ligne.

## T31 (J3) — `SettingsBounds` : constantes ET helpers ; périmètre O3 strict ; miroir annoté, pas retiré

L'audit décrit `SettingsBounds.cs` comme « constantes nommées », mais deux des
quatre doublons O3 sont un *mapping* (libellé badge → taille) et une *formule*
(`Min(5000, silence+600)`) — pas une valeur unique.

- **Choix** : constantes nommées pour les bornes/défauts (`BubbleMaxVisibleMin/Max`,
  `AutoStopMaxMs/MarginMs`, `BadgeFontSmall/Medium/Large`, `DefaultModel`,
  `DefaultAutoCorrectModel`) **plus** trois helpers purs `ClampMaxVisible`,
  `AutoStopFloor`, `BadgeFontSize` : le doublon O3 vise la *logique* recopiée (le
  `switch`, le `Math.Min`), pas seulement le nombre — un helper fusionne les deux
  copies, un jeu de constantes en laisserait la logique dupliquée. Les helpers sont
  en prime testables directement (discrimination = mutation d'une constante).
- **Périmètre O3 strict** : les défauts de modèles sont fusionnés aux **quatre sites
  listés** par le §2-O3 (`Settings.cs` ×2 initialiseurs, `SettingsService.cs` ×2
  replis). Les `const` privées de `AiPower` (`ModelHaiku`/`ModelSonnet`, échelle de
  puissance §7.16) — mêmes chaînes — sont **laissées intactes** : hors de la liste
  O3, les toucher serait du refactor opportuniste (règle 4).
- **Divergences voulues NON fusionnées** (moitié de la décision O3) : opacité badge
  0,40/0,60, `MaxCharacters` 200/5 000, `MaxEntries` 1..10 000 / 25..1 000 restent
  locales — documentées dans le doc-comment de `SettingsBounds`.
- **H2 `StartWithWindows` : annoté « miroir », pas retiré.** Le champ est *écrit*
  (`SettingsWindow:1152`) mais jamais relu. Le supprimer imposerait de retirer aussi
  son écriture → changement de comportement, or le lot J est « aucun changement de
  comportement ». Choix : commentaire l'annonçant comme miroir non-autoritaire (la
  vérité est la clé de registre Run). L'audit laissait les deux options
  (« supprimer OU commenter »).
- **3ᵉ « 1.2.0 » (`vpk`, build-velopack.ps1) reporté** en `BUGS.md` : `*.ps1`
  interdits à la campagne (BOM). Les deux autres homonymes commentés (csproj).

## T32 (K1) — Split `partial` par `sed` byte-exact, usings entiers, garde = smoke test

Le lot K impose un « déplacement pur, jamais de réécriture » des régions `// ───` de
`SettingsWindow.xaml.cs` vers deux `partial class`.

- **Choix d'exécution : `sed -n` byte-exact plutôt qu'une réécriture par Edit.** Les
  régions (445 + 389 lignes) sont extraites telles quelles (`sed` préserve CRLF et
  l'absence de BOM de l'original), le scaffold posé par `printf '%s\r\n'`, et le bloc
  retiré du principal par `head -n 257`+`tail -n +1094`. Aucune ligne n'est retapée à la
  main → zéro risque de dérive d'un caractère dans 836 lignes, et les commentaires Annexe D
  embarqués voyagent mécaniquement. Alternative écartée : un `Edit` avec un `old_string` de
  836 lignes — la moindre différence d'espace insécable ou de `─` ferait échouer le match,
  et une reconstruction à la main corromprait silencieusement le code.
- **Usings recopiés à l'identique dans les deux partials, pas triés.** « Déplacement
  pur » = copie fidèle ; un tri des `using` inutilisés (`System.IO`, `NAudio.CoreAudioApi`…)
  serait un refactor opportuniste (règle 4). Sûr côté build : un `using` inutile est
  CS8019, **muet** tant que `EnforceCodeStyleInBuild` n'est pas posé (lot L) — 0 avertissement
  préservé. Le tri des usings, s'il est voulu, appartient au lot L.
- **Tour SANS-TEST, garde discriminant = `SettingsWindowSmokeTests`.** Un déplacement
  structurel n'ouvre aucune couture unitaire neuve (précédents B4/D3/G4). Le test existant
  qui construit `SettingsWindow` en positionnel (`SettingsWindowSmokeTests:100`) EST la
  discrimination : une `partial` mal fermée, un `InitializeComponent` déwiré ou un handler
  XAML devenu introuvable ferait échouer build + smoke. Ajouter un test « le fichier compile »
  serait redondant avec la suite entière.
- **Spec différée à K3.** L'audit range la note §4.1 + Annexe D dans une tâche K3 distincte
  (le lot K couvre aussi K2/NoteBubbleWindow) : K1 est donc code seul, aucune amende spec,
  aucun numéro d'Annexe D consommé.

## T35 (L1) — Infra d'hygiène : `sln` généré, props communes minimales, analyseurs actifs dès L1

Le lot L crée l'échafaudage (`.sln`/`global.json`/`Directory.Build.props`/`.editorconfig`)
qui rend opposable une discipline déjà tenue à la main. Cinq choix « lecture la plus
simple », notés pour L2/L3 :

- **`.sln` généré par `dotnet new sln`+`sln add`, pas tapé.** Un `.sln` à la main exige des
  GUID de projet inventés ; l'outil les produit valides et écrit la table
  `ProjectConfigurationPlatforms` (Any CPU→x64) correcte du premier coup. Vérifié : build
  Release de la sln = 0 erreur, les DEUX projets compilés.
- **Seules 3 props remontées** dans `Directory.Build.props` (`Nullable`, `ImplicitUsings`,
  `LangVersion`) — exactement celles que le §6 lot L nomme « retirées des deux csproj » et
  qui y étaient *identiques*. `TargetFramework`/`UseWPF`/`Platforms`/`RuntimeIdentifier` sont
  laissés dans chaque csproj : communs en valeur mais le reste des deux `PropertyGroup`
  diverge (OutputType, SelfContained, PublishSingleFile…), les remonter serait du refactor
  hors périmètre (règle 4).
- **Analyseurs (`AnalysisLevel`+`EnforceCodeStyleInBuild`) activés DÈS L1**, donc la vague
  des 54 sites remonte en avertissements immédiatement. C'est la tâche telle qu'écrite (L1
  liste ces deux props ; L2 traite les sites ; L3 pose `TreatWarningsAsErrors`). La discipline
  « 0 avertissement » du dépôt est donc temporairement rompue *par construction* du lot —
  vérifié sans danger : le moteur du harness joue `dotnet test` (vert malgré les warnings) et
  n'a aucune garde d'avertissement ; aucune revendication `COMPLETE` n'est faite ici.
  Alternative écartée : différer les deux props à L2 — ce serait ne pas faire L1.
- **`.editorconfig` volontairement inerte côté diagnostics.** Charset/indent seulement, aucun
  `dotnet_diagnostic.*` ni `end_of_line`. Motif : (1) fixer une sévérité fausserait le
  décompte des 54 sites que L2 doit traiter ; (2) le dépôt mêle LF (fichiers avec BOM) et
  CRLF (sans BOM), imposer une fin de ligne réécrirait des fichiers hors tâche (et les
  `*.ps1`/`*.iss` exigent leur BOM+CRLF). Confirmé : les 54 sites mesurés sont tous des CA
  (aucun IDExxxx), donc les IDE-analyzers restent à leur défaut silencieux — l'`.editorconfig`
  minimal n'ajoute aucun avertissement.
- **`global.json` : `rollForward=latestFeature`.** Épingle `8.0.423` (installé) tout en
  tolérant une mise à jour du SDK dans la ligne .NET 8 (sinon un `dotnet` légèrement plus
  récent refuserait de construire). Alternative écartée : pin strict sans rollForward —
  fragile au premier `dotnet` mis à jour, pour un gain nul (le but est d'épingler la *ligne*
  SDK, pas d'interdire les correctifs).

## T9 (B6) — Prouver C5 sans lancer de processus externe

Le cœur de C5 (`RunProcessAsync` tue l'arbre sur annulation, jamais sur le chemin
nominal) vit dans une méthode `async private` qui LANCE `cmd.exe → node → CLI` — la
campagne interdit d'atteindre un processus externe depuis les tests, et l'`App` qui
appelle `TeardownOnce` n'est pas instanciable (cf. B4).

- **Choix** : extraire les deux aides que le démontage utilise — `TryKillTree(Process)`
  (garde `HasExited`/catch) et `KillLiveProcesses()` (vide le registre) — en `internal
  static`, et les tester sur un `new Process()` **jamais démarré**. `HasExited` y lève
  `InvalidOperationException` : c'est exactement l'état d'un cadavre au moment où
  `TeardownOnce` balaie le registre. Le test discrimine donc la seule chose testable
  sans processus réel — que le démontage ne meurt pas sur un processus déjà éteint — et
  le registre `internal` permet d'y injecter une entrée factice (clé `-1`, jamais un PID).
- **Alternative écartée** : lancer un vrai processus bénin (`cmd /c exit`) pour observer
  le kill de bout en bout. Refusé : viole la règle « la suite n'atteint jamais un
  processus externe » et rend le test dépendant de l'ordonnancement de l'OS.
- **Non couvert par un test unitaire, donc laissé à la vérif manuelle du §6** : que
  l'annulation pendant `WriteAsync`/`ReadToEnd` tue bien l'arbre (fermer la bulle juste
  après « Exécuter », 30 itérations, zéro `claude.cmd` survivant).

## T34 (K3) — Documenter la découpe O4 : arborescence §4.1 + encadré + era v1.8

Étape spec qui clôt le lot K (K1/K2 = code). Trois choix de rédaction, tous « lecture
la plus simple », notés pour le prochain relecteur :

- **Era de l'encadré = v1.8 (version du document), pas une era de section.** Les lots F/G
  ont daté leur encadré de l'era de la section amendée (F → « v1.7 » car §7.13.4 est v1.7 ;
  G → « v1.2 » car §5.5.1/§7.8 sont v1.2). §4.1 (arborescence) est **transverse** — il n'a
  pas d'era propre, il décrit tout le projet — donc l'encadré porte la version courante du
  document (`v1.8`, ligne 1 de la spec). Titre : « Correction v1.8 (audit du 29/07/2026, O4) ».
- **Les cinq fichiers `partial` sont listés dans l'arbre, PAS le `.xaml.cs` principal.**
  L'arborescence §4.1 n'a jamais listé les code-behind `.xaml.cs` (seuls les `.xaml` et les
  `.cs` autonomes comme `NoteBubbleManager.cs` y figurent) ; ajouter le `.xaml.cs` principal
  pour « équilibrer » aurait introduit dans l'arbre un fichier que la convention en tient
  hors. Les cinq nouveaux frères sont des `.cs` autonomes (mêmes que `NoteBubbleManager.cs`),
  donc ils y entrent — chacun préfixé « partial : » pour signaler qu'ils complètent une
  classe déclarée ailleurs, sans avoir à matérialiser le code-behind implicite.
- **Annexe D 151.** Dernier numéro réellement pris = **150** (J3, vérifié dans la table :
  141 A1 → 150 J3, sans trou). Le « 143 » annoncé par la boucle en fin de consigne est
  CADUC (il datait du lot A) — le prompt prévient que ces numéros « se sont déjà révélés
  faux, vérifie dans l'Annexe D ». Numéro pris : 151.

## T36 (L2a) — CA1001 : `[SuppressMessage]` justifié, PAS `IDisposable` (cascade + faux positifs de cycle de vie)

L'audit (§2-H1) présente les 5 CA1001 comme « types à champ disposable **non disposés** …
recoupe l'axe 3 (lot B) » — laissant entendre que le fix est « implémenter `IDisposable` et
disposer les champs », et que le lot B en aurait fait tomber plusieurs. Les deux prémisses
sont fausses sur pièces, ce qui commande le traitement retenu.

- **CA1001 vérifie l'implémentation d'`IDisposable`, pas le fait de disposer.** Les cinq
  types disposent déjà leurs champs au bon point de cycle de vie (App → `TeardownOnce`,
  lot B ; les deux fenêtres → fin de flux de téléchargement) ; CA1001 tire quand même parce
  que le TYPE n'est pas `IDisposable`. Le lot B ne pouvait donc rien y faire tomber.
- **`IDisposable` sur les deux services CASCADERAIT.** `DictationBroker` et
  `AiRewriteService` sont des **singletons partagés** : le broker est référencé par
  `McpPipeServer`, `NoteBubbleManager`, `NoteBubbleWindow` ; le service par six types. Les
  rendre `IDisposable` ferait tirer CA1001 sur chacun de ces porteurs (l'analyseur ne
  distingue pas possession et partage) — on **ajouterait** des sites au lieu d'en retirer.
  `_gate`/`_client` vivent le temps du processus ; les disposer n'apporte rien.
- **Disposer les CTS des fenêtres dans `OnClosed` serait un `ObjectDisposedException` en
  puissance.** `_downloadCts`/`_cts` sont disposés en fin de flux LINÉAIRE (pas dans un
  `finally`) — l.895 / l.99 ; un `Dispose()` dans `OnClosed` frapperait un token encore
  capturé par le téléchargement en vol. Les fenêtres sont à vie courte (dialogues).
- **App est un `Application`** : son cycle de vie est `OnExit`, pas `Dispose`. Un
  `IDisposable` ajouterait un `Dispose()` que le framework n'appelle jamais.

**Décision.** Traitement uniforme : un `[SuppressMessage("Design", "CA1001…")]` **par type**,
qualifié en dur (`System.Diagnostics.CodeAnalysis.…`, aucun `using` ajouté — précédent D2/G3),
avec une `Justification` PRÉCISE par type (cascade / cycle de vie / hazard). Alternative
écartée : `.editorconfig` global `CA1001 = none` — il éteindrait AUSSI les futurs CA1001
légitimes ; l'attribut par membre reste opposable et survit à `TreatWarningsAsErrors` (L3).
Une suppression justifiée EST un traitement standard d'un faux positif structurel — ce n'est
pas neutraliser un test. Catégorie « Design » vérifiée par la recompilation (54→49, CA1001=0,
aucun avertissement neuf). Tour SANS-TEST assumé : un attribut n'a aucun comportement
d'exécution ; la garde discriminante est le décompte d'avertissements + la suite verte (353).

## T37 (L2b) — CA1305/CA1304 : culture choisie par DESTINATION du texte, pas mécaniquement

Le TODO/§6 lot L exige de « vérifier chaque site » et prévient que « certaines interpolations
ne portent aucune valeur culture-sensible ». Plutôt que coller `InvariantCulture` partout, on
classe les 24 sites par ce que DEVIENT le texte :

- **Sortie machine / stable → `InvariantCulture`.** Le nom du fichier journal (`Logger`,
  `yyyy-MM-dd`) : sous un calendrier non grégorien (th-TH → bouddhiste) l'année dériverait et
  la rotation `voxlocal-*.log` verrait un autre fichier — c'est un correctif RÉEL, pas
  cosmétique. Les rapports `--selftest-*` (`AppendLine`, ratios) et la clé de cache
  `ConicWheel.Get` (`Color.ToString`) suivent : un rapport ou une clé se veut reproductible.
- **Affichage à l'utilisateur → `CurrentCulture`.** Les 6 sites de `SettingsWindow`
  (compteurs `int.ToString()`, sélecteur `ToString("N0")`) montrent des nombres à l'écran. La
  conversion implicite utilisait DÉJÀ la culture courante ; on la rend explicite (ce que CA1305
  réclame) **sans rien changer d'observable** — un utilisateur français doit continuer à lire
  « 5 000 » (espace insécable), pas « 5,000 ». Mettre `InvariantCulture` ici serait une
  régression d'UX déguisée en hygiène. Aucun round-trip à protéger : ces champs sont en
  lecture seule (pas-à-pas §9.7), jamais reparsés depuis le TextBox.
- **Traitement de texte déterministe → `ToUpperInvariant`.** Le CA1304 unique
  (`VocabularyService.Apply`, majuscule initiale) : §9.6 dit « remplacements déterministes »,
  donc surtout pas la casse de la locale machine (le « i » turc donnerait « İ »).
  `ToUpperInvariant` satisfait CA1304 et énonce l'intention.

**Déviation `using` assumée.** Les précédents D2/G3/L2a qualifiaient en dur pour ajouter UNE
référence sans polluer les `using`. Ici plusieurs sites par fichier (jusqu'à 8 dans
`CorrectionSelfTest`) : un `using System.Globalization;` par fichier est la lecture la plus
simple, et il existe un précédent produit (`FuzzyVocabularyService` l'importe). `char.ToUpperInvariant`
n'a besoin d'aucun import.

**Tour AVEC test** (≠ L2a). Ces fixes changent le comportement sous une locale non latine :
2 tests purs sur les deux fonctions déjà éprouvées (`Logger.CandidatePaths`,
`VocabularyService.Apply`), culture forcée en `try/finally` (per-thread → sûr même en
parallèle xUnit). Discrimination prouvée par revert (2569 bouddhiste ; « İ » pointé), 355/355.

## T38 (L2c) — Fixer vs supprimer par catégorie ; deux cascades que l'audit ne comptait pas

L'audit range les 25 sites restants sous « fixer, OU supprimer avec justification ». Choix
site par site, guidé par : le fix est-il behavior-preserving ET sans ripple ?

- **Fixés (23)** parce que le correctif est propre et local : **CA1859** (narrower le type de
  retour d'un helper privé qui ne renvoie déjà que ce type — les appelants upcastent), **CA1806**
  (`_ =` : le discard EST la façon idiomatique de déclarer « résultat ignoré exprès »),
  **CA1725** (renommer le paramètre pour matcher la base), **CA1838** (`StringBuilder`→`[Out]
  char[]` — c'est le fix RECOMMANDÉ par la règle, pas un contournement ; `GetKeyNameText`/
  `GetClassName` renvoient la longueur écrite, `new string(buf,0,len)` reproduit `sb.ToString()`,
  et les appelants gardaient déjà la garde `>0`/`==0`), **CA1826** (indexeur sur un
  `IReadOnlyList`), **CA1822 `McpPipeServer`** (privée, appel interne non qualifié → `static`
  sans ripple).
- **Supprimé avec justification (1) : `TextInjector.CopyToClipboard` (CA1822).** C'est le seul
  cas où « fixer » aurait un COÛT sans gain : la méthode est **publique**, appelée sur `_injector`
  en quatre sites (App, TranscriptionSession, NoteBubbleWindow ×2) ; la passer `static`
  obligerait à requalifier ces 4 appels (`TextInjector.CopyToClipboard`) et retirerait une
  méthode de la surface d'INSTANCE cohérente de l'injecteur (sœur d'`Inject`), pour un gain nul
  — elle démarre un thread STA, la micro-optimisation « static » y est invisible. Attribut
  `[SuppressMessage]` qualifié en dur (aucun `using`, précédent D2/G3/L2a), `Justification`
  précise. Une suppression justifiée d'un CA1822 sur une surface publique volontaire est un
  traitement standard, pas une neutralisation de test (précédent L2a).
- **CA1838 : fix plutôt que suppression** (à la différence du CA1822) car ici le correctif ne
  casse aucune API — les deux P/Invoke sont `internal` à `Win32`, seuls 3 appelants internes
  changent, et le résultat string est byte-identique. Le seul « risque » (marshalling) est
  couvert par le fait que le pattern `[Out] char[]` + longueur retournée est le pattern
  documenté et que la suite reste verte.

**Deux cascades non prévues par le décompte de l'audit, corrigées dans le même tour** (elles
appartiennent au même travail « ramener ces rules à 0 ») :

1. **CA1725 se propage par héritage.** Renommer `SquircleBorder.OnRender(dc→drawingContext)`
   fait TIRER CA1725 sur `GlassSurface.OnRender(dc)` : un override doit matcher le nom de
   paramètre de SA base immédiate, or sa base venait de changer. `GlassSurface` est le seul
   dérivé de `SquircleBorder` (vérifié) → un seul override à suivre, 5 usages de `dc` renommés
   (helpers privés `Stroke`/`DrawLight` du même fichier, eux, gardent leur `dc` — non-overrides,
   non flaggés). Leçon pour L3 : un renommage CA1725 sur une classe de base n'est jamais isolé.
2. **Le décompte d'appelants de l'audit était partiel.** CA1838 « ×2 » comptait les deux
   *signatures* P/Invoke ; mais `GetClassName` a **3** appelants (`IsShellWindow`,
   `IsConsoleWindow`, + la déclaration). Changer la signature force les 3 → le 3ᵉ
   (`IsConsoleWindow`, non listé) a suivi le même fix char[]. Aucun site laissé au `StringBuilder`.

## T39 (L3) — `TreatWarningsAsErrors` scopé à la PRODUCTION, le projet de tests s'en désolidarise

L'audit (§6 lot L, étape 3) prescrit « Enfin `TreatWarningsAsErrors=true` », sans
qualifier son périmètre, dans le contexte de `Directory.Build.props` (importé par
les DEUX projets). Le heads-up L1 (BUGS) ne prévoyait qu'un obstacle côté tests :
CA1707 (noms à underscores). La compilation réelle sous TWAE en a révélé **22 de
plus** — CA1861 ×12, CA1310 ×4, CA1816 ×4, CA1305 ×2 — tous des idiomes xUnit/style
du projet de tests, hors des 54 sites de PRODUCTION que l'audit a mesurés et que L2
a nettoyés.

- **Choix** : TWAE=true dans `Directory.Build.props` (donc actif pour le produit
  livré), et `Tests/VoxLocal.Tests.csproj` le DÉSACTIVE localement
  (`<TreatWarningsAsErrors>false</TreatWarningsAsErrors>` — la prop du csproj écrase
  celle de `Directory.Build.props`, importé avant). Le seul CA1707 y est en prime
  neutralisé par `NoWarn` (convention de nommage PERMANENTE, jamais « à corriger »),
  pour garder la sortie de `dotnet test` lisible ; CA1861/1310/1816/1305 restent
  VISIBLES en avertissements (dette réelle mais non bloquante) et sont signalés dans
  BUGS pour une passe humaine.
- **Justification** : la raison d'être de TWAE au §2-H1 (« un `!` de champ en trop
  est un `NullReferenceException` sans avertissement ») ne concerne que le code
  LIVRÉ. Le projet de tests n'expédie rien ; forcer ses idiomes (tableaux
  `[InlineData]` constants, `Dispose` de fixture, noms français) à l'erreur taxerait
  chaque futur test sans bénéfice produit.
- **Alternatives écartées** : (a) **tout fixer** (réécrire les 22+ sites côté tests)
  — hors périmètre L3 (règle 4 : pas de refactor que la tâche n'exige pas), touche
  6+ fichiers de test, et un fix CA1305/CA1310 mal posé pourrait changer une
  assertion sensible à la culture ; (b) **NoWarn des 5 règles** côté tests en gardant
  TWAE actif — fragile (une 6ᵉ règle future casserait le build sans raison produit)
  et masque la dette derrière une liste de suppressions. L'opt-out est
  behavior-preserving (aucune ligne de code de test touchée), minimal et robuste.
- **Correction du modèle mental de l'audit** (comme L2a a réfuté « CA1001 recoupe
  le lot B ») : le heads-up « avant L3, neutraliser CA1707 » était partiel — le
  projet de tests portait 5 familles de règles, pas une. Notée pour la relecture.

## T40 (M1) — Règle 6 complétée EN PLACE + encadré ; era v1.7 (section), pas v1.8 (document)

Le §6 lot M dit « §7.14.4 (règle 6 **complétée**) », pas « nouvelle règle ». Deux
choix d'écriture non triviaux.

- **Complétion en place vs nouvelle règle** : la substance normative (message
  honnête + résidu de découverte) est ajoutée DANS le texte de la règle 6
  existante, doublée d'un encadré « Correction v1.7 (audit du 29/07/2026, S5) » qui
  porte le « pourquoi » (le défaut : message trompeur + trou non documenté) et le
  renvoi à l'Annexe D — c'est le patron du dépôt (l'encadré 27/07 avait de même
  introduit les règles 2 bis et 6, la liste des règles portant le « quoi »).
  Alternative écartée : une « règle 8 » — la garde d'invocation EST la règle 6, en
  faire une 8ᵉ dupliquerait et fragmenterait la barrière.
- **Version de l'encadré = era de la SECTION (v1.7), pas du document (v1.8)** :
  toutes les corrections de §7.14 sont « v1.7 » (précédent B1/C5). Même règle que
  G1 (v1.2 pour §5.5.1/§7.8) et à l'inverse K3 (v1.8 pour §4.1, transverse) : on
  s'aligne sur l'era de la section amendée, jamais sur la version courante du
  document. Noté pour éviter qu'une relecture croie à une incohérence.
- **Une seule entrée d'Annexe D pour tout le lot M** (153), posée par M1 ; M2
  (code) n'en consommera pas (précédent B1/D1/E1/F1/G1 : la spec porte le numéro,
  le code s'y adosse). Numéro **153** et non 152 : le §6 lot M l'annonçait à 152,
  déjà pris par L3 — le prochain libre vérifié dans la table est 153.

## T41 (M2) — Refermer le trou de découverte SANS rouvrir la panne D93 : réinjecter les écritures masquées

Le §6 lot M point 3 demande de refuser nommément les écritures déjà connues de la
cible « même pendant la découverte ». Implémenté tel quel, ce refus a une
conséquence que l'audit ne mentionne pas et qui, seule, aurait été une régression.

- **La chaîne à laquelle personne ne pense.** Le refus nominal fait DISPARAÎTRE
  l'outil de `ToolSearch` (Annexe D 95, mesuré). Or l'appelant de la découverte
  (`SettingsWindow.Actions.cs:378`) REMPLACE le cache du serveur par ce que la
  découverte rend, puis élague `KnownTools`/`ReadTools`/`WriteTools` sur les seuls
  noms rendus. Donc : refuser l'écriture pendant la découverte ⇒ elle n'est plus
  rendue ⇒ elle est retirée du cache ET du droit d'écriture. À chaque redécouverte,
  l'utilisateur PERDRAIT le droit qu'il a accordé — c'est-à-dire exactement la
  panne totale d'Annexe D 93 (« la découverte casse la fonctionnalité »), rouverte
  par l'autre bout. Le lot M referme un trou de sécurité ; il ne doit pas rouvrir
  celui-là.
- **Décision** : la fonction pure `CachedWriteTools(servers, server)` est LE point
  de vérité (les écritures connues de la cible), utilisée pour DEUX choses — (1) le
  refus nominal (`KnownMcpTools` de l'appel de découverte), (2) la réinjection de
  ces mêmes écritures dans le résultat rendu, via la 2ᵉ fonction pure
  `PreserveKnownWrites(discovered, cachedWrites)` (additive, dédupliquée par nom).
  Les deux vivent dans `DiscoverToolsAsync` ; l'appelant n'est PAS touché.
- **Pourquoi c'est licite, pas du hors-périmètre** : la réinjection est ORTHOGONALE
  à la sécurité. Le refus nominal a déjà empêché l'EXÉCUTION (un `permissions.allow`
  ne peut plus lancer l'écriture) ; `PreserveKnownWrites` ne touche que la
  MÉTADONNÉE rendue (le nom + la description), jamais un droit d'exécution. On
  ferme le trou sans rien rouvrir.
- **`BuildInvocation` NON touché.** Le durcissement se fait entièrement côté
  appelant (la découverte passe désormais des `KnownMcpTools`) ; la logique de refus
  par nom de `BuildInvocation` (règle 2 bis) la traitait déjà correctement, cible
  exemptée du refus par serveur comprise. Conséquence voulue : les 22
  `ActionsBarrierTests` restent verts sans modification.
- **Message post-mortem** : `BlockOrigin` discrimine reçu (règle 5, préventif,
  « annulée ») et garde d'invocation (règle 6, *a posteriori*, « a pu avoir lieu »)
  dans `StreamResult` ; le libellé rendu passe par la fonction pure `BlockedMessage`.
  Alternative écartée : deviner l'origine en analysant la chaîne `Blocked` — fragile
  (couplage au texte). Un discriminant explicite est testable directement.
