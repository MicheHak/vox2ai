// Services/OpenAiCompatProvider.cs — le prestataire « compatible OpenAI » (§7.18.4, plan 27).
//
// Un SEUL transport (`POST {base}/chat/completions`, HttpClient nu, aucune dépendance
// NuGet nouvelle) couvre OpenAI, Mistral, Groq, OpenRouter — et Ollama en local. Ce qui
// change d'un fournisseur à l'autre est une base URL et un identifiant de modèle SAISI :
// aucun identifiant tiers n'est écrit en dur ici (§7.18.6).
//
// L'essentiel du fichier est en fonctions PURES — la forme de la requête et la lecture
// tolérante de la réponse. C'est la doctrine du dépôt : ce qui décide de la forme d'un
// envoi réseau se teste sans réseau (Annexe D 92/93), l'appel HTTP lui-même n'est jamais
// la preuve de quoi que ce soit. Les prompts et les schémas restent sur la façade
// AiRewriteService, partagés par tous les prestataires (§7.18.2).
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using VoxLocal.Models;

namespace VoxLocal.Services;

/// <summary>
/// §7.18.4 — le transport générique « compatible OpenAI » : un POST sur
/// <c>{base}/chat/completions</c>, une clé FACULTATIVE, aucun identifiant de modèle en
/// dur. Les fonctions pures de mise en forme et de lecture sont juste en dessous ; les
/// quatre appels d'<see cref="IAiProvider"/> les enchaînent, et rien de plus.
/// </summary>
// CA1001 — même motif qu'AnthropicApiProvider : ce type est détenu par le singleton
// AiRewriteService, lui-même référencé sans possession par six types. Le rendre
// IDisposable propagerait CA1001 à la façade puis à chacun d'eux. _client vit le temps du
// processus (reconstruit au changement de clé ou de base URL, cf. InvalidateClient).
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "Détenu par le singleton AiRewriteService (six porteurs sans possession) : IDisposable cascaderait CA1001 sur chacun. _client vit le temps du processus.")]
public sealed class OpenAiCompatProvider : IAiProvider
{
    /// <summary>L'identifiant de <c>ai.provider</c> et celui du fichier de clé
    /// (§7.18.7) — un seul, quel que soit le fournisseur derrière la base URL.</summary>
    public const string ProviderId = "openai-compat";

    /// <summary>
    /// Plafond de sortie commun aux trois usages (§7.18.4.4). Ni effort ni raisonnement
    /// n'existent ici : le budget ne se partage avec rien, et une dictée plafonne à 55 s
    /// de parole (§4.4). 4096 couvre très largement — c'est déjà le plafond de la
    /// correction chez Anthropic, où il n'a jamais tronqué.
    /// </summary>
    private const int MaxTokensParDefaut = 4096;

    /// <summary>
    /// §7.18.4.2 (constat AST-12) — plafond d'OCTETS de toute réponse de ce transport,
    /// succès comme erreur : <b>4 MiB</b>. Le budget de jetons ci-dessus est une demande
    /// adressée à un tiers, pas une limite locale — l'adresse du service est saisie par
    /// l'utilisateur, et un serveur en panne, mal réglé ou hostile répond ce qu'il veut.
    /// La justification du nombre est dans la spec : le plus haut budget de jetons que le
    /// produit demande tient dans quelques centaines de kilo-octets d'UTF-8, enveloppe
    /// JSON comprise ; 4 MiB laisse plus d'un ordre de grandeur au-dessus de toute
    /// réponse légitime tout en gardant la mémoire du processus hors de portée.
    /// </summary>
    internal const int MaxReponseOctets = 4 * 1024 * 1024;

    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly CredentialStore _credentials;
    /// <summary>Injecté par les TESTS uniquement (§7.18.5 : la suite n'atteint jamais le
    /// réseau). Nul en production ⇒ pile HTTP par défaut.</summary>
    private readonly HttpMessageHandler? _handler;

    private readonly object _clientGate = new();
    private HttpClient? _client;

    public OpenAiCompatProvider(Logger log, SettingsService settings, CredentialStore credentials,
        HttpMessageHandler? handler = null)
    {
        _log = log;
        _settings = settings;
        _credentials = credentials;
        _handler = handler;
    }

    public string Id => ProviderId;

    /// <summary>§7.18.8 — le nom que lisent les consentements. Il ne nomme AUCUN
    /// fournisseur : derrière la même base URL il y a OpenAI, Mistral, Groq, OpenRouter
    /// ou un Ollama local, et l'utilisateur seul sait lequel. Constante pour la même
    /// raison que chez le prestataire de référence : nommer sans instancier (§9.8).</summary>
    public const string ProviderDisplayName = "Compatible OpenAI";

    public string DisplayName => ProviderDisplayName;

    /// <summary>§7.18.4 — échelle de puissance OUI sur le seul préréglage qui en porte une
    /// (OpenAI, §7.16.2 — révision du 28/08/2026), NON ailleurs ; sortie structurée
    /// garantie NON (d'où <see cref="WithJsonInstruction"/> et
    /// <see cref="ExtractJsonObject"/>) ; clé FACULTATIVE (Ollama n'en a pas). Calculée à
    /// chaque lecture : le préréglage change dans les Paramètres sans reconstruire le
    /// prestataire, et c'est ce prédicat que la molette consulte (§7.16.4).
    ///
    /// <para>Plan 28 (§7.13.9, décision §2.4-15) : les IMAGES suivent le même principe —
    /// vraies sur le seul préréglage VÉRIFIÉ
    /// (<see cref="SettingsBounds.CompatPresetSupportsImages"/>, 31/08/2026), sinon
    /// exactement la valeur de l'attestation de l'utilisateur. Deux entrées, aucune autre :
    /// ni l'identifiant du prestataire, ni le modèle saisi.</para>
    /// </summary>
    public AiProviderCapabilities Capabilities => new(
        SupportsPowerScale: AiPower.HasCompatScale(_settings.Current.Ai.Compat.Preset),
        GuaranteedStructuredOutput: false, KeyOptional: true,
        SupportsImages: SupportsImagesFor(_settings.Current.Ai.Compat),
        // §7.20.1 : le PRÉRÉGLAGE, jamais le prestataire ni la présence d'une clé — les
        // cinq préréglages partagent UN fichier de clé (§7.18.7), si bien qu'un test sur
        // « une clé existe » enverrait une clé Mistral à api.openai.com (Annexe D 177).
        SupportsSpeech: SettingsBounds.CompatPresetSupportsSpeech(
            _settings.Current.Ai.Compat.Preset));

