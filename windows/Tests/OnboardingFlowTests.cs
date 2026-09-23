// Tests/OnboardingFlowTests.cs — la navigation du parcours de premier lancement (§17.3).
//
// `OnboardingFlow` est une fonction PURE : elle se prouve SANS fenêtre, sans micro et
// sans réseau, comme `BuildInvocation` ou `StartupRoute`. C'est exactement ce que la
// décision du §17.3 achète — si la navigation vivait dans le code-behind, chacun de ces
// cas coûterait une recette humaine.
//
// Les trois sauts conditionnels sont éprouvés DANS LES DEUX SENS : un saut qu'on ne
// teste que du côté où il se produit ne prouve rien (une fonction qui saute toujours
// passerait). D'où, pour chacun, un cas où il a lieu et un cas où il n'a pas lieu.

using System.Globalization;
using VoxLocal.Core;
using VoxLocal.Resources;
using Xunit;

namespace VoxLocal.Tests;

public class OnboardingFlowTests
{
    /// <summary>La culture neutre du catalogue, c'est-à-dire le français (§18.1).</summary>
    private static readonly CultureInfo Neutre = CultureInfo.InvariantCulture;

    /// <summary>L'état d'une machine ordinaire : modèle prêt, touche libre, pas d'IA.</summary>
    private static readonly OnboardingState Ordinaire =
        new(ModelePret: true, RaccourciEnConflit: false, IaConfiguree: false);

    // ------------------------------------------------------------- l'enchaînement nominal

    [Theory]
    [InlineData(OnboardingScreen.Bonjour, OnboardingScreen.Micro)]
    [InlineData(OnboardingScreen.Micro, OnboardingScreen.Touche)]
    [InlineData(OnboardingScreen.Touche, OnboardingScreen.Dictee)]
    [InlineData(OnboardingScreen.Dictee, OnboardingScreen.Ia)]
    [InlineData(OnboardingScreen.Ia, OnboardingScreen.Gestes)]
    [InlineData(OnboardingScreen.Gestes, OnboardingScreen.Pret)]
    public void Le_chemin_nominal_enchaine_les_sept_ecrans(OnboardingScreen courant, OnboardingScreen attendu)
        => Assert.Equal(attendu, OnboardingFlow.NextStep(courant, Ordinaire));

    [Fact]
    public void Le_dernier_ecran_est_terminal()
        => Assert.Equal(OnboardingScreen.Pret, OnboardingFlow.NextStep(OnboardingScreen.Pret, Ordinaire));

    // ------------------------------------------ saut 1 : l'attente, dans les deux sens

    [Fact]
    public void L_attente_est_sautee_quand_le_modele_est_deja_pret()
    {
        var etat = Ordinaire with { ModelePret = true };

        Assert.Equal(OnboardingScreen.Dictee, OnboardingFlow.NextStep(OnboardingScreen.Touche, etat));
    }

    [Fact]
    public void L_attente_s_intercale_quand_le_modele_n_est_pas_pret()
    {
        var etat = Ordinaire with { ModelePret = false };

        var suivant = OnboardingFlow.NextStep(OnboardingScreen.Touche, etat);

        Assert.Equal(OnboardingScreen.Attente, suivant);

        // La sortie NOMINALE de l'attente est la première dictée — mais seulement une fois
        // le modèle prêt (§17.10 point 11, révision du 14/09/2026). « Continuer » sur une
        // attente ou sur sa panne réseau saute l'essai, qui ne pourrait rien démontrer :
        // c'est le pendant exact du premier saut du §17.3.
        Assert.Equal(OnboardingScreen.Dictee,
                     OnboardingFlow.NextStep(suivant, etat with { ModelePret = true }));
        Assert.Equal(OnboardingScreen.Ia, OnboardingFlow.NextStep(suivant, etat));
    }

    // ------------------------------------------- saut 2 : le conflit, dans les deux sens

    [Fact]
    public void L_ecran_de_conflit_remplace_celui_de_la_touche_quand_l_enregistrement_a_echoue()
    {
        var etat = Ordinaire with { RaccourciEnConflit = true };

        Assert.Equal(OnboardingScreen.ConflitTouche, OnboardingFlow.NextStep(OnboardingScreen.Micro, etat));
    }

    [Fact]
    public void L_ecran_de_conflit_n_apparait_pas_quand_la_touche_est_libre()
    {
        var etat = Ordinaire with { RaccourciEnConflit = false };

        Assert.Equal(OnboardingScreen.Touche, OnboardingFlow.NextStep(OnboardingScreen.Micro, etat));
    }

