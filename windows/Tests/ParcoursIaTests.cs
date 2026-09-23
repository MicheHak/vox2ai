// Tests/ParcoursIaTests.cs — l'écran ⑤ RACCORDÉ (§17.10 point 8) et les trois défauts du
// champ de clé établis avant la relecture.
//
// Les trois défauts du champ, tous visibles sur les captures jointes à la demande :
//   1. aucun libellé, aucune indication — le champ se rendait comme une carte vide ;
//   2. un `TextBox` et non un `PasswordBox` : la clé s'affichait en clair, et se
//      retrouvait dans la capture d'écran elle-même ;
//   3. la clé de catalogue `Parcours_Ia_Cle_Enregistrer` (« Enregistrer ») n'était
//      référencée nulle part : le bouton prévu n'existait pas.
//
// Et le défaut G08 de la relecture : « Retoucher » était enseigné à l'écran ⑥ dès qu'une
// clé était saisie, alors que `selectionRewrite.enabled` restait faux et que son raccourci
// n'avait jamais été enregistré. Un geste enseigné doit fonctionner.
//
// Aucune vraie clé, aucun appel réseau, aucun raccourci global enregistré : le secret va
// dans un `CredentialStore` sur dossier jetable, et l'enregistrement du raccourci entre
// par un délégué (doctrine `BuildInvocation`, Annexe D 92-93).

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

[Collection("WPF")]
public class ParcoursIaTests : IDisposable
{
    /// <summary>Une clé de TEST, jamais une vraie : sa forme suffit à éprouver le chemin,
    /// et aucune clé réelle n'entre dans une fixture (§13).</summary>
    private const string CleDeTest = "sk-ant-api03-CLE-DE-TEST-QUI-N-EXISTE-PAS-0000";

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly StockageCapricieux _stockage = new();

    /// <summary>Armé : le faux Windows REFUSE le raccourci de retouche.</summary>
    private bool _retoucheRefusee;

    private int _activations;

    public ParcoursIaTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    // ══════════ §17.10 point 8 — un geste enseigné fonctionne ════════════════════════════

    /// <summary>
    /// Le cœur de G08 : une clé retenue arme `ai.enabled` ET `selectionRewrite.enabled`,
    /// dans la MÊME écriture, et fait partir le raccourci du §7.13. C'est aussi le test
    /// qui prend la mutation M21 du rapport — remplacer `ai.Enabled = true` par `false`
    /// survivait aux 18 tests d'`OnboardingIaTests`.
    /// </summary>
    [Fact]
    public void Une_cle_retenue_arme_l_ia_et_le_geste_qu_on_va_enseigner()
    {
        var reglages = Reglages();
        var ecran = Ecran(reglages);

        Assert.False(reglages.Current.Ai.Enabled);
        Assert.False(reglages.Current.SelectionRewrite.Enabled);

        Assert.Equal(IaVerdict.CleRetenue, ecran.Retenir(ChoixIa.Claude, CleDeTest));

        Assert.True(ecran.IaConfiguree);
        Assert.True(ecran.RetoucheActive);
        Assert.Equal(1, _activations);

        // En mémoire ET sur le disque : c'est le fichier que l'application relira.
        Assert.True(reglages.Current.Ai.Enabled);
        Assert.True(reglages.Current.SelectionRewrite.Enabled);

        var relu = new SettingsService(_log, _dir).Load();
        Assert.True(relu.Ai.Enabled);
        Assert.True(relu.SelectionRewrite.Enabled);
    }

    /// <summary>
    /// §17.9 point 5 : « Plus tard » n'arme rien. Traverser une installation, ce n'est pas
    /// armer — et ce qui arme ici, c'est la saisie d'une clé, pas le passage sur l'écran.
    /// </summary>
    [Fact]
    public void Plus_tard_n_arme_ni_l_ia_ni_le_geste()
    {
        var reglages = Reglages();
        var ecran = Ecran(reglages);

        Assert.Equal(IaVerdict.PlusTard, ecran.Retenir(ChoixIa.PlusTard, null));

        Assert.False(reglages.Current.Ai.Enabled);
        Assert.False(reglages.Current.SelectionRewrite.Enabled);
        Assert.False(ecran.RetoucheActive);
        Assert.Equal(0, _activations);
    }

