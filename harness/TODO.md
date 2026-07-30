# TODO — campagne audit 29/07/2026

> L'ORDRE EST CONTRACTUEL : il encode les dépendances (J après A ; K après
> F et J ; L après B et G). On coche, on ne supprime jamais une ligne. Une
> tâche trop grosse pour un tour se découpe en sous-tâches ajoutées SOUS elle.
> Chaque tâche renvoie au §6 (mode d'emploi du lot) et au §2 (constats) de
> `docs/AUDIT-2026-07-29.md`. Numéros d'Annexe D : prendre le prochain libre.

## Lot A — le repos des bulles (P1, P2)

- [x] A1 — Spec : encadré de correction au §7.11.3 (divergence D116 levée) +
      note au §7.10.1 + entrée Annexe D. (Annexe D **143** — 141/142 déjà pris.)
- [x] A2 — P2 : dans `GlassSurface.SetAura`, déplacer `StartPulse()` APRÈS le
      test `!AllowMotion` ; test si praticable (mouvement réduit simulé).
      (Sonde `IsPulseRunning` + `GlassSurfacePulseTests`, mouvement réduit forcé
      par réflexion sur le setter privé d'`AllowMotion` ; §7.11.5, Annexe D 143.)
- [x] A3 — P1 : suspension des deux horloges sur `SetLiving(false)` après la
      transition (~600 ms) ; dégel au survol, sur `SetLiving(true)` et au début
      d'une retouche/action ; RÉ-ARMEMENT après `DragLift.Release()` sur une
      bulle non-récente ; test via `InternalsVisibleTo` : horloges arrêtées
      après repos, reparties au survol. Ne JAMAIS geler la bulle la plus
      récente (§7.11.3).
      (Point de décision UNIQUE `UpdateRestMotion(energy)` branché sur les DEUX
      surcharges de `SetAura` — seuil 0,30 sépare le repos figé 0,16 des états
      vivants ; `_restTimer` 600 ms ; ré-armement dans `OnDragCompleted` ;
      `IsClockRunning`/`IsPulseRunning` sondées par `NoteBubbleRestTests`
      (2 tests, dont le témoin « la plus récente jamais gelée »). §7.11.3, P1.)

## Lot B — un arrêt qui n'invente rien (C1, C2, C3, C5, C7)

- [x] B1 — Spec : amendements §12.5, §10.3, §7.14.4 + entrée Annexe D.
      (Encadrés de correction 29/07 posés dans les trois sections : C3 au §12.5,
      C7 au §10.3, C5 au §7.14.4 ; entrée Annexe D **144** synthétisant C1/C2/C3/
      C5/C7 + `_flashTimer`. Spec seulement, aucun code touché.)
- [x] B2 — C7 : `Logger.Enqueue` tolérant après `Dispose` (`IsAddingCompleted`
      + try/catch) ; test « journaliser après Dispose ne lève pas ».
      (Garde `if (_queue.IsAddingCompleted) return;` + try/catch `InvalidOperationException`
      pour la course résiduelle ; test `JournaliserApresDisposeNeLevePas` prouvé
      discriminant — sans garde, `TryAdd` lève « collection marked as complete ».
      §10.3 déjà amendée en B1 ; Annexe D 144 couvre C7. Code seul.)
- [x] B3 — C1 : `SpeechEngine.Dispose` sous `_finalGate`/`_partialGate` ;
      `TranscriptionSession.Dispose` attend la fin de `FinalizeSession`
      (`ManualResetEventSlim`, borné ~2 s, HORS de tout verrou).
      (`_finalRecognizer`/`_partialRecognizer` disposés chacun sous leur verrou ;
      `_finalized` (init. signalé) réarmé sous la garde `_stopRequested` dans
      `EndSession`, `Set()` dans le `finally` de `FinalizeSession`, attendu par
      `Dispose` HORS verrou puis disposé si l'attente a abouti. 2 tests
      `DisposeSafetyTests` prouvés discriminants (Dispose bloque tant que le verrou/
      l'événement n'est pas relâché). Annexe D 144 (B1) couvre déjà C1 — code seul.)
- [x] B4 — C3 : extraire `TeardownOnce()` (corps d'`ExitApplication` sans le
      `Shutdown`), gardé par un booléen ; appelé aussi depuis `OnExit` et sur
      `SessionEnding`. Garder tous les `?.`.
      (Drapeau `_teardownDone` ; `TeardownOnce()` = tout `ExitApplication` sauf
      `Shutdown(0)` ; `ExitApplication`→log « menu Quitter »+`TeardownOnce`+`Shutdown` ;
      `OnExit`→log+`TeardownOnce` (avant : tray+log seuls) ; `SessionEnding`→log+`TeardownOnce`.
      Logs contextuels laissés à chaque porte (table de décision §10.3). Spec §12.5 déjà
      amendée en B1, Annexe D 144 couvre C3 → code seul. Pas de test xUnit : `App` est un
      `Application` non instanciable à côté du fixture WPF existant, corps = disposes `?.`
      de singletons UI ; vérif manuelle (30 itérations « Quitter ») prescrite au §6.)
- [x] B5 — C2 : `OnRedownloadClick` — re-tester `_session.IsActive` APRÈS le
      `MessageBox` et abandonner si `TryTransition(Loading)` rend faux.
      (Décision extraite en fonction pure `SettingsWindow.ShouldProceedRedownload(
      sessionActiveAfterConfirm, transitionedToLoading)` = `!a && b`, branchée en une
      seule garde après le `MessageBox` — le retour de `TryTransition` n'est plus ignoré.
      3 tests `RedownloadGuardTests` discriminants contre les DEUX moitiés du défaut
      (ignorer la session / ignorer la transition). §3.4, §4.3, §7.13.4 ; Annexe D 144
      (B1) couvre déjà C2 → code seul.)
- [x] B6 — C5 : `ClaudeCodeAgent.RunProcessAsync` — try/finally avec
      `Kill(entireProcessTree)` sur les chemins d'exception/annulation
      seulement (jamais avant le flush stdout du chemin nominal) ; registre
      des processus vivants, vidé par `TeardownOnce`.
      (Registre statique `LiveProcesses` (clé = PID) alimenté après `Start()` ;
      `try/finally` englobe tout ce qui suit, drapeau `nominal` posé APRÈS lecture
      complète de stdout/stderr → `TryKillTree` seulement si `!nominal`. Aides
      `TryKillTree` (garde `HasExited`/catch — « dégrader, pas mourir ») et
      `KillLiveProcesses` (instantané `.Values`, `Clear`) appelée depuis
      `App.TeardownOnce`. 2 tests `AgentProcessLifetimeTests` discriminants
      (garde retiré ⇒ `InvalidOperationException` sur `HasExited`) sans lancer
      de processus externe. §7.14.4 déjà amendé en B1, Annexe D 144 couvre C5 →
      code seul.)
- [x] B7 — `BadgeWindow.OnClosed` : arrêter `_flashTimer`.
      (Ajout de `_flashTimer.Stop();` dans `OnClosed` — c'était le seul des cinq
      minuteurs à survivre à la fermeture, son `Tick` (`ClearActivity`) touchant
      une fenêtre morte. Sonde interne `IsFlashTimerRunning` + test
      `FermerLeBadgeArreteLeMinuteurDuMessageBref` (HWND réalisé par
      `EnsureHandle` pour garantir `Close→WmDestroy→OnClosed`, sans afficher la
      fenêtre) prouvé discriminant. §7.13.5 déjà amendé + Annexe D 144 (B1)
      couvre `_flashTimer` → code seul.)

## Lot C — le consentement du §7.12 (S4)

- [x] C1 — Spec : §7.12.1 (règle du consentement), §9.8 + entrée Annexe D.
      (Encadré de correction v1.7 (audit 29/07, S4) au §7.12.1 : dialogue de
      consentement à l'activation sur le modèle du §7.15.4 — trois informations,
      refus = aucun changement d'état, migration `Sanitize` si `ai.enabled` déjà
      vrai ; §7.15.4 redevient exact. Ligne « Activer la retouche IA » du §9.8
      amendée. Entrée **Annexe D 145** (§6 disait 143, faux — 143/144 pris).
      Spec seulement, aucun code touché.)
- [x] C2 — Dialogue à l'activation (motif exact d'`OnAutoCorrectChanged` :
      3 informations, refus = ni écriture ni journal) ; migration dans
      `Sanitize` (`Enabled` déjà vrai ⇒ `ConsentGiven` posé) ; tests.
      (`OnAiEnabledChanged` : `MessageBox` de confirmation copié sur le bloc du
      §7.15.4 avant tout changement d'état, `ConsentGiven=true` à l'acceptation ;
      refus = `_initializing` posé, case décochée, aucun `Save()`, aucun journal
      (Annexe D 82), rafraîchissement des deux légendes dépendantes. Migration
      `Sanitize` : `if (Enabled && !ConsentGiven) ConsentGiven=true;` — garde
      `Enabled` indispensable (miroir). 2 tests `AiSettingsTests` prouvés
      discriminants (migration désactivée ⇒ « pose » rouge). Spec §7.12.1 déjà
      amendée en C1, Annexe D 145 couvre S4 → code seul.)

## Lot D — un journal qui tient sa promesse (S2, S3)

- [x] D1 — Spec : §10.3, §13 + entrée Annexe D.
      (Encadré « Correction v1.7 (audit 29/07, S2) » au §10.3 : la promesse « jamais
      brut, y compris dans les exceptions » devient structurelle — `ex.Message` réservé à
      une liste close de familles sûres, type+pile pour le reste. Encadré S3 au §13 :
      libellés français fixes à l'écran, détail au journal filtré, champ `Error` de fin de
      session sans `ex.Message`. **Annexe D 146** synthétisant S2/S3 (§6 disait 144, faux —
      143/144/145 pris). Spec seulement, aucun code touché — le code = D2/D3.)
- [x] D2 — `Logger.Error` : message d'exception réservé à une liste close de
      familles sûres (IO, COM, Win32, UnauthorizedAccess) ; type + pile pour le
      reste ; tests (message piégé absent, IOException présente).
      (Fonction pure `internal static Logger.FormatError(message, ex)` (motif
      `CandidatePaths`) : `ex.Message` joint UNIQUEMENT si `ex is IOException or
      UnauthorizedAccessException or COMException or Win32Exception`, sinon
      `GetType().Name` seul ; la pile TOUJOURS conservée (piège du lot). `Error`
      délègue. 3 tests `LoggerTests` prouvés discriminants (filtre neutralisé par
      `true ||` ⇒ le message piégé fuit, rouge) : message inconnu écarté,
      IOException conservée, pile conservée sur exception levée. §10.3 déjà amendé
      en D1, Annexe D 146 couvre S2 → code seul.)
- [x] D3 — Les 6 surfaces UI (§2-S3) : messages français fixes, détail au
      journal ; le champ `Error` de fin de session n'embarque plus
      `ex.Message`.
      (Les 6 surfaces = 4 sites de code : `TranscriptionSession` (champ `Error`
      de fin de session, dont dérivent la notification micro ET les 2 toasts de
      bulle via `dictation.Error` — un seul correctif couvre 3 surfaces), test
      micro et retéléchargement de `SettingsWindow`, `ModelDownloadWindow`.
      Chacun affiche un libellé français fixe ; le détail part au journal via le
      `_log.Error(…, ex)` DÉJÀ présent à chaque site (filtré par S2/D2). §13
      amendé en D1, Annexe D 146 couvre S3 → code seul. Tour SANS-TEST assumé :
      catch WPF/matériel sans couture unitaire (leçon #9) ; la garantie de
      confidentialité est testée par `LoggerTests` (D2). `SpeechEngine.LoadFailureMessage`
      = 7ᵉ surface écran manquée par l'audit → BUGS.)

## Lot E — la frontière des prompts (S1)

- [x] E1 — Spec : §7.12.2, §7.15.3 + entrée Annexe D.
      (Deux encadrés « Correction v1.7 (audit 29/07, S1) » : au §7.12.2 — le délimiteur
      était FIXE (`<texte>…</texte>`), un `</texte>` dans la donnée refermait le bloc ;
      correctif = délimiteur à marqueur aléatoire par appel (nonce 4-8 hex), PAS de nettoyage
      des chevrons du texte (le modèle retouche le texte reçu), extraction en fonctions pures
      `BuildRewriteMessage`. Au §7.15.3 — même faille sur le `<texte>` du correcteur, part à
      CHAQUE dictée ; nonce sur le texte, terme reste `SanitizeTerm`. **Annexe D 147** (§6
      disait 145, faux — 143/144/145/146 pris). Spec seulement — le code = E2/E3.)
- [x] E2 — Délimiteurs à nonce pour `{text}`/`{instruction}` (retouche,
      question, correction) ; construction extraite en fonctions pures
      (`BuildRewriteMessage`, `BuildCorrectorMessage` adapté) ; tests avec un
      texte contenant `</texte>`. NE PAS altérer le texte lui-même.
      (Helper `NewNonce()` (`internal`, 8 hex crypto par appel, borne 4-8 §7.12.2) ;
      `BuildRewriteMessage(text, instruction, nonce)` (pure, publique) délimite texte ET
      instruction en `<texte-{nonce}>`/`<instruction-{nonce}>` ; `BuildCorrectorMessage`
      gagne le `nonce` (texte + termes en balises à nonce, termes toujours `SanitizeTerm`).
      `RewriteAsync`/`CorrectAsync` tirent le nonce par appel. Texte JAMAIS altéré (chevrons
      conservés). AskAsync (question) INCHANGÉ : la question n'est pas une donnée délimitée
      (§7.13.7, non amendé par E1) — pas de bloc `{text}`/`{instruction}` à protéger. 3 tests
      (2 `AiOutputKindTests`, 1 `AutoCorrectTests`) : un texte/instruction contenant
      littéralement `</texte>`/`<instruction>` traverse intact sans refermer le bloc (1 seule
      balise fermante à nonce), nonce hex dans la borne et variable ; 2 tests corrector
      existants adaptés au nonce. §7.12.2/§7.15.3 déjà amendés en E1, Annexe D 147 couvre S1
      → code seul, aucune amende spec.)
- [x] E3 — `WritableCatalogue` : descriptions d'outils assainies façon
      `SanitizeTerm` ; test.
      (Défaut S1 restant : les descriptions d'outils MCP — texte d'un serveur
      TIERS — entraient BRUTES dans le bloc `<outils-ecriture>` du prompt d'action ;
      un `</outils-ecriture>` dans une description refermait le bloc. Correctif :
      pure `internal static SanitizeToolDescription(string?)` (calquée sur
      `SanitizeTerm` : chevrons + contrôles → espace, doubles espaces repliés,
      trim ; PAS de troncature — l'audit §6 ne demande que « chevrons + contrôles
      → espace », la fidélité de la description n'importe pas) ; `WritableCatalogue`
      extrait sa partie pure en `internal static FormatWritableCatalogue(
      IReadOnlyList<McpKnownTool>)` (mêmes `.Distinct`/repli vide — comportement
      identique) et assainit chaque `Description`. Noms NON touchés (hors périmètre
      audit ; déjà bornés par `IsAllowableMcpTool`+préfixe). 4 tests
      `WritableCatalogueTests` : 2 discriminants prouvés (revert `desc=t.Description`
      ⇒ rouge sur `<`/`>` présents et sur les `\r\n` cassant la structure « une
      ligne par outil »), 1 témoin bénin, 1 sonde directe de l'assainisseur. §7.12.2/
      §7.14.5 déjà couverts par E1/Annexe D 147 (le nettoyage MCP y est nommé) →
      code seul, aucune amende spec, aucun numéro consommé. **LOT E TERMINÉ**.)

## Lot F — les verdicts se testent (O2, T1)

- [x] F1 — Spec : §7.13.4 (nommer la fonction de décision) + entrée Annexe D.
      (Encadré « Correction v1.7 (audit 29/07, O2/T1) » au §7.13.4 nommant la
      cascade « Choix de la remise » en fonction pure
      `SelectionDelivery.Decide(AiOutputKind kind, bool hasInput, bool
      stillForeground) → {Inject | Bubble}` : ordre des gardes conservé mot pour
      mot (Draft → bulle ; non éditable → bulle ; cible perdue → bulle ; sinon
      injection), l'ordre EST le comportement (Annexe D 109), échec d'injection
      hors périmètre de `Decide` (reste chez l'appelant). Enum réel vérifié :
      `AiOutputKind { Rewrite, Draft }`, `Draft` = rédaction. **Annexe D 148**
      synthétisant les cinq extractions du lot F (O2/T1) — §6 disait 146, faux
      (143/144/145/146/147 pris). Spec seulement, aucun code touché — le code =
      F2 à F6.)
- [x] F2 — `SelectionDelivery.Decide(kind, hasInput, stillForeground)` pure ;
      `DeliverSelectionRewrite` l'appelle ; tests des trois régressions du
      lot 21 (l'ordre des gardes EST le comportement).
      (Nouveau `Core/SelectionDelivery.cs` : enum `SelectionDeliveryMode {Inject,
      Bubble}` + `public static Decide(AiOutputKind, bool hasInput, bool
      stillForeground)` — 4 gardes ordonnées (règle 0 Draft → bulle ; 1 !hasInput
      → bulle ; 2 !stillForeground → bulle ; 3 injection), l'ordre EST le
      comportement (Annexe D 109). `DeliverSelectionRewrite` lit `GetForegroundWindow()==target`
      une fois (sans effet de bord) et délègue à `Decide` ; les 3 journaux
      contextuels distincts conservés via un ternaire suivant l'ordre des gardes
      (table de décision §10.3). L'échec d'injection reste chez l'appelant (§7.13.6,
      hors périmètre de `Decide`). 5 tests `SelectionDeliveryTests` (dont Theory ×4)
      = +8 : 3 régressions lot 21 (rédaction éditable+premier-plan → bulle ; lecture
      seule → bulle ; cible perdue → bulle) + seul cas d'injection + `Draft` prime
      sur tout. Discrimination PROUVÉE : règle 0 retirée ⇒ 2 rouges (Expected Bubble,
      Actual Inject = la régression D 109 exacte), puis reverté. §7.13.4 déjà amendé
      en F1, Annexe D 148 couvre le lot F → code seul, aucune amende spec, aucun
      numéro consommé.)
- [x] F3 — `VerifyOutcome` + `DivergingFields` + `JsonEquivalent` en
      `internal` ; tests (jamais appelé, tous en erreur, un succès suffit,
      champ réordonné ≠ divergence, valeur changée ⇒ nom du champ).
      (Les 3 verdicts « l'opération a-t-elle eu lieu ? » (§7.14.9, Annexe D 101/103)
      passent `private`→`internal` (l'`InternalsVisibleTo` existe) ; comportement
      INCHANGÉ. Nouveau `ActionOutcomeTests` : 6 tests (fonctions pures, aucun
      réseau/CLI/micro). `VerifyOutcome` (instance, jetable `ActionService` — n'utilise
      que `_log`) : outil jamais appelé ⇒ `ToolFailed`, tous les appels en erreur ⇒
      `ToolFailed`, un échec PUIS un succès ⇒ statut reste `Ok`. `DivergingFields`
      (static) : champ réordonné ⇒ `Empty` (comparaison structurelle), valeur changée ⇒
      le NOM du champ seul (`{"state"}`, jamais « open »/« closed » — §13).
      `JsonEquivalent` (static) : ordre/mise en forme ignorés, contenu non. Discrimination
      PROUVÉE : revert `DivergingFields` en `private` ⇒ le projet de test ne compile plus
      (CS0117), reverté. §7.14.9/§7.13.4 déjà couverts par F1/Annexe D 148 → code seul,
      aucune amende spec, aucun numéro consommé.)
- [x] F4 — `TryReadJson` en `internal` + tests (bloc de code, accolades dans
      chaînes, échappements, non équilibré ⇒ refus).
      (Le scanner d'accolades manuel de `ActionService` (§7.14.7, piège 7 — JSON
      produit PAR CONSIGNE, jamais garanti par l'API) qui décide si la sortie du
      CLI contient une proposition exploitable (garde 3 de `ProposeAsync` +
      découverte des outils) passe `private`→`internal` (l'`InternalsVisibleTo`
      existe) ; comportement INCHANGÉ. Nouveau `ActionJsonTests`, 5 tests (pure,
      aucun réseau/CLI/micro) : bloc ```json déballé et lu ; `}` DANS une chaîne
      ne ferme pas l'objet (`{"note":"a } b"}` ⇒ `a } b`) ; guillemet échappé
      `\"` protège le `}` suivant (`{"note":"a \" } b"}` ⇒ `a " } b`) ; objet non
      équilibré `{"tool":"x"` ⇒ refus ; prose sans `{` ⇒ refus. Discrimination
      PROUVÉE : revert `TryReadJson` en `private` ⇒ `VoxLocal.Tests` ne compile
      plus (CS0117 aux 5 sites d'appel), reverté. §7.14.9/§7.13.4 déjà couverts
      par F1/Annexe D 148 → code seul, aucune amende spec, aucun numéro consommé.)
- [x] F5 — `FocusProbe.IsTextEntry` : surcharge pure sur 4 paramètres ; la
      table du §7.9.2 en `[InlineData]` (8 cas mesurés).
      (Surcharge pure `internal static IsTextEntry(bool hasValue, bool isReadOnly,
      ControlType type, bool hasText, out string reason)` — signature du §6/audit ;
      l'ancienne surcharge `private (AutomationElement, ControlType)` extrait les 4
      signaux (`hasValue`=ValuePattern présent, `isReadOnly`=IsReadOnly lu seulement
      si `hasValue` par court-circuit, `hasText`=TextPattern présent) et délègue —
      comportement INCHANGÉ. Nouveau `Tests/FocusProbeTests.cs`, 8 `[InlineData]`
      mesurés (ControlType résolu depuis une étiquette, faute de constante de
      compilation) couvrant la table entière : ValuePattern éditable → champ ×2
      (Bloc-notes, combo, prime sur le type) ; ValuePattern lecture seule → bulle
      (corps de page Chrome, LA régression du 25/07) ; Edit sans ValuePattern →
      champ ; Document/Text + TextPattern → champ ×2 (VS Code, Terminal) ; Document
      sans TextPattern → bulle ; bouton → bulle (Calculatrice). Discrimination
      PROUVÉE : `!isReadOnly` remplacé par `return true` ⇒ SEUL le cas Chrome
      lecture seule rougit (Expected False, Actual True), 7 autres verts, reverté.
      §7.9.2 couvert par F1/Annexe D 148 → code seul, aucune amende spec, aucun
      numéro consommé.)
- [x] F6 — `ClaudeCodeAgent.LocateCandidates` pure (modèle :
      `Logger.CandidatePaths`) + tests.
      (Dernière extraction du lot F (O2/T1) : la construction de la liste de
      candidats de `ClaudeCodeAgent.Locate` (`:245-270`) était pure en substance
      mais enfouie dans des `File.Exists`, ZÉRO test — un bouton « ⚡ Agir »
      invisible est une panne totale silencieuse (Annexe D 93). Correctif
      SANS changement de comportement : `internal static LocateCandidates(
      string? appData, string? path)` (signature du §6/audit) rend la liste
      ORDONNÉE — npm globale (`%APPDATA%\npm\claude.{cmd,exe}`) avant le PATH,
      `.cmd` avant `.exe` (piège 6 : npm pose un shim `.cmd`), entrée de PATH
      vide/blanche ignorée après `Trim`, appData vide/nul sans candidat npm ;
      `Locate` lit `GetFolderPath`+`PATH` et itère `File.Exists` (seul contact
      disque). 5 tests `ClaudeCodeAgentTests` (pure, aucun réseau/CLI/micro) :
      npm avant PATH, `.cmd` avant `.exe`, appData vide/nul ⇒ 0 npm, chaque
      dossier ⇒ 2 candidats ordonnés, entrée vide/blanche ignorée + `Trim` d'une
      entrée réelle. Discrimination PROUVÉE : `.exe` avant `.cmd` dans le bloc npm
      ⇒ 2 rouges, reverté. §7.13.4/§7.9.2 couverts par F1/Annexe D 148 → code seul,
      aucune amende spec, aucun numéro consommé. **LOT F TERMINÉ** (F1→F6).)

## Lot G — le chemin chaud (P3, P4, C6)

- [x] G1 — Spec : §5.5.1, §7.8 + entrée Annexe D.
      (Étape spec du lot G « le chemin chaud » (P3, P4, C6). Deux encadrés
      « Correction v1.2 (audit du 29/07/2026) » — au §5.5.1 (P3/P4 : allocation par
      tick imposée par l'API `AcceptWaveform` qui consomme le tableau ENTIER, donc
      le « buffer réutilisé » du §2 est une impasse ; copie sortie de `_vadGate`,
      drain hors boucle par bloc, compaction LOH bornée une fois en fin de session)
      et au §7.8 (C6 : « asynchrone » vrai jusqu'au fil audio — lambda des sons
      marshalé par `Dispatcher.BeginInvoke`, plus de winmm sous `_vadGate`/verrou
      StateMachine). **Annexe D 149** (§6 disait 147, faux — 143→148 pris). Version
      « v1.2 » alignée sur l'era des deux sections (précédent A1 §7.11.3). Spec
      seulement, aucun code touché — le code = G2/G3/G4.)
- [x] G2 — P4 : copie du partiel HORS de `_vadGate` (bornes lues sous verrou,
      copie dehors) ; drain des segments hors de la boucle par bloc de 512
      (`AcceptWaveform` reste sérialisé — §5.4 intouchable).
      (Deux changements dans `TranscriptionSession`, comportement préservé.
      **P4-copie** : `PartialLoop` ne fige plus que `start`/`end` sous `_vadGate` ;
      l'allocation + la copie (jusqu'à ~1,9 Mo à 30 s) sortent du verrou, portées
      par la fonction PURE `internal static CopyPartialChunk(sessionAudio, start,
      end)` — sûr car `_sessionAudio` n'est écrit que vers l'avant au-delà de
      `end`, la tranche `[start;end)` est stable. **P4-drain** : `DrainClosedSegmentsLocked`
      sort de la boucle `while (index < count)` — appelé UNE fois après la boucle,
      AVANT `_sessionSamples += count` (donc `ExtractPaddedLocked` voit le même
      « disponible », extraction identique) ; `AcceptWaveform`/blocs de 512
      intouchés (§5.4), drain toujours sous `_vadGate` (vad.Front/Pop). Le 2ᵉ site
      de drain (flush de fin de session, l.596) inchangé. 4 tests `PartialChunkTests`
      (pure, aucun micro/modèle/réseau) : tranche copiée depuis `start` jusqu'à
      `end` exclu au seuil pile 0,5 s ; < 0,5 s ⇒ null ; tampon indépendant de la
      source ; bornes inversées ⇒ null sans exception. Discrimination PROUVÉE :
      copie mutée `(int)start`→`0` ⇒ rouge (Expected 10, Actual 0), puis reverté.
      §5.5.1 déjà amendé en G1, Annexe D 149 couvre P3/P4/C6 → code seul, aucune
      amende spec, aucun numéro consommé. Reste du lot G : G3 (compaction LOH),
      G4 (C6 sons marshalés).)
- [x] G3 — P3 : compaction LOH bornée en fin de session (`CompactOnce` +
      `GC.Collect` après `Array.Clear`). ⚠ Le « buffer réutilisé » est une
      impasse : `AcceptWaveform` consomme le tableau entier (§6, lot G).
      (`internal static CompactLohOnce()` = `GCSettings.LargeObjectHeapCompactionMode
      = CompactOnce` + `GC.Collect()`, appelée UNE fois dans le `finally` de
      `FinalizeSession`, APRÈS le bloc `lock(_vadGate)` qui fait l'`Array.Clear` —
      donc HORS du verrou (un GC bloquant sous le fil audio serait un contresens),
      l'audio déjà libéré et le fil des partiels déjà joint. Test `LohCompactionTests`
      (pur, aucun micro/modèle/réseau) : CompactOnce armé AVANT l'appel ⇒ après
      l'appel le compteur `GC.CollectionCount(2)` a monté ET le runtime a remis le
      mode à `Default` (deux preuves du GC compactant). Discrimination PROUVÉE :
      corps de `CompactLohOnce` retiré ⇒ rouge (compteur inchangé), puis reverté.
      §5.5.1 déjà amendé en G1, Annexe D 149 couvre P3/P4/C6 → code seul, aucune
      amende spec, aucun numéro consommé. Reste du lot G : G4 (C6 sons marshalés).)
- [x] G4 — C6 : sons marshalés (`Dispatcher.BeginInvoke`) ; commentaire dans
      `AppState.cs` : `StateChanged` est levé sous verrou, parfois sous
      `_vadGate` — toute souscription synchrone est un interblocage en
      puissance.
      (Lambda `StateChanged` du retour sonore (`App.xaml.cs`, PlayStart/PlayEnd)
      enveloppée dans `Dispatcher.BeginInvoke(new Action(...))` comme son voisin
      `SessionEnded` — plus de winmm synchrone sur le fil audio sous `_gate`/
      `_vadGate` ; `args` figé par transition, capture différée sûre. `AppState.cs` :
      en-tête de classe complété (`StateChanged` levé SOUS `_gate`, appelant parfois
      sous `_vadGate` via `OnSamples → DrainClosedSegmentsLocked → TryTransition` ;
      abonné synchrone = interblocage EN PUISSANCE) + commentaire au site `Invoke`
      (l.88 du constat). §5.5.1/§7.8 déjà amendés en G1, Annexe D 149 couvre C6 →
      code seul, aucune amende spec, aucun numéro consommé. Tour SANS-TEST assumé :
      `App.OnStartup` non instanciable + commentaire de doc, aucune couture unitaire
      (leçon #9, précédents B4/D3) ; régression = son de fin ~qq ms plus tard,
      imperceptible (audit §2-C6). **LOT G TERMINÉ** (G1→G4).)

## Lot J — micro-duplications (O1, O3, H2) — APRÈS le lot A

- [x] J1 — Helper d'échelle unique dans `UI/Glass` (une seule signature) ;
      badge, bulle et `DragLift` l'appellent ; la garde `_held` RESTE chez
      `DragLift`.
      (Nouveau `UI/Glass/GlassScale.cs` : `internal static Animate(ScaleTransform
      scale, double? from, double to, double milliseconds, Action? onCompleted =
      null)` — signature UNIQUE du §6/audit. Les trois corps identiques (badge
      `BadgeWindow.AnimateScale`, bulle `NoteBubbleWindow.AnimateScale`, DragLift
      `Animate`) supprimés ; leurs 6 sites d'appel branchés sur le helper. O1 : deux
      des trois copies avaient interverti `to`/`milliseconds` — un appel copié d'un
      fichier à l'autre compilait en signifiant autre chose. La garde `_held`
      (§7.10.13-6) RESTE chez `DragLift` : elle passe dans le corps du `onCompleted`
      que Release fournit (`if (_held) return;` avant `Cache(false)`) — le helper ne
      connaît pas le geste. `DragLift.Snap` (chemin mouvement réduit de Release) NON
      touché. Comportement préservé : les 6 appels mappés paramètre à paramètre.
      3 tests `GlassScaleTests` (collection WPF, STA + `WithAllowMotion` par réflexion,
      patron `GlassSurfacePulseTests`) : mouvement réduit ⇒ `to` posé sur les deux
      axes (épingle l'ordre des paramètres = le défaut O1) ; hors mouvement réduit ⇒
      `HasAnimatedProperties` (un ressort est armé, témoin) ; `onCompleted` honoré
      même sans ressort. Discrimination PROUVÉE : `to`→`milliseconds` dans le chemin
      mouvement réduit ⇒ `Actual: 220` au lieu de 0,97 (l'inversion O1 exacte), 2
      autres verts, puis reverté. Lot J : spec (Annexe D 150) fondue dans J3 → J1
      code seul, aucune amende spec, aucun numéro consommé. Reste du lot J : J2, J3.)
- [x] J2 — `Win32.MakeNoActivateToolWindow(hwnd)` remplace les 3
      `OnSourceInitialized` identiques ; `SetWindowActivatable` ne bouge pas.
      (O3 : les trois `OnSourceInitialized` identiques — `BadgeWindow:116-123`,
      `NoteBubbleWindow:238-245`, `PowerHudWindow:91-98` — posaient à la main
      `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` (l'invariant §7.2 le plus non
      négociable, en triple). Nouveau point UNIQUE `internal static
      Win32.MakeNoActivateToolWindow(IntPtr hwnd)` (région Badge §7.2 de
      Native/Win32.cs) au corps byte-identique aux trois (OR des deux flags ;
      PAS de garde zéro ajoutée — le handle est toujours valide en
      OnSourceInitialized, fidélité aux originaux) ; les trois méthodes se
      réduisent à `Win32.MakeNoActivateToolWindow(new
      WindowInteropHelper(this).Handle)`. `SetWindowActivatable` (dérogation
      locale de la bulle, §7.9.3) NON touchée. ModelDownloadWindow/SettingsWindow
      (chemin backdrop, pas ce style) hors périmètre. 1 test
      `NoActivateToolWindowTests` (collection WPF, STA, `EnsureHandle`) : témoin
      « avant » = aucun des deux bits, « après » = les deux posés. Discrimination
      PROUVÉE : corps neutralisé ⇒ rouge (Expected 134217728 = WS_EX_NOACTIVATE,
      Actual 0), reverté. Spec (Annexe D 150) fondue dans J3 → code seul, aucune
      amende spec, aucun numéro consommé. Reste du lot J : J3.)
- [x] J3 — `Models/SettingsBounds.cs` : uniquement les doublons du §2-O3
      (jamais les divergences voulues : opacité badge, `MaxCharacters`,
      `MaxEntries`) ; H2 : miroir `StartWithWindows` commenté/retiré,
      en-tête de `Tests/VoxLocal.Tests.csproj` rafraîchi, les deux « 1.2.0 »
      non-produit commentés ; entrée Annexe D.
      (`Models/SettingsBounds.cs` (`internal static`) regroupe les doublons O3 :
      constantes nommées + 3 helpers purs `ClampMaxVisible` (1..12, 3 sites),
      `AutoStopFloor` (`Min(5000, silence+600)`, 2 sites), `BadgeFontSize` (mapping
      libellé→taille, 2 sites) et défauts modèles `DefaultModel`/`DefaultAutoCorrectModel`
      (4 sites). Décision constantes+helpers : le doublon vise la LOGIQUE recopiée
      (switch/Min), pas le nombre — un helper fusionne, des constantes seules
      laisseraient la logique dupliquée (DECISIONS T31). Périmètre O3 strict :
      `AiPower.ModelHaiku/ModelSonnet` (§7.16) LAISSÉES (hors liste O3). Divergences
      VOULUES non fusionnées (opacité 0,40/0,60, MaxCharacters, MaxEntries) —
      documentées dans le doc-comment. H2 : `StartWithWindows` annoté « miroir non
      relu » sans retirer l'écriture (préserve le comportement) ; en-tête Tests csproj
      rafraîchi ; « 1.2.0 » Velopack (csproj) commenté ; 3ᵉ « 1.2.0 » (vpk,
      build-velopack.ps1) → BUGS (*.ps1 interdits, BOM). Annexe D **150** synthétise
      O1/O3/H2 (149 pris par G1). 14 tests `SettingsBoundsTests` (purs) discriminants
      (`BadgeFontLarge` 16→15 ⇒ « Grande » rouge, 13 verts, reverté ; build 0
      avertissement, 353/353). **LOT J TERMINÉ** (J1→J3).)

## Lot K — les gros fichiers (O4) — APRÈS F et J

- [x] K1 — `SettingsWindow.Ai.cs` + `SettingsWindow.Actions.cs` (partial,
      déplacement pur par régions `// ───`, constructeur INTACT).
      (`SettingsWindow.xaml.cs` 1806 l. scindé par DÉPLACEMENT PUR : `SettingsWindow.Ai.cs`
      (472 l. ; régions « Retouche IA §9.8 » / « §7.16 puissance » / « Correction auto §7.15 » /
      « Retouche sélection §7.13 », l.258-702) + `SettingsWindow.Actions.cs` (415 l. ; région
      « Actions §7.14/§9.9 », l.704-1092) ; principal ramené à 970 l. Extraction byte-exacte
      `sed -n` (CRLF, sans BOM comme l'original), retrait du bloc par `head 257`+`tail +1094` —
      aucune réécriture ; commentaires Annexe D (82/72) et champs propres (`_aiKeyEditing` ;
      `_agentServers`/`_selectedServer`/`_busyWithAgent`) voyagent avec le code. Interdits O4
      respectés : constructeur + `LoadValues` + `Save` INTACTS dans le principal ;
      `_initializing` toujours initialisé avant `InitializeComponent` (champ non déplacé) ;
      rien qui touche `WS_EX_NOACTIVATE`/`Focusable`/`SetWindowActivatable` (absents de ces
      régions). Usings recopiés à l'identique (déplacement pur ; inutilisés muets — CS8019 hors
      build sans EnforceCodeStyleInBuild, lot L). Tour SANS-TEST : le garde discriminant est
      `SettingsWindowSmokeTests` (construit la fenêtre en positionnel, l.100) — une partial
      cassée ferait échouer build + smoke. K1 = code seul ; la spec (§4.1 + Annexe D) est K3.)
- [x] K2 — `NoteBubbleWindow.Actions.cs` + `.Edit.cs` + `.Reveal.cs` (idem ;
      commentaires Annexe D transportés ; rien qui touche
      `WS_EX_NOACTIVATE`/`Focusable`).
      (`NoteBubbleWindow.xaml.cs` 1550 l. scindé par DÉPLACEMENT PUR de trois
      régions `// ───` NON contiguës, byte-exact (UTF-8 **avec BOM + LF**
      préservés). `.Reveal.cs` (260 l.) ← « Actions révélées au survol §7.9.7 »
      (l.365-604) ; `.Actions.cs` (304 l.) ← « Actions §7.14.5 » (l.861-1143,
      commentaires Annexe D 98/100/103) ; `.Edit.cs` (199 l.) ← « Édition
      directe §7.9.3 » (l.1297-1475, D88/120 + `SetWindowActivatable`).
      Principal → 848 l. Interdits tenus : constructeur + `InitializeComponent`
      + `OnSourceInitialized` (chemin `WS_EX_NOACTIVATE`) restent au principal ;
      `SetWindowActivatable` voyage vers `.Edit.cs` (elle EST le §7.9.3) mais
      **reste `private`** — l'interdit vise la visibilité, pas l'emplacement ;
      `Focusable` absent du .cs (posé en XAML). Diffs région↔original et
      principal↔`sed` VIDES, accolades équilibrées ×4. Tour SANS-TEST : gardes
      discriminantes `NoteBubbleSmokeTests`/`NoteBubbleRestTests` (construction
      positionnelle). K2 = code seul ; spec §4.1 + Annexe D = K3.)
- [x] K3 — Spec : note §4.1 + entrée Annexe D.
      (Étape spec du lot K, qui clôt la découpe O4 des K1/K2. §4.1 (arborescence)
      gagne les cinq fichiers `partial class` frères — `NoteBubbleWindow.Actions/
      Edit/Reveal.cs`, `SettingsWindow.Ai/Actions.cs` — chacun commenté « partial :
      … » avec ses §refs, + un encadré « Correction v1.8 (audit du 29/07/2026, O4) »
      sous l'arborescence : déplacement pur par bandeau, byte-identique, interdits
      tenus (constructeurs + `InitializeComponent` + `OnSourceInitialized` au
      principal, `SetWindowActivatable` déplacée mais restée `private`). **Annexe D
      151** (dernier pris : 150 par J3 — le « 143 » injecté par la boucle est
      caduc) synthétise O4 (1806→970 l. / 1550→848 l., commentaires D embarqués
      voyageant avec le code). Spec seulement, aucune ligne de code — dernier vert
      353/353 au K2. **LOT K TERMINÉ** (K1→K3).)

## Lot L — l'hygiène opposable (H1) — APRÈS B et G

- [x] L1 — `VoxLocal.sln` (2 projets), `global.json` (SDK installé),
      `Directory.Build.props` (props communes + `AnalysisLevel=
      latest-recommended` + `EnforceCodeStyleInBuild`), `.editorconfig`
      minimal.
      (Quatre fichiers d'hygiène créés (§6 lot L étape 1, H1). `VoxLocal.sln`
      généré par `dotnet new sln`+`sln add` (GUID valides), les DEUX projets en
      Any CPU→x64 → `dotnet build VoxLocal.sln` compile aussi les tests.
      `global.json` épingle le SDK installé `8.0.423` (`rollForward=latestFeature`,
      tolère une MAJ dans .NET 8). `Directory.Build.props` remonte les 3 props
      communes dupliquées (`Nullable`/`ImplicitUsings`/`LangVersion`, RETIRÉES des
      deux csproj) + active `AnalysisLevel=latest-recommended` +
      `EnforceCodeStyleInBuild`. `.editorconfig` MINIMAL (utf-8, indent 4, aucune
      règle de sévérité ni fin de ligne imposée — respecte LF-BOM/CRLF existants).
      Les analyseurs sont désormais ACTIFS : la vague §2-H1 apparaît en
      AVERTISSEMENTS (CA1305/CA1859/CA1806/CA1001/CA1826/CA1725… — le décompte
      mesuré, ×2 par passe WPF), à traiter en L2 ; `TreatWarningsAsErrors` viendra
      en L3 → la suite reste VERTE (353/353, 0 erreur). Tour SANS-TEST (fichiers de
      build) : la garde est le build sln + les 353 tests existants. Le projet de
      tests émet en prime des CA1707 (noms de test à underscores) → heads-up L3
      dans BUGS.)
- [x] L2 — Traiter les 54 sites d'analyseurs (commencer par les 5 CA1001 ;
      CA1305 : `InvariantCulture` sur les interpolations de journal). Ne pas
      « corriger » mécaniquement les `!` de champs.
      (Trop gros pour un tour → découpé en L2a/L2b/L2c. Décompte mesuré au L2a :
      CA1305 ×23, CA1859 ×8, CA1806 ×8, CA1001 ×5, CA1725 ×4, CA1838 ×2,
      CA1822 ×2, CA1826 ×1, CA1304 ×1. Cocher L2 quand L2a+L2b+L2c sont faits.)
  - [x] L2a — les 5 CA1001 (App, DictationBroker, AiRewriteService,
        ModelDownloadWindow, SettingsWindow). Traités par `[SuppressMessage]`
        justifié PAR TYPE, PAS par `IDisposable` : les deux services sont des
        singletons partagés (`IDisposable` cascaderait CA1001 sur tous leurs
        porteurs) ; App est un `Application` (libéré par `TeardownOnce` à
        OnExit) ; les deux fenêtres disposent déjà leur CTS en fin de flux
        linéaire (l.895 / l.99) et le re-disposer dans `OnClosed` risquerait un
        `ObjectDisposedException` sur un téléchargement en vol. Attribut qualifié
        en dur (aucun `using`, précédent D2/G3), catégorie « Design » vérifiée
        par recompilation : 54→49 sites, CA1001=0, aucun avertissement neuf,
        353/353. Tour SANS-TEST assumé (un attribut n'a aucun comportement
        d'exécution ; garde = décompte d'avertissements + suite verte). DECISIONS
        T36 ; prémisse « recoupe le lot B » de l'audit réfutée (voir BUGS).
  - [x] L2b — CA1305 ×23 + CA1304 ×1 traités par culture EXPLICITE, choisie site
        par site (pas mécaniquement). **`InvariantCulture`** là où le résultat
        part au journal / dans un rapport / dans une clé machine (Logger ×2 nom de
        fichier `yyyy-MM-dd` ; CorrectionSelfTest ×8 + PowerSelfTest ×6 `AppendLine`
        de rapport `--selftest-*` ; ConicWheel clé de cache `Color.ToString`) —
        sortie stable, indépendante de la locale. **`CurrentCulture`** aux 6 sites
        d'AFFICHAGE de SettingsWindow (compteurs bulles/historique, `N0` du
        sélecteur) : rendre explicite ce que la conversion implicite faisait —
        l'utilisateur français doit continuer à voir « 5 000 », zéro changement
        observable. **`char.ToUpperInvariant`** pour le CA1304 (VocabularyService,
        majuscule initiale du remplacement) : traitement de texte DÉTERMINISTE
        (§9.6), ne doit pas dépendre de la machine (piège du « i » turc). `using
        System.Globalization;` ajouté par fichier plutôt que qualification en dur
        (plusieurs références/fichier → lecture la plus simple ; précédent
        `FuzzyVocabularyService`) — déviation notée en DECISIONS T37.
        2 tests `CultureInvariantTests` discriminants prouvés (culture forcée
        th-TH ⇒ année bouddhiste 2569 ; tr-TR ⇒ « İ » pointé) : reverts ⇒ rouges
        exacts, restaurés. Build 0 CA1305/CA1304 (54→~25 restants = L2c), 355/355.
  - [x] L2c — le reste traité au cas par cas (fixer, ou supprimer avec
        justification), tous par changement PRÉSERVANT le comportement.
        **CA1859 ×8** (type de retour concret) : `Brush`/`ImageSource`/`Geometry`/
        `UIElement` → `ImageBrush`/`LinearGradientBrush`/`WriteableBitmap`/
        `StreamGeometry`/`Grid` sur des helpers privés qui ne renvoyaient déjà que
        ce type (AuraLayer, ConicWheel, GlassSurface ×3, GlassTheme, Squircle,
        SettingsWindow.Actions). **CA1806 ×8** : discard `_ =` sur les P/Invoke dont
        le résultat est délibérément ignoré (`SendInput`, `DwmSetWindowAttribute` ×2,
        `DwmFlush`, `SetStretchBltMode`, `ReleaseDC` — BackdropSampler ×3,
        SelectionCapture, TextInjector ×2, WindowBackdrop ×2). **CA1725 ×4** :
        paramètre renommé pour matcher la base (`dc`→`drawingContext`,
        `finalSize`→`arrangeSize` — LevelMeter, PowerMeter, SquircleBorder ×2) ; le
        renommage de `SquircleBorder.OnRender` a CASCADÉ sur son override
        `GlassSurface.OnRender` (site ×5 non prévu par l'audit, corrigé). **CA1838 ×2** :
        `StringBuilder`→`[Out] char[]` sur `GetKeyNameText`/`GetClassName` (fix
        RECOMMANDÉ par CA1838, longueur écrite = même résultat), + 3 appelants
        (l'audit comptait 2 sites, un 3ᵉ appelant `GetClassName` — `IsConsoleWindow`
        — a suivi). **CA1822 ×2** : `McpPipeServer.CreateSecuredServerStream` privée →
        `static` (zéro ripple) ; `TextInjector.CopyToClipboard` PUBLIQUE appelée sur
        `_injector` en 4 sites → `[SuppressMessage]` justifié (static rippendrait 4
        sites pour un gain nul, elle démarre un thread STA). **CA1826 ×1** :
        `_agentServers.FirstOrDefault()` → indexeur (`IReadOnlyList`).
        Tour SANS-TEST assumé (précédents L2a/K1/K2 : tous les fixes sont
        behavior-preserving, aucun n'a de comportement d'exécution observable qu'un
        test pur pourrait discriminer ; P/Invoke non testable) → garde = build
        VoxLocal.csproj **0 avertissement** (CA1859/CA1806/CA1725/CA1838/CA1822/CA1826
        tous à 0) + suite **355/355** verte. DECISIONS T38.
- [x] L3 — `TreatWarningsAsErrors=true` ; spec §2.3 + entrée Annexe D.
      (`Directory.Build.props` pose `TreatWarningsAsErrors=true` (verrou final, les
      54 sites du §2-H1 traités en L2). Amende spec : encadré « Correction v1.2
      (audit 29/07, H1) » au §2.3 synthétisant la chaîne d'hygiène du lot L (sln/
      global.json/Directory.Build.props/.editorconfig + les 54 sites + le verrou) ;
      Annexe D **152**. TWAE **scopé à la production** : la compilation sous TWAE a
      révélé 22 sites de STYLE hors CA1707 dans le projet de tests (CA1861 ×12,
      CA1310 ×4, CA1816 ×4, CA1305 ×2 — idiomes xUnit, hors des 54 sites produit),
      non prévus par le heads-up L1. Réécrire du code de test non livré = hors
      périmètre (règle 4) → `Tests/VoxLocal.Tests.csproj` pose
      `TreatWarningsAsErrors=false` + `NoWarn CA1707` (convention permanente) ; la
      dette de style restante est laissée visible et signalée dans BUGS. Tour
      SANS-TEST assumé (prop de build sans comportement d'exécution ; précédents
      L1/L2a/L2c) : garde = build production **0 avertissement sous TWAE** + preuve
      que TWAE mord (les CA du projet de tests SONT devenues des erreurs avant
      l'opt-out) + suite **355/355**. DECISIONS T39. **LOT L TERMINÉ** (L1→L3).)

## Lot M — la barrière, version honnête (S5)

- [x] M1 — Spec : §7.14.4 (règle 6 complétée), §7.14.7 + entrée Annexe D.
      (Étape spec du lot M « la barrière honnête » (S5). §7.14.4 : règle 6 COMPLÉTÉE
      « ce qu'elle ne peut pas empêcher, et quand » — (a) *a posteriori* ⇒ effet
      potentiellement acquis, message honnête « un outil inattendu a été appelé — le
      résultat est écarté ; l'opération a pu avoir lieu » quand c'est la garde
      d'invocation (règle 6) qui déclenche, distinct du reçu `init` (règle 5) qui garde
      « annulée » ; (b) trou de découverte RÉTRÉCI par la règle 2 bis quand un cache
      existe, mais STRUCTUREL sinon — on ne clôt pas une allowlist dont l'objet est
      d'apprendre les noms. Encadré « Correction v1.7 (audit du 29/07/2026, S5) » posé
      (era v1.7 = celle de la section §7.14, précédent B1/C5). §7.14.7 : pièges **16**
      (message nomme le contrôle) + **17** (découverte = seul endroit où 2 bis ne ferme
      pas tout). Entrée **Annexe D 153** (§6 disait 152, CADUC — pris par L3 ; dernier
      réel 152, prochain libre 153). Spec seulement, aucune ligne de code — le code =
      M2. Version d'encadré alignée sur l'era de la section, pas du document.)
- [x] M2 — Message post-mortem exact (garde d'invocation seulement — le reçu
      `init` garde son libellé) ; découverte durcie (refus nominal des outils
      d'écriture déjà en cache ; ne JAMAIS refuser le serveur cible — Annexe
      D 93) ; `ActionsBarrierTests` verts + tests neufs. Aucun appel réel au
      CLI.
      (**(a) message** : `StreamResult` gagne le discriminant `BlockOrigin
      {None,Receipt,Invocation}` posé par `ReadStream` (reçu `init` règle 5 →
      `Receipt`, garde d'invocation règle 6 → `Invocation`) ; `RunAsync` rend le
      libellé via la fonction pure `BlockedMessage(origin)` — règle 6 (a
      posteriori) « Un outil inattendu a été appelé — le résultat est écarté ;
      l'opération a pu avoir lieu », règle 5 (préventif) garde « annulée »
      (§7.14.7 piège 16). **(b) découverte durcie** : `DiscoverToolsAsync` passe
      `KnownMcpTools` = les écritures DÉJÀ connues de la cible (fonction pure
      `CachedWriteTools(servers, server)`) → `BuildInvocation` INCHANGÉ les refuse
      nommément, JAMAIS le serveur cible (exempté par `DiscoveryServer`, Annexe
      D 93). **Régression évitée** : le refus nominal masque l'outil de ToolSearch
      (Annexe D 95) et l'appelant remplace le cache par ce que rend la découverte
      en élaguant les droits sur les noms rendus → sans garde, chaque redécouverte
      effacerait le droit d'écriture (rouvrant la panne D93) ; d'où la 2ᵉ fonction
      pure `PreserveKnownWrites(discovered, cachedWrites)` (additive, dédupliquée)
      qui réinjecte les écritures connues dans le résultat rendu. 3 tests neufs
      `ActionsBarrierTests` (aucun CLI), discrimination CS0117 sur les 4 symboles
      neufs + logique. `BuildInvocation` non touché → les 22 tests existants verts.
      M2 = code seul (spec en M1) → aucune amende spec, aucun numéro consommé.
      build 0 avertissement, tests 358/358. **LOT M TERMINÉ** (M1→M2). §7.14.4,
      §7.14.7, Annexe D 153.)
