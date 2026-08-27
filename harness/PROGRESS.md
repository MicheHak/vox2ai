# Journal de bord — campagne « mémoire-perf »

> Une entrée par tour, écrite par l'agent au moment du commit : ce qu'il a
> fait, le résultat des tests, les décisions d'interprétation prises faute de
> pouvoir poser une question. C'est ce que lit le tour suivant, qui n'a aucune
> mémoire — et qui paie CHAQUE caractère de ce fichier en contexte.
> **Une entrée = 300 caractères au plus** ; le détail complet vit dans le
> message de commit. Au-delà de 15 entrées détaillées, résumer les plus
> anciennes en une ligne chacune (le volume compte, pas le nombre de lignes).

<!-- Format : - **[A1]** description — tests : n/n verts — note éventuelle -->

- **[A1]** `docs/SPEC.md` : encadré « Correction (plan 25, 27/08/2026) » en fin de §5.6 (recognizer lu SOUS son verrou) + Annexe D **159** (dernier pris : 158). Doc seule — tests 440/440, 0 avertissement. §C1 n'est porté par aucun § du corps : §5.6 retenu, il institue les verrous.
- **[A2]** `SpeechEngine` : `DecodeFinal`/`DecodePartial` lisent le recognizer SOUS `_finalGate`/`_partialGate` (§5.6, Annexe D 159 prise en [A1]) ; commentaire de `Dispose` remis à jour. 2 tests dans `DisposeSafetyTests`, rouges sans le correctif — 442/442, 0 avertissement.
- **[A3]** `AudioCapture.Start` : try/catch autour du câblage — sur échec après création du `WasapiCapture`, handlers détachés, capture disposée, `_buffered`/`_pipeline` à null, exception relancée (plan 25 §3.3). SANS-TEST assumé (`MMDevice` non falsifiable) — 442/442, 0 avertissement.
- **[A4]** `MMDevice` non retenus disposés (énumération, endpoint par défaut, `GetDeviceById` non actif, `Resolve` étape 3) ; `AudioCapture` prend possession du périphérique, libéré APRÈS `capture.Dispose()` dans `Stop()` et dans le nettoyage d'un `Start()` raté (lecture retenue de la possession). SANS-TEST — 442/442, 0 avertissement.
- **[A5]** `OnClosed` de la bulle arrête `_stageClock`, `_restTimer` et `_actionsTimer` (plan 25 §3.7) — ils ne s'arrêtaient qu'à leur tick (≤ 1,1 s). Test STA `LaFermetureArreteLesTroisMinuteriesDeLaBulle` (rouge sans le correctif) — 443/443, 0 avertissement. Pas d'Annexe D (durcissement, aucun § contredit).
- **[E1]** `docs/SPEC.md` : encadré « Correction (plan 25) » en fin de §2.5 (tube MCP : ligne ≤ 64 Ko, inactivité 10 s ⇒ null + fermeture sans réponse) et en fin de §7.14.4 (sortie CLI ≤ 16 Mo cumulés ⇒ arbre tué + échec explicite). Annexe D **160** et **161** (dernier pris : 159). Aucune section « serveur pipe » n'existait : §2.5 retenu, seul § décrivant le pont. Doc seule — 443/443, 0 avertissement.
- **[E2]** `McpPipeServer.ReadLineRawAsync` : lecture PAR BLOCS (4 Ko) bornée à 64 Ko/ligne et 10 s d'inactivité (jeton lié ré-armé) ⇒ null, connexion fermée sans réponse ; `internal` + délai en paramètre pour le test. 6 tests (`McpPipeLineTests`), 2 rouges sur code saboté — 449/449, 0 avertissement.

- **[E3]** `ClaudeCodeAgent` : `ReadBoundedAsync` + `OutputBudget` PARTAGÉ stdout/stderr, 16 Mo cumulés (§7.14.4, Annexe D 161 prise en [E1]) ⇒ arbre tué, échec `Unreadable` « Sortie de l'agent trop volumineuse ». Lectures attendues AVANT `WaitForExit`. 5 tests, 2 rouges sur sabotage — 454/454.
- **[E4]** `SpeechEngine.Load` : libération des natifs (helper `LibererReconnaisseurs`, SOUS les verrous) à l'ENTRÉE et dans le `catch` — plus de rétention ~600-700 Mo quand le partiel échoue après le final ; `IsLoaded` remis à faux aux deux endroits. SANS-TEST assumé (Validate() lit un chemin fixe : un Load réel chargerait le modèle) — 454/454, 0 avertissement.

- **[E5]** `CapLoaded(liste, max)` PURE dans `HistoryService` et `FavoritesService`, appelée par chaque `Load()` après désérialisation. Troncature en mémoire seule : fichier réécrit au prochain Add/Pin. 5 tests, 3 rouges sur sabotage — 459/459. Pas d'Annexe D (conforme au §10.2).