    /// <summary>
    /// §7.13.9 (plan 28, décisions §2.4-15 et §2.4-16) — la capacité « images » en fonction
    /// PURE des seuls réglages compatibles : le préréglage vérifié la donne d'office,
    /// partout ailleurs c'est l'ATTESTATION de l'utilisateur, et rien d'autre. Extraite
    /// parce que c'est elle qui décide si des PIXELS partent sur le réseau — la règle du
    /// dépôt veut qu'une telle décision se prenne en défaut sans clé et sans réseau
    /// (doctrine <c>BuildInvocation</c>, Annexe D 92/93).
    /// </summary>
    internal static bool SupportsImagesFor(CompatProviderSettings compat)
        => SettingsBounds.CompatPresetSupportsImages(compat.Preset) || compat.ImagesAttested;

    /// <summary>
    /// §7.18.4.2 — activé ET modèle saisi ET (clé présente OU base URL en boucle locale).
    /// Le dernier terme est ce qui rend Ollama utilisable sans clé sans pour autant
    /// laisser partir une requête nue vers un service distant, où l'absence de clé n'est
    /// jamais un choix mais un oubli.
    /// </summary>
    public bool IsAvailable => IsUsable(_settings.Current.Ai, _credentials.HasKey(ProviderId));

    /// <summary>
    /// §7.18.4.2 — la disponibilité en fonction PURE : les deux seules entrées sont les
    /// réglages et « une clé existe-t-elle ». Elle est extraite d'<see cref="IsAvailable"/>
    /// parce que c'est elle qui décide d'un ENVOI RÉSEAU — la règle du dépôt veut qu'une
    /// telle décision se prenne en défaut sans clé, sans magasin et sans réseau
    /// (doctrine <c>BuildInvocation</c>, Annexe D 92/93).
    ///
    /// <para>Le terme « boucle locale » est ce qui rend Ollama utilisable sans clé sans
    /// pour autant laisser partir une requête nue vers un service distant, où l'absence
    /// de clé n'est jamais un choix mais un oubli.</para>
    /// </summary>
    internal static bool IsUsable(AiSettings ai, bool hasKey)
        => ai.Enabled
           && !string.IsNullOrWhiteSpace(ai.Compat.Model)
           && (hasKey || IsLoopbackBase(ai.Compat.BaseUrl));

