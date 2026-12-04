// Tests/AgentProcessLifetimeTests.cs — le registre des processus agents (C5, §7.14.4), lot B.
//
// Pourquoi ces tests existent : fermer la bulle juste après « Exécuter », ou quitter
// VoxLocal pendant une action, laissait l'arbre cmd→node→CLI orphelin (le `Kill` ne vivait
// que dans le `catch` du `WaitForExitAsync`). Le correctif ajoute un registre statique tué
// par `App.TeardownOnce`. La finalité — « aucun processus orphelin » — n'est pas atteignable
// en test unitaire sans LANCER un vrai processus, ce que la campagne interdit. Ce qui l'est,
// et ce dont dépend la sûreté du démontage : les deux aides ne lèvent JAMAIS sur un cadavre
// (« dégrader, pas mourir », §10.3) et le registre est réellement vidé.
using System.Diagnostics;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class AgentProcessLifetimeTests
{
    /// <summary>Un <see cref="Process"/> jamais démarré fait lever
    /// <see cref="Process.HasExited"/> (<c>InvalidOperationException</c> : « No process is
    /// associated with this object »). C'est exactement l'état qu'un cadavre présente au
    /// démontage — le garde de <c>TryKillTree</c> doit l'absorber.</summary>
    [Fact]
    public void TryKillTree_ne_leve_pas_sur_un_processus_jamais_demarre()
    {
        using var neverLaunched = new Process();

        // Sans le try/catch de TryKillTree, `HasExited` lève ici : ce test tomberait rouge.
        var ex = Record.Exception(() => ClaudeCodeAgent.TryKillTree(neverLaunched));

        Assert.Null(ex);
    }

    /// <summary>Ce qu'appelle <c>App.TeardownOnce</c> : tuer tout ce qui reste et vider le
    /// registre. Un processus inerte y suffit — le garde de <c>TryKillTree</c> le rend sûr,
    /// et l'invariant qui compte est que le registre finit VIDE (sinon une entrée survit à
    /// l'arrêt).</summary>
    [Fact]
    public void KillLiveProcesses_vide_le_registre_et_ne_leve_pas()
    {
        ClaudeCodeAgent.LiveProcesses.Clear();
        using var registered = new Process();
        ClaudeCodeAgent.LiveProcesses[-1] = registered;   // clé factice : jamais un PID réel

        var ex = Record.Exception(ClaudeCodeAgent.KillLiveProcesses);

        Assert.Null(ex);
        Assert.Empty(ClaudeCodeAgent.LiveProcesses);
    }
}
