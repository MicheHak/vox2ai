// Tests/AiProviderRoutingTests.cs — routage de la façade vers un prestataire (§7.18.2),
// lot P du plan 27.
//
// Ce qui est testable ici, et rien d'autre : le CHOIX du chemin. Aucun octet ne quitte
// la machine — le prestataire de ce fichier est un faux, et le chemin de repli est
// exercé sur un réglage désactivé, qui rend son verdict sans appel réseau (même
// doctrine que `AutoCorrectTests` : ce qui décide d'un envoi doit pouvoir être pris en
// défaut sans réseau, Annexe D 92/93).
//
// Trois familles :
//   1. le prestataire enregistré sous `ai.provider` reçoit les quatre appels ;
//   2. sans prestataire enregistré sous cet identifiant, le chemin Anthropic
//      historique reprend la main — la non-régression du parc existant ;
//   3. les bornes de `ai.provider` dans Sanitize.
using System.IO;
using System.Text.Json;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>
/// Prestataire de test : il n'appelle rien, il ENREGISTRE. Chaque méthode rend un
/// texte reconnaissable, ce qui distingue sans ambiguïté « le faux a répondu » de
/// « la façade a répondu » — les deux chemins rendent le même type.
/// </summary>
internal sealed class FauxPrestataire : IAiProvider
{
    public FauxPrestataire(string id = "fake", bool disponible = true)
    {
        Id = id;
        IsAvailable = disponible;
    }

    public string Id { get; }
    public string DisplayName => "Faux prestataire";
    public bool IsAvailable { get; }
    public AiProviderCapabilities Capabilities { get; } = new(
        SupportsPowerScale: false, GuaranteedStructuredOutput: false, KeyOptional: true,
        SupportsImages: false, SupportsSpeech: false);

    /// <summary>Les appels reçus, dans l'ordre — c'est la preuve du routage.</summary>
    public List<string> Appels { get; } = new();

    public Task<AiRewriteResult> RewriteAsync(string text, string instruction, CancellationToken ct)
    {
        Appels.Add($"rewrite:{text}|{instruction}");
        return Task.FromResult(AiRewriteResult.Ok("FAUX-RETOUCHE"));
    }

    public Task<AiRewriteResult> AskAsync(string question, byte[]? imageJpeg, CancellationToken ct)
    {
        // §7.13.9 : le POIDS de la pièce jointe, jamais ses octets — la preuve du routage
        // reste une chaîne comparable.
        Appels.Add($"ask:{question}" + (imageJpeg is { Length: > 0 } ? $"|image:{imageJpeg.Length}" : ""));
        return Task.FromResult(AiRewriteResult.Ok("FAUX-REPONSE"));
    }

    public Task<AiRewriteResult> CorrectAsync(string text, CancellationToken ct)
    {
        Appels.Add($"correct:{text}");
        return Task.FromResult(AiRewriteResult.Ok("FAUX-CORRECTION"));
    }

    public Task<AiRewriteResult> TestKeyAsync(string apiKey, string model, CancellationToken ct)
    {
        Appels.Add($"testkey:{model}");
        return Task.FromResult(AiRewriteResult.Ok("FAUX-CLE"));
    }
}

public class AiProviderRoutingTests : IDisposable
{
    /// <summary>Mêmes options que SettingsService : le camelCase fait partie du contrat
    /// de compatibilité du fichier (CA1869 : une seule instance).</summary>
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>CA1861 : tableau constant sorti de l'appel (motif des tests voisins).</summary>
    private static readonly string[] QuatreAppels =
    [
        "rewrite:bonjour|en majuscules",
        "ask:quelle heure est-il",
        "correct:un text a corriger",
        "testkey:modele-saisi",
    ];

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly SettingsService _settings;
    private readonly CredentialStore _credentials;

    public AiProviderRoutingTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        // Jamais Load() ni Save() : on part des défauts et on ne touche pas au fichier
        // réel de l'utilisateur.
        _settings = new SettingsService(_log);
        _credentials = new CredentialStore(_log, _dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        // CA1816 : neutraliser le finaliseur d'un éventuel dérivé (motif des tests voisins).
        GC.SuppressFinalize(this);
    }

    /// <summary>Appel direct de l'assainissement, jamais via Load() (motif d'AutoCorrectTests).</summary>
    private static void Sanitize(Settings s) => SettingsService.Sanitize(s);

    private AiRewriteService Facade(params IAiProvider[] prestataires)
        => new(_log, _settings, _credentials, prestataires);

    // ─── §7.18.2 : le prestataire enregistré prend la main ───────────────────

