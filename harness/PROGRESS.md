# Journal de bord — une ligne par tour (la plus récente en haut)

> Format : `T<n> · <tâche> · <fait> · tests <x>/<y> · Annexe D <n° pris ou —>`
> Au-delà de 40 lignes : résumer les plus anciennes en un paragraphe.

T5 · B2 (C7, code) · `Logger.Enqueue` : garde `if (_queue.IsAddingCompleted) return;` avant la construction de la ligne + `try/catch (InvalidOperationException)` autour de `TryAdd` pour la course résiduelle (`CompleteAdding` entre le test et l'ajout) — « dégrader, jamais mourir » (§10.3) vaut aussi à la fermeture. Test `JournaliserApresDisposeNeLevePas` : Dispose puis Info/Warn/Error, `Record.Exception` == null. Prouvé discriminant — sans la garde, le test échoue sur `InvalidOperationException: collection marked as complete` (revert temporaire joué). Spec §10.3 déjà amendée en B1, Annexe D 144 couvre déjà C7 → code seul · tests **278/278** · Annexe D — (aucun numéro pris)

T4 · B1 (spec lot B) · encadrés de correction 29/07 dans les trois sections amendées — C3 au §12.5 (« appliquée à la fermeture » couvre l'arrêt de Windows via `TeardownOnce`+`SessionEnding`), C7 au §10.3 (journaliser après `Dispose` ne tue plus la fin de session ; « dégrader, pas mourir » à la fermeture), C5 au §7.14.4 (backstop = filet de sortie : arbre de processus tué sur annulation/arrêt, registre vidé par `TeardownOnce`) + entrée **Annexe D 144** synthétisant C1/C2/C3/C5/C7 + `_flashTimer` · tests — (spec seulement, aucune ligne de code touchée — dernier vert 277/277 au T3) · Annexe D **144** (⚠ §6 disait 142 ; 141/142/143 déjà pris — prochain libre = 145)

T3 · A3 (P1, code) · reprise d'un chantier ouvert (arbre sale, marqueur `// DISCRIMINATION TEMPORAIRE` laissé par le tour coupé) : `UpdateRestMotion(energy)` n'était branché QUE sur la surcharge palette de `SetAura`, pas sur la surcharge simple qu'empruntent `SetLiving`/survol → gel jamais armé. Prouvé discriminant : test rouge avant (assertion « geler l'horloge du verre »), vert après avoir décommenté l'appel · tests **277/277** · Annexe D — (couvert par 143, A3 = étape code sans amende spec)

T2 · A2 (P2, code) · `StartPulse()` déplacé APRÈS la garde `!AllowMotion` dans `GlassSurface.SetAura` + sonde interne `IsPulseRunning` ; 2 tests dont un témoin (mouvement réduit forcé par réflexion sur le setter privé, cf. `DECISIONS.md`) · tests **275/275** · Annexe D — (couvert par 143) · ⚠ **tour coupé par le plafond interne AVANT le commit** : travail sauvé et vérifié hors boucle (`--rescue`), tâche à relire par un humain — et cochée seulement après coup

T1 · A1 (spec lot A) · encadré de correction §7.11.3 (D116 levée, P1+P2) + note §7.10.1 + Annexe D 143 · tests 273/273 · Annexe D **143** (⚠ §6 disait 141, mais 141/142 déjà consommés par les commits auto-update/PDB — prochain libre = 144)
