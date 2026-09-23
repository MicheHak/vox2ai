# Plan de correction — Audit Astra du 08/09/2026

> **Statut : PLAN À EXÉCUTER. Aucun correctif de production livré par cet audit.**
> Demande : transmettre à l'agent suivant les 14 problèmes de l'audit, leurs preuves,
> les pièges d'implémentation et les validations nécessaires pour les corriger.
> Base examinée : commit `919e9f452043993697e60ba36e89be78b16463f9`, produit `1.2.0`.
> Les numéros AST-01 à AST-14 correspondent exactement aux 14 points du compte rendu.

## 1. Lire ceci avant de commencer

### 1.1 Portée, niveau de preuve et autorisation

Ce document est autoportant. Il ne suppose pas l'accès à la conversation d'audit.
Il couvre le cœur de session, les actions via Claude Code, les pipes MCP, l'injection,
le téléchargement des modèles, la persistance et la distribution.

- Les chemins de code décrits ont été lus dans la version indiquée. Les scénarios de
  concurrence sont établis par analyse des entrelacements, **pas reproduits au micro**.
- AST-13 combine un chemin de code toujours présent avec une panne distante documentée
  antérieurement. L'état actuel de l'hébergement doit être vérifié avant de le modifier.
- Les extraits C# ci-dessous expriment des contrats à implémenter. Un nom tel que
  `SessionContext`, `ExecutionEvidence` ou `TrySave` n'est pas une API existante garantie.
  Ne pas coller un extrait en supposant que les types auxiliaires existent déjà.
- La demande ayant produit ce fichier était de **créer le plan**, pas de publier une
  release, créer un hébergement ou exécuter des écritures chez un tiers. L'agent qui
  exécutera le plan devra suivre l'autorisation de sa propre session.
- Ne pas provoquer une vraie création de ticket, un envoi ou une suppression pour un
  test unitaire. Les transports externes doivent être remplacés par des doubles.
- Les fonctionnalités IA/MCP sont optionnelles : « bloquant » désigne la release avec
  la fonctionnalité concernée disponible. Une distribution qui la désactive réellement
  peut réduire son périmètre, mais le constat reste ouvert.

### 1.2 Documents à lire, par besoin

1. [CLAUDE.md](../CLAUDE.md) : architecture et pièges du dépôt.
2. [SPEC.md](SPEC.md) : normative ; les changements de contrat doivent y être décrits
   **avant** l'implémentation, puis journalisés en Annexe D.
3. [Audit du 02/09](AUDIT-2026-09-02-MEMOIRE-PERF.md) : recoupements, surtout les courses
   de session. Ne pas importer ses numéros de lignes comme s'ils étaient à jour.
4. [Plan 25](PLAN-25-AUDIT-MEMOIRE-PERF.md) : mémoire, workers, bornes déjà mises en place.
5. [Plan 23](PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md) et [plan auto-update](PLAN-AUTOUPDATE.md) :
   contraintes de distribution et migration.

Ce plan **ne ratifie pas** toutes les conclusions des anciens audits. Certains défauts
qu'ils décrivent ont déjà été corrigés. Rechercher les symboles, relire le code courant,
et ne pas refaire les correctifs livrés.

### 1.3 Invariants à conserver

- Micro et audio de dictée locaux ; aucun audio microphone écrit sur disque.
- Journaux sans transcription, prompt, image, valeur d'argument MCP ou clé API.
- Clés DPAPI séparées par prestataire ; ne pas contourner DPAPI pour verdir les tests.
- Correction automatique : échec réseau => texte original disponible ; pas de spam UI.
- WASAPI : ne jamais appeler `StopRecording` depuis son callback audio.
- Sherpa : pas de décodages concurrents sur le même recognizer ; pas de `Dispose` natif
  pendant son utilisation. Un timeout d'attente n'annule pas une opération native.
- WPF : seul le dispatcher manipule les contrôles ; presse-papiers sur STA.
- Retouche de sélection : si la cible n'est plus au premier plan, remise en bulle.
  La dictée ordinaire a une autre politique de réactivation : ne pas les confondre.
- Les corrections renforçant le consentement MCP changent le contrat actuel de §7.14.5,
  qui documente aujourd'hui un contrôle a posteriori. Mettre ce contrat à jour explicitement.
- Préserver les bornes existantes (pipe 64 Ko/10 s, sortie CLI bornée, tailles image,
  timeouts par usage, historique plafonné).
- `scripts/*.ps1` et `installer/*.iss` : préserver BOM UTF-8 et CRLF.
- Ne pas confondre version produit `1.2.0` et version du paquet NuGet Velopack `1.2.0`.

## 2. Baseline vérifiée et méthode de travail

### 2.1 Résultats du 08/09

- Le `dotnet` du PATH ne trouvait pas le SDK demandé par `global.json`.
- Le SDK utilisateur fonctionne :
  `C:/Users/miche/AppData/Local/Microsoft/dotnet/dotnet.exe`, SDK `8.0.423`.
- Le premier build Release a échoué car `bin/Release/.../VoxLocal.exe` était utilisé.
  L'application n'a pas été arrêtée : compilation dans un autre dossier.
- Compilation Release réussie avec `BaseOutputPath=bin/Audit/`.
- Suite exécutée : **856 tests, 839 réussites, 17 échecs, 0 ignoré**. Une seconde
  exécution avec TRX a donné les mêmes totaux.
- Les échecs portent sur `CredentialStoreTests`, `AiAvailabilityTests`,
  `AiPowerTests`, `OpenAiCompatProviderTests` et `SpeechAnswerTests`, aux assertions
  de stockage/disponibilité des clés ou à leurs conséquences.
- Un appel indépendant à `ProtectedData.Protect` échoue avec
  `CryptographicException` dans le contexte Windows de l'audit ; le message indique
  qu'un profil utilisateur non chargé peut provoquer cette erreur.
  **Ne pas conclure que 17 régressions produit ont été démontrées.** Rejouer sous un
  profil Windows normal pour obtenir une baseline verte et analyser tout échec restant.
- Aucune recette matérielle micro/haut-parleur/hook ni mise à jour réelle exécutée.

Artefacts locaux, s'ils ont été conservés :

- `Tests/TestResults/Audit/audit.trx` ;
- `Tests/audit-test-output.log` ;
- `bin/Audit/` et `Tests/bin/Audit/`.

Le TRX n'est pas nécessairement versionné et ne voyagera donc pas avec le clone.
`Tests/TestResults/` apparaissait non suivi après l'audit : ne pas le commiter avec les
correctifs par un `git add -A` aveugle. Ne pas supprimer des résultats appartenant à
une autre session. Les compteurs ci-dessus suffisent à conserver la baseline historique.

### 2.2 Commandes de reprise

Depuis la racine, en PowerShell :

```powershell
$auditDotnet = 'C:/Users/miche/AppData/Local/Microsoft/dotnet/dotnet.exe'
& $auditDotnet test Tests/VoxLocal.Tests.csproj -c Release --no-restore `
  -p:BaseOutputPath=bin/Audit/ --verbosity minimal `
  --logger 'trx;LogFileName=astra-baseline.trx' `
  --results-directory Tests/TestResults/Astra
