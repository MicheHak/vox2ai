// Test de fumée de la bulle de note (§7.9, §7.12).
//
// Pourquoi ce test existe : le XAML d'une bulle n'est parsé qu'à la PREMIÈRE dictée
// sans champ de saisie focalisé. Une clé de style inexistante ou un gestionnaire
// d'événement mal nommé ne se voit donc ni à la compilation ni au démarrage de
// l'application — seulement en usage réel, potentiellement des jours plus tard.
// Ce test construit et affiche réellement une bulle sur un thread STA.
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Services;
using VoxLocal.UI;
using VoxLocal.UI.Controls;
using VoxLocal.UI.Glass;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Collection partagée avec SettingsWindowSmokeTests : une seule instance de
/// <see cref="Application"/> peut exister par AppDomain, et xUnit paralléliserait les
/// deux classes.</summary>
[Collection("WPF")]
public class NoteBubbleSmokeTests
{
    /// <summary>Les trois boutons FACULTATIFS de la barre d'actions (§7.12/§7.14).</summary>
    private static readonly string[] OptionalButtons = ["AiButton", "ActButton", "UndoButton"];

    /// <summary>Les cinq boutons du PIRE cas de débordement (§7.12.5, piège n°6).</summary>
    private static readonly string[] AllButtons =
        ["AiButton", "ActButton", "UndoButton", "InsertButton", "CopyButton"];

