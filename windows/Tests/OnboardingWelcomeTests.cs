// Tests/OnboardingWelcomeTests.cs — l'écran ① du parcours de premier lancement (§17.4, ①).
//
// Trois contrats, et ce sont EUX qui coûteraient cher s'ils cédaient :
//
//   1. la langue choisie est écrite dans `appearance.language` (§18.4) par le chemin qui
//      rend un `PersistResult` (§9.7), et l'interface bascule ;
//   2. une écriture RATÉE n'annonce jamais la langue comme retenue — sinon l'application
//      tournerait dans une langue que le fichier ne porte pas, et le redémarrage la
//      perdrait sans un mot (le patron d'AST-10) ;
//   3. le téléchargement du modèle part à la SORTIE de l'écran, exactement une fois même
//      si l'écran est revisité — deux départs iraient se cogner au verrou `install.lock`
//      (§3.4 point 7), que le parcours doit observer et non mettre à l'épreuve.
//
// Le disque plein ne se provoque pas dans une suite de tests : on injecte le stockage
// (§10.1 contrat 6), sur un dossier temporaire — sans les deux, éprouver un échec
// d'écriture toucherait aux réglages RÉELS de qui lance la compilation. Aucun réseau : le
// départ du téléchargement est un délégué, jamais un `HttpClient` (doctrine
// `BuildInvocation`, Annexe D 92-93).

