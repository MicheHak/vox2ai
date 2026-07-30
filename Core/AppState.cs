// Core/AppState.cs — machine à états (§4.3)
using VoxLocal.Services;

namespace VoxLocal.Core;

public enum AppState
{
    Loading,     // chargement du modèle au démarrage
    Idle,        // au repos, micro fermé
    Listening,   // capture active, VAD n'a pas encore détecté de parole
    Speaking,    // parole détectée, décodages partiels en cours
    Processing,  // décodage final en cours
    Injecting,   // insertion du texte
    Error        // erreur affichée 3 s puis retour à Idle
}

public sealed class AppStateChangedEventArgs : EventArgs
{
    public AppStateChangedEventArgs(AppState from, AppState to, string reason)
    {
        From = from;
        To = to;
        Reason = reason;
    }

    public AppState From { get; }
    public AppState To { get; }
    public string Reason { get; }
}

/// <summary>
/// Machine à états (§4.3). Les transitions sont sérialisées par un verrou et
/// StateChanged est levé dans l'ordre des transitions, sur le thread appelant,
/// SOUS ce verrou (_gate) — et TryTransition est parfois appelé depuis le fil
/// audio sous _vadGate (chaîne OnSamples → lock(_vadGate) → DrainClosedSegmentsLocked
/// → TryTransition). Tout abonné qui travaille en synchrone (winmm, I/O, un second
/// verrou) bloque donc le fil audio et est un interblocage EN PUISSANCE : chaque
/// abonné DOIT marshaler via Dispatcher.BeginInvoke (retour sonore §7.8 compris —
/// C6, Annexe D 149).
/// </summary>
public sealed class StateMachine : IDisposable
{
    // Transitions autorisées (§4.3). « * → Error » est traité à part : toujours permis.
    private static readonly Dictionary<AppState, AppState[]> Allowed = new()
    {
        [AppState.Loading]    = new[] { AppState.Idle },
        // Idle → Loading : retéléchargement du modèle (§3.4), ajout v1.2
        [AppState.Idle]       = new[] { AppState.Listening, AppState.Loading },
        [AppState.Listening]  = new[] { AppState.Speaking, AppState.Idle },
        [AppState.Speaking]   = new[] { AppState.Speaking, AppState.Processing, AppState.Idle },
        [AppState.Processing] = new[] { AppState.Injecting, AppState.Idle },
        [AppState.Injecting]  = new[] { AppState.Idle },
        [AppState.Error]      = new[] { AppState.Idle },
    };

    private readonly object _gate = new();
    private readonly Logger _log;
    private System.Threading.Timer? _errorTimer;

    public StateMachine(Logger log)
    {
        _log = log;
    }

    public AppState State { get; private set; } = AppState.Loading;

    public event EventHandler<AppStateChangedEventArgs>? StateChanged;

    public bool TryTransition(AppState to, string reason = "")
    {
        lock (_gate)
        {
            if (to != AppState.Error && !Allowed[State].Contains(to))
            {
                _log.Warn($"Transition refusée : {State} → {to}" + (reason.Length > 0 ? $" ({reason})" : ""));
                return false;
            }

            var from = State;
            State = to;

            _errorTimer?.Dispose();
            _errorTimer = null;
            if (to == AppState.Error)
            {
                // Error → Idle après 3 secondes (§4.3)
                _errorTimer = new System.Threading.Timer(
                    _ => TryTransition(AppState.Idle, "retour automatique après erreur (3 s)"),
                    null, TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
            }

            _log.Info($"État : {from} → {to}" + (reason.Length > 0 ? $" ({reason})" : ""));
            // C6 (Annexe D 149) : levé ICI, encore sous _gate, et l'appelant peut tenir
            // _vadGate — d'où l'interdiction de tout abonné synchrone (voir en-tête de classe).
            StateChanged?.Invoke(this, new AppStateChangedEventArgs(from, to, reason));
            return true;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _errorTimer?.Dispose();
            _errorTimer = null;
        }
    }
}