    [Fact]
    public async Task Les_quatre_appels_partent_au_prestataire_enregistre()
    {
        var faux = new FauxPrestataire();
        _settings.Current.Ai.Provider = "fake";
        // Volontairement TOUT ÉTEINT : les gardes de la façade (désactivé, pas de clé)
        // rendraient Disabled/NoKey. Si les quatre résultats sont « FAUX-… », c'est que
        // le routage a précédé la garde — et rien n'est parti sur le réseau.
        _settings.Current.Ai.Enabled = false;
        var ai = Facade(faux);

        var retouche = await ai.RewriteAsync("bonjour", "en majuscules", CancellationToken.None);
        var question = await ai.AskAsync("quelle heure est-il", null, CancellationToken.None);
        var correction = await ai.CorrectAsync("un text a corriger", CancellationToken.None);
        var cle = await ai.TestKeyAsync("sk-peu-importe", "modele-saisi", CancellationToken.None);

        Assert.Equal("FAUX-RETOUCHE", retouche.Text);
        Assert.Equal("FAUX-REPONSE", question.Text);
        Assert.Equal("FAUX-CORRECTION", correction.Text);
        Assert.Equal("FAUX-CLE", cle.Text);
        // Les arguments traversent la façade tels quels : elle route, elle ne réécrit pas.
        Assert.Equal(QuatreAppels, faux.Appels);
    }

    [Fact]
    public void IsAvailable_est_celui_du_prestataire_enregistre()
    {
        // §2.1.1 : sur un prestataire à clé facultative, « disponible » ne veut PAS dire
        // « une clé existe ». Sans clé et IA désactivée, la façade dirait faux.
        _settings.Current.Ai.Provider = "fake";
        _settings.Current.Ai.Enabled = false;

        Assert.True(Facade(new FauxPrestataire()).IsAvailable);
        Assert.False(Facade(new FauxPrestataire(disponible: false)).IsAvailable);
    }

    [Fact]
    public async Task Seul_le_prestataire_dont_l_identifiant_correspond_est_choisi()
    {
        var anthropic = new FauxPrestataire("anthropic");
        var compat = new FauxPrestataire("openai-compat");
        _settings.Current.Ai.Provider = "openai-compat";
        var ai = Facade(anthropic, compat);

        await ai.AskAsync("q", null, CancellationToken.None);

        Assert.Empty(anthropic.Appels);
        Assert.Single(compat.Appels);
    }

    // ─── §7.18.2 : sans registre, le chemin historique, inchangé ─────────────

    [Fact]
    public async Task Sans_prestataire_enregistre_le_chemin_existant_reprend_la_main()
    {
        // Aucun registre : le comportement d'avant le plan 27, à la lettre — la garde
        // « IA désactivée » de la façade répond, sans réseau.
        _settings.Current.Ai.Provider = "fake";
        _settings.Current.Ai.Enabled = false;
        var ai = new AiRewriteService(_log, _settings, _credentials);

        var retouche = await ai.RewriteAsync("bonjour", "en majuscules", CancellationToken.None);
        var question = await ai.AskAsync("quelle heure est-il", null, CancellationToken.None);
        var correction = await ai.CorrectAsync("un text a corriger", CancellationToken.None);

        Assert.Equal(AiRewriteStatus.Disabled, retouche.Status);
        Assert.Equal(AiRewriteStatus.Disabled, question.Status);
        Assert.Equal(AiRewriteStatus.Disabled, correction.Status);
        Assert.False(ai.IsAvailable);
    }

    [Fact]
    public async Task Un_identifiant_absent_du_registre_ne_capte_pas_l_appel()
    {
        // Le registre existe mais ne contient PAS l'identifiant demandé : on ne sert
        // surtout pas « le seul prestataire enregistré » par commodité.
        var faux = new FauxPrestataire("openai-compat");
        _settings.Current.Ai.Provider = "anthropic";
        _settings.Current.Ai.Enabled = false;
        var ai = Facade(faux);

        var retouche = await ai.RewriteAsync("bonjour", "en majuscules", CancellationToken.None);

        Assert.Empty(faux.Appels);
        Assert.Equal(AiRewriteStatus.Disabled, retouche.Status);
    }

    // ─── §7.18.3 : le prestataire de référence est une entrée du registre ───