    /// <summary>
    /// Windows refuse la combinaison de retouche : le geste n'est PAS enseigné. Retiré,
    /// jamais promis puis muet (§17.4, ⑥) — c'est exactement le défaut G08, à l'envers.
    /// </summary>
    [Fact]
    public void Un_raccourci_de_retouche_refuse_retire_le_geste_de_l_ecran_des_gestes()
    {
        _retoucheRefusee = true;
        var ecran = Ecran(Reglages());

        Assert.Equal(IaVerdict.CleRetenue, ecran.Retenir(ChoixIa.Claude, CleDeTest));

        Assert.True(ecran.IaConfiguree);
        Assert.False(ecran.RetoucheActive);

        var etat = new OnboardingState(ModelePret: true, RaccourciEnConflit: false,
                                       IaConfiguree: ecran.IaConfiguree, RetoucheActive: ecran.RetoucheActive);
        Assert.Equal(new[] { OnboardingGesture.Dicter }, OnboardingFlow.Gestes(etat));
    }

    /// <summary>
    /// §9.7 : une écriture refusée ne laisse RIEN derrière elle — ni `ai.enabled`, ni
    /// `selectionRewrite.enabled`, et pas davantage un raccourci enregistré : le geste
    /// n'est armé qu'APRÈS que le fichier l'a porté.
    /// </summary>
    [Fact]
    public void Une_ecriture_refusee_ne_laisse_ni_ia_ni_geste_armes()
    {
        var reglages = Reglages();
        var ecran = Ecran(reglages);

        _stockage.EchecEcriture = new IOException("disque plein");
        Assert.Equal(IaVerdict.EchecDEcriture, ecran.Retenir(ChoixIa.Claude, CleDeTest));

        Assert.False(reglages.Current.Ai.Enabled);
        Assert.False(reglages.Current.SelectionRewrite.Enabled);
        Assert.False(ecran.RetoucheActive);
        Assert.Equal(0, _activations);
    }

    /// <summary>Le raccordement d'`App` : l'écran ⑤ reçoit de quoi armer le geste. Une
    /// <see cref="Application"/> WPF ne s'instancie pas ici ; la garde lit le point
    /// d'appel et le contenu de la méthode qu'il désigne.</summary>
    [Fact]
    public void Le_demarrage_donne_a_l_ecran_de_l_ia_de_quoi_armer_le_geste()
    {
        var code = File.ReadAllText(Path.Combine(RacineDepot(), "App.xaml.cs"));

        Assert.Contains("new OnboardingIa(_settings, _credentials!, _log, ActiverLaRetoucheDeSelection)",
                        code, StringComparison.Ordinal);

        var methode = code.IndexOf("private bool ActiverLaRetoucheDeSelection()", StringComparison.Ordinal);
        Assert.True(methode > 0, "App n'expose plus d'activation du raccourci de retouche");

        var corps = code.Substring(methode, Math.Min(700, code.Length - methode));
        Assert.Contains("HotkeyManager.SelectionRewriteId", corps, StringComparison.Ordinal);
        Assert.Contains("SelectionRewrite.Hotkey", corps, StringComparison.Ordinal);
    }

    // ══════════════ Les trois défauts du champ de clé ════════════════════════════════════

