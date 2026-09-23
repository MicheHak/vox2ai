// Core/HotkeyManager.cs — RegisterHotKey sur fenêtre message-only (§6.2),
// debounce 250 ms (§6.3), gestion des conflits avec restauration (§6.4),
// N raccourcis identifiés (§6.7, lot 18).
using System.Windows.Interop;
using VoxLocal.Native;
using VoxLocal.Resources;
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>Ce qu'un <c>WM_POWERBROADCAST</c> veut dire pour l'application (§5.1.8).</summary>
public enum PowerTransition
{
    /// <summary>Événement d'alimentation sans effet ici (batterie faible, changement de source…).</summary>
    Ignored,
    /// <summary>Suspension imminente : une dictée en cours doit être ANNULÉE (§5.1.8, point 4).</summary>
    Suspending,
    /// <summary>Reprise : réénumérer les périphériques après 2 s (§5.1.8, point 1).</summary>
    Resumed,
}

/// <summary>
/// Raccourcis globaux en mode bascule. Les WM_HOTKEY sont captés par un
/// HwndSourceHook attaché à une fenêtre message-only créée au démarrage — jamais à
/// BadgeWindow, qui peut être masquée (§6.2). À créer sur le thread UI (le hook est
/// servi par la boucle de messages WPF) ; HotkeyPressed est donc levé sur le thread UI.
///
/// §6.7 : depuis le lot 18 le composant tient PLUSIEURS raccourcis, chacun avec son
/// identifiant. Toutes les règles du §6 valent par raccourci — MOD_NOREPEAT, debounce
/// et restauration sur conflit sont propres à un identifiant, jamais partagés.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    /// <summary>Dictée (§6.1).</summary>
    public const int DictationId = Win32.HOTKEY_ID;

    /// <summary>Retouche de la sélection (§7.13).</summary>
    public const int SelectionRewriteId = Win32.HOTKEY_ID_SELECTION;

    /// <summary>Dictée continue — armement/désarmement (§7.19.2).</summary>
    public const int ContinuousId = Win32.HOTKEY_ID_CONTINUOUS;

    /// <summary>Un raccourci vivant. Le compteur de debounce est PAR raccourci
    /// (§6.7) : un compteur global rendrait le second muet pendant 250 ms après un
    /// appui sur le premier, c'est-à-dire quand on enchaîne les deux.</summary>
    private sealed class Registration
    {
        public uint Modifiers;
        public uint VirtualKey;
        public long LastTicks;
    }

    private readonly Logger _log;
    private readonly HwndSource _source;
    private readonly Dictionary<int, Registration> _hotkeys = new();

    /// <summary>§7.13.9 : ce que l'écouteur de presse-papiers mémorise — le couple
    /// (séquence, tick) du dernier <c>WM_CLIPBOARDUPDATE</c>, et rien d'autre.
    /// Vivant ici parce que la fenêtre message-only est le seul HWND « système » de
    /// l'application, comme pour Échap, la molette et la veille.</summary>
    internal ClipboardSequenceWatch ClipboardWatch { get; } = new();

    /// <summary>L'échec d'inscription se journalise UNE fois (§7.13.9) : le réglage
    /// peut basculer dix fois dans une session, le journal n'a pas à le répéter.</summary>
    private bool _clipboardWatchFailureLogged;

    public HotkeyManager(Logger log)
    {
        _log = log;
        var parameters = new HwndSourceParameters("VoxLocal.MessageWindow")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = 0,
            ParentWindow = Win32.HWND_MESSAGE,
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    /// <summary>Handle de la fenêtre message-only — réutilisé par EscapeHook (lot 12,
    /// PostMessage §6.6) et PowerMonitor (lot 12, RegisterSuspendResumeNotification §5.1.8).</summary>
    public IntPtr Handle => _source.Handle;

    /// <summary>Appui accepté (après debounce), sur le thread UI. Le paramètre est
    /// l'identifiant du raccourci (<see cref="DictationId"/>, <see cref="SelectionRewriteId"/>).</summary>
    public event Action<int>? HotkeyPressed;

    /// <summary>Échap capté par EscapeHook pendant une dictée (§6.6), sur le thread UI.</summary>
    public event EventHandler? EscapePressed;

    /// <summary>Ctrl+Alt+molette capté par <see cref="WheelHook"/> (§7.16.4), sur le thread
    /// UI. Le paramètre est le delta signé — 120 par encoche d'une souris à crans, moins
    /// sur un pavé tactile de précision.</summary>
    public event Action<int>? WheelNotched;

    /// <summary>Double-appui sur Ctrl capté par <see cref="CtrlTapHook"/> (§7.17.1), sur le
    /// thread UI. Passe par cette fenêtre message-only comme les trois autres signaux de
    /// hook : c'est le seul HWND « système » de l'application.</summary>
    public event Action? CtrlTapped;

    /// <summary>Reprise du système après veille (§5.1.8), sur le thread UI.</summary>
    public event EventHandler? SystemResumed;

    /// <summary>Suspension imminente (§5.1.8, correction v1.3), sur le thread UI. L'abonné
    /// doit ANNULER une dictée en cours : en veille l'audio ne coule plus, donc aucun délai
    /// de session ne peut expirer, et un `RequestStop` collerait le fragment d'avant-veille
    /// dans la fenêtre au premier plan au réveil (Annexe D 154).</summary>
    public event EventHandler? SystemSuspending;

    /// <summary>Fonction PURE : ce que vaut le <c>wParam</c> d'un <c>WM_POWERBROADCAST</c>.
    /// Isolée et testée parce que c'est elle qui décide qu'une dictée est JETÉE (§5.1.8).</summary>
    public static PowerTransition ClassifyPowerEvent(long wParam) => wParam switch
    {
        Win32.PBT_APMSUSPEND => PowerTransition.Suspending,
        Win32.PBT_APMRESUMEAUTOMATIC or Win32.PBT_APMRESUMESUSPEND => PowerTransition.Resumed,
        _ => PowerTransition.Ignored,
    };

    public bool IsRegistered(int id) => _hotkeys.ContainsKey(id);

    /// <summary>
    /// Enregistre la combinaison pour un identifiant donné (MOD_NOREPEAT ajouté
    /// d'office, §6.2). En cas de conflit, l'ancien raccourci DE CET IDENTIFIANT est
    /// restauré immédiatement (§6.4) et error contient le message à afficher —
    /// jamais d'échec silencieux. Les autres raccourcis ne sont jamais touchés.
    /// </summary>
    public bool TryRegister(int id, uint modifiers, uint virtualKey, out string? error)
    {
        error = null;

        // §6.7 : conflit INTERNE détecté AVANT l'appel. RegisterHotKey échouerait de
        // lui-même, mais avec le message du §6.4 — « déjà utilisée par une autre
        // application » — qui enverrait l'utilisateur chercher un coupable inexistant.
        foreach (var (otherId, other) in _hotkeys)
        {
            if (otherId == id) continue;
            if (other.Modifiers == modifiers && other.VirtualKey == virtualKey)
            {
                error = Loc.F("Hotkey_ConflitInterne_Format", Loc.T(CleDuNom(otherId)));
                _log.Warn($"Raccourci refusé ({NomPourLeJournal(id)}) : combinaison déjà prise par {NomPourLeJournal(otherId)}.");
                return false;
            }
        }

        _hotkeys.TryGetValue(id, out var previous);
        if (previous is not null)
        {
            Win32.UnregisterHotKey(Handle, id);
            _hotkeys.Remove(id);
        }

        if (Win32.RegisterHotKey(Handle, id, modifiers | Win32.MOD_NOREPEAT, virtualKey))
        {
            _hotkeys[id] = new Registration { Modifiers = modifiers, VirtualKey = virtualKey };
            _log.Info($"Raccourci enregistré ({NomPourLeJournal(id)}) : modificateurs=0x{modifiers:X}, vk=0x{virtualKey:X}");
            return true;
        }

        error = Loc.T("Hotkey_DejaPris");
        _log.Warn($"RegisterHotKey refusé ({NomPourLeJournal(id)}) : modificateurs=0x{modifiers:X}, vk=0x{virtualKey:X}");

        // §6.4 : restaurer immédiatement le raccourci précédent
        if (previous is not null &&
            Win32.RegisterHotKey(Handle, id, previous.Modifiers | Win32.MOD_NOREPEAT, previous.VirtualKey))
        {
            previous.LastTicks = 0;
            _hotkeys[id] = previous;
            _log.Info($"Raccourci précédent restauré ({NomPourLeJournal(id)}).");
        }
        return false;
    }

    /// <summary>§6.7 : une fonctionnalité désactivée ne garde pas son raccourci
    /// « enregistré mais ignoré » — la combinaison doit redevenir disponible pour les
    /// autres applications (§7.13.1, retour exact au comportement d'avant le lot).</summary>
    public void Unregister(int id)
    {
        if (!_hotkeys.Remove(id)) return;
        Win32.UnregisterHotKey(Handle, id);
        _log.Info($"Raccourci retiré ({NomPourLeJournal(id)}).");
    }

    /// <summary>
    /// Inscrit la fenêtre message-only à la chaîne des écouteurs de presse-papiers
    /// (§7.13.9). Idempotent. En cas de refus de Windows, la fonctionnalité ne
    /// s'éteint pas : elle bascule sur « âge inconnu » (décision 8), c'est-à-dire un
    /// clic sur « Joindre » avant tout envoi — et le refus est journalisé une seule
    /// fois.
    /// </summary>
    internal bool TryStartClipboardWatch()
    {
        if (ClipboardWatch.IsArmed) return true;

        if (Win32.AddClipboardFormatListener(Handle))
        {
            ClipboardWatch.Arm();
            _log.Info("Écouteur de presse-papiers inscrit (§7.13.9) : couple (séquence, tick) seulement.");
            return true;
        }

        if (!_clipboardWatchFailureLogged)
        {
            _clipboardWatchFailureLogged = true;
            _log.Warn("AddClipboardFormatListener refusé : la fraîcheur du presse-papiers vaudra « âge inconnu » (§7.13.9).");
        }
        ClipboardWatch.Disarm();
        return false;
    }

    /// <summary>Retire l'inscription (§7.13.9) : réglage éteint ou arrêt de
    /// l'application. Le couple mémorisé est oublié dans le même geste — hors
    /// inscription les copies passent sans être vues, un horodatage conservé
    /// daterait n'importe quoi.</summary>
    internal void StopClipboardWatch()
    {
        if (!ClipboardWatch.IsArmed) return;
        Win32.RemoveClipboardFormatListener(Handle);
        ClipboardWatch.Disarm();
        _log.Info("Écouteur de presse-papiers retiré (§7.13.9).");
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_hotkeys.TryGetValue(id, out var registration))
            {
                handled = true;
                if (AcceptHotkey(registration))
                    HotkeyPressed?.Invoke(id);
            }
        }
        else if (msg == Win32.WM_APP_ESCAPE)
        {
            handled = true;
            EscapePressed?.Invoke(this, EventArgs.Empty);
        }
        else if (msg == Win32.WM_APP_WHEEL)
        {
            handled = true;
            WheelNotched?.Invoke(wParam.ToInt32());
        }
        else if (msg == Win32.WM_APP_CTRLTAP)
        {
            handled = true;
            CtrlTapped?.Invoke();
        }
        else if (msg == Win32.WM_CLIPBOARDUPDATE)
        {
            handled = true;
            // §7.13.9 (plan 28, §5.1) : ce gestionnaire est réveillé à CHAQUE copie
            // de la machine. Il ne fait QUE relever le couple — il n'ouvre pas le
            // presse-papiers, ne demande aucun format, ne journalise aucun contenu.
            // Toute lecture ajoutée ici invaliderait l'arbitrage de vie privée qui
            // autorise la pièce jointe zéro clic.
            ClipboardWatch.Note(Win32.GetClipboardSequenceNumber(), Environment.TickCount64);
        }
        else if (msg == Win32.WM_POWERBROADCAST)
        {
            switch (ClassifyPowerEvent(wParam.ToInt64()))
            {
                case PowerTransition.Suspending:
                    SystemSuspending?.Invoke(this, EventArgs.Empty);
                    break;
                case PowerTransition.Resumed:
                    SystemResumed?.Invoke(this, EventArgs.Empty);
                    break;
            }
        }
        return IntPtr.Zero;
    }

    /// <summary>Debounce 250 ms (§6.3) : MOD_NOREPEAT bloque la répétition sur
    /// maintien, mais pas le double-appui rapide qui produirait une dictée vide.</summary>
    private static bool AcceptHotkey(Registration registration)
    {
        long now = Environment.TickCount64;
        if (now - registration.LastTicks < 250) return false;
        registration.LastTicks = now;
        return true;
    }

    /// <summary>Nom lisible d'un raccourci, pour le journal et les messages de conflit
    /// interne (§6.7). Jamais montré autrement que dans une phrase française.</summary>
    /// <summary>
    /// §18.2 : la clé de catalogue du nom VISIBLE d'un raccourci. Distincte de
    /// <see cref="NomPourLeJournal"/>, qui reste en français : celle-ci s'affiche, celle-là part au
    /// journal. Les confondre traduirait le journal (une régression, §18.2) ou laisserait
    /// le message français sous une interface anglaise (le constat A03).
    /// </summary>
    private static string CleDuNom(int id) => id switch
    {
        DictationId => "Hotkey_Nom_Dictee",
        SelectionRewriteId => "Hotkey_Nom_Retouche",
        ContinuousId => "Hotkey_Nom_Continu",
        _ => "Hotkey_Nom_Autre",
    };

    /// <summary>Le nom d'un raccourci POUR LE JOURNAL (§10.3, §18.2) : il reste en
    /// français et ne passe jamais par le catalogue — le traduire serait une régression,
    /// pas un oubli. Ce qui s'AFFICHE passe par <see cref="CleDuNom"/>.</summary>
    private static string NomPourLeJournal(int id)
    {
        if (id == DictationId) return "la dictée";
        if (id == SelectionRewriteId) return "la retouche de la sélection";
        if (id == ContinuousId) return "la dictée continue";
        return $"le raccourci 0x{id:X}";
    }

    public void Dispose()
    {
        StopClipboardWatch();
        foreach (var id in _hotkeys.Keys.ToList())
            Win32.UnregisterHotKey(Handle, id);
        _hotkeys.Clear();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
