// Services/UpdateService.cs — mises à jour automatiques du logiciel (§12.5, Phase 2).
// Politique : au démarrage, vérifier seulement ; proposer le téléchargement quand l'app
// est au repos, puis afficher sa progression. « Plus tard » ne touche à rien ; une mise à
// jour acceptée est appliquée après un démontage propre et relance l'application. Ne
// fonctionne que sur une application réellement installée par Velopack
// (IsInstalled) : sur un build de développement ou installé par Inno Setup, no-op.
//
// Révision « audit Astra » (11/09/2026, AST-13) — deux changements, aucun réseau en plus :
//   1. le flux est REÇU (UpdateFeedResolution + fabrique injectable), il n'est plus
//      fabriqué à partir d'une constante du code ; un faux flux rend la vérification
//      éprouvable sans réseau ;
//   2. l'issue de la dernière vérification devient un ÉTAT OBSERVABLE (date, issue,
//      version prête) au lieu d'une simple ligne de journal — c'est ce qui manquait
//      depuis juillet pour que l'utilisateur sache qu'il ne se met plus à jour.
// Le fail-open du §13 est inchangé et reste strict : cette classe ne bloque jamais la
// dictée et n'ouvre elle-même aucune fenêtre.
namespace VoxLocal.Services;

public sealed class UpdateService
{
    private readonly Logger _log;
    private readonly UpdateFeedResolution _feed;
    private readonly Func<UpdateFeedConfiguration, IUpdateFeed> _factory;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();

    private IUpdateFeed? _used;
    private UpdateCandidate? _available;
    private UpdateCandidate? _pending;
    private bool _downloading;
    private UpdateCheckState _status = UpdateCheckState.Never;