    /// <summary>
    /// Défauts 1 et 2 : le champ porte un LIBELLÉ et une indication, et c'est un
    /// <see cref="PasswordBox"/> — la clé ne s'affiche pas en clair. Le rapport en
    /// joignait la capture : une carte vide, et la clé lisible dessus.
    /// </summary>
    [Fact]
    public void Le_champ_de_cle_porte_un_libelle_une_indication_et_masque_la_saisie()
    {
        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre(out _);
            fenetre.Afficher(OnboardingScreen.Ia);
            ChoisirLaCarte(fenetre, ChoixIa.Claude);

            var bloc = BlocDeCle(fenetre);
            var textes = bloc.Children.OfType<TextBlock>().Select(t => t.Text).ToList();

            Assert.Contains(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_Libelle"), textes);
            Assert.Contains(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_Invite"), textes);
            Assert.All(textes, t => Assert.False(string.IsNullOrWhiteSpace(t)));

            // La saisie est masquée : c'est un PasswordBox, pas un TextBox.
            Assert.Single(bloc.Children.OfType<Grid>().Single().Children.OfType<PasswordBox>());
            Assert.Empty(bloc.Children.OfType<TextBox>());
        });
    }

    /// <summary>
    /// Défaut 3 : le bouton « Enregistrer » existe, il est RACCORDÉ, et il annonce ce que
    /// l'écriture a rendu. Il n'appelle aucun réseau (§17.9 point 1) : il retient la clé.
    /// </summary>
    [Fact]
    public void Le_bouton_enregistrer_existe_et_retient_vraiment_la_cle()
    {
        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre(out var reglages);
            fenetre.Afficher(OnboardingScreen.Ia);
            ChoisirLaCarte(fenetre, ChoixIa.Claude);

            var bouton = BoutonEnregistrer(fenetre);
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_Enregistrer"), bouton.Content);

            ChampDeCle(fenetre).Password = CleDeTest;
            bouton.RaiseEvent(new RoutedEventArgs(Clic));

            Assert.True(reglages.Current.Ai.Enabled);
            Assert.Equal(AnthropicApiProvider.ProviderId, reglages.Current.Ai.Provider);
            Assert.True(new CredentialStore(_log, _dir).HasKey(AnthropicApiProvider.ProviderId));

            // Et l'écran le DIT — d'après le verdict, jamais d'après le clic.
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_Retenue"), MessageDeLIa(fenetre).Text);
        });
    }

    /// <summary>
    /// §9.7 : un bouton qui annonce « enregistré » sur une écriture refusée serait le
    /// patron d'AST-10. L'écran dit l'échec, et l'IA reste désactivée.
    /// </summary>
    [Fact]
    public void Le_bouton_enregistrer_n_annonce_rien_que_l_ecriture_n_ait_rendu()
    {
        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre(out var reglages);
            fenetre.Afficher(OnboardingScreen.Ia);
            ChoisirLaCarte(fenetre, ChoixIa.Claude);

            ChampDeCle(fenetre).Password = CleDeTest;
            _stockage.EchecEcriture = new IOException("disque plein");
            BoutonEnregistrer(fenetre).RaiseEvent(new RoutedEventArgs(Clic));

            Assert.False(reglages.Current.Ai.Enabled);
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_EchecEcriture"), MessageDeLIa(fenetre).Text);
        });
    }

    /// <summary>Un champ vide ne prétend rien : l'écran demande la clé, il ne l'invente
    /// pas — et rien n'est écrit.</summary>
    [Fact]
    public void Enregistrer_sans_rien_coller_demande_la_cle_et_n_ecrit_rien()
    {
        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre(out var reglages);
            fenetre.Afficher(OnboardingScreen.Ia);
            ChoisirLaCarte(fenetre, ChoixIa.Claude);

            BoutonEnregistrer(fenetre).RaiseEvent(new RoutedEventArgs(Clic));

            Assert.False(reglages.Current.Ai.Enabled);
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_Vide"), MessageDeLIa(fenetre).Text);
        });
    }

    /// <summary>« Continuer » après un « Enregistrer » réussi ne réécrit pas le secret une
    /// seconde fois : la clé est déjà retenue pour ce choix (§17.10).</summary>
    [Fact]
    public void Continuer_apres_un_enregistrement_reussi_ne_reecrit_rien()
    {
        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre(out _);
            fenetre.Afficher(OnboardingScreen.Ia);
            ChoisirLaCarte(fenetre, ChoixIa.Claude);

            ChampDeCle(fenetre).Password = CleDeTest;
            BoutonEnregistrer(fenetre).RaiseEvent(new RoutedEventArgs(Clic));
            Assert.Equal(1, _activations);

            // Le champ est vidé — comme le ferait un utilisateur, ou un rendu qui masque.
            // Sans la garde `DejaRetenue`, « Continuer » repartirait sur une clé VIDE et
            // annoncerait un échec après avoir réussi.
            ChampDeCle(fenetre).Password = "";
            ((Button)fenetre.FindName("BoutonPrincipal")).RaiseEvent(new RoutedEventArgs(Clic));

            Assert.Equal(OnboardingScreen.Gestes, fenetre.EcranCourant);
            Assert.Equal(1, _activations);
        });
    }

    // ────────────────────────────────────────────────────────────────────────── outillage

    private static readonly RoutedEvent Clic = System.Windows.Controls.Primitives.ButtonBase.ClickEvent;

    private SettingsService Reglages()
    {
        var reglages = new SettingsService(_log, _dir, _stockage);
        reglages.Current.Ai.Enabled = false;                   // le défaut, posé (§7.12.1)
        reglages.Current.SelectionRewrite.Enabled = false;     // le défaut, posé (§7.13.1)
        reglages.Current.Ai.Provider = SettingsBounds.DefaultProvider;
        return reglages;
    }

    private OnboardingIa Ecran(SettingsService reglages)
        => new(reglages, new CredentialStore(_log, _dir), _log, ActiverLaRetouche);

    private bool ActiverLaRetouche()
    {
        _activations++;
        return !_retoucheRefusee;
    }

    private OnboardingWindow Fenetre(out SettingsService reglages)
    {
        var r = Reglages();
        reglages = r;
        return new OnboardingWindow(0) { Ia = Ecran(r) };
    }

    private static void ChoisirLaCarte(OnboardingWindow fenetre, ChoixIa choix)
    {
        var contenu = (StackPanel)((ContentControl)fenetre.FindName("Contenu")).Content;
        var carte = contenu.Children.OfType<Button>().Single(b => (ChoixIa?)b.Tag == choix);
        carte.RaiseEvent(new RoutedEventArgs(Clic));
    }

    private static StackPanel BlocDeCle(OnboardingWindow fenetre)
    {
        var contenu = (StackPanel)((ContentControl)fenetre.FindName("Contenu")).Content;
        return contenu.Children.OfType<StackPanel>().Single();
    }

    private static PasswordBox ChampDeCle(OnboardingWindow fenetre)
        => BlocDeCle(fenetre).Children.OfType<Grid>().Single().Children.OfType<PasswordBox>().Single();

    private static Button BoutonEnregistrer(OnboardingWindow fenetre)
        => BlocDeCle(fenetre).Children.OfType<Grid>().Single().Children.OfType<Button>().Single();

    private static TextBlock MessageDeLIa(OnboardingWindow fenetre)
    {
        var contenu = (StackPanel)((ContentControl)fenetre.FindName("Contenu")).Content;
        // Le message vient juste après les cartes et le bloc de clé ; la frontière de
        // confidentialité le suit. On le prend par son style d'alerte ou d'indication.
        return contenu.Children.OfType<TextBlock>().First();
    }

    private static void SurUnThreadSta(Action action)
    {
        Exception? capturee = null;
        var fil = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

                if (Application.Current is null)
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("pack://application:,,,/VoxLocal;component/UI/Glass/Theme.xaml"),
                    });
                }

                VoxLocal.UI.Glass.GlassTheme.Initialize();
                action();
            }
            catch (Exception ex)
            {
                capturee = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });

        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        Assert.True(fil.Join(TimeSpan.FromSeconds(60)), "Le thread STA ne s'est pas terminé.");
        if (capturee is not null) throw capturee;
    }

    private static string RacineDepot()
    {
        var dossier = new DirectoryInfo(AppContext.BaseDirectory);
        while (dossier is not null && !File.Exists(Path.Combine(dossier.FullName, "VoxLocal.csproj")))
            dossier = dossier.Parent;

        Assert.True(dossier is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return dossier!.FullName;
    }
}
