// Test de fumée de la bulle de note (§7.9, §7.12).
//
// Pourquoi ce test existe : le XAML d'une bulle n'est parsé qu'à la PREMIÈRE dictée
// sans champ de saisie focalisé. Une clé de style inexistante ou un gestionnaire
// d'événement mal nommé ne se voit donc ni à la compilation ni au démarrage de
// l'application — seulement en usage réel, potentiellement des jours plus tard.
// Ce test construit et affiche réellement une bulle sur un thread STA.
using System.Windows;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Collection partagée avec SettingsWindowSmokeTests : une seule instance de
/// <see cref="Application"/> peut exister par AppDomain, et xUnit paralléliserait les
/// deux classes.</summary>
[Collection("WPF")]
public class NoteBubbleSmokeTests
{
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
        var log = new Logger();
        var settings = new SettingsService(log);
        settings.Load();
        return new NoteBubbleWindow(log, settings, new TextInjector(log), broker, ai, null, text);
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
            var log = new Logger();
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
            const string reponse =
                "Bonjour,\n\nJe vous remercie pour votre message. Le relevé a bien été " +
                "effectué et je vous transmets le devis correspondant en pièce jointe.\n\n" +
                "Je reste à votre disposition pour toute question.\n\nBien cordialement.";

            var bubble = NewBubble(null, null, reponse);
            bubble.Show();
            bubble.UpdateLayout();

            var note = (System.Windows.Controls.TextBlock)bubble.FindName("NoteText");
            Assert.Equal(reponse, note.Text);              // rien n'est coupé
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
    /// </summary>
    [Theory]
    [InlineData("Normal")]
    [InlineData("Grande")]   // le réglage de taille de texte (§9.4) aggravait le débordement
    public void AucuneActionNeDebordeDuVerreQuandAnnulerEstVisible(string textSize)
    {
        RunOnStaThread(() =>
        {
            var log = new Logger();
            var settings = new SettingsService(log);
            settings.Load();
            settings.Current.Badge.TextSize = textSize;   // en mémoire, jamais sauvegardé

            var bubble = new NoteBubbleWindow(log, settings, new TextInjector(log), null, null, null,
                                              "Un texte retouché par l'IA, assez long pour occuper la bulle.");
            bubble.Show();

            // PIRE cas de la barre d'actions : bulle retouchée (§7.12) sur une
            // installation où les actions sont configurées (§7.14) — cinq boutons plus
            // la fermeture. C'est exactement le débordement du piège n°6 du §7.12.5,
            // aggravé d'un bouton par le lot 19.
            foreach (var optional in new[] { "AiButton", "ActButton", "UndoButton" })
                ((System.Windows.Controls.Button)bubble.FindName(optional)).Visibility = Visibility.Visible;
            bubble.UpdateLayout();

            var root = (FrameworkElement)bubble.FindName("Root");
            foreach (var name in new[] { "AiButton", "ActButton", "UndoButton", "InsertButton", "CopyButton" })
            {
                var button = (System.Windows.Controls.Button)bubble.FindName(name);
                var origin = button.TransformToAncestor(root).Transform(new System.Windows.Point(0, 0));
                double right = origin.X + button.ActualWidth;
                Assert.True(right <= root.ActualWidth + 0.5,
                    $"[{textSize}] « {button.Content} » déborde : bord droit {right:0.#} " +
                    $"pour une surface de {root.ActualWidth:0.#}.");
            }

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
}
