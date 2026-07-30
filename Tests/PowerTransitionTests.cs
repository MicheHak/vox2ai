// Tests/PowerTransitionTests.cs — la veille (§5.1.8, correction v1.3, Annexe D 154).
//
// Pourquoi ces tests existent : le canal `RegisterSuspendResumeNotification` livrait
// PBT_APMSUSPEND depuis la v1.2 — la spec le NOMMAIT — mais WndProc ne filtrait que les
// deux reprises. Personne ne l'a vu pendant trois versions, parce qu'un `if` qui oublie
// une valeur ne produit aucun symptôme visible : il ne se passe simplement rien. Le
// classement est donc sorti de WndProc (qui exige une fenêtre message-only et une boucle
// de messages, donc intestable) en fonction pure, et voici son filet.
//
// Ce qui se joue : c'est cette fonction qui décide qu'une dictée en cours est JETÉE. Se
// tromper d'un sens la ferait injecter le fragment d'avant-veille dans une fenêtre au
// hasard ; se tromper de l'autre laisserait le badge et le hook clavier posés pendant
// toute la veille.
//
// Aucun de ces tests n'ouvre de fenêtre, ne touche au micro ni au système.
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class PowerTransitionTests
{
    // Les valeurs sont écrites EN DUR, jamais reprises de Win32 : un test qui relit la
    // constante qu'il vérifie passe même si elle est fausse. Source : winuser.h.
    private const long PbtApmSuspend = 0x0004;
    private const long PbtApmResumeSuspend = 0x0007;
    private const long PbtApmResumeAutomatic = 0x0012;

    [Fact]
    public void La_suspension_demande_d_annuler()
    {
        Assert.Equal(PowerTransition.Suspending, HotkeyManager.ClassifyPowerEvent(PbtApmSuspend));
    }

    [Theory]
    [InlineData(PbtApmResumeAutomatic)]
    [InlineData(PbtApmResumeSuspend)]
    public void Les_deux_reprises_restent_des_reprises(long wParam)
    {
        // Non-régression : le comportement v1.2 ne doit pas avoir bougé en ajoutant la
        // suspension — une reprise ne doit surtout pas se mettre à annuler.
        Assert.Equal(PowerTransition.Resumed, HotkeyManager.ClassifyPowerEvent(wParam));
    }

    [Theory]
    [InlineData(0x0000L)]           // valeur nulle
    [InlineData(0x000AL)]           // PBT_APMPOWERSTATUSCHANGE — passage sur batterie
    [InlineData(0x0012L + 1)]       // juste après la plus grande valeur connue
    [InlineData(0x0004L - 1)]       // PBT_APMQUERYSTANDBY, obsolète depuis Vista
    [InlineData(0x8013L)]           // PBT_POWERSETTINGCHANGE
    public void Tout_le_reste_est_ignore(long wParam)
    {
        // Le canal livre aussi des événements d'alimentation sans rapport. Les traiter
        // comme une suspension annulerait des dictées au moment où l'on débranche le
        // secteur — le genre de défaut qu'on met des semaines à relier à sa cause.
        Assert.Equal(PowerTransition.Ignored, HotkeyManager.ClassifyPowerEvent(wParam));
    }

    [Fact]
    public void La_constante_de_suspension_vaut_bien_0x0004()
    {
        // Garde DISCRIMINANTE du lot : c'est l'oubli d'origine. Si la constante dérivait,
        // les tests ci-dessus continueraient de passer en testant la mauvaise valeur, et
        // la veille redeviendrait silencieusement non traitée — exactement la panne v1.2.
        Assert.Equal(PowerTransition.Suspending, HotkeyManager.ClassifyPowerEvent(4));
        Assert.NotEqual(PowerTransition.Suspending, HotkeyManager.ClassifyPowerEvent(5));
    }
}