```

Adapter le chemin SDK sur une autre machine. `--no-restore` suppose que les dépendances
ont été restaurées ; sur un clone neuf, commencer par la restauration habituelle.
Pour cibler un lot, ajouter `--filter 'FullyQualifiedName~NomDesTests'`.
Pour rejouer le binaire tout juste compilé, `--no-build` est possible ; après un changement
source, ne pas l'utiliser comme preuve de validation.

Git peut refuser le dépôt pour ownership différent dans le bac à sable. Employer au
besoin une exception limitée à la commande, sans modifier la configuration globale :

```powershell
git -c safe.directory=C:/Users/miche/Desktop/SpeachToText status --short
```

### 2.3 Discipline de correction

Pour chaque AST : relire les méthodes => test révélant le défaut => modification de
spec si contrat changé => correctif => tests ciblés => journal de preuve dans §7.
Créer une petite frontière injectable là où nécessaire ; ne pas refondre tout le DI
ou utiliser une simulation qui ne passe jamais dans le vrai orchestrateur.

Les tests de concurrence doivent utiliser des barrières/TCS contrôlés et des échéances
de sécurité. Ne pas attendre réellement 30 secondes, ni compter sur une course gagnée
« une fois sur cent ». Les tests d'effets doivent compter les appels du faux transport.

## 3. Registre et ordre de traitement

| ID | Gravité | Problème | Lot |
| --- | --- | --- | --- |
| AST-01 | Bloquant | Une dictée humaine peut résoudre une demande MCP | A |
| AST-02 | Bloquant | Arguments/nombre d'écritures non imposés avant l'effet | B |
| AST-03 | Bloquant | Rejeu d'une écriture au résultat indéterminé | B |
| AST-04 | Bloquant migration | Désinstallateur Inno supprime la racine Velopack | C |
| AST-05 | Majeur | Travailleurs audio survivant à leur session | A |
| AST-06 | Majeur | Absence de résultat assimilée à un succès d'outil | B |
| AST-07 | Majeur | Thread UI/hooks bloqué par l'injection synchrone | D |
| AST-08 | Majeur | Réponse pipe non bornée / drainage bloquant | E |
| AST-09 | Majeur | Modèles : lecture non bornée et installation non transactionnelle | F |
| AST-10 | Majeur | Sauvegarde en échec annoncée réussie | G |
| AST-11 | Majeur | Clé et données envoyées sur HTTP distant | H |
| AST-12 | Majeur | Réponse IA chargée en mémoire sans plafond adapté | H |
| AST-13 | Majeur | Flux de mises à jour documenté inaccessible | C |
| AST-14 | Mineur | Section JSON nulle réinitialisant tous les réglages | G |

**Ordre conseillé :**

1. Lot A : fermer la fuite AST-01 rapidement, puis terminer l'isolation AST-05.
2. Lot B : AST-06 établit les preuves d'exécution ; AST-03 supprime le rejeu ambigu ;
   AST-02 impose la frontière préventive. Définir le contrat B complet avant de coder.
3. Lot C : sécuriser la migration AST-04 avant de faire circuler un installateur ;
   préparer AST-13, puis valider la chaîne de distribution.
4. Lots D/E/H : réactivité UI, disponibilité MCP et bornes du réseau.
5. Lots F/G : installation des modèles et persistance.
6. Recette transversale et fermeture des critères de release (§6).

Cet ordre exprime des dépendances, pas une demande de lancer plusieurs agents.

## 4. Fiches de correction

### AST-01 — La fin d'une dictée humaine peut être capturée par le courtier MCP

**Preuves / navigation**

- `Core/DictationBroker.cs:89-90`, `DictateAsync`, `OnEnded` sans filtre puis abonnement.
- Même méthode, bloc dispatcher vers 101 : `IsActive` est testé seulement ensuite.
- `Core/TranscriptionSession.cs:855`, émission `SessionEnded`, puis nettoyage dans
  `finally`, `IsActive = false` vers 880 et signal `_finalized`.
- Consommateurs : `App.xaml.cs`, `UI/NoteBubbleWindow.*`, `Services/McpPipeServer.cs`.
- Spec concernée : §5, §7.12/§7.14, §7.19, §13.

**Entrelacement précis**

1. H est une dictée manuelle active ; une demande MCP M entre dans `DictateAsync`.
2. M s'abonne à tous les `SessionEnded`, puis attend son tour sur le dispatcher.
3. H publie son résultat : le TCS de M contient maintenant le texte de H.
4. H termine son `finally` et devient inactive.
5. Le dispatcher exécute M, voit la session inactive et lance la nouvelle capture.
6. Le TCS de M étant déjà résolu, son texte humain est remis à l'appelant externe.

**Correction attendue**

- Première fermeture : disponibilité et abonnement dans la même opération dispatcher,
  abonnement après le refus `Busy`, avant le démarrage ; désabonnement garanti si le
  démarrage échoue. Consulter `ct` avant de lancer le micro.
- Correction durable, partagée avec AST-05 : identifiant de session immuable, porté
  par `SessionResult`, connu avant qu'un callback de la session puisse se produire.
  Filtrer `OnEnded` sur cet identifiant, pas sur un booléen global `started`.
- Les callbacks d'annulation postés via `BeginInvoke` doivent aussi viser cet ID.
  Sinon une annulation de M, exécutée tardivement, peut annuler la session suivante.
- Le scope d'ownership doit couvrir succès, timeout, annulation, erreur de démarrage,
  fermeture et réarmement de dictée continue. Annuler un abonnement ne libère pas un
  worker natif encore en cours.

```csharp
// Contrat cible : un ID est réservé avant tout événement du démarrage.
void OnEnded(SessionResult result)
{
    if (result.SessionId == requestedSessionId)
        completion.TrySetResult(result);
}
// Une annulation différée ne touche que cette session.
dispatcher.BeginInvoke(() => sessions.Cancel(requestedSessionId));
```

**Tests d'acceptation**

- [ ] Reproduire l'ordre H finit / M démarre à l'aide d'un dispatcher contrôlé ; M ne
  reçoit jamais H et n'achève son attente qu'avec son propre résultat.
- [ ] H reste active : M rend `Busy`, aucun nouvel abonnement/capture résiduel.
- [ ] Jeton annulé avant passage dispatcher : zéro ouverture du micro.
- [ ] M finit, N démarre, un callback d'annulation de M arrive : N reste active.
- [ ] Échec de `TryStart`, exception et timeout détachent tous les handlers de M.
- [ ] La correction ne casse pas les instructions de retouche utilisant le même broker.

Créer des tests de broker ; `ContinuousDictationTests` et `DisposeSafetyTests` sont
des non-régressions associées, pas une couverture de cette course à eux seuls.

### AST-02 — Le clic de confirmation ne contraint pas l'appel avant l'écriture

**Preuves / navigation**

- `Services/ActionService.cs`, `ExecuteAsync` vers 425-509 : outil ajouté à l'allowlist,
  arguments réinjectés dans le prompt ; le modèle compose encore l'appel final.
- `WithDivergenceNotice` vers 563 : comparaison après exécution, premier succès seulement.
- `Services/ClaudeCodeAgent.cs`, `BuildInvocation`, `ReadStream` : autorisation par nom,
  observation a posteriori, pas de passerelle imposant les arguments.
- `UI/NoteBubbleWindow.Actions.cs` : proposition, confirmation, résultat de l'action.
- Spec : §7.14.4/§7.14.5/§7.14.9, §9.9, §13.

**Défaut / impact**

L'utilisateur confirme l'outil T avec les arguments A. Le modèle peut appeler T avec B,
appeler T deux fois, ou réussir une opération puis une seconde différente. Un avertissement
ultérieur n'annule pas l'effet. L'allowlist ne garantit ni les arguments ni l'unicité.
Le contexte repris contient des données externes pouvant influencer le modèle.

**Décision d'architecture à documenter avant implémentation**

- Solution privilégiée : l'agent ne produit qu'une proposition ; l'application exécute
  l'appel exact via un adaptateur déterministe possédant les connexions nécessaires.
- Alternative : passerelle obligatoire interceptant chaque écriture AVANT l'envoi,
  vérifiant une autorisation éphémère `(outil, arguments, identifiant d'opération)`.
- Ne pas supposer que VoxLocal sait déjà appeler directement les connecteurs Claude
  Code/claude.ai : aujourd'hui leurs connexions appartiennent au CLI. Vérifier la
  faisabilité du transport ou d'un mécanisme de permission préventif officiellement
  documenté pour la version réellement installée. Aucun flag CLI inventé.
- Si aucun contrôle préventif n'est réalisable pour un connecteur, rendre l'écriture
  indisponible avec une explication produit ; ne pas considérer un prompt plus strict
  ou une analyse du flux après coup comme une fermeture du constat.
- Réviser explicitement la décision actuelle « visible, pas impossible » de la spec.

**Contrat à imposer**

1. Proposition immuable avec outil connu/autorisé, arguments présents et objet JSON valide.
2. Refus des noms de propriétés dupliqués dans les arguments : ils ont une sémantique
   ambiguë entre parseurs. Équivalence structurelle documentée, pas comparaison de prose.
3. Snapshot figé correspondant à ce qui est affiché à l'utilisateur, sans relecture de
   réglages modifiables entre confirmation et envoi.
4. Droit consommé atomiquement **avant** transmission ; appels supplémentaires refusés.
5. Contrôle des droits au moment de l'envoi si l'utilisateur les a révoqués entre-temps.
6. Pas de valeurs d'arguments dans les logs. Reçu avec ID et statut, contenu dans l'UI
   seulement lorsqu'il relève déjà de la proposition utilisateur.

```csharp
// Schéma de la barrière ; aucune écriture possible hors de cette passerelle.
if (tool != consent.Tool || !EquivalentStrictJson(args, consent.Arguments))
    return Denied;
if (Interlocked.CompareExchange(ref consumed, 1, 0) != 0)
    return Denied;
return await transport.ExecuteExactAsync(tool, args, ct);
```

**Tests d'acceptation**

- [ ] Arguments modifiés, champ ajouté/retiré, autre outil => compteur transport = 0.
- [ ] Deux appels simultanés valides => un seul atteint le transport.
- [ ] Nouvelle tentative après timeout => pas de nouveau droit implicite (AST-03).
- [ ] Confirmation A puis modification de la proposition => A reste le seul appel permis.
- [ ] Arguments manquants, non objet ou à clés dupliquées => aucune écriture.
- [ ] Plusieurs écritures demandées par le modèle => une seule opération confirmée admise.
- [ ] Révocation du droit après proposition => refus avant effet.

Compléter `ActionsBarrierTests`, `ActionJsonTests`, `ActionOutcomeTests` et les tests
de catalogue. Une fonction pure testée mais non branchée dans le chemin réel ne suffit pas.

### AST-03 — Rejeu automatique après une exécution potentiellement acquise

**Preuves**

- `Services/ActionService.cs:494-507` : `RunAsync`, puis reprise autonome si
  `run.IsRetryableFailure`.
- `Services/ClaudeCodeAgent.cs:54` : cette propriété inclut `TimedOut`, `Unreadable`,
  `Failed` et d'autres états non prouvés « avant exécution ».
- `RunAsync` vers 419-466 : débordement, sortie inexploitable et exceptions rendent
  souvent `AgentRunResult.Fail`, sans conserver les effets déjà possibles.

**Reproduction** : faux serveur qui crée un objet, puis CLI sans résultat terminal ou
timeout. Le deuxième `RunAsync` crée aujourd'hui un deuxième objet.

**Correction**

- Supprimer le rejeu générique de l'appel d'écriture, indépendamment de celui de lecture.
- Séparer le statut d'une conversation et les preuves d'une opération :
  `NotStarted`, `StartedOutcomeUnknown`, `CompletedSucceeded`, `CompletedFailed`.
- Reprise automatique permise seulement sur une preuve précise d'échec de reprise de
  session **avant** le lancement de toute opération. Zéro appel dans un flux tronqué
  n'est pas une preuve de non-exécution.
- Si un serveur supporte une idempotence réelle, conserver le même identifiant pour
  les reprises. Un GUID local ou un journal seul n'impose pas l'idempotence au serveur.
- Sur timeout après départ, garder le droit consommé ; expliquer que le résultat est
  indéterminé, proposer une vérification distante en lecture si possible.
- Tuer le processus arrête la suite locale, pas une requête déjà traitée à distance.

```csharp
return run.Evidence switch
{
    ExecutionEvidence.NotStarted when run.IsResumeMissing =>
        await RetryStandaloneOnceAsync(call, ct),
    ExecutionEvidence.StartedOutcomeUnknown => OutcomeUnknown(run),
    _ => run
};
```

**Tests**

- [ ] Effet réussi puis timeout, EOF, JSON illisible, dépassement volume : un seul effet.
- [ ] Session de reprise réellement absente avant exécution : une reprise autonome au plus.
- [ ] Annulation utilisateur/refus de sécurité : aucun retry.
- [ ] Redémarrage de l'application après résultat inconnu : aucun rejeu automatique.
- [ ] Une vérification du résultat ne fait aucun appel d'écriture supplémentaire.

### AST-04 — Nettoyage Inno destructeur après migration Velopack

**Preuves**

- `installer/VoxLocal.iss:100-112`, `CurUninstallStepChanged` : suppression récursive de
  `{localappdata}\VoxLocal` si l'utilisateur accepte « modèle et paramètres ».
- `Core/SpeechEngine.cs:50-60` : racine Velopack et modèle désormais séparés.
- `scripts/build.ps1`, `scripts/build-velopack.ps1`, `docs/PLAN-AUTOUPDATE.md`.
- Spec : §3.2, §12.

**Correction — deux livrables distincts**

1. Corriger le script source pour supprimer uniquement les dossiers de données réellement
   possédés. L'intitulé du dialogue doit correspondre aux chemins effectivement supprimés.
2. Traiter le parc déjà installé : son vieux désinstallateur embarque encore le code
   dangereux. Ne pas le lancer après installation Velopack pour « nettoyer » l'ancien.

Inventorier en lecture seule les emplacements, versions, entrées de désinstallation,
autostart et raccourcis. Planifier une migration ciblée validée sur une copie/VM, avec
sauvegarde et manifeste des fichiers possédés. Ne pas supprimer une clé de registre
par simple ressemblance de nom, ni une racine partagée. Ne pas réutiliser l'ancienne
recette aveuglément : les anciens documents parlent d'un parc d'un utilisateur à leur date.

```pascal
{ Exemple de ciblage ; valider l'ownership et la politique de conservation. }
LegacyModels := ExpandConstant('{localappdata}\VoxLocal\models');
if DirExists(LegacyModels) then
  DelTree(LegacyModels, True, True, True);
```

**Tests / recette VM**

- [ ] Inno seul ; Velopack seul ; les deux présents ; installation partielle.
- [ ] Accepter puis refuser le nettoyage : le stub et les versions Velopack survivent.
- [ ] Données `%APPDATA%\VoxLocal` et `%LOCALAPPDATA%\VoxLocalData\models` conservées
  conformément au choix réellement affiché.
- [ ] Démarrage Windows et raccourcis visent le bon exécutable après migration.
- [ ] Réexécuter la migration est sans effet destructeur supplémentaire.
- [ ] Rollback documenté et essayé ; anciens désinstallateurs neutralisés/retirés par
  une procédure explicite, pas seulement nouveau `.iss` corrigé.

### AST-05 — Décodages tardifs réutilisant l'état de la session suivante

**Preuves**

- `Core/TranscriptionSession.cs:266-289`, `TryStart` : `_segments.Clear`, nouvelle
  `_decodeChain`, réarmement `_stopRequested` et `_partialLoopStop`.
- `PartialLoop` vers 338-392 : drapeaux communs vérifiés après décodage.
- `QueueSegmentDecode` vers 610 : continuations ajoutant dans `_segments` commun.
- `FinalizeSession:721-746` : `Join(500)` ignoré, référence perdue ; après 30 s,
  `_decodeChain` non terminée mais finalisation poursuivie.
- `Core/SpeechEngine.cs`, `DecodeFinal`, `DecodePartial`, verrous natifs à conserver.
- Spec : §5.5/§5.6, §7.19, §10.2, §13 ; partagé avec AST-01.

**Deux scénarios à couvrir**

1. Un partiel de H dure plus de 500 ms, H finit, N réarme les drapeaux ; H publie un
   aperçu périmé et peut reprendre une boucle. Coût CPU et mélange d'affichage.
2. Un final de H dépasse l'attente de 30 s, la finalisation livre un texte incomplet ;
   si N démarre avant le retour du worker, celui-ci ajoute dans les segments de N.
   Le redécodage intégral peut aussi attendre le verrou final, donc la borne apparente
   de 30 s n'est pas une garantie de latence de finalisation.

**Correction attendue**

- Contexte de session propriétaire de ses buffers, segments, stop et tâches ; capturé
  dans les workers au démarrage et jamais relu via des champs réinitialisés par N.
- Ne pas réutiliser/effacer un buffer pendant qu'un worker le copie. Un ID de session
  empêche une publication, pas une course mémoire sur un tableau partagé.
- Conserver les références aux tâches jusqu'à leur fin ; garantir un nombre borné de
  workers malgré plusieurs démarrages/annulations rapides.
- Décider la dégradation en cas de worker natif lent : conserver la session en
  finalisation, refuser temporairement un nouveau travail sur ce moteur, ou mettre
  l'inférence dans un processus remplaçable. Ne pas ajouter `Thread.Abort`, ni libérer
  un recognizer utilisé. Décrire cette décision dans la spec.
- Séparer signal « résultat disponible » et « ressources de session libérées » si
  nécessaire ; le broker et la dictée continue ne doivent pas les confondre.
- Une récupération de texte partiel doit dire qu'elle est partielle, pas déclarer la
  dictée complète. Les erreurs de segments ne doivent pas devenir un succès trompeur.

```csharp
var context = new SessionContext(id);
context.FinalTask = DecodeSegmentsAsync(context);
// Au retour d'un décodage, ne modifier que context.
if (context.Stop.IsCancellationRequested) return;
PublishPartial(context.Id, partial); // destinataire filtre également l'ID
```

**Tests**

- [ ] Partiel bloqué par TCS, fin H, tentative N, libération H : aucun aperçu H dans N.
- [ ] Final bloqué puis attente expirée : aucun segment H dans N ; statut honnête.
- [ ] 100 cycles contrôlés : nombre de workers et références vivantes revient au niveau initial.
- [ ] Fermeture avec worker en vol : pas de dispose natif concurrent, pas d'accès à un
  événement disposé, pas d'injection tardive après arrêt.
- [ ] Annulation n'injecte aucun texte et ne laisse pas une tâche revenir dans le chemin nominal.
- [ ] Recette continue >55 s et perte de micro : aucune régression de réarmement.

Compléter `ContinuousDictationTests`, `PartialChunkTests`, `DisposeSafetyTests`,
`LohCompactionTests`. Prévoir un décodeur simulé injecté sans charger ONNX.

### AST-06 — Un tool_use sans tool_result est compté comme réussi

**Preuves**

- `Services/ClaudeCodeAgent.cs:41` : `AgentToolCall(..., bool Failed = false)`.
- `ReadStream:660-669` : création de l'appel puis passage à l'échec seulement si
  `tool_result.is_error == true`.
- `RunAsync:443` : un texte terminal non vide suffit au statut `Ok`, sans valider la
  réussite du terminal CLI ni son code de sortie.
- `Services/ActionService.cs`, `VerifyOutcome` : `!Failed` sert de preuve de succès.

**Correction**

Conserver l'ID d'appel, trois états de résultat minimum et le statut terminal CLI.
Un résultat reçu sans `is_error` peut être un succès selon le protocole, mais un résultat
non reçu reste indéterminé. Un succès d'outil suivi d'une erreur CLI doit rester connu
comme effet acquis : ne pas le transformer en « rien n'a eu lieu » (AST-03).
Valider les formes JSON avant `TryGetProperty` et les bornes numériques du terminal.
Gérer les résultats hors ordre et IDs dupliqués de façon explicitement documentée.

```csharp
public enum ToolOutcome { Pending, Succeeded, Failed }
public sealed record AgentToolCall(
    string Id, string Name, string ArgumentsJson,
    ToolOutcome Outcome = ToolOutcome.Pending);
```

**Tests**

- [ ] `tool_use` + texte final, sans `tool_result` => jamais « action exécutée ».
- [ ] Résultat succès associé à l'ID exact => effet reconnu.
- [ ] Résultat erreur => échec de cet appel ; erreur CLI après succès => effet conservé.
- [ ] Résultat d'un autre ID, flux tronqué, terminal en erreur, code sortie non nul.
- [ ] Deux appels dont un pending => pas de conclusion globale masquant l'incertitude.
- [ ] Les tests existants fabriquant `Failed:false` sont migrés vers une preuve de
  résultat explicite, sans simplement recréer le défaut sous un nouveau nom.

Suites : `ClaudeCodeAgentTests`, `ActionOutcomeTests`, `ActionsBarrierTests`,
`AgentOutputBoundsTests`, `AgentProcessLifetimeTests`.

### AST-07 — Injection synchrone sur le fil UI hébergeant les hooks

**Preuves**

- `App.xaml.cs:346-362` : création des hooks sur le fil UI.
- `StartSelectionRewrite:1244`, puis `DeliverSelectionRewrite:1342` et appel `Inject`.
- `HandOffSelectionRewrite:1395` : fallback `CopyToClipboard` également synchrone.
- `Core/TextInjector.cs:50,156` : `thread.Join()` sans borne.
- Spec : §6, §7.13.4/§7.13.6, §8.

Un STA dédié ne rend pas une méthode asynchrone si son appelant attend `Join`.
Le dispatcher ne traite plus les hooks pendant l'attente ; une opération presse-papiers
bloquée peut prolonger fortement cette indisponibilité. Windows peut retirer un hook
bas niveau qui dépasse son délai, sans notification.

**Correction**

- Fournir `InjectAsync`/`CopyToClipboardAsync` ou déporter l'appel synchrone sur un worker,
  tout en conservant le STA interne. Propager l'asynchronisme jusqu'aux appelants.
- Faire un inventaire de **tous** les appelants, y compris bulles/favoris si concernés.
- Serialiser les transactions presse-papiers : les rendre asynchrones permet sinon
  deux sauvegardes/collages/restaurations intercalés. Ne pas restaurer un presse-papiers
  que l'utilisateur vient de modifier ; conserver les gardes de fraîcheur existantes.
- Réexaminer la cible dans le worker juste avant effet. Pour une sélection, ne pas
  réactiver une fenêtre qui a perdu le premier plan pendant l'attente. La politique
  actuelle d'`InjectCore` sert aussi la dictée ordinaire : exposer un mode explicite.
- Une attente UI abandonnée n'annule pas un futur `SendInput` : le worker doit consulter
  son annulation avant l'effet. Éviter les collages tardifs après timeout/fermeture.

```csharp
var preserve = settings.Current.Behavior.PreserveClipboard;
var report = await injector.InjectAsync(text, target,
    preserve, requireForeground: true, ct);
if (report.Outcome != InjectionOutcome.Injected)
    HandOffSelectionRewrite(text, kind);
```

**Tests / recette**

- [ ] Faux injecteur en attente : un callback dispatcher continue de s'exécuter.
- [ ] La cible change pendant l'attente : aucune saisie dans une cible non conforme.
- [ ] Deux remises simultanées : transactions presse-papiers non entrelacées.
- [ ] Annulation avant collage : zéro `SendInput` tardif.
- [ ] Fallback bulle désactivée et presse-papiers verrouillé : résultat conservé/message honnête.
- [ ] Recette réelle : répétitions de retouches, double-Ctrl, Échap et molette toujours actifs.

Suites : `SelectionDeliveryTests`, `ClipboardPrivacyTests`, `ClipboardFreshnessTests`,
`NoActivateToolWindowTests`, smoke tests des bulles et favoris.

### AST-08 — Transmission pipe non bornée et WaitForPipeDrain bloquant

**Preuves**

- `Services/McpPipeServer.cs:167-171`, fin de `HandleConnectionAsync` : écriture avec
  jeton global puis `WaitForPipeDrain()` synchrone.
- `Start` crée quatre boucles d'acceptation ; chacune reste affectée à sa connexion.
- Client actuel : `Services/McpStdioBridge.cs:298`, une seule réponse ligne puis fermeture.
  Il n'envoie **aucun ACK** aujourd'hui.

**Scénario** : quatre clients du même utilisateur envoient une requête valide puis
cessent de lire, sans fermer le pipe. Les quatre boucles peuvent être immobilisées.
Les limites de lecture déjà présentes ne protègent pas ce sens du transport.

**Correction et compatibilité**

- Borner écriture et fin de connexion avec un jeton lié à l'arrêt global.
- Ne pas envelopper simplement `WaitForPipeDrain` dans `Task.Run().WaitAsync(...)` :
  l'attente native survivrait au timeout, déplaçant la fuite sur des workers.
- Vérifier sur Windows la garantie de livraison nécessaire avant fermeture. Si la
  suppression du drainage suffit au contrat retenu, la prouver sur une recette pipe.
- Si un ACK est nécessaire, modifier **serveur et pont** et versionner/négocier le
  protocole. Un nouveau serveur attendant un ACK d'un ancien pont le ferait expirer.
  Définir explicitement la compatibilité pendant mise à jour et pour pont déjà lancé.
- Le watcher de déconnexion lit aussi le pipe : le terminer avant de lire l'ACK.
  Un seul lecteur doit posséder le flux à la fois.

```csharp
using var send = CancellationTokenSource.CreateLinkedTokenSource(ct);
send.CancelAfter(sendTimeout);
await server.WriteAsync(bytes, send.Token);
await server.FlushAsync(send.Token);
// Finaliser selon le protocole choisi ; aucun drainage natif sans borne.
```

**Tests**

- [ ] Flux simulé qui bloque l'écriture : expiration et libération de la boucle.
- [ ] Client lisant lentement, client parti, arrêt serveur, réponse longue.
- [ ] Quatre clients non lecteurs puis client valide : reprise de capacité après délai.
- [ ] Si ACK : absent, invalide, valide, ancien pont ; pas de concurrence de lecture.
- [ ] Aucun worker de drainage résiduel après répétition du scénario.

Étendre `McpPipeLineTests` pour les fonctions pures/flux simulés ; la recette pipe réel
est distincte de la suite unitaire historique sans processus externe.

### AST-09 — Téléchargement et installation du modèle non résilients

**Preuves**

- `Services/ModelDownloader.cs:47` : Silero directement écrasé dans le dossier actif.
- Vers 55-70 : `ResponseHeadersRead`, puis lectures avec seulement `ct`. Le timeout
  de `HttpClient` ne s'étend pas automatiquement à ces lectures du corps.
- Vers 77-83 : `Task.Run` avec `TarFile.ExtractToDirectory(... overwriteFiles:true)` ;
  le token de `Task.Run` ne peut interrompre le délégué une fois démarré.
- `SpeechEngine.Validate` vérifie des fichiers par motifs ; ce n'est pas une preuve
  cryptographique ni un chargement complet réussi du modèle.
- UI : `UI/ModelDownloadWindow.xaml.cs`, `RunAsync`, `OnClosing`, annulation/retry.
- Spec : §3.2/§3.4/§3.5, §9.5, §13.

**AST-09a — Échéance/annulation**

- Créer une échéance liée couvrant headers, corps, écritures disque et extraction.
- Une borne d'inactivité de lecture peut compléter l'échéance totale ; distinguer
  annulation volontaire, timeout, disque plein et archive invalide dans le statut UI.
- Employer une extraction réellement annulable compatible avec les bibliothèques
  épinglées, ou une boucle d'entrées vérifiant le jeton. Vérifier la documentation
  de .NET 8 avant de supposer disponible une surcharge asynchrone.
- Échantillonner la progression UI plutôt que poster un événement à chaque bloc si
  un téléchargement rapide engorge le dispatcher ; mesurer avant d'optimiser.

**AST-09b — Installation transactionnelle et retour arrière**

- Staging unique par tentative ; aucun fichier actif remplacé avant validation complète.
- Télécharger Silero ET Parakeet dans le même ensemble candidat.
- Résoudre uniquement dans ce staging ; appeler le `Validate()` global actuel pourrait
  valider par erreur les fichiers de l'ancienne installation.
- Vérifier empreintes publiées/figées depuis une source fiable. Ne pas inventer les
  hashes ; ne pas présenter une simple existence de fichiers comme validation d'intégrité.
- Borner taille téléchargée, taille extraite et nombre d'entrées selon les modèles
  réels. Conserver la protection contre les chemins sortant du staging lors de
  l'extraction ; ne pas remplacer une API sûre par une boucle vulnérable.
- Activer un ensemble versionné via un petit pointeur atomique ou une procédure de
  remplacement récupérable. Un répertoire complet n'est pas atomique parce que l'on
  renomme ses fichiers l'un après l'autre.
- Conserver la précédente version jusqu'au chargement réussi de la nouvelle ; gérer
  le crash entre chaque phase. Adapter la résolution par motifs pour qu'elle n'élise
  jamais un staging incomplet.
- Une réouverture de la fenêtre après fermeture/annulation ne doit pas lancer deux
  installations concurrentes sur les mêmes destinations.

```csharp
using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
deadline.CancelAfter(overallTimeout);
var staging = CreateUniqueStagingOutsideActiveModels();
await DownloadSetAsync(staging, deadline.Token);
await ExtractAndValidateSetAsync(staging, deadline.Token);
deadline.Token.ThrowIfCancellationRequested();
ActivateRecoverably(staging); // ancien ensemble conservé jusqu'au chargement réussi
```

**Tests**

- [ ] Headers immédiats, corps jamais terminé : timeout sans attente infinie.
- [ ] Annulation pendant corps et extraction : arrêt effectif, ancien modèle inchangé.
- [ ] Disque plein à chaque phase, archive tronquée, hash invalide, chemin d'entrée
  sortant du staging : aucun changement de l'ensemble actif.
- [ ] Crash simulé avant/après bascule : au redémarrage, un ensemble complet est choisi.
- [ ] Nouveau modèle valide en fichiers mais échec de chargement : rollback opérant.
- [ ] Première installation sans ancien modèle : reprise propre, erreur explicite.
- [ ] Deux demandes concurrentes : aucune corruption ; retry récupère normalement.

`RedownloadGuardTests` doit rester vert. Ajouter des doubles HTTP/stockage et de petites
archives synthétiques : aucun téléchargement de centaines de Mo dans les tests unitaires.

### AST-10 — Persistance échouée masquée par les services et les accusés UI

**Preuves**

- `Services/SettingsService.cs:84-99`, `SaveLocked` attrape l'échec et retourne `void`.
- `UI/SettingsWindow.xaml.cs:307` : `Save` appelle toujours `AnnounceSaved`.
- `Services/HistoryService.cs:38-65,115-127` : modification mémoire puis écriture dont
  l'échec est masqué, y compris `Clear`.
- Appelants à propager : `Services/AiPowerController.cs:131`, démarrage/résolution
  audio et autres `.Save()` ; même patron dans `Services/FavoritesService.cs`.
- Spec : §9.7, §10.1/§10.2, §7.17, §13.

**Impact** : un disque plein affiche « enregistré » ; une suppression d'historique
réapparaît après redémarrage ; un favori peut être annoncé épinglé sans être persistant.

**Correction**

- Résultat explicite de persistance, avec cause contrôlée ; aucune exception système
  brute dans l'UI. Journal filtré et statut observable, pas log seul.
- Paramètres : autoriser éventuellement le réglage en mémoire, mais exposer l'état
  « non enregistré » ; ne pas promettre qu'il survivra au redémarrage.
- `Clear`/suppression : persister un candidat avant de publier le nouvel état mémoire,
  ou restaurer l'état précédent si l'écriture échoue. Pas de faux accusé de suppression.
- `Add` d'historique : conserver le texte en mémoire si le disque échoue, poursuivre
  sa remise et signaler la non-persistance sans perdre la dictée. Ce chemin a une
  politique différente de `Clear` : ne pas tout jeter en cas d'échec.
- Préserver écriture atomique, verrou unique et première écriture sans destination.
  Ne pas ajouter `FileShare.ReadWrite` pour masquer une concurrence d'écrivains.
- Faire transiter le résultat jusqu'à `AiPowerController`/événement de sauvegarde
  différée, favoris et UI. Un simple `TrySave` non utilisé partout laisse le défaut.
- Ne pas ajouter un retry automatique agressif qui pourrait écraser des changements
  plus récents ; si retry différé, versionner le snapshot et borner sa durée.

```csharp
var saved = settings.TrySave();
if (saved.Succeeded) AnnounceSaved();
else ShowUnsavedState(saved.Kind);
```

**Tests**

- [ ] Échec injecté écriture/remplacement : pas d'annonce de succès.
- [ ] `Clear` échoue : contenu mémoire/disque cohérent et suppression non annoncée.
- [ ] `Add` échoue : texte toujours récupérable et remise utilisateur maintenue.
- [ ] Sauvegarde différée de puissance : pas d'événement succès sur échec.
- [ ] Favori : résultat d'épinglage/suppression reflète la persistance.
- [ ] Première écriture, remplacement, reprise après disque de nouveau disponible.

Ajouter un stockage injectable limité aux tests, et un répertoire optionnel à
`HistoryService` comme dans `SettingsService`. Ne jamais toucher au vrai historique
de l'utilisateur pour tester une erreur. Suites : settings smoke, favoris,
`AiPowerTests`, `SettingsBoundsTests`.

### AST-11 — HTTP distant autorisé pour des requêtes avec clé et contenu privé

**Preuves**

- `Services/SettingsService.cs:265`, `IsAbsoluteHttpUrl` : HTTP et HTTPS sans distinction.
- `UI/SettingsWindow.Ai.cs`, `OnCompat...` vers 312-346 : URL enregistrée directement.
- `Services/OpenAiCompatProvider.cs:650-686`, `PostAsync` : composition de l'adresse
  puis `Authorization: Bearer` si clé présente.
- `Services/SpeechService.cs` : vérifier le même invariant sur tout transport réutilisé.
- Spec : §7.18.4.1, §9.8, §13.

**Correction**

- Règle commune : HTTPS ; HTTP réservé à une adresse de boucle locale explicitement
  reconnue. Ne pas accepter `localhost.evil`, IP privée/LAN ou alias ressemblant à localhost.
- La valider au chargement, dans l'UI et **au transport** immédiatement avant l'envoi.
  Ce dernier contrôle protège les objets settings mutés en mémoire.
- Refuser également userinfo/identifiants dans l'URL ; éviter de les persister/loguer.
- Capturer base URL, clé, modèle, capacités dans un même snapshot d'appel pour éviter
  un mélange lors d'un changement de prestataire pendant la préparation.
- Refuser ou contrôler explicitement les redirections. Une URL sûre au départ ne
  garantit pas une destination sûre. Ne jamais transférer automatiquement clé et corps
  à une origine différente. Vérifier le comportement natif de la version .NET utilisée
  avant d'affirmer qu'elle autorise déjà une descente HTTPS => HTTP.
- Garder Ollama/local fonctionnel sans clé ; ne pas désactiver la vérification TLS.

```csharp
static bool IsSafeBaseUrl(string value) =>
    Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
    string.IsNullOrEmpty(uri.UserInfo) &&
    (uri.Scheme == Uri.UriSchemeHttps ||
     (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));
```

Ce prédicat est un point de départ : couvrir les variantes d'hôte via les tests et
préciser la politique de boucle locale dans la spec.

**Tests**

- [ ] HTTP distant avec/sans clé refusé avant appel au handler.
- [ ] HTTPS distant permis ; HTTP `127.0.0.1`, `[::1]` et localhost selon politique.
- [ ] Domaines trompeurs, schémas exotiques, URL relative, userinfo rejetés.
- [ ] 301/302/307/308 : aucun secret/corps remis à une origine non autorisée.
- [ ] Changement de réglage pendant appel : destinataire et clé restent cohérents.
- [ ] Refus UI clair, aucun secret dans settings/journal/message d'erreur.

Suites : `OpenAiCompatProviderTests`, `AiProviderRoutingTests`, `ImageSettingsUiTests`,
`SpeechAnswerTests` pour les chemins applicables.

### AST-12 — Réponse HTTP IA matérialisée sans plafond applicatif

**Preuves**

- `Services/OpenAiCompatProvider.cs:686` : `ResponseContentRead` ; vers 713 :
  `ReadAsStringAsync`, puis parse JSON.
- `Client` vers 204 : client partagé sans `MaxResponseContentBufferSize` spécifique.
- La borne de tokens envoyée est une demande à un tiers, pas une limite locale d'octets.

**Correction**

- Définir un plafond en octets documenté, couvrant un vrai résultat au plus haut budget
  de tokens et son enveloppe. 4 MiB est une proposition initiale à justifier, pas une
  valeur déjà normative.
- Correction minimale avec `ResponseContentRead` : configurer le plafond du client
  **avant** son premier envoi. Couvrir aussi les corps d'erreur et handlers de tests.
- Si passage à `ResponseHeadersRead`, lire par blocs avec compteur réel ; ne pas se
  fier au seul `Content-Length`, absent/faux en chunked. Conserver le timeout du corps
  (sinon réintroduction d'AST-09a). Compter les données effectivement décompressées.
- Mapper le dépassement en échec contrôlé, libérer la réponse et conserver le texte
  d'origine pour la correction automatique. Ne pas parser une troncature comme succès.
- Vérifier que le retry sans image ne double pas silencieusement le budget global
  de durée/mémoire désiré ; documenter la portée des limites par tentative/opération.

```csharp
// Dans Client(), avant publication du client partagé.
client.MaxResponseContentBufferSize = MaxAiResponseBytes;
client.Timeout = Timeout.InfiniteTimeSpan; // délai porté par chaque appel existant
```

**Tests**

- [ ] Limite exacte admise, limite +1 refusée proprement.
- [ ] Corps sans longueur annoncée, chunked, longueur trompeuse, énorme erreur HTTP.
- [ ] Annulation en cours de lecture et dépassement libèrent le flux.
- [ ] Pas de parsing de corps tronqué, correction auto retourne le texte d'origine.
- [ ] Réponse maximale légitime avec JSON/image en entrée : non-régression.

Suites : `OpenAiCompatProviderTests`, `AutoCorrectTests`. Mesurer les allocations si
nécessaire avec un flux générateur, pas en allouant préalablement un gigantesque tableau
dans le test, ce qui fausserait le constat.

### AST-13 — Flux auto-update inchangé malgré son indisponibilité documentée

**Preuves et incertitude**

- `App.xaml.cs:83` : URL GitHub `MicheHak/SpeachToText/releases/latest/download`.
- `Services/UpdateService.cs:36,43,56` : UpdateManager sans identité client, échec logué.
- `docs/PLAN-23-FLUX-MAJ-DEPOT-PRIVE.md` : 404 anonyme et visibilité privée vérifiés en
  juillet ; `docs/TODO.md` le signale toujours début septembre.
- L'audit Astra n'a pas revérifié l'hébergement avec authentification. Un 404 anonyme
  seul ne distingue pas dépôt privé, asset absent et mauvais chemin : vérifier chacun.

**Correction / préparation**

1. Constater la situation actuelle en lecture seule : flux et manifestes accessibles
   depuis un poste sans session GitHub, versions et assets cohérents.
2. Si panne confirmée, préparer un canal de distribution public des binaires ou un
   mécanisme d'accès client approprié. Garder les sources privées si c'est le choix
   produit. Ne jamais embarquer un PAT GitHub dans le binaire/settings.
3. Configuration de flux par build/canal, injectable pour tests. Un simple événement
   `CheckFailed` ou une variable d'environnement ne répare pas le flux inaccessible.
4. Exposer un état de vérification (date, succès/indisponible, version prête) dans les
   paramètres. Préférer une information persistante ou notification bornée aux alertes
   à chaque démarrage hors ligne. Fail-open : aucune dictée bloquée par la MAJ.
5. Définir migration des clients qui ne peuvent plus apprendre la nouvelle URL :
   installateur manuel de transition ou ancien canal encore joignable. Ne pas rendre
   le dépôt source public simplement pour contourner la migration.
6. Respecter le choix d'activation des mises à jour et l'application à la fermeture.
7. Vérifier les API de la version Velopack épinglée avant ajout de timeout, signature,
   rollback ou appel d'update : ne pas extrapoler depuis une version plus récente.

```csharp
// Configuration non secrète du canal, préparée et validée au packaging.
var updater = new UpdateService(log, releaseConfiguration.FeedUrl);
// Exposer un état observable ; il reste distinct du succès de la dictée.
```

**Recette indispensable pour fermer AST-13**

- [ ] Manifestes et paquets accessibles en anonyme (ou mécanisme client prévu éprouvé).
- [ ] Installation N => découverte N+1 => téléchargement => fermeture => démarrage N+1.
- [ ] Flux inaccessible : app opérationnelle, état « vérification impossible » visible.
- [ ] Paquet interrompu/invalide : installation N utilisable.
- [ ] Rollback/restauration essayé avec compatibilité settings et modèles.
- [ ] Migration Inno validée AST-04 ; versions cohérentes entre csproj, `.iss`, script.
- [ ] Publication/choix d'hébergement faits seulement dans le périmètre autorisé de la
  session d'exécution. Tant que la recette distante manque : « préparé », pas « corrigé ».

### AST-14 — JSON valide contenant null déclenche une remise à zéro globale

**Preuves**

- `Services/SettingsService.cs`, `Load:58-70`, `Sanitize:119` : accès à `s.Audio` sans
  normalisation puis catch global => backup et `Settings.CreateDefault()`.
- `Models/Settings.cs` : propriétés initialisées et non nullables au compile-time,
  ce qui n'interdit pas les `null` explicites lors de désérialisation JSON.
- Autres cibles : `Ai.Compat`, `SelectionRewrite.Hotkey`, `Actions.Servers`,
  `Vocabulary.Rules`, `TechnicalTerms`, éléments nuls des collections.
- Spec : §10.1 et migrations existantes de `Sanitize`.

**Reproduction minimale** : fichier avec `audio:null` et un autre réglage non défaut.
`Load` jette une exception de normalisation, puis perd le réglage indépendant.

**Correction**

- Normaliser chaque nœud avant d'appliquer les bornes. Utiliser les fabriques de défauts
  spécifiques (raccourcis, threads), pas `new()` indistinctement là où les valeurs sont
  différentes. `Settings.CreateDefault()` injecte un vocabulaire réservé aux nouvelles
  installations : ne pas le réintroduire dans un fichier utilisateur existant.
- Filtrer éléments nuls et chaînes invalides dans les collections sans perdre les
  entrées valides. Conserver les droits Actions les plus restrictifs.
- Une réparation ne doit pas inventer un consentement IA/image ni armer une fonction
  externe. Préserver les migrations explicites existantes, sans en élargir le champ.
- Distinguer syntaxe JSON corrompue et nœud valide mais absent/null ; garder la sauvegarde
  récupérable. Vérifier l'idempotence de `Sanitize` et la non-perte des champs indépendants.

```csharp
s.Audio ??= new AudioSettings();
s.Ai ??= new AiSettings();
s.Ai.Compat ??= new CompatProviderSettings();
s.Vocabulary ??= new VocabularySettings();
s.Vocabulary.Rules ??= new();
s.Vocabulary.Rules.RemoveAll(r => r is null || string.IsNullOrWhiteSpace(r.From));
// Appliquer le même traitement aux autres nœuds avec leurs bons défauts.
```

**Tests**

- [ ] Chaque section null séparément, puis plusieurs à la fois ; aucun crash/reset global.
- [ ] Un réglage voisin non défaut survit à toutes les réparations.
- [ ] Collections nulles, éléments nulls, propriétés imbriquées nulles.
- [ ] Deux appels à Sanitize donnent le même résultat.
- [ ] Aucune réparation ne crée de permission/consentement absent.
- [ ] Ancien schéma valide garde son comportement ; JSON syntaxiquement invalide reste
  sauvegardé puis traité par le fallback documenté.

Suites : `SettingsBoundsTests`, `ImageAttachmentSettingsTests`,
`SelectionRewriteSettingsTests`, `AiProviderRoutingTests`.

## 5. Précisions sur les extraits de l'audit initial

L'agent suivant doit tenir compte de ces limites pour ne pas livrer un demi-correctif :

1. Déplacer l'abonnement MCP ferme l'entrelacement décrit ; l'ownership par ID et
   l'annulation ciblée complètent la garantie face aux callbacks tardifs.
2. Remplacer le prompt d'exécution par `transport.CallAsync` suppose de construire
   un transport réellement capable d'utiliser les connecteurs. Ce n'est pas une
   modification locale de quelques lignes dans l'architecture actuelle.
3. Un état `Failed=false` n'est pas une preuve de résultat ; ne pas s'en servir pour
   déterminer le droit à retenter.
4. Ajouter un ACK au serveur seul casserait le protocole actuel du pont MCP.
5. Ajouter `await Task.Run(Inject)` libère l'UI mais ouvre des entrelacements nouveaux
   si le presse-papiers n'est pas sérialisé et la cible revalidée dans le worker.
6. `Task.Run(action, ct)` ne rend pas `action` interrompable une fois démarrée.
7. HTTPS au départ ne dispense pas d'une politique de redirection. Ne pas attribuer
   au runtime une faille de descente de protocole sans vérification de sa version.
8. Corriger un script d'installation ne remplace pas les désinstallateurs historiques.
9. Un canal configurable et une alerte d'échec ne rétablissent pas une distribution
   inaccessible ; la recette N => N+1 est obligatoire.
10. Les 17 échecs observés ne doivent être ni ignorés définitivement ni « réparés » en
    affaiblissant les assertions : reproduire avec DPAPI disponible.

## 6. Critères de sortie de campagne

### 6.1 Technique

- [ ] AST-01/02/03 fermés par tests d'effets/concurrence, ou fonctionnalités explicitement
  exclues de la distribution et constat maintenu ouvert.
- [ ] AST-04 fermé pour le script et la procédure de migration historique.
- [ ] Tous les majeurs ont une correction vérifiée, ou un report motivé et accepté
  pour un périmètre produit explicite ; aucun « corrigé » fondé seulement sur un log.
- [ ] Tests ciblés puis suite complète sous profil Windows DPAPI opérationnel.
- [ ] Build Release sans affaiblir les analyseurs/TreatWarningsAsErrors.
- [ ] Pas de donnée utilisateur dans les fixtures, rapports, logs ou commits.
- [ ] Vérifier que tous les nouveaux helpers sont branchés dans les appels production.

### 6.2 Recette Windows réelle, distincte des tests unitaires

- [ ] Dictée courte/longue, annulation en Processing, micro débranché.
- [ ] Dictée continue : plusieurs phrases, >55 s, arrêt/veille système.
- [ ] Retouches successives et hooks actifs après chacune ; changement de cible.
- [ ] Deux sollicitations MCP et dictée humaine concurrentes ; annulation du client.
- [ ] Réseau lent/coupé : correction restitue le texte original, UI répond.
- [ ] Modèle : annulation, interruption d'installation, reprise et rollback.
- [ ] Paramètres/historique : écriture refusée, UI honnête, reprise après rétablissement.
- [ ] Migration installation + mise à jour N => N+1 + récupération après échec.

### 6.3 Documentation à synchroniser à la fin

- [ ] `docs/SPEC.md` : contrats définitifs et Annexe D ; pas de sections contradictoires.
- [ ] `docs/TODO.md` : points fermés et reste réel, remplacer l'ancien « seul bloquant ».
- [ ] `CLAUDE.md` : invariants qui ont changé, références et commandes toujours exactes.
- [ ] Plans 23/25 et anciens audits : renvoi vers preuve de correction, sans réécrire
  l'historique comme si le bug n'avait jamais existé.
- [ ] Notes de release : effets utilisateur, compatibilité et migration nécessaires.

## 7. Journal de passage pour l'agent correcteur

Tous les états initiaux sont **à faire**. À mettre à jour à chaque lot ; une case ne
devient « vérifié » qu'avec test/recette et référence de changement.

| ID | État | Commit / fichiers | Test révélant le défaut | Preuve après correction / limites |
| --- | --- | --- | --- | --- |
| AST-01 | À faire | — | — | — |
| AST-02 | À faire | — | — | — |
| AST-03 | À faire | — | — | — |
| AST-04 | À faire | — | — | — |
| AST-05 | À faire | — | — | — |
| AST-06 | À faire | — | — | — |
| AST-07 | À faire | — | — | — |
| AST-08 | À faire | — | — | — |
| AST-09a | À faire | — | — | — |
| AST-09b | À faire | — | — | — |
| AST-10 | À faire | — | — | — |
| AST-11 | À faire | — | — | — |
| AST-12 | À faire | — | — | — |
| AST-13 | À faire, état distant à revérifier | — | — | — |
| AST-14 | À faire | — | — | — |

Pour un report : indiquer le scénario encore possible, le périmètre utilisateur touché,
la mitigation effective et l'information manquante. Un manque d'hébergement ne doit
pas arrêter les correctifs indépendants de code.

## 8. Prompt de reprise prêt à utiliser

> Exécute le plan `docs/PLAN-AUDIT-ASTRA-2026-09-08.md`. Commence par lire les invariants,
> vérifier la baseline et relire les méthodes du lot A. Corrige les défauts avec des tests
> de non-régression qui exercent les vrais chemins, en respectant l'ordre des dépendances.
> Mets à jour la SPEC avant tout changement de contrat et le journal du plan après chaque
> lot. Ne considère jamais une action potentiellement exécutée comme automatiquement
> rejouable, ni un contrôle a posteriori comme une autorisation préventive. Conserve les
> données locales et les fallbacks de dictée. Utilise des doubles pour les écritures
> externes. Prépare les changements de distribution et leur recette ; n'effectue pas
> de publication, changement de visibilité de dépôt ou suppression de parc sans
> autorisation correspondante. À la fin, rapporte les AST fermés, les tests exécutés,
> les recettes réelles manquantes et le verdict pour le périmètre effectivement livré.

## 9. Références techniques consultées pendant l'audit

- [Microsoft — HttpCompletionOption](https://learn.microsoft.com/en-us/dotnet/api/system.net.http.httpcompletionoption) :
  portée du timeout avec `ResponseHeadersRead`. Sélectionner .NET 8 pour l'implémentation.
- [Microsoft — LowLevelKeyboardProc](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc) :
  thread de callback, délai et suppression silencieuse des hooks.
- [Microsoft — PipeStream, source de référence](https://github.com/microsoft/referencesource/blob/main/System.Core/System/IO/Pipes/PipeStream.cs) :
  nature bloquante du drainage. Vérifier le runtime .NET 8 avant le changement de protocole.

Les versions d'API/CLI peuvent évoluer. Consulter la documentation primaire de la version
effectivement utilisée lorsqu'une modification repose sur un comportement externe ; les
tests purs ne remplacent pas cette vérification ni une recette du binaire installé.
