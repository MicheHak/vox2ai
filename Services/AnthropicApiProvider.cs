// Services/AnthropicApiProvider.cs — le prestataire de référence (§7.18.3, plan 27).
//
// L'existant DÉPLACÉ, pas réécrit : tout ce que porte ce fichier vivait dans
// AiRewriteService jusqu'au 28/08/2026 — SDK Anthropic, sortie structurée
// `output_config.format`, thinking adaptatif, Classify() sur les exceptions typées.
// Les commentaires qui l'accompagnent portent des corrections mesurées au terrain
// (Annexe D 113, 121, 122, 124, 132, 147) : ils suivent le code, ils ne se résument pas.
//
// Ce que ce fichier ne porte PAS (§7.18.2) : les prompts, les schémas de sortie et les
// fonctions pures (BuildRewriteMessage, BuildCorrectorMessage, CollectVocabularyTerms,
// TryReadOutput, IsPlausibleCorrection, NewNonce, SupportsEffort) restent sur la façade,
// une seule implémentation quel que soit le prestataire — c'est l'acquis portable des
// lots 17, 20 et 21 (Annexe D 162).
using System.Net.Http;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;

namespace VoxLocal.Services;

/// <summary>
/// §7.18.3 — Claude par l'API Anthropic, le comportement de RÉFÉRENCE : un
/// <c>settings.json</c> d'avant le plan 27 produit exactement les mêmes requêtes qu'avant,
/// avec la même clé dans le même <c>credentials.dat</c> et les mêmes messages français.
/// </summary>
// CA1001 (audit 29/07, H1 / lot L2 — suivi ici avec le client le 28/08) : ce type est
// détenu par le singleton AiRewriteService, lui-même référencé sans possession par six
// types. Le rendre IDisposable propagerait CA1001 à la façade, puis à chacun d'eux.
// _client vit le temps du processus (reconstruit à chaque changement de clé, GetClient).
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "Détenu par le singleton AiRewriteService (six porteurs sans possession) : IDisposable cascaderait CA1001 sur chacun. _client vit le temps du processus.")]
public sealed class AnthropicApiProvider : IAiProvider
{
    /// <summary>L'identifiant de <c>ai.provider</c> et celui du fichier de clé (§7.18.7) —
    /// c'est lui que la façade enregistre d'office, et sur lequel elle retombe.</summary>
    public const string ProviderId = "anthropic";

    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly CredentialStore _credentials;

    private readonly object _clientGate = new();
    private AnthropicClient? _client;
    private string? _clientKey;      // clé ayant servi à construire _client (invalidation)

    public AnthropicApiProvider(Logger log, SettingsService settings, CredentialStore credentials)
    {
        _log = log;
        _settings = settings;
        _credentials = credentials;
    }

    public string Id => ProviderId;

    /// <summary>§7.18.8 — le nom que lisent les consentements, jamais l'identifiant.
    /// Constante et non littéral : la liste « Prestataire » des Paramètres (§9.8) doit
    /// pouvoir nommer un prestataire SANS l'instancier — le sélecteur existe avant tout
    /// client.</summary>
    public const string ProviderDisplayName = "Claude (Anthropic)";

    public string DisplayName => ProviderDisplayName;

    /// <summary>§7.18.3 — effort OUI (sauf Haiku 4.5, cf.
    /// <see cref="AiRewriteService.SupportsEffort"/>), sortie structurée GARANTIE par
    /// <c>output_config.format</c>, clé OBLIGATOIRE, images OUI (§7.13.9, décision
    /// §2.4-15 du plan 28 : c'est le comportement de RÉFÉRENCE, les blocs image de l'API
    /// Messages) — constante, elle ne dépend d'aucun réglage.</summary>
    public AiProviderCapabilities Capabilities { get; } = new(
        SupportsPowerScale: true, GuaranteedStructuredOutput: true, KeyOptional: false,
        // §7.20.1 : Anthropic ne publie aucune API de synthèse vocale. Un fait, pas une
        // prudence — et la raison pour laquelle la voix est absente de la configuration
        // par DÉFAUT du parc (§7.18.2), ce que l'Annexe D 169 consigne explicitement.
        SupportsImages: true, SupportsSpeech: false);

    /// <summary>Vrai si le bouton IA doit apparaître dans les bulles (§7.12.1) : activé ET
    /// clé présente. Sans les deux, la fonctionnalité est invisible.</summary>
    public bool IsAvailable => _settings.Current.Ai.Enabled && _credentials.HasKey();

    /// <summary>Le client cache sa clé : la reconstruire à chaque appel jetterait le
    /// pool de connexions HTTP. Invalidé dès que la clé change (saisie, effacement).</summary>
    public void InvalidateClient()
    {
        lock (_clientGate)
        {
            // Le client tient un pool de connexions HTTP : l'oublier sans le libérer
            // laissait une socket vivante à chaque changement de clé (audit 29/07,
            // fuite relevée hors périmètre du lot L2a). Rare — mais gratuit à fermer.
            DisposeClient();
            _client = null;
            _clientKey = null;
        }
    }

