// Core/OnboardingTrial.cs — l'écran ④ du parcours de premier lancement (§17.4, ④) :
// la première dictée, démontrée par ÉCOUTE DE LA SESSION.
//
// Ce que cet écran ne fait PAS, et c'est tout son sujet (§17.9 point 4, arbitrage du
// 13/09/2026) : il n'injecte rien. `TextInjector` (§8), le presse-papiers et
// `FocusProbe` (§7.9) ne sont pas sur ce chemin — l'écran s'abonne au texte de la
// session et l'affiche LUI-MÊME. Tout le reste est le vrai pipeline : raccourci global,
// badge, VAD, décodage, post-traitement. Ce qui est démontré est réel ; seule la
// dernière marche — l'arrivée du texte dans l'application d'à côté — est racontée
// plutôt que jouée. L'injection réelle aurait été plus convaincante, mais sa preuve
// serait une recette humaine, alors que tout le reste du parcours se prouve par des
// tests (`PLAN-31` §2.8 et §4).
//
// Trois règles, et ce sont elles qui coûteraient cher si elles cédaient :
//
//   1. LE VERDICT EST UNE FONCTION PURE. `TrialVerdict(texte)` ne regarde que le texte :
//      ni le micro, ni l'horloge, ni la fenêtre. « Continuer » reste disponible dans
//      tous les cas — un micro capricieux ne retient personne en otage à l'avant-dernier
//      écran (§17.4, ④).
//   2. L'ABONNEMENT SE RETIRE. Un écran quitté ne doit plus rien recevoir : une dictée
//      faite plus tard, depuis l'écran ⑤ ou après la fermeture du parcours, n'a aucune
//      raison de repeindre un écran qui n'existe plus (même leçon que §5.6.1 : une
//      session finit chez elle).
//   3. LE JOURNAL NE PORTE JAMAIS LE TEXTE (§13, non négociable) : des longueurs et un
//      verdict, rien d'autre. C'est du texte dicté par un humain sur sa machine.
//
// La source entre par une INTERFACE, pas par un type concret : la suite de tests éprouve
// l'écran sans micro, sans moteur et sans fenêtre (doctrine `BuildInvocation`,
// Annexe D 92-93). En production, c'est `TranscriptionSession` elle-même.

using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>
/// Ce que l'écran ④ MONTRE (§17.10 point 12). Quatre états, pas deux : « Écoute en
/// cours… » ne doit s'afficher que pendant une écoute réelle — l'afficher avant tout
/// appui, ou pendant que le moteur se charge encore, annonce un micro ouvert qui ne
/// l'est pas. Un abonnement posé n'est pas une capture, et un modèle téléchargé n'est
/// pas un moteur chargé (§3.4 point 6).
/// </summary>
public enum TrialStep
{
    /// <summary>Le moteur n'est pas encore chargé : le raccourci ne peut rien ouvrir (§5.8).</summary>
    EngineLoading = 0,

    /// <summary>Tout est prêt, rien n'a encore été appuyé : l'écran invite au geste.</summary>
    ReadyToPress = 1,

    /// <summary>Une session d'essai est ouverte — et c'est le SEUL cas où l'on écoute.</summary>
    Listening = 2,

    /// <summary>Du texte est arrivé : la démonstration a eu lieu.</summary>
    Result = 3,
}

/// <summary>Le verdict de la première dictée (§17.4, ④). Deux valeurs, pas trois : soit
/// on a entendu quelque chose, soit on attend encore.</summary>
public enum TrialOutcome
{
    /// <summary>Rien n'est encore arrivé — ou rien qui porte le moindre caractère.</summary>
    Pending = 0,

    /// <summary>Du texte est arrivé : la démonstration a eu lieu.</summary>
    Conclusive = 1,
}

