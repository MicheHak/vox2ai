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
        RunOnStaThread(() =>
        {
            var longText = new string('a', 400);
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
