// Tests/OpenAiCompatProviderTests.cs — les fonctions pures du prestataire compatible
// OpenAI (§7.18.4), lot O du plan 27.
//
// Pourquoi ces tests existent : sur ce prestataire, RIEN n'est garanti par l'API. Le
// fournisseur derrière la base URL est inconnu au moment où le code est écrit, la sortie
// structurée n'existe pas (§2.1.3 du plan), et l'agent qui l'a écrit n'avait pas le
// réseau. Ce qui décide de la FORME d'un envoi et de la lecture d'une réponse doit donc
// se prendre en défaut sans réseau (doctrine `BuildInvocation`, Annexe D 92/93).
//
// Trois familles :
//   1. la forme du corps — et surtout les trois absences délibérées (`response_format`,
//      `max_completion_tokens`, `temperature`), qui sont la moitié de la décision ;
//   2. la normalisation de la base URL — le double slash fait répondre 404 ;
//   3. la lecture tolérante — JSON nu, en bloc de code, précédé de prose, illisible.
//
// Quatrième famille depuis le lot O3 : le TRANSPORT lui-même, exercé sur un faux
// `HttpMessageHandler` à réponses préenregistrées. Aucun de ces tests n'atteint le
// réseau — le seul client HTTP construit ici parle à un handler en mémoire.
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class OpenAiCompatProviderTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly SettingsService _settings;
    private readonly CredentialStore _credentials;

    public OpenAiCompatProviderTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        // Jamais Load() ni Save() : on part des défauts, le fichier réel de
        // l'utilisateur n'est ni lu ni écrit (motif d'AiProviderRoutingTests).
        _settings = new SettingsService(_log);
        _credentials = new CredentialStore(_log, _dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        // CA1816 : neutraliser le finaliseur d'un éventuel dérivé (motif des tests voisins).
        GC.SuppressFinalize(this);
    }

    // ─── 1. La forme du corps (§7.18.4.4) ───

    [Fact]
    public void Le_corps_porte_le_modele_les_deux_roles_et_max_tokens()
    {
        var corps = OpenAiCompatProvider.BuildChatBody(
            "un-modele-saisi", "consigne système", "texte de l'utilisateur", 512);

        using var doc = JsonDocument.Parse(corps);
        var racine = doc.RootElement;

        Assert.Equal("un-modele-saisi", racine.GetProperty("model").GetString());
        Assert.Equal(512, racine.GetProperty("max_tokens").GetInt32());

        var messages = racine.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        Assert.Equal("consigne système", messages[0].GetProperty("content").GetString());
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
        Assert.Equal("texte de l'utilisateur", messages[1].GetProperty("content").GetString());
    }

    [Fact]
    public void Le_corps_ne_porte_ni_response_format_ni_max_completion_tokens_ni_temperature()
    {
        // §2.1.3 du plan 27 : `response_format` fait répondre 400 chez certains
        // fournisseurs, `max_completion_tokens` n'est pas compris partout, et une
        // `temperature` choisie à l'aveugle pour cinq API différentes vaut moins qu'un
        // défaut de fournisseur. Les trois absences sont la décision, pas un oubli.
        var corps = OpenAiCompatProvider.BuildChatBody("m", "s", "u", 64);

        using var doc = JsonDocument.Parse(corps);
        Assert.False(doc.RootElement.TryGetProperty("response_format", out _));
        Assert.False(doc.RootElement.TryGetProperty("max_completion_tokens", out _));
        Assert.False(doc.RootElement.TryGetProperty("temperature", out _));
    }

    [Fact]
    public void Un_texte_a_guillemets_et_sauts_de_ligne_reste_du_json_valide()
    {
        // Le texte vient d'un micro puis d'un presse-papiers : il porte tout ce qu'une
        // concaténation manuelle casserait.
        var brut = "il a dit « oui » puis \"non\"\nligne 2\\fin";
        var corps = OpenAiCompatProvider.BuildChatBody("m", "s", brut, 8);

        using var doc = JsonDocument.Parse(corps);
        Assert.Equal(brut, doc.RootElement.GetProperty("messages")[1].GetProperty("content").GetString());
    }

    // ─── 1 ter. La pièce jointe image (§7.13.9, décision 17 du plan 28) ───

    [Fact]
    public void Sans_image_le_corps_est_identique_octet_a_octet_a_l_existant()
    {
        // LA non-régression du §7.18.4 : le tableau de parties n'apparaît QUE lorsqu'une
        // image est jointe. Cinq fournisseurs répondent 400 pour moins que ça, et aucun
        // ne le dit clairement — d'où une égalité littérale plutôt qu'une inspection de
        // propriétés, qui laisserait passer un `content` devenu tableau à un seul membre.
        Assert.Equal(
            """{"model":"m","messages":[{"role":"system","content":"s"},{"role":"user","content":"u"}],"max_tokens":64}""",
            OpenAiCompatProvider.BuildChatBody("m", "s", "u", 64));

        // Même exigence sur le préréglage à échelle (§7.16.2) : budget renommé, effort présent.
        Assert.Equal(
            """{"model":"m","messages":[{"role":"system","content":"s"},{"role":"user","content":"u"}],"max_completion_tokens":8192,"reasoning_effort":"high"}""",
            OpenAiCompatProvider.BuildChatBody("m", "s", "u", 8192, completionTokens: true, reasoningEffort: "high"));

        // `null` et tableau VIDE valent tous deux « pas d'image » : un encodage raté
        // (§7.13.9) ne doit pas changer la forme de la requête.
        Assert.Equal(
            OpenAiCompatProvider.BuildChatBody("m", "s", "u", 64),
            OpenAiCompatProvider.BuildChatBody("m", "s", "u", 64, imageJpeg: null));
        Assert.Equal(
            OpenAiCompatProvider.BuildChatBody("m", "s", "u", 64),
            OpenAiCompatProvider.BuildChatBody("m", "s", "u", 64, imageJpeg: []));
    }

    [Fact]
    public void Avec_image_le_content_utilisateur_devient_un_tableau_texte_puis_image_url()
    {
        // Forme vérifiée sur la documentation OpenAI le 31/08/2026 (§7.18.6) : parties
        // typées, image en data-URL base64. Le texte VIENT EN PREMIER : la voix est
        // l'INSTRUCTION, l'image une donnée qui la suit (§7.13, Annexe D 108).
        var corps = OpenAiCompatProvider.BuildChatBody("m", "s", "ma question", 64, imageJpeg: [1, 2, 3]);

        Assert.Equal(
            """{"model":"m","messages":[{"role":"system","content":"s"},{"role":"user","content":[{"type":"text","text":"ma question"},{"type":"image_url","image_url":{"url":"data:image/jpeg;base64,AQID"}}]}],"max_tokens":64}""",
            corps);

        using var doc = JsonDocument.Parse(corps);
        var messages = doc.RootElement.GetProperty("messages");
        // Le message SYSTÈME ne bouge pas : il reste une chaîne, jamais un tableau.
        Assert.Equal(JsonValueKind.String, messages[0].GetProperty("content").ValueKind);

        var parties = messages[1].GetProperty("content");
        Assert.Equal(JsonValueKind.Array, parties.ValueKind);
        Assert.Equal(2, parties.GetArrayLength());
        Assert.Equal("text", parties[0].GetProperty("type").GetString());
        Assert.Equal("ma question", parties[0].GetProperty("text").GetString());
        Assert.Equal("image_url", parties[1].GetProperty("type").GetString());
        Assert.StartsWith("data:image/jpeg;base64,",
            parties[1].GetProperty("image_url").GetProperty("url").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Le_corps_avec_image_ne_porte_ni_detail_ni_response_format_ni_temperature()
    {
        // Décision 17 : pas de `detail`, son support est inégal chez les « compatibles ».
        // Les trois absences du corps sans image valent aussi avec image.
        var corps = OpenAiCompatProvider.BuildChatBody("m", "s", "u", 64, imageJpeg: [9, 9]);

        using var doc = JsonDocument.Parse(corps);
        Assert.False(doc.RootElement.TryGetProperty("response_format", out _));
        Assert.False(doc.RootElement.TryGetProperty("temperature", out _));

        var image = doc.RootElement.GetProperty("messages")[1].GetProperty("content")[1];
        Assert.False(image.TryGetProperty("detail", out _));
        Assert.False(image.GetProperty("image_url").TryGetProperty("detail", out _));
    }

    // ─── 1 bis. La disponibilité (§7.18.4.2) — la fonction PURE qui autorise un envoi ───

    [Theory]
    // (activé, modèle, base URL, clé) → utilisable ?
    [InlineData(true,  "m", "https://api.exemple.test/v1", true,  true)]   // distant AVEC clé
    [InlineData(true,  "m", "https://api.exemple.test/v1", false, false)]  // distant SANS clé : jamais
    [InlineData(true,  "m", "http://localhost:11434/v1",   false, true)]   // Ollama sans clé : le cas du §2.1.1
    [InlineData(true,  "m", "http://localhost:11434/v1",   true,  true)]   // Ollama avec clé : toléré
    [InlineData(true,  "",  "http://localhost:11434/v1",   true,  false)]  // sans modèle, rien à demander
    [InlineData(true,  "   ", "http://127.0.0.1:8080/v1",  true,  false)]  // modèle blanc = pas de modèle
    [InlineData(false, "m", "http://localhost:11434/v1",   true,  false)]  // IA désactivée : primauté du §7.12.1
    [InlineData(true,  "m", "",                            false, false)]  // rien de configuré
    [InlineData(true,  "m", "pas-une-url",                 false, false)]  // base illisible ⇒ PAS locale
    public void IsUsable_exige_un_modele_et_une_cle_sauf_en_boucle_locale(
        bool active, string modele, string baseUrl, bool cle, bool attendu)
    {
        var ai = new AiSettings { Enabled = active };
        ai.Compat.Model = modele;
        ai.Compat.BaseUrl = baseUrl;
        Assert.Equal(attendu, OpenAiCompatProvider.IsUsable(ai, cle));
    }

    [Fact]
    public void Les_capacites_du_prestataire_compatible_sont_celles_du_plan()
    {
        // Ni sortie structurée garantie, clé FACULTATIVE ; et depuis la révision du
        // 28/08/2026 (§7.16.2), l'échelle de puissance suit le PRÉRÉGLAGE : oui sur OpenAI,
        // non ailleurs (Personnalisé par défaut). Ces booléens pilotent la molette (§7.16)
        // et l'affichage des Paramètres : les figer ici évite qu'un lot suivant les
        // retourne par mégarde.
        var p = new OpenAiCompatProvider(_log, _settings, _credentials);
        Assert.False(p.Capabilities.SupportsPowerScale);
        Assert.False(p.Capabilities.GuaranteedStructuredOutput);
        Assert.True(p.Capabilities.KeyOptional);

        _settings.Current.Ai.Compat.Preset = "openai";
        Assert.True(p.Capabilities.SupportsPowerScale);
        _settings.Current.Ai.Compat.Preset = "ollama";
        Assert.False(p.Capabilities.SupportsPowerScale);
    }

    /// <summary>
    /// §7.13.9 (plan 28, décisions §2.4-15 et §2.4-16) — la capacité « images » du
    /// prestataire compatible, PRÉRÉGLAGE PAR PRÉRÉGLAGE. C'est la seule forme de preuve
    /// admise ici : l'agent qui écrit ce code n'a pas le réseau et ne peut vérifier aucune
    /// documentation de fournisseur — seul OpenAI a été vérifié (le 31/08/2026), et cette
    /// vérification est datée dans la spec. Partout ailleurs, la capacité ne peut venir
    /// que de l'utilisateur, qui, lui, sait quel modèle il a saisi.
    ///
    /// <para>Le cas « mistral + attestation » est celui qui discrimine : un code qui
    /// réutiliserait <see cref="AiPower.HasCompatScale"/> — vrai sur le seul OpenAI, lui
    /// aussi — passerait toutes les autres lignes et échouerait sur celles-là.</para>
    /// </summary>
    [Theory]
    [InlineData("openai",     false, true)]   // vérifié 31/08/2026 (§7.18.6) : d'office
    [InlineData("openai",     true,  true)]   // l'attestation n'y ajoute rien
    [InlineData("mistral",    false, false)]  // rien de vérifiable ⇒ non
    [InlineData("mistral",    true,  true)]   // ... sauf si l'utilisateur atteste
    [InlineData("groq",       false, false)]
    [InlineData("groq",       true,  true)]
    [InlineData("openrouter", false, false)]
    [InlineData("openrouter", true,  true)]
    [InlineData("ollama",     false, false)]  // ce qui est installé localement : lui seul sait
    [InlineData("ollama",     true,  true)]
    [InlineData(SettingsBounds.CompatPresetCustom, false, false)]
    [InlineData(SettingsBounds.CompatPresetCustom, true,  true)]
    [InlineData("OpenAI",     false, false)]  // casse inattendue : préréglage INCONNU, donc non
    public void Les_images_suivent_le_prereglage_verifie_puis_l_attestation(
        string preset, bool atteste, bool attendu)
    {
        // L'ORDRE compte, et c'est l'ordre de l'onglet IA : écrire `Preset` RÉVOQUE
        // l'attestation (§2.4-16), donc le préréglage d'abord.
        _settings.Current.Ai.Compat.Preset = preset;
        _settings.Current.Ai.Compat.ImagesAttested = atteste;

        var p = new OpenAiCompatProvider(_log, _settings, _credentials);

        // La capacité telle que la lira le reste du code (§7.18.1 : on demande la
        // CAPACITÉ, jamais l'identifiant du prestataire)...
        Assert.Equal(attendu, p.Capabilities.SupportsImages);
        // ... et la fonction pure qui la décide, sans prestataire, sans clé, sans réseau.
        Assert.Equal(attendu,
            OpenAiCompatProvider.SupportsImagesFor(_settings.Current.Ai.Compat));
    }

    [Fact]
    public void La_capacite_image_suit_le_prereglage_a_chaud()
    {
        // Même raison que pour l'échelle de puissance : le préréglage change dans les
        // Paramètres SANS reconstruire le prestataire. Une capacité figée à la
        // construction (`{ get; } = new(...)`) mentirait dès le premier changement.
        var p = new OpenAiCompatProvider(_log, _settings, _credentials);
        Assert.False(p.Capabilities.SupportsImages);   // « Personnalisé » par défaut

        _settings.Current.Ai.Compat.Preset = "openai";
        Assert.True(p.Capabilities.SupportsImages);

        // Et le retour en arrière emporte la capacité AVEC lui : changer de préréglage
        // révoque l'attestation (§2.4-16), donc rien ne survit du préréglage vérifié.
        _settings.Current.Ai.Compat.Preset = "ollama";
        Assert.False(p.Capabilities.SupportsImages);
    }

    // ─── 2. La base URL (§7.18.4.1) ───

    [Theory]
    [InlineData("https://api.exemple.test/v1")]
    [InlineData("https://api.exemple.test/v1/")]
    [InlineData("https://api.exemple.test/v1//")]
    [InlineData("  https://api.exemple.test/v1/  ")]
    public void La_barre_finale_ne_produit_jamais_de_double_slash(string saisie)
    {
        Assert.Equal("https://api.exemple.test/v1/chat/completions",
            OpenAiCompatProvider.BuildEndpoint(saisie));
    }

    [Fact]
    public void Une_base_url_vide_ne_produit_aucune_url()
    {
        Assert.Equal("", OpenAiCompatProvider.BuildEndpoint(""));
        Assert.Equal("", OpenAiCompatProvider.BuildEndpoint("   "));
    }

    // ─── 3. La consigne JSON (§7.18.4.3) ───

    [Fact]
    public void La_consigne_json_conserve_le_prompt_et_ajoute_le_schema_a_la_fin()
    {
        var prompt = OpenAiCompatProvider.WithJsonInstruction(
            AiRewriteService.AskSystemPrompt, AiRewriteService.AskSchemaJson);

        // Le prompt partagé de la façade n'est pas réécrit : il est conservé tel quel…
        Assert.Contains("Tu es un assistant intégré à une application de dictée vocale",
            prompt, StringComparison.Ordinal);
        // …la consigne s'y ajoute…
        Assert.Contains("UNIQUEMENT par un objet JSON", prompt, StringComparison.Ordinal);
        Assert.Contains("sans texte autour", prompt, StringComparison.Ordinal);
        // …et le schéma vient EN DERNIER, là où il est le plus difficile à noyer.
        Assert.EndsWith(AiRewriteService.AskSchemaJson.Trim(), prompt, StringComparison.Ordinal);
    }

    // ─── 4. La lecture tolérante (§7.18.4.3) ───

    [Fact]
    public void Un_objet_json_nu_est_lu_tel_quel()
    {
        Assert.True(OpenAiCompatProvider.ExtractJsonObject(
            """{"text":"bonjour","kind":"retouche"}""", out var json));

        Assert.True(AiRewriteService.TryReadOutput(json, out var texte, out var genre));
        Assert.Equal("bonjour", texte);
        Assert.Equal(AiOutputKind.Rewrite, genre);
    }

    [Fact]
    public void Un_objet_json_dans_un_bloc_de_code_est_deballe()
    {
        Assert.True(OpenAiCompatProvider.ExtractJsonObject(
            "```json\n{\"text\":\"bonjour\"}\n```", out var json));
        Assert.Equal("""{"text":"bonjour"}""", json);
    }

    [Fact]
    public void Un_objet_json_precede_de_prose_est_retrouve()
    {
        // Le mode de panne mesuré sans sortie structurée garantie : le modèle annonce
        // ce qu'il va rendre avant de le rendre.
        Assert.True(OpenAiCompatProvider.ExtractJsonObject(
            "Voici le résultat demandé :\n{\"text\":\"bonjour\"}\nJ'espère que cela convient.",
            out var json));
        Assert.Equal("""{"text":"bonjour"}""", json);
    }

    [Fact]
    public void Une_accolade_dans_une_chaine_ne_ferme_pas_l_objet()
    {
        Assert.True(OpenAiCompatProvider.ExtractJsonObject(
            """{"text":"a } b"}""", out var json));
        Assert.Equal("""{"text":"a } b"}""", json);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Je ne peux pas répondre à cette demande.")]   // aucune accolade
    [InlineData("""{"text":"bonjour" """)]                     // objet non fermé
    [InlineData("""{"text" bonjour}""")]                       // accolades équilibrées, JSON faux
    public void Une_reponse_illisible_est_refusee_jamais_devinee(string brut)
    {
        Assert.False(OpenAiCompatProvider.ExtractJsonObject(brut, out var json));
        Assert.Equal("", json);
    }

    // ─── 4. La lecture de la réponse (§7.18.4.3) ───

    [Fact]
    public void La_reponse_nominale_rend_le_contenu_et_la_raison_d_arret()
    {
        var reponse = """
            {"id":"x","choices":[{"index":0,"message":{"role":"assistant",
             "content":"{\"text\":\"bonjour\"}"},"finish_reason":"stop"}]}
            """;

        Assert.True(OpenAiCompatProvider.TryReadChatOutput(reponse, out var texte, out var raison));
        Assert.Equal("""{"text":"bonjour"}""", texte);
        Assert.Equal("stop", raison);
    }

    [Theory]
    [InlineData("""{"choices":[]}""")]                                  // 200 sans rien produire
    [InlineData("""{"id":"x"}""")]                                      // pas de `choices`
    [InlineData("""{"choices":{"index":0}}""")]                         // `choices` non tableau
    [InlineData("""{"choices":[{"index":0}]}""")]                       // pas de `message`
    [InlineData("""{"choices":[{"message":{"role":"assistant"}}]}""")]  // pas de `content`
    [InlineData("""{"choices":[{"message":{"content":"   "}}]}""")]     // contenu blanc
    [InlineData("""{"choices":[{"message":{"content":["a"]}}]}""")]     // contenu non textuel
    [InlineData("pas du JSON du tout")]
    [InlineData("")]
    public void Une_reponse_sans_contenu_exploitable_est_refusee(string reponse)
    {
        Assert.False(OpenAiCompatProvider.TryReadChatOutput(reponse, out var texte, out _));
        Assert.Equal("", texte);
    }

    [Fact]
    public void La_raison_d_arret_est_lue_meme_quand_le_contenu_manque()
    {
        // C'est ce qui distingue « le fournisseur n'a rien produit » de « la réponse a
        // été coupée sur la limite de longueur » : deux messages différents (§7.18.5).
        Assert.False(OpenAiCompatProvider.TryReadChatOutput(
            """{"choices":[{"message":{"role":"assistant"},"finish_reason":"length"}]}""",
            out _, out var raison));
        Assert.Equal("length", raison);
    }

    // ─── 5. Le mapping des erreurs (§7.18.5) ───

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, AiRewriteStatus.NoKey)]
    [InlineData(HttpStatusCode.Forbidden, AiRewriteStatus.NoKey)]
    [InlineData(HttpStatusCode.TooManyRequests, AiRewriteStatus.RateLimited)]
    [InlineData(HttpStatusCode.NotFound, AiRewriteStatus.Failed)]
    [InlineData(HttpStatusCode.InternalServerError, AiRewriteStatus.Failed)]
    [InlineData(HttpStatusCode.BadGateway, AiRewriteStatus.Failed)]
    [InlineData(HttpStatusCode.ServiceUnavailable, AiRewriteStatus.Failed)]
    [InlineData(HttpStatusCode.BadRequest, AiRewriteStatus.Failed)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, AiRewriteStatus.Failed)]
    public void Chaque_code_HTTP_donne_le_statut_attendu(HttpStatusCode code, AiRewriteStatus attendu)
    {
        var (statut, message) = OpenAiCompatProvider.MapStatus(code);

        Assert.Equal(attendu, statut);
        Assert.False(string.IsNullOrWhiteSpace(message));
    }

    [Fact]
    public void Le_401_et_le_403_ne_donnent_pas_le_meme_message()
    {
        // Une clé refusée et une clé sans accès à CE modèle appellent deux gestes
        // différents de l'utilisateur — les confondre l'envoie chercher au mauvais
        // endroit, comme chez Anthropic (§7.18.3).
        Assert.NotEqual(OpenAiCompatProvider.MapStatus(HttpStatusCode.Unauthorized).Message,
                        OpenAiCompatProvider.MapStatus(HttpStatusCode.Forbidden).Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadRequest)]
    public void Aucun_message_ne_porte_le_corps_de_la_reponse_ni_de_jargon(HttpStatusCode code)
    {
        // §13 : jamais le corps de la réponse (il peut porter l'URL appelée, donc parfois
        // la clé), jamais de jargon HTTP à l'écran. Le mapping ne reçoit QUE le code —
        // c'est la garantie structurelle ; ce test vérifie qu'elle n'est pas contournée
        // par un message qui recopierait le code ou une adresse.
        var message = OpenAiCompatProvider.MapStatus(code).Message;

        Assert.DoesNotContain(((int)code).ToString(System.Globalization.CultureInfo.InvariantCulture),
            message, StringComparison.Ordinal);
        Assert.DoesNotContain("http", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("{", message, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer", message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("length")]
    [InlineData("LENGTH")]
    public void Une_sortie_tronquee_est_un_echec_jamais_un_succes_partiel(string raison)
    {
        var anomalie = OpenAiCompatProvider.MapFinishReason(raison);

        Assert.NotNull(anomalie);
        Assert.Equal(AiRewriteStatus.Failed, anomalie!.Value.Status);
        Assert.False(string.IsNullOrWhiteSpace(anomalie.Value.Message));
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("")]
    [InlineData("une-raison-inconnue")]
    public void Une_raison_d_arret_normale_ou_inconnue_n_est_pas_une_erreur(string raison)
    {
        Assert.Null(OpenAiCompatProvider.MapFinishReason(raison));
    }

    // ─── 4. Le transport (§7.18.4, §7.18.5) ───

    /// <summary>
    /// Faux transport : il rend des réponses PRÉENREGISTRÉES et retient ce qu'on lui a
    /// demandé. Aucun octet ne quitte la machine — c'est la condition de ces tests, et la
    /// seule façon de vérifier ce prestataire : le fournisseur derrière la base URL est
    /// inconnu, et personne ici n'a de service à interroger.
    /// </summary>
    private sealed class FauxTransport : HttpMessageHandler
    {
        private readonly Func<CancellationToken, Task<HttpResponseMessage>> _repondre;

        public FauxTransport(HttpStatusCode code, string corps)
            => _repondre = _ => Task.FromResult(new HttpResponseMessage(code)
            {
                Content = new StringContent(corps, Encoding.UTF8, "application/json"),
            });

        public FauxTransport(Func<CancellationToken, Task<HttpResponseMessage>> repondre)
            => _repondre = repondre;

        /// <summary>L'en-tête d'autorisation TEL QU'ENVOYÉ. Retenu ici et pas lu après
        /// coup : le message de requête est libéré dès le retour de l'appel.</summary>
        public string? Autorisation { get; private set; }

        public bool Appele { get; private set; }

        /// <summary>Les corps ENVOYÉS, dans l'ordre. Retenus pour la même raison que
        /// l'autorisation — le message de requête est libéré dès le retour de l'appel — et
        /// parce que la reprise du §7.13.9 ne se prouve qu'en comparant le premier envoi
        /// au second. Contenu en mémoire : la lecture aboutit sans attente réelle.</summary>
        public List<string> Corps { get; } = [];

        public int Appels => Corps.Count;

        /// <summary>Les adresses réellement appelées, dans l'ordre (§7.18.4.1) : c'est ce
        /// qui prouve qu'un instantané d'appel n'a pas changé de destinataire entre deux
        /// envois d'un même appel.</summary>
        public List<string> Adresses { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Appele = true;
            Adresses.Add(request.RequestUri?.ToString() ?? "");
            Autorisation = request.Headers.Authorization?.ToString();
            Corps.Add(request.Content is null
                ? ""
                : request.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult());
            return _repondre(cancellationToken);
        }
    }

    /// <summary>Une réponse `chat/completions` canonique, dont le contenu est ce que le
    /// modèle aurait « dit » — texte libre, JSON ou non.</summary>
    private static string Completion(string contenu, string raison = "stop")
        => JsonSerializer.Serialize(new
        {
            choices = new[]
            {
                new { finish_reason = raison, message = new { role = "assistant", content = contenu } },
            },
        });

    /// <summary>Un prestataire configuré comme un Ollama local : base en boucle locale,
    /// modèle saisi, aucune clé (§2.1.1 du plan).</summary>
    private OpenAiCompatProvider Prestataire(HttpMessageHandler transport, int delaiSecondes = 30)
    {
        var ai = _settings.Current.Ai;
        ai.Enabled = true;
        ai.Provider = OpenAiCompatProvider.ProviderId;
        ai.TimeoutSeconds = delaiSecondes;
        ai.Compat.BaseUrl = "http://localhost:11434/v1";
        ai.Compat.Model = "modele-saisi";
        return new OpenAiCompatProvider(_log, _settings, _credentials, transport);
    }

    // ─── 4 bis. L'adresse du prestataire au TRANSPORT (§7.18.4.1, constat AST-11) ───

    /// <summary>
    /// TROISIÈME point de contrôle du §7.18.4.1, et le seul qui protège d'un objet de
    /// réglages MUTÉ EN MÉMOIRE après le chargement — ce que fait exactement ce test,
    /// puisqu'il écrit l'adresse dans les réglages sans passer par <c>Sanitize</c>.
    ///
    /// <para>Le point qui compte : le handler n'est JAMAIS appelé. Ni la clé, ni le texte
    /// de l'utilisateur ne quittent le processus — un refus après envoi n'en serait pas un.</para>
    /// </summary>
    [Theory]
    [InlineData("http://api.exemple.tld/v1")]
    [InlineData("http://192.168.1.10:11434/v1")]
    [InlineData("http://localhost.exemple.tld/v1")]
    [InlineData("https://secret@api.exemple.tld/v1")]
    public async Task Une_adresse_dangereuse_est_refusee_AVANT_tout_envoi(string url)
    {
        var transport = new FauxTransport(HttpStatusCode.OK, Completion("""{"text":"x"}"""));
        var prestataire = Prestataire(transport);
        _settings.Current.Ai.Compat.BaseUrl = url;   // muté en mémoire, après chargement

        var r = await prestataire.RewriteAsync("un texte à retoucher", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Failed, r.Status);
        Assert.False(transport.Appele);
        // §13 : le message ne répète ni l'adresse, ni un identifiant qu'elle porterait.
        Assert.DoesNotContain("exemple.tld", r.Message ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", r.Message ?? "", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Le même refus AVEC une clé, par le chemin qui la porte en clair dans ses arguments
    /// (le bouton « Tester la clé », §9.8) : la clé ne part pas et n'apparaît pas dans le
    /// message rendu à l'utilisateur.
    /// </summary>
    [Fact]
    public async Task Une_adresse_dangereuse_est_refusee_meme_avec_une_cle()
    {
        var transport = new FauxTransport(HttpStatusCode.OK, Completion("OK"));
        var prestataire = Prestataire(transport);
        _settings.Current.Ai.Compat.BaseUrl = "http://api.exemple.tld/v1";

        var r = await prestataire.TestKeyAsync("sk-une-cle-de-test", "modele-saisi", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Failed, r.Status);
        Assert.False(transport.Appele);
        Assert.Null(transport.Autorisation);
        Assert.DoesNotContain("sk-une-cle-de-test", r.Message ?? "", StringComparison.Ordinal);
    }

    /// <summary>Les adresses SÛRES passent, et partent bien où il faut : HTTPS distant,
    /// et les trois écritures de la boucle locale (Ollama sans clé, §7.18.4).</summary>
    [Theory]
    [InlineData("https://api.exemple.tld/v1", "https://api.exemple.tld/v1/chat/completions")]
    [InlineData("http://127.0.0.1:11434/v1", "http://127.0.0.1:11434/v1/chat/completions")]
    [InlineData("http://localhost:11434/v1", "http://localhost:11434/v1/chat/completions")]
    [InlineData("http://[::1]:11434/v1", "http://[::1]:11434/v1/chat/completions")]
    public async Task Une_adresse_sure_part_a_l_adresse_attendue(string url, string attendue)
    {
        var transport = new FauxTransport(HttpStatusCode.OK, Completion("""{"text":"Bonjour"}"""));
        var prestataire = Prestataire(transport);
        _settings.Current.Ai.Compat.BaseUrl = url;

        var r = await prestataire.RewriteAsync("bonjur", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Ok, r.Status);
        Assert.Equal(attendue, Assert.Single(transport.Adresses));
    }

    /// <summary>
    /// §7.18.4.1 — <b>l'instantané d'appel</b>. Le service change d'adresse dans les
    /// réglages PENDANT l'appel (ici depuis le transport lui-même, le seul endroit d'où
    /// un test peut s'intercaler au bon instant) : la reprise sans image du §7.13.9 doit
    /// repartir vers le destinataire du DÉBUT, jamais vers le nouveau.
    ///
    /// <para>Sans l'instantané, le second envoi relit <c>_settings.Current</c> et emporte
    /// la clé de l'un vers l'adresse de l'autre — le défaut vécu en sens inverse au §7.20.</para>
    /// </summary>
    [Fact]
    public async Task Un_changement_d_adresse_pendant_l_appel_ne_deplace_pas_la_reprise()
    {
        const string depart = "https://premier.exemple.tld/v1";
        const string apres = "https://second.exemple.tld/v1";

        FauxTransport? transport = null;
        transport = new FauxTransport(_ =>
        {
            // Premier envoi : refus 400 avec image ⇒ une reprise, sans elle (§7.13.9).
            // Entre les deux, l'utilisateur change de prestataire dans les Paramètres.
            _settings.Current.Ai.Compat.BaseUrl = apres;
            return Task.FromResult(transport!.Appels == 1
                ? new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("{}", Encoding.UTF8, "application/json"),
                }
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(Completion("""{"text":"Réponse"}"""), Encoding.UTF8, "application/json"),
                });
        });

        var prestataire = Prestataire(transport);
        _settings.Current.Ai.Compat.BaseUrl = depart;

        var r = await prestataire.AskAsync("une question", [1, 2, 3], CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Ok, r.Status);
        Assert.True(r.ImageOmitted);
        Assert.Equal(2, transport.Appels);
        Assert.All(transport.Adresses, a => Assert.Equal(depart + "/chat/completions", a));
    }

    /// <summary>
    /// §7.18.4.1 — la politique de REDIRECTION est la nôtre : le handler de production ne
    /// suit aucun <c>3xx</c>, sans quoi une adresse sûre au départ rejouerait la requête —
    /// clé et corps compris — vers une autre origine. Et la vérification TLS n'est jamais
    /// désactivée : aucun rappel de validation de certificat n'est posé.
    /// </summary>
    [Fact]
    public void Le_handler_de_production_refuse_les_redirections_et_garde_TLS()
    {
        using var handler = OpenAiCompatProvider.CreateTransportHandler();

        Assert.False(handler.AllowAutoRedirect);
        Assert.Null(handler.ServerCertificateCustomValidationCallback);
    }

    /// <summary>§7.18.4.1, §7.18.5 — une réponse <c>3xx</c> n'est donc pas un détour
    /// transparent mais une erreur de configuration, rendue comme telle.</summary>
    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task Une_redirection_est_une_erreur_et_ne_rejoue_rien(HttpStatusCode code)
    {
        var transport = new FauxTransport(_ =>
        {
            var reponse = new HttpResponseMessage(code);
            reponse.Headers.Location = new Uri("https://ailleurs.exemple.tld/v1/chat/completions");
            return Task.FromResult(reponse);
        });

        var r = await Prestataire(transport).RewriteAsync("un texte à retoucher", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Failed, r.Status);
        // Un SEUL envoi : la requête n'est pas rejouée vers la destination annoncée.
        Assert.Equal(1, transport.Appels);
        // Et le message NOMME la cause : un 3xx n'est pas « demande refusée », c'est une
        // adresse qui renvoie ailleurs — le seul message qui mène à la bonne correction.
        Assert.Contains("redirection", r.Message ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ailleurs", r.Message ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Une_reponse_200_rend_Ok_avec_le_texte_extrait_et_sa_nature()
    {
        // Le cas NORMAL sans sortie structurée garantie : le modèle encadre son JSON de
        // prose et d'un bloc de code (§7.18.4.3). Le `kind` est lu, donc la remise du
        // §7.13.4 continue de fonctionner sur ce prestataire.
        var transport = new FauxTransport(HttpStatusCode.OK, Completion(
            "Voici le résultat :\n```json\n{\"text\":\"Bonjour à tous\",\"kind\":\"redaction\"}\n```"));

        var r = await Prestataire(transport).RewriteAsync("bonjur a tous", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Ok, r.Status);
        Assert.Equal("Bonjour à tous", r.Text);
        Assert.Equal(AiOutputKind.Draft, r.Kind);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, AiRewriteStatus.NoKey)]
    [InlineData(HttpStatusCode.TooManyRequests, AiRewriteStatus.RateLimited)]
    public async Task Un_refus_du_service_devient_l_issue_du_mapping(HttpStatusCode code, AiRewriteStatus attendu)
    {
        var transport = new FauxTransport(code, """{"error":{"message":"clé sk-secrete refusée sur https://exemple/v1"}}""");

        var r = await Prestataire(transport).RewriteAsync("un texte à retoucher", "corrige", CancellationToken.None);

        Assert.Equal(attendu, r.Status);
        // §13 : le corps de la réponse ne remonte JAMAIS — il peut porter la clé ou l'URL.
        Assert.DoesNotContain("sk-secrete", r.Message ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("exemple", r.Message ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Un_service_injoignable_rend_Offline()
    {
        // DNS, connexion refusée, TLS — et le cas le plus fréquent en local : Ollama
        // n'est pas lancé.
        var transport = new FauxTransport(new Func<CancellationToken, Task<HttpResponseMessage>>(
            _ => throw new HttpRequestException("connexion refusée sur http://localhost:11434/v1")));

        var r = await Prestataire(transport).RewriteAsync("un texte à retoucher", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Offline, r.Status);
        Assert.DoesNotContain("http", r.Message ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Un_service_qui_traine_au_dela_du_delai_rend_TimedOut()
    {
        // Le handler respecte le jeton, comme le ferait une pile HTTP réelle. Le délai
        // vient d'`ai.timeoutSeconds` et non du client (dont le Timeout est INFINI) :
        // sans ce jeton, l'appel ne reviendrait jamais.
        var transport = new FauxTransport(async ct =>
        {
            await Task.Delay(TimeSpan.FromMinutes(1), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var r = await Prestataire(transport, delaiSecondes: 1)
            .RewriteAsync("un texte à retoucher", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.TimedOut, r.Status);
    }

    [Fact]
    public async Task Une_annulation_de_l_appelant_rend_Cancelled_et_non_TimedOut()
    {
        // Échap pendant l'attente (§7.15.6, piège 1) : les deux arrivent en
        // OperationCanceledException, seul l'état du jeton d'origine les distingue.
        using var appelant = new CancellationTokenSource();
        var transport = new FauxTransport(async ct =>
        {
            await appelant.CancelAsync();
            await Task.Delay(TimeSpan.FromMinutes(1), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var r = await Prestataire(transport).RewriteAsync("un texte à retoucher", "corrige", appelant.Token);

        Assert.Equal(AiRewriteStatus.Cancelled, r.Status);
    }

    [Fact]
    public async Task Sans_cle_aucun_en_tete_Authorization_n_est_envoye()
    {
        var transport = new FauxTransport(HttpStatusCode.OK,
            Completion("""{"text":"un texte","kind":"retouche"}"""));

        var r = await Prestataire(transport).RewriteAsync("un texte à retoucher", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Ok, r.Status);
        Assert.True(transport.Appele);
        // §2.1.1 : un « Bearer » vide serait REFUSÉ là où l'absence d'en-tête est acceptée.
        Assert.Null(transport.Autorisation);
    }

    [Fact]
    public async Task Avec_une_cle_l_en_tete_Authorization_porte_le_jeton()
    {
        // Le pendant du test précédent : sans lui, un prestataire qui n'enverrait JAMAIS
        // d'en-tête passerait pour correct.
        Assert.True(_credentials.Save(OpenAiCompatProvider.ProviderId, "sk-de-test"));
        var transport = new FauxTransport(HttpStatusCode.OK,
            Completion("""{"text":"un texte","kind":"retouche"}"""));

        await Prestataire(transport).RewriteAsync("un texte à retoucher", "corrige", CancellationToken.None);

        Assert.Equal("Bearer sk-de-test", transport.Autorisation);
    }

    [Fact]
    public void Sans_modele_saisi_le_prestataire_n_est_pas_disponible()
    {
        // §7.18.6 : aucun défaut inventé, donc aucun appel tenté — les Paramètres le
        // disent plutôt que de laisser une retouche échouer en 404.
        var prestataire = Prestataire(new FauxTransport(HttpStatusCode.OK, Completion("{}")));
        Assert.True(prestataire.IsAvailable);          // base locale, modèle saisi, sans clé

        _settings.Current.Ai.Compat.Model = "   ";
        Assert.False(prestataire.IsAvailable);
    }

    [Fact]
    public void Hors_boucle_locale_une_cle_est_exigee_pour_etre_disponible()
    {
        // §7.18.4.2 : sans clé, seule la machine de l'utilisateur est une destination
        // légitime — ailleurs, l'absence de clé est un oubli, jamais un choix.
        var prestataire = Prestataire(new FauxTransport(HttpStatusCode.OK, Completion("{}")));
        _settings.Current.Ai.Compat.BaseUrl = "https://api.exemple.test/v1";
        Assert.False(prestataire.IsAvailable);

        Assert.True(_credentials.Save(OpenAiCompatProvider.ProviderId, "sk-de-test"));
        Assert.True(prestataire.IsAvailable);
    }

    // ─── 5. La reprise sans image (§7.13.9, décision §2.3-12 du plan 28) ───
    //
    // La règle est une fonction pure de la FAÇADE (`AiRewriteService`), mais son seul
    // câblage exerçable sans réseau est ici : le prestataire de référence passe par un
    // SDK, celui-ci par un `HttpMessageHandler` qu'on peut remplacer. Les deux familles
    // restent donc ensemble.

    [Theory]
    [InlineData(400, true, false, true)]     // le SEUL cas qui rejoue
    [InlineData(400, false, false, false)]   // 400 sans image : rien à retirer
    [InlineData(401, true, false, false)]    // clé refusée : l'image n'y est pour rien
    [InlineData(400, true, true, false)]     // deuxième 400 : une seule reprise, jamais deux
    [InlineData(422, true, false, false)]
    [InlineData(500, true, false, false)]
    public void La_reprise_sans_image_ne_vaut_que_pour_un_PREMIER_400_avec_image(
        int code, bool imageJointe, bool dejaRepris, bool attendu)
    {
        // Le code de statut suffit : le corps n'entre pas dans la décision (§13) — il
        // peut porter l'URL appelée, donc parfois la clé.
        Assert.Equal(attendu, AiRewriteService.ShouldRetryWithoutImage(code, imageJointe, dejaRepris));
    }

    /// <summary>Un transport qui rend les codes donnés, DANS L'ORDRE (le dernier vaut
    /// pour les appels suivants). Le corps d'erreur porte volontairement une fausse clé
    /// et une URL : rien de tout cela ne doit ressortir.</summary>
    private static FauxTransport Sequence(params HttpStatusCode[] codes)
    {
        int rang = 0;
        return new FauxTransport(_ =>
        {
            var code = codes[Math.Min(rang++, codes.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(code)
            {
                Content = new StringContent(
                    code == HttpStatusCode.OK
                        ? Completion("""{"text":"la réponse du modèle"}""")
                        : """{"error":{"message":"clé sk-secrete refusée sur https://exemple/v1"}}""",
                    Encoding.UTF8, "application/json"),
            });
        });
    }

    [Fact]
    public async Task Un_400_avec_image_est_rejoue_une_fois_SANS_elle()
    {
        var transport = Sequence(HttpStatusCode.BadRequest, HttpStatusCode.OK);

        var r = await Prestataire(transport).AskAsync("que vois-tu ?", [1, 2, 3], CancellationToken.None);

        Assert.Equal(2, transport.Appels);
        Assert.Contains("image_url", transport.Corps[0], StringComparison.Ordinal);
        // La reprise part vraiment sans image : c'est tout l'objet du rejeu.
        Assert.DoesNotContain("image_url", transport.Corps[1], StringComparison.Ordinal);

        Assert.Equal(AiRewriteStatus.Ok, r.Status);
        Assert.Equal("la réponse du modèle", r.Text);
        // Le signal survit à la lecture du JSON : c'est lui qui pose le bandeau
        // « image non envoyée » (§7.18.1).
        Assert.True(r.ImageOmitted);
    }

    [Fact]
    public async Task Un_400_sans_image_n_est_jamais_rejoue()
    {
        var transport = Sequence(HttpStatusCode.BadRequest, HttpStatusCode.OK);

        var r = await Prestataire(transport).AskAsync("une question", imageJpeg: null, CancellationToken.None);

        Assert.Equal(1, transport.Appels);
        Assert.Equal(AiRewriteStatus.Failed, r.Status);
        Assert.False(r.ImageOmitted);
    }

    [Fact]
    public async Task Un_401_avec_image_n_est_pas_rejoue()
    {
        // Une clé refusée le restera sans l'image : rejouer coûterait un appel pour rien
        // et masquerait la vraie cause.
        var transport = Sequence(HttpStatusCode.Unauthorized, HttpStatusCode.OK);

        var r = await Prestataire(transport).AskAsync("que vois-tu ?", [1, 2, 3], CancellationToken.None);

        Assert.Equal(1, transport.Appels);
        Assert.Equal(AiRewriteStatus.NoKey, r.Status);
        Assert.False(r.ImageOmitted);
    }

    [Fact]
    public async Task Un_second_400_rend_l_erreur_normale_du_prestataire()
    {
        var transport = Sequence(HttpStatusCode.BadRequest, HttpStatusCode.BadRequest);

        var r = await Prestataire(transport).AskAsync("que vois-tu ?", [1, 2, 3], CancellationToken.None);

        Assert.Equal(2, transport.Appels);          // une seule reprise, jamais une boucle
        Assert.Equal(AiRewriteStatus.Failed, r.Status);
        Assert.Equal(OpenAiCompatProvider.MapStatus(HttpStatusCode.BadRequest).Message, r.Message);
        // Sans mention supplémentaire : l'échec n'est plus une histoire d'image.
        Assert.False(r.ImageOmitted);
        // §13 : le corps de la réponse ne remonte JAMAIS, reprise ou pas.
        Assert.DoesNotContain("sk-secrete", r.Message ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("exemple", r.Message ?? "", StringComparison.Ordinal);
    }

    // ─── 6. Le plafond d'OCTETS de la réponse (§7.18.4.2, constat AST-12) ───
    //
    // Le budget de jetons envoyé est une demande faite à un tiers ; ici, la seule limite
    // qui vaut est locale. L'adresse du service est SAISIE par l'utilisateur : un serveur
    // en panne, mal réglé ou hostile répond ce qu'il veut, et le corps était entièrement
    // matérialisé avant tout examen — corps d'erreur compris.
    //
    // Les corps volumineux de ces tests sont ENGENDRÉS (`FluxGenere`), jamais alloués
    // d'avance : un tableau de 4 Mio dans le test fausserait la mesure qu'il prétend faire.

    /// <summary>Un corps de la taille exacte demandée, et qui reste une réponse
    /// PARFAITEMENT valide : le bourrage entre dans la valeur `text` — chaque caractère y
    /// pèse un octet en UTF-8 et n'y est jamais échappé.</summary>
    private static string CompletionDeTaille(int octets)
    {
        var vide = Completion("{\"text\":\"\"}");
        int manque = octets - Encoding.UTF8.GetByteCount(vide);
        Assert.True(manque >= 0, "l'enveloppe seule dépasse déjà la taille demandée");
        return Completion("{\"text\":\"" + new string('a', manque) + "\"}");
    }

    /// <summary>Un flux qui ENGENDRE à la lecture une réponse `chat/completions`
    /// PARFAITEMENT valide de la taille demandée : ni tableau géant, ni fichier. Elle est
    /// valide à dessein — sans le plafond, elle serait lue et rendue `Ok`, et c'est ce qui
    /// rend les tests discriminants. Non « seekable », donc <c>StreamContent</c> n'en
    /// déduit aucune longueur : c'est exactement le cas `chunked`. Il retient sa
    /// libération — un dépassement doit relâcher le flux, pas le laisser ouvert.</summary>
    private sealed class FluxGenere : Stream
    {
        private readonly byte[] _debut;
        private readonly byte[] _fin;
        private readonly long _total;
        private long _pos;

        public FluxGenere(long octets)
        {
            // L'enveloppe, coupée autour du bourrage : `@` marque la place du texte.
            var enveloppe = Completion("{\"text\":\"@\"}");
            int i = enveloppe.IndexOf('@', StringComparison.Ordinal);
            _debut = Encoding.UTF8.GetBytes(enveloppe[..i]);
            _fin = Encoding.UTF8.GetBytes(enveloppe[(i + 1)..]);
            _total = Math.Max(octets, _debut.Length + _fin.Length);
        }

        public bool Libere { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = 0;
            while (n < count && _pos < _total)
            {
                buffer[offset + n] = Octet(_pos);
                _pos++;
                n++;
            }
            return n;
        }

        /// <summary>Début d'enveloppe, bourrage, fin d'enveloppe — sans jamais rien
        /// matérialiser.</summary>
        private byte Octet(long i)
        {
            if (i < _debut.Length) return _debut[i];
            long depart = _total - _fin.Length;
            return i >= depart ? _fin[(int)(i - depart)] : (byte)'a';
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            Libere = true;
            base.Dispose(disposing);
        }
    }

    /// <summary>Un contenu qui retient sa libération — celui de la PREMIÈRE réponse, pour
    /// prouver qu'elle n'est plus en mémoire quand la reprise du §7.13.9 part.</summary>
    private sealed class ContenuSuivi : HttpContent
    {
        private readonly byte[] _octets;

        public ContenuSuivi(string corps) => _octets = Encoding.UTF8.GetBytes(corps);

        public bool Libere { get; private set; }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => stream.WriteAsync(_octets, 0, _octets.Length);

        protected override bool TryComputeLength(out long length)
        {
            length = _octets.Length;
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            Libere = true;
            base.Dispose(disposing);
        }
    }

    /// <summary>Un transport qui rend le code donné avec un corps ENGENDRÉ de la taille
    /// demandée. <paramref name="longueurAnnoncee"/> non nulle ⇒ un `Content-Length`
    /// MENSONGER, ce qu'aucune borne ne doit croire.</summary>
    private static (FauxTransport Transport, FluxGenere Flux) Gros(
        HttpStatusCode code, long octets, long? longueurAnnoncee = null)
    {
        var flux = new FluxGenere(octets);
        var transport = new FauxTransport(_ =>
        {
            var contenu = new StreamContent(flux);
            if (longueurAnnoncee is { } annoncee) contenu.Headers.ContentLength = annoncee;
            return Task.FromResult(new HttpResponseMessage(code) { Content = contenu });
        });
        return (transport, flux);
    }

    /// <summary>
    /// La limite EXACTE est admise : le plafond protège d'une réponse-piège, il ne rogne
    /// aucune réponse légitime. Ce test est le garde-fou de la non-régression — sans lui,
    /// un plafond posé un octet trop bas casserait le produit sans que rien ne le dise.
    /// </summary>
    [Fact]
    public async Task Une_reponse_exactement_au_plafond_est_lue_normalement()
    {
        var corps = CompletionDeTaille(OpenAiCompatProvider.MaxReponseOctets);
        Assert.Equal(OpenAiCompatProvider.MaxReponseOctets, Encoding.UTF8.GetByteCount(corps));
        var transport = new FauxTransport(HttpStatusCode.OK, corps);

        var r = await Prestataire(transport).RewriteAsync("un texte", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Ok, r.Status);
        Assert.StartsWith("aaaa", r.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Un octet de plus, et la réponse est refusée — alors qu'elle est un JSON
    /// PARFAITEMENT lisible. C'est le point du constat : rien de ce qui dépasse n'est
    /// analysé, et surtout pas la part reçue (une troncature n'est jamais un succès).
    /// </summary>
    [Fact]
    public async Task Un_seul_octet_au_dela_du_plafond_refuse_toute_la_reponse()
    {
        var corps = CompletionDeTaille(OpenAiCompatProvider.MaxReponseOctets + 1);
        var transport = new FauxTransport(HttpStatusCode.OK, corps);

        var r = await Prestataire(transport).RewriteAsync("un texte", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Failed, r.Status);
        Assert.True(string.IsNullOrEmpty(r.Text), "aucun texte ne doit sortir d'une réponse hors plafond");
        Assert.Contains("volumineuse", r.Message ?? "", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Le cas `chunked` : aucune longueur annoncée, donc rien à vérifier avant de lire.
    /// Seuls comptent les octets REÇUS — et le flux est relâché au refus.
    /// </summary>
    [Fact]
    public async Task Un_corps_sans_longueur_annoncee_est_borne_aux_octets_recus()
    {
        var (transport, flux) = Gros(HttpStatusCode.OK, OpenAiCompatProvider.MaxReponseOctets + 64 * 1024);

        var r = await Prestataire(transport).RewriteAsync("un texte", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Failed, r.Status);
        // Le corps engendré est un JSON VALIDE : sans plafond il serait lu et rendu `Ok`.
        // C'est le message qui prouve lequel des deux refus a eu lieu.
        Assert.Contains("volumineuse", r.Message ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.True(string.IsNullOrEmpty(r.Text));
        Assert.True(flux.Libere, "le flux de la réponse refusée doit être libéré");
    }

    /// <summary>
    /// `Content-Length` n'est pas une preuve : il peut être FAUX. Un en-tête qui annonce
    /// 42 octets ne lève pas le plafond pour les 4 Mio qui arrivent derrière.
    /// </summary>
    [Fact]
    public async Task Une_longueur_annoncee_trompeuse_ne_leve_pas_le_plafond()
    {
        var (transport, _) = Gros(HttpStatusCode.OK,
            OpenAiCompatProvider.MaxReponseOctets + 64 * 1024, longueurAnnoncee: 42);

        var r = await Prestataire(transport).RewriteAsync("un texte", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Failed, r.Status);
        Assert.Contains("volumineuse", r.Message ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.True(string.IsNullOrEmpty(r.Text));
    }

    /// <summary>
    /// Le corps d'ERREUR emprunte le même chemin et échappait au même contrôle : un 500
    /// qui répond 4 Mio de prose est borné comme le reste, et rien de ce corps ne remonte
    /// à l'utilisateur (§13).
    /// </summary>
    [Fact]
    public async Task Un_enorme_corps_d_erreur_HTTP_est_borne_lui_aussi()
    {
        var (transport, flux) = Gros(HttpStatusCode.InternalServerError,
            OpenAiCompatProvider.MaxReponseOctets + 64 * 1024);

        var r = await Prestataire(transport).RewriteAsync("un texte", "corrige", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Failed, r.Status);
        // Le plafond tombe AVANT le mapping du code 500 : c'est la preuve que le corps
        // d'erreur est borné lui aussi, et non lu en entier avant d'être jeté.
        Assert.Contains("volumineuse", r.Message ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("aaaa", r.Message ?? "", StringComparison.Ordinal);
        Assert.True(flux.Libere);
    }

    /// <summary>
    /// Conséquence produit (§7.15) : la correction automatique reste fail-open. Une
    /// réponse hors plafond ne rend AUCUN texte — donc le texte d'origine de la dictée
    /// est celui qui part, et l'utilisateur n'est pas averti d'un incident qui ne lui
    /// coûte rien.
    /// </summary>
    [Fact]
    public async Task La_correction_automatique_hors_plafond_ne_rend_aucun_texte()
    {
        var (transport, _) = Gros(HttpStatusCode.OK, OpenAiCompatProvider.MaxReponseOctets + 64 * 1024);
        var prestataire = Prestataire(transport);
        _settings.Current.Ai.AutoCorrect = true;

        var r = await prestataire.CorrectAsync("la dictée de l'utilisateur", CancellationToken.None);

        Assert.NotEqual(AiRewriteStatus.Ok, r.Status);
        Assert.Contains("volumineuse", r.Message ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.True(string.IsNullOrEmpty(r.Text),
            "un texte rendu ici écraserait la dictée par une réponse jamais lue");
    }

    /// <summary>
    /// Le plafond vaut PAR TENTATIVE : la reprise sans image (§7.13.9) ne doit donc pas
    /// cumuler deux corps en mémoire. La première réponse — corps d'erreur compris — est
    /// libérée AVANT que la seconde ne soit demandée, sans quoi un appel unique pèserait
    /// deux fois le plafond.
    /// </summary>
    [Fact]
    public async Task La_reprise_sans_image_libere_la_premiere_reponse_avant_de_repartir()
    {
        ContenuSuivi? premier = null;
        bool libereQuandLaRepriseEstPartie = false;
        int rang = 0;
        var transport = new FauxTransport(_ =>
        {
            if (++rang == 1)
            {
                premier = new ContenuSuivi("""{"error":{"message":"image refusée"}}""");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = premier });
            }
            libereQuandLaRepriseEstPartie = premier!.Libere;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(Completion("""{"text":"la réponse"}"""), Encoding.UTF8, "application/json"),
            });
        });

        var r = await Prestataire(transport).AskAsync("que vois-tu ?", [1, 2, 3], CancellationToken.None);

        Assert.Equal(2, transport.Appels);
        Assert.True(libereQuandLaRepriseEstPartie,
            "la première réponse doit être libérée avant que la reprise ne parte");
        Assert.Equal(AiRewriteStatus.Ok, r.Status);
        Assert.True(r.ImageOmitted);
    }

    /// <summary>
    /// La fonction PURE qui reconnaît le dépassement : ce qui décide de la forme de
    /// l'échec rendu se prend en défaut sans réseau. Un incident de réseau ordinaire ne
    /// doit JAMAIS être annoncé comme une réponse trop volumineuse, et réciproquement —
    /// sinon le journal accuse le mauvais coupable.
    /// </summary>
    [Fact]
    public void Le_depassement_du_plafond_se_distingue_d_un_incident_de_reseau()
    {
        Assert.False(OpenAiCompatProvider.IsResponseTooLarge(null));
        Assert.False(OpenAiCompatProvider.IsResponseTooLarge(new HttpRequestException("connexion refusée")));
        Assert.False(OpenAiCompatProvider.IsResponseTooLarge(
            new HttpRequestException(HttpRequestError.ConnectionError, "connexion refusée")));

        var depassement = new HttpRequestException(HttpRequestError.ConfigurationLimitExceeded, "plafond");
        Assert.True(OpenAiCompatProvider.IsResponseTooLarge(depassement));
        // Enveloppée : selon le chemin, le runtime lève directement ou emballe.
        Assert.True(OpenAiCompatProvider.IsResponseTooLarge(
            new HttpRequestException("échec d'envoi", depassement)));
    }
}
