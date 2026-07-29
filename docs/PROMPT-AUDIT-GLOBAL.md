# Prompt d'audit global — performance, organisation, dette (29/07/2026)

> À coller tel quel dans une **conversation neuve** de Claude Code, à la racine du dépôt.
> Écrit pour être lu **sans aucun contexte** des conversations qui ont produit ce code.

---

Tu audites une application qui **fonctionne** et que je veux garder saine avant qu'elle
grossisse davantage. Ce n'est pas une chasse au bug : c'est un état des lieux de la
**performance**, de l'**organisation du code** et de la **dette accumulée**, dont je veux
ressortir avec un **plan d'action priorisé et chiffré**.

Tu ne modifies **aucun fichier source**. Ton unique livrable est un rapport (§ « Format de
sortie »). Tu as le droit de conclure que telle partie doit être réécrite ; tu as aussi le
droit de conclure qu'une partie qui a l'air moche doit rester exactement comme elle est.

## Le projet en trois paragraphes

**VoxLocal** est une application Windows (C# 12 / .NET 8 / WPF, x64, self-contained,
single-file) de dictée vocale dont la **transcription est 100 % hors ligne** — Parakeet TDT
0.6B v3 int8 via sherpa-onnx, VAD Silero. Un raccourci global démarre la dictée ; le texte
est injecté dans l'application au premier plan, ou affiché dans une bulle flottante s'il n'y
a pas de champ de saisie.

Quatre fonctionnalités **optionnelles** font du réseau, et elles seules : vérification des
mises à jour (Velopack), retouche IA d'une bulle, retouche IA de la sélection au raccourci,
correction IA automatique des dictées (API Claude). Une cinquième délègue des « actions
dictées » au **CLI Claude Code** en headless. L'audio, lui, ne quitte jamais la machine et
n'est jamais écrit sur disque.

Il n'y a **ni conteneur DI, ni MVVM, ni solution `.sln`, ni `.editorconfig`, ni
`Directory.Build.props`, ni analyseur configuré**. `App.xaml.cs` est la racine de
composition : il instancie tout et câble les événements à la main. `Nullable` est activé,
les avertissements ne sont pas des erreurs.

## Lecture obligatoire avant de juger quoi que ce soit

| Document | Ce qu'il t'apporte |
|---|---|
| `CLAUDE.md` | Vue d'ensemble + **la liste des pièges vécus**. Lis-le en entier, c'est court. |
| `docs/SPEC.md` (~380 Ko, **normatif**) | La conception. Au minimum : §2.5, §4.1, §4.3, §5, §7.5, §7.9 à §7.16, §9.6-§9.9, §10.3, §13. |
| `docs/SPEC.md` **Annexe D** | Le journal des corrections issues des tests terrain (≈ 140 entrées). **C'est le document le plus important de cet audit** — voir la règle ci-dessous. |
| `docs/PROMPT.md` | Pièges historiques, format court. |

Tout est en **français** : commentaires, journaux, interface, messages de commit. Les
commentaires citent la section de spec (`§7.11.4`) plutôt que de paraphraser. Ton rapport
suit la même convention.

## La règle qui décide de la valeur de cet audit

**Dans ce dépôt, ce qui ressemble à de la sur-ingénierie est presque toujours une correction
issue d'un test terrain, et la retirer réintroduit un défaut réel.** Exemples authentiques :
un AGC logiciel qui a l'air arbitraire (le micro de la machine sort 1-3 % d'amplitude, sans
lui le modèle hallucine en anglais) ; un redécodage intégral en fin de session qui a l'air
redondant (sans lui, ponctuation hachée et mots courts perdus aux frontières) ; deux
silences distincts qui ont l'air d'un doublon (400 ms clôt un segment, 2 s termine la
dictée — les fusionner coupe la dictée à chaque respiration).

Donc, **avant toute proposition de suppression, de fusion ou de « simplification »** :

1. Cherche le symbole, le fichier et le concept dans `docs/SPEC.md` (Annexe D comprise) et
   dans `CLAUDE.md`.
2. Si tu trouves une justification terrain, **cite-la** dans ton constat et dis pourquoi
   elle ne s'applique plus — ou renonce.
3. Si tu ne trouves rien, dis explicitement « aucune justification trouvée dans la spec ».

