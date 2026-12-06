// Tests/OnboardingAiScreenTests.cs — l'écran ⑤ RACCORDÉ (§17.10 point 8) et les trois défauts du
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
public class OnboardingAiScreenTests : IDisposable
{
    /// <summary>Une clé de TEST, jamais une vraie : sa forme suffit à éprouver le chemin,
    /// et aucune clé réelle n'entre dans une fixture (§13).</summary>
    private const string TestKey = "sk-ant-api03-CLE-DE-TEST-QUI-N-EXISTE-PAS-0000";

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly FlakyStorage _storage = new();

    /// <summary>Armé : le faux Windows REFUSE le raccourci de retouche.</summary>
    private bool _rewriteRefused;

    private int _activations;

    public OnboardingAiScreenTests()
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
    /// survivait aux 18 tests d'`OnboardingAiTests`.
    /// </summary>
    [Fact]
    public void Une_cle_retenue_arme_l_ia_et_le_geste_qu_on_va_enseigner()
    {
        var settings = NewSettingsService();
        var screen = MicScreen(settings);

        Assert.False(settings.Current.Ai.Enabled);
        Assert.False(settings.Current.SelectionRewrite.Enabled);

        Assert.Equal(AiVerdict.KeySaved, screen.Save(AiChoice.Claude, TestKey));

        Assert.True(screen.AiConfigured);
        Assert.True(screen.RewriteEnabled);
        Assert.Equal(1, _activations);

        // En mémoire ET sur le disque : c'est le fichier que l'application relira.
        Assert.True(settings.Current.Ai.Enabled);
        Assert.True(settings.Current.SelectionRewrite.Enabled);

        var reread = new SettingsService(_log, _dir).Load();
        Assert.True(reread.Ai.Enabled);
        Assert.True(reread.SelectionRewrite.Enabled);
    }

    /// <summary>
    /// §17.9 point 5 : « Plus tard » n'arme rien. Traverser une installation, ce n'est pas
    /// armer — et ce qui arme ici, c'est la saisie d'une clé, pas le passage sur l'écran.
    /// </summary>
    [Fact]
    public void Plus_tard_n_arme_ni_l_ia_ni_le_geste()
    {
        var settings = NewSettingsService();
        var screen = MicScreen(settings);

        Assert.Equal(AiVerdict.Later, screen.Save(AiChoice.Later, null));

        Assert.False(settings.Current.Ai.Enabled);
        Assert.False(settings.Current.SelectionRewrite.Enabled);
        Assert.False(screen.RewriteEnabled);
        Assert.Equal(0, _activations);
    }

    /// <summary>
    /// Windows refuse la combinaison de retouche : le geste n'est PAS enseigné. Retiré,
    /// jamais promis puis muet (§17.4, ⑥) — c'est exactement le défaut G08, à l'envers.
    /// </summary>
    [Fact]
    public void Un_raccourci_de_retouche_refuse_retire_le_geste_de_l_ecran_des_gestes()
    {
        _rewriteRefused = true;
        var screen = MicScreen(NewSettingsService());

        Assert.Equal(AiVerdict.KeySaved, screen.Save(AiChoice.Claude, TestKey));

        Assert.True(screen.AiConfigured);
        Assert.False(screen.RewriteEnabled);

        var state = new OnboardingState(ModelReady: true, HotkeyInConflict: false,
                                       AiConfigured: screen.AiConfigured, RewriteEnabled: screen.RewriteEnabled);
        Assert.Equal(new[] { OnboardingGesture.Dictate }, OnboardingFlow.Gestures(state));
    }

    /// <summary>
    /// §9.7 : une écriture refusée ne laisse RIEN derrière elle — ni `ai.enabled`, ni
    /// `selectionRewrite.enabled`, et pas davantage un raccourci enregistré : le geste
    /// n'est armé qu'APRÈS que le fichier l'a porté.
    /// </summary>
    [Fact]
    public void Une_ecriture_refusee_ne_laisse_ni_ia_ni_geste_armes()
    {
        var settings = NewSettingsService();
        var screen = MicScreen(settings);

        _storage.WriteFailure = new IOException("disque plein");
        Assert.Equal(AiVerdict.WriteFailed, screen.Save(AiChoice.Claude, TestKey));

        Assert.False(settings.Current.Ai.Enabled);
        Assert.False(settings.Current.SelectionRewrite.Enabled);
        Assert.False(screen.RewriteEnabled);
        Assert.Equal(0, _activations);
    }