/// <summary>
/// Ce que l'écran ④ écoute (§17.4, ④) : le texte d'une dictée, tel que la session le
/// publie. Les deux membres reproduisent à l'identique ceux de
/// <see cref="TranscriptionSession"/>, qui l'implémente sans une ligne de plus — l'écran
/// n'ouvre aucun chemin neuf, il ÉCOUTE celui qui existe.
/// </summary>
public interface IDictationListener
{
    /// <summary>Texte accumulé au fil des segments décodés (§5.5) — fil d'arrière-plan.</summary>
    event Action<string>? AccumulatedTextChanged;

    /// <summary>Fin de session : le texte DÉFINITIF, après post-traitement (§9.6, §7.15)
    /// — fil d'arrière-plan, comme le précédent.</summary>
    event Action<SessionResult>? SessionEnded;
}

/// <summary>
/// L'écran ④ « Première dictée » (§17.4, ④) : il s'abonne au texte de la session, le
/// retient, et rend un verdict. Sans fenêtre, sans injection, sans presse-papiers.
/// </summary>
public sealed class OnboardingTrial : IDisposable
{
    private readonly Logger _log;
    private readonly IDictationListener _source;
    private bool _disposed;

    /// <param name="log">Journal (§13) : des longueurs et un verdict — JAMAIS le texte
    /// dicté, ici moins qu'ailleurs : c'est la toute première phrase de quelqu'un.</param>
    /// <param name="source">La session qui publie le texte (§5.5) — en production
    /// <see cref="TranscriptionSession"/>, en test un double.</param>
    public OnboardingTrial(Logger log, IDictationListener source)
    {
        _log = log;
        _source = source;
    }

    /// <summary>Le texte reçu de la session, affiché par l'écran LUI-MÊME (§17.4, ④).
    /// Il ne passe par aucune injection : il n'a jamais quitté le processus.</summary>
    public string Text { get; private set; } = "";

    /// <summary>L'écran écoute-t-il ? Faux avant l'entrée et après la sortie : c'est le
    /// contrat de retrait de l'abonnement (règle 2 de l'en-tête).</summary>
    public bool Listening { get; private set; }

    /// <summary>Le verdict courant (§17.4, ④), entièrement déduit du texte.</summary>
    public TrialOutcome Verdict => TrialVerdict(Text);

    /// <summary>Le texte a changé. Levé depuis le fil de la session : un abonné
    /// d'interface marshale (§ threading, <c>Dispatcher.BeginInvoke</c>).</summary>
    public event EventHandler? TextChanged;

    // ------------------------------------------------------------------ fonctions pures

    /// <summary>
    /// Le verdict de la première dictée (§17.4, ④). Fonction PURE, testée sans micro : du
    /// texte qui n'est fait que d'espaces n'est pas une dictée — le moteur rend « » quand
    /// il n'a rien entendu, et annoncer « c'est concluant » sur une page blanche serait
    /// exactement le genre de mensonge d'écran que ce parcours refuse.
    /// </summary>
    public static TrialOutcome TrialVerdict(string? text)
        => string.IsNullOrWhiteSpace(text) ? TrialOutcome.Pending : TrialOutcome.Conclusive;

    /// <summary>
    /// La clé de l'indication affichée sous le texte (§17.4, ④, maquette `Essai.dc.html`).
    /// Fonction PURE : « Écoute en cours… » tant que rien n'est arrivé, et une phrase qui
    /// dit ce qui vient de se passer une fois que c'est arrivé. Jamais l'inverse.
    /// </summary>
    public static string HintKey(TrialOutcome verdict)
        => verdict == TrialOutcome.Conclusive ? "Parcours_Dictee_Reussi" : "Parcours_Dictee_Ecoute";