    /// <summary>
    /// §7.18.4.2 — la base URL désigne-t-elle la machine de l'utilisateur ? Fonction
    /// PURE : <see cref="Uri.IsLoopback"/> connaît <c>localhost</c>, <c>127.0.0.0/8</c>
    /// et <c>::1</c>, ce qu'une comparaison de chaînes raterait une fois sur deux.
    /// Ce qui ne s'analyse pas est FAUX — une base URL douteuse ne gagne pas le droit
    /// de partir sans clé.
    /// </summary>
    internal static bool IsLoopbackBase(string baseUrl)
        => !string.IsNullOrWhiteSpace(baseUrl)
           && Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri)
           && uri.IsLoopback;

    /// <summary>
    /// §7.15.3 — le modèle de la correction automatique, en fonction PURE : le « modèle
    /// rapide » s'il est renseigné, SINON le modèle principal (Annexe D 163). Le champ est
    /// facultatif et la correction tourne à chaque dictée : la laisser partir sur un
    /// modèle vide la ferait échouer en 404 à chaque fois, silencieusement (fail-open,
    /// §7.15). Le repli est donc la règle, pas un rattrapage.
    ///
    /// <para>Aucun identifiant tiers en dur ici, ni ailleurs (§7.18.6, §2.1.2 du plan) :
    /// les deux champs sont saisis par l'utilisateur, et un prestataire sans modèle n'est
    /// pas <see cref="IsUsable"/> — donc ne corrige rien du tout.</para>
    /// </summary>
    internal static string ModelForCorrection(CompatProviderSettings compat)
        => string.IsNullOrWhiteSpace(compat.FastModel) ? compat.Model : compat.FastModel;

    /// <summary>§7.16.2 — l'effort réellement envoyé pour la retouche et la question :
    /// celui du cran sur le préréglage OpenAI, RIEN ailleurs (un <c>reasoning_effort</c>
    /// fait répondre 400 à qui ne le connaît pas). Fonction pure, pendant exact
    /// d'<see cref="AiPower.EffortFor"/> chez Anthropic.</summary>
    internal static string? EffortFor(CompatProviderSettings compat)
        => AiPower.CompatEffortFor(compat.Preset, compat.Effort);

    /// <summary>§7.15.3 (D3) — la correction tourne à chaque dictée : l'effort le plus bas
    /// de l'échelle, jamais celui de la molette ; omis sans échelle.</summary>
    internal static string? CorrectionEffortFor(CompatProviderSettings compat)
        => AiPower.HasCompatScale(compat.Preset) ? "low" : null;

    /// <summary>§7.18.4.4 — le plafond de sortie suit l'effort comme chez Claude (le
    /// raisonnement compte dans <c>max_completion_tokens</c>, un cran élevé rendrait sinon un
    /// JSON coupé) ; sans effort, le plafond historique.</summary>
    internal static int BudgetFor(string? effort)
        => effort is null ? MaxTokensParDefaut : AiPower.MaxTokensFor(effort);

    /// <summary>
    /// §7.18.4.1 (audit Astra, 11/09/2026 — constat AST-11) : <b>l'instantané d'un
    /// appel</b>. Adresse de base, préréglage, modèle, clé et capacités sont capturés
    /// ENSEMBLE au début de l'appel et ne sont plus relus ensuite.
    ///
    /// <para>Sans lui, <c>PostAsync</c> relisait <c>_settings.Current</c> — à l'entrée
    /// pour l'adresse, plus loin pour le préréglage, et une TROISIÈME fois sur la reprise
    /// sans image du §7.13.9. Un changement de prestataire pendant la préparation d'une
    /// requête pouvait donc envoyer la clé de l'un à l'adresse de l'autre : le défaut déjà
    /// vécu en sens inverse au §7.20 (une clé Mistral partie vers api.openai.com).</para>
    /// </summary>
    internal readonly record struct CompatCall(
        string BaseUrl, string Preset, string Model, string? ApiKey, AiProviderCapabilities Capabilities);

    /// <summary>§7.18.4.1 — l'instantané de CET appel, pris en une seule lecture des
    /// réglages. Le modèle et la clé sont passés par l'appelant : le test de clé (§9.8)
    /// emploie la SAISIE en cours, pas ce qui est enregistré.</summary>
    private CompatCall Snapshot(string model, string? apiKey)
    {
        var compat = _settings.Current.Ai.Compat;
        return new CompatCall(compat.BaseUrl, compat.Preset, model, apiKey, Capabilities);
    }

    /// <summary>
    /// §7.18.4.1 — le handler de production, et la politique de REDIRECTION qui va avec :
    /// <c>AllowAutoRedirect = false</c>. Une adresse sûre au départ ne garantit pas la
    /// destination — un <c>301</c>, <c>302</c>, <c>307</c> ou <c>308</c> rejouerait la
    /// requête, clé et corps compris, vers une AUTRE origine, éventuellement en clair.
    /// Une réponse <c>3xx</c> est donc une erreur de configuration, rendue comme telle par
    /// le mapping du §7.18.5.
    ///
    /// <para>La vérification TLS n'est JAMAIS désactivée : aucun
    /// <c>ServerCertificateCustomValidationCallback</c> n'est posé ici, et ce test fait
    /// partie de la preuve du constat AST-11.</para>
    /// </summary>
    internal static HttpClientHandler CreateTransportHandler()
        => new() { AllowAutoRedirect = false };

    /// <summary>§7.18.2 — la clé ou la base URL vient de changer : le client mis en cache
    /// tient un pool de connexions vers l'ANCIEN service. L'oublier sans le libérer
    /// laisserait une socket vivante à chaque enregistrement des Paramètres.</summary>
    public void InvalidateClient()
    {
        lock (_clientGate)
        {
            _client?.Dispose();
            _client = null;
        }
    }

    /// <summary>
    /// Un client pour tout le prestataire (§7.18.4) : en construire un par appel épuise
    /// les ports éphémères, c'est le piège classique d'<c>HttpClient</c>.
    ///
    /// <c>Timeout</c> INFINI, délibérément : le délai utile n'est pas le même selon
    /// l'usage — 30 s par défaut pour la retouche (§7.12), 10 s pour la correction
    /// (§7.15.5) — et un client partagé ne peut porter qu'une valeur. Chaque appel tient
    /// donc SON délai par <see cref="CancellationTokenSource.CancelAfter(TimeSpan)"/>,
    /// ce qui donne en prime un <c>TimedOut</c> distinguable d'une annulation.
    /// </summary>
    private HttpClient Client()
    {
        lock (_clientGate)
        {
            if (_client is not null) return _client;
            // §7.18.4.1 : en production, le handler REFUSE les redirections. Un handler
            // injecté est un double de test — il est terminal, il n'en suit aucune.
            var client = _handler is null
                ? new HttpClient(CreateTransportHandler(), disposeHandler: true)
                : new HttpClient(_handler, disposeHandler: false);
            client.Timeout = Timeout.InfiniteTimeSpan;
            // §7.18.4.2 (AST-12) : le plafond d'octets, posé AVANT le premier envoi — la
            // propriété se verrouille dès la première requête, et la poser après ne lève
            // rien qui le signalerait. Il vaut pour TOUT ce qui passe par ce client, corps
            // d'erreur et handler injecté par les tests compris : une limite qui ne vaut
            // que sur le chemin nominal ne protège de rien.
            client.MaxResponseContentBufferSize = MaxReponseOctets;
            _client = client;
            return client;
        }
    }

    /// <summary>
    /// §7.18.4 — l'URL d'appel à partir de la base saisie. La barre finale est le piège
    /// classique de ce genre de champ : l'utilisateur colle indifféremment
    /// <c>https://…/v1</c> ou <c>https://…/v1/</c>, et un double slash fait répondre 404
    /// à certains fournisseurs. Elle est donc normalisée ici, une fois, plutôt qu'espérée
    /// dans le champ.
    ///
    /// Une base vide rend une chaîne vide : elle n'est pas une erreur à ce niveau, c'est
    /// un prestataire non configuré — la disponibilité (§7.18.4.2) le tranche ailleurs.
    /// </summary>
    internal static string BuildEndpoint(string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) return "";
        var normalisee = baseUrl.Trim().TrimEnd('/');
        return normalisee.Length == 0 ? "" : normalisee + "/chat/completions";
    }

    /// <summary>
    /// §7.18.4 — le corps de la requête, et rien de plus. Trois absences sont
    /// DÉLIBÉRÉES, chacune tranchée au §2.1.3 du plan 27 :
    ///
    /// - pas de <c>response_format</c> : son support est inégal et certains fournisseurs
    ///   répondent 400 ; la consigne JSON passe par le prompt système
    ///   (<see cref="WithJsonInstruction"/>) ;
    /// - <c>max_tokens</c>, le nom le plus largement accepté par les implémentations
    ///   compatibles — SAUF sur le préréglage OpenAI (<paramref name="completionTokens"/>),
    ///   dont les modèles à raisonnement le refusent et exigent
    ///   <c>max_completion_tokens</c> (révision du 28/08/2026) ;
    /// - <c>reasoning_effort</c> seulement quand <paramref name="reasoningEffort"/> est
    ///   renseigné, c'est-à-dire sur un préréglage à échelle (§7.16.2) ;
    /// - pas de <c>temperature</c> : un défaut de fournisseur bien réglé vaut mieux
    ///   qu'une valeur choisie à l'aveugle pour cinq API différentes.
    ///
    /// §7.13.9 — <paramref name="imageJpeg"/> ajoute la pièce jointe image. Le
    /// <c>content</c> du message utilisateur ne devient un <b>tableau de parties</b>
    /// (<c>text</c> puis <c>image_url</c> en data-URL base64) que dans ce cas : sans
    /// image, le corps ci-dessus est préservé <b>octet à octet</b>, ce qu'un test
    /// d'égalité littérale vérifie. Toujours pas de <c>detail</c> : son support est
    /// inégal chez les « compatibles », et il n'apporte rien qu'on sache mesurer.
    /// </summary>
    internal static string BuildChatBody(string model, string system, string user, int maxTokens,
        bool completionTokens = false, string? reasoningEffort = null, byte[]? imageJpeg = null)
    {
        using var flux = new MemoryStream();
        using (var ecrivain = new Utf8JsonWriter(flux))
        {
            ecrivain.WriteStartObject();
            ecrivain.WriteString("model", model);

            ecrivain.WriteStartArray("messages");
            ecrivain.WriteStartObject();
            ecrivain.WriteString("role", "system");
            ecrivain.WriteString("content", system);
            ecrivain.WriteEndObject();
            ecrivain.WriteStartObject();
            ecrivain.WriteString("role", "user");
            // Un tableau vide d'octets n'est pas une image : il ne doit RIEN changer au
            // corps, sinon un encodage raté ferait partir une requête d'une autre forme.
            if (imageJpeg is { Length: > 0 })
            {
                ecrivain.WriteStartArray("content");
                ecrivain.WriteStartObject();
                ecrivain.WriteString("type", "text");
                ecrivain.WriteString("text", user);
                ecrivain.WriteEndObject();
                ecrivain.WriteStartObject();
                ecrivain.WriteString("type", "image_url");
                ecrivain.WriteStartObject("image_url");
                ecrivain.WriteString("url", "data:image/jpeg;base64," + Convert.ToBase64String(imageJpeg));
                ecrivain.WriteEndObject();
                ecrivain.WriteEndObject();
                ecrivain.WriteEndArray();
            }
            else
            {
                ecrivain.WriteString("content", user);
            }
            ecrivain.WriteEndObject();
            ecrivain.WriteEndArray();

            ecrivain.WriteNumber(completionTokens ? "max_completion_tokens" : "max_tokens", maxTokens);
            if (reasoningEffort is not null)
                ecrivain.WriteString("reasoning_effort", reasoningEffort);
            ecrivain.WriteEndObject();
        }
        return Encoding.UTF8.GetString(flux.ToArray());
    }

    /// <summary>
    /// §7.18.4.3 — la sortie structurée du pauvre : faute de schéma imposable, la
    /// consigne JSON est ajoutée au prompt système, en dernier, là où elle est le plus
    /// difficile à noyer. Le schéma partagé de la façade est repris tel quel : un seul
    /// schéma par usage, quel que soit le prestataire (§7.18.2).
    ///
    /// Ce n'est qu'une CONSIGNE, jamais une garantie — d'où
    /// <see cref="ExtractJsonObject"/> à la lecture, puis les gardes existantes
    /// (<see cref="AiRewriteService.TryReadOutput"/>,
    /// <see cref="AiRewriteService.IsPlausibleCorrection"/>) comme dernier filet.
    /// </summary>
    internal static string WithJsonInstruction(string systemPrompt, string schemaJson)
    {
        var consigne = """
            FORMAT DE LA RÉPONSE — impératif : réponds UNIQUEMENT par un objet JSON
            conforme à ce schéma, sans texte autour, sans préambule, sans commentaire et
            sans bloc de code.
            """;
        return systemPrompt.TrimEnd() + "\n\n" + consigne + "\n\n" + schemaJson.Trim();
    }

    /// <summary>
    /// §7.18.4.3 — extrait le premier objet <c>{…}</c> ÉQUILIBRÉ d'une réponse en texte
    /// libre. C'est le motif éprouvé d'<see cref="ActionService.TryReadJson"/>, repris
    /// ici parce que le mode de panne est le même : un modèle sans sortie structurée
    /// garantie encadre volontiers son JSON d'un « Voici… » ou d'un bloc de code.
    ///
    /// Ce qui n'est pas récupérable est rendu FAUX, jamais deviné : l'appelant a un
    /// chemin d'échec propre (§7.18.5), inventer une retouche serait pire que ne rien
    /// rendre.
    /// </summary>
    internal static bool ExtractJsonObject(string raw, out string json)
    {
        json = "";
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var texte = raw.Trim();
        int cloture = texte.IndexOf("```", StringComparison.Ordinal);
        if (cloture >= 0)
        {
            int debut = texte.IndexOf('\n', cloture);
            int fin = texte.LastIndexOf("```", StringComparison.Ordinal);
            if (debut > 0 && fin > debut) texte = texte[(debut + 1)..fin].Trim();
        }

        int ouvrante = texte.IndexOf('{');
        if (ouvrante < 0) return false;

        int profondeur = 0;
        bool dansChaine = false, echappe = false;
        for (int i = ouvrante; i < texte.Length; i++)
        {
            char c = texte[i];
            if (echappe) { echappe = false; continue; }
            if (c == '\\' && dansChaine) { echappe = true; continue; }
            if (c == '"') { dansChaine = !dansChaine; continue; }
            if (dansChaine) continue;
            if (c == '{') profondeur++;
            else if (c == '}' && --profondeur == 0)
            {
                var candidat = texte[ouvrante..(i + 1)];
                try
                {
                    using var doc = JsonDocument.Parse(candidat);
                }
                catch (JsonException) { return false; }
                json = candidat;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// §7.18.4.3 — lit la réponse d'un <c>chat/completions</c> : le texte rendu et la
    /// raison d'arrêt. Tolérante par construction — le fournisseur derrière la base URL
    /// est inconnu au moment où ce code est écrit, et la seule chose sur laquelle on
    /// puisse compter est la forme canonique <c>choices[0].message.content</c>.
    ///
    /// Rend FAUX plutôt que de deviner : JSON illisible, <c>choices</c> absent ou vide
    /// (le fournisseur a répondu 200 sans rien produire), <c>content</c> absent, non
    /// textuel (appel d'outil) ou blanc. <paramref name="finishReason"/> est renseignée
    /// DÈS QU'ELLE EST LISIBLE, y compris sur un retour faux : c'est elle qui distingue
    /// une réponse vide d'une réponse tronquée, et l'appelant a un message différent
    /// pour chacune (§7.18.5).
    /// </summary>
    internal static bool TryReadChatOutput(string json, out string text, out string finishReason)
    {
        text = "";
        finishReason = "";
        if (string.IsNullOrWhiteSpace(json)) return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("choices", out var choix)
                || choix.ValueKind != JsonValueKind.Array
                || choix.GetArrayLength() == 0)
                return false;

            var premier = choix[0];
            if (premier.TryGetProperty("finish_reason", out var raison)
                && raison.ValueKind == JsonValueKind.String)
                finishReason = raison.GetString() ?? "";

            if (!premier.TryGetProperty("message", out var message)
                || message.ValueKind != JsonValueKind.Object
                || !message.TryGetProperty("content", out var contenu)
                || contenu.ValueKind != JsonValueKind.String)
                return false;

            var valeur = contenu.GetString();
            if (string.IsNullOrWhiteSpace(valeur)) return false;

            text = valeur;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// §7.18.5 — le mapping PUR d'un code HTTP vers l'issue affichable, pendant exact du
    /// <c>Classify()</c> d'Anthropic : même enum à l'arrivée, mêmes tournures françaises,
    /// pour que l'utilisateur ne voie aucune différence selon son prestataire.
    ///
    /// Le message ne peut pas fuiter le corps de la réponse : il n'entre pas ici. C'est
    /// délibéré (§13) — un corps d'erreur de fournisseur inconnu peut porter l'URL
    /// appelée, donc parfois la clé, et il finirait à l'écran ou au journal. De même,
    /// aucun code HTTP n'est cité : le §13 proscrit le jargon dans l'interface.
    ///
    /// Le cas par défaut (400, 422, 413…) est volontairement large : un fournisseur
    /// « compatible » refuse la demande de façons qu'on ne peut pas énumérer d'avance, et
    /// la cause utile est presque toujours la même — modèle ou adresse mal saisis.
    /// </summary>
    internal static (AiRewriteStatus Status, string Message) MapStatus(HttpStatusCode code)
        => (int)code switch
        {
            401 => (AiRewriteStatus.NoKey,
                "Clé API refusée — vérifiez-la dans Paramètres → IA."),
            403 => (AiRewriteStatus.NoKey,
                "Cette clé n'a pas accès à ce modèle."),
            429 => (AiRewriteStatus.RateLimited,
                "Limite d'appels atteinte — réessayez dans un instant."),
            404 => (AiRewriteStatus.Failed,
                "Modèle indisponible — vérifiez le modèle et l'adresse du service dans Paramètres → IA."),
            // §7.18.4.1 (AST-11) : une redirection n'est JAMAIS suivie — clé et corps ne
            // repartent pas vers une autre origine. Un 3xx est donc une erreur de
            // configuration, pas un détour transparent.
            >= 300 and <= 399 => (AiRewriteStatus.Failed,
                "Le service renvoie vers une autre adresse — redirection refusée ; vérifiez l'adresse dans Paramètres → IA."),
            >= 500 and <= 599 => (AiRewriteStatus.Failed,
                "Service momentanément indisponible."),
            _ => (AiRewriteStatus.Failed,
                "Demande refusée par le service — vérifiez le modèle et l'adresse dans Paramètres → IA."),
        };

    /// <summary>
    /// §7.18.5 — une réponse arrêtée sur la limite de longueur est un ÉCHEC, pas un
    /// succès partiel : le JSON attendu est alors coupé au milieu, et le peu de texte
    /// récupérable serait une retouche amputée injectée à la place de celle de
    /// l'utilisateur. Mieux vaut ne rien rendre et le dire.
    ///
    /// Rend <c>null</c> quand la raison d'arrêt n'est pas une anomalie (<c>stop</c>,
    /// absente, inconnue) : ce qu'on ne comprend pas n'est pas transformé en erreur.
    /// </summary>
    internal static (AiRewriteStatus Status, string Message)? MapFinishReason(string finishReason)
        => string.Equals(finishReason, "length", StringComparison.OrdinalIgnoreCase)
            ? (AiRewriteStatus.Failed,
                "Réponse incomplète — la sortie a été tronquée ; raccourcissez le texte.")
            : null;

    // ─── Les quatre appels (§7.18.4) ─────────────────────────────────────────

    /// <summary>Retouche d'un texte selon une instruction (§7.12, §7.13). Ne lève
    /// jamais : toute erreur revient en résultat affichable (§7.18.5).</summary>
    public async Task<AiRewriteResult> RewriteAsync(string text, string instruction, CancellationToken ct)
    {
        var ai = _settings.Current.Ai;
        if (!ai.Enabled)
            return new(AiRewriteStatus.Disabled, Message: "La retouche IA est désactivée (Paramètres → IA).");
        if (string.IsNullOrWhiteSpace(text))
            return new(AiRewriteStatus.Failed, Message: "Rien à retoucher.");
        if (string.IsNullOrWhiteSpace(instruction))
            return new(AiRewriteStatus.Failed, Message: "Aucune instruction n'a été comprise.");

        var modele = ai.Compat.Model;
        var effort = EffortFor(ai.Compat);
        var debut = DateTime.UtcNow;
        // §13 : longueurs, modèle MASQUÉ s'il a la forme d'une clé (§7.18.5, Annexe D 164)
        // et effort — JAMAIS le texte, l'instruction, la clé ou l'URL.
        _log.Info($"Retouche IA démarrée (prestataire {ProviderId}, modèle {SettingsBounds.MaskModelForLog(modele)}, " +
                  $"effort {effort ?? "omis"}, texte {text.Length} car., instruction {instruction.Length} car.).");

        // §7.18.2 : prompt et schéma viennent de la façade, identiques à ceux d'Anthropic.
        // Seule la CONSIGNE de format s'y ajoute, faute de sortie structurée garantie.
        var reponse = await PostAsync("Retouche IA", Snapshot(modele, _credentials.Load(ProviderId)),
            WithJsonInstruction(AiRewriteService.SystemPrompt, AiRewriteService.RewriteSchemaJson),
            // §7.12.2, Annexe D 147 : nonce tiré ICI, par appel.
            AiRewriteService.BuildRewriteMessage(text, instruction, AiRewriteService.NewNonce()),
            BudgetFor(effort), ai.TimeoutSeconds, effort,
            // §7.13.9 : la retouche de sélection ne voit jamais d'image.
            imageJpeg: null, ct).ConfigureAwait(false);
        if (reponse.Status != AiRewriteStatus.Ok) return reponse;

        if (!TryReadStructured(reponse.Text ?? "", out var retouche, out var nature))
        {
            _log.Warn("Retouche IA : réponse illisible (aucun objet JSON conforme).");
            return new(AiRewriteStatus.Failed, Message: "Réponse inattendue du modèle.");
        }

        _log.Info($"Retouche IA terminée en {(DateTime.UtcNow - debut).TotalSeconds:F1} s — " +
                  $"{retouche.Length} car., " +
                  $"nature {(nature == AiOutputKind.Draft ? "rédaction" : "retouche")}.");
        return AiRewriteResult.Ok(retouche, nature);
    }

    /// <summary>Question sans texte d'entrée (§7.13.7). Rend toujours
    /// <see cref="AiOutputKind.Draft"/> : une réponse n'a rien à écraser.</summary>
    public async Task<AiRewriteResult> AskAsync(string question, byte[]? imageJpeg, CancellationToken ct)
    {
        var ai = _settings.Current.Ai;
        if (!ai.Enabled)
            return new(AiRewriteStatus.Disabled, Message: "La retouche IA est désactivée (Paramètres → IA).");
        if (string.IsNullOrWhiteSpace(question))
            return new(AiRewriteStatus.Failed, Message: "Aucune question n'a été comprise.");

        var modele = ai.Compat.Model;
        var effort = EffortFor(ai.Compat);
        var debut = DateTime.UtcNow;
        _log.Info($"Question IA démarrée (prestataire {ProviderId}, modèle {SettingsBounds.MaskModelForLog(modele)}, " +
                  $"effort {effort ?? "omis"}, question {question.Length} car.).");

        var reponse = await PostAsync("Question IA", Snapshot(modele, _credentials.Load(ProviderId)),
            // §7.13.9 : prompt v2 quand une image accompagne la question — même choix
            // pur que sur le prestataire de référence, la consigne JSON s'y ajoute après.
            WithJsonInstruction(AiRewriteService.AskSystemPromptFor(imageJpeg), AiRewriteService.AskSchemaJson),
            // La question EST la consigne de l'utilisateur : pas de bloc délimité ici,
            // il n'existe aucun tiers dont il faudrait neutraliser le texte (§7.13.7).
            question,
            BudgetFor(effort), ai.TimeoutSeconds, effort,
            // §7.13.9 : le seul chemin qui porte une image. La capacité, le réglage et le
            // consentement ont été tranchés par l'appelant — ici, des octets valent envoi.
            imageJpeg, ct).ConfigureAwait(false);
        if (reponse.Status != AiRewriteStatus.Ok) return reponse;

        // `kind` ignoré : le schéma ne le porte pas, et une réponse n'a rien à classer.
        if (!TryReadStructured(reponse.Text ?? "", out var texte, out _))
        {
            _log.Warn("Question IA : réponse illisible (aucun objet JSON conforme).");
            return new(AiRewriteStatus.Failed, Message: "Réponse inattendue du modèle.");
        }

        _log.Info($"Question IA terminée en {(DateTime.UtcNow - debut).TotalSeconds:F1} s — " +
                  $"réponse {texte.Length} car.");
        // §7.13.9 : le signal de la reprise vient du transport et doit SURVIVRE à la
        // lecture du JSON — c'est lui qui pose le bandeau « image non envoyée » (§7.18.1).
        return AiRewriteResult.Ok(texte, AiOutputKind.Draft) with { ImageOmitted = reponse.ImageOmitted };
    }

    /// <summary>
    /// Relecture mécanique d'une dictée (§7.15). Le « modèle rapide » est celui saisi
    /// dans les Paramètres, avec REPLI sur le modèle principal quand il est vide
    /// (Annexe D 163) : la correction ne doit pas cesser de fonctionner parce qu'un champ
    /// facultatif n'a pas été rempli.
    /// </summary>
    public async Task<AiRewriteResult> CorrectAsync(string text, CancellationToken ct)
    {
        var ai = _settings.Current.Ai;
        if (!ai.Enabled || !ai.AutoCorrect)
            return new(AiRewriteStatus.Disabled, Message: "La correction automatique est désactivée.");
        if (string.IsNullOrWhiteSpace(text))
            return new(AiRewriteStatus.Failed, Message: "Rien à corriger.");

        var modele = ModelForCorrection(ai.Compat);
        var effort = CorrectionEffortFor(ai.Compat);
        // §7.15.5 : délai dédié, court — au-delà, un texte brut immédiat vaut mieux qu'un
        // texte parfait en retard. Borné comme chez Anthropic, même si Sanitize l'a déjà fait.
        int delai = Math.Clamp(ai.AutoCorrectTimeoutSeconds, 5, 30);
        var termes = AiRewriteService.CollectVocabularyTerms(_settings.Current);
        var debut = DateTime.UtcNow;

        var reponse = await PostAsync("Correction IA", Snapshot(modele, _credentials.Load(ProviderId)),
            WithJsonInstruction(AiRewriteService.CorrectorSystemPrompt, AiRewriteService.CorrectorSchemaJson),
            AiRewriteService.BuildCorrectorMessage(text, termes, AiRewriteService.NewNonce()),
            MaxTokensParDefaut, delai, effort,
            // §7.13.9 : la correction automatique relit une transcription, elle n'a rien
            // à regarder.
            imageJpeg: null, ct).ConfigureAwait(false);
        if (reponse.Status != AiRewriteStatus.Ok) return reponse;

        if (!TryReadStructured(reponse.Text ?? "", out var corrige, out _))
        {
            _log.Warn("Correction IA : réponse illisible (aucun objet JSON conforme).");
            return new(AiRewriteStatus.Failed, Message: "Réponse inattendue du modèle.");
        }

        // §7.15.3 — le dernier filet, et il compte DOUBLE ici : sans sortie structurée
        // garantie, rien n'empêche le modèle de reformuler dans les règles du JSON.
        if (!AiRewriteService.IsPlausibleCorrection(text, corrige))
        {
            _log.Warn($"Correction IA écartée : {text.Length} → {corrige.Length} caractères, " +
                      "ce n'est plus une correction (§7.15.3).");
            return new(AiRewriteStatus.Failed, Message: "Correction écartée (texte trop différent).");
        }

        _log.Info($"Correction IA : {text.Length} → {corrige.Length} caractères en " +
                  $"{(DateTime.UtcNow - debut).TotalMilliseconds:F0} ms (Ok, modèle {SettingsBounds.MaskModelForLog(modele)}, " +
                  $"{termes.Count} termes).");
        return AiRewriteResult.Ok(corrige);
    }

    /// <summary>
    /// Bouton « Tester la clé » (§9.8) : la clé et le modèle sont ceux de la SAISIE en
    /// cours, jamais ceux enregistrés. Une clé vide n'est PAS une erreur ici — sur ce
    /// prestataire elle est facultative (§7.18.4.2), et c'est justement le cas qu'un
    /// utilisateur d'Ollama a besoin de vérifier.
    /// </summary>
    public async Task<AiRewriteResult> TestKeyAsync(string apiKey, string model, CancellationToken ct)
    {
        var reponse = await PostAsync("Test du prestataire", Snapshot(model, apiKey),
            "Tu es un service de vérification.", "Réponds exactement : OK",
            // Un ping, mais 256 jetons et non 16 : sur un modèle à raisonnement, le
            // raisonnement compte dans le plafond, et un « OK » étranglé à 16 jetons rendait
            // un contenu VIDE — donc « clé fausse » sur une clé bonne (même piège que
            // l'Annexe D 113, transposé). L'effort le plus bas, quand il existe.
            maxTokens: 256, _settings.Current.Ai.TimeoutSeconds,
            CorrectionEffortFor(_settings.Current.Ai.Compat), imageJpeg: null, ct).ConfigureAwait(false);

        if (reponse.Status == AiRewriteStatus.Ok)
            _log.Info($"Test du prestataire {ProviderId} réussi (modèle {SettingsBounds.MaskModelForLog(model)}).");
        // La réponse est du texte libre : aucun schéma n'est attendu d'un ping.
        return reponse;
    }

    // ─── Le transport, un seul (§7.18.4, §7.18.5) ────────────────────────────

    /// <summary>
    /// L'unique aller-retour HTTP du prestataire. Rend <c>Ok</c> avec le texte BRUT du
    /// modèle (l'extraction JSON appartient à l'appelant, le test de clé n'en veut pas),
    /// ou l'issue affichable du §7.18.5. Ne lève jamais.
    ///
    /// <paramref name="apiKey"/> nul ou blanc ⇒ AUCUN en-tête <c>Authorization</c>
    /// n'est envoyé : c'est le mode Ollama (§2.1.1 du plan), et un « Bearer » vide serait
    /// refusé là où l'absence d'en-tête est acceptée.
    /// </summary>
    private async Task<AiRewriteResult> PostAsync(string quoi, CompatCall appel, string system, string user,
        int maxTokens, int timeoutSeconds, string? reasoningEffort, byte[]? imageJpeg,
        CancellationToken ct, bool dejaRepris = false)
    {
        var model = appel.Model;
        if (string.IsNullOrWhiteSpace(appel.BaseUrl))
        {
            _log.Warn($"{quoi} : aucune adresse de service configurée.");
            return new(AiRewriteStatus.Failed,
                Message: "Adresse du service absente — renseignez-la dans Paramètres → IA.");
        }
        // §7.18.4.1 (AST-11) : TROISIÈME et dernier point de contrôle, immédiatement avant
        // l'envoi — le SEUL qui protège d'un objet de réglages muté en mémoire après le
        // chargement, et le seul qu'un chemin d'appel oublié ne contourne pas. Le refus se
        // prononce AVANT que le handler ne voie quoi que ce soit : ni clé, ni texte ne
        // quittent le processus. Le message ne répète pas l'adresse (§13).
        if (!SettingsBounds.IsSafeCompatBaseUrl(appel.BaseUrl))
        {
            _log.Warn($"{quoi} : adresse du service refusée (§7.18.4.1) — HTTPS exigé hors boucle locale.");
            return new(AiRewriteStatus.Failed,
                Message: "Adresse du service refusée — HTTPS est exigé (HTTP seulement pour un service local). "
                       + "Corrigez-la dans Paramètres → IA.");
        }
        var adresse = BuildEndpoint(appel.BaseUrl);
        if (string.IsNullOrWhiteSpace(model))
        {
            // §7.18.6 : aucun défaut inventé. Sans modèle saisi, on ne tente rien.
            _log.Warn($"{quoi} : aucun modèle saisi.");
            return new(AiRewriteStatus.Failed,
                Message: "Aucun modèle saisi — renseignez-le dans Paramètres → IA.");
        }

        // Le délai de CET appel, lié à l'annulation de l'appelant (Échap) : les deux
        // arrivent en OperationCanceledException, que les deux catch ci-dessous
        // distinguent par l'état du jeton d'origine.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        using var requete = new HttpRequestMessage(HttpMethod.Post, adresse)
        {
            // §7.18.4.4 : le NOM du budget dépend du préréglage, l'effort du cran (ou rien).
            Content = new StringContent(
                BuildChatBody(model, system, user, maxTokens,
                    // §7.18.4.1 : le PRÉRÉGLAGE de l'instantané, jamais relu dans les réglages.
                    SettingsBounds.CompatPresetUsesCompletionTokens(appel.Preset),
                    reasoningEffort, imageJpeg),
                Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(appel.ApiKey))
            requete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", appel.ApiKey.Trim());

        try
        {
            // La portée du `using` s'arrête AVANT la reprise du §7.13.9 : la première
            // réponse — corps d'erreur compris, jusqu'au plafond du §7.18.4.2 — est
            // libérée avant que la seconde ne soit demandée. Sans cela, un appel unique
            // tiendrait DEUX corps en mémoire et doublerait silencieusement le budget.
            using (var http = await Client().SendAsync(requete, HttpCompletionOption.ResponseContentRead, cts.Token)
                .ConfigureAwait(false))
            {
                if (http.IsSuccessStatusCode)
                {
                    var corps = await http.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                    bool lu = TryReadChatOutput(corps, out var texte, out var raison);

                    // La troncature se teste AVANT de conclure à une réponse illisible (Annexe D
                    // 122/124) : un JSON coupé en plein milieu échoue d'abord à la lecture, et le
                    // journal accuserait alors le mauvais coupable.
                    if (MapFinishReason(raison) is { } anomalie)
                    {
                        _log.Warn($"{quoi} : sortie tronquée (plafond {maxTokens}).");
                        return new(anomalie.Status, Message: anomalie.Message);
                    }
                    if (!lu)
                    {
                        _log.Warn($"{quoi} : réponse vide ou inattendue du service.");
                        return new(AiRewriteStatus.Failed, Message: "Réponse inattendue du modèle.");
                    }

                    return AiRewriteResult.Ok(texte);
                }

                // §7.13.9, décision §2.3-12 : le SEUL rejeu de ce transport — un 400 avec
                // image, une fois, sans elle. Le corps n'est pas lu ici non plus (§13) :
                // le code de statut décide, et la fonction est pure.
                if (!AiRewriteService.ShouldRetryWithoutImage(
                        (int)http.StatusCode, imageJpeg is { Length: > 0 }, dejaRepris))
                {
                    var (statut, message) = MapStatus(http.StatusCode);
                    // §13 : le CODE seul au journal — un corps d'erreur de fournisseur inconnu
                    // peut porter l'URL appelée, donc parfois la clé.
                    _log.Warn($"{quoi} : refus du service (code {(int)http.StatusCode}).");
                    return new(statut, Message: message);
                }

                _log.Warn($"{quoi} : refus du service (code 400) avec une image jointe " +
                          $"({imageJpeg!.Length / 1024} Ko) — une reprise, sans image (§7.13.9).");
            }

            // §7.18.4.1 : la reprise rejoue le MÊME instantané — c'est le chemin qui
            // relisait les réglages une troisième fois, donc celui qui pouvait changer
            // de destinataire entre les deux envois d'un seul appel.
            var repli = await PostAsync(quoi, appel, system, user, maxTokens, timeoutSeconds,
                reasoningEffort, imageJpeg: null, ct, dejaRepris: true).ConfigureAwait(false);
            // Le bandeau « image non envoyée » ne se pose que sur une RÉPONSE : un
            // second échec rend l'erreur normale du prestataire, sans mention.
            return repli.Status == AiRewriteStatus.Ok ? repli with { ImageOmitted = true } : repli;
        }
        catch (HttpRequestException ex) when (IsResponseTooLarge(ex))
        {
            // §7.18.4.2 (AST-12) : le corps a dépassé le plafond d'octets. La réponse est
            // déjà libérée — rien n'en est analysé, et surtout pas la part reçue : une
            // troncature n'est jamais un succès (même règle que `finish_reason = "length"`).
            // Au journal, le plafond ; jamais un extrait du corps (§13).
            _log.Warn($"{quoi} : réponse du service au-delà du plafond de " +
                      $"{MaxReponseOctets / (1024 * 1024)} Mio (§7.18.4.2).");
            return new(AiRewriteStatus.Failed,
                Message: "Réponse du service trop volumineuse — elle a été ignorée.");
        }
        catch (HttpRequestException ex)
        {
            // DNS, connexion refusée, TLS — et le cas le plus fréquent en local : Ollama
            // n'est pas lancé. Le message de l'exception n'est PAS montré (il porte l'URL).
            _log.Warn($"{quoi} : service injoignable.", ex);
            return new(AiRewriteStatus.Offline,
                Message: "Service injoignable — vérifiez votre connexion et l'adresse du service.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _log.Info($"{quoi} annulée.");
            return new(AiRewriteStatus.Cancelled);
        }
        catch (OperationCanceledException)
        {
            // NOTRE délai, pas celui de l'appelant.
            _log.Info($"{quoi} : délai de {timeoutSeconds} s dépassé.");
            return new(AiRewriteStatus.TimedOut, Message: "Le service a mis trop de temps à répondre.");
        }
    }

    /// <summary>
    /// §7.18.4.2 — reconnaître le dépassement du plafond d'octets. Fonction PURE : ce qui
    /// décide de la forme d'un échec rendu à l'utilisateur se prend en défaut sans réseau
    /// (doctrine <c>BuildInvocation</c>, Annexe D 92/93).
    ///
    /// <para>Le message de l'exception n'est PAS regardé : il est localisé et porte le
    /// plafond, ce n'est pas un contrat. Le runtime marque au contraire ce refus d'un
    /// <see cref="HttpRequestError.ConfigurationLimitExceeded"/> — la seule valeur de cet
    /// enum qui désigne une limite posée par NOUS, jamais un incident du réseau. La chaîne
    /// des exceptions internes est parcourue : selon le chemin (longueur annoncée au-delà
    /// du plafond, ou octets réellement reçus au-delà), le runtime lève directement ou
    /// enveloppe.</para>
    /// </summary>
    internal static bool IsResponseTooLarge(Exception? ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is HttpRequestException { HttpRequestError: HttpRequestError.ConfigurationLimitExceeded })
                return true;
        }
        return false;
    }

    /// <summary>
    /// La lecture complète d'une sortie « structurée » sans sortie structurée : le texte
    /// libre du modèle, puis le premier objet JSON équilibré, puis les gardes communes de
    /// la façade (§7.18.4.3). Trois étapes, un seul verdict — faux si l'une échoue.
    /// </summary>
    private static bool TryReadStructured(string raw, out string text, out AiOutputKind kind)
    {
        text = "";
        kind = AiOutputKind.Rewrite;
        return ExtractJsonObject(raw, out var json)
            && AiRewriteService.TryReadOutput(json, out text, out kind);
    }
}
