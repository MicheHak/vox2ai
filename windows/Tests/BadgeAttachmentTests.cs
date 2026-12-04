// Tests/BadgeAttachmentTests.cs — la pièce jointe image SUR LA PASTILLE (§7.13.9).
//
// Ces tests remplacent ceux de `AttachmentPreviewWindow`, supprimée le 01/09/2026
// (Annexe D 166) : la fenêtre d'aperçu était créée, placée et journalisée — et jamais
// vue, parce que pendant qu'on dicte l'œil ne quitte pas la pastille. La surface a
// changé, les règles non, et ce sont elles qu'on garde sous test :
//
//   • en « avertissement », AUCUN pixel de l'image n'est affiché (décision gelée 11) ;
//   • en « grisée », RIEN n'est joint tant que le clic n'est pas venu (décision gelée 8) ;
//   • la croix retire l'image ET replie l'emplacement — l'affordance disparaît quand
//     elle cesse d'agir (décision gelée 10) ;
//   • une pastille au repos ne promet rien : emplacement replié, rien de joint.
//
// Un badge RÉEL, sur un thread STA, thème chargé : une clé de style inexistante ou un
// gestionnaire mal nommé ne se voit ni à la compilation, ni au démarrage.
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Même collection que les autres fenêtres : une seule <see cref="Application"/>
/// par AppDomain, et xUnit paralléliserait les classes.</summary>
[Collection("WPF")]
public class BadgeAttachmentTests
{
    private static void RunOnStaThread(Action action)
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

    /// <summary>Les vraies dépendances, aucune ressource lourde : le moteur n'est pas
    /// chargé, le micro n'est pas ouvert, rien n'est écrit sur disque.</summary>
    private static BadgeWindow NewBadge()
    {
        var log = TestLog.Create();
        var settings = new SettingsService(log);
        var devices = new AudioDeviceManager(log);
        var capture = new AudioCapture(log);
        var state = new StateMachine(log);
        var engine = new SpeechEngine(log);
        var injector = new TextInjector(log);
        var history = new HistoryService(log, settings);
        var session = new TranscriptionSession(
            log, state, capture, devices, engine, settings, injector, history);
        return new BadgeWindow(log, settings, state, capture, session);
    }

    /// <summary>Une vignette minuscule mais RÉELLE : `Thumb.Source` doit pouvoir être
    /// comparée à quelque chose, et un `null` passerait tous les tests par accident.</summary>
    private static BitmapSource Thumbnail()
    {
        var image = BitmapSource.Create(
            2, 2, 96, 96, System.Windows.Media.PixelFormats.Bgr24, null,
            new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0 }, 6);
        image.Freeze();
        return image;
    }

    private static void Click(ButtonBase button)
        => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public void UnePastilleAuReposNePromettRien()
    {
        RunOnStaThread(() =>
        {
            var badge = NewBadge();
            try
            {
                Assert.Equal(Visibility.Collapsed, badge.AttachmentSlot.Visibility);
                Assert.False(badge.IsAttachmentAttached);
                Assert.Null(badge.Thumb.Source);
            }
            finally { badge.Close(); }
        });
    }

    [Fact]
    public void LEtatAvertissementNAfficheAucunPixelDeLImage()
    {
        RunOnStaThread(() =>
        {
            var badge = NewBadge();
            try
            {
                // On FOURNIT une vignette, exprès : l'état « avertissement » doit la
                // refuser de lui-même (§7.13.9, étape 7), pas compter sur l'appelant.
                badge.ShowAttachment(Thumbnail(), AttachmentPreviewMode.Warning,
                    "Images non prises en charge par ce prestataire — la question partira seule.");

                Assert.Equal(Visibility.Visible, badge.AttachmentSlot.Visibility);
                Assert.Equal(Visibility.Collapsed, badge.ThumbFrame.Visibility);
                Assert.Null(badge.Thumb.Source);
                Assert.Equal(Visibility.Visible, badge.AttachmentWarning.Visibility);
                Assert.False(badge.IsAttachmentAttached);

                // Défaut vu à la passe de finition du 01/09/2026 : « Joindre » s'affichait
                // sur un avertissement, où il n'y a RIEN à joindre. Ni l'un ni l'autre.
                Assert.Equal(Visibility.Collapsed, badge.AttachButton.Visibility);
                Assert.Equal(Visibility.Collapsed, badge.RemoveButton.Visibility);
            }
            finally { badge.Close(); }
        });
    }

    [Fact]
    public void LEtatGriseNeJointRienSansLeClicSurJoindre()
    {
        RunOnStaThread(() =>
        {
            var badge = NewBadge();
            try
            {
                badge.ShowAttachment(Thumbnail(), AttachmentPreviewMode.Greyed, warning: null);

                // Décision gelée 8 : rien ne part tant que le clic n'est pas venu.
                Assert.False(badge.IsAttachmentAttached);
                Assert.Equal(Visibility.Visible, badge.AttachButton.Visibility);
                Assert.Equal(Visibility.Collapsed, badge.RemoveButton.Visibility);
                Assert.Equal(AttachmentPreview.DimmedOpacity, badge.ThumbFrame.Opacity, 3);

                Click(badge.AttachButton);

                Assert.True(badge.IsAttachmentAttached);
                Assert.Equal(Visibility.Collapsed, badge.AttachButton.Visibility);
                Assert.Equal(Visibility.Visible, badge.RemoveButton.Visibility);
                Assert.Equal(1.0, badge.ThumbFrame.Opacity, 3);
            }
            finally { badge.Close(); }
        });
    }

    [Fact]
    public void LaCroixRetireLImageEtReplieLEmplacement()
    {
        RunOnStaThread(() =>
        {
            var badge = NewBadge();
            try
            {
                badge.ShowAttachment(Thumbnail(), AttachmentPreviewMode.Attached, warning: null);
                Assert.True(badge.IsAttachmentAttached);
                Assert.NotNull(badge.Thumb.Source);

                Click(badge.RemoveButton);

                // L'affordance disparaît exactement quand elle cesse d'agir (décision 10).
                Assert.False(badge.IsAttachmentAttached);
                Assert.Equal(Visibility.Collapsed, badge.AttachmentSlot.Visibility);
                Assert.Null(badge.Thumb.Source);
            }
            finally { badge.Close(); }
        });
    }

    [Fact]
    public void ClearAttachmentRemetLaPastilleAuRepos()
    {
        RunOnStaThread(() =>
        {
            var badge = NewBadge();
            try
            {
                badge.ShowAttachment(Thumbnail(), AttachmentPreviewMode.Attached, warning: null);
                Assert.True(badge.IsAttachmentAttached);

                // Idempotent : appelé en fin de dictée, puis de nouveau par le `finally`
                // du parcours (Échap, silence initial, échec micro).
                badge.ClearAttachment();
                badge.ClearAttachment();

                Assert.False(badge.IsAttachmentAttached);
                Assert.Equal(Visibility.Collapsed, badge.AttachmentSlot.Visibility);
                Assert.Equal(Visibility.Collapsed, badge.AttachmentWarning.Visibility);
                Assert.Null(badge.Thumb.Source);
            }
            finally { badge.Close(); }
        });
    }
}