    /// <summary>
    /// L'étape que l'écran ④ montre (§17.10 point 12). Fonction PURE : elle ne regarde ni
    /// le micro ni l'horloge — l'état du moteur et celui de la session lui sont DONNÉS,
    /// déjà constatés par l'appelant.
    ///
    /// <para>L'ordre des tests est le contrat : du texte déjà reçu prime sur tout le reste
    /// (la démonstration a eu lieu, même si la session est retombée), puis l'écoute en
    /// cours, puis l'invitation. Le chargement du moteur passe avant tout : sans moteur, le
    /// raccourci ne peut rien ouvrir (§5.8) et promettre une écoute serait faux.</para>
    /// </summary>
    public static TrialStep Step(bool engineReady, bool sessionActive, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text)) return TrialStep.Result;
        if (!engineReady) return TrialStep.EngineLoading;
        return sessionActive ? TrialStep.Listening : TrialStep.ReadyToPress;
    }

    /// <summary>La clé de l'indication affichée sous le texte (§17.10 point 12). Fonction
    /// PURE : une clé par étape, et « Écoute en cours… » n'est jamais celle d'une étape où
    /// rien n'écoute.</summary>
    public static string HintKey(TrialStep step) => step switch
    {
        TrialStep.Result => "Parcours_Dictee_Reussi",
        TrialStep.Listening => "Parcours_Dictee_Ecoute",
        TrialStep.EngineLoading => "Parcours_Dictee_Chargement",
        _ => "Parcours_Dictee_Appuyer",
    };

    // ------------------------------------------------------------------ l'abonnement

    /// <summary>
    /// Entre dans l'écran : s'abonne au texte de la session (§17.4, ④). Idempotent — deux
    /// appels ne posent pas deux abonnements, sinon chaque phrase arriverait en double.
    /// </summary>
    public void Listen()
    {
        if (Listening || _disposed) return;

        _source.AccumulatedTextChanged += OnTextAccumulated;
        _source.SessionEnded += OnSessionEnded;
        Listening = true;
        _log.Info("Parcours, écran ④ : écoute de la session — aucune injection (§17.4).");
    }

    /// <summary>
    /// Quitte l'écran : retire l'abonnement (§17.4, ④). Le texte déjà reçu reste affiché
    /// tant que l'écran l'est — revenir en arrière ne doit pas effacer la démonstration.
    /// Idempotent, et sans effet si l'on n'écoutait pas.
    /// </summary>
    public void Leave()
    {
        if (!Listening) return;

        _source.AccumulatedTextChanged -= OnTextAccumulated;
        _source.SessionEnded -= OnSessionEnded;
        Listening = false;
        _log.Info("Parcours, écran ④ : écoute retirée — verdict " + Verdict + " (§17.4).");
    }

    /// <summary>Retire l'abonnement, définitivement : après cela, <see cref="Ecouter"/>
    /// ne rearme plus rien — la fenêtre est fermée, il n'y a plus d'écran à peindre.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        Leave();
        _disposed = true;
    }

    // ------------------------------------------------------------------ ce qui arrive

    /// <summary>Le texte accumulé au fil des segments (§5.5) : l'écran le montre vivre,
    /// comme le badge le fait ailleurs.</summary>
    private void OnTextAccumulated(string text) => Save(text, "aperçu");

    /// <summary>
    /// La fin de session (§5.6) : le texte DÉFINITIF remplace l'aperçu. Une session
    /// ANNULÉE (Échap, §7.19) ne remplace rien : rien n'est arrivé, et effacer ce qui
    /// était affiché ferait passer une annulation pour un échec de transcription.
    /// </summary>
    private void OnSessionEnded(SessionResult result)
    {
        if (result.Cancelled)
        {
            _log.Info("Parcours, écran ④ : dictée annulée — l'écran garde ce qu'il montrait (§17.4).");
            return;
        }

        Save(result.Text, "définitif");
    }

    /// <summary>Retient le texte et prévient l'écran. Le journal porte une LONGUEUR, jamais
    /// le texte (§13) — c'est la première phrase de quelqu'un sur sa propre machine.</summary>
    private void Save(string? text, string origin)
    {
        var value = text ?? "";
        if (string.Equals(value, Text, StringComparison.Ordinal)) return;

        Text = value;
        _log.Info("Parcours, écran ④ : texte " + origin + " de " + value.Length
                  + " caractères, verdict " + Verdict + " (§17.4).");
        TextChanged?.Invoke(this, EventArgs.Empty);
    }
}
