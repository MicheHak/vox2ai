// Tests/OnboardingHotkeyTests.cs — l'écran ③ du parcours (§17.4, ③) et son écran de
// conflit (§17.5 point 2).
//
// Quatre contrats, et ce sont EUX qui coûteraient cher s'ils cédaient :
//
//   1. les capuchons viennent du LIBELLÉ des réglages — donc de `HotkeySettings`, qui
//      connaît la disposition clavier (§6.1) : sur une disposition non française, un
//      « Ctrl + ² » écrit dans la vue dirait faux, et personne ne le verrait ici ;
//   2. seul l'appui de DICTÉE fait avancer : la retouche de sélection (§7.13) et la
//      dictée continue (§7.19.2) partagent la même touche à un modificateur près, et un
//      écran qui avancerait sur n'importe lequel mentirait sur ce qu'il enseigne ;
//   3. le remplaçant est ÉCRIT par le chemin qui rend un `PersistResult` (§9.7) ;
//   4. un refus — de Windows comme du disque — ne s'annonce JAMAIS comme une réussite.
//      C'est le patron d'AST-10 (Annexe D 181) : un raccourci qui marche jusqu'au
//      redémarrage puis disparaît sans un mot est invisible sur toute machine saine.
//
// Aucun raccourci global n'est enregistré par cette suite : `RegisterHotKey` confisque
// une combinaison système-wide, et la machine est celle de l'utilisateur. L'essai
// d'enregistrement entre par un délégué (doctrine `BuildInvocation`, Annexe D 92-93), et
// le stockage est injecté sur un dossier temporaire (§10.1 contrat 6) — sans lui,
// éprouver un échec d'écriture toucherait aux réglages RÉELS de qui compile.

