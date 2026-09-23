// Core/OnboardingWelcome.cs — l'écran ① du parcours de premier lancement (§17.4, ①).
//
// Deux effets, et deux seulement, tiennent dans ce fichier :
//
//   1. LA LANGUE. Le choix s'écrit dans `appearance.language` (§18.4) par un chemin qui
//      rend un `PersistResult` (§9.7) — et c'est tout le sujet : une écriture ratée
//      n'annonce JAMAIS la langue comme retenue, sinon l'écran suivant basculerait dans
//      une langue que le fichier ne porte pas, et le redémarrage la perdrait sans un mot
//      (le patron même d'AST-10). L'interface ne bascule donc qu'APRÈS un succès.
//
//   2. LE TÉLÉCHARGEMENT DU MODÈLE, qui part à la SORTIE de cet écran (§17.4, ①) —
//      exactement une fois, même si l'écran est revisité, et sans bloquer la navigation :
//      c'est le cœur du plan 31. Aujourd'hui l'attente EST l'installation ; désormais elle
//      court derrière ② et ③, et l'écran d'attente du §17.4 (⟳) n'existe que si la
//      première dictée est atteinte avant la fin.
//
// La classe ne connaît ni fenêtre, ni réseau : la bascule de culture et le départ du
// téléchargement entrent par des DÉLÉGUÉS. C'est ce qui rend l'écran ① prouvable par des
// tests — doctrine `BuildInvocation` (Annexe D 92-93) : ce qui décide d'un envoi réseau
// n'est jamais prouvé par l'envoi lui-même.

using VoxLocal.Resources;
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>
/// L'écran ① « Bonjour et langue » (§17.4) : la langue retenue et le départ du
/// téléchargement du modèle. Sans fenêtre, sans réseau, sans micro.
/// </summary>
public sealed class OnboardingWelcome
{
    private readonly SettingsService _reglages;
    private readonly Logger _log;
    private readonly Action<string> _appliquerLaLangue;
    private readonly Action _demarrerLeTelechargement;

    /// <param name="reglages">Le service de réglages : c'est SON <c>Save()</c> qui rend le
    /// <c>PersistResult</c> du §9.7 — jamais une écriture faite ici à la main.</param>
    /// <param name="log">Journal (§13) : la langue et la cause d'un échec, jamais un texte
    /// d'utilisateur.</param>
    /// <param name="appliquerLaLangue">La bascule de l'interface, c'est-à-dire
    /// <c>Loc.Appliquer</c> en production (§18.3). Injectée : un test ne doit pas avoir à
    /// muter la culture du processus pour éprouver la décision.</param>
    /// <param name="demarrerLeTelechargement">Le départ du téléchargement du modèle (§3.4).
    /// Il revient à l'appelant de ne PAS bloquer : le délégué rend la main tout de suite, le
    /// travail court derrière les écrans ② et ③ (§17.4, ①).</param>
    public OnboardingWelcome(
        SettingsService reglages,
        Logger log,
        Action<string> appliquerLaLangue,
        Action demarrerLeTelechargement)
    {
        _reglages = reglages;
        _log = log;
        _appliquerLaLangue = appliquerLaLangue;
        _demarrerLeTelechargement = demarrerLeTelechargement;
        LangueRetenue = reglages.Current.Appearance.Language;
    }

    /// <summary>Les langues proposées par l'écran (§18.1) : celles du catalogue, jamais une
    /// liste écrite en dur dans la vue — en ajouter une, c'est un fichier
    /// <c>Strings.&lt;lang&gt;.resx</c> et une entrée là-bas, pas une retouche ici.</summary>
    public static IReadOnlyList<string> LanguesOffertes => LocalizationCatalog.LanguesAdmises;

    /// <summary>
    /// La langue effectivement RETENUE, c'est-à-dire celle que le fichier porte. Elle ne
    /// bouge qu'après une écriture réussie (§9.7) : c'est la propriété qui interdit à
    /// l'écran d'annoncer un choix qui n'a pas été conservé.
    /// </summary>
    public string LangueRetenue { get; private set; }

    /// <summary>Le résultat de la DERNIÈRE écriture tentée — ce que l'écran affiche quand
    /// elle a échoué (§10.1 contrat 1).</summary>
    public PersistResult DerniereEcriture { get; private set; } = PersistResult.Ok;

    /// <summary>Le téléchargement du modèle a-t-il déjà été lancé par cet écran (§17.4, ①) —
    /// la garde du « exactement une fois ».</summary>
    public bool TelechargementDemarre { get; private set; }

    /// <summary>
    /// La langue qu'on écrira pour une demande donnée. Fonction PURE : une langue admise
    /// (§18.1) passe, normalisée sur la casse du catalogue ; tout le reste retombe sur la
    /// langue COURANTE — l'écran n'offre que des langues admises, et une valeur inventée ne
    /// doit pas pouvoir bouger le réglage, même par un appelant distrait.
    /// </summary>
    public static string LangueAEcrire(string? demande, string courante)
    {
        if (demande is not null)
        {
            var net = demande.Trim();
            foreach (var admise in LocalizationCatalog.LanguesAdmises)
                if (string.Equals(net, admise, StringComparison.OrdinalIgnoreCase))
                    return admise;
        }

        return courante;
    }

    /// <summary>
    /// Retient une langue (§17.4, ①) : écriture d'abord, bascule ensuite. Rend le résultat
    /// de l'écriture — l'écran s'en sert pour dire la vérité.
    ///
    /// <para>Sur échec, la valeur en mémoire est REMISE à la langue précédente : sans cela,
    /// le processus tournerait dans une langue que <c>settings.json</c> ne porte pas, et la
    /// prochaine écriture réussie (celle d'un tout autre réglage) la persisterait par
    /// surprise.</para>
    /// </summary>
    public PersistResult Choisir(string? langue)
    {
        var cible = LangueAEcrire(langue, LangueRetenue);
        var precedente = _reglages.Current.Appearance.Language;

        _reglages.Current.Appearance.Language = cible;
        var ecriture = _reglages.Save();
        DerniereEcriture = ecriture;

        if (!ecriture.Succeeded)
        {
            _reglages.Current.Appearance.Language = precedente;
            _log.Info("Parcours, écran ① : langue « " + cible + " » NON retenue — "
                      + PersistResult.Describe(ecriture.Issue) + " (§17.4).");
            return ecriture;
        }

        LangueRetenue = cible;
        _appliquerLaLangue(cible);
        _log.Info("Parcours, écran ① : langue de l'interface retenue — « " + cible + " » (§18.4).");
        return ecriture;
    }

    /// <summary>
    /// La sortie de l'écran ① — par « Continuer » comme par « Passer » (§17.6 : « Passer »
    /// ne fait PAS ce qu'il ne doit pas faire, il n'annule pas le téléchargement, sans lequel
    /// l'application ne transcrirait rien). Lance le téléchargement du modèle exactement une
    /// fois, même si l'écran est revisité.
    /// </summary>
    public void Quitter()
    {
        if (TelechargementDemarre) return;

        // Le drapeau est posé AVANT l'appel : si le délégué jette, la porte reste fermée —
        // deux tentatives concurrentes iraient se cogner au verrou `install.lock` (§3.4
        // point 7), et le parcours doit l'OBSERVER, pas le mettre à l'épreuve.
        TelechargementDemarre = true;
        _log.Info("Parcours, écran ① quitté : départ du téléchargement du modèle (§17.4).");
        _demarrerLeTelechargement();
    }
}
