// Services/UpdateFeed.cs — le flux de mises à jour vu par l'application (§12.5, AST-13).
//
// Coupure introduite par l'audit Astra : UpdateService ne connaît plus Velopack, il
// connaît IUpdateFeed. C'est ce qui rend la vérification éprouvable SANS RÉSEAU (un faux
// flux suffit) et ce qui permet d'exposer un état exact dans les trois cas qui comptent —
// flux joignable, flux indisponible, paquet inutilisable.
//
// L'implémentation réelle (VelopackUpdateFeed, en bas) n'emploie que les API déjà
// utilisées avec la version ÉPINGLÉE du paquet (§12.5 point 6) : rien n'est extrapolé
// d'une version plus récente — ni délai, ni signature, ni rollback.
using Velopack;
using VoxLocal.Resources;

namespace VoxLocal.Services;

/// <summary>
/// Version proposée par le flux. <paramref name="Payload"/> transporte l'objet du
/// fournisseur (Velopack <c>UpdateInfo</c>) sans que l'application ait à le connaître.
/// </summary>
public sealed record UpdateCandidate(string Version, object? Payload);

/// <summary>Flux de mises à jour — injecté, jamais fabriqué par le service (§12.5).</summary>
public interface IUpdateFeed
{
    /// <summary>Faux sur un build de développement ou une installation non Velopack :
    /// la vérification est alors un no-op, comme avant l'audit.</summary>
    bool IsInstalled { get; }

    /// <summary>Interroge le flux. <c>null</c> = déjà à jour. Peut lever (flux injoignable).</summary>
    Task<UpdateCandidate?> CheckAsync();

    /// <summary>Télécharge le paquet. La progression va de 0 à 100 ; le jeton permet
    /// d'annuler depuis la fenêtre de mise à jour. Peut lever (paquet invalide, disque,
    /// réseau coupé).</summary>
    Task DownloadAsync(
        UpdateCandidate candidate,
        IProgress<int>? progress,
        CancellationToken cancellationToken);

    /// <summary>Programme l'installation APRÈS la fermeture. Le redémarrage n'est demandé
    /// que lorsque l'utilisateur vient de cliquer sur « Mettre à jour » (§12.5).</summary>
    void ApplyOnExit(UpdateCandidate candidate, bool restart);
}

/// <summary>Issue de la dernière vérification, telle qu'exposée dans les Paramètres.</summary>
public enum UpdateCheckOutcome
{
    /// <summary>Rien n'a encore été tenté depuis le lancement.</summary>
    NeverChecked,

    /// <summary>Aucun flux valide n'est configuré pour ce build : rien n'a été contacté.</summary>
    NotConfigured,

    /// <summary>Installation non gérée par Velopack (développement, installeur classique).</summary>
    NotApplicable,

    /// <summary>Flux joignable, aucune version plus récente.</summary>
    UpToDate,

    /// <summary>Version trouvée, en attente du choix de l'utilisateur.</summary>
    UpdateAvailable,

    /// <summary>Paquet en cours de téléchargement à la demande de l'utilisateur.</summary>
    Downloading,

    /// <summary>Version téléchargée, prête à s'installer à la fermeture.</summary>
    UpdateReady,

    /// <summary>Version annoncée mais paquet inutilisable — l'installation courante reste entière.</summary>
    PackageRejected,

    /// <summary>Flux injoignable : vérification impossible. Aucune conséquence sur la dictée.</summary>
    Unavailable,
}

/// <summary>
/// État de vérification observable (§12.5 point 3) : une information consultable, pas une
/// alerte à chaque démarrage hors ligne.
/// </summary>
public sealed record UpdateCheckState(
    UpdateCheckOutcome Outcome,
    DateTimeOffset? LastAttempt,
    string? ReadyVersion)
{
    /// <summary>État initial : aucune vérification tentée.</summary>
    public static readonly UpdateCheckState Never =
        new(UpdateCheckOutcome.NeverChecked, null, null);
}

/// <summary>
/// Mise en mots de l'état pour les Paramètres — fonction PURE, testée (§12.5 point 3).
/// Le ton est celui du §7.13.5 : un empêchement s'affiche, il n'alarme pas, et il dit
/// toujours que l'application, elle, fonctionne. Les phrases vivent dans le catalogue
/// (§18, Annexe D 204) ; <c>formats</c> ne règle que l'écriture de la date.
/// </summary>
public static class UpdateStatusPresenter
{
    /// <summary>Phrase d'état affichée sous « Vérifier les mises à jour au démarrage ».</summary>
    public static string Describe(UpdateCheckState state, IFormatProvider formats)
    {
        ArgumentNullException.ThrowIfNull(state);
        var when = When(state, formats);

        var version = state.ReadyVersion;

        return state.Outcome switch
        {
            UpdateCheckOutcome.NeverChecked => Loc.T("UpdateStatus_NeverChecked"),
            UpdateCheckOutcome.NotConfigured => Loc.T("UpdateStatus_NotConfigured"),
            UpdateCheckOutcome.NotApplicable => Loc.T("UpdateStatus_NotApplicable"),
            UpdateCheckOutcome.UpToDate => Compose(formats, Loc.T("UpdateStatus_UpToDate"), when),
            UpdateCheckOutcome.UpdateAvailable => Compose(formats, Loc.T("UpdateStatus_Available"), version),
            UpdateCheckOutcome.Downloading => Compose(formats, Loc.T("UpdateStatus_Downloading"), version),
            UpdateCheckOutcome.UpdateReady => Compose(formats, Loc.T("UpdateStatus_Ready"), version, when),
            UpdateCheckOutcome.PackageRejected => Compose(formats, Loc.T("UpdateStatus_PackageRejected"), version, when),
            UpdateCheckOutcome.Unavailable => Compose(formats, Loc.T("UpdateStatus_Unavailable"), when),
            _ => Loc.T("UpdateStatus_Unknown"),
        };
    }

    private static string Compose(IFormatProvider formats, string template, params object?[] arguments)
        => string.Format(formats, template, arguments);

    private static string When(UpdateCheckState state, IFormatProvider formats) =>
        state.LastAttempt is { } instant
            ? instant.ToLocalTime().ToString("g", formats)
            : Loc.T("UpdateStatus_UnknownDate");
}

/// <summary>Flux réel : enveloppe mince d'<see cref="UpdateManager"/> (§12.5).</summary>
internal sealed class VelopackUpdateFeed : IUpdateFeed
{
    private readonly UpdateManager _manager;

    public VelopackUpdateFeed(UpdateFeedConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _manager = new UpdateManager(configuration.FeedUrl);
    }

    public bool IsInstalled => _manager.IsInstalled;

    public async Task<UpdateCandidate?> CheckAsync()
    {
        var info = await _manager.CheckForUpdatesAsync();
        return info is null
            ? null
            : new UpdateCandidate(info.TargetFullRelease.Version.ToString(), info);
    }

    public Task DownloadAsync(
        UpdateCandidate candidate,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return _manager.DownloadUpdatesAsync(
            (UpdateInfo)candidate.Payload!,
            value => progress?.Report(value),
            cancellationToken);
    }

    public void ApplyOnExit(UpdateCandidate candidate, bool restart)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        _manager.WaitExitThenApplyUpdates(
            ((UpdateInfo)candidate.Payload!).TargetFullRelease, silent: true, restart: restart);
    }
}
