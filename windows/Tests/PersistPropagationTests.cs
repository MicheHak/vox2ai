// Tests/PersistPropagationTests.cs — la PROPAGATION du résultat de persistance
// (§9.7, §10.1 contrat 4, constat AST-10, part G2).
//
// Le lot précédent (G1) a fait rendre un résultat aux services. Un `TrySave` disponible
// mais non employé partout laisse pourtant le défaut entier : c'est l'appelant qui
// annonce « enregistré », et c'est donc l'appelant qu'il faut éprouver. Trois chemins ici,
// qui sont exactement les trois nommés au contrat : la phrase de la barre d'état, la
// sauvegarde DIFFÉRÉE du cran de puissance, et les favoris.
//
// Aucun disque n'est réellement rempli : le stockage est injecté (§10.1 contrat 6), le
// dossier est temporaire, et aucun texte d'utilisateur n'apparaît (§13).
using System.IO;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>La phrase affichée est DÉDUITE du résultat — fonction pure, parce que c'est
/// elle qui décide si l'utilisateur lit une promesse (§9.7).</summary>
public class PersistAnnouncementTests
{
    [Fact]
    public void Une_ecriture_reussie_donne_l_accuse_historique()
    {
        Assert.Equal("Modifications enregistrées", PersistAnnouncement.For(PersistResult.Ok));
        Assert.True(PersistAnnouncement.FadesAway(PersistResult.Ok));
    }

    [Fact]
    public void Une_ecriture_ratee_n_annonce_jamais_un_enregistrement()
    {
        foreach (var cause in new[]
                 {
                     PersistIssue.DiskFull, PersistIssue.AccessDenied,
                     PersistIssue.DestinationUnavailable, PersistIssue.Serialization,
                     PersistIssue.Unknown,
                 })
        {
            var phrase = PersistAnnouncement.For(PersistResult.Failed(cause));
            Assert.DoesNotContain(PersistAnnouncement.Saved, phrase, StringComparison.Ordinal);
            // La cause est nommée, et elle reste à l'écran : un échec qui s'efface au bout
            // de 2,4 s serait aussi muet qu'avant la correction.
            Assert.Contains(PersistResult.Describe(cause), phrase, StringComparison.Ordinal);
            Assert.False(PersistAnnouncement.FadesAway(PersistResult.Failed(cause)));
        }
    }
}

/// <summary>La sauvegarde DIFFÉRÉE du cran de puissance (§7.16.7 + §10.1 contrat 4) :
/// elle levait `Saved` sans rien demander, donc un disque plein affichait « Modifications
/// enregistrées » pour un cran perdu au redémarrage.</summary>
public class AiPowerPersistTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly StockageCapricieux _stockage = new();
    private readonly SettingsService _settings;
    private readonly AiPowerController _power;

    public AiPowerPersistTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _settings = new SettingsService(_log, _dir, _stockage);
        _settings.Load();
        // Aucun réseau : la façade ne joint personne tant qu'on ne lui demande pas un
        // appel, et le contrôleur ne fait ici qu'écrire un fichier.
        var ai = new AiRewriteService(_log, _settings, new CredentialStore(_log, _dir));
        _power = new AiPowerController(_log, _settings, ai);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    private static IOException DisquePlein() => new("plein") { HResult = unchecked((int)0x80070070) };

    [Fact]
    public void Aucun_evenement_de_succes_quand_l_ecriture_echoue()
    {
        int succes = 0;
        var echecs = new List<PersistResult>();
        _power.Saved += () => succes++;
        _power.SaveFailed += echecs.Add;

        _stockage.EchecEcriture = DisquePlein();
        Assert.True(_power.TryStep(1, "test", out _));
        _power.Flush();

        Assert.Equal(0, succes);                      // c'est LA garantie du contrat 4
        var echec = Assert.Single(echecs);
        Assert.False(echec.Succeeded);
        Assert.Equal(PersistIssue.DiskFull, echec.Issue);

        // Le cran, lui, est bien appliqué en mémoire : on ne rend pas un réglage
        // inopérant parce qu'un fichier n'a pas pu s'écrire.
        Assert.Equal(4, _power.Level);
    }

    [Fact]
    public void L_ecriture_reprend_normalement_quand_le_disque_revient()
    {
        _stockage.EchecEcriture = DisquePlein();
        Assert.True(_power.TryStep(1, "test", out _));
        _power.Flush();

        int succes = 0;
        var echecs = new List<PersistResult>();
        _power.Saved += () => succes++;
        _power.SaveFailed += echecs.Add;

        _stockage.EchecEcriture = null;               // le disque redevient disponible
        Assert.True(_power.TryStep(-1, "test", out _));
        _power.Flush();

        Assert.Equal(1, succes);
        Assert.Empty(echecs);
        // Et le fichier porte bien le cran : le résultat n'est pas qu'un drapeau.
        var relu = new SettingsService(_log, _dir);
        relu.Load();
        Assert.Equal(3, AiPower.CurrentLevel(relu.Current.Ai));
    }
}