using System.IO;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class OnboardingHotkeyTests : IDisposable
{
    /// <summary>Le libellé du défaut FRANÇAIS de `HotkeySettings.CreateDefault()` (§6.1).</summary>
    private const string LibelleFrancais = "Ctrl + ²";

    /// <summary>Le libellé du défaut NON français de la même fabrique (§6.1).</summary>
    private const string LibelleNonFrancais = "Ctrl + `";

    /// <summary>Le message que rend `HotkeyManager` quand la combinaison est confisquée
    /// par une autre application (§6.2, §6.4) — c'est LUI que l'écran affiche.</summary>
    private const string MessageDuGestionnaire =
        "Ce raccourci est déjà utilisé par une autre application. Choisissez-en un autre.";

    /// <summary>Les capuchons attendus de chaque disposition — en champs, l'analyseur
    /// CA1861 refusant un tableau de constantes construit à chaque appel.</summary>
    private static readonly string[] CapuchonsFrancais = { "Ctrl", "²" };
    private static readonly string[] CapuchonsNonFrancais = { "Ctrl", "`" };
    private static readonly string[] CapuchonsTroisTouches = { "Ctrl", "Alt", "D" };

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly StockageCapricieux _stockage = new();

    /// <summary>Ce que le délégué d'enregistrement a reçu — il ne part JAMAIS vers Windows.</summary>
    private readonly List<(uint Modificateurs, uint Touche)> _essais = new();

    /// <summary>Armé : le prochain essai d'enregistrement est refusé, avec ce message.</summary>
    private string? _refus;

    /// <summary>Armé : le prochain essai est refusé SANS message — le cas où le
    /// gestionnaire n'a rien à dire (§17.5 point 2).</summary>
    private bool _refusMuet;

    public OnboardingHotkeyTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    /// <summary>Des réglages de test dont le raccourci de départ est POSÉ : le défaut du
    /// poste dépend de la disposition clavier (§6.1), et un test n'en dépend jamais.</summary>
    private SettingsService Reglages(string libelle = LibelleFrancais, uint touche = 0xDE)
    {
        var reglages = new SettingsService(_log, _dir, _stockage);
        reglages.Current.Hotkey = new HotkeySettings
        {
            Modifiers = 0x0002,
            VirtualKey = touche,
            Display = libelle,
        };
        Assert.True(reglages.Save().Succeeded);
        return reglages;
    }

    private OnboardingHotkey Touche(SettingsService reglages, string? erreurAuDemarrage = null)
        => new(reglages, _log, Enregistrer, erreurAuDemarrage);

    private bool Enregistrer(uint modificateurs, uint toucheVirtuelle, out string? erreur)
    {
        _essais.Add((modificateurs, toucheVirtuelle));

        if (_refusMuet)
        {
            erreur = null;
            return false;
        }

        if (_refus is not null)
        {
            erreur = _refus;
            return false;
        }

        erreur = null;
        return true;
    }

    /// <summary>Le raccourci que porte réellement le FICHIER, relu par un service neuf sur
    /// le vrai système de fichiers : « persisté » veut dire sur le disque.</summary>
    private HotkeySettings SurLeDisque() => new SettingsService(_log, _dir).Load().Hotkey;

    // -------------------------------------------------------------- ③ les capuchons

    [Fact]
    public void Une_disposition_francaise_et_une_autre_ne_donnent_pas_les_memes_capuchons()
    {
        var francais = OnboardingHotkey.Capuchons(LibelleFrancais);
        var autre = OnboardingHotkey.Capuchons(LibelleNonFrancais);

        Assert.Equal(CapuchonsFrancais, francais);
        Assert.Equal(CapuchonsNonFrancais, autre);
        Assert.NotEqual(francais, autre);
    }

    [Fact]
    public void Le_libelle_des_capuchons_vient_des_reglages_jamais_dun_texte_ecrit_dans_la_vue()
    {
        var touche = Touche(Reglages(LibelleNonFrancais, touche: 0xC0));

        Assert.Equal(LibelleNonFrancais, touche.Libelle);
        Assert.DoesNotContain("²", OnboardingHotkey.Capuchons(touche.Libelle));
    }

    [Fact]
    public void Un_raccourci_a_trois_touches_donne_trois_capuchons()
        => Assert.Equal(CapuchonsTroisTouches, OnboardingHotkey.Capuchons("Ctrl + Alt + D"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" + ")]
    public void Un_libelle_vide_ne_fabrique_aucun_capuchon_de_secours(string? libelle)
        => Assert.Empty(OnboardingHotkey.Capuchons(libelle));

    // ------------------------------------------------------------------- ③ l'appui

    [Fact]
    public void Seul_lappui_de_dictee_fait_avancer_lecran()
    {
        Assert.True(OnboardingHotkey.EstLAppuiAttendu(HotkeyManager.DictationId));
        Assert.False(OnboardingHotkey.EstLAppuiAttendu(HotkeyManager.SelectionRewriteId));
        Assert.False(OnboardingHotkey.EstLAppuiAttendu(HotkeyManager.ContinuousId));
    }

    [Fact]
    public void Lappui_reel_sur_la_dictee_est_retenu()
    {
        var touche = Touche(Reglages());

        Assert.True(touche.Appuyer(HotkeyManager.DictationId));
        Assert.True(touche.Appuye);
    }

    [Fact]
    public void Un_appui_sur_un_autre_raccourci_ne_fait_rien()
    {
        var touche = Touche(Reglages());

        Assert.False(touche.Appuyer(HotkeyManager.SelectionRewriteId));
        Assert.False(touche.Appuyer(HotkeyManager.ContinuousId));
        Assert.False(touche.Appuye);
    }

    // ------------------------------------------------------ conflit : le remplaçant

    [Fact]
    public void Le_raccourci_de_remplacement_est_enregistre_puis_persiste()
    {
        var reglages = Reglages();
        var touche = Touche(reglages, MessageDuGestionnaire);

        var resultat = touche.Remplacer(0x0003, 0x44, "Ctrl + Alt + D");

        Assert.True(resultat.Retenu);
        Assert.True(resultat.Enregistre);
        Assert.True(resultat.Ecriture.Succeeded);
        Assert.Equal(new[] { (0x0003u, 0x44u) }, _essais);

        var surLeDisque = SurLeDisque();
        Assert.Equal(0x0003u, surLeDisque.Modifiers);
        Assert.Equal(0x44u, surLeDisque.VirtualKey);
        Assert.Equal("Ctrl + Alt + D", surLeDisque.Display);

        // Le conflit est clos, et le message de panne n'a plus lieu d'être (§17.5 point 2).
        Assert.True(touche.Resolu);
        Assert.Null(touche.MessageDErreur);
    }

    [Fact]
    public void Le_message_de_conflit_est_celui_du_gestionnaire_jamais_un_texte_invente()
    {
        var touche = Touche(Reglages(), MessageDuGestionnaire);

        Assert.Equal(MessageDuGestionnaire, touche.MessageDErreur);
    }

    [Fact]
    public void Un_remplacant_refuse_par_windows_ne_sannonce_pas_comme_reussi()
    {
        _refus = "Cette combinaison est déjà utilisée par VoxLocal pour la retouche.";
        var reglages = Reglages();
        var touche = Touche(reglages, MessageDuGestionnaire);

        var resultat = touche.Remplacer(0x0003, 0x44, "Ctrl + Alt + D");

        Assert.False(resultat.Retenu);
        Assert.False(resultat.Enregistre);
        Assert.Equal(_refus, resultat.Erreur);
        Assert.Equal(_refus, touche.MessageDErreur);
        Assert.False(touche.Resolu);

        // Rien n'a bougé : ni en mémoire, ni sur le disque — une combinaison que
        // `RegisterHotKey` refuse n'a rien à faire dans `settings.json`.
        Assert.Equal(LibelleFrancais, reglages.Current.Hotkey.Display);
        Assert.Equal(0xDEu, SurLeDisque().VirtualKey);
    }

    [Fact]
    public void Un_refus_sans_message_ne_fabrique_pas_de_cause()
    {
        _refusMuet = true;
        var touche = Touche(Reglages(), MessageDuGestionnaire);

        var resultat = touche.Remplacer(0x0003, 0x44, "Ctrl + Alt + D");

        Assert.False(resultat.Retenu);
        Assert.Equal(MessageDuGestionnaire, touche.MessageDErreur);
    }

    [Fact]
    public void Une_ecriture_ratee_ne_retient_pas_le_remplacant()
    {
        var reglages = Reglages();
        var touche = Touche(reglages, MessageDuGestionnaire);
        _stockage.EchecEcriture = new UnauthorizedAccessException("profil en lecture seule");

        var resultat = touche.Remplacer(0x0003, 0x44, "Ctrl + Alt + D");

        // Windows a bien accepté — mais le fichier ne le porte pas : ce n'est PAS une
        // réussite (§9.7), et le parcours ne considère pas le conflit comme clos.
        Assert.True(resultat.Enregistre);
        Assert.False(resultat.Ecriture.Succeeded);
        Assert.False(resultat.Retenu);
        Assert.False(touche.Resolu);

        // La valeur en mémoire est REMISE : sans cela, la prochaine écriture réussie
        // persisterait par surprise un raccourci annoncé comme non retenu.
        Assert.Equal(LibelleFrancais, reglages.Current.Hotkey.Display);
        Assert.Equal(0xDEu, reglages.Current.Hotkey.VirtualKey);
    }

    [Fact]
    public void Un_libelle_vide_ne_remplace_pas_celui_qui_etait_affiche()
    {
        var reglages = Reglages();
        var touche = Touche(reglages);

        var resultat = touche.Remplacer(0x0003, 0x44, "   ");

        Assert.True(resultat.Retenu);
        Assert.Equal(LibelleFrancais, SurLeDisque().Display);
        Assert.Equal(0x44u, SurLeDisque().VirtualKey);
    }
}
