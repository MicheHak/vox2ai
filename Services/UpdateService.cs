// Services/UpdateService.cs — mises à jour automatiques du logiciel (§12.5, Phase 2).
// Enveloppe Velopack. Politique : au démarrage, vérifier + télécharger en arrière-plan ;
// appliquer À LA FERMETURE sans redémarrage forcé (l'utilisateur n'est jamais interrompu
// en pleine dictée). Ne fonctionne que sur une application réellement installée par
// Velopack (IsInstalled) : sur un build de développement ou installé par Inno Setup, no-op.
using Velopack;

namespace VoxLocal.Services;

public sealed class UpdateService
{
    private readonly Logger _log;
    private readonly string _feed;
    private UpdateManager? _mgr;
    private UpdateInfo? _pending;

    public UpdateService(Logger log, string feedUrl)
    {
        _log = log;
        _feed = feedUrl;
    }

    /// <summary>Levé (sur un thread de fond) quand une mise à jour est téléchargée et prête.</summary>
    public event Action? UpdateDownloaded;

    public bool HasPendingUpdate => _pending is not null;

    /// <summary>
    /// Vérifie puis télécharge une éventuelle mise à jour, en arrière-plan.
    /// Ne lève jamais : une mise à jour ne doit pas empêcher l'application de tourner (§13).
    /// </summary>
    public async Task CheckAndDownloadAsync()
    {
        try
        {
            _mgr = new UpdateManager(_feed);
            if (!_mgr.IsInstalled)
            {
                _log.Info("Mises à jour : application non installée par Velopack — vérification ignorée.");
                return;
            }

            var info = await _mgr.CheckForUpdatesAsync();
            if (info is null)
            {
                _log.Info("Mises à jour : aucune nouvelle version disponible.");
                return;
            }

            _log.Info($"Mises à jour : version {info.TargetFullRelease.Version} disponible — téléchargement…");
            await _mgr.DownloadUpdatesAsync(info);
            _pending = info;
            _log.Info("Mises à jour : nouvelle version téléchargée, sera installée à la fermeture.");
            UpdateDownloaded?.Invoke();
        }
        catch (Exception ex)
        {
            // §13 : ne jamais laisser une mise à jour bloquer l'application.
            _log.Warn($"Mises à jour indisponibles : {ex.Message}");
        }
    }

    /// <summary>
    /// Programme l'installation de la mise à jour téléchargée APRÈS la fermeture de
    /// l'application, sans la relancer (§12.5). À appeler juste avant l'arrêt.
    /// </summary>
    public void ApplyPendingOnExit()
    {
        if (_mgr is null || _pending is null) return;
        try
        {
            _mgr.WaitExitThenApplyUpdates(_pending.TargetFullRelease, silent: true, restart: false);
            _log.Info("Mises à jour : installation programmée à la fermeture.");
        }
        catch (Exception ex)
        {
            _log.Warn($"Mises à jour : installation impossible : {ex.Message}");
        }
    }
}