    /// <summary>Libère le client courant s'il est libérable. Le SDK peut changer d'avis
    /// sur <see cref="IDisposable"/> d'une version à l'autre : le test dynamique évite
    /// d'épingler ce détail, et ne coûte rien sur un chemin aussi froid.</summary>
    private void DisposeClient()
    {
        if (_client is IDisposable jetable)
        {
            try { jetable.Dispose(); }
            catch (Exception ex) { _log.Warn("Libération du client IA impossible", ex); }
        }
    }

    private AnthropicClient GetClient(string apiKey)
    {
        lock (_clientGate)
        {
            if (_client is not null && _clientKey == apiKey) return _client;
            // La clé a changé : le client précédent ne resservira jamais. Le remplacer
            // sans le libérer fuyait son pool HTTP (même fuite qu'InvalidateClient).
            DisposeClient();
            _clientKey = apiKey;
            _client = new AnthropicClient
            {
                // TOUJOURS une clé explicite, jamais un client nu : à défaut, le SDK
                // résoudrait des identifiants ambiants (ANTHROPIC_API_KEY, profil OAuth
                // de la machine) et VoxLocal facturerait un compte que l'utilisateur n'a
                // jamais désigné dans l'app. Les appelants garantissent apiKey non vide.
                ApiKey = apiKey,
                // Le PLUS LONG des deux délais (§7.15.5) : un même client sert la
                // retouche (30 s par défaut) et la correction (10 s). Le délai court est
                // tenu par le jeton d'annulation de chaque appel, pas par le client —
                // sans ce max, régler la retouche à 5 s couperait aussi les corrections.
                //
                // §7.16 : plus le PLANCHER du cran de puissance. Les crans hauts pensent
                // longtemps — sans lui, monter la molette rendrait « La retouche a pris
                // trop de temps », donc demander plus de puissance produirait un ÉCHEC,
                // facturé jusqu'à deux fois par la reprise ci-dessous (Annexe D 121).
                // C'est un plancher, jamais une écriture de Ai.TimeoutSeconds : celui-ci
                // appartient à l'utilisateur, et l'écraser ferait que le cran 3 ne serait
                // plus le comportement d'avant pour qui l'a porté à 45 s.
                Timeout = TimeSpan.FromSeconds(AiPower.ClientTimeoutSeconds(
                    _settings.Current.Ai.TimeoutSeconds,
                    _settings.Current.Ai.AutoCorrectTimeoutSeconds,
                    AiPower.LevelOf(_settings.Current.Ai.Model, _settings.Current.Ai.Effort))),
                // L'utilisateur attend devant une bulle : une seule reprise, pas trois.
                MaxRetries = 1,
            };
            return _client;
        }
    }

    /// <summary>§7.16 — le SEUL point du dépôt qui touche l'énumération du SDK. C'est ce
    /// qui permet à <see cref="AiPower"/> de rester une affaire de chaînes, donc testable
    /// sans référence au SDK. L'appelant a déjà décidé qu'un effort partait : ce qui
    /// arrive ici n'est jamais <c>null</c>.</summary>
    private static Effort ToEffort(string effort) => effort switch
    {
        "low" => Effort.Low,
        "high" => Effort.High,
        _ => Effort.Medium,
    };

