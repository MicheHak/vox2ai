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
    private static readonly CultureInfo Neutral = CultureInfo.InvariantCulture;

    /// <summary>L'état d'une machine ordinaire : modèle prêt, touche libre, pas d'IA.</summary>
    private static readonly OnboardingState Ordinary =
        new(ModelReady: true, HotkeyInConflict: false, AiConfigured: false);

    // ------------------------------------------------------------- l'enchaînement nominal

    [Theory]
    [InlineData(OnboardingScreen.Welcome, OnboardingScreen.Mic)]
    [InlineData(OnboardingScreen.Mic, OnboardingScreen.Hotkey)]
    [InlineData(OnboardingScreen.Hotkey, OnboardingScreen.Dictation)]
    [InlineData(OnboardingScreen.Dictation, OnboardingScreen.Ai)]
    [InlineData(OnboardingScreen.Ai, OnboardingScreen.Gestures)]
    [InlineData(OnboardingScreen.Gestures, OnboardingScreen.Ready)]
    public void Le_chemin_nominal_enchaine_les_sept_ecrans(OnboardingScreen current, OnboardingScreen expected)
        => Assert.Equal(expected, OnboardingFlow.NextStep(current, Ordinary));

    [Fact]
    public void Le_dernier_ecran_est_terminal()
        => Assert.Equal(OnboardingScreen.Ready, OnboardingFlow.NextStep(OnboardingScreen.Ready, Ordinary));

    // ------------------------------------------ saut 1 : l'attente, dans les deux sens

    [Fact]
    public void L_attente_est_sautee_quand_le_modele_est_deja_pret()
    {
        var state = Ordinary with { ModelReady = true };

        Assert.Equal(OnboardingScreen.Dictation, OnboardingFlow.NextStep(OnboardingScreen.Hotkey, state));
    }

    [Fact]
    public void L_attente_s_intercale_quand_le_modele_n_est_pas_pret()
    {
        var state = Ordinary with { ModelReady = false };

        var next = OnboardingFlow.NextStep(OnboardingScreen.Hotkey, state);

        Assert.Equal(OnboardingScreen.Waiting, next);

        // La sortie NOMINALE de l'attente est la première dictée — mais seulement une fois
        // le modèle prêt (§17.10 point 11, révision du 14/09/2026). « Continuer » sur une
        // attente ou sur sa panne réseau saute l'essai, qui ne pourrait rien démontrer :
        // c'est le pendant exact du premier saut du §17.3.
        Assert.Equal(OnboardingScreen.Dictation,
                     OnboardingFlow.NextStep(next, state with { ModelReady = true }));
        Assert.Equal(OnboardingScreen.Ai, OnboardingFlow.NextStep(next, state));
    }

    // ------------------------------------------- saut 2 : le conflit, dans les deux sens

    [Fact]
    public void L_ecran_de_conflit_remplace_celui_de_la_touche_quand_l_enregistrement_a_echoue()
    {
        var state = Ordinary with { HotkeyInConflict = true };

        Assert.Equal(OnboardingScreen.HotkeyConflict, OnboardingFlow.NextStep(OnboardingScreen.Mic, state));
    }

    [Fact]
    public void L_ecran_de_conflit_n_apparait_pas_quand_la_touche_est_libre()
    {
        var state = Ordinary with { HotkeyInConflict = false };

        Assert.Equal(OnboardingScreen.Hotkey, OnboardingFlow.NextStep(OnboardingScreen.Mic, state));
    }

    [Fact]
    public void Le_conflit_resolu_repart_exactement_comme_l_ecran_de_la_touche()
    {
        var ready = Ordinary with { HotkeyInConflict = true, ModelReady = true };
        var notReady = Ordinary with { HotkeyInConflict = true, ModelReady = false };

        Assert.Equal(OnboardingScreen.Dictation, OnboardingFlow.NextStep(OnboardingScreen.HotkeyConflict, ready));
        Assert.Equal(OnboardingScreen.Waiting, OnboardingFlow.NextStep(OnboardingScreen.HotkeyConflict, notReady));
    }

    // --------------------------------------- saut 3 : « Retoucher », dans les deux sens

    [Fact]
    public void Retoucher_disparait_quand_aucune_ia_n_a_ete_configuree()
    {
        var gestures = OnboardingFlow.Gestures(Ordinary with { AiConfigured = false });

        // Disparaît — jamais un contrôle grisé que personne ne sait expliquer (§17.4, ⑥).
        Assert.Equal(new[] { OnboardingGesture.Dictate }, gestures);
    }

    [Fact]
    public void Retoucher_apparait_quand_une_ia_a_ete_configuree()
    {
        var gestures = OnboardingFlow.Gestures(Ordinary with { AiConfigured = true, RewriteEnabled = true });

        Assert.Equal(new[] { OnboardingGesture.Dictate, OnboardingGesture.Rewrite }, gestures);
    }

    // ----------------------------------------------------------------------- « Passer »

    [Theory]
    [InlineData(OnboardingScreen.Welcome)]
    [InlineData(OnboardingScreen.Mic)]
    [InlineData(OnboardingScreen.Hotkey)]
    [InlineData(OnboardingScreen.Waiting)]
    [InlineData(OnboardingScreen.HotkeyConflict)]
    [InlineData(OnboardingScreen.Dictation)]
    [InlineData(OnboardingScreen.Ai)]
    [InlineData(OnboardingScreen.Gestures)]
    public void Passer_depuis_n_importe_quel_ecran_mene_droit_au_dernier(OnboardingScreen from)
    {
        Assert.True(OnboardingFlow.SkipAvailable(from));
        Assert.Equal(OnboardingScreen.Ready, OnboardingFlow.Skip(from));
    }

    [Fact]
    public void Passer_n_existe_pas_sur_le_dernier_ecran()
    {
        Assert.False(OnboardingFlow.SkipAvailable(OnboardingScreen.Ready));
        Assert.Equal(OnboardingScreen.Ready, OnboardingFlow.Skip(OnboardingScreen.Ready));
    }

    // --------------------------------------------------------------- la reprise (§17.7)

    [Theory]
    [InlineData(0, OnboardingScreen.Welcome)]
    [InlineData(2, OnboardingScreen.Hotkey)]
    [InlineData(3, OnboardingScreen.Dictation)]
    [InlineData(6, OnboardingScreen.Ready)]
    public void La_reprise_rend_l_ecran_de_l_etape_memorisee(int step, OnboardingScreen expected)
        => Assert.Equal(expected, OnboardingFlow.Resume(step));

    /// <summary>
    /// Révision du 14/09/2026 (§17.10 point 14, §10.1 point 2) : hors bornes ramène au
    /// PREMIER écran, en dessous de 0 comme au-dessus de 6. La rédaction d'origine saturait
    /// à 6 — c'est-à-dire ouvrait « C'est prêt » et faisait sauter tout le parcours en
    /// silence, sur la foi d'une valeur que cette version ne sait justement pas lire.
    /// </summary>
    [Theory]
    [InlineData(-1, OnboardingScreen.Welcome)]
    [InlineData(int.MinValue, OnboardingScreen.Welcome)]
    [InlineData(7, OnboardingScreen.Welcome)]
    [InlineData(100, OnboardingScreen.Welcome)]
    [InlineData(int.MaxValue, OnboardingScreen.Welcome)]
    public void Une_etape_hors_bornes_est_bornee_jamais_une_exception(int step, OnboardingScreen expected)
        => Assert.Equal(expected, OnboardingFlow.Resume(step));

    [Fact]
    public void Une_valeur_d_ecran_inconnue_ramene_au_premier_ecran()
    {
        // Une valeur qu'aucun écran ne porte : un fichier de réglages bricolé, ou une
        // énumération élargie sans que la navigation suive. Bornée, jamais une exception.
        Assert.Equal(OnboardingScreen.Welcome, OnboardingFlow.NextStep((OnboardingScreen)4242, Ordinary));
    }

    [Theory]
    [InlineData(OnboardingScreen.Welcome, 0)]
    [InlineData(OnboardingScreen.Hotkey, 2)]
    [InlineData(OnboardingScreen.Ready, 6)]
    // Les écrans CONDITIONNELS ne sont pas des points de reprise : ils rendent l'étape
    // nominale dont ils tiennent la place (§17.7).
    [InlineData(OnboardingScreen.Waiting, 3)]
    [InlineData(OnboardingScreen.HotkeyConflict, 2)]
    public void L_etape_persistee_reste_dans_les_sept_ecrans_nominaux(OnboardingScreen screen, int expected)
    {
        var step = OnboardingFlow.StepToPersist(screen);

        Assert.Equal(expected, step);
        Assert.InRange(step, 0, 6);
        // Et elle se relit : persister puis reprendre ne perd pas l'écran nominal.
        Assert.Equal(OnboardingFlow.Resume(step), OnboardingFlow.Resume(step));
    }

    [Fact]
    public void Seuls_l_attente_et_le_conflit_sont_conditionnels()
    {
        Assert.True(OnboardingFlow.IsConditional(OnboardingScreen.Waiting));
        Assert.True(OnboardingFlow.IsConditional(OnboardingScreen.HotkeyConflict));

        foreach (var nominal in new[]
                 {
                     OnboardingScreen.Welcome, OnboardingScreen.Mic, OnboardingScreen.Hotkey,
                     OnboardingScreen.Dictation, OnboardingScreen.Ai, OnboardingScreen.Gestures,
                     OnboardingScreen.Ready,
                 })
        {
            Assert.False(OnboardingFlow.IsConditional(nominal));
        }
    }

    // ------------------------------------------------------- le gabarit (§17.2) et ses clés

    [Theory]
    [InlineData(OnboardingScreen.Welcome, 0)]
    [InlineData(OnboardingScreen.Mic, 1)]
    [InlineData(OnboardingScreen.Hotkey, 2)]
    [InlineData(OnboardingScreen.HotkeyConflict, 2)]
    [InlineData(OnboardingScreen.Waiting, 3)]
    [InlineData(OnboardingScreen.Dictation, 3)]
    [InlineData(OnboardingScreen.Ai, 4)]
    [InlineData(OnboardingScreen.Gestures, 5)]
    // Le dernier écran ne porte pas de point : il n'est pas une étape à parcourir.
    [InlineData(OnboardingScreen.Ready, -1)]
    public void Le_point_allume_suit_l_ecran(OnboardingScreen screen, int expected)
        => Assert.Equal(expected, OnboardingFlow.ActiveDot(screen));

    [Fact]
    public void Chaque_ecran_porte_trois_cles_reellement_presentes_au_catalogue()
    {
        // `Loc.T` d'une clé inconnue rend la CLÉ (§18.3) : l'écran afficherait
        // « Parcours_Micro_Titre » sans que rien ne casse — d'où cette garde, qui
        // couvre les deux cultures.
        var missingKeys = new List<string>();

        foreach (var screen in Enum.GetValues<OnboardingScreen>())
        {
            var (title, subtitle, button) = OnboardingFlow.Labels(screen);
            foreach (var key in new[] { title, subtitle, button })
            {
                foreach (var culture in new[] { Neutral, new CultureInfo("en") })
                {
                    var rendered = Loc.TIn(key, culture);
                    if (string.IsNullOrWhiteSpace(rendered) || string.Equals(rendered, key, StringComparison.Ordinal))
                        missingKeys.Add($"{screen} · {key} · {culture.TwoLetterISOLanguageName}");
                }
            }
        }

        Assert.True(missingKeys.Count == 0, "clés absentes du catalogue : " + string.Join(" | ", missingKeys));
    }

    [Fact]
    public void Le_libelle_du_raccourci_n_est_jamais_ecrit_en_dur_dans_le_gabarit()
    {
        // §17.4, ③ : sur une disposition non française, un « Ctrl + ² » codé en dur dirait
        // faux. Les deux écrans qui citent le raccourci passent donc par un trou de format.
        foreach (var screen in new[] { OnboardingScreen.Dictation, OnboardingScreen.Ready })
        {
            var (title, subtitle, _) = OnboardingFlow.Labels(screen);
            var withHole = Loc.TIn(title, Neutral).Contains("{0}", StringComparison.Ordinal)
                        || Loc.TIn(subtitle, Neutral).Contains("{0}", StringComparison.Ordinal);

            Assert.True(withHole, $"{screen} devrait composer le libellé du raccourci, pas l'écrire.");
        }

        // Et aucun écran ne contient le raccourci AZERTY en toutes lettres.
        foreach (var screen in Enum.GetValues<OnboardingScreen>())
        {
            var (title, subtitle, button) = OnboardingFlow.Labels(screen);
            foreach (var key in new[] { title, subtitle, button })
                Assert.DoesNotContain("²", Loc.TIn(key, Neutral), StringComparison.Ordinal);
        }
    }
}
