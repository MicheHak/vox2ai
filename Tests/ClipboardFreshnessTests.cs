// Tests/ClipboardFreshnessTests.cs — fraîcheur du presse-papiers (§7.13.9,
// plan 28, décisions gelées 6 à 8).
//
// Pourquoi ces tests existent : cette fonction est la seule barrière entre
// « zéro clic » et « on envoie au modèle une image que l'utilisateur ne
// regardait plus ». Les deux pannes qu'elle prévient sont MUETTES — un âge
// calculé sur une autre séquence, ou un âge négatif pris pour de la fraîcheur,
// ne font rien planter : ils font simplement partir la mauvaise image, sans un
// mot. Rien ne le rattraperait à l'usage.
//
// Aucun de ces tests ne touche le presse-papiers : la règle est PURE, elle ne
// reçoit que des entiers.
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class ClipboardFreshnessTests
{
    // Une séquence quelconque, mais la MÊME partout où l'identité doit tenir.
    private const uint Sequence = 4_242u;

    [Fact]
    public void Sequence_jamais_vue_donne_inconnue()
    {
        // Écouteur non inscrit, ou contenu copié avant le démarrage de VoxLocal
        // (décision 8) : on ne sait pas dater, donc on demandera un clic.
        var verdict = ClipboardFreshnessRule.Evaluate(
            currentSequence: Sequence, seenSequence: null,
            seenTick: 0, currentTick: 1_000);

        Assert.Equal(ClipboardFreshness.Inconnue, verdict);
    }

    [Fact]
    public void Sequence_discordante_donne_inconnue_meme_si_l_horodatage_est_frais()
    {
        // Décision 7 : l'horodatage est TOUT FRAIS (une seconde), mais il porte
        // sur une autre séquence — une copie s'est intercalée. Une règle qui ne
        // regarderait que l'âge répondrait « Fraîche » et joindrait d'office une
        // image dont personne n'a mesuré l'âge.
        var verdict = ClipboardFreshnessRule.Evaluate(
            currentSequence: Sequence, seenSequence: Sequence + 1,
            seenTick: 10_000, currentTick: 11_000);

        Assert.Equal(ClipboardFreshness.Inconnue, verdict);
    }

    [Fact]
    public void Age_sous_le_seuil_donne_fraiche()
    {
        // 59 s : « moins de 60 s » ⇒ jointe d'office (décision 6).
        var verdict = ClipboardFreshnessRule.Evaluate(
            currentSequence: Sequence, seenSequence: Sequence,
            seenTick: 1_000, currentTick: 1_000 + 59_000);

        Assert.Equal(ClipboardFreshness.Fraiche, verdict);
    }

    [Fact]
    public void Age_au_dessus_du_seuil_donne_ancienne()
    {
        // 61 s : aperçu grisé, clic « Joindre » requis (décision 8).
        var verdict = ClipboardFreshnessRule.Evaluate(
            currentSequence: Sequence, seenSequence: Sequence,
            seenTick: 1_000, currentTick: 1_000 + 61_000);

        Assert.Equal(ClipboardFreshness.Ancienne, verdict);
    }

    [Fact]
    public void Au_seuil_exact_le_clic_est_requis()
    {
        // La borne est fixée ici une fois pour toutes : « MOINS de 60 s », donc
        // 60 000 ms pile n'est plus frais. Sans ce test, un `<=` glissé plus tard
        // passerait inaperçu.
        var verdict = ClipboardFreshnessRule.Evaluate(
            currentSequence: Sequence, seenSequence: Sequence,
            seenTick: 0, currentTick: ClipboardFreshnessRule.FreshWindowMs);

        Assert.Equal(ClipboardFreshness.Ancienne, verdict);
    }

    [Fact]
    public void Un_tick_qui_recule_donne_inconnue()
    {
        // Horodatage postérieur au relevé courant : les deux ticks ne viennent
        // pas de la même horloge monotone. L'âge serait NÉGATIF, donc « inférieur
        // au seuil » : une soustraction naïve joindrait d'office une image dont
        // on ne sait rien.
        var verdict = ClipboardFreshnessRule.Evaluate(
            currentSequence: Sequence, seenSequence: Sequence,
            seenTick: 500_000, currentTick: 1_000);

        Assert.Equal(ClipboardFreshness.Inconnue, verdict);
    }

    [Fact]
    public void Le_seuil_par_defaut_est_celui_de_la_spec()
    {
        // §7.13.9 : 60 s. Écrit en dur, jamais relu depuis le code — un test qui
        // reprendrait la constante qu'il vérifie ne vérifierait rien.
        Assert.Equal(60_000L, ClipboardFreshnessRule.FreshWindowMs);

        // Et c'est bien CE seuil qu'applique l'appel sans argument.
        Assert.Equal(
            ClipboardFreshness.Fraiche,
            ClipboardFreshnessRule.Evaluate(Sequence, Sequence, 0, 59_999));
        Assert.Equal(
            ClipboardFreshness.Ancienne,
            ClipboardFreshnessRule.Evaluate(Sequence, Sequence, 0, 60_001));
    }

    [Fact]
    public void Le_seuil_est_parametrable_sans_toucher_a_la_regle()
    {
        // La confirmation des 60 s à l'usage est un reste humain : le jour où la
        // valeur bouge, elle bouge à l'appel, pas dans la règle.
        Assert.Equal(
            ClipboardFreshness.Ancienne,
            ClipboardFreshnessRule.Evaluate(Sequence, Sequence, 0, 20_000, thresholdMs: 10_000));
        Assert.Equal(
            ClipboardFreshness.Fraiche,
            ClipboardFreshnessRule.Evaluate(Sequence, Sequence, 0, 20_000, thresholdMs: 120_000));
    }
}
