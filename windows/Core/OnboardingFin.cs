// Core/OnboardingFin.cs — l'écran ⑦ du parcours de premier lancement (§17.4, ⑦) :
// « C'est prêt », et l'écriture de `onboarding.completed`.
//
// Un seul contrat, et il vaut tout le fichier : `onboarding.completed` s'écrit par un
// chemin qui rend un `PersistResult` (§9.7, §10.1), et RIEN ne s'annonce « c'est prêt »
// sans que cette écriture ait réussi. Ce n'est pas de la ceinture-bretelle : c'est le
// patron exact du constat AST-10 (Annexe D 181), où `SaveLocked` rendait `void` et où
// « enregistré » s'affichait sans que personne n'ait rien demandé. Le réintroduire ici
// coûterait un parcours de SEPT écrans à chaque démarrage sur un disque plein — panne
// invisible sur toute machine saine, et donc découverte en production.
//
// D'où l'ordre : on écrit, on lit le résultat, on annonce. Et en cas d'échec, la mémoire
// revient à l'état que le fichier porte (§9.7) — sans ce retour, le processus tournerait
// avec un parcours « terminé » que `settings.json` ne porte pas, et la prochaine écriture
// réussie — celle d'un tout autre réglage — le persisterait par surprise.
//
// `onboarding.step` n'est pas touché ici : il est écrit à CHAQUE changement d'écran
// (§17.7), par la fenêtre. Un parcours dont la fin n'a pas pu s'écrire se reprend donc à
// son dernier écran, et non au premier.

using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>Ce qu'a produit la validation de l'écran ⑦ (§17.4, ⑦). Deux issues, sans
/// défaut optimiste : « rien n'a échoué » n'est jamais déduit, il est rendu
/// (§7.14.9).</summary>
public enum FinVerdict
{
    /// <summary>Rien n'a encore été tenté — l'état de l'écran à son ouverture.</summary>
    EnAttente = 0,

    /// <summary>`onboarding.completed` est VRAI sur le disque : le parcours est fini.</summary>
    Termine = 1,

    /// <summary><c>settings.json</c> n'a pas pu être écrit (§9.7) : `completed` reste
    /// faux, l'écran le dit et propose de réessayer — le parcours se rejouera au
    /// prochain démarrage, et c'est la vérité.</summary>
    EchecDEcriture = 2,
}

/// <summary>
/// L'écran ⑦ « C'est prêt » (§17.4, ⑦). Sans fenêtre : ce qui décide est éprouvé par la
/// suite de tests, l'écriture par un stockage capricieux.
/// </summary>
public sealed class OnboardingFin
{
    private readonly SettingsService _reglages;
    private readonly Logger _log;

    /// <param name="reglages">Le service de réglages : c'est SON <c>Save()</c> qui rend le
    /// <c>PersistResult</c> du §9.7 — jamais une écriture faite ici à la main.</param>
    /// <param name="log">Journal (§13) : un verdict et une cause, jamais de texte
    /// utilisateur.</param>
    public OnboardingFin(SettingsService reglages, Logger log)
    {
        _reglages = reglages;
        _log = log;
    }

    /// <summary>Le verdict de la dernière tentative — ce que l'écran DIT.</summary>
    public FinVerdict Verdict { get; private set; } = FinVerdict.EnAttente;

    /// <summary>Le résultat de la dernière écriture tentée (§10.1 contrat 1).</summary>
    public PersistResult DerniereEcriture { get; private set; } = PersistResult.Ok;

    /// <summary>Fonction PURE — la clé de catalogue (§18.1) du message qui accompagne un
    /// verdict. Sentinelle vide quand il n'y a rien à dire : sur le chemin nominal,
    /// l'écran ⑦ n'a pas de message, il a un bouton (<c>Loc.T("")</c> rend le vide).</summary>
    public static string CleDuMessage(FinVerdict verdict) => verdict switch
    {
        FinVerdict.EchecDEcriture => "Parcours_Pret_EchecEcriture",
        _ => "",
    };