    /// <summary>
    /// Applique <paramref name="instruction"/> à <paramref name="text"/>.
    /// Ne lève jamais : toute erreur revient en <see cref="AiRewriteResult"/> affichable.
    /// </summary>
    public async Task<AiRewriteResult> RewriteAsync(string text, string instruction, CancellationToken ct)
    {
        if (!_settings.Current.Ai.Enabled)
            return new(AiRewriteStatus.Disabled, Message: "La retouche IA est désactivée (Paramètres → IA).");
        if (string.IsNullOrWhiteSpace(text))
            return new(AiRewriteStatus.Failed, Message: "Rien à retoucher.");
        if (string.IsNullOrWhiteSpace(instruction))
            return new(AiRewriteStatus.Failed, Message: "Aucune instruction n'a été comprise.");

        var apiKey = _credentials.Load();
        if (apiKey is null)
            return new(AiRewriteStatus.NoKey, Message: "Aucune clé API — renseignez-la dans Paramètres → IA.");

        var model = _settings.Current.Ai.Model;
        // §7.16 : le CRAN de puissance, déduit de la paire (modèle, effort) — jamais
        // persisté sous ce nom, cf. AiPower.
        var niveau = AiPower.LevelOf(model, _settings.Current.Ai.Effort);
        // null ⇒ le champ `effort` est OMIS de la requête (cran 1 / Haiku). AiPower.EffortFor
        // replie SupportsEffort : la garde du piège 9 est impossible à contourner, même
        // avec un settings.json qui associerait Haiku à un effort élevé.
        var effort = AiPower.EffortFor(model, _settings.Current.Ai.Effort);
        var started = DateTime.UtcNow;

        // §13 : longueurs, modèle, cran et effort — JAMAIS le texte ni l'instruction. Le
        // cran et l'effort sont des CATÉGORIES, pas du contenu (même argument que `kind`
        // plus bas). Sans eux les crans 4 et 5, tous deux Opus, seraient indiscernables au
        // journal : une plainte « c'est lent » ou « ça a coûté cher » resterait
        // indiagnostiquable — l'angle mort exact qui a rendu l'Annexe D 113 invisible.
        _log.Info($"Retouche IA démarrée (cran {niveau}, modèle {model}, " +
                  $"effort {effort ?? "omis"}, texte {text.Length} car., " +
                  $"instruction {instruction.Length} car.).");

        // §7.15.6, piège 9 : la liste de modèles est COMMUNE aux trois réglages, donc la
        // retouche tombe sur Haiku dès que l'utilisateur descend au cran 1 — elle
        // n'échappait au 400 que par la grâce de son défaut (Sonnet 5). Sur Haiku : ni
        // effort, ni adaptatif. La retouche y perd le jugement du §7.12.4, ce que le
        // libellé du cran annonce (« corrections mécaniques, pas de réécriture ») ;
        // l'alternative serait de retirer Haiku de la liste, plus brutal pour la
        // correction qui en a besoin.
        var rewriteFormat = new JsonOutputFormat { Schema = ParseSchema(AiRewriteService.RewriteSchemaJson) };
        ThinkingConfigParam? rewriteThinking = null;
        OutputConfig rewriteOutput = new() { Format = rewriteFormat };
        if (effort is not null)
        {
            rewriteThinking = new ThinkingConfigAdaptive();
            rewriteOutput = new OutputConfig { Effort = ToEffort(effort), Format = rewriteFormat };
        }

        try
        {
            var response = await GetClient(apiKey).Messages.Create(new MessageCreateParams
            {
                Model = model,
                // ATTENTION : ce plafond couvre le raisonnement ET la réponse. Depuis le
                // passage au thinking adaptatif, 4096 pouvait tronquer une retouche de
                // texte long dont le modèle décide de bien réfléchir. §7.16 : il monte
                // donc avec l'effort — à 8192, le cran 5 rendrait un JSON coupé net.
                MaxTokens = AiPower.MaxTokensFor(effort),
                // Correction du 26/07/2026 (test terrain, §7.12.4) : la première version
                // coupait le raisonnement et tournait en effort « low », pour la latence.
                // Résultat mesuré sur une vraie demande — « améliore mon message tel un
                // senior prompt engineer » a produit une simple compression, plus floue
                // que l'original. Une retouche qui demande du JUGEMENT (améliorer,
                // enrichir, reformuler pour un public) est superficielle à ce réglage.
                // Le thinking ADAPTATIF résout les deux cas d'un coup : le modèle décide
                // lui-même, donc « corrige les fautes » reste quasi instantané pendant
                // qu'« améliore ce message » obtient la profondeur qu'il demande.
                Thinking = rewriteThinking,
                OutputConfig = rewriteOutput,
                System = AiRewriteService.SystemPrompt,
                // §7.12.2, Annexe D 147 : balises à nonce tiré ICI, par appel — le TEXTE et
                // l'INSTRUCTION sortent d'un micro ou d'une sélection tierce, un `</texte>`
                // qu'ils contiendraient ne referme rien qu'un nonce imprévisible délimite.
                Messages =
                [
                    new()
                    {
                        Role = Role.User,
                        Content = AiRewriteService.BuildRewriteMessage(text, instruction, AiRewriteService.NewNonce()),
                    },
                ],
            }, ct).ConfigureAwait(false);

            var elapsed = (DateTime.UtcNow - started).TotalSeconds;

            if (response.StopReason == "refusal")
            {
                _log.Info($"Retouche IA refusée par le modèle ({elapsed:F1} s).");
                return new(AiRewriteStatus.Refused,
                    Message: "Le modèle a refusé cette demande.");
            }

            var raw = ExtractText(response);
            if (string.IsNullOrWhiteSpace(raw))
            {
                _log.Warn($"Retouche IA : réponse vide (stop_reason={response.StopReason}).");
                return new(AiRewriteStatus.Failed, Message: "Réponse vide du modèle.");
            }

            // Troncature : mieux vaut le dire que livrer une phrase coupée en deux.
            //
            // Correction du 28/07/2026 (§7.16, Annexe D 122) — ce test était placé APRÈS
            // TryReadOutput. Or une sortie tronquée est d'abord un JSON coupé en plein
            // milieu : le schéma échouait le premier, l'utilisateur lisait « Réponse
            // inattendue du modèle » et le journal accusait le SCHÉMA. Le défaut était
            // inatteignable tant que la retouche tournait à 8192 sur Sonnet ; il devient
            // courant au cran 5, où le raisonnement mange le budget. Diagnostiquer la
            // cause à côté est le mode de panne exact de l'Annexe D 113 — l'ordre est
            // corrigé avant de rendre le cran atteignable.
            if (response.StopReason == "max_tokens")
            {
                _log.Warn($"Retouche IA : sortie tronquée (max_tokens atteint au cran {niveau}, " +
                          $"plafond {AiPower.MaxTokensFor(effort)}).");
                return new(AiRewriteStatus.Failed,
                    Message: niveau >= 4
                        ? "Texte trop long à ce niveau de puissance — redescendez d'un cran à la molette."
                        : "Le texte est trop long pour être retouché d'un coup.");
            }

            if (!AiRewriteService.TryReadOutput(raw, out var rewritten, out var kind))
            {
                _log.Warn("Retouche IA : réponse illisible (schéma non respecté).");
                return new(AiRewriteStatus.Failed, Message: "Réponse inattendue du modèle.");
            }

            var usage = response.Usage;
            // §13 : la NATURE du travail est journalisable — c'est une catégorie, pas du
            // contenu. Elle explique la branche de remise qui suivra (§7.13.4).
            _log.Info($"Retouche IA terminée en {elapsed:F1} s au cran {niveau} — " +
                      $"{rewritten.Length} car., " +
                      $"nature {(kind == AiOutputKind.Draft ? "rédaction" : "retouche")}, " +
                      $"{usage?.InputTokens ?? 0} tokens entrée / {usage?.OutputTokens ?? 0} sortie" +
                      $"{ThinkingSuffix(usage)}.");
            return AiRewriteResult.Ok(rewritten, kind);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _log.Info("Retouche IA annulée.");
            return new(AiRewriteStatus.Cancelled);
        }
        catch (Exception ex)
        {
            return Classify(ex, "Retouche IA");
        }
    }

