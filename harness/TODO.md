# TODO — campagne « mémoire-perf »

> Une ligne-case = une tâche = un tour. L'ORDRE est contractuel : il encode les
> dépendances. L'agent coche, ajoute des sous-tâches, mais ne supprime jamais
> une ligne (la boucle s'arrête en code 4 si le compte baisse).
> **Une case se coche TELLE QUELLE** : jamais de bilan ajouté dans la case —
> le compte rendu va dans `PROGRESS.md` et le message de commit. Chaque tour
> futur relit ce fichier : le garder maigre.
>
> Document de référence : `docs/PLAN-25-AUDIT-MEMOIRE-PERF.md` — lire le
> constat (§3.x) cité par la tâche avant d'écrire quoi que ce soit ; le §2 du
> plan liste ce qui est SAIN et ne doit PAS être « corrigé ».
>
> ⚠ Une tâche ne laisse **jamais la suite rouge** derrière elle : la preuve (le
> test qui échoue) et le correctif qui la verdit tiennent dans la MÊME tâche.

## Lot A — cycle de vie natif et COM (PLAN-25 §3.1, §3.2, §3.3, §3.7)

- [x] **[A1]** Documenter dans `docs/SPEC.md` la fermeture de la course §C1 au
      démontage (PLAN-25 §3.2) : encadré « Correction (plan 25, 27/08/2026) »
      au paragraphe qui porte l'invariant §C1 (celui d'Annexe D 144) — la
      référence au recognizer se lit désormais SOUS son verrou de décodage —
      plus une entrée d'Annexe D au prochain numéro réellement libre (vérifier
      DANS l'Annexe D). Tour de documentation : preuve = suite verte inchangée.
- [x] **[A2]** `Core/SpeechEngine.cs` : dans `DecodeFinal` et `DecodePartial`,
      lire `_finalRecognizer`/`_partialRecognizer` SOUS `_finalGate`/
      `_partialGate` (champ null sous verrou ⇒ même comportement observable
      qu'aujourd'hui : exception « Moteur non chargé » / retour null). Étendre
      `Tests/DisposeSafetyTests.cs` sur son motif existant : un `Dispose()`
      concurrent d'un décodage se termine proprement, sans AV ni blocage.
      PLAN-25 §3.2.
- [x] **[A3]** `Core/AudioCapture.cs` : si `Start()` échoue après la création
      du `WasapiCapture` (`StartRecording` peut jeter), détacher
      `DataAvailable`/`RecordingStopped`, disposer la capture, remettre
      `_buffered`/`_pipeline` à null, puis relancer l'exception. PLAN-25 §3.3.
      Pas de test unitaire possible sans micro réel (la suite n'ouvre jamais le
      micro) : preuve = compilation 0 avertissement + suite verte ; signal
      SANS-TEST attendu (relecture humaine posée dans `BUGS.md`).
- [x] **[A4]** `Core/AudioDeviceManager.cs` + `Core/AudioCapture.cs` : disposer
      les `MMDevice` non retenus — dans `EnumerateCaptureDevices` (chaque
      élément énuméré ET l'endpoint par défaut interrogé pour son seul ID),
      dans `GetDeviceById` (wrapper d'un périphérique non actif), dans
      `Resolve` étape 3 (périphériques énumérés non choisis) — et, dans
      `AudioCapture.Stop()`, disposer le périphérique de la capture APRÈS
      `capture.Dispose()`, jamais avant. Contrat vérifié (PLAN-25 §3.1) :
      `MMDevice` est IDisposable en NAudio 2.2.1, `MMDeviceCollection` non.
      Matériel réel requis pour tester : preuve = suite verte ; SANS-TEST
      attendu.
- [x] **[A5]** `UI/NoteBubbleWindow.xaml.cs` (+ partiels) : arrêter
      explicitement `_stageClock`, `_restTimer` et `_actionsTimer` dans
      `OnClosed` (PLAN-25 §3.7). Test STA sur le motif de
      `Tests/NoteBubbleRestTests.cs` (InternalsVisibleTo) : après `Close()`,
      aucun de ces timers n'est `IsEnabled`.

## Lot E — bornes de volume et rétentions conditionnelles (PLAN-25 §3.4, §3.6.2, §3.7)

- [x] **[E1]** Documenter dans `docs/SPEC.md` les bornes de volume (PLAN-25
      §3.4 ; constantes gelées par l'encadré « Décisions du 27/08/2026 » en
      tête du plan) : ligne du pipe MCP ≤ 64 Ko et délai d'inactivité de
      lecture de 10 s (section du serveur pipe, lot 14) ; sortie du CLI
      d'actions plafonnée à 16 Mo cumulés ⇒ échec explicite de l'action
      (§7.14). Encadrés + entrées d'Annexe D (numéros libres vérifiés sur
      place). Tour de documentation : preuve = suite verte inchangée.
- [x] **[E2]** `Services/McpPipeServer.cs` : borner `ReadLineRawAsync` — 64 Ko
      max par ligne, délai d'inactivité de 10 s par lecture (dépassement de
      l'un ou l'autre ⇒ retour null, connexion fermée sans réponse), et lecture
      par blocs plutôt qu'octet à octet. Extraire l'accumulation en fonction
      interne testable sur `MemoryStream` : ligne nominale intacte ; > 64 Ko
      sans `\n` ⇒ null ; `\r` toujours filtré. PLAN-25 §3.4 point 1.
- [x] **[E3]** `Services/ClaudeCodeAgent.cs` : remplacer les deux
      `ReadToEndAsync` (stdout/stderr) par une lecture bornée à 16 Mo cumulés ;
      dépassement ⇒ arbre tué (`TryKillTree`) + résultat d'erreur explicite
      « sortie de l'agent trop volumineuse », jamais d'exception non gérée.
      Extraire la lecture bornée en fonction interne testable sur
      `MemoryStream` (nominal intact ; dépassement détecté). PLAN-25 §3.4
      point 2.
- [x] **[E4]** `Core/SpeechEngine.cs` : dans le `catch` de `Load`, disposer
      SOUS leurs verrous les instances déjà créées (`_finalRecognizer`,
      `_partialRecognizer`) et les remettre à null ; par sûreté structurelle,
      faire de même à l'ENTRÉE de `Load`. PLAN-25 §3.6.2. Pas de test sans
      modèle réel : preuve = suite verte ; SANS-TEST attendu.
- [x] **[E5]** `Services/HistoryService.cs` + `Services/FavoritesService.cs` :
      appliquer les plafonds AU CHARGEMENT — fonction pure interne partagée ou
      dupliquée (p. ex. `CapLoaded(liste, max)`) appelée par chaque `Load()`
      après désérialisation, qui conserve les `max` PREMIÈRES entrées de
      l'ordre du fichier (historique : plus récentes d'abord, borne
      `History.MaxEntries` ; favoris : ordre d'épinglage, borne `MaxEntries`).
      Tests PURS de la fonction : liste > max ⇒ tronquée en tête ; ≤ max ⇒
      intacte. PLAN-25 §3.7.
