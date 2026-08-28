# TODO — campagne « multi-prestataires »

> Une ligne-case = une tâche = un tour. L'ORDRE est contractuel : il encode les
> dépendances. L'agent coche, ajoute des sous-tâches, mais ne supprime jamais
> une ligne (la boucle s'arrête en code 4 si le compte baisse).
> **Une case se coche TELLE QUELLE** : jamais de bilan ajouté dans la case —
> le compte rendu va dans `PROGRESS.md` et le message de commit. Chaque tour
> futur relit ce fichier : le garder maigre.
>
> Document de référence : `docs/PLAN-27-MULTI-PRESTATAIRES-IA.md` — lire le
> **§2.1** (décisions techniques GELÉES, elles priment sur tout) puis le § que la
> tâche cite, et rien d'autre. Les Actions (§7.14) et `ask_user` sont HORS
> périmètre : aucune tâche n'y touche.
>
> ⚠ Une tâche ne laisse **jamais la suite rouge** derrière elle : la preuve (le
> test qui échoue) et le correctif qui la verdit tiennent dans la MÊME tâche.
> Un tour qui commite une suite rouge est traité comme une régression — le tour
> suivant doit la réparer avant de prendre une nouvelle case, et deux tours
> rouges d'affilée arrêtent la campagne.

## Lot S — la spec d'abord (PLAN-27 §2.1, règle n° 1 du dépôt)

- [x] **[S1]** `docs/SPEC.md` : créer la section « Prestataire d'IA enfichable »
      au prochain numéro libre de §7 (vérifier DANS la table des matières ET le
      corps du texte ; noter le numéro retenu dans `PROGRESS.md`, les tâches
      suivantes le citeront). Contenu : le contrat `IAiProvider`
      (`RewriteAsync`/`AskAsync`/`CorrectAsync`/`TestKeyAsync`, `IsAvailable`,
      `Capabilities`, statuts `AiRewriteStatus` communs), la façade
      `AiRewriteService` routant sur `AiSettings.Provider` (défaut `anthropic`),
      les deux prestataires (`anthropic` = SDK existant ; `openai-compat` =
      `chat/completions`, jamais de `response_format`, `max_tokens`, clé
      facultative, préréglages de base URL, extraction JSON tolérante), la règle
      « aucun identifiant de modèle tiers en dur » (§2.1.2). Amender §4.1 (trois
      fichiers : `Services/AiProvider.cs`, `Services/AnthropicApiProvider.cs`,
      `Services/OpenAiCompatProvider.cs`) et §10.4 (`credentials-{id}.dat`,
      entropie `VoxLocal.{id}.ApiKey.v1`, `credentials.dat` inchangé pour
      Anthropic — §2.1.6). Une entrée d'Annexe D au prochain numéro RÉELLEMENT
      libre (vérifier dans l'Annexe D). Tour de documentation : preuve = suite
      verte inchangée.
- [x] **[S2]** `docs/SPEC.md` : encadrés « Correction (plan 27, 28/08/2026) » aux
      §7.12 (transport = le prestataire choisi ; le consentement nomme le
      prestataire par son nom d'affichage ; aucun re-consentement du parc,
      §2.1.9), §7.13 (idem), §7.15 (modèle de correction : `AutoCorrectModel`
      chez Anthropic, `Compat.FastModel` sinon, repli sur `Compat.Model` ;
      fail-open inchangé), §7.16 (échelle et molette propres au prestataire
      Anthropic, molette inactive ailleurs — §2.1.5) et au § des Paramètres IA
      (§9.x : sélecteur de prestataire, préréglage, base URL, modèle, modèle
      rapide, clé par prestataire, « Tester la clé »). Une entrée d'Annexe D.
      Tour de documentation : preuve = suite verte inchangée.

## Lot P — l'interface, la façade, les clés (PLAN-27 §2.1.4, §2.1.6, §4)

- [x] **[P1]** `Services/AiProvider.cs` (nouveau) : interface `IAiProvider`
      { `string Id`, `string DisplayName`, `bool IsAvailable`,
      `AiProviderCapabilities Capabilities`, `RewriteAsync(text, instruction, ct)`,
      `AskAsync(question, ct)`, `CorrectAsync(text, ct)`,
      `TestKeyAsync(apiKey, model, ct)` — tous rendent `AiRewriteResult` } et
      record `AiProviderCapabilities(bool SupportsPowerScale,
      bool GuaranteedStructuredOutput, bool KeyOptional)`. `Models/Settings.cs` :
      `AiSettings.Provider` (défaut `"anthropic"`) ; `SettingsService.Sanitize`
      le borne à {`anthropic`, `openai-compat`}, sinon `anthropic`.
      `AiRewriteService` : constructeur additionnel acceptant
      `IEnumerable<IAiProvider>` ; `RewriteAsync`/`AskAsync`/`CorrectAsync`/
      `TestKeyAsync`/`IsAvailable` routent vers le prestataire dont `Id` ==
      `Provider` s'il est enregistré, sinon le chemin Anthropic EXISTANT,
      inchangé (le code SDK ne bouge pas à ce tour). Tests
      (`Tests/AiProviderRoutingTests.cs`, nouveau, motif de `AutoCorrectTests`) :
      un faux `IAiProvider` enregistré sous `"fake"` reçoit l'appel quand
      `Provider = "fake"` ; sans registre, `Provider = "fake"` retombe sur le
      chemin existant ; `Provider` inconnu ⇒ Sanitize ramène `anthropic`. Aucun
      réseau.
- [x] **[P2]** `Services/AnthropicApiProvider.cs` (nouveau) : y DÉPLACER tout le
      code SDK Anthropic d'`AiRewriteService` (client, `GetClient`,
      `InvalidateClient`, les quatre appels, `Classify`, `ExtractText`,
      `ThinkingSuffix`, `ToEffort`, `Capabilities` = (vrai, vrai, faux)) ;
      `AiRewriteService` l'enregistre sous `anthropic` par défaut et ne contient
      plus de `using Anthropic` (sauf ce qu'exige `SupportsEffort`, qui reste
      public statique). Prompts, schémas et fonctions pures (`BuildRewriteMessage`,
      `BuildCorrectorMessage`, `CollectVocabularyTerms`, `TryReadOutput`,
      `IsPlausibleCorrection`, `ShouldAutoCorrect`, `NewNonce`, `SupportsEffort`)
      restent sur la façade, en `internal static`/`public static` pour être
      partagés. `InvalidateClient()` de la façade délègue au prestataire courant.
      Preuve : suite existante verte SANS modifier aucun test existant ; ajouter
      au fichier [P1] un test où un faux prestataire enregistré sous `anthropic`
      prend la main (le registre résout désormais le défaut).
- [ ] **[P3]** `Services/CredentialStore.cs` : surcharges `HasKey(string providerId)`,
      `Load(string providerId)`, `Save(string providerId, string? key)`,
      `Clear(string providerId)`. `anthropic` — et les surcharges SANS identifiant
      — ⇒ `credentials.dat` et entropie `VoxLocal.ClaudeApiKey.v1` INCHANGÉS ; tout
      autre identifiant (motif `^[a-z0-9-]{1,32}$`, sinon `ArgumentException`) ⇒
      `credentials-{id}.dat`, entropie `VoxLocal.{id}.ApiKey.v1` (§2.1.6). Tests
      (`Tests/CredentialStoreTests.cs`, dossier temporaire du motif existant) :
      deux identifiants isolés (sauver l'un ne change pas l'autre) ; `anthropic`
      relit un `credentials.dat` écrit par la surcharge sans identifiant ;
      identifiant invalide ⇒ exception ; `Mask` inchangé.

## Lot O — le prestataire compatible OpenAI (PLAN-27 §2.1.1, §2.1.3, §2.1.7)

- [ ] **[O1]** `Services/OpenAiCompatProvider.cs` (nouveau — fonctions PURES
      seulement à ce tour) : `BuildEndpoint(baseUrl)` (normalise la barre
      finale, rend `{base}/chat/completions`) ; `BuildChatBody(model, system,
      user, maxTokens)` (JSON `{"model","messages":[{"role":"system"},
      {"role":"user"}],"max_tokens"}` — JAMAIS `response_format`, JAMAIS
      `max_completion_tokens`, pas de `temperature`) ; `WithJsonInstruction(
      systemPrompt, schemaJson)` (ajoute la consigne « réponds UNIQUEMENT par un
      objet JSON conforme à ce schéma, sans texte autour ») ;
      `ExtractJsonObject(raw)` (premier objet `{…}` équilibré, bloc ``` retiré —
      motif `ActionService.TryReadJson`). Tests (`Tests/OpenAiCompatProviderTests.cs`,
      nouveau) : forme du corps et rôles, barre finale absente/présente,
      extraction sur JSON nu / dans un bloc de code / précédé de prose / illisible
      ⇒ faux.
- [ ] **[O2]** `OpenAiCompatProvider` : `TryReadChatOutput(json, out text,
      out finishReason)` lisant `choices[0].message.content` et `finish_reason` ;
      `MapStatus(HttpStatusCode) → (AiRewriteStatus, string message)` selon
      §2.1.7 (401/403 `NoKey`, 429 `RateLimited`, 404 `Failed` « modèle
      indisponible », 5xx `Failed`) ; `finish_reason == "length"` ⇒ `Failed`
      « sortie tronquée ». Tests ajoutés au fichier [O1] : contenu nominal,
      `choices` vide ⇒ faux, chaque code ⇒ statut attendu, aucun message ne
      contient le corps de la réponse.
- [ ] **[O3]** `OpenAiCompatProvider : IAiProvider` — les quatre appels sur
      `HttpClient` (un `HttpMessageHandler` injectable par constructeur pour les
      tests ; une instance par prestataire ; `Timeout` infini, le délai est tenu
      par `CancellationTokenSource.CancelAfter` sur `Ai.TimeoutSeconds` pour
      retouche/question et `AutoCorrectTimeoutSeconds` pour la correction) ;
      prompts et schémas partagés de la façade via `WithJsonInstruction` ;
      `Authorization: Bearer` SEULEMENT si `CredentialStore.Load("openai-compat")`
      rend une clé ; lecture `TryReadChatOutput` → `ExtractJsonObject` →
      `AiRewriteService.TryReadOutput` ; `IsPlausibleCorrection` conservé pour
      `CorrectAsync` ; `TestKeyAsync` = un appel `max_tokens` 16 ;
      `HttpRequestException` ⇒ `Offline`, annulation par délai ⇒ `TimedOut`,
      annulation par l'appelant ⇒ `Cancelled` ; journal §13 (longueurs, modèle,
      durée, statut — jamais le texte, jamais la clé, jamais l'URL). Tests (même
      fichier, faux handler à réponses préenregistrées, aucun réseau) : 200 ⇒ `Ok`
      avec le texte extrait et `kind` lu ; 401 ⇒ `NoKey` ; 429 ⇒ `RateLimited` ;
      handler qui lève ⇒ `Offline` ; handler qui traîne au-delà du délai ⇒
      `TimedOut` ; sans clé, aucun en-tête `Authorization` n'est envoyé.
- [ ] **[O4]** `Models/Settings.cs` : `AiSettings.Compat` (classe
      `CompatProviderSettings` : `Preset` ∈ {`openai`, `mistral`, `groq`,
      `openrouter`, `ollama`, `custom`}, `BaseUrl`, `Model`, `FastModel`) ;
      `Models/SettingsBounds.cs` : table des préréglages (identifiant, nom
      d'affichage, base URL — les cinq du §2.1.1) ; `SettingsService.Sanitize` :
      `Preset` inconnu ⇒ `custom`, préréglage ≠ `custom` ⇒ `BaseUrl` forcée à
      celle de la table, `BaseUrl` non absolue http(s) ⇒ vide, `Model`/`FastModel`
      trim et ≤ 100 car. ; fonction pure `OpenAiCompatProvider.IsUsable(AiSettings,
      bool hasKey)` = `Enabled && Model non vide && (hasKey || BaseUrl en boucle
      locale)` ; `Capabilities` = (faux, faux, vrai). `App.xaml.cs` : enregistrer
      `OpenAiCompatProvider` dans la façade sur les deux sites de
      `new AiRewriteService`. Tests (`Tests/SettingsBoundsTests.cs` + fichier
      [O1]) : chaque règle de Sanitize ; `IsUsable` sur les quatre combinaisons
      clé/boucle locale ; un `settings.json` d'avant (sans `Provider` ni `Compat`)
      se charge en `anthropic` avec `Compat` par défaut (critère 5 de `SPEC.md`).
- [ ] **[O5]** Correction automatique sur le prestataire courant :
      `AiRewriteService.ShouldAutoCorrect(Settings, bool providerUsable,
      bool isRealDictation, string text)` — la disponibilité du prestataire
      remplace `hasKey` ; `Core/TranscriptionSession.cs` passe
      `_aiRewrite.IsAvailable` ; `OpenAiCompatProvider.CorrectAsync` emploie le
      modèle rendu par la fonction pure `ModelForCorrection(CompatProviderSettings)`
      (`FastModel` s'il est renseigné, sinon `Model`). Tests
      (`Tests/AutoCorrectTests.cs` étendus) : disponibilité fausse ⇒ pas de
      correction, tout le reste vrai ; `ModelForCorrection` avec et sans modèle
      rapide.

## Lot U — les Paramètres (PLAN-27 §5.7, §2.1.5, §2.1.9)

- [ ] **[U1]** `UI/SettingsWindow.Ai.cs` (+ XAML) : ComboBox « Prestataire »
      (Claude / Compatible OpenAI) ; panneau conditionnel du prestataire
      compatible (préréglage → base URL en lecture seule sauf « Personnalisé »,
      modèle, modèle rapide) ; champ de clé lié au prestataire sélectionné
      (`CredentialStore` par identifiant, [P3]) ; « Tester la clé » routé par la
      façade ; échelle de puissance et molette MASQUÉES hors Anthropic ; tout
      passe par `SettingsWindow.Save()` (§9.7), jamais `_settings.Save()`. Test de
      fumée (`Tests/SettingsWindowSmokeTests.cs`, motif STA existant) : ouvrir,
      choisir « Compatible OpenAI » + préréglage `groq` + un modèle, sauver ⇒
      `Provider == "openai-compat"` et `BaseUrl` = celle de la table ; revenir
      sur Claude et sauver ⇒ `anthropic`.
- [ ] **[U2]** Libellés et consentements : les dialogues §7.12 et §7.15 nomment le
      prestataire choisi par son `DisplayName` (fonction pure rendant le texte,
      testée) ; `Services/AiPowerController.cs` : la molette ne consomme
      l'événement que si le prestataire courant expose
      `Capabilities.SupportsPowerScale` — fonction pure
      `AiPowerController.WheelApplies(Settings, IAiProvider?)`. Tests
      (`Tests/AiPowerTests.cs`) : `WheelApplies` vrai sur Anthropic, faux sur le
      prestataire compatible, faux sans prestataire ; le libellé de consentement
      porte le nom du prestataire.

## Lot F — finition (PLAN-27 §2.1.8, §5.8)

- [ ] **[F1]** `Services/CorrectionSelfTest.cs` et `Services/PowerSelfTest.cs` :
      garde pure `SelfTestGuard.IsSupported(Settings)` (vrai seulement si
      `Provider == "anthropic"`) ; sinon rapport d'une ligne « auto-test réservé
      au prestataire Anthropic » et code de sortie 2, sans aucun réseau.
      `CLAUDE.md` (racine) : mention du multi-prestataires (deux prestataires,
      trois fichiers, règle « aucun identifiant de modèle tiers en dur »),
      compte de tests actualisé. Tests : `IsSupported` sur les deux prestataires.