    [Fact]
    public void Le_conflit_resolu_repart_exactement_comme_l_ecran_de_la_touche()
    {
        var pret = Ordinaire with { RaccourciEnConflit = true, ModelePret = true };
        var pasPret = Ordinaire with { RaccourciEnConflit = true, ModelePret = false };

        Assert.Equal(OnboardingScreen.Dictee, OnboardingFlow.NextStep(OnboardingScreen.ConflitTouche, pret));
        Assert.Equal(OnboardingScreen.Attente, OnboardingFlow.NextStep(OnboardingScreen.ConflitTouche, pasPret));
    }

    // --------------------------------------- saut 3 : « Retoucher », dans les deux sens

    [Fact]
    public void Retoucher_disparait_quand_aucune_ia_n_a_ete_configuree()
    {
        var gestes = OnboardingFlow.Gestes(Ordinaire with { IaConfiguree = false });

        // Disparaît — jamais un contrôle grisé que personne ne sait expliquer (§17.4, ⑥).
        Assert.Equal(new[] { OnboardingGesture.Dicter }, gestes);
    }

    [Fact]
    public void Retoucher_apparait_quand_une_ia_a_ete_configuree()
    {
        var gestes = OnboardingFlow.Gestes(Ordinaire with { IaConfiguree = true, RetoucheActive = true });

        Assert.Equal(new[] { OnboardingGesture.Dicter, OnboardingGesture.Retoucher }, gestes);
    }

    // ----------------------------------------------------------------------- « Passer »

    [Theory]
    [InlineData(OnboardingScreen.Bonjour)]
    [InlineData(OnboardingScreen.Micro)]
    [InlineData(OnboardingScreen.Touche)]
    [InlineData(OnboardingScreen.Attente)]
    [InlineData(OnboardingScreen.ConflitTouche)]
    [InlineData(OnboardingScreen.Dictee)]
    [InlineData(OnboardingScreen.Ia)]
    [InlineData(OnboardingScreen.Gestes)]
    public void Passer_depuis_n_importe_quel_ecran_mene_droit_au_dernier(OnboardingScreen depuis)
    {
        Assert.True(OnboardingFlow.PasserDisponible(depuis));
        Assert.Equal(OnboardingScreen.Pret, OnboardingFlow.Passer(depuis));
    }

    [Fact]
    public void Passer_n_existe_pas_sur_le_dernier_ecran()
    {
        Assert.False(OnboardingFlow.PasserDisponible(OnboardingScreen.Pret));
        Assert.Equal(OnboardingScreen.Pret, OnboardingFlow.Passer(OnboardingScreen.Pret));
    }

    // --------------------------------------------------------------- la reprise (§17.7)

    [Theory]
    [InlineData(0, OnboardingScreen.Bonjour)]
    [InlineData(2, OnboardingScreen.Touche)]
    [InlineData(3, OnboardingScreen.Dictee)]
    [InlineData(6, OnboardingScreen.Pret)]
    public void La_reprise_rend_l_ecran_de_l_etape_memorisee(int etape, OnboardingScreen attendu)
        => Assert.Equal(attendu, OnboardingFlow.Reprendre(etape));

    /// <summary>
    /// Révision du 14/09/2026 (§17.10 point 14, §10.1 point 2) : hors bornes ramène au
    /// PREMIER écran, en dessous de 0 comme au-dessus de 6. La rédaction d'origine saturait
    /// à 6 — c'est-à-dire ouvrait « C'est prêt » et faisait sauter tout le parcours en
    /// silence, sur la foi d'une valeur que cette version ne sait justement pas lire.
    /// </summary>
    [Theory]
    [InlineData(-1, OnboardingScreen.Bonjour)]
    [InlineData(int.MinValue, OnboardingScreen.Bonjour)]
    [InlineData(7, OnboardingScreen.Bonjour)]
    [InlineData(100, OnboardingScreen.Bonjour)]
    [InlineData(int.MaxValue, OnboardingScreen.Bonjour)]
    public void Une_etape_hors_bornes_est_bornee_jamais_une_exception(int etape, OnboardingScreen attendu)
        => Assert.Equal(attendu, OnboardingFlow.Reprendre(etape));

    [Fact]
    public void Une_valeur_d_ecran_inconnue_ramene_au_premier_ecran()
    {
        // Une valeur qu'aucun écran ne porte : un fichier de réglages bricolé, ou une
        // énumération élargie sans que la navigation suive. Bornée, jamais une exception.
        Assert.Equal(OnboardingScreen.Bonjour, OnboardingFlow.NextStep((OnboardingScreen)4242, Ordinaire));
    }