using System.Globalization;
using System.IO;
using VoxLocal.Core;
using VoxLocal.Resources;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class OnboardingWelcomeTests : IDisposable
{
    /// <summary>Les deux langues du catalogue (§18.1), dans leur ordre de présentation.</summary>
    private static readonly string[] BothLanguages = { "fr", "en" };

    /// <summary>Une seule bascule, vers l'anglais.</summary>
    private static readonly string[] SwitchToEnglish = { "en" };

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly FlakyStorage _storage = new();

    /// <summary>Ce que le délégué de bascule a reçu — l'interface a basculé si, et
    /// seulement si, cette liste a grossi (§18.3).</summary>
    private readonly List<string> _applied = new();

    /// <summary>Le nombre de départs de téléchargement demandés (§17.4, ①).</summary>
    private int _starts;

    public OnboardingWelcomeTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    /// <summary>Des réglages de test dont la langue de départ est POSÉE : le défaut du poste
    /// dépend de la culture de Windows (§18.4), et un test ne doit pas en dépendre.</summary>
    private SettingsService NewSettingsService(string startLanguage = "fr")
    {
        var settings = new SettingsService(_log, _dir, _storage);
        settings.Current.Appearance.Language = startLanguage;
        return settings;
    }

    private OnboardingWelcome Welcome(SettingsService settings)
        => new(settings, _log, _applied.Add, () => _starts++);

    /// <summary>La langue que porte réellement le FICHIER, relue par un service neuf sur le
    /// vrai système de fichiers : « persistée » veut dire sur le disque, pas en mémoire.</summary>
    private string OnDisk() => new SettingsService(_log, _dir).Load().Appearance.Language;

    // ------------------------------------------------------------------ ① la langue

    [Fact]
    public void La_langue_choisie_est_persistee_et_appliquee()
    {
        var settings = NewSettingsService();
        var welcome = Welcome(settings);

        var write = welcome.Choose("en");

        Assert.True(write.Succeeded);
        Assert.Equal("en", welcome.ChosenLanguage);
        Assert.Equal(SwitchToEnglish, _applied);
        Assert.Equal("en", OnDisk());
    }

    [Fact]
    public void Une_ecriture_ratee_n_annonce_jamais_la_langue_comme_retenue()
    {
        var settings = NewSettingsService();
        var welcome = Welcome(settings);
        _storage.WriteFailure = new UnauthorizedAccessException("profil en lecture seule");

        var write = welcome.Choose("en");

        Assert.False(write.Succeeded);
        Assert.Equal(PersistIssue.AccessDenied, write.Issue);
        Assert.Equal(write, welcome.LastWrite);

        // Rien n'a été retenu : ni annoncé, ni appliqué, ni laissé en mémoire.
        Assert.Equal("fr", welcome.ChosenLanguage);
        Assert.Empty(_applied);
        Assert.Equal("fr", settings.Current.Appearance.Language);
    }

    [Fact]
    public void Une_langue_inconnue_ne_remplace_jamais_le_reglage()
    {
        var settings = NewSettingsService();
        var welcome = Welcome(settings);

        var write = welcome.Choose("kl");

        Assert.True(write.Succeeded);
        Assert.Equal("fr", welcome.ChosenLanguage);
        Assert.Equal("fr", OnDisk());
    }

    [Theory]
    [InlineData("en", "fr", "en")]
    [InlineData("FR", "en", "fr")]     // la casse du catalogue fait foi (§18.1)
    [InlineData("  en  ", "fr", "en")]
    [InlineData("zz", "fr", "fr")]     // une langue inventée retombe sur la courante
    [InlineData("", "en", "en")]
    [InlineData(null, "fr", "fr")]
    public void La_langue_a_ecrire_est_toujours_une_langue_admise(string? requested, string current, string expected)
        => Assert.Equal(expected, OnboardingWelcome.LanguageToWrite(requested, current));

    [Fact]
    public void Les_langues_offertes_sont_celles_du_catalogue()
        => Assert.Equal(BothLanguages, OnboardingWelcome.OfferedLanguages);

    [Fact]
    public void Chaque_langue_offerte_porte_son_nom_natif_dans_les_deux_catalogues()
    {
        // Une langue ajoutée au catalogue (§18.1) sans son nom natif afficherait la CLÉ à
        // l'écran ① : ce test est ce qui l'interdit. Le nom d'une langue ne se traduit pas
        // — d'où l'égalité entre les deux cultures, portée par la liste blanche nommée.
        foreach (var language in OnboardingWelcome.OfferedLanguages)
        {
            var key = "Parcours_Langue_" + language;
            var neutral = Loc.TIn(key, CultureInfo.InvariantCulture);

            Assert.NotEqual(key, neutral);
            Assert.False(string.IsNullOrWhiteSpace(neutral));
            Assert.Equal(neutral, Loc.TIn(key, CultureInfo.GetCultureInfo("en")));
        }
    }

    // -------------------------------------------------------- ① le départ du modèle

    [Fact]
    public void Le_telechargement_part_exactement_une_fois_meme_si_l_ecran_est_revisite()
    {
        var welcome = Welcome(NewSettingsService());
        Assert.False(welcome.DownloadStarted);

        welcome.Leave();
        welcome.Leave();   // écran revisité : un retour en arrière, puis « Passer » (§17.6)
        welcome.Leave();

        Assert.Equal(1, _starts);
        Assert.True(welcome.DownloadStarted);
    }

    [Fact]
    public void Choisir_une_langue_ne_lance_aucun_telechargement()
    {
        // Le départ est à la SORTIE de l'écran, pas à la sélection : sinon changer d'avis
        // deux fois lancerait deux tentatives avant même d'avoir cliqué « Continuer ».
        var welcome = Welcome(NewSettingsService());

        welcome.Choose("en");
        welcome.Choose("fr");

        Assert.Equal(0, _starts);
        Assert.False(welcome.DownloadStarted);
    }

    [Fact]
    public void Un_depart_qui_jette_ne_rouvre_pas_la_porte()
    {
        // Le drapeau est posé AVANT l'appel : une tentative qui explose ne doit pas
        // autoriser une seconde, qui irait se cogner au verrou `install.lock` (§3.4).
        var welcome = new OnboardingWelcome(NewSettingsService(), _log, _applied.Add,
            () => { _starts++; throw new InvalidOperationException("moteur indisponible"); });

        Assert.Throws<InvalidOperationException>(welcome.Leave);
        welcome.Leave();

        Assert.Equal(1, _starts);
    }
}
