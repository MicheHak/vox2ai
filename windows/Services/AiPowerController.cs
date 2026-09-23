// Services/AiPowerController.cs — le cran de puissance, partagé par toutes les surfaces (§7.16.7)
using System.Windows.Threading;
using VoxLocal.Models;

namespace VoxLocal.Services;

/// <summary>
/// La POLITIQUE du réglage de puissance, écrite une seule fois pour les trois surfaces qui
/// le portent : les bulles de note, le badge et la fenêtre de paramètres. Chacune n'a plus
/// qu'à traduire son geste en un nombre de crans, puis à afficher ce qu'on lui rend.
///
/// Ce n'est PAS une propriété attachée, contrairement à <c>PressEffect</c> : celui-ci est
/// sans état et sans contexte, alors qu'ici il faut les réglages, le journal, le client à
/// invalider et un anti-rebond COMMUN. Deux anti-rebonds concurrents (un par fenêtre)
/// donneraient une course à l'écriture de settings.json.
///
/// L'ordre est structurant :
///   1. la mémoire change IMMÉDIATEMENT — un clic ✨ IA 50 ms plus tard doit déjà voir le
///      nouveau cran ; un réglage qui n'agit qu'après un délai n'est pas un réglage ;
///   2. le client SDK est invalidé immédiatement — le plancher de délai a pu changer ;
///   3. le fichier n'est écrit qu'APRÈS le geste. Chaque `Save()` re-sérialise l'objet
///      entier (une trentaine de kilo-octets avec le vocabulaire et le cache d'outils
///      MCP) : une écriture par encoche en ferait une trentaine par seconde.
/// </summary>
public sealed class AiPowerController
{
    /// <summary>Assez long pour absorber un geste complet, assez court pour que le fichier
    /// soit à jour avant que l'utilisateur ne songe à fermer l'application. Même forme que
    /// l'anti-rebond de la position du badge (§7.3, 500 ms).</summary>
    private const int SaveDebounceMs = 600;

    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly AiRewriteService _ai;
    private readonly DispatcherTimer _saveTimer;