/// <summary>Les favoris (§7.17.2 + §10.1 contrats 2 et 4). Épingler suit la politique de
/// l'`Add` d'historique (on garde le texte), retirer suit celle de `Clear` (on n'annonce
/// rien qu'on n'ait écrit).</summary>
public class FavoritesPersistTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly StockageCapricieux _stockage = new();

    public FavoritesPersistTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    private static IOException DisquePlein() => new("plein") { HResult = unchecked((int)0x80070070) };

    /// <summary>Ce que le DISQUE porte, relu par un service neuf au stockage réel — la
    /// seule preuve qui vaille : un état mémoire ne dit rien de ce qui survivra.</summary>
    private int SurLeDisque() => new FavoritesService(_log, _dir).Count;

    [Fact]
    public void Un_epinglage_non_ecrit_ne_s_annonce_pas_durable()
    {
        var favoris = new FavoritesService(_log, _dir, _stockage);
        Assert.Equal(PinOutcome.Pinned, favoris.Pin("formule de test numéro un"));

        _stockage.EchecEcriture = DisquePlein();
        Assert.Equal(PinOutcome.PinnedNotSaved, favoris.Pin("formule de test numéro deux"));
        Assert.Equal(PersistIssue.DiskFull, favoris.LastSave.Issue);

        // Politique de l'`Add` : la carte reste utilisable dans CETTE session…
        Assert.Equal(2, favoris.Count);
        // …mais le disque n'en porte qu'une, et l'appelant le sait.
        Assert.Equal(1, SurLeDisque());
    }

    [Fact]
    public void Un_retrait_non_ecrit_ne_retire_rien()
    {
        var favoris = new FavoritesService(_log, _dir, _stockage);
        Assert.Equal(PinOutcome.Pinned, favoris.Pin("formule de test à retirer"));
        var id = Assert.Single(favoris.All).Id;

        _stockage.EchecEcriture = DisquePlein();
        int changements = 0;
        favoris.Changed += () => changements++;

        Assert.Equal(RemoveOutcome.NotRemoved, favoris.Remove(id));
        Assert.Equal(0, changements);        // rien n'a été publié
        Assert.Equal(1, favoris.Count);      // §10.1 contrat 2 : l'état mémoire est conservé
        Assert.Equal(1, SurLeDisque());      // …et le disque aussi : les deux restent cohérents
    }

    [Fact]
    public void Le_retrait_aboutit_quand_le_disque_revient()
    {
        var favoris = new FavoritesService(_log, _dir, _stockage);
        Assert.Equal(PinOutcome.Pinned, favoris.Pin("formule de test à retirer"));
        var id = Assert.Single(favoris.All).Id;

        _stockage.EchecEcriture = DisquePlein();
        Assert.Equal(RemoveOutcome.NotRemoved, favoris.Remove(id));

        _stockage.EchecEcriture = null;
        Assert.Equal(RemoveOutcome.Removed, favoris.Remove(id));
        Assert.Equal(0, favoris.Count);
        Assert.Equal(0, SurLeDisque());

        // Un identifiant qui n'existe plus n'est ni un retrait ni un échec d'écriture.
        Assert.Equal(RemoveOutcome.NotFound, favoris.Remove(id));
    }
}
