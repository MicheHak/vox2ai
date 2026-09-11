# Journal de bord — campagne « audit Astra »

> Une entrée par tour, écrite par l'agent au moment du commit : ce qu'il a
> fait, le résultat des tests, les décisions d'interprétation prises faute de
> pouvoir poser une question. C'est ce que lit le tour suivant, qui n'a aucune
> mémoire — et qui paie CHAQUE caractère de ce fichier en contexte.
> **Une entrée = 300 caractères au plus** ; le détail complet vit dans le
> message de commit. Au-delà de 15 entrées détaillées, résumer les plus
> anciennes en une ligne chacune (le volume compte, pas le nombre de lignes).

<!-- Format : - **[T1]** description — tests : n/n verts — note éventuelle -->
- **[S1]** `docs/SPEC.md` seul : §5.6.1 neuf (identifiant de session immuable + dégradation worker natif lent, décision 2), révisions §7.14.5 (écriture MCP indisponible) et §7.14.9 (3 états + rejeu AST-03, lu comme contrat du lot B). Annexe D **180**. Tests 856/856.
- **[S2]** `docs/SPEC.md` seul : §8.7 neuf (injection async, presse-papiers sérialisé), §2.5 (tube borné au retour, drainage retiré), §7.18.4.1/.2 neufs (HTTPS + plafond 4 MiB), §9.7/§10.1 (persistance explicite, réparation nœud par nœud), §12.5 (état de MAJ). Annexe D **181**. Tests 856/856.
- **[A1]** AST-01 fermeture immédiate : abonnement `SessionEnded` déplacé DANS l'opération dispatcher (après refus Busy, avant `TryStart`), désabonnement sur le fil du dispatcher si le démarrage échoue, garde `ct` avant le micro. Coupure `IDictationSession` pour piloter la course. Tests 861/861 (+5, 3 discriminants vérifiés rouges sans le correctif). Pas d'Annexe D.
- **[A2]** AST-01 durable : identifiant immuable réservé en tête de `TryStart`, porté par `SessionResult` ; le courtier ne retient que SON identifiant et cible ses annulations (`CancelSession`). Tests 865/865 (+4, 2 rouges sans le correctif). Annexe D : aucune (contrats en [S1]).
- **[A3]** AST-05 : `SessionContext` (tampon, segments, arrêt, chaîne, fil) créé par `TryStart` et capturé par les workers ; `DecodePartialInto`/`DecodeSegmentInto`/`CanRecycleAudio`, coupure `ISpeechDecoder` (décodeur piloté). Tests 877/877 (+12, 2 rouges gardes ôtées). Annexe D : aucune ([S1]).
- **[A4]** AST-05 dégradation : workers comptés par le contexte (`EnterWorker`/`LeaveWorker`, rappel `OnWorkersDrained`), `RefuseNewSession` bloque une dictée tant qu'un worker est en vol, texte non drainé déclaré `Partial`, annulation portée par le contexte. Tests 886/886 (+9, 2 rouges sans le comptage). Annexe D : aucune ([S1]).
- **[B1]** AST-06 : `AgentToolCall(Id, Name, Args, ToolOutcome)` a trois etats sans defaut optimiste ; rattachement par identifiant exact, doublons et hors ordre traites ; terminal CLI + code de sortie via `TerminalStatus` (pure) ; statut `ToolUnknown` jusqu a la bulle. Tests 911/911 (+25, 5 rouges sans le correctif). Annexe D : aucune (contrat en [S1] 180).
- **[B1 · retouche d'examen]** Le verdict d'outil ne visait que les runs `IsOk` : un CLI mal termine APRES un outil reussi reoffrait « Executer ». `NeedsOutcomeVerdict` (pure) + `FinalVerdict`, statut `Ok` gardant le message CLI, bulle sur `ClosesProposal`. SPEC §7.14.9 contrat 5 precise. 917/917 (+6, 3 rouges sans).
- **[B1 · retouche d'examen 2]** Un verdict de cloture pouvait porter `Text` vide : la bulle gardait alors le texte de la PROPOSITION (« RIEN N'EST ENCORE FAIT ») sous le bandeau « ACTION EXECUTEE ». `WithClosingReport` (pure) dans `FinalVerdict`. SPEC §7.14.9 contrat 8, Annexe D **182**. 922/922 (+5, 3 rouges sans).
- **[B2]** AST-03 : `IsRetryableFailure` SUPPRIME, remplace par `Evidence` (4 etats) + `IsResumeMissing` (recu `init` releve) ; `ExecuteCoreAsync` (lanceur injecte = vrai chemin) ; timeout apres depart ⇒ `ToolUnknown`. Interpretation : annulation utilisateur et refus de securite gardent la proposition ouverte. 934/934 (+12, 7 rouges sans). Annexe D : aucune ([S1] 180).
- **[B2 · retouche d'examen]** La moitie « redemarrage » du test ne pouvait pas echouer (`apres` n'etait branche sur rien). Le service NEUF execute desormais reellement la meme proposition, lanceur a UNE reponse : un depart de plus jette. Discriminance prouvee par mutation (residu qui rejoue => rouge). 934/934.
- **[B3]** AST-02 : ecriture MCP INDISPONIBLE. `ClassifyTool` (pure, le plus restrictif gagne), `RefuseToolProposal`, `DenyExecution`, `HasUsableTools`, `McpWriteAvailable` ; catalogue d'ecriture retire du prompt 1, barriere AVANT tout depart dans `ExecuteAsync` (lanceur injecte), cran Ecriture grise. SPEC §9.9 notee. 945/945 (+11, 3 rouges sans la barriere). Annexe D : aucune ([S1] 180).
