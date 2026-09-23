// Core/MicCheck.cs — le verdict du micro de l'écran ② (§17.4, ②) et la sortie de son
// écran de panne (§17.5 point 1).
//
// Tout ce qui DÉCIDE ici est pur : le bouton « Continuer » de l'écran ② s'arme quand on
// a été ENTENDU, pas au bout d'un délai — et cette décision se prouve sans micro, sur des
// fenêtres de RMS synthétiques. C'est la doctrine du dépôt (`BuildInvocation`,
// `ShouldAutoCorrect`, `WheelNotch`… — Annexe D 92-93) : le matériel n'est jamais la
// preuve d'une règle.
//
// LES SEUILS. Les mesures reçues sont celles de `AudioCapture.RmsLevel`, c'est-à-dire le
// RMS des 100 dernières ms mesuré APRÈS le gain automatique (§5.3) : l'AGC vise une crête
// de 0,40 et monte jusqu'à ×15, parce que le micro de référence sort 1 à 3 % de
// l'amplitude utile (Annexe D). D'où les deux bornes :
//
//   - `PlancherSilence` (0,010) — en dessous, il n'arrive RIEN. Un micro réellement ouvert
//     porte toujours un souffle ; un flux muet est la signature du refus de confidentialité
//     de Windows, la panne micro la plus fréquente et la plus muette (§17.5 point 1).
//   - `SeuilEntendu` (0,080) — de la parole, pas du bruit de pièce. Sous le gain visant
//     0,40 de crête, la parole tient un RMS de l'ordre de 0,10 ; le souffle d'une pièce
//     calme, même amplifié ×15 depuis le plancher de bruit de l'AGC (0,006), reste sous
//     cette borne.
//
// Et il en faut DEUX au-dessus (`MesuresEntendues`) : à 15 mesures par seconde, une seule
// suffirait à armer le bouton sur un claquement de porte. Deux mesures, ce sont ~130 ms de
// signal — une syllabe. La parole est intermittente par nature (les blancs entre les mots
// sont ceux mêmes que le VAD clôt à 400 ms, §5.4) : la fenêtre regarde donc la CRÊTE et un
// COMPTE, jamais une moyenne, qu'un silence entre deux mots suffirait à faire retomber.

using System.Diagnostics;

namespace VoxLocal.Core;

/// <summary>Ce que la fenêtre de mesures dit du micro (§17.4, ②).</summary>
public enum MicVerdict
{
    /// <summary>Rien n'arrive : micro coupé, ou accès refusé par Windows (§17.5 point 1).</summary>
    Silencieux = 0,

    /// <summary>Quelque chose arrive, mais trop faible pour être de la parole utile.</summary>
    TropFaible = 1,

    /// <summary>On a été entendu — et c'est ce qui arme « Continuer » (§17.4, ②).</summary>
    Entendu = 2,
}

/// <summary>
/// Le verdict du micro (§17.4, ②) : des fonctions PURES, sans micro, sans fenêtre et sans
/// disque — aucun octet audio n'est écrit nulle part (§13, non négociable).
/// </summary>
public static class MicCheck
{
    /// <summary>Sous cette valeur, le flux ne porte rien du tout (voir l'en-tête).</summary>
    public const float PlancherSilence = 0.010f;

    /// <summary>Au-dessus de cette valeur, c'est de la parole et non du bruit de pièce.</summary>
    public const float SeuilEntendu = 0.080f;

    /// <summary>Le nombre de mesures fortes exigées : une seule serait un claquement.</summary>
    public const int MesuresEntendues = 2;

    /// <summary>
    /// La page des réglages de confidentialité du micro de Windows (§17.5 point 1). Une
    /// URI de protocole, JAMAIS un chemin d'exécutable en dur : le chemin change d'une
    /// version de Windows à l'autre, l'URI non.
    /// </summary>
    public const string UriConfidentialite = "ms-settings:privacy-microphone";