Un rapport qui propose de simplifier trois mécanismes documentés est pire qu'un rapport
vide : il me coûte une journée à réfuter. Je préfère dix constats vérifiés à cinquante
plausibles.

## Chiffres de départ (mesurés le 29/07/2026, à revérifier)

86 fichiers `.cs`/`.xaml`, **18 940 lignes de production** + 3 138 de tests (269 tests xUnit,
verts). Les plus gros fichiers :

| Lignes | Fichier |
|---|---|
| 1540 | `UI/SettingsWindow.xaml.cs` |
| 1322 | `UI/NoteBubbleWindow.xaml.cs` |
| 1122 | `UI/Glass/Theme.xaml` |
| 960 | `App.xaml.cs` (racine de composition) |
| 933 | `Services/AiRewriteService.cs` |
| 914 | `UI/SettingsWindow.xaml` |
| 813 | `UI/Glass/GlassSurface.cs` |
| 802 | `UI/BadgeWindow.xaml.cs` |
| 716 | `Core/TranscriptionSession.cs` (orchestrateur central) |
| 648 | `Services/ClaudeCodeAgent.cs` |
| 539 | `Services/ActionService.cs` |
| 532 | `UI/Glass/AuraLayer.cs` |

Sept dépendances NuGet, versions épinglées (`sherpa-onnx` ≥ 1.13.4 est **impératif** :
en deçà, bug de décodage TDT qui avale des mots).

## Les six axes, avec les questions que je me pose vraiment

### 1. Performance à l'exécution

- **Au repos.** L'application vit dans la zone de notification des heures durant. Que
  tourne-t-il quand personne ne dicte ? Combien d'horloges (`DispatcherTimer`, `Storyboard`,
  boucles) sont vivantes, et lesquelles pourraient dormir ? *Piste connue, non corrigée :
  SPEC §7.11.3 / Annexe D 116 — sous une bulle au repos, l'horloge du verre (24 Hz) et celle
  de l'aura (20 Hz) ne s'arrêtent jamais ; cinq bulles ouvertes = dix horloges. La primitive
  du correctif existe (`SetMotionSuspended`), elle n'est pas branchée.*
- **Pendant la dictée.** Le chemin chaud est : capture WASAPI → rééchantillonnage → VAD par
  blocs de 512 → décodages partiels et finaux. Y a-t-il des allocations par bloc audio, des
  copies évitables, du LINQ dans une boucle à 16 kHz ?
- **Rendu WPF.** Le §7.5 désigne le **redimensionnement du badge** (`SizeToContent`) comme
  poste de coût nº 1. Deux `BlurEffect` tournent sur l'aura. Combien coûtent réellement le
  verre et le halo, et où ?
- **Mémoire.** Deux instances `OfflineRecognizer` résidentes (~1,3 Go). `LowMemoryMode`
  supprime la partielle. Le compromis tient-il ? Y a-t-il des fuites (délégués de hook,
  abonnements `StateChanged` jamais détachés, fenêtres non libérées) ?
- **Démarrage.** Combien de temps entre le lancement et « prêt à dicter » ?

### 2. Organisation et couplage

- `App.xaml.cs` (960 lignes) crée tout et câble tout. Où passe la limite entre « racine de
  composition assumée, sans DI, ce qui est légitime pour une app de cette taille » et « fourre-tout » ?
- `UI/SettingsWindow.xaml.cs` (1540) et `UI/NoteBubbleWindow.xaml.cs` (1322) : quelle est la
  bonne unité de découpe ? Attention : la bulle porte `WS_EX_NOACTIVATE` et
  `Focusable="False"` (§7.9.3), ce qui **interdit** certaines refactorisations évidentes.
- Duplication réelle entre `BadgeWindow` et `NoteBubbleWindow` (échantillonnage de fond,
  prise en main, activité) : `DragLift` en a factorisé une partie. Que reste-t-il, et
  qu'est-ce qui mérite une classe de base ou un comportement attaché ?
- `Models/Settings.cs` + `Services/SettingsService.Sanitize` : le schéma grossit à chaque
  lot. Y a-t-il des sources de vérité en double ? *(Contre-exemple à connaître : le « cran
  de puissance » du §7.16 est délibérément **déduit** de la paire `(model, effort)` et jamais
  persisté — Annexe D 122.)*
