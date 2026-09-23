// Core/ClipboardFreshness.cs — §7.13.9 (plan 28, décisions gelées 6 à 8) : l'âge
// du presse-papiers, réduit à une fonction PURE.
//
// C'est cette fonction qui autorise le ZÉRO CLIC. L'écouteur posé sur le HWND
// message-only (§6.1) ne mémorise que le couple (numéro de séquence, TickCount64)
// — jamais le contenu, jamais un format, jamais une taille. Tout ce dont dispose
// VoxLocal pour décider « joindre d'office ou demander un clic » tient donc dans
// les cinq entiers que reçoit `Evaluate` : aucun accès au presse-papiers ici, et
// c'est très exactement ce qui rend l'arbitrage de vie privée tenable.
namespace VoxLocal.Core;

/// <summary>
/// Fraîcheur du contenu courant du presse-papiers, du point de vue de la pièce
/// jointe image (§7.13.9).
/// </summary>
internal enum ClipboardFreshness
{
    /// <summary>Séquence horodatée par l'écouteur, et plus jeune que le seuil :
    /// l'image est jointe <b>d'office</b> (décision 6).</summary>
    Fraiche,

    /// <summary>Séquence horodatée, mais plus vieille que le seuil : l'aperçu
    /// s'affiche grisé, rien ne part sans un clic sur « Joindre » (décision 8).</summary>
    Ancienne,

    /// <summary>Aucun âge mesurable — écouteur non inscrit, séquence jamais vue
    /// (contenu copié avant le démarrage de VoxLocal), séquence discordante, ou
    /// horodatages incohérents. Traité comme <see cref="Ancienne"/> à l'usage
    /// (clic requis), mais distinct : ce n'est pas « vieux », c'est « on ne sait
    /// pas », et l'aperçu ne l'annonce pas de la même façon (décision 8).</summary>
    Inconnue,
}

/// <summary>
/// La règle de fraîcheur, isolée de Win32 pour être testable (doctrine
/// <c>BuildInvocation</c>, Annexe D 92-93 : ce qui décide d'un envoi réseau est
/// une fonction pure testée).
/// </summary>
internal static class ClipboardFreshnessRule
{
    /// <summary>
    /// Seuil du §7.13.9 : une image de <b>moins de 60 s</b> est jointe d'office.
    /// La confirmation de cette valeur à l'usage est un reste humain, d'où le
    /// paramètre explicite de <see cref="Evaluate"/> plutôt qu'une constante lue
    /// en dur au fond de la règle.
    /// </summary>
    internal const long FreshWindowMs = 60_000;

    /// <summary>
    /// Rend la fraîcheur du contenu courant. Fonction PURE : elle n'ouvre pas le
    /// presse-papiers, ne lit pas l'horloge, ne journalise rien.
    /// </summary>
    /// <param name="currentSequence">Séquence lue à l'instant (<c>GetClipboardSequenceNumber</c>).</param>
    /// <param name="seenSequence">Dernière séquence horodatée par l'écouteur ;
    /// <c>null</c> si l'écouteur n'a jamais été inscrit ou n'a rien vu.</param>
    /// <param name="seenTick">Tick relevé au même instant que <paramref name="seenSequence"/>.</param>
    /// <param name="currentTick">Tick courant (<c>Environment.TickCount64</c>).</param>
    /// <param name="thresholdMs">Seuil de fraîcheur, en millisecondes.</param>
    internal static ClipboardFreshness Evaluate(
        uint currentSequence,
        uint? seenSequence,
        long seenTick,
        long currentTick,
        long thresholdMs = FreshWindowMs)
    {
        // Rien d'horodaté : l'écouteur n'est pas là, ou le contenu a été copié
        // avant le démarrage de VoxLocal.
        if (seenSequence is not uint vue)
            return ClipboardFreshness.Inconnue;

        // Décision 7 — identité stricte : l'âge vaut pour UNE séquence, et pour
        // elle seule. Une copie intercalée depuis l'horodatage rendrait l'âge
        // mesuré sans rapport avec ce qu'on s'apprête à joindre ; on préfère
        // demander un clic plutôt qu'annoncer l'âge d'une autre image.
        if (vue != currentSequence)
            return ClipboardFreshness.Inconnue;

        // Un tick qui RECULE ne peut pas venir d'une même horloge monotone : le
        // couple horodaté n'est pas comparable au relevé courant. Sans ce test,
        // l'âge serait négatif — donc « inférieur au seuil » — et une image
        // d'âge inconnu partirait d'office. C'est le sens de la mesure qui
        // tombe, pas seulement un cas limite.
        if (currentTick < seenTick)
            return ClipboardFreshness.Inconnue;

        // Strictement « moins de 60 s » : au seuil exact, on demande le clic.
        return currentTick - seenTick < thresholdMs
            ? ClipboardFreshness.Fraiche
            : ClipboardFreshness.Ancienne;
    }
}