    /// <summary>
    /// §7.13.7 — répond à <paramref name="question"/>, sans texte de départ. Même échelle
    /// de puissance que la retouche (§7.16) : c'est le même geste, le même raccourci et la
    /// même attente devant le badge.
    ///
    /// Rend toujours <see cref="AiOutputKind.Draft"/>. Ce n'est pas une commodité : la
    /// remise du §7.13.4 lit ce champ pour décider d'un ÉCRASEMENT de texte, et une
    /// réponse n'a par construction rien à écraser — il n'y avait pas de sélection.
    /// Ne lève jamais : toute erreur revient en résultat affichable.
    /// </summary>
    public async Task<AiRewriteResult> AskAsync(string question, byte[]? imageJpeg, CancellationToken ct)
    {
        if (!_settings.Current.Ai.Enabled)
            return new(AiRewriteStatus.Disabled, Message: "La retouche IA est désactivée (Paramètres → IA).");
        if (string.IsNullOrWhiteSpace(question))
            return new(AiRewriteStatus.Failed, Message: "Aucune question n'a été comprise.");

        var apiKey = _credentials.Load();
        if (apiKey is null)
            return new(AiRewriteStatus.NoKey, Message: "Aucune clé API — renseignez-la dans Paramètres → IA.");

        var model = _settings.Current.Ai.Model;
        var niveau = AiPower.LevelOf(model, _settings.Current.Ai.Effort);
        var effort = AiPower.EffortFor(model, _settings.Current.Ai.Effort);
        // §7.13.7 : le raisonnement suit le CRAN, il n'est plus armé du seul fait qu'un
        // effort existe. GARDE-FOU et non gain de temps — mesuré depuis (Annexe D 133), la
        // pensée d'une question vaut 0 jeton au cran 3 et 30 au cran 5 : le modèle décline
        // de lui-même. Ce qui fait attendre, c'est la LONGUEUR de la réponse, traitée dans
        // le prompt. La coupure passe SOUS le cran 3 : le §7.16.2 ne bouge pas.
        bool raisonne = effort is not null && AiPower.ThinksAt(niveau);
        var started = DateTime.UtcNow;

        // §13 : longueur, modèle, cran, effort — JAMAIS la question ni la réponse. Le
        // POIDS de la pièce jointe est journalisable au même titre (§7.13.9) ; ses pixels,
        // jamais.
        _log.Info($"Question IA démarrée (cran {niveau}, modèle {model}, " +
                  $"effort {effort ?? "omis"}, " +
                  $"raisonnement {(effort is null ? "omis" : raisonne ? "adaptatif" : "coupé")}, " +
                  $"question {question.Length} car." +
                  $"{(imageJpeg is { Length: > 0 } ? $", image {imageJpeg.Length / 1024} Ko" : "")}).");

        // §7.15.6, piège 9 : sur Haiku (cran 1), ni effort ni thinking — l'API les refuse.
        var askFormat = new JsonOutputFormat { Schema = ParseSchema(AiRewriteService.AskSchemaJson) };
        ThinkingConfigParam? askThinking = null;
        OutputConfig askOutput = new() { Format = askFormat };
        if (effort is not null)
        {
            askThinking = raisonne ? new ThinkingConfigAdaptive() : new ThinkingConfigDisabled();
            askOutput = new OutputConfig { Effort = ToEffort(effort), Format = askFormat };
        }

        // §7.13.9, décision §2.3-12 : l'appel est isolé dans une fonction locale parce
        // qu'il peut être rejoué UNE fois, sans image, sur un refus 400. Tout le reste —
        // prompt, budget, cran, schéma — est identique d'un essai à l'autre : seule la
        // pièce jointe change, et le prompt qui la suit (AskSystemPromptFor).
        async Task<AiRewriteResult> Envoyer(byte[]? image)
        {
            var response = await GetClient(apiKey).Messages.Create(new MessageCreateParams
            {
                Model = model,
                MaxTokens = AiPower.MaxTokensFor(effort),
                Thinking = askThinking,
                OutputConfig = askOutput,
                // §7.13.9 : le prompt v2 dès qu'une image part — celui du §7.13.7 range
                // « l'écran de l'utilisateur » parmi ce que le modèle n'a pas, et ce
                // serait faux ici. Le choix est une fonction pure, testée sans réseau.
                System = AiRewriteService.AskSystemPromptFor(image),
                // La question est le message de l'utilisateur, pas une donnée délimitée :
                // ici elle EST la consigne, et elle vient bien de sa voix. Le bloc
                // <texte> du §7.12 n'a pas d'objet — il n'existe aucun tiers dont il
                // faudrait neutraliser le contenu. La pièce jointe du §7.13.9, elle, en
                // est un : cf. BuildAskContent.
                Messages = [new() { Role = Role.User, Content = BuildAskContent(question, image) }],
            }, ct).ConfigureAwait(false);

            var elapsed = (DateTime.UtcNow - started).TotalSeconds;

            if (response.StopReason == "refusal")
            {
                _log.Info($"Question IA refusée par le modèle ({elapsed:F1} s).");
                return new(AiRewriteStatus.Refused, Message: "Le modèle a refusé cette demande.");
            }

            var raw = ExtractText(response);
            if (string.IsNullOrWhiteSpace(raw))
            {
                _log.Warn($"Question IA : réponse vide (stop_reason={response.StopReason}).");
                return new(AiRewriteStatus.Failed, Message: "Réponse vide du modèle.");
            }

            // Annexe D 124 : la troncature se teste AVANT la lecture du schéma — un JSON
            // coupé en plein milieu échoue d'abord au schéma, et le journal accuserait
            // alors le mauvais coupable.
            if (response.StopReason == "max_tokens")
            {
                _log.Warn($"Question IA : sortie tronquée (max_tokens au cran {niveau}, " +
                          $"plafond {AiPower.MaxTokensFor(effort)}).");
                return new(AiRewriteStatus.Failed,
                    Message: "La réponse était trop longue pour être rendue d'un coup.");
            }

            // `kind` ignoré : le schéma ne le porte pas, et une réponse n'a rien à classer.
            if (!AiRewriteService.TryReadOutput(raw, out var answer, out _))
            {
                _log.Warn("Question IA : réponse illisible (schéma non respecté).");
                return new(AiRewriteStatus.Failed, Message: "Réponse inattendue du modèle.");
            }

            var usage = response.Usage;
            _log.Info($"Question IA terminée en {elapsed:F1} s au cran {niveau} — " +
                      $"réponse {answer.Length} car., " +
                      $"{usage?.InputTokens ?? 0} tokens entrée / {usage?.OutputTokens ?? 0} sortie" +
                      $"{ThinkingSuffix(usage)}.");
            return AiRewriteResult.Ok(answer, AiOutputKind.Draft);
        }

        try
        {
            return await Envoyer(imageJpeg).ConfigureAwait(false);
        }
        // Le TYPE de l'exception EST le code 400 : rien du corps de la réponse n'est lu
        // ici, pas davantage que dans `Classify` (§13). Une seule reprise, sans image —
        // la garde `dejaRepris` est portée par la structure, il n'existe qu'un rejeu.
        catch (AnthropicBadRequestException) when (
            AiRewriteService.ShouldRetryWithoutImage(400, imageJpeg is { Length: > 0 }, dejaRepris: false))
        {
            _log.Warn($"Question IA : refus (400) avec une image jointe " +
                      $"({imageJpeg!.Length / 1024} Ko) — une reprise, sans image (§7.13.9).");
            try
            {
                var repli = await Envoyer(null).ConfigureAwait(false);
                // Le bandeau « image non envoyée » ne se pose que sur une RÉPONSE ; un
                // second échec rend l'erreur normale du prestataire, sans mention.
                return repli.Status == AiRewriteStatus.Ok ? repli with { ImageOmitted = true } : repli;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                _log.Info("Question IA annulée.");
                return new(AiRewriteStatus.Cancelled);
            }
            catch (Exception ex)
            {
                return Classify(ex, "Question IA");
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _log.Info("Question IA annulée.");
            return new(AiRewriteStatus.Cancelled);
        }
        catch (Exception ex)
        {
            return Classify(ex, "Question IA");
        }
    }

    /// <summary>Bouton « Tester la clé » (§9.8). Appel minimal : c'est le seul moyen de
    /// distinguer une clé fausse d'un problème réseau AVANT le premier usage réel.</summary>
    public async Task<AiRewriteResult> TestKeyAsync(string apiKey, string model, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return new(AiRewriteStatus.NoKey, Message: "Saisissez d'abord une clé API.");

        // §7.15.6, piège 9 — le plus insidieux des trois points d'appel : avec Haiku
        // sélectionné, « Tester la clé » renvoyait 400 et annonçait donc une CLÉ INVALIDE
        // sur une clé parfaitement bonne. Le thinking reste coupé là où c'est accepté :
        // 16 jetons ne survivraient pas à un raisonnement (Opus 5 pense par défaut).
        ThinkingConfigParam? testThinking = null;
        OutputConfig? testOutput = null;
        if (AiRewriteService.SupportsEffort(model))
        {
            testThinking = new ThinkingConfigDisabled();
            testOutput = new OutputConfig { Effort = Effort.Low };
        }

        try
        {
            var response = await GetClient(apiKey.Trim()).Messages.Create(new MessageCreateParams
            {
                Model = model,
                MaxTokens = 16,
                Thinking = testThinking,
                OutputConfig = testOutput,
                Messages = [new() { Role = Role.User, Content = "Réponds exactement : OK" }],
            }, ct).ConfigureAwait(false);

            _log.Info($"Test de la clé API réussi (modèle {model}).");
            return AiRewriteResult.Ok(ExtractText(response) ?? "OK");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new(AiRewriteStatus.Cancelled);
        }
        catch (Exception ex)
        {
            return Classify(ex, "Test de clé API");
        }
    }

    /// <summary>
    /// Corrige <paramref name="text"/> — orthographe, homophones, accords, noms propres —
    /// sans le reformuler (§7.15). Ne lève jamais : l'appelant applique un fail-open
    /// strict, tout statut ≠ Ok laissant le texte d'origine poursuivre sa route.
    ///
    /// L'appelant est la fin de session (§7.15.1) : le délai dédié est donc borné ICI et
    /// pas seulement au niveau du client, et <paramref name="ct"/> porte l'annulation de
    /// la session (Échap pendant <c>Processing</c>).
    /// </summary>
    public async Task<AiRewriteResult> CorrectAsync(string text, CancellationToken ct)
    {
        var ai = _settings.Current.Ai;
        if (!ai.Enabled || !ai.AutoCorrect)
            return new(AiRewriteStatus.Disabled, Message: "La correction automatique est désactivée.");
        if (string.IsNullOrWhiteSpace(text))
            return new(AiRewriteStatus.Failed, Message: "Rien à corriger.");

        var apiKey = _credentials.Load();
        if (apiKey is null)
            return new(AiRewriteStatus.NoKey,
                Message: "Aucune clé API — renseignez-la dans Paramètres → IA.");

        var model = ai.AutoCorrectModel;
        int timeout = Math.Clamp(ai.AutoCorrectTimeoutSeconds, 5, 30);
        var terms = AiRewriteService.CollectVocabularyTerms(_settings.Current);
        var started = DateTime.UtcNow;

        // Le délai dédié ET l'annulation de la session, liés : Échap pendant Processing
        // doit abandonner l'appel et suivre le chemin d'annulation existant (§7.15.6,
        // piège 1) — la fin de session ne se bloque jamais sans borne.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(timeout));

        // §7.15.6, piège 9 : Haiku 4.5 refuse `effort` (400) et ne connaît pas le
        // thinking adaptatif — sur lui on n'envoie NI l'un NI l'autre. L'omission du
        // thinking y vaut « pas de raisonnement », qui est exactement le réglage voulu.
        var correctorFormat = new JsonOutputFormat { Schema = ParseSchema(AiRewriteService.CorrectorSchemaJson) };
        ThinkingConfigParam? correctorThinking = null;
        OutputConfig correctorOutput = new() { Format = correctorFormat };
        if (AiRewriteService.SupportsEffort(model))
        {
            correctorThinking = new ThinkingConfigDisabled();
            correctorOutput = new OutputConfig { Effort = Effort.Low, Format = correctorFormat };
        }

        try
        {
            var response = await GetClient(apiKey).Messages.Create(new MessageCreateParams
            {
                Model = model,
                // Sans raisonnement, la sortie ne fait guère plus que l'entrée : une
                // dictée plafonne à 55 s de parole (§4.4). 4096 couvre très largement,
                // et ce plafond ne partage pas son budget avec du thinking.
                MaxTokens = 4096,
                // §7.15.3, décision D3 — ici l'inverse du §7.12.4 est le bon réglage :
                // l'interdiction de reformuler est dans le PROMPT, pas dans la
                // profondeur de raisonnement, et la latence se paie à chaque dictée.
                Thinking = correctorThinking,
                OutputConfig = correctorOutput,
                System = AiRewriteService.CorrectorSystemPrompt,
                // §7.12.2, Annexe D 147 : nonce tiré ICI, par appel (cf. BuildCorrectorMessage).
                Messages = [new() { Role = Role.User, Content = AiRewriteService.BuildCorrectorMessage(text, terms, AiRewriteService.NewNonce()) }],
            }, cts.Token).ConfigureAwait(false);

            double ms = (DateTime.UtcNow - started).TotalMilliseconds;

            if (response.StopReason == "refusal")
            {
                _log.Info($"Correction IA refusée par le modèle ({ms:F0} ms).");
                return new(AiRewriteStatus.Refused, Message: "Le modèle a refusé cette correction.");
            }
            if (response.StopReason == "max_tokens")
            {
                _log.Warn("Correction IA : sortie tronquée (max_tokens atteint).");
                return new(AiRewriteStatus.Failed, Message: "Texte trop long pour être corrigé.");
            }

            var raw = ExtractText(response);
            // Le `kind` est IGNORÉ ici : le correcteur ne le produit pas (son schéma ne le
            // porte pas, §7.15.3) et n'aurait rien à classer — il n'a qu'une seule issue.
            if (string.IsNullOrWhiteSpace(raw) || !AiRewriteService.TryReadOutput(raw, out var corrected, out _))
            {
                _log.Warn($"Correction IA : réponse illisible (stop_reason={response.StopReason}).");
                return new(AiRewriteStatus.Failed, Message: "Réponse inattendue du modèle.");
            }

            if (!AiRewriteService.IsPlausibleCorrection(text, corrected))
            {
                // Le prompt interdit la reformulation ; ceci constate qu'elle a eu lieu
                // quand même. Fail-open : le texte brut de l'utilisateur poursuit sa route.
                _log.Warn($"Correction IA écartée : {text.Length} → {corrected.Length} caractères, " +
                          "ce n'est plus une correction (§7.15.3).");
                return new(AiRewriteStatus.Failed, Message: "Correction écartée (texte trop différent).");
            }

            var usage = response.Usage;
            // §10.3 / §13 : longueurs, durée, statut, modèle, tokens. JAMAIS le texte,
            // JAMAIS le prompt assemblé (il porte le vocabulaire de l'utilisateur).
            _log.Info($"Correction IA : {text.Length} → {corrected.Length} caractères en {ms:F0} ms " +
                      $"(Ok, modèle {model}, {terms.Count} termes, " +
                      $"{usage?.InputTokens ?? 0} tokens entrée / {usage?.OutputTokens ?? 0} sortie).");
            return AiRewriteResult.Ok(corrected);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Échap pendant Processing : la session suit son chemin d'annulation.
            _log.Info($"Correction IA annulée ({(DateTime.UtcNow - started).TotalMilliseconds:F0} ms).");
            return new(AiRewriteStatus.Cancelled);
        }
        catch (OperationCanceledException)
        {
            // NOTRE délai (§7.15.5). Silencieux côté utilisateur : au-delà, un texte brut
            // immédiat vaut mieux qu'un texte parfait en retard.
            _log.Info($"Correction IA : délai de {timeout} s dépassé — texte brut conservé.");
            return new(AiRewriteStatus.TimedOut, Message: "Correction trop lente — texte brut conservé.");
        }
        catch (Exception ex)
        {
            return Classify(ex, "Correction IA");
        }
    }

    /// <summary>Exceptions TYPÉES du SDK, de la plus spécifique à la plus générale.
    /// Aucun message d'exception brut n'est montré à l'utilisateur : il contiendrait
    /// des URL, des identifiants de requête, et parfois un fragment de la requête.</summary>
    private AiRewriteResult Classify(Exception ex, string what)
    {
        switch (ex)
        {
            case AnthropicUnauthorizedException:
                _log.Warn($"{what} : clé API refusée (401).");
                return new(AiRewriteStatus.NoKey,
                    Message: "Clé API refusée — vérifiez-la dans Paramètres → IA.");

            case AnthropicForbiddenException:
                _log.Warn($"{what} : accès refusé (403).");
                return new(AiRewriteStatus.NoKey,
                    Message: "Cette clé n'a pas accès à ce modèle.");

            case AnthropicRateLimitException:
                _log.Warn($"{what} : limite d'appels atteinte (429).");
                return new(AiRewriteStatus.RateLimited,
                    Message: "Limite d'appels atteinte — réessayez dans un instant.");

            case AnthropicNotFoundException:
                _log.Warn($"{what} : modèle introuvable (404).");
                return new(AiRewriteStatus.Failed,
                    Message: "Modèle indisponible — changez-le dans Paramètres → IA.");

            case Anthropic5xxException:
                _log.Warn($"{what} : service indisponible (5xx).");
                return new(AiRewriteStatus.Failed,
                    Message: "Service Claude momentanément indisponible.");

            case AnthropicIOException:
            case HttpRequestException:
                _log.Warn($"{what} : réseau injoignable.");
                return new(AiRewriteStatus.Offline,
                    Message: "Pas de connexion — la retouche IA nécessite Internet.");

            case TaskCanceledException:
            case TimeoutException:
                _log.Warn($"{what} : délai dépassé.");
                return new(AiRewriteStatus.TimedOut,
                    Message: "La retouche a pris trop de temps — annulée.");

            case AnthropicApiException api:
                _log.Warn($"{what} : erreur API ({api.GetType().Name}).");
                return new(AiRewriteStatus.Failed, Message: "Retouche impossible (erreur du service).");

            default:
                _log.Error($"{what} : échec inattendu", ex);
                return new(AiRewriteStatus.Failed, Message: "Retouche impossible.");
        }
    }

    private static Dictionary<string, JsonElement> ParseSchema(string json)
        => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    /// <summary>
    /// §13, Annexe D 132 — les jetons de RAISONNEMENT, quand l'API en rapporte.
    ///
    /// Sans eux, un appel de 11 s rendant douze jetons de réponse est indiagnostiquable :
    /// rien ne distingue « le modèle a pensé neuf secondes » de « le service a mis neuf
    /// secondes à répondre », et la latence reste une hypothèse à chaque fois. C'est
    /// exactement l'angle mort qui avait rendu l'Annexe D 113 invisible, transposé à la
    /// durée au lieu du statut.
    ///
    /// Une CATÉGORIE et un COMPTE, jamais du contenu : le raisonnement lui-même n'est ni lu
    /// ni journalisé. Omis quand l'API ne le renseigne pas — un « 0 » inventé se lirait
    /// comme « le modèle n'a pas pensé », qui est une affirmation, pas une absence.
    /// </summary>
    private static string ThinkingSuffix(Usage? usage)
    {
        var thinking = usage?.OutputTokensDetails?.ThinkingTokens;
        return thinking is null ? "" : $" (dont {thinking} de raisonnement)";
    }

    /// <summary>
    /// §7.13.9 — le contenu du message de la question. Fonction PURE, et c'est ce qui la
    /// rend testable : sans elle, la forme de la requête ne se vérifierait qu'en appelant
    /// l'API (doctrine <c>BuildInvocation</c>, Annexe D 92-93).
    ///
    /// Sans image, la CHAÎNE d'aujourd'hui — pas un tableau d'un seul bloc texte, qui
    /// changerait la requête de tous les appels sans image (§7.18.4). Avec image, les blocs
    /// de l'API Messages : l'image D'ABORD, la question ENSUITE. L'ordre n'est pas
    /// cosmétique — la voix est l'INSTRUCTION et doit fermer le message, l'image n'est
    /// qu'une donnée qu'elle commente, exactement comme la donnée délimitée précède la
    /// consigne au §7.12 (Annexe D 108).
    /// </summary>
    /// <param name="question">Ce que l'utilisateur a dicté ; jamais journalisé.</param>
    /// <param name="imageJpeg">La pièce jointe déjà encodée, ou <c>null</c>.</param>
    internal static MessageParamContent BuildAskContent(string question, byte[]? imageJpeg)
    {
        // Un tableau vide d'octets n'est PAS une image : sans cette borne, un encodage
        // raté ferait partir une requête d'une autre forme que celle d'aujourd'hui.
        if (imageJpeg is not { Length: > 0 })
            return question;

        return new List<ContentBlockParam>
        {
            new ImageBlockParam
            {
                Source = new Base64ImageSource
                {
                    Data = Convert.ToBase64String(imageJpeg),
                    MediaType = MediaType.ImageJpeg,
                },
            },
            new TextBlockParam { Text = question },
        };
    }

    /// <summary>Concatène les blocs de texte de la réponse. Le SDK expose une union :
    /// on ne garde que les TextBlock (il peut y avoir d'autres types de blocs).</summary>
    private static string? ExtractText(Message response)
    {
        if (response.Content is null) return null;
        var parts = response.Content
            .Select(b => b.Value)
            .OfType<TextBlock>()
            .Select(t => t.Text)
            .Where(t => !string.IsNullOrEmpty(t))
            .ToList();
        return parts.Count == 0 ? null : string.Join("", parts);
    }
}