- Les trois prompts système d'`AiRewriteService` (retouche / correction / question) sont
  volontairement distincts et **opposés** (Annexe D 108, 130). Ne propose pas de les fusionner
  sans avoir lu ces entrées.

### 3. Concurrence, cycle de vie, robustesse

- Threads audio, COM, de travail, plus le fil UI. Tout abonné UI doit marshaler via
  `Dispatcher.BeginInvoke`. Trouve les endroits où ce n'est pas fait.
- `async void`, `Task` non attendues, exceptions avalées, `CancellationToken` absents ou non
  propagés (*le lot 20 a déjà découvert une session sans jeton d'annulation — Annexe D 104*).
- `IDisposable` : hooks bas niveau, `NamedPipe`, processus enfants, `HttpClient`/SDK
  partagés, `Bitmap` GDI de l'échantillonneur de fond. Que se passe-t-il exactement à la
  fermeture, et à la mise en veille/reprise ?
- Verrous : `_vadGate`, verrou de `StateMachine`, chaînage de tâches de décodage. Un
  interblocage est-il atteignable ? *(Un est déjà connu et évité par construction :
  `mcp__voxlocal__ask_user` n'est jamais autorisé aux actions.)*

### 4. Testabilité

La suite n'atteint **jamais** le réseau, le micro, ni un processus externe — c'est un choix.
La parade retenue est d'extraire des **fonctions pures** décisives et de les épingler :
`ClaudeCodeAgent.BuildInvocation`, `AiRewriteService.ShouldAutoCorrect`,
`Logger.CandidatePaths`, `DragLift.OriginFor`, `WheelNotch`, `AiPower.LevelOf/Rung`,
`AiRewriteService.TryReadOutput`. Deux fois, un défaut a mis un lot entier à terre
précisément parce que la décision vivait au milieu d'un lancement de processus.

Question : **quelles décisions critiques restent enfouies** dans une méthode qui fait du
réseau, du processus ou de l'UI, et devraient devenir pures ? Classe-les par « ce que ça
coûterait si c'était faux ».

### 5. Confidentialité et sécurité (§13 — non négociable)

- Le journal ne doit **jamais** contenir de texte transcrit, de prompt, de résultat ou
  d'argument d'outil, d'URL de serveur, ni de clé — seulement longueurs, durées, comptages.
  Vérifie chaque site d'appel, y compris les chemins d'erreur et les `ToString()`
  d'exception.
- `settings.json` est en clair et on demande parfois à l'utilisateur de l'envoyer pour
  diagnostic : **aucun secret** n'y entre. La clé API vit chiffrée DPAPI dans
  `credentials.dat`.
- Le texte qui vient du micro ou d'une sélection tierce est une **donnée**, jamais une
  consigne. Vérifie que la frontière tient dans les prompts et dans l'analyse des réponses.
- La barrière des actions (§7.14) : `--disallowedTools` nominal + garde d'invocation. Cherche
  un chemin qui la contourne.

### 6. Chaîne de construction et hygiène

- Absence de `.editorconfig`, d'analyseurs (`TreatWarningsAsErrors`, règles CA/IDE), de
  `Directory.Build.props`. Qu'est-ce qui vaut le coup d'être ajouté **maintenant**, sachant
  que ça produira une vague d'avertissements à traiter ? Chiffre la vague avant de proposer.
- Deux chaînes de build distinctes et volontairement non mélangées : Inno (single-file) et
  Velopack (en dossier, pour les deltas). Les scripts `.ps1` et `.iss` exigent le **BOM
  UTF-8**.
- Code mort, `TODO`, chemins jamais exécutés, réglages exposés mais sans effet.

## Méthode exigée

1. **Mesure avant d'affirmer.** Une affirmation de performance sans chiffre est une opinion,
   et je la traiterai comme telle. **Tu es autorisé à lancer l'application** et à
   l'instrumenter — protocole détaillé à la section suivante. Si tu ne peux pas mesurer,
   écris « non mesuré » et dis quelle mesure trancherait.
2. **Pour le coût d'un effet visuel, procède par A/B sur le réglage** qui l'active, jamais
   par comparaison repos ↔ activité : le décodage domine et noie tout le reste. C'est
   l'erreur qui a été commise sur l'aura avant d'être corrigée.
3. **Falsifiabilité.** Chaque constat porte « ce qui le réfuterait ». Un constat qu'aucune
   observation ne pourrait contredire n'entre pas dans le rapport.
4. **Sépare gravité et confiance.** Un soupçon grave et un fait mineur ne se rangent pas au
   même endroit.
5. Tu peux paralléliser l'exploration comme tu veux, mais **toute affirmation chiffrée doit
   être vérifiée par toi-même** avant d'entrer dans le rapport : ne recopie pas la conclusion
   d'un explorateur sans l'avoir contrôlée.
6. Ne me demande rien avant d'avoir lu `CLAUDE.md` et les sections de spec listées : les
   trois quarts des questions qui viennent à l'esprit y ont déjà une réponse arrêtée.

## Autorisation : lance l'application, et instrumente-la

C'est accordé explicitement — un audit de performance qui se contente de lire du code ne vaut
pas grand-chose ici. Ce qui suit est le protocole ; les seules choses qui restent derrière une
demande sont listées à la fin.

**Le binaire.** `bin\Release\net8.0-windows\win-x64\VoxLocal.exe` après
`& $dotnet build VoxLocal.csproj -c Release --no-restore`. Un build de dev est sans danger
pour l'installation existante : la garde `IsInstalled` d'`UpdateService` en fait un **no-op**
hors installation Velopack, donc rien ne se met à jour tout seul pendant que tu mesures.
**Arrête l'app avant chaque compilation** (instance unique + verrou de fichiers).

**Le journal est ton premier instrument** — et il a un piège que tu dois connaître avant de
conclure « le harnais n'a rien écrit » : le fichier du jour est ouvert **sans partage
d'écriture**, donc quand l'application principale tourne, les modes qui contournent le mutex
(`--transcribe`, `--selftest-*`) se replient sur `voxlocal-{date}-pid{n}.log` dans le même
dossier (§10.3, Annexe D 135). Regarde les deux.

**Mesurer le repos honnêtement.** La question « que coûte l'application quand personne ne
dicte » se tranche par le **delta de temps processeur sur une fenêtre fixe**, pas par un
coup d'œil au gestionnaire des tâches :

```powershell
$p = Get-Process VoxLocal; $a = $p.TotalProcessorTime; $w = $p.WorkingSet64
Start-Sleep -Seconds 30
$p.Refresh(); "CPU: $((($p.TotalProcessorTime - $a).TotalMilliseconds)) ms / 30 s"
"WorkingSet: $([math]::Round($p.WorkingSet64/1MB)) Mo (delta $([math]::Round(($p.WorkingSet64-$w)/1MB)) Mo)"
```

Répète la fenêtre dans plusieurs états — badge caché, badge visible, une bulle ouverte, cinq
bulles ouvertes, fenêtre de paramètres ouverte sur l'onglet Apparence. C'est exactement le
banc qui trancherait la piste ouverte de l'Annexe D 116.

**A/B sur le réglage, jamais repos ↔ activité.** Pour chiffrer le coût du verre ou de
l'aura, bascule `appearance.glassEffects` / `appearance.aura` (Paramètres → Apparence) et
compare deux fenêtres de même durée dans le **même** état. La comparaison repos ↔ dictée ne
mesure que le décodage, qui domine tout le reste — c'est l'erreur qui a été commise une fois
sur l'aura avant d'être corrigée.

**Sans micro.** Le micro de cette machine est très faible (d'où l'AGC). Pour exercer le
chemin de transcription de façon reproductible, sers-toi du WAV livré avec le modèle :

```powershell
.\bin\Release\net8.0-windows\win-x64\VoxLocal.exe --transcribe `
  "$env:LOCALAPPDATA\VoxLocalData\models\sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8\test_wavs\fr.wav" sortie.txt
```

Et pour instancier réellement une bulle ou la fenêtre de paramètres sans dicter, les tests de
fumée le font déjà sur un thread STA (`Tests/NoteBubbleSmokeTests.cs`,
`Tests/SettingsWindowSmokeTests.cs`) : c'est un banc utilisable, pas seulement une suite de
tests.

**`dotnet-counters`** si tu veux du détail (allocations, GC, temps JIT) :
`& $dotnet tool install -g dotnet-counters`, puis expose-lui `DOTNET_ROOT` =
`%LOCALAPPDATA%\Microsoft\dotnet` avant appel — les outils globaux sont
framework-dependent et échouent sinon en « You must install .NET », comme `vpk`.

**Ce qui reste derrière une demande** : tout ce qui part sur le réseau et se facture — la
retouche IA, la correction automatique, `--selftest-puissance` (cinq crans × deux textes,
appels réels), et toute **action** du §7.14, qui n'est pas annulable. Décris-moi la mesure
voulue et je la déclenche.

## Format de sortie

Écris **un seul fichier**, `docs/AUDIT-2026-07-29.md`, et ne touche à rien d'autre :

- **§0 — Synthèse, 15 lignes maximum.** Les trois choses qui comptent vraiment, et l'état
  général en une phrase honnête (« sain », « qui se tient », « à reprendre »).
- **§1 — Tableau de bord.** Une ligne par constat :
  `ID | axe | fichier:ligne | catégorie | gravité | confiance | effort | gain attendu`.
  - catégorie ∈ `cassé` (défaut réel) | `fragile` (marche par chance) | `mal organisé`
    (coût futur) | `gaspillage` (perf) | `risque` (confidentialité/sécurité)
  - gravité ∈ `bloquant` | `réel` | `cosmétique`
  - confiance ∈ `mesuré` | `déduit` | `soupçonné`
  - effort ∈ `S` (< 1 h) | `M` (une demi-journée) | `L` (un lot)
- **§2 — Constats détaillés**, un bloc par ID : symptôme · **preuve** (commande + sortie, ou
  `fichier:ligne`) · cause · ce qui le réfuterait · correctif proposé · **risque de
  régression et quel piège de la spec il touche**.
- **§3 — Plan d'action en lots.** Chaque lot autonome, livrable et testable seul, avec ses
  dépendances, son ordre, et **la ou les sections de `docs/SPEC.md` à amender** (la spec est
  normative : rien ne se corrige silencieusement).
- **§4 — Ce que j'ai regardé et jugé SAIN**, avec une ligne de justification chacun. Cette
  section m'évite de refaire l'audit dans trois mois : ne la bâcle pas.
- **§5 — Ce que je n'ai pas pu vérifier**, et pourquoi.

Classe le §3 par **rapport gain/effort décroissant**, pas par ordre de découverte. Si deux
lots se contredisent, dis-le et tranche.

## Contraintes de la machine et du projet

- SDK .NET **hors PATH** : `$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"`.
  - Compiler : `& $dotnet build VoxLocal.csproj -c Release --no-restore`
  - Tester : `& $dotnet test Tests\VoxLocal.Tests.csproj` (269 tests, tous verts aujourd'hui)
  - **Arrête l'application avant toute compilation** : instance unique + verrou de fichiers.
    `Stop-Process -Name VoxLocal -Force -ErrorAction SilentlyContinue`
- « Plusieurs `VoxLocal.exe` tournent » n'est pas une anomalie : les ponts MCP du lot 14
  portent `--mcp-stdio` et ont `claude.exe` pour parent (§2.5, Annexe D 134-135). Regarde
  toujours la ligne de commande avant de conclure. `Process.Responding` ne discrimine rien.
- N'écrase pas `%APPDATA%\VoxLocal\settings.json` pendant que l'application tourne : elle le
  réécrit.
- Le modèle vit dans `%LOCALAPPDATA%\VoxLocalData\models\` (~650 Mo, hors git, **hors** racine
  Velopack) — n'y touche pas, son retéléchargement coûte cher.
- `curl.exe` échoue en TLS sans `--ssl-no-revoke` sur ce poste. `git` utilise le backend
  **schannel**.
- **Ne consomme pas la clé API Claude** de ta propre initiative : les appels sont facturés.
  Si un constat exige un appel réel, demande-le-moi (voir « Autorisation »).

## Ce que je ne veux pas

- Une liste générique de bonnes pratiques (« ajoute de l'injection de dépendances », « passe
  en MVVM », « extrais des interfaces ») **sans démonstration** que ça rapporte plus que ça
  ne coûte sur *cette* base, à *sa* taille, avec un chemin incrémental. Tu peux le proposer —
  chiffre-le.
- De nouvelles dépendances NuGet sans justification forte.
- Un constat par fichier « parce qu'il est long » : la longueur n'est pas un défaut, le
  couplage l'est.
- Des correctifs appliqués. Le plan d'abord ; je choisirai ce qu'on exécute.