    /// <param name="feed">Flux résolu pour ce build (<see cref="UpdateFeedResolver"/>) ;
    /// un refus de résolution n'est PAS une erreur ici : il devient un état.</param>
    /// <param name="feedFactory">Fabrique du flux — injectée par les tests, qui n'ont
    /// alors ni réseau ni Velopack. Par défaut : le vrai flux Velopack.</param>
    /// <param name="clock">Horloge, injectée pour rendre l'état déterministe en test.</param>
    public UpdateService(
        Logger log,
        UpdateFeedResolution feed,
        Func<UpdateFeedConfiguration, IUpdateFeed>? feedFactory = null,
        Func<DateTimeOffset>? clock = null)
    {
        _log = log;
        _feed = feed;
        _factory = feedFactory ?? (configuration => new VelopackUpdateFeed(configuration));
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    /// <summary>Levé (sur un thread de fond) quand une version est trouvée, avant tout
    /// téléchargement. L'application décide quand afficher la proposition (§12.5).</summary>
    public event Action<string>? UpdateAvailable;

    /// <summary>Levé (sur un thread de fond) quand une mise à jour est téléchargée et prête.</summary>
    public event Action? UpdateDownloaded;

    /// <summary>Levé (sur un thread de fond) à chaque changement d'état de vérification.</summary>
    public event Action<UpdateCheckState>? StatusChanged;

    public bool HasPendingUpdate
    {
        get { lock (_gate) return _pending is not null; }
    }

    public bool HasAvailableUpdate
    {
        get { lock (_gate) return _available is not null; }
    }

    /// <summary>État de vérification observable (§12.5 point 3).</summary>
    public UpdateCheckState Status
    {
        get { lock (_gate) return _status; }
    }

    /// <summary>Canal du flux retenu, ou <c>null</c> si aucun flux valide n'est configuré.</summary>
    public string? Channel => _feed.Configuration?.Channel;

    /// <summary>
    /// Vérifie la disponibilité d'une mise à jour, sans la télécharger.
    /// Ne lève jamais : une mise à jour ne doit pas empêcher l'application de tourner (§13).
    /// </summary>
    public async Task CheckForUpdateAsync()
    {
        var configuration = _feed.Configuration;
        if (configuration is null)
        {
            // Point 1 du §12.5 révisé : une adresse invalide ne contacte RIEN et se voit.
            _log.Warn($"Mises à jour : flux non configuré — {_feed.Refusal}");
            Publish(new UpdateCheckState(UpdateCheckOutcome.NotConfigured, _clock(), null));
            return;
        }

        UpdateCandidate? candidate = null;
        try
        {
            var feed = _factory(configuration);
            if (!feed.IsInstalled)
            {
                _log.Info("Mises à jour : application non installée par Velopack — vérification ignorée.");
                Publish(new UpdateCheckState(UpdateCheckOutcome.NotApplicable, _clock(), null));
                return;
            }

            candidate = await feed.CheckAsync();
            if (candidate is null)
            {
                _log.Info($"Mises à jour : aucune nouvelle version disponible (canal {configuration.Channel}).");
                Publish(new UpdateCheckState(UpdateCheckOutcome.UpToDate, _clock(), null));
                return;
            }

            lock (_gate)
            {
                _used = feed;
                _available = candidate;
            }

            _log.Info($"Mises à jour : version {candidate.Version} disponible — en attente du choix utilisateur.");
            Publish(new UpdateCheckState(UpdateCheckOutcome.UpdateAvailable, _clock(), candidate.Version));
            UpdateAvailable?.Invoke(candidate.Version);
        }
        catch (Exception ex)
        {
            // §13 : ne jamais laisser une mise à jour bloquer l'application. Depuis
            // l'audit, l'échec laisse aussi un ÉTAT — la panne muette de juillet (Annexe
            // D 141) tenait entièrement à ce qu'il n'y en avait pas.
            _log.Warn("Mises à jour indisponibles", ex);
            Publish(new UpdateCheckState(UpdateCheckOutcome.Unavailable, _clock(), null));
        }
    }

    /// <summary>
    /// Télécharge la version précédemment détectée. L'annulation rend la proposition à
    /// nouveau disponible ; toute autre erreur devient « paquet inutilisable ». Ne lève
    /// jamais vers l'interface (§12.5, §13).
    /// </summary>
    public async Task<UpdateDownloadOutcome> DownloadAvailableAsync(
        IProgress<int>? progress,
        CancellationToken cancellationToken = default)
    {
        IUpdateFeed? feed;
        UpdateCandidate? candidate;
        lock (_gate)
        {
            if (_downloading) return UpdateDownloadOutcome.AlreadyDownloading;
            feed = _used;
            candidate = _available;
            if (feed is null || candidate is null) return UpdateDownloadOutcome.NotAvailable;
            _downloading = true;
        }

        Publish(new UpdateCheckState(UpdateCheckOutcome.Downloading, _clock(), candidate.Version));
        _log.Info($"Mises à jour : téléchargement de la version {candidate.Version} demandé.");

        try
        {
            await feed.DownloadAsync(candidate, progress, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _log.Info("Mises à jour : téléchargement annulé par l'utilisateur.");
            Publish(new UpdateCheckState(UpdateCheckOutcome.UpdateAvailable, _clock(), candidate.Version));
            return UpdateDownloadOutcome.Canceled;
        }
        catch (Exception ex)
        {
            // Un paquet inutilisable n'est PAS un flux injoignable : l'utilisateur doit
            // pouvoir distinguer « je ne vois plus les mises à jour » de « la mise à
            // jour vue ne s'installe pas ». L'installation courante reste entière.
            _log.Warn("Mises à jour : paquet inutilisable", ex);
            Publish(new UpdateCheckState(UpdateCheckOutcome.PackageRejected, _clock(), candidate.Version));
            return UpdateDownloadOutcome.Failed;
        }
        finally
        {
            lock (_gate) _downloading = false;
        }

        lock (_gate)
        {
            _available = null;
            _pending = candidate;
        }

        _log.Info("Mises à jour : nouvelle version téléchargée, prête à être installée.");
        Publish(new UpdateCheckState(UpdateCheckOutcome.UpdateReady, _clock(), candidate.Version));
        UpdateDownloaded?.Invoke();
        return UpdateDownloadOutcome.Ready;
    }

    /// <summary>
    /// Programme l'installation de la mise à jour téléchargée APRÈS la fermeture de
    /// l'application. La relance est demandée après un accord explicite (§12.5).
    /// </summary>
    public void ApplyPendingOnExit(bool restart = false)
    {
        IUpdateFeed? feed;
        UpdateCandidate? candidate;
        lock (_gate)
        {
            feed = _used;
            candidate = _pending;
        }

        if (feed is null || candidate is null) return;
        try
        {
            feed.ApplyOnExit(candidate, restart);
            _log.Info(restart
                ? "Mises à jour : installation et redémarrage programmés à la fermeture."
                : "Mises à jour : installation programmée à la fermeture.");
        }
        catch (Exception ex)
        {
            _log.Warn("Mises à jour : installation impossible", ex);
        }
    }

    private void Publish(UpdateCheckState state)
    {
        lock (_gate) _status = state;
        StatusChanged?.Invoke(state);
    }
}

public enum UpdateDownloadOutcome
{
    Ready,
    Canceled,
    Failed,
    NotAvailable,
    AlreadyDownloading,
}
