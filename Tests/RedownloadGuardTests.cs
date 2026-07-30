// Garde du retéléchargement du modèle (§3.4, C2 — audit 29/07/2026).
//
// Le MessageBox de confirmation pompe la boucle de messages : un raccourci de dictée
// pressé pendant la boîte démarre une session sur le même fil. Avant le correctif, le
// retour de TryTransition(Loading) était ignoré et le moteur disposé sous une session
// en cours. SettingsWindow.ShouldProceedRedownload isole la décision — la seule chose
// testable ici, le reste du handler passant par un MessageBox modal et l'UI WPF.
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

public class RedownloadGuardTests
{
    /// <summary>Chemin nominal : aucune dictée en cours après la confirmation, et la
    /// transition vers Loading a été acceptée (état Idle, §4.3) → on démonte le moteur.</summary>
    [Fact]
    public void ReposEtTransitionAcceptee_OnDemonte()
    {
        Assert.True(SettingsWindow.ShouldProceedRedownload(
            sessionActiveAfterConfirm: false, transitionedToLoading: true));
    }

    /// <summary>Le défaut C2 : une dictée a démarré pendant le MessageBox. Même si la
    /// transition avait été acceptée, on abandonne — on ne dispose jamais le moteur
    /// sous une session en service.</summary>
    [Fact]
    public void DicteeDemarreePendantLaBoite_OnAbandonne()
    {
        Assert.False(SettingsWindow.ShouldProceedRedownload(
            sessionActiveAfterConfirm: true, transitionedToLoading: true));
        Assert.False(SettingsWindow.ShouldProceedRedownload(
            sessionActiveAfterConfirm: true, transitionedToLoading: false));
    }

    /// <summary>Transition refusée (l'app n'est pas au repos — §4.3 : Loading n'est
    /// atteignable que depuis Idle) : le retour, autrefois ignoré, arrête maintenant le
    /// démontage.</summary>
    [Fact]
    public void TransitionRefusee_OnAbandonne()
    {
        Assert.False(SettingsWindow.ShouldProceedRedownload(
            sessionActiveAfterConfirm: false, transitionedToLoading: false));
    }
}