    /// <summary>WPF exige un appartement STA et une Application porteuse des ressources
    /// (App.xaml fusionne Theme.xaml — sans lui, tous les StaticResource échouent).</summary>
    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current is null)
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("pack://application:,,,/VoxLocal;component/UI/Glass/Theme.xaml"),
                    });
                }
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
    }

    private static NoteBubbleWindow NewBubble(DictationBroker? broker, AiRewriteService? ai, string text)
    {
        var log = TestLog.Create();
        var settings = new SettingsService(log);
        settings.Load();
        return new NoteBubbleWindow(log, settings, new TextInjector(log), broker, ai, null, text);
    }

    /// <summary>
    /// §8.7 contrats 1 et 2 (audit Astra, AST-07) — sur un VRAI appelant de production. La
    /// bulle vit sur le fil UI, celui qui héberge la molette (§7.16), le double-Ctrl (§7.17)
    /// et Échap (§7.8) ; Windows retire SILENCIEUSEMENT un hook bas niveau qui dépasse son
    /// délai. Avec l'ancien `Inject()` synchrone, le clic « Insérer » ne rendait la main
    /// qu'à la fin de la séquence : un presse-papiers verrouillé par une autre application
    /// gelait la boucle de messages. Ici la pose du presse-papiers est retenue par une
    /// barrière — le gestionnaire doit malgré tout rendre la main, et un rappel de
    /// dispatcher doit s'exécuter PENDANT que la séquence est en vol.
    ///
    /// Le scénario se joue DANS une opération du dispatcher, boucle de messages tournante :
    /// c'est là, et seulement là, qu'existe le `DispatcherSynchronizationContext` qui ramène
    /// la suite du `await` sur le fil UI. C'est aussi la seule condition réelle — en
    /// production, un gestionnaire d'événement est toujours invoqué ainsi.
    /// </summary>
    [Fact]
    public void Le_clic_inserer_ne_gele_pas_la_boucle_de_messages()
    {
        RunOnStaThread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            Exception? failure = null;

            dispatcher.BeginInvoke(new Action(() =>
            {
                using var barrier = new ManualResetEventSlim(false);
                // Filet : quoi qu'il arrive, la séquence repart. Un test ne doit jamais
                // immobiliser le processus — même quand c'est lui qui échoue.
                using var safetyNet = new Timer(_ => barrier.Set(), null, 5000, Timeout.Infinite);
                var platform = new FakeInjectionPlatform { BlockOnSet = barrier };
                try
                {
                    var log = TestLog.Create();
                    var settings = new SettingsService(log);
                    settings.Load();
                    var bubble = new NoteBubbleWindow(log, settings,
                        new TextInjector(log, platform), null, null, null, "Bonjour.");
                    bubble.Show();
                    bubble.UpdateLayout();

                    int loopTurns = 0;
                    dispatcher.BeginInvoke(DispatcherPriority.Background,
                        new Action(() => loopTurns++));

                    var button = (Button)bubble.FindName("InsertButton");
                    button.RaiseEvent(new RoutedEventArgs(
                        System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

                    // Discriminant : avec l'appel synchrone, on n'arrivait ici qu'une fois la
                    // barrière tombée — c'est-à-dire cinq secondes plus tard, par le filet.
                    Assert.False(barrier.IsSet,
                        "Le gestionnaire n'a rendu la main qu'après la séquence : fil UI gelé.");

                    // La boucle de messages tourne toujours, alors que la séquence est en vol.
                    dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Assert.Equal(1, loopTurns);

                    // La séquence repart et sa fin revient bien sur le fil UI : on pompe
                    // jusqu'au collage plutôt que de couper la boucle sous ses pieds.
                    barrier.Set();
                    for (int i = 0; i < 100 && platform.Pastes == 0; i++)
                    {
                        dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                        Thread.Sleep(5);
                    }
                    Assert.Equal(1, platform.Pastes);
                    // Laisser la suite du `await` revenir sur le fil UI AVANT de couper la
                    // boucle : un `Post` sur un dispatcher déjà arrêté lèverait sur le fil
                    // du pool, hors de toute portée de rattrapage (gestionnaire `async void`).
                    for (int i = 0; i < 40; i++)
                    {
                        dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                        Thread.Sleep(5);
                    }
                    bubble.Close();
                }
#pragma warning disable CA1031 // rapatrié tel quel sur le fil du test, rien n'est avalé
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    failure = ex;
                }
                finally
                {
                    barrier.Set();
                    dispatcher.InvokeShutdown();
                }
            }));

            Dispatcher.Run();
            if (failure is not null) throw failure;
        });
    }

    [Fact]
    public void LeXamlDeLaBulleSeChargeEtSAffiche()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null, "Bonjour, ceci est un texte de test.");
            bubble.Show();          // déclenche OnSourceInitialized + le rendu réel
            bubble.UpdateLayout();
            Assert.True(bubble.ActualHeight > 0, "La bulle n'a aucune hauteur mesurée.");
            bubble.Close();
        });
    }

    [Fact]
    public void SansServiceIaLeBoutonEstMasque()
    {
        // §7.12.1 : sans retouche IA configurée, la fonctionnalité doit être INVISIBLE.
        // Une installation qui n'a rien demandé ne se voit jamais proposer un service
        // en ligne.
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null, "Texte.");
            bubble.Show();
            bubble.UpdateLayout();

            var ai = (System.Windows.Controls.Button)bubble.FindName("AiButton");
            var undo = (System.Windows.Controls.Button)bubble.FindName("UndoButton");
            Assert.Equal(Visibility.Collapsed, ai.Visibility);
            Assert.Equal(Visibility.Collapsed, undo.Visibility);   // rien à annuler
            Assert.False(bubble.IsBusy);
            bubble.Close();
        });
    }

    [Fact]
    public void LeTexteLongEstTronqueAvecInfoBulleComplete()
    {
        // §7.9.3 : l'affichage est tronqué, mais l'intégralité reste disponible.
        // C'est ce qui a imposé le point de passage unique SetText() au lot 17 :
        // trois chemins de sortie lisaient le texte complet, un quatrième l'affichait.
        // Le seuil est passé à 1500 au lot 21 (une réponse rédigée dépasse largement
        // 400 caractères) : ce cas doit rester pathologique pour être testé comme tel.
        RunOnStaThread(() =>
        {
            var longText = new string('a', 2000);
            var bubble = NewBubble(null, null, longText);
            bubble.Show();
            bubble.UpdateLayout();

            var note = (System.Windows.Controls.TextBlock)bubble.FindName("NoteText");
            Assert.True(note.Text.Length < longText.Length, "Le texte long n'a pas été tronqué.");
            Assert.EndsWith("…", note.Text);
            Assert.Equal(longText, note.ToolTip);
            bubble.Close();
        });
    }

    /// <summary>
    /// §7.13.4, lot 21 — une bulle née de la retouche de sélection porte un texte qui est
    /// SORTI de la machine. Elle s'annonçait pourtant « TRANSCRIPTION PRÊTE », vu à
    /// l'écran au test terrain du 27/07 : le marqueur permanent promis au §7.12.1 ne
    /// s'affichait sur aucun des deux chemins du §7.13.
    /// </summary>
    [Theory]
    [InlineData("RÉDIGÉ PAR IA")]
    [InlineData("RETOUCHÉ PAR IA")]
    public void UneBulleVenueDeLIaPorteSonBandeau(string banner)
    {
        RunOnStaThread(() =>
        {
            var log = TestLog.Create();
            var settings = new SettingsService(log);
            settings.Load();

            var bubble = new NoteBubbleWindow(log, settings, new TextInjector(log), null, null,
                                              null, "Bonjour, je passe jeudi.", 0, banner);
            bubble.Show();
            bubble.UpdateLayout();

            var status = (System.Windows.Controls.TextBlock)bubble.FindName("StatusText");
            Assert.Equal(banner, status.Text);

            // Pas de bouton « Annuler » : il n'existe AUCUN texte antérieur à restaurer,
            // le texte de la bulle est déjà celui de l'IA. Le proposer rendrait le même
            // texte — c'est pourquoi _aiOrigin est distinct de _rewritten.
            var undo = (System.Windows.Controls.Button)bubble.FindName("UndoButton");
            Assert.Equal(Visibility.Collapsed, undo.Visibility);

            bubble.Close();
        });
    }

    /// <summary>
    /// §7.9.3, lot 21 — mesuré au test terrain du 27/07 : la première réponse rédigée
    /// faisait 223 caractères et s'affichait « Je reste à … », coupée par un plafond de
    /// 150 calibré pour une transcription dictée. Une réponse se lit AVANT d'être
    /// insérée ; la tronquer oblige à l'insérer à l'aveugle pour la découvrir.
    /// </summary>
    [Fact]
    public void UneReponseRedigeeSAfficheEnEntier()
    {
        RunOnStaThread(() =>
        {
            // Longueur et forme réelles du cas terrain, au caractère près sur l'ordre de
            // grandeur : salutation, deux paragraphes, formule de politesse.
            const string response =
                "Bonjour,\n\nJe vous remercie pour votre message. Le relevé a bien été " +
                "effectué et je vous transmets le devis correspondant en pièce jointe.\n\n" +
                "Je reste à votre disposition pour toute question.\n\nBien cordialement.";

            var bubble = NewBubble(null, null, response);
            bubble.Show();
            bubble.UpdateLayout();

            var note = (System.Windows.Controls.TextBlock)bubble.FindName("NoteText");
            Assert.Equal(response, note.Text);              // rien n'est coupé
            Assert.DoesNotContain("…", note.Text);
            Assert.Null(note.ToolTip);                     // pas de repli « survolez pour lire »

            // La bulle a réellement grandi pour l'accueillir, et reste sous le plafond de
            // hauteur : au-delà, c'est le défilement qui prend le relais, pas l'écran.
            var scroll = (System.Windows.Controls.ScrollViewer)bubble.FindName("NoteScroll");
            Assert.True(scroll.ActualHeight > 60,
                $"La zone de texte ne fait que {scroll.ActualHeight:F0} px — le texte est écrasé.");
            Assert.True(scroll.ActualHeight <= scroll.MaxHeight,
                "La zone de texte a dépassé son plafond de hauteur.");

            bubble.Close();
        });
    }

    /// <summary>
    /// §7.9.3, lot 21 — l'éditeur superposé. Ce test vaut surtout pour sa résolution de
    /// style : `Glass.Note.Editor` est une clé qui ne se voit ni à la compilation ni au
    /// démarrage, seulement au premier clic dans une bulle. Le comportement d'activation
    /// lui-même (WS_EX_NOACTIVATE, SetForegroundWindow) ne se teste pas sans vraie
    /// session interactive — il se vérifie à la main, cf. la recette du §7.9.3.
    /// </summary>
    [Fact]
    public void LEditeurExisteMasqueEtSonStyleSeResout()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null, "Bonjour, je passe jeudi.");
            bubble.Show();
            bubble.UpdateLayout();

            var editor = (System.Windows.Controls.TextBox)bubble.FindName("NoteEditor");
            var note = (System.Windows.Controls.TextBlock)bubble.FindName("NoteText");

            // Au repos, le texte se lit ; rien ne doit ressembler à un champ de saisie.
            Assert.Equal(Visibility.Collapsed, editor.Visibility);
            Assert.Equal(Visibility.Visible, note.Visibility);

            // Le style s'est appliqué : sans lui, le TextBox hériterait du style implicite
            // (chrome de formulaire, MinHeight 32, couleurs du THÈME) au milieu d'un verre
            // qui est toujours clair — illisible en thème sombre (§7.10.11).
            Assert.True(editor.AcceptsReturn, "Le style de l'éditeur ne s'est pas appliqué.");
            Assert.Equal(System.Windows.TextWrapping.Wrap, editor.TextWrapping);

            // Seul élément focusable d'une bulle — tout le reste porte Focusable="False".
            Assert.True(editor.Focusable);

            bubble.Close();
        });
    }

    /// <summary>Sans bandeau — une dictée ordinaire (§7.9) — rien ne change : le texte
    /// n'a jamais quitté la machine et ne doit pas s'annoncer comme s'il l'avait fait.</summary>
    [Fact]
    public void UneBulleDeDicteeResteUneTranscription()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null, "Bonjour, ceci est une dictée locale.");
            bubble.Show();
            bubble.UpdateLayout();

            var status = (System.Windows.Controls.TextBlock)bubble.FindName("StatusText");
            Assert.Equal("TRANSCRIPTION PRÊTE", status.Text);
            bubble.Close();
        });
    }

    /// <summary>
    /// §7.12.5, piège n°7 — défaut vu à l'écran au premier essai réel : une fois
    /// « Annuler » affiché, quatre actions ne tiennent plus sur la largeur de la bulle.
    /// Avec un empilement horizontal rigide, « Insérer » glissait SOUS le bouton de
    /// fermeture et sortait du verre. Ce test mesure la géométrie réelle après rendu.
    ///
    /// CORRECTION DU 28/07/2026 (§7.16, Annexe D 125) — ce test était une [Theory] sur
    /// `Badge.TextSize` « Normal » / « Grande », au motif que le réglage du §9.4
    /// aggravait le débordement. Vérifié à l'occasion du lot 22 : `Badge.TextSize` n'est
    /// lu QUE par `BadgeWindow` (et l'aperçu des Paramètres) — la bulle ne le consulte
    /// nulle part, ses tailles sont en dur dans son XAML. Les deux cas étaient donc le
    /// MÊME cas, et la garantie « la barre tient en texte grand » n'a jamais été prouvée.
    /// Un test qui rassure à tort est exactement le mécanisme de l'Annexe D 113 : il est
    /// ramené à ce qu'il mesure réellement. Brancher `Badge.TextSize` sur la bulle serait
    /// une évolution à part entière (elle changerait l'apparence de toutes les bulles),
    /// pas un raccommodage de test.
    /// </summary>
    [Fact]
    public void AucuneActionNeDebordeDuVerreQuandAnnulerEstVisible()
    {
        RunOnStaThread(() =>
        {
            var log = TestLog.Create();
            var settings = new SettingsService(log);
            settings.Load();

            var bubble = new NoteBubbleWindow(log, settings, new TextInjector(log), null, null, null,
                                              "Un texte retouché par l'IA, assez long pour occuper la bulle.");
            bubble.Show();

            // PIRE cas de la barre d'actions : bulle retouchée (§7.12) sur une
            // installation où les actions sont configurées (§7.14) — cinq boutons plus
            // la fermeture. C'est exactement le débordement du piège n°6 du §7.12.5,
            // aggravé d'un bouton par le lot 19.
            foreach (var optional in OptionalButtons)
                ((System.Windows.Controls.Button)bubble.FindName(optional)).Visibility = Visibility.Visible;

            // §7.9.7 (v1.8) : la rangée est repliée tant que la carte n'est pas survolée.
            // Sans cette ligne le test mesurerait des boutons de largeur nulle contre une
            // rangée de hauteur nulle — il passerait toujours, et sur rien.
            var row = (FrameworkElement)bubble.FindName("ActionsRow");
            row.Visibility = Visibility.Visible;
            bubble.UpdateLayout();

            Assert.True(row.ActualHeight > 0, "La barre d'actions n'a pas été mesurée.");

            var root = (FrameworkElement)bubble.FindName("Root");
            foreach (var name in AllButtons)
            {
                var button = (System.Windows.Controls.Button)bubble.FindName(name);
                var origin = button.TransformToAncestor(root).Transform(new System.Windows.Point(0, 0));
                double right = origin.X + button.ActualWidth;
                Assert.True(right <= root.ActualWidth + 0.5,
                    $"« {button.Content} » déborde : bord droit {right:0.#} " +
                    $"pour une surface de {root.ActualWidth:0.#}.");
            }

            bubble.Close();
        });
    }

    /// <summary>
    /// §7.16.5 (correction du 28/07, test terrain) — <b>aucune jauge de puissance dans une
    /// bulle de note</b>. La première version en posait une, permanente, dans le bandeau de
    /// métadonnées : c'était le prix de l'arbitrage spatial, qui avait besoin d'un
    /// indicateur pour rendre le geste devinable. Le passage à `Ctrl + molette` supprime ce
    /// besoin, et l'utilisateur a tranché — une bulle porte un texte à lire, pas du
    /// mobilier pour une valeur qui ne change qu'au moment où on la règle.
    ///
    /// Ce test épingle l'absence. Sans lui, un refactor futur pourrait la réintroduire
    /// « pour la découvrabilité » sans voir qu'elle a été retirée exprès.
    /// </summary>
    [Fact]
    public void UneBulleDeNoteNePorteAucuneJaugeDePuissance()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null, "Texte.");
            bubble.Show();
            bubble.UpdateLayout();

            Assert.Null(bubble.FindName("PowerMeter"));

            var root = (FrameworkElement)bubble.FindName("Root");
            var found = false;
            void Onboarding(DependencyObject d)
            {
                if (d is PowerMeter) found = true;
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
                    Onboarding(VisualTreeHelper.GetChild(d, i));
            }
            Onboarding(root);
            Assert.False(found, "Une jauge de puissance a réapparu dans la bulle (§7.16.5).");

            bubble.Close();
        });
    }

    /// <summary>
    /// §7.16.6, Annexe D 125 — la rangée 1 n'avait AUCUNE ColumnDefinition : ses deux
    /// enfants occupaient la même cellule et ne se croisaient que par la grâce de leurs
    /// alignements. WPF ne rogne ni n'avertit dans ce cas. Et `TextTrimming` ne s'arme
    /// jamais dans un empilement horizontal, où la largeur disponible est infinie : le
    /// libellé débordait sous la durée au lieu de s'ellipser.
    ///
    /// Mesuré dans le pire cas réel : le libellé d'état le plus long que le code produise
    /// (`BeginEdit`), allongé du compteur de secondes de `SetWorkingStage`.
    /// </summary>
    [Fact]
    public void LeBandeauNeDebordeNiNeChevauche()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null, "Un texte de bulle.");
            bubble.Show();

            var status = (TextBlock)bubble.FindName("StatusText");
            var duration = (TextBlock)bubble.FindName("DurationText");
            var root = (FrameworkElement)bubble.FindName("Root");

            status.Text = "MODIFICATION — ÉCHAP POUR ANNULER 12 s";
            duration.Text = "12,4 s";
            bubble.UpdateLayout();

            double Right(FrameworkElement e) =>
                e.TransformToAncestor(root).Transform(new System.Windows.Point(0, 0)).X + e.ActualWidth;
            double Left(FrameworkElement e) =>
                e.TransformToAncestor(root).Transform(new System.Windows.Point(0, 0)).X;

            Assert.True(Right(duration) <= root.ActualWidth + 0.5,
                $"La durée déborde : {Right(duration):0.#} pour {root.ActualWidth:0.#}.");
            Assert.True(Right(status) <= Left(duration) + 0.5,
                $"Le libellé chevauche la durée : {Right(status):0.#} > {Left(duration):0.#}.");

            bubble.Close();
        });
    }

    /// <summary>§7.16.5 : la bulle DÉDIÉE à la puissance se construit et s'affiche. Même
    /// raison d'être que les autres tests de ce fichier — son XAML n'est parsé qu'au
    /// premier `Ctrl + molette`, donc une clé de style absente ne se verrait qu'en usage
    /// réel. Elle est aussi la seule fenêtre du projet à ne rien attendre de personne :
    /// instance partagée, créée à la demande, refermée à l'arrêt.</summary>
    [Fact]
    public void LaBulleDePuissanceSAfficheEtPorteSonCran()
    {
        RunOnStaThread(() =>
        {
            PowerHudWindow.Display(AiPower.Rung(4));

            var hud = PowerHudWindow.Current;
            Assert.NotNull(hud);
            hud!.UpdateLayout();

            var meter = (PowerMeter)hud.FindName("Meter");
            var value = (TextBlock)hud.FindName("ValueText");
            var caption = (TextBlock)hud.FindName("LabelText");

            Assert.Equal(4, meter.Level);
            Assert.Equal($"4/{AiPower.MaxLevel}", value.Text);
            Assert.Contains(AiPower.Rung(4).ShortLabel, caption.Text);
            Assert.True(hud.ActualWidth > 0, "La bulle de puissance n'a aucune largeur mesurée.");
            // §7.16.5 : elle DOIT répondre à la souris — c'est ce qui permet au survol de
            // la retenir à l'écran une fois Ctrl+Alt relâché. La première version portait
            // `IsHitTestVisible="False"` pour qu'elle n'avale pas l'encoche suivante ; le
            // correctif n'a pas été de la rendre inerte mais de lui apprendre le geste
            // (`OnWheel`), et cette assertion épingle le renversement.
            Assert.True(hud.IsHitTestVisible);

            PowerHudWindow.CloseShared();
        });
    }

    /// <summary>
    /// §7.9.4 (v1.8) — TOUTE la carte déplace la bulle, texte compris.
    ///
    /// Le texte ne retient que le DOUBLE-clic (édition). Un appui simple ne doit surtout
    /// pas être consommé : c'est en remontant jusqu'à `Root` qu'il arme le déplacement.
    /// La bascule tient dans un `if (e.ClickCount &lt; 2) return;` — la marquer par erreur
    /// rendrait le texte inerte au déplacement, c'est-à-dire un trou au milieu de la carte
    /// que rien à l'écran n'annoncerait.
    /// </summary>
    [Fact]
    public void LAppuiSimpleSurLeTexteRemonteJusquALaCarte()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null, "Bonjour, ceci est un texte de test.");
            bubble.Show();
            bubble.UpdateLayout();

            // `ClickCount` vaut 1 sur un événement construit ainsi : c'est le cas de
            // l'appui simple. Le cas du double-clic ne se synthétise pas — le compteur
            // est posé par le gestionnaire d'entrée de WPF — et se vérifie à la main.
            var note = (System.Windows.Controls.TextBlock)bubble.FindName("NoteText");
            var press = new System.Windows.Input.MouseButtonEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent,
                Source = note,
            };
            note.RaiseEvent(press);

            Assert.False(press.Handled,
                "Le texte consomme l'appui simple : il devient un trou inerte au milieu " +
                "d'une carte déplaçable, que rien à l'écran n'annonce.");
            bubble.Close();
        });
    }

    /// <summary>
    /// §7.9.3 (v1.8) — le creux de survol sous le texte est la SEULE chose qui annonce le
    /// double-clic. Au repos il doit être totalement transparent : un creux permanent se
    /// lirait comme un champ de saisie, sur une fenêtre qui ne prend jamais le focus.
    /// </summary>
    [Fact]
    public void LeCreuxDeSurvolEstInvisibleAuRepos()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null, "Bonjour.");
            bubble.Show();
            bubble.UpdateLayout();

            var well = (FrameworkElement)bubble.FindName("TextHover");
            Assert.Equal(0.0, well.Opacity);
            Assert.False(well.IsHitTestVisible,
                "Le creux intercepterait les gestes destinés au texte et à la carte.");

            bubble.Close();
        });
    }

    /// <summary>
    /// Le curseur est la seule chose qui dise ce qui est saisissable. WPF le résout en
    /// faisant REMONTER `QueryCursor` depuis l'élément survolé : poser `SizeAll` sur la
    /// surface le donne donc à tout ce qu'elle contient, boutons compris, qui
    /// s'annonceraient comme des prises. Chaque exception doit être redéclarée, et rien
    /// ne le rappelle au moment d'ajouter un contrôle.
    /// </summary>
    [Fact]
    public void LeCurseurAnnonceCeQuiEstSaisissable()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null, "Bonjour.");
            bubble.Show();
            bubble.UpdateLayout();

            var root = (FrameworkElement)bubble.FindName("Root");
            var actions = (FrameworkElement)bubble.FindName("ActionsRow");
            var note = (FrameworkElement)bubble.FindName("NoteText");
            var editor = (FrameworkElement)bubble.FindName("NoteEditor");

            Assert.Equal(System.Windows.Input.Cursors.SizeAll, root.Cursor);
            Assert.Equal(System.Windows.Input.Cursors.Arrow, actions.Cursor);
            Assert.Equal(System.Windows.Input.Cursors.IBeam, editor.Cursor);

            // Le texte ne réclame PLUS de curseur propre : il se déplace comme le reste
            // de la carte, donc il hérite du `SizeAll`. Lui rendre un `Hand` annoncerait
            // un clic simple qui ne fait plus rien.
            Assert.Null(note.Cursor);

            bubble.Close();
        });
    }

    /// <summary>
    /// §7.9.7 (v1.8) — au repos, une bulle ne montre que ce qu'elle porte. Demande
    /// utilisateur du 28/07 : cinq boutons par bulle, jusqu'à cinq bulles, tout le temps
    /// à l'écran. Ce test vaut surtout pour l'état INITIAL : la révélation au survol se
    /// vérifie à la souris, mais une carte qui naîtrait déjà dépliée annulerait
    /// silencieusement toute la fonctionnalité.
    /// </summary>
    [Fact]
    public void UneBulleNaitAvecSesActionsRepliees()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null, "Bonjour, ceci est une dictée locale.");
            bubble.Show();
            bubble.UpdateLayout();

            var row = (FrameworkElement)bubble.FindName("ActionsRow");
            Assert.Equal(Visibility.Collapsed, row.Visibility);

            // Le texte, lui, reste lisible : c'est la charge visuelle qu'on retire, pas
            // le contenu. Une bulle repliée qui n'affiche plus rien serait un régression.
            var scroll = (System.Windows.Controls.ScrollViewer)bubble.FindName("NoteScroll");
            Assert.True(scroll.ActualHeight > 0, "Le texte a disparu avec les actions.");

            bubble.Close();
        });
    }

    [Fact]
    public void LeBandeauDeStatutEstDansSonEtatInitial()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null, "Texte.");
            bubble.Show();
            bubble.UpdateLayout();

            var status = (System.Windows.Controls.TextBlock)bubble.FindName("StatusText");
            Assert.Equal("TRANSCRIPTION PRÊTE", status.Text);
            bubble.Close();
        });
    }

    /// <summary>
    /// §9.4 / §7.10.4 (audit des Paramètres, constat C-1) — l'« Opacité du matériau »
    /// promettait le badge ET les bulles, mais seul le badge la poussait : une bulle restait
    /// au défaut 0,72 de la propriété. Elle suit désormais le même réglage, au même clamp bas
    /// à 0,60 que le badge, à la création puis à chaud.
    /// </summary>
    [Theory]
    [InlineData(1.0, 1.0)]
    [InlineData(0.45, 0.60)]   // sous la borne basse de l'UI → ramené à 0,60 comme le badge
    public void LOpaciteDuMateriauAtteintLaBulle(double setting, double expected)
    {
        RunOnStaThread(() =>
        {
            var log = TestLog.Create();
            var settings = new SettingsService(log);
            settings.Load();
            settings.Current.Badge.Opacity = setting;   // en mémoire seulement : rien n'est écrit

            var bubble = new NoteBubbleWindow(log, settings, new TextInjector(log), null, null, null, "Texte.");
            bubble.Show();
            bubble.UpdateLayout();

            var root = (GlassSurface)bubble.FindName("Root");
            Assert.Equal(expected, root.MaterialOpacity, 3);

            settings.Current.Badge.Opacity = 0.80;
            bubble.RefreshAppearance();
            Assert.Equal(0.80, root.MaterialOpacity, 3);

            bubble.Close();
        });
    }
}