    [Fact]
    public async Task Un_faux_prestataire_enregistre_sous_anthropic_prend_la_main()
    {
        // Lot P2 : le code SDK est parti dans AnthropicApiProvider, que le constructeur
        // enregistre d'office sous « anthropic ». Le défaut n'est donc plus un chemin à
        // part dans la façade mais une ENTRÉE du registre — donc substituable. Deux
        // conséquences testées d'un coup : le faux capte l'identifiant nominal, et il
        // capte aussi le repli d'un identifiant absent, qui passe désormais par lui.
        var faux = new FauxPrestataire("anthropic");
        _settings.Current.Ai.Enabled = false;   // les gardes d'avant auraient rendu Disabled
        var ai = Facade(faux);

        _settings.Current.Ai.Provider = "anthropic";
        var nominal = await ai.RewriteAsync("bonjour", "en majuscules", CancellationToken.None);

        _settings.Current.Ai.Provider = "inconnu";
        var repli = await ai.CorrectAsync("un text a corriger", CancellationToken.None);

        Assert.Equal("FAUX-RETOUCHE", nominal.Text);
        Assert.Equal("FAUX-CORRECTION", repli.Text);
        // IsAvailable suit le même chemin : c'est le prestataire du registre qui répond.
        Assert.True(ai.IsAvailable);
    }

    [Fact]
    public void Le_prestataire_de_reference_annonce_ses_capacites()
    {
        // §7.18.3 : effort OUI, sortie structurée garantie OUI, clé OBLIGATOIRE — c'est ce
        // quatuor (images comprises depuis le plan 28) que le reste du code interrogera
        // plutôt que « est-ce Anthropic ? ».
        var anthropic = new AnthropicApiProvider(_log, _settings, _credentials);

        Assert.Equal("anthropic", anthropic.Id);
        Assert.Equal(AnthropicApiProvider.ProviderId, anthropic.Id);
        Assert.False(string.IsNullOrWhiteSpace(anthropic.DisplayName));
        Assert.True(anthropic.Capabilities.SupportsPowerScale);
        Assert.True(anthropic.Capabilities.GuaranteedStructuredOutput);
        Assert.False(anthropic.Capabilities.KeyOptional);

        // §7.13.9 (plan 28, décision §2.4-15) : le prestataire de référence accepte les
        // images, et cette valeur ne dépend d'AUCUN réglage — ni du modèle, ni de
        // l'attestation du prestataire compatible, qui ne le concerne pas.
        Assert.True(anthropic.Capabilities.SupportsImages);
        _settings.Current.Ai.Compat.ImagesAttested = false;
        _settings.Current.Ai.Model = "claude-haiku-4-5-20251001";
        Assert.True(anthropic.Capabilities.SupportsImages);

        // « Disponible » = IA activée ET clé enregistrée, inchangé depuis le §7.12.1. Le
        // magasin de ce test est un dossier temporaire vide : aucune clé, donc faux même
        // une fois l'IA activée.
        _settings.Current.Ai.Enabled = true;
        Assert.False(anthropic.IsAvailable);
    }

    // ─── §7.18.2 : les bornes de `ai.provider` ──────────────────────────────

    [Fact]
    public void Anthropic_par_defaut()
    {
        Assert.Equal("anthropic", Settings.CreateDefault().Ai.Provider);
    }

    [Theory]
    [InlineData("anthropic", "anthropic")]
    [InlineData("openai-compat", "openai-compat")]
    [InlineData("", "anthropic")]
    [InlineData("   ", "anthropic")]
    [InlineData("fake", "anthropic")]
    [InlineData("Anthropic", "anthropic")]        // casse inattendue ⇒ le défaut
    [InlineData("OPENAI-COMPAT", "anthropic")]
    public void Sanitize_borne_le_prestataire(string saisi, string attendu)
    {
        var s = Settings.CreateDefault();
        s.Ai.Provider = saisi;

        Sanitize(s);

        Assert.Equal(attendu, s.Ai.Provider);
    }

    [Fact]
    public void Un_settings_json_d_avant_le_plan_27_est_une_installation_anthropic()
    {
        // Non-régression du parc : le champ n'existe pas dans le fichier, il ne doit ni
        // rester nul ni faire échouer la lecture.
        const string json = """{ "ai": { "enabled": true, "model": "claude-sonnet-5" } }""";

        var s = JsonSerializer.Deserialize<Settings>(json, JsonOpts)!;
        Sanitize(s);

        Assert.Equal("anthropic", s.Ai.Provider);
    }

    [Fact]
    public void Un_prestataire_nul_dans_le_fichier_retombe_sur_anthropic()
    {
        const string json = """{ "ai": { "provider": null } }""";

        var s = JsonSerializer.Deserialize<Settings>(json, JsonOpts)!;
        Sanitize(s);

        Assert.Equal("anthropic", s.Ai.Provider);
    }
}
