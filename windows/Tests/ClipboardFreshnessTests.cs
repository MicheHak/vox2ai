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

/// <summary>
/// Ce que l'écouteur POSÉ sur le HWND message-only mémorise (§7.13.9, plan 28
/// §5.1) : le couple (séquence, tick), et rien d'autre. La classe est isolée de
/// Win32 exprès — ces tests l'alimentent à la main, sans jamais toucher le
/// presse-papiers ni créer de fenêtre.
///
/// Les deux pièges couverts ici sont MUETS. Sans inscription, un couple resté en
/// mémoire ferait passer pour « fraîche » une image copiée on ne sait quand ; et
/// un `Note` qui n'écraserait pas le précédent daterait la nouvelle copie avec
/// l'heure de l'ancienne. Aucun des deux ne fait rien planter : ils font partir
/// la mauvaise image.
/// </summary>
public class ClipboardSequenceWatchTests
{
    private const uint Sequence = 77u;

    [Fact]
    public void Sans_inscription_rien_n_est_datable()
    {
        // Décision 8 : « écouteur non inscrit » ⇒ âge inconnu, donc clic requis.
        // Même alimentée, la mémoire ne vaut rien tant que Windows ne nous
        // réveille pas à chaque copie : entre-temps, tout a pu changer.
        var watch = new ClipboardSequenceWatch();
        watch.Note(Sequence, tick: 0);

        Assert.False(watch.IsArmed);
        Assert.Equal(ClipboardFreshness.Inconnue, watch.Freshness(Sequence, currentTick: 10));
    }

    [Fact]
    public void Le_couple_releve_rend_la_sequence_fraiche()
    {
        var watch = new ClipboardSequenceWatch();
        watch.Arm();
        watch.Note(Sequence, tick: 1_000);

        Assert.Equal((Sequence, 1_000L), watch.Seen);
        Assert.Equal(ClipboardFreshness.Fraiche, watch.Freshness(Sequence, currentTick: 1_500));
    }

    [Fact]
    public void Un_nouveau_releve_ecrase_le_precedent()
    {
        // Seule la DERNIÈRE copie est datable (décision 7). Un écouteur qui
        // garderait le premier couple daterait la copie d'il y a une seconde avec
        // l'heure de celle d'il y a une minute et demie — et la refuserait.
        var watch = new ClipboardSequenceWatch();
        watch.Arm();
        watch.Note(Sequence, tick: 1_000);
        watch.Note(Sequence + 1, tick: 90_000);

        Assert.Equal(ClipboardFreshness.Fraiche, watch.Freshness(Sequence + 1, currentTick: 90_100));
        // Et l'ancienne séquence n'est plus datée du tout : pas « ancienne », inconnue.
        Assert.Equal(ClipboardFreshness.Inconnue, watch.Freshness(Sequence, currentTick: 90_100));
    }

    [Fact]
    public void Le_retrait_de_l_ecouteur_oublie_le_couple()
    {
        // Le piège : réglage éteint puis rallumé. Pendant la coupure, les copies
        // sont passées sans être vues. Un couple survivant ferait joindre d'office
        // une image dont personne ne sait l'âge.
        var watch = new ClipboardSequenceWatch();
        watch.Arm();
        watch.Note(Sequence, tick: 1_000);
        watch.Disarm();
        watch.Arm();

        Assert.Equal(ClipboardFreshness.Inconnue, watch.Freshness(Sequence, currentTick: 1_100));
        Assert.Null(watch.Seen.Sequence);
    }

    [Fact]
    public void Le_seuil_des_soixante_secondes_traverse_la_memoire()
    {
        var watch = new ClipboardSequenceWatch();
        watch.Arm();
        watch.Note(Sequence, tick: 0);

        Assert.Equal(ClipboardFreshness.Fraiche, watch.Freshness(Sequence, currentTick: 59_999));
        Assert.Equal(ClipboardFreshness.Ancienne, watch.Freshness(Sequence, currentTick: 60_000));
    }
}