    public AiPowerController(Logger log, SettingsService settings, AiRewriteService ai)
    {
        _log = log;
        _settings = settings;
        _ai = ai;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SaveDebounceMs) };
        _saveTimer.Tick += (_, _) => Flush();
    }

    /// <summary>Origine du dernier geste, pour le journal (« bulle », « badge », « paramètres »).</summary>
    private string _origine = "inconnue";

    /// <summary>§7.12.1 — sans clé ni consentement, la puissance n'a aucun sens et le geste
    /// doit rester MUET : une fonctionnalité en ligne ne s'annonce pas d'elle-même sur une
    /// installation qui n'a rien demandé.
    ///
    /// <para>§7.18.8 (plan 27, §2.1.5) — « aucun sens » vaut aussi chez un prestataire qui
    /// n'a PAS d'échelle de puissance : sur le compatible OpenAI le modèle est un champ
    /// saisi et il n'existe aucun réglage d'effort à déplacer, donc les cinq crans ne
    /// commanderaient rien. La question se pose en CAPACITÉ, jamais en identifiant
    /// (§7.18.1). C'est ce même prédicat qui rend muettes les trois surfaces du geste —
    /// badge, bulle et Paramètres — d'une seule écriture.</para></summary>
    public bool IsAvailable
        => _ai.CurrentProvider is { IsAvailable: true, Capabilities.SupportsPowerScale: true };

    /// <summary>
    /// §7.16.4 + §7.18.8 — le hook global consomme-t-il ce cran de Ctrl+Alt+molette ?
    /// Fonction PURE, et il le faut : c'est le SEUL endroit du projet qui avale une entrée,
    /// et un « oui » de trop confisque la molette à toutes les applications du bureau.
    ///
    /// <para>Deux termes, et rien d'autre : le réglage global (§7.16.4, défaut vrai) et le
    /// prestataire courant, qui doit être utilisable ET porter l'échelle de puissance.
    /// Aucun prestataire — service pas encore construit — vaut « non », comme avant :
    /// l'événement repart intact vers l'application dessous (§7.12.1).</para>
    /// </summary>
    public static bool WheelApplies(Settings settings, IAiProvider? prestataire)
        => settings.Ai.PowerWheelGlobal
           && prestataire is { IsAvailable: true, Capabilities.SupportsPowerScale: true };

    /// <summary>Le cran courant, DÉDUIT de la paire (modèle, effort) du prestataire EN
    /// SERVICE — jamais stocké (Annexe D 120). Claude ou, depuis la révision du 28/08/2026,
    /// le préréglage OpenAI du compatible (§7.16.2) : c'est <see cref="AiPower"/> qui sait
    /// quelle paire porte le cran, le contrôleur ne le demande à personne.</summary>
    public int Level => AiPower.CurrentLevel(_settings.Current.Ai);

    public AiRung Current => AiPower.RungFor(_settings.Current.Ai, Level);

    /// <summary>Le cran a changé. Immédiat : c'est le signal des indicateurs.</summary>
    public event Action<AiRung>? LevelChanged;

    /// <summary>Le fichier a été écrit. Différé : c'est le signal de l'accusé
    /// « Modifications enregistrées » de la fenêtre de paramètres, qui ne doit surtout pas
    /// rappeler <c>Save()</c> derrière.
    ///
    /// <para>§10.1 contrat 4 (constat AST-10) : levé UNIQUEMENT sur une écriture réussie.
    /// Il était levé inconditionnellement, si bien qu'un disque plein affichait
    /// « Modifications enregistrées » pour un cran qui serait perdu au redémarrage.</para></summary>
    public event Action? Saved;

    /// <summary>L'écriture différée a échoué, avec sa cause (§10.1 contrat 4). Un
    /// événement DISTINCT plutôt qu'un argument de <see cref="Saved"/> : un abonné qui ne
    /// s'occupe que du succès ne peut pas, par omission, annoncer une réussite.</summary>
    public event Action<PersistResult>? SaveFailed;

    /// <summary>
    /// Déplace de <paramref name="notches"/> crans. Applique tout d'un coup : une rafale de
    /// cinq encoches donne UNE notification et UNE écriture, pas cinq.
    /// </summary>
    /// <returns>Faux si rien n'a bougé (butée haute ou basse) — l'appelant n'a alors ni
    /// toast ni journal à produire.</returns>
    public bool TryStep(int notches, string origine, out AiRung rung)
    {
        var cible = AiPower.Step(Level, notches);
        rung = AiPower.RungFor(_settings.Current.Ai, cible);
        if (!AiPower.ApplyFor(_settings.Current.Ai, cible)) return false;

        _origine = origine;
        // Le plancher de délai est figé à la construction du client (§7.16.8) : franchir
        // un cran qui le change exige de le reconstruire. Sans danger en plein appel —
        // InvalidateClient ne fait que lâcher la référence, l'appel en vol garde la sienne.
        _ai.InvalidateClient();
        LevelChanged?.Invoke(rung);

        _saveTimer.Stop();
        _saveTimer.Start();
        return true;
    }

    /// <summary>Pose un cran absolu (pas-à-pas de la fenêtre de paramètres).</summary>
    public bool TrySet(int level, string origine, out AiRung rung)
        => TryStep(Math.Clamp(level, AiPower.MinLevel, AiPower.MaxLevel) - Level, origine, out rung);

    /// <summary>
    /// Écrit maintenant si une écriture est en attente. À appeler à la fermeture : sans
    /// cela, le dernier cran d'un geste suivi d'une fermeture rapide est perdu, et
    /// « global et persistant » devient « global et parfois persistant ».
    /// </summary>
    public void Flush()
    {
        if (!_saveTimer.IsEnabled) return;
        _saveTimer.Stop();

        var ai = _settings.Current.Ai;
        var ecriture = _settings.Save();
        // §13 : le cran, le modèle, l'effort et l'ORIGINE du geste — des catégories, pas
        // du contenu. Jamais le texte de la bulle, ni sa longueur, ni l'instruction : un
        // changement de réglage n'est pas une opération sur un texte. Une ligne par valeur
        // STABILISÉE, pas une par encoche.
        // La paire du prestataire EN SERVICE, modèle masqué s'il a la forme d'une clé
        // (§7.18.5 — sur le compatible, c'est une saisie libre).
        var (modele, effort) = AiPower.PairFor(ai);
        _log.Info($"§7.16 : puissance IA → cran {AiPower.CurrentLevel(ai)} " +
                  $"({modele}, effort {effort ?? "omis"}), " +
                  $"origine {_origine} — {PersistResult.Describe(ecriture.Issue)}.");

        // §10.1 contrat 4 : le cran est appliqué en mémoire de toute façon (c'est le
        // point 1 de l'ordre décrit en tête), mais on n'annonce « enregistré » que si le
        // fichier l'est vraiment. Le minuteur reste arrêté : pas de réessai automatique,
        // il écraserait un changement plus récent (§10.1 contrat 5). Le geste SUIVANT
        // relancera l'anti-rebond et, si le disque est revenu, réussira normalement.
        if (ecriture.Succeeded) Saved?.Invoke();
        else SaveFailed?.Invoke(ecriture);
    }
}
