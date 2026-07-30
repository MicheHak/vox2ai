// UI/ModelDownloadWindow.xaml.cs — écran de premier lancement (§3.2, §3.4).
// Télécharge le modèle vocal quand il est absent (installeur léger). L'application
// (App.EnsureModelThenLoad) enchaîne sur le chargement du moteur si Succeeded vaut true.
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

// CA1001 (audit 29/07, H1 / lot L2) : dialogue à vie courte. _cts est disposé en fin
// de RunAsync (chemin linéaire, l.99). Le disposer aussi dans OnClosed risquerait un
// ObjectDisposedException sur le téléchargement encore en vol (le Token est capturé par
// DownloadAndInstallAsync). Faux positif structurel d'un Window, justifié.
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "_cts disposé en fin de RunAsync ; le disposer dans OnClosed risquerait un ObjectDisposedException sur le téléchargement en vol. Dialogue à vie courte.")]
public partial class ModelDownloadWindow : Window
{
    private readonly Logger _log;
    private readonly ModelDownloader _downloader;
    private CancellationTokenSource? _cts;
    private bool _running;

    /// <summary>Vrai si le modèle a été téléchargé, décompressé et validé (§3.5).</summary>
    public bool Succeeded { get; private set; }

    public ModelDownloadWindow(Logger log, ModelDownloader downloader)
    {
        _log = log;
        _downloader = downloader;
        InitializeComponent();
    }

    /// <summary>§7.10.7 : backdrop Acrylic (dialogue passager). Repli opaque si DWM
    /// refuse — Windows 10, RDP, transparence désactivée (règle 11.7).</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (WindowBackdrop.TryApply(this, WindowBackdrop.Kind.Transient))
            Root.Background = TryFindResource("Glass.Window.Scrim") as Brush;
    }

    // Le téléchargement démarre dès que la fenêtre est rendue (§3.4).
    protected override async void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        await RunAsync();
    }

    private async Task RunAsync()
    {
        if (_running) return;
        _running = true;
        _cts = new CancellationTokenSource();

        RetryButton.Visibility = Visibility.Collapsed;
        CloseButton.Visibility = Visibility.Collapsed;
        CancelButton.Visibility = Visibility.Visible;
        CancelButton.IsEnabled = true;
        Progress.IsIndeterminate = true;

        try
        {
            await _downloader.DownloadAndInstallAsync(
                new Progress<string>(s => StatusText.Text = s),
                new Progress<double>(p =>
                {
                    if (p < 0)
                    {
                        Progress.IsIndeterminate = true;
                    }
                    else
                    {
                        Progress.IsIndeterminate = false;
                        Progress.Value = p;
                    }
                }),
                _cts.Token);

            Succeeded = true;
            _running = false;
            Close();
            return;
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Téléchargement annulé.";
        }
        catch (Exception ex)
        {
            _log.Error("Échec du téléchargement du modèle au premier lancement", ex);
            // §13 (audit 29/07, S3) : libellé français fixe (un `HttpRequestException`
            // exposait l'URL) — détail au journal ci-dessus, filtré par S2 (§10.3).
            StatusText.Text = "Échec du téléchargement."
                + "\nVérifiez votre connexion Internet, puis réessayez.";
        }

        // Échec ou annulation : proposer Réessayer / Fermer (§3.4).
        Progress.IsIndeterminate = false;
        Progress.Value = 0;
        CancelButton.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = Visibility.Visible;
        CloseButton.Visibility = Visibility.Visible;
        _cts?.Dispose();
        _cts = null;
        _running = false;
    }

    private async void OnRetryClick(object sender, RoutedEventArgs e) => await RunAsync();

    private void OnCancelClick(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    // Fermeture (bouton Fermer ou croix) pendant un téléchargement = annulation.
    protected override void OnClosing(CancelEventArgs e)
    {
        _cts?.Cancel();
        base.OnClosing(e);
    }
}
