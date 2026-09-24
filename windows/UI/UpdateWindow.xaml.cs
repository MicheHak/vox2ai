// UI/UpdateWindow.xaml.cs — choix et progression d'une mise à jour (§12.5).
// La fenêtre ne vérifie pas le flux : elle ne voit qu'une version déjà détectée par
// UpdateService. Aucun téléchargement ne commence avant « Mettre à jour ».
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

// Même justification que ModelDownloadWindow : le CTS appartient à un téléchargement
// borné par la vie de ce dialogue et est toujours libéré dans RunAsync.
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "Le CTS est disposé dans RunAsync ; la fermeture pendant le téléchargement demande d'abord son annulation.")]
public partial class UpdateWindow : Window
{
    private readonly UpdateService _updates;
    private readonly Action _restartRequested;
    private CancellationTokenSource? _cts;
    private bool _running;
    private bool _closeAfterCancel;

    public UpdateWindow(UpdateService updates, string version, Action restartRequested)
    {
        _updates = updates;
        _restartRequested = restartRequested;
        InitializeComponent();
        VersionText.Text = Loc.F("Update_VersionDisponible_Format", version);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (WindowBackdrop.TryApply(this, WindowBackdrop.Kind.Transient))
            Root.Background = TryFindResource("Glass.Window.Scrim") as Brush;
    }

    private async void OnUpdateClick(object sender, RoutedEventArgs e) => await RunAsync();

    private async Task RunAsync()
    {
        if (_running) return;
        _running = true;
        _closeAfterCancel = false;
        _cts = new CancellationTokenSource();

        Progress.Visibility = Visibility.Visible;
        Progress.IsIndeterminate = false;
        Progress.Value = 0;
        StatusText.Visibility = Visibility.Visible;
        StatusText.Text = Loc.F("Update_Telechargement_Format", 0);
        LaterButton.Content = Loc.T("Update_Annuler_Bouton");
        UpdateButton.IsEnabled = false;

        try
        {
            var result = await _updates.DownloadAvailableAsync(
                new Progress<int>(value =>
                {
                    var borne = Math.Clamp(value, 0, 100);
                    Progress.Value = borne;
                    StatusText.Text = Loc.F("Update_Telechargement_Format", borne);
                }),
                _cts.Token);

            switch (result)
            {
                case UpdateDownloadOutcome.Ready:
                    Progress.Value = 100;
                    StatusText.Text = Loc.T("Update_Redemarrage");
                    _running = false;
                    _restartRequested();
                    return;

                case UpdateDownloadOutcome.Canceled:
                    if (_closeAfterCancel)
                    {
                        _running = false;
                        Close();
                    }
                    else ResetForRetry(Loc.T("Update_Annulee"));
                    return;

                case UpdateDownloadOutcome.Failed:
                    ResetForRetry(Loc.T("Update_Echec"));
                    return;

                default:
                    ResetForRetry(Loc.T("Update_Indisponible"));
                    return;
            }
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _running = false;
        }
    }

    private void ResetForRetry(string message)
    {
        Progress.Value = 0;
        StatusText.Text = message;
        LaterButton.Content = Loc.T("Update_PlusTard_Bouton");
        UpdateButton.Content = Loc.T("Update_Reessayer_Bouton");
        UpdateButton.IsEnabled = true;
    }

    private void OnLaterClick(object sender, RoutedEventArgs e)
    {
        if (!_running)
        {
            Close();
            return;
        }

        _closeAfterCancel = true;
        LaterButton.IsEnabled = false;
        _cts?.Cancel();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_running)
        {
            e.Cancel = true;
            _closeAfterCancel = true;
            LaterButton.IsEnabled = false;
            _cts?.Cancel();
        }
        base.OnClosing(e);
    }
}