    [Theory]
    [InlineData(OnboardingScreen.Bonjour, 0)]
    [InlineData(OnboardingScreen.Touche, 2)]
    [InlineData(OnboardingScreen.Pret, 6)]
    // Les écrans CONDITIONNELS ne sont pas des points de reprise : ils rendent l'étape
    // nominale dont ils tiennent la place (§17.7).
    [InlineData(OnboardingScreen.Attente, 3)]
    [InlineData(OnboardingScreen.ConflitTouche, 2)]
    public void L_etape_persistee_reste_dans_les_sept_ecrans_nominaux(OnboardingScreen ecran, int attendue)
    {
        var etape = OnboardingFlow.EtapeAPersister(ecran);

        Assert.Equal(attendue, etape);
        Assert.InRange(etape, 0, 6);
        // Et elle se relit : persister puis reprendre ne perd pas l'écran nominal.
        Assert.Equal(OnboardingFlow.Reprendre(etape), OnboardingFlow.Reprendre(etape));
    }

    [Fact]
    public void Seuls_l_attente_et_le_conflit_sont_conditionnels()
    {
        Assert.True(OnboardingFlow.EstConditionnel(OnboardingScreen.Attente));
        Assert.True(OnboardingFlow.EstConditionnel(OnboardingScreen.ConflitTouche));

        foreach (var nominal in new[]
                 {
                     OnboardingScreen.Bonjour, OnboardingScreen.Micro, OnboardingScreen.Touche,
                     OnboardingScreen.Dictee, OnboardingScreen.Ia, OnboardingScreen.Gestes,
                     OnboardingScreen.Pret,
                 })
        {
            Assert.False(OnboardingFlow.EstConditionnel(nominal));
        }
    }

    // ------------------------------------------------------- le gabarit (§17.2) et ses clés

    [Theory]
    [InlineData(OnboardingScreen.Bonjour, 0)]
    [InlineData(OnboardingScreen.Micro, 1)]
    [InlineData(OnboardingScreen.Touche, 2)]
    [InlineData(OnboardingScreen.ConflitTouche, 2)]
    [InlineData(OnboardingScreen.Attente, 3)]
    [InlineData(OnboardingScreen.Dictee, 3)]
    [InlineData(OnboardingScreen.Ia, 4)]
    [InlineData(OnboardingScreen.Gestes, 5)]
    // Le dernier écran ne porte pas de point : il n'est pas une étape à parcourir.
    [InlineData(OnboardingScreen.Pret, -1)]
    public void Le_point_allume_suit_l_ecran(OnboardingScreen ecran, int attendu)
        => Assert.Equal(attendu, OnboardingFlow.PointActif(ecran));

    [Fact]
    public void Chaque_ecran_porte_trois_cles_reellement_presentes_au_catalogue()
    {
        // `Loc.T` d'une clé inconnue rend la CLÉ (§18.3) : l'écran afficherait
        // « Parcours_Micro_Titre » sans que rien ne casse — d'où cette garde, qui
        // couvre les deux cultures.
        var manquantes = new List<string>();

        foreach (var ecran in Enum.GetValues<OnboardingScreen>())
        {
            var (titre, sousTitre, bouton) = OnboardingFlow.Libelles(ecran);
            foreach (var cle in new[] { titre, sousTitre, bouton })
            {
                foreach (var culture in new[] { Neutre, new CultureInfo("en") })
                {
                    var rendu = Loc.TDans(cle, culture);
                    if (string.IsNullOrWhiteSpace(rendu) || string.Equals(rendu, cle, StringComparison.Ordinal))
                        manquantes.Add($"{ecran} · {cle} · {culture.TwoLetterISOLanguageName}");
                }
            }
        }

        Assert.True(manquantes.Count == 0, "clés absentes du catalogue : " + string.Join(" | ", manquantes));
    }

    [Fact]
    public void Le_libelle_du_raccourci_n_est_jamais_ecrit_en_dur_dans_le_gabarit()
    {
        // §17.4, ③ : sur une disposition non française, un « Ctrl + ² » codé en dur dirait
        // faux. Les deux écrans qui citent le raccourci passent donc par un trou de format.
        foreach (var ecran in new[] { OnboardingScreen.Dictee, OnboardingScreen.Pret })
        {
            var (titre, sousTitre, _) = OnboardingFlow.Libelles(ecran);
            var aTrou = Loc.TDans(titre, Neutre).Contains("{0}", StringComparison.Ordinal)
                        || Loc.TDans(sousTitre, Neutre).Contains("{0}", StringComparison.Ordinal);

            Assert.True(aTrou, $"{ecran} devrait composer le libellé du raccourci, pas l'écrire.");
        }

        // Et aucun écran ne contient le raccourci AZERTY en toutes lettres.
        foreach (var ecran in Enum.GetValues<OnboardingScreen>())
        {
            var (titre, sousTitre, bouton) = OnboardingFlow.Libelles(ecran);
            foreach (var cle in new[] { titre, sousTitre, bouton })
                Assert.DoesNotContain("²", Loc.TDans(cle, Neutre), StringComparison.Ordinal);
        }
    }
}
