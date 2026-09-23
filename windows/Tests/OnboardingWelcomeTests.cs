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
    private static readonly string[] LesDeuxLangues = { "fr", "en" };

    /// <summary>Une seule bascule, vers l'anglais.</summary>
    private static readonly string[] BasculeVersLAnglais = { "en" };

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly StockageCapricieux _stockage = new();

    /// <summary>Ce que le délégué de bascule a reçu — l'interface a basculé si, et
    /// seulement si, cette liste a grossi (§18.3).</summary>
    private readonly List<string> _appliquees = new();

    /// <summary>Le nombre de départs de téléchargement demandés (§17.4, ①).</summary>
    private int _departs;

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
    private SettingsService Reglages(string langueDeDepart = "fr")
    {
        var reglages = new SettingsService(_log, _dir, _stockage);
        reglages.Current.Appearance.Language = langueDeDepart;
        return reglages;
    }

    private OnboardingWelcome Accueil(SettingsService reglages)
        => new(reglages, _log, _appliquees.Add, () => _departs++);

    /// <summary>La langue que porte réellement le FICHIER, relue par un service neuf sur le
    /// vrai système de fichiers : « persistée » veut dire sur le disque, pas en mémoire.</summary>
    private string SurLeDisque() => new SettingsService(_log, _dir).Load().Appearance.Language;

    // ------------------------------------------------------------------ ① la langue

    [Fact]
    public void La_langue_choisie_est_persistee_et_appliquee()
    {
        var reglages = Reglages();
        var accueil = Accueil(reglages);

        var ecriture = accueil.Choisir("en");

        Assert.True(ecriture.Succeeded);
        Assert.Equal("en", accueil.LangueRetenue);
        Assert.Equal(BasculeVersLAnglais, _appliquees);
        Assert.Equal("en", SurLeDisque());
    }

    [Fact]
    public void Une_ecriture_ratee_n_annonce_jamais_la_langue_comme_retenue()
    {
        var reglages = Reglages();
        var accueil = Accueil(reglages);
        _stockage.EchecEcriture = new UnauthorizedAccessException("profil en lecture seule");

        var ecriture = accueil.Choisir("en");

        Assert.False(ecriture.Succeeded);
        Assert.Equal(PersistIssue.AccessDenied, ecriture.Issue);
        Assert.Equal(ecriture, accueil.DerniereEcriture);

        // Rien n'a été retenu : ni annoncé, ni appliqué, ni laissé en mémoire.
        Assert.Equal("fr", accueil.LangueRetenue);
        Assert.Empty(_appliquees);
        Assert.Equal("fr", reglages.Current.Appearance.Language);
    }

    [Fact]
    public void Une_langue_inconnue_ne_remplace_jamais_le_reglage()
    {
        var reglages = Reglages();
        var accueil = Accueil(reglages);

        var ecriture = accueil.Choisir("kl");

        Assert.True(ecriture.Succeeded);
        Assert.Equal("fr", accueil.LangueRetenue);
        Assert.Equal("fr", SurLeDisque());
    }

    [Theory]
    [InlineData("en", "fr", "en")]
    [InlineData("FR", "en", "fr")]     // la casse du catalogue fait foi (§18.1)
    [InlineData("  en  ", "fr", "en")]
    [InlineData("zz", "fr", "fr")]     // une langue inventée retombe sur la courante
    [InlineData("", "en", "en")]
    [InlineData(null, "fr", "fr")]
    public void La_langue_a_ecrire_est_toujours_une_langue_admise(string? demande, string courante, string attendu)
        => Assert.Equal(attendu, OnboardingWelcome.LangueAEcrire(demande, courante));

    [Fact]
    public void Les_langues_offertes_sont_celles_du_catalogue()
        => Assert.Equal(LesDeuxLangues, OnboardingWelcome.LanguesOffertes);

    [Fact]
    public void Chaque_langue_offerte_porte_son_nom_natif_dans_les_deux_catalogues()
    {
        // Une langue ajoutée au catalogue (§18.1) sans son nom natif afficherait la CLÉ à
        // l'écran ① : ce test est ce qui l'interdit. Le nom d'une langue ne se traduit pas
        // — d'où l'égalité entre les deux cultures, portée par la liste blanche nommée.
        foreach (var langue in OnboardingWelcome.LanguesOffertes)
        {
            var cle = "Parcours_Langue_" + langue;
            var neutre = Loc.TDans(cle, CultureInfo.InvariantCulture);

            Assert.NotEqual(cle, neutre);
            Assert.False(string.IsNullOrWhiteSpace(neutre));
            Assert.Equal(neutre, Loc.TDans(cle, CultureInfo.GetCultureInfo("en")));
        }
    }

    // -------------------------------------------------------- ① le départ du modèle

    [Fact]
    public void Le_telechargement_part_exactement_une_fois_meme_si_l_ecran_est_revisite()
    {
        var accueil = Accueil(Reglages());
        Assert.False(accueil.TelechargementDemarre);

        accueil.Quitter();
        accueil.Quitter();   // écran revisité : un retour en arrière, puis « Passer » (§17.6)
        accueil.Quitter();

        Assert.Equal(1, _departs);
        Assert.True(accueil.TelechargementDemarre);
    }

    [Fact]
    public void Choisir_une_langue_ne_lance_aucun_telechargement()
    {
        // Le départ est à la SORTIE de l'écran, pas à la sélection : sinon changer d'avis
        // deux fois lancerait deux tentatives avant même d'avoir cliqué « Continuer ».
        var accueil = Accueil(Reglages());

        accueil.Choisir("en");
        accueil.Choisir("fr");

        Assert.Equal(0, _departs);
        Assert.False(accueil.TelechargementDemarre);
    }

    [Fact]
    public void Un_depart_qui_jette_ne_rouvre_pas_la_porte()
    {
        // Le drapeau est posé AVANT l'appel : une tentative qui explose ne doit pas
        // autoriser une seconde, qui irait se cogner au verrou `install.lock` (§3.4).
        var accueil = new OnboardingWelcome(Reglages(), _log, _appliquees.Add,
            () => { _departs++; throw new InvalidOperationException("moteur indisponible"); });

        Assert.Throws<InvalidOperationException>(accueil.Quitter);
        accueil.Quitter();

        Assert.Equal(1, _departs);
    }
}
