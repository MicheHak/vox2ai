// Test de fumée de la fenêtre de paramètres (§9.7, §9.8, §7.13).
//
// Même raison d'être que NoteBubbleSmokeTests : une clé de style inexistante dans le
// XAML ne se voit NI à la compilation NI au démarrage de l'application — seulement
// quand quelqu'un ouvre les Paramètres. Le lot 18 ajoute des contrôles à l'onglet IA,
// donc un chargement réel de la fenêtre est la seule vérification honnête.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Services;
using VoxLocal.UI;
using VoxLocal.UI.Controls;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Même collection que les bulles : xUnit paralléliserait les classes, or
/// une seule instance de <see cref="Application"/> peut exister par AppDomain — deux
/// threads STA qui la créent en même temps se marchent dessus.</summary>
[Collection("WPF")]
public class SettingsWindowSmokeTests
{
    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                // RefreshModelInfo() reprend la main sur le thread UI par
                // TaskScheduler.FromCurrentSynchronizationContext() : sans contexte de
                // dispatcher installé, il lève. Dans l'application, la boucle de
                // messages WPF le pose elle-même.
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
                // GlassTheme est interne : les jetons de couleur ne sont pas posés ici.
                // Sans conséquence pour ce test — ils sont consommés par DynamicResource,
                // qui tolère l'absence. Ce sont les StaticResource (styles, tailles) qui
                // lèvent à l'ouverture, et ce sont eux qu'on veut prendre en défaut.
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