    /// <summary>Fonction PURE — le verdict est-il un ÉCHEC ? L'écran s'en sert pour choisir
    /// entre l'alerte, qui reste affichée (§9.7), et le silence.</summary>
    public static bool EstUnEchec(FinVerdict verdict) => verdict == FinVerdict.EchecDEcriture;

    /// <summary>
    /// Fonction PURE — le TITRE et la ligne de sous-titre de l'écran ⑦ (§17.10 point 9).
    ///
    /// <para>Le défaut fermé ici (G09) : « C'est prêt » s'appliquait inconditionnellement,
    /// AVANT toute écriture, et restait en place après un échec — au-dessus du message
    /// disant que rien n'avait pu s'enregistrer. Un titre qui promet pendant que la ligne
    /// dessous dément est exactement le mensonge d'écran que le §17.4 ⑦ refuse.</para>
    ///
    /// <para>Quatre états, parce que quatre vérités différentes : rien n'est encore
    /// enregistré et le modèle est là ; rien n'est encore enregistré et le modèle manque
    /// (on arrive ici par « Continuer » depuis la panne réseau, §17.5 point 3) ; c'est
    /// enregistré ; l'écriture a été refusée.</para>
    /// </summary>
    /// <param name="verdict">Ce que la dernière tentative a rendu.</param>
    /// <param name="modelePret">Le modèle est installé et valide (§3.5).</param>
    public static (string Titre, string SousTitre) Entete(FinVerdict verdict, bool modelePret) => verdict switch
    {
        FinVerdict.Termine => ("Parcours_Pret_Titre", "Parcours_Pret_SousTitre_Format"),
        FinVerdict.EchecDEcriture => ("Parcours_Pret_Echec_Titre", "Parcours_Pret_Echec_SousTitre"),
        _ when !modelePret => ("Parcours_Pret_SansModele_Titre", "Parcours_Pret_SansModele_SousTitre"),
        _ => ("Parcours_Pret_Avant_Titre", "Parcours_Pret_SousTitre_Format"),
    };

    /// <summary>Fonction PURE — la clé du libellé du bouton. Après un échec, il ne dit plus
    /// « Commencer » mais « Réessayer » : proposer de réessayer fait partie du contrat du
    /// §17.4 ⑦, et un bouton qui promet de commencer alors que rien n'est enregistré
    /// mentirait une seconde fois.</summary>
    public static string CleDuBouton(FinVerdict verdict)
        => EstUnEchec(verdict) ? "Commun_Reessayer" : "Parcours_Commencer";

    /// <summary>
    /// Termine le parcours (§17.4, ⑦) : écrit <c>onboarding.completed</c>, puis annonce
    /// d'après le <c>PersistResult</c> — jamais avant (§9.7). Rejouable telle quelle :
    /// « Réessayer » n'est rien d'autre qu'un second appel.
    /// </summary>
    public FinVerdict Terminer()
    {
        var onboarding = _reglages.Current.Onboarding;
        var avant = onboarding.Completed;

        onboarding.Completed = true;
        var ecriture = _reglages.Save();
        DerniereEcriture = ecriture;

        if (!ecriture.Succeeded)
        {
            // §9.7 : la mémoire revient à ce que le fichier porte. Le parcours se rejouera
            // au prochain démarrage — désagréable, mais vrai.
            onboarding.Completed = avant;

            _log.Warn("Parcours, écran ⑦ : fin NON enregistrée — "
                      + PersistResult.Describe(ecriture.Issue)
                      + " ; le parcours se rejouera au prochain démarrage (§17.4).");
            return Verdict = FinVerdict.EchecDEcriture;
        }

        _log.Info("Parcours, écran ⑦ : terminé — onboarding.completed enregistré (§17.7).");
        return Verdict = FinVerdict.Termine;
    }
}