/// <summary>
/// Ce que l'écouteur de presse-papiers du §7.13.9 mémorise, et RIEN d'autre : le
/// couple <c>(numéro de séquence, TickCount64)</c> du dernier
/// <c>WM_CLIPBOARDUPDATE</c>. Pas le contenu, pas un format, pas une taille
/// (plan 28, décision 6). Séparée du HWND message-only qui l'alimente pour rester
/// testable sans Win32 : c'est elle qui porte l'état sur lequel
/// <see cref="ClipboardFreshnessRule"/> rendra son verdict.
///
/// Alimentée sur le thread UI (la fenêtre message-only), interrogée depuis le
/// thread STA de la capture de sélection (§7.13.9) : d'où le verrou.
/// </summary>
internal sealed class ClipboardSequenceWatch
{
    private readonly object _verrou = new();
    private uint? _sequence;
    private long _tick;
    private bool _inscrit;

    /// <summary>L'écouteur est-il inscrit auprès de Windows ? Faux tant que
    /// <see cref="Arm"/> n'a pas réussi, ou après <see cref="Disarm"/>.</summary>
    internal bool IsArmed
    {
        get { lock (_verrou) return _inscrit; }
    }

    /// <summary>Dernier couple relevé — pour le journal et les tests. <c>null</c>
    /// quand rien n'a été horodaté.</summary>
    internal (uint? Sequence, long Tick) Seen
    {
        get { lock (_verrou) return (_sequence, _tick); }
    }

    /// <summary>L'inscription auprès de Windows a réussi : les
    /// <c>WM_CLIPBOARDUPDATE</c> vont arriver.</summary>
    internal void Arm()
    {
        lock (_verrou) _inscrit = true;
    }

    /// <summary>
    /// L'écouteur n'est plus inscrit (réglage éteint, arrêt de l'application, échec
    /// d'inscription). Le couple mémorisé est OUBLIÉ : hors inscription les copies
    /// passent sans être vues, donc un horodatage conservé daterait un contenu qui
    /// a pu changer dix fois depuis. C'est « âge inconnu » (décision 8), pas
    /// « vieux ».
    /// </summary>
    internal void Disarm()
    {
        lock (_verrou)
        {
            _inscrit = false;
            _sequence = null;
            _tick = 0;
        }
    }

    /// <summary>
    /// Relève le couple d'un <c>WM_CLIPBOARDUPDATE</c>. Écrase le précédent : seule
    /// la DERNIÈRE copie est datable, l'âge d'une séquence périmée n'a aucun usage
    /// (décision 7, identité stricte).
    /// </summary>
    internal void Note(uint sequence, long tick)
    {
        lock (_verrou)
        {
            _sequence = sequence;
            _tick = tick;
        }
    }

    /// <summary>
    /// Fraîcheur du contenu courant, d'après ce qui a été mémorisé. Sans inscription,
    /// aucun verdict n'est possible : <see cref="ClipboardFreshness.Inconnue"/>
    /// d'office (décision 8, « écouteur non inscrit »). Ne touche pas le
    /// presse-papiers : la séquence courante et l'heure sont fournies par l'appelant.
    /// </summary>
    internal ClipboardFreshness Freshness(
        uint currentSequence,
        long currentTick,
        long thresholdMs = ClipboardFreshnessRule.FreshWindowMs)
    {
        lock (_verrou)
        {
            if (!_inscrit) return ClipboardFreshness.Inconnue;
            return ClipboardFreshnessRule.Evaluate(
                currentSequence, _sequence, _tick, currentTick, thresholdMs);
        }
    }
}
