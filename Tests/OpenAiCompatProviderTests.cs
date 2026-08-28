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
// Aucun de ces tests n'atteint le réseau : aucun n'instancie de client HTTP.
using System.Net;
using System.Text.Json;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class OpenAiCompatProviderTests
{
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
}