    /// <summary>Construit la fenêtre avec les vraies dépendances, mais SANS charger le
    /// moteur : rien n'écrit dans settings.json (LoadValues pose _initializing) ni dans
    /// credentials.dat (seule la présence du fichier est lue).</summary>
    /// <param name="dataDir">Dossier de réglages et de clés. Null = les VRAIS (les tests
    /// historiques lisent le settings.json de la machine et n'écrivent rien) ; renseigné,
    /// la fenêtre travaille sur un dossier jetable — c'est ce qu'exige le test du
    /// sélecteur de prestataire, qui passe par <c>Save()</c> (§9.7).</param>
    /// <summary>
    /// §7.18.11 — les marques de l'onglet IA. Le défaut à empêcher est nommé à l'Annexe
    /// D 167 : l'entrée « Compatible OpenAI » ne doit PAS porter la fleur d'OpenAI quand le
    /// préréglage est un autre fournisseur. Ce test suit le même parcours que
    /// l'utilisateur — il change de prestataire, puis de préréglage — et regarde la marque
    /// après chaque pas.
    /// </summary>
    [Fact]
    public void LesMarquesDeLOngletIaSuiventLePrestataireEtLePrereglage()
    {
        var dir = Path.Combine(Path.GetTempPath(), "voxlocal-brand-" + Guid.NewGuid().ToString("N"));
        try
        {
            RunOnStaThread(() =>
            {
                var window = NewWindow(out _, dir);
                window.Show();
                window.UpdateLayout();

                var provider = (ComboBox)window.FindName("AiProviderCombo");
                var preset = (ComboBox)window.FindName("CompatPresetCombo");
                var power = (BrandBadge)window.FindName("AiPowerBrand");

                // Au départ : Claude partout.
                Assert.Equal(BrandKind.Claude, ((BrandChoice)provider.Items[0]).Brand.Kind);
                Assert.Equal(BrandKind.Claude, power.Brand!.Kind);

                // Chaque préréglage porte SA marque, et une seule a un tracé.
                var brands = preset.Items.Cast<BrandChoice>().ToList();
                Assert.Equal(SettingsBounds.CompatPresets.Length + 1, brands.Count);
                Assert.Single(brands, m => m.Brand.Kind == BrandKind.OpenAi);

                // Passage au compatible, préréglage OpenAI (le premier de la table).
                provider.SelectedIndex =
                    Array.IndexOf(AiSettings.AvailableProviders, OpenAiCompatProvider.ProviderId);
                preset.SelectedIndex = 0;
                window.UpdateLayout();
                Assert.Equal(BrandKind.OpenAi, power.Brand!.Kind);
                Assert.Equal(BrandKind.OpenAi,
                    ((BrandChoice)provider.Items[provider.SelectedIndex]).Brand.Kind);

                // Mistral : l'entrée du PRESTATAIRE doit suivre, sinon elle mentirait.
                preset.SelectedIndex = Array.FindIndex(SettingsBounds.CompatPresets,
                    p => p.Id == "mistral");
                window.UpdateLayout();
                var after = (BrandChoice)provider.Items[provider.SelectedIndex];
                Assert.Equal(BrandKind.Neutral, after.Brand.Kind);
                Assert.Equal("Mistral", after.Brand.Name);
                // Et la sélection n'a pas sauté au remplacement de l'entrée.
                Assert.Equal(OpenAiCompatProvider.ProviderId, after.Id);

                // Le GABARIT des deux listes fabrique UNE INSTANCE PAR USAGE, et c'est
                // le piège évité (Annexe D 167) : un élément visuel posé en `Content` d'un
                // `ComboBoxItem` n'aurait qu'un parent, si bien que le même badge sauterait
                // de la liste ouverte à la zone fermée, laissant l'une des deux sans marque.
                //
                // Ce que ce test NE prouve pas, faute de pouvoir le prouver ici : la valeur
                // effectivement liée. Un gabarit chargé hors arbre monté n'évalue pas ses
                // liaisons, et le popup d'une liste ne se monte pas sans fenêtre réelle. La
                // marque affichée est vérifiée autrement — sur la zone fermée, par
                // `puissance.Brand` et les entrées `BrandChoice` ci-dessus.
                var template = (DataTemplate)window.FindResource("Ai.BrandChoice");
                var view1 = (DependencyObject)template.LoadContent();
                var view2 = (DependencyObject)template.LoadContent();
                Assert.NotSame(view1, view2);
                Assert.NotNull(BadgeOf(view1));
                Assert.NotNull(BadgeOf(view2));
                Assert.NotSame(BadgeOf(view1), BadgeOf(view2));

                window.Close();
            });
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    /// §7.18.4.1 (audit Astra, constat AST-11) — DEUXIÈME point de contrôle : l'onglet IA.
    /// Ce test suit le parcours réel de l'utilisateur — il tape une adresse dans le champ
    /// et quitte le champ —, donc il passe par le vrai gestionnaire d'événement, et non
    /// par un prédicat appelé à côté. Un prédicat juste mais jamais branché laisserait le
    /// défaut entier : une adresse HTTP distante emporte en clair la clé API ET le texte
    /// de l'utilisateur.
    /// </summary>
    [Fact]
    public void UneAdresseCompatibleDangereuseEstRefuseeParLOngletIa()
    {
        var dir = Path.Combine(Path.GetTempPath(), "voxlocal-url-" + Guid.NewGuid().ToString("N"));
        try
        {
            RunOnStaThread(() =>
            {
                var window = NewWindow(out var settings, dir);
                window.Show();
                window.UpdateLayout();

                var box = (TextBox)window.FindName("CompatBaseUrlBox");
                var hint = (TextBlock)window.FindName("CompatHint");
                // Le préréglage par défaut est « Personnalisé » (§7.18.4.1) : c'est le seul
                // où le champ se saisit, et donc le seul où ce contrôle a un sens.
                Assert.False(box.IsReadOnly);

                // Une adresse SÛRE s'enregistre, comme avant.
                box.Text = "https://api.exemple.tld/v1";
                box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
                Assert.Equal("https://api.exemple.tld/v1", settings.Current.Ai.Compat.BaseUrl);

                // HTTP distant : refus VISIBLE. Rien n'est enregistré, le champ reprend
                // l'adresse retenue, et le message dit la règle sans répéter la saisie.
                box.Text = "http://api.exemple.tld/v1";
                box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
                Assert.Equal("https://api.exemple.tld/v1", settings.Current.Ai.Compat.BaseUrl);
                Assert.Equal("https://api.exemple.tld/v1", box.Text);
                Assert.Contains("HTTPS", hint.Text, StringComparison.Ordinal);

                // Un identifiant glissé dans l'URL : même refus, et il n'est pas recopié
                // dans le message affiché (§13).
                box.Text = "https://secret@api.exemple.tld/v1";
                box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
                Assert.Equal("https://api.exemple.tld/v1", settings.Current.Ai.Compat.BaseUrl);
                Assert.DoesNotContain("secret", hint.Text, StringComparison.Ordinal);

                // Et l'adresse d'un service LOCAL reste acceptée : Ollama sans clé
                // continue de marcher (§7.18.4).
                box.Text = "http://localhost:11434/v1";
                box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
                Assert.Equal("http://localhost:11434/v1", settings.Current.Ai.Compat.BaseUrl);

                window.Close();
            });
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>Premier <see cref="BrandBadge"/> de l'arbre visuel, ou <c>null</c>.</summary>
    private static BrandBadge? BadgeOf(DependencyObject root)
    {
        if (root is BrandBadge b) return b;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var found = BadgeOf(VisualTreeHelper.GetChild(root, i));
            if (found is not null) return found;
        }
        return null;
    }

    private static SettingsWindow NewWindow(
        out SettingsService settings, string? dataDir = null, UpdateService? updates = null,
        IPersistentStore? store = null)
        => NewWindow(out settings, out _, dataDir, updates, store);

    /// <summary>Même fenêtre, avec la façade IA exposée : un réglage qui doit invalider le
    /// client se prouve par <see cref="AiRewriteService.ClientInvalidations"/>.</summary>
    private static SettingsWindow NewWindow(
        out SettingsService settings, out AiRewriteService ai, string? dataDir = null,
        UpdateService? updates = null, IPersistentStore? store = null,
        FavoritesService? favorites = null)
    {
        var log = TestLog.Create();
        // §10.1 contrat 6 (AST-10) : stockage injectable — le seul moyen d'éprouver une
        // écriture qui échoue sans toucher aux réglages réels de qui lance la suite.
        settings = new SettingsService(log, dataDir, store);
        settings.Load();

        var devices = new AudioDeviceManager(log);
        var capture = new AudioCapture(log);
        var state = new StateMachine(log);
        var engine = new SpeechEngine(log);
        var injector = new TextInjector(log);
        var history = new HistoryService(log, settings);
        var session = new TranscriptionSession(log, state, capture, devices, engine, settings, injector, history);
        var hotkeys = new HotkeyManager(log);
        var badge = new BadgeWindow(log, settings, state, capture, session);
        var credentials = new CredentialStore(log, dataDir);
        // Plan 27 (§7.18.2) : le MÊME registre qu'App.xaml.cs. Le prestataire compatible
        // ne touche à rien tant qu'on ne l'appelle pas — aucun réseau ici.
        ai = new AiRewriteService(log, settings, credentials,
            new IAiProvider[] { new OpenAiCompatProvider(log, settings, credentials) });

        // Lot 19 (décision D1′) : plus aucun secret à isoler — VoxLocal ne détient ni
        // jeton ni URL de service (§10.5). Le service est créé tel quel ; il ne lance
        // rien tant qu'on ne le lui demande pas, et la suite n'atteint ni réseau ni
        // processus externe.
        var actions = new ActionService(log, settings, new ClaudeCodeAgent(log));

        // Lot 22 (§7.16) : le contrôleur ne touche au disque qu'après un anti-rebond, et
        // aucun test ne déplace de cran — rien n'est écrit.
        var power = new AiPowerController(log, settings, ai);

        return new SettingsWindow(log, settings, devices, capture, state, session, engine,
            hotkeys, history, badge, new ModelDownloader(log), credentials, ai,
            actions, power,
            hotkeyChanged: () => { },
            favorites: favorites,
            updates: updates);   // §12.5 (AST-13) : null = la ligne d'état reste masquée
    }

    /// <summary>
    /// §12.5 point 3 (AST-13) : l'état de vérification est réellement AFFICHÉ dans les
    /// Paramètres — le seul endroit où l'utilisateur peut apprendre que son application
    /// ne se met plus à jour (la panne muette de l'Annexe D 141). Un présentateur juste
    /// mais jamais branché laisserait le constat entier.
    /// </summary>
    [Fact]
    public async Task LEtatDesMisesAJourSAfficheDansLesParametres()
    {
        // La vérification est jouée HORS du thread STA : son continuation reviendrait
        // sinon sur le dispatcher que ce thread bloque. Faux flux — aucun réseau.
        var feed = new FakeUpdateFeed();
        var service = new UpdateService(
            TestLog.Create(),
            UpdateFeedResolver.Resolve("https://exemple.test/flux", "stable"),
            _ => feed);
        await service.CheckForUpdateAsync();
        Assert.Equal(UpdateCheckOutcome.UpdateAvailable, service.Status.Outcome);

        RunOnStaThread(() =>
        {
            var with = NewWindow(out _, updates: service);
            with.Show();
            with.UpdateLayout();
            var line = (TextBlock)with.FindName("UpdateStatusText");
            Assert.Equal(Visibility.Visible, line.Visibility);
            Assert.Contains("9.9.9", line.Text, StringComparison.Ordinal);
            with.Close();

            // Sans service (build de développement) : la ligne se tait, elle n'affirme rien.
            var without = NewWindow(out _);
            without.Show();
            without.UpdateLayout();
            Assert.Equal(Visibility.Collapsed,
                ((TextBlock)without.FindName("UpdateStatusText")).Visibility);
            without.Close();
        });
    }

    /// <summary>Flux de mise à jour factice : ni Velopack, ni réseau.</summary>
    private sealed class FakeUpdateFeed : IUpdateFeed
    {
        public bool IsInstalled => true;

        public Task<UpdateCandidate?> CheckAsync() =>
            Task.FromResult<UpdateCandidate?>(new UpdateCandidate("9.9.9", Payload: null));

        public Task DownloadAsync(
            UpdateCandidate candidate,
            IProgress<int>? progress,
            CancellationToken cancellationToken) => Task.CompletedTask;

        public void ApplyOnExit(UpdateCandidate candidate, bool restart) { }
    }

    [Fact]
    public void LaFenetreDeMiseAJourAfficheLaVersionEtLesDeuxChoix()
    {
        var service = new UpdateService(
            TestLog.Create(),
            UpdateFeedResolver.Resolve("https://exemple.test/flux", "stable"),
            _ => new FakeUpdateFeed());

        RunOnStaThread(() =>
        {
            var restarts = 0;
            var window = new UpdateWindow(service, "9.9.9", () => restarts++);
            window.Show();
            window.UpdateLayout();

            Assert.Contains("9.9.9", ((TextBlock)window.FindName("VersionText")).Text,
                StringComparison.Ordinal);
            Assert.Equal(VoxLocal.Resources.Loc.T("Update_PlusTard_Bouton"),
                ((Button)window.FindName("LaterButton")).Content);
            Assert.Equal(VoxLocal.Resources.Loc.T("Update_MettreAJour_Bouton"),
                ((Button)window.FindName("UpdateButton")).Content);
            Assert.Equal(0, restarts);
            window.Close();
        });
    }

    [Fact]
    public void LeXamlDesParametresSeChargeEtSAffiche()
    {
        RunOnStaThread(() =>
        {
            var window = NewWindow(out _);
            window.Show();
            window.UpdateLayout();
            Assert.True(window.ActualHeight > 0, "La fenêtre n'a aucune hauteur mesurée.");
            window.Close();
        });
    }

    /// <summary>§7.13.1 : les contrôles du lot 18 existent, sont dans l'onglet IA, et
    /// reflètent l'état RÉEL des réglages — décochés par défaut.</summary>
    [Fact]
    public void LesControlesDeRetoucheDeSelectionRefletentLesReglages()
    {
        RunOnStaThread(() =>
        {
            var window = NewWindow(out var settings);
            window.Show();
            window.UpdateLayout();

            var box = (CheckBox)window.FindName("SelectionRewriteBox");
            var recorder = (HotkeyRecorder)window.FindName("SelectionRecorder");
            var max = (TextBlock)window.FindName("SelectionMaxText");

            Assert.Equal(settings.Current.SelectionRewrite.Enabled, box.IsChecked == true);
            Assert.Equal(settings.Current.SelectionRewrite.Hotkey.Display, recorder.Text);
            Assert.Equal(settings.Current.SelectionRewrite.MaxCharacters.ToString("N0", System.Globalization.CultureInfo.CurrentCulture), max.Text);

            // Désactivée, la capture de raccourci ne doit pas être manipulable : elle
            // enregistrerait une combinaison qui ne sert à rien.
            if (!settings.Current.SelectionRewrite.Enabled)
                Assert.False(recorder.IsEnabled);

            window.Close();
        });
    }

    /// <summary>§7.15.4 (lot 20) : les contrôles de la correction automatique existent, et
    /// l'interrupteur est GRISÉ tant qu'il ne peut rien produire (Annexe D 81) — sans
    /// retouche IA activée ni clé API, la correction n'a aucun moyen d'aboutir, et la
    /// raison doit être lisible dans sa propre légende, pas ailleurs.</summary>
    [Fact]
    public void LesControlesDeCorrectionAutomatiqueRefletentLesReglages()
    {
        RunOnStaThread(() =>
        {
            var window = NewWindow(out var settings);
            window.Show();
            window.UpdateLayout();

            var box = (CheckBox)window.FindName("AutoCorrectBox");
            var model = (ComboBox)window.FindName("AutoCorrectModelCombo");
            var timeout = (TextBlock)window.FindName("AutoCorrectTimeoutText");
            var hint = (TextBlock)window.FindName("AutoCorrectHint");

            var ai = settings.Current.Ai;
            Assert.Equal(ai.AutoCorrect, box.IsChecked == true);
            Assert.Equal($"{ai.AutoCorrectTimeoutSeconds} s", timeout.Text);

            // Le sélecteur dédié est peuplé du même catalogue et pointe le bon modèle —
            // une clé de style absente ou un Tag oublié se verraient ici et nulle part
            // ailleurs avant l'ouverture réelle des Paramètres.
            Assert.Equal(AiSettings.AvailableModels.Length, model.Items.Count);
            Assert.Equal(ai.AutoCorrectModel,
                ((ComboBoxItem)model.Items[model.SelectedIndex]).Tag);

            // La RÈGLE, pas un résultat figé : cette fenêtre lit le vrai settings.json.
            if (!ai.Enabled) Assert.False(box.IsEnabled);
            Assert.False(string.IsNullOrWhiteSpace(hint.Text));

            window.Close();
        });
    }

    /// <summary>§7.16 (lot 22) : le pas-à-pas de puissance existe, reflète le cran déduit
    /// des réglages, et l'ancienne liste de modèles a DISPARU. Cette dernière assertion
    /// épingle la décision : garder les deux contrôles rendrait possible une paire hors
    /// échelle choisie à la souris, et proposerait deux cases impossibles (Haiku + effort,
    /// 400 systématique — Annexe D 113).</summary>
    [Fact]
    public void LesControlesDePuissanceRefletentLesReglages()
    {
        RunOnStaThread(() =>
        {
            var window = NewWindow(out var settings);
            window.Show();
            window.UpdateLayout();

            var meter = (PowerMeter)window.FindName("AiPowerMeter");
            var value = (TextBlock)window.FindName("AiPowerValue");
            var caption = (TextBlock)window.FindName("AiPowerLabel");

            var ai = settings.Current.Ai;
            // §7.16.2 (révision du 28/08/2026) : le cran du prestataire EN SERVICE — cette
            // fenêtre lit le vrai settings.json, qui peut être sur le compatible OpenAI.
            var level = AiPower.CurrentLevel(ai);
            Assert.Equal(level, meter.Level);
            Assert.Equal($"{level}/{AiPower.MaxLevel}", value.Text);
            Assert.Contains(AiPower.RungFor(ai, level).ShortLabel, caption.Text);
            // L'info-bulle nomme la PAIRE réelle, pas le libellé du cran (§7.16.3).
            Assert.Contains(AiPower.PairFor(ai).Model, (string)meter.ToolTip);

            Assert.Null(window.FindName("AiModelCombo"));

            window.Close();
        });
    }

    /// <summary>
    /// §7.18.4, §9.8 (plan 27, tâche U1) : le sélecteur de prestataire ÉCRIT
    /// <c>ai.provider</c>, un préréglage remplit la base URL depuis la table (et rien
    /// d'autre), le panneau « compatible » n'existe que pour ce prestataire, et l'échelle
    /// de puissance disparaît avec lui (§2.1.5 du plan). Le retour sur Claude ramène
    /// <c>anthropic</c> : c'est la non-régression du parc, vérifiée dans les deux sens.
    ///
    /// <para>Le seul test de cette classe qui passe par <c>Save()</c> : il travaille donc
    /// sur un dossier jetable, jamais sur les réglages de qui lance la suite.</para>
    /// </summary>
    [Fact]
    public void LeSelecteurDePrestataireEcritLeProviderEtLaBaseUrlDuPrereglage()
    {
        var dir = Path.Combine(Path.GetTempPath(), "voxlocal-u1-" + Guid.NewGuid().ToString("N"));
        try
        {
            RunOnStaThread(() =>
            {
                var window = NewWindow(out var settings, dir);
                window.Show();
                window.UpdateLayout();

                var provider = (ComboBox)window.FindName("AiProviderCombo");
                var preset = (ComboBox)window.FindName("CompatPresetCombo");
                var baseUrl = (TextBox)window.FindName("CompatBaseUrlBox");
                var model = (TextBox)window.FindName("CompatModelBox");
                var panel = (FrameworkElement)window.FindName("CompatPanel");
                var power = (FrameworkElement)window.FindName("AiPowerSection");

                // Au départ : Claude, panneau masqué, échelle visible.
                Assert.Equal(AnthropicApiProvider.ProviderId, settings.Current.Ai.Provider);
                Assert.Equal(Visibility.Collapsed, panel.Visibility);
                Assert.Equal(Visibility.Visible, power.Visibility);

                // ── Compatible OpenAI ────────────────────────────────────────────
                provider.SelectedIndex =
                    Array.IndexOf(AiSettings.AvailableProviders, OpenAiCompatProvider.ProviderId);

                Assert.Equal(OpenAiCompatProvider.ProviderId, settings.Current.Ai.Provider);
                Assert.Equal(Visibility.Visible, panel.Visibility);
                Assert.Equal(Visibility.Collapsed, power.Visibility);   // §2.1.5 du plan

                // ── Préréglage « groq » : la base URL vient de la TABLE ───────────
                var iGroq = Array.FindIndex(SettingsBounds.CompatPresets, p => p.Id == "groq");
                Assert.True(iGroq >= 0, "Le préréglage groq a disparu de la table.");
                preset.SelectedIndex = iGroq;

                Assert.Equal(SettingsBounds.CompatPresets[iGroq].BaseUrl, settings.Current.Ai.Compat.BaseUrl);
                Assert.Equal(SettingsBounds.CompatPresets[iGroq].BaseUrl, baseUrl.Text);
                // Hors « Personnalisé », l'URL est affichée mais pas saisissable (§7.18.4.1).
                Assert.True(baseUrl.IsReadOnly);

                // ── Modèle : champ TEXTE, aucun identifiant tiers dans le binaire ──
                model.Text = "  modele-de-test  ";
                model.RaiseEvent(new RoutedEventArgs(System.Windows.UIElement.LostFocusEvent, model));
                Assert.Equal("modele-de-test", settings.Current.Ai.Compat.Model);

                // Tout est passé par SettingsWindow.Save() : le FICHIER porte le choix.
                var reread = new SettingsService(TestLog.Create(), dir);
                reread.Load();
                Assert.Equal(OpenAiCompatProvider.ProviderId, reread.Current.Ai.Provider);
                Assert.Equal(SettingsBounds.CompatPresets[iGroq].BaseUrl, reread.Current.Ai.Compat.BaseUrl);
                Assert.Equal("modele-de-test", reread.Current.Ai.Compat.Model);

                // ── Retour sur Claude ────────────────────────────────────────────
                provider.SelectedIndex =
                    Array.IndexOf(AiSettings.AvailableProviders, AnthropicApiProvider.ProviderId);

                Assert.Equal(AnthropicApiProvider.ProviderId, settings.Current.Ai.Provider);
                Assert.Equal(Visibility.Collapsed, panel.Visibility);
                Assert.Equal(Visibility.Visible, power.Visibility);

                var reread2 = new SettingsService(TestLog.Create(), dir);
                reread2.Load();
                Assert.Equal(AnthropicApiProvider.ProviderId, reread2.Current.Ai.Provider);
                // Les réglages du prestataire compatible SURVIVENT à l'aller-retour : un
                // prestataire n'écrase pas les champs de l'autre (§7.18.4).
                Assert.Equal("modele-de-test", reread2.Current.Ai.Compat.Model);

                window.Close();
            });
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>§7.14.1, §9.9 (lot 19) : l'onglet Actions se charge, et rien n'y est armé
    /// tant qu'aucun connecteur n'est sélectionné. La liste des connecteurs vient d'un
    /// processus externe que la suite ne lance pas (elle n'atteint ni réseau ni micro) :
    /// l'onglet doit donc rester cohérent dans son état « rien de détecté ».</summary>
    [Fact]
    public void LOngletActionsSeChargeEtResteInerteSansConnecteur()
    {
        RunOnStaThread(() =>
        {
            var window = NewWindow(out var settings);
            window.Show();
            window.UpdateLayout();

            var box = (CheckBox)window.FindName("ActionsEnabledBox");
            var editor = (FrameworkElement)window.FindName("ServerEditor");
            var selector = (Panel)window.FindName("ServerSelector");
            var hint = (TextBlock)window.FindName("ActionsEnabledHint");

            Assert.Equal(settings.Current.Actions.Enabled, box.IsChecked == true);
            Assert.Empty(selector.Children);
            Assert.Equal(Visibility.Collapsed, editor.Visibility);

            // Annexe D 81 : l'interrupteur est GRISÉ tant qu'il ne peut rien produire, et
            // la raison est lisible sans rien déplier.
            //
            // On vérifie la RÈGLE, pas un résultat figé : cette fenêtre lit le vrai
            // settings.json, donc l'issue dépend de ce que la machine a configuré. Le
            // test affirmait « l'interrupteur est grisé » et ne passait que tant que les
            // actions n'étaient configurées nulle part — il a cassé à la première
            // configuration réelle, sans qu'aucun code de production ne soit en cause.
            bool bubbles = settings.Current.Bubble.Enabled;
            bool atLeastOneRight = settings.Current.Actions.Servers
                .Any(s => s.ReadTools.Count > 0 || s.WriteTools.Count > 0);
            if (!bubbles || !atLeastOneRight)
                Assert.False(box.IsEnabled);   // rien à produire ⇒ rien à armer
            Assert.False(string.IsNullOrWhiteSpace(hint.Text));

            window.Close();
        });
    }

    /// <summary>
    /// §9.7 + §10.1 contrat 4 (constat AST-10) : la fenêtre n'a AUCUN bouton
    /// « Enregistrer » — l'accusé « Modifications enregistrées » est la seule chose qui
    /// dise à l'utilisateur que son réglage est écrit. Il était affiché
    /// inconditionnellement : disque plein, profil en lecture seule ou fichier tenu par un
    /// antivirus donnaient exactement le même message qu'une écriture réussie, et le
    /// réglage disparaissait au redémarrage suivant.
    ///
    /// <para>Le vrai chemin est éprouvé, pas un double isolé (critère 6 de la campagne) :
    /// on coche une case de l'onglet, ce qui traverse le gestionnaire, <c>Save()</c>, le
    /// service et le stockage — le seul élément remplacé est le système de fichiers.</para>
    /// </summary>
    [Fact]
    public void UneSauvegardeQuiEchoueNeSAnnoncePasEnregistree()
    {
        var dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var storage = new FlakyStorage();
        try
        {
            RunOnStaThread(() =>
            {
                var window = NewWindow(out _, dir, store: storage);
                window.Show();
                window.UpdateLayout();

                var acknowledged = (TextBlock)window.FindName("SavedText");
                var toggleSwitch = (CheckBox)window.FindName("SoundFeedbackBox");

                // ERROR_DISK_FULL, tel que le CLR l'enveloppe — armé APRÈS le chargement.
                storage.WriteFailure = new IOException("plein")
                {
                    HResult = unchecked((int)0x80070070),
                };
                toggleSwitch.IsChecked = toggleSwitch.IsChecked != true;

                Assert.DoesNotContain(PersistAnnouncement.Saved, acknowledged.Text, StringComparison.Ordinal);
                Assert.Contains(PersistResult.Describe(PersistIssue.DiskFull), acknowledged.Text,
                    StringComparison.Ordinal);

                // Reprise : le disque redevient disponible, l'accusé revient — l'état
                // « non enregistré » n'est pas définitif.
                storage.WriteFailure = null;
                toggleSwitch.IsChecked = toggleSwitch.IsChecked != true;
                Assert.Equal(PersistAnnouncement.Saved, acknowledged.Text);

                window.Close();
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }

    /// <summary>
    /// §9.7 (audit des Paramètres, constat C-3) — « Réinitialiser la position du badge »
    /// s'écrit depuis le badge, mais le clic part de la fenêtre : il doit s'y annoncer, et
    /// selon le résultat RÉEL de l'écriture (§10.1 contrat 4). Avant la correction, le clic
    /// était muet, échec compris.
    /// </summary>
    [Fact]
    public void LaRazDePositionSAnnonceSelonLeResultatDeLEcriture()
    {
        var dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var storage = new FlakyStorage();
        try
        {
            RunOnStaThread(() =>
            {
                var window = NewWindow(out _, dir, store: storage);
                window.Show();
                window.UpdateLayout();
                var acknowledged = (TextBlock)window.FindName("SavedText");

                storage.WriteFailure = new IOException("plein")
                {
                    HResult = unchecked((int)0x80070070),
                };
                window.OnResetPositionClick(window, new RoutedEventArgs());
                Assert.Contains(PersistResult.Describe(PersistIssue.DiskFull), acknowledged.Text,
                    StringComparison.Ordinal);

                storage.WriteFailure = null;
                window.OnResetPositionClick(window, new RoutedEventArgs());
                Assert.Equal(PersistAnnouncement.Saved, acknowledged.Text);

                window.Close();
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }

    /// <summary>
    /// §9.8, §7.15.5 (audit des Paramètres, constat C-2) — le pas-à-pas « Abandonner la
    /// retouche au bout de » reflète `ai.timeoutSeconds` ; un changement réel écrit et
    /// invalide le client (sinon l'ancienne borne survivrait) ; un clic EN BUTÉE ne change,
    /// n'écrit et n'invalide rien (Annexe D 82). Le stockage compte les écritures.
    /// </summary>
    [Fact]
    public void LePasAPasDuDelaiDeRetoucheEcritInvalideEtRespecteSesButees()
    {
        var dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var storage = new FlakyStorage();
        try
        {
            RunOnStaThread(() =>
            {
                var window = NewWindow(out var settings, out var ai, dir, store: storage);
                window.Show();
                window.UpdateLayout();
                var aiSettings = settings.Current.Ai;
                var text = (TextBlock)window.FindName("RewriteTimeoutText");
                Assert.Equal($"{aiSettings.TimeoutSeconds} s", text.Text);

                aiSettings.TimeoutSeconds = 30;
                int writes = storage.Replacements + storage.Moves;
                int invalidations = ai.ClientInvalidations;
                window.OnRewriteTimeoutStep(new Button { Tag = "5" }, new RoutedEventArgs());
                Assert.Equal(35, aiSettings.TimeoutSeconds);
                Assert.Equal("35 s", text.Text);
                Assert.Equal(writes + 1, storage.Replacements + storage.Moves);
                Assert.Equal(invalidations + 1, ai.ClientInvalidations);

                writes = storage.Replacements + storage.Moves;
                invalidations = ai.ClientInvalidations;
                aiSettings.TimeoutSeconds = 5;
                window.OnRewriteTimeoutStep(new Button { Tag = "-5" }, new RoutedEventArgs());
                Assert.Equal(5, aiSettings.TimeoutSeconds);
                aiSettings.TimeoutSeconds = 120;
                window.OnRewriteTimeoutStep(new Button { Tag = "5" }, new RoutedEventArgs());
                Assert.Equal(120, aiSettings.TimeoutSeconds);
                Assert.Equal(writes, storage.Replacements + storage.Moves);
                Assert.Equal(invalidations, ai.ClientInvalidations);

                window.Close();
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }

    /// <summary>§7.17 (audit des Paramètres du 31/07/2026, constat C-7a) : le compte de
    /// favoris suit <see cref="FavoritesService.Changed"/> tant que la fenêtre est ouverte,
    /// au lieu de rester figé à sa valeur d'ouverture. Le rafraîchissement est marshalé par
    /// BeginInvoke : un Invoke de priorité Background vide la file avant la lecture.
    /// Dossier temporaire : les favoris réels de la machine ne sont jamais touchés.</summary>
    [Fact]
    public void LeCompteDeFavorisSuitLeService()
    {
        var dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            RunOnStaThread(() =>
            {
                var favorites = new FavoritesService(TestLog.Create(), dir);
                var window = NewWindow(out _, out _, dir, favorites: favorites);
                window.Show();
                window.UpdateLayout();
                var text = (TextBlock)window.FindName("FavoritesCountText");
                Assert.Equal(VoxLocal.Resources.Loc.T("Param_Epingles_Aucun"), text.Text);

                favorites.Pin("Bonjour, merci pour votre message.");
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Assert.Equal(VoxLocal.Resources.Loc.T("Param_Epingles_Un"), text.Text);

                favorites.Remove(favorites.All[0].Id);
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Assert.Equal(VoxLocal.Resources.Loc.T("Param_Epingles_Aucun"), text.Text);

                window.Close();
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }

    /// <summary>§9.7 (audit des Paramètres du 31/07/2026, constat C-7c, Annexe D 82) : les
    /// quatre pas-à-pas « nus » — bulles, historique, délai de correction automatique,
    /// longueur de sélection — ne font RIEN en butée : ni écriture (donc ni accusé), ni,
    /// pour la correction automatique, invalidation du client. Un pas hors butée écrit,
    /// lui, une fois : le témoin de non-écriture n'est pas aveugle.</summary>
    [Fact]
    public void LesPasAPasNusNEcriventRienEnButee()
    {
        var dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        var storage = new FlakyStorage();
        try
        {
            RunOnStaThread(() =>
            {
                var window = NewWindow(out var settings, out var ai, dir, store: storage);
                window.Show();
                window.UpdateLayout();
                var s = settings.Current;
                int Writes() => storage.Replacements + storage.Moves;
                int writes = Writes();
                int invalidations = ai.ClientInvalidations;

                s.Bubble.MaxVisible = SettingsBounds.BubbleMaxVisibleMax;
                window.OnBubbleMaxStep(new Button { Tag = "1" }, new RoutedEventArgs());
                Assert.Equal(SettingsBounds.BubbleMaxVisibleMax, s.Bubble.MaxVisible);

                s.History.MaxEntries = 1000;
                window.OnHistoryMaxStep(new Button { Tag = "25" }, new RoutedEventArgs());
                Assert.Equal(1000, s.History.MaxEntries);

                s.Ai.AutoCorrectTimeoutSeconds = 5;
                window.OnAutoCorrectTimeoutStep(new Button { Tag = "-5" }, new RoutedEventArgs());
                Assert.Equal(5, s.Ai.AutoCorrectTimeoutSeconds);

                s.SelectionRewrite.MaxCharacters = 100_000;
                window.OnSelectionMaxStep(new Button { Tag = "5000" }, new RoutedEventArgs());
                Assert.Equal(100_000, s.SelectionRewrite.MaxCharacters);

                Assert.Equal(writes, Writes());
                Assert.Equal(invalidations, ai.ClientInvalidations);

                window.OnAutoCorrectTimeoutStep(new Button { Tag = "5" }, new RoutedEventArgs());
                Assert.Equal(10, s.Ai.AutoCorrectTimeoutSeconds);
                Assert.Equal(writes + 1, Writes());
                Assert.Equal(invalidations + 1, ai.ClientInvalidations);

                window.Close();
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }

    /// <summary>§9.7 (audit des Paramètres du 31/07/2026, constat C-7f) : l'aperçu vivant
    /// suit l'onglet « Apparence » par son NOM, pas par sa position.</summary>
    [Fact]
    public void LApercuSuitLOngletApparenceNomme()
    {
        var dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        try
        {
            RunOnStaThread(() =>
            {
                var window = NewWindow(out _, dir);
                window.Show();
                window.UpdateLayout();
                ((CheckBox)window.FindName("AuraBox")).IsChecked = true;
                var tabs = (TabControl)window.FindName("Tabs");

                tabs.SelectedItem = window.FindName("AppearanceTab");
                Assert.True(window.IsPreviewVisible);

                tabs.SelectedIndex = 0;
                Assert.False(window.IsPreviewVisible);

                window.Close();
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }

    /// <summary>§9.1 (audit des Paramètres du 31/07/2026, constat C-8, Annexe D 200) : la
    /// fenêtre borne sa hauteur à la zone de travail. Sans la borne, MaxHeight vaut
    /// PositiveInfinity et le test échoue, quel que soit l'écran.</summary>
    [Fact]
    public void LaHauteurEstBorneeALaZoneDeTravail()
    {
        var dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        try
        {
            RunOnStaThread(() =>
            {
                var window = NewWindow(out _, dir);
                Assert.Equal(SystemParameters.WorkArea.Height, window.MaxHeight);
                window.Close();
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }
}
