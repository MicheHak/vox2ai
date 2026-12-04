// Core/OnboardingDictation.cs — la bascule de la session d'ESSAI de l'écran ④
// (§17.10 point 1, §17.4 ④).
//
// Ce fichier existe pour UNE raison, et elle est nommée à l'Annexe D 186 : la relecture
// de production du 14/09/2026 a trouvé que l'écran ④ empruntait `ToggleDictation`,
// c'est-à-dire le chemin ORDINAIRE — `FocusProbe` lancée sur la fenêtre au premier plan,
// cible d'injection mémorisée, `clipboardFallbackIfNoTarget: true`. Le texte de la toute
// première dictée pouvait donc s'injecter dans l'application d'à côté ou écraser le
// presse-papiers, au mépris du §17.9 point 4. Aucun test ne l'a vu : ils regardaient
// tous `OnboardingTrial`, qui n'a jamais rien injecté — le défaut était dans l'APPELANT.
//
// D'où la forme de ce fichier : ce qui décide et ce qui est PASSÉ à la session sont
// séparés du démarrage lui-même, qui entre par un délégué. Un test éprouve donc les
// arguments exacts, sans micro, sans moteur et sans fenêtre — doctrine `BuildInvocation`
// (Annexe D 92-93), la même que `RegistrationAttempt` pour l'écran ③.
//
// Les trois arguments SONT le contrat :
//   • cible = `IntPtr.Zero`        → aucune fenêtre où injecter (§8) ;
//   • repli presse-papiers = faux  → rien n'est copié, même sans cible (§17.9 point 4) ;
//   • sonde de focus = néant       → `FocusProbe` (§7.9) n'est pas sur ce chemin.
// L'historique (§10.2), lui, reste servi : une dictée réussie n'est pas jetée parce
// qu'elle a servi de démonstration.

using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>Ce qu'un appui sur le raccourci de dictée doit faire à l'écran ④, d'après
/// l'état de l'application (§4.3). Fonction pure — voir <see cref="OnboardingDictation.Geste"/>.</summary>
public enum TrialGesture
{
    /// <summary>Rien : ni `Idle`, ni une session en cours — l'appui est ignoré, comme
    /// ailleurs dans l'application (§6.1).</summary>
    None = 0,

    /// <summary>Ouvrir la session d'essai.</summary>
    Start = 1,

    /// <summary>Arrêter la session en cours et transcrire (§6.1).</summary>
    Stop = 2,
}

/// <summary>
/// Les arguments avec lesquels la session d'essai est démarrée (§17.10 point 1). Un
/// enregistrement, pour qu'un test les compare d'un bloc plutôt qu'un par un — un
/// argument oublié dans une assertion est un argument qui redeviendra faux.
/// </summary>
/// <param name="Cible">La fenêtre où injecter — <c>IntPtr.Zero</c>, il n'y en a pas.</param>
/// <param name="ClipboardFallback">Copier le texte faute de cible — <c>false</c>.</param>
/// <param name="FocusProbing">Lancer <c>FocusProbe</c> (§7.9) — <c>false</c>.</param>
public readonly record struct TrialArguments(IntPtr Target, bool ClipboardFallback, bool FocusProbing);

/// <summary>
/// Le démarrage d'une session de dictée, c'est-à-dire <c>TranscriptionSession.TryStart</c>
/// en production (§5.6). Injecté : la suite de tests n'ouvre ni micro ni moteur, et
/// éprouve les ARGUMENTS — qui sont tout le sujet.
/// </summary>
/// <param name="arguments">La cible, le repli presse-papiers et la sonde de focus.</param>
/// <param name="erreur">Le message à afficher en cas de refus (§5.8, §5.1.3).</param>
public delegate bool TrialStarter(TrialArguments arguments, out string? error);

/// <summary>
/// La bascule de la dictée d'essai (§17.10 point 1). Sans fenêtre, sans micro : ce qui
/// décide est ici, ce qui agit entre par des délégués.
/// </summary>
public sealed class OnboardingDictation
{
    private readonly Logger _log;
    private readonly TrialStarter _start;
    private readonly Action _stop;
    private readonly Action _cancel;

    /// <param name="log">Journal (§13) : des états et des refus, jamais de texte dicté.</param>
    /// <param name="demarrer"><c>TranscriptionSession.TryStart</c> en production.</param>
    /// <param name="arreter"><c>RequestStop</c> : la phrase est livrée (§6.1).</param>
    /// <param name="annuler"><c>Cancel</c> : la phrase est jetée — c'est ce que fait le
    /// départ de l'écran ④ (§17.10 point 7), l'utilisateur passe à la suite.</param>
    public OnboardingDictation(Logger log, TrialStarter start, Action stop, Action cancel)
    {
        _log = log;
        _start = start;
        _stop = stop;
        _cancel = cancel;
    }

    /// <summary>
    /// Les arguments de la session d'essai (§17.10 point 1). Fonction PURE, et c'est ELLE
    /// que les tests comparent : les trois valeurs sont le contrat du §17.9 point 4, et
    /// changer l'une d'elles, c'est rouvrir la panne que l'Annexe D 186 raconte.
    /// </summary>
    public static TrialArguments Arguments() => new(IntPtr.Zero, ClipboardFallback: false, FocusProbing: false);

    /// <summary>
    /// Ce qu'un appui déclenche, d'après l'état de l'application (§4.3). Fonction PURE.
    /// <c>Loading</c> ne déclenche rien : l'écran ④ le dit lui-même (§17.10 point 12), et
    /// une notification passerait derrière la fenêtre d'accueil.
    /// </summary>
    public static TrialGesture Gesture(AppState state) => state switch
    {
        AppState.Idle => TrialGesture.Start,
        AppState.Listening or AppState.Speaking => TrialGesture.Stop,
        _ => TrialGesture.None,
    };

    /// <summary>
    /// Un appui reçu à l'écran ④. Rend le message à afficher SUR l'écran quand la session
    /// n'a pas pu démarrer (aucun micro §5.1.3, moteur absent §5.8), <c>null</c> sinon :
    /// pendant le parcours, un refus ne part pas en notification de la zone de
    /// notification, qui passerait derrière la fenêtre.
    /// </summary>
    public string? Toggle(AppState state)
    {
        switch (Gesture(state))
        {
            case TrialGesture.Start:
                if (_start(Arguments(), out var error)) return null;
                _log.Info("Parcours, écran ④ : la dictée d'essai n'a pas pu démarrer (§17.10).");
                return error;

            case TrialGesture.Stop:
                _stop();
                return null;

            default:
                return null;
        }
    }

    /// <summary>
    /// §17.10 point 7 : termine une session d'essai encore vivante quand l'écran ④ est
    /// quitté — par l'ORCHESTRATEUR, et par une ANNULATION : l'utilisateur passe à la
    /// suite, il n'attend pas le texte. Couper la capture sous la session la laisserait
    /// `Listening` sans jamais recevoir l'échantillon qui la terminerait (§5.6.1).
    /// </summary>
    public void EndIfAlive(bool sessionActive)
    {
        if (!sessionActive) return;
        _log.Info("Parcours, écran ④ quitté pendant une dictée : annulation par l'orchestrateur (§17.10).");
        _cancel();
    }
}