    /// <summary>
    /// Le verdict d'une fenêtre de mesures de RMS (§17.4, ②). Fonction PURE.
    ///
    /// <para>Une fenêtre vide vaut <see cref="MicVerdict.Silencieux"/> : tant qu'on n'a rien
    /// mesuré, on n'a été entendu par personne — le bouton reste désarmé, il ne s'arme
    /// jamais « par défaut ».</para>
    /// </summary>
    public static MicVerdict Verdict(IReadOnlyList<float>? fenetre)
    {
        if (fenetre is null || fenetre.Count == 0) return MicVerdict.Silencieux;

        var crete = 0f;
        var fortes = 0;

        foreach (var mesure in fenetre)
        {
            // Une mesure aberrante (NaN, négative) est ignorée plutôt que de faire jeter :
            // un verdict de micro ne doit pas pouvoir interrompre le parcours.
            if (float.IsNaN(mesure) || mesure <= 0f) continue;

            if (mesure > crete) crete = mesure;
            if (mesure >= SeuilEntendu) fortes++;
        }

        if (crete < PlancherSilence) return MicVerdict.Silencieux;

        return fortes >= MesuresEntendues ? MicVerdict.Entendu : MicVerdict.TropFaible;
    }

    /// <summary>
    /// L'écran de panne (§17.5 point 1) s'affiche dans deux cas, et deux seulement : la
    /// capture n'a pas pu s'ouvrir, ou la fenêtre d'observation est COMPLÈTE sans qu'on
    /// ait été entendu. Fonction PURE.
    ///
    /// <para>La complétude de la fenêtre est ce qui interdit d'accuser un micro avant de
    /// l'avoir écouté : sur les premières mesures, un flux normal est encore silencieux —
    /// personne n'a eu le temps de parler.</para>
    ///
    /// <para>Révision du 14/09/2026 (§17.10 point 6) : <see cref="MicVerdict.TropFaible"/>
    /// y donne droit AUSSI. La rédaction d'origine ne comptait que le silence total : un
    /// niveau durablement intermédiaire — micro de portable mal placé, gain système au
    /// plancher — désarmait « Continuer » sans jamais offrir de sortie, et pouvait tenir
    /// cette impasse sans limite. « Passer » n'était pas une issue : il abandonne tout le
    /// reste de l'apprentissage.</para>
    /// </summary>
    public static bool PanneAAfficher(bool captureOuverte, MicVerdict verdict, bool fenetreComplete)
        => !captureOuverte || (fenetreComplete && verdict != MicVerdict.Entendu);

    /// <summary>
    /// Le titre de l'écran de panne (§17.5 point 1, §17.10 point 6). Fonction PURE : « On
    /// ne vous entend pas » serait faux devant un micro qu'on entend trop faiblement —
    /// l'utilisateur irait chercher une panne d'accès là où il n'y a qu'un niveau bas, et
    /// c'est exactement la fausse piste que le §17.5 refuse.
    /// </summary>
    public static string CleDuTitreDePanne(bool captureOuverte, MicVerdict verdict)
        => captureOuverte && verdict == MicVerdict.TropFaible
            ? "Parcours_Micro_Faible_Titre"
            : "Parcours_Micro_Panne_Titre";

    /// <summary>La ligne de sous-titre qui va avec <see cref="CleDuTitreDePanne"/>.
    /// Fonction PURE, même raison.</summary>
    public static string CleDuSousTitreDePanne(bool captureOuverte, MicVerdict verdict)
        => captureOuverte && verdict == MicVerdict.TropFaible
            ? "Parcours_Micro_Faible_SousTitre"
            : "Parcours_Micro_Panne_SousTitre";

    /// <summary>
    /// L'invocation qui ouvre les réglages de confidentialité de Windows (§17.5 point 1) :
    /// construite ici, lancée ailleurs — c'est la doctrine `BuildInvocation` (Annexe D
    /// 92-93), la seule qui rende la forme de la demande prouvable par un test.
    ///
    /// <para><c>UseShellExecute</c> est <c>true</c> et n'est pas négociable : une URI de
    /// protocole n'est pas un exécutable, le shell seul sait à qui la donner.</para>
    /// </summary>
    public static ProcessStartInfo ReglagesDeConfidentialite()
        => new(UriConfidentialite) { UseShellExecute = true };
}