    /// <summary>Le raccordement d'`App` : l'écran ⑤ reçoit de quoi armer le geste. Une
    /// <see cref="Application"/> WPF ne s'instancie pas ici ; la garde lit le point
    /// d'appel et le contenu de la méthode qu'il désigne.</summary>
    [Fact]
    public void Le_demarrage_donne_a_l_ecran_de_l_ia_de_quoi_armer_le_geste()
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "App.xaml.cs"));

        Assert.Contains("new OnboardingAi(_settings, _credentials!, _log, EnableSelectionRewrite)",
                        code, StringComparison.Ordinal);

        var method = code.IndexOf("private bool EnableSelectionRewrite()", StringComparison.Ordinal);
        Assert.True(method > 0, "App n'expose plus d'activation du raccourci de retouche");

        var body = code.Substring(method, Math.Min(700, code.Length - method));
        Assert.Contains("HotkeyManager.SelectionRewriteId", body, StringComparison.Ordinal);
        Assert.Contains("SelectionRewrite.Hotkey", body, StringComparison.Ordinal);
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
        OnAStaThread(() =>
        {
            var window = ReadingsWindow(out _);
            window.ShowScreen(OnboardingScreen.Ai);
            ChooseCard(window, AiChoice.Claude);

            var block = KeyBlock(window);
            var texts = block.Children.OfType<TextBlock>().Select(t => t.Text).ToList();

            Assert.Contains(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_Libelle"), texts);
            Assert.Contains(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_Invite"), texts);
            Assert.All(texts, t => Assert.False(string.IsNullOrWhiteSpace(t)));

            // La saisie est masquée : c'est un PasswordBox, pas un TextBox.
            Assert.Single(block.Children.OfType<Grid>().Single().Children.OfType<PasswordBox>());
            Assert.Empty(block.Children.OfType<TextBox>());
        });
    }

    /// <summary>
    /// Défaut 3 : le bouton « Enregistrer » existe, il est RACCORDÉ, et il annonce ce que
    /// l'écriture a rendu. Il n'appelle aucun réseau (§17.9 point 1) : il retient la clé.
    /// </summary>
    [Fact]
    public void Le_bouton_enregistrer_existe_et_retient_vraiment_la_cle()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow(out var settings);
            window.ShowScreen(OnboardingScreen.Ai);
            ChooseCard(window, AiChoice.Claude);

            var button = SaveButton(window);
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_Enregistrer"), button.Content);

            KeyField(window).Password = TestKey;
            button.RaiseEvent(new RoutedEventArgs(Click));

            Assert.True(settings.Current.Ai.Enabled);
            Assert.Equal(AnthropicApiProvider.ProviderId, settings.Current.Ai.Provider);
            Assert.True(new CredentialStore(_log, _dir).HasKey(AnthropicApiProvider.ProviderId));

            // Et l'écran le DIT — d'après le verdict, jamais d'après le clic.
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_Retenue"), AiMessage(window).Text);
        });
    }

    /// <summary>
    /// §9.7 : un bouton qui annonce « enregistré » sur une écriture refusée serait le
    /// patron d'AST-10. L'écran dit l'échec, et l'IA reste désactivée.
    /// </summary>
    [Fact]
    public void Le_bouton_enregistrer_n_annonce_rien_que_l_ecriture_n_ait_rendu()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow(out var settings);
            window.ShowScreen(OnboardingScreen.Ai);
            ChooseCard(window, AiChoice.Claude);

            KeyField(window).Password = TestKey;
            _storage.WriteFailure = new IOException("disque plein");
            SaveButton(window).RaiseEvent(new RoutedEventArgs(Click));

            Assert.False(settings.Current.Ai.Enabled);
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_EchecEcriture"), AiMessage(window).Text);
        });
    }

    /// <summary>Un champ vide ne prétend rien : l'écran demande la clé, il ne l'invente
    /// pas — et rien n'est écrit.</summary>
    [Fact]
    public void Enregistrer_sans_rien_coller_demande_la_cle_et_n_ecrit_rien()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow(out var settings);
            window.ShowScreen(OnboardingScreen.Ai);
            ChooseCard(window, AiChoice.Claude);

            SaveButton(window).RaiseEvent(new RoutedEventArgs(Click));

            Assert.False(settings.Current.Ai.Enabled);
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_Vide"), AiMessage(window).Text);
        });
    }

    /// <summary>« Continuer » après un « Enregistrer » réussi ne réécrit pas le secret une
    /// seconde fois : la clé est déjà retenue pour ce choix (§17.10).</summary>
    [Fact]
    public void Continuer_apres_un_enregistrement_reussi_ne_reecrit_rien()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow(out _);
            window.ShowScreen(OnboardingScreen.Ai);
            ChooseCard(window, AiChoice.Claude);

            KeyField(window).Password = TestKey;
            SaveButton(window).RaiseEvent(new RoutedEventArgs(Click));
            Assert.Equal(1, _activations);

            // Le champ est vidé — comme le ferait un utilisateur, ou un rendu qui masque.
            // Sans la garde `AlreadySaved`, « Continuer » repartirait sur une clé VIDE et
            // annoncerait un échec après avoir réussi.
            KeyField(window).Password = "";
            ((Button)window.FindName("PrimaryButton")).RaiseEvent(new RoutedEventArgs(Click));

            Assert.Equal(OnboardingScreen.Gestures, window.CurrentScreen);
            Assert.Equal(1, _activations);
        });
    }

    /// <summary>
    /// §18.5, Annexe D 207 : une carte a pour contenu un PANNEAU, et le champ de clé n'est
    /// relié à son libellé par rien — UIA rendait trois boutons et une saisie sans nom.
    /// Chaque carte porte le nom qu'elle affiche, le champ celui de son libellé.
    /// </summary>
    [Fact]
    public void Les_cartes_et_le_champ_de_cle_portent_un_nom_accessible()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow(out _);
            window.ShowScreen(OnboardingScreen.Ai);
            ChooseCard(window, AiChoice.Claude);

            var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
            foreach (var card in OnboardingAi.Cards)
            {
                var button = content.Children.OfType<Button>().Single(b => (AiChoice?)b.Tag == card.Choice);
                Assert.Equal(VoxLocal.Resources.Loc.T(card.NameKey),
                    System.Windows.Automation.AutomationProperties.GetName(button));
            }

            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Ia_Cle_Libelle"),
                System.Windows.Automation.AutomationProperties.GetName(KeyField(window)));
        });
    }

    // ────────────────────────────────────────────────────────────────────────── outillage

    private static readonly RoutedEvent Click = System.Windows.Controls.Primitives.ButtonBase.ClickEvent;

    private SettingsService NewSettingsService()
    {
        var settings = new SettingsService(_log, _dir, _storage);
        settings.Current.Ai.Enabled = false;                   // le défaut, posé (§7.12.1)
        settings.Current.SelectionRewrite.Enabled = false;     // le défaut, posé (§7.13.1)
        settings.Current.Ai.Provider = SettingsBounds.DefaultProvider;
        return settings;
    }

    private OnboardingAi MicScreen(SettingsService settings)
        => new(settings, new CredentialStore(_log, _dir), _log, EnableRewrite);

    private bool EnableRewrite()
    {
        _activations++;
        return !_rewriteRefused;
    }

    private OnboardingWindow ReadingsWindow(out SettingsService settings)
    {
        var r = NewSettingsService();
        settings = r;
        return new OnboardingWindow(0) { Ai = MicScreen(r) };
    }

    private static void ChooseCard(OnboardingWindow window, AiChoice choice)
    {
        var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
        var card = content.Children.OfType<Button>().Single(b => (AiChoice?)b.Tag == choice);
        card.RaiseEvent(new RoutedEventArgs(Click));
    }

    private static StackPanel KeyBlock(OnboardingWindow window)
    {
        var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
        return content.Children.OfType<StackPanel>().Single();
    }

    private static PasswordBox KeyField(OnboardingWindow window)
        => KeyBlock(window).Children.OfType<Grid>().Single().Children.OfType<PasswordBox>().Single();

    private static Button SaveButton(OnboardingWindow window)
        => KeyBlock(window).Children.OfType<Grid>().Single().Children.OfType<Button>().Single();

    private static TextBlock AiMessage(OnboardingWindow window)
    {
        var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
        // Le message vient juste après les cartes et le bloc de clé ; la frontière de
        // confidentialité le suit. On le prend par son style d'alerte ou d'indication.
        return content.Children.OfType<TextBlock>().First();
    }

    private static void OnAStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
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
                captured = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
    }

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "VoxLocal.csproj")))
            folder = folder.Parent;

        Assert.True(folder is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return folder!.FullName;
    }
}
