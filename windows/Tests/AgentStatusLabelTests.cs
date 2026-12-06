// Libellés de l'onglet Actions (§9.9, audit des Paramètres du 31/07/2026, constats C-4
// et C-7b, Annexe D 199).
//
// Deux fonctions PURES, testées sans charger la fenêtre :
//  - C-4 : l'état « Claude Code » porte le CHEMIN RÉSOLU (ClaudeCodeAgent.Executable)
//    dans son info-bulle — la version est retirée de l'exigence ;
//  - C-7b : une panne d'interrogation (délai, plantage du CLI) ne se lit plus comme une
//    absence de connecteur ; les deux messages sont DISTINCTS.
//
// Les attendus passent par `Loc.T` : le test vaut dans la langue d'affichage du moment.
using System.Threading;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

public class AgentStatusLabelTests
{
    [Fact]
    public void AgentDetecte_LInfoBullePorteLeCheminResolu()
    {
        const string exe = @"C:\Users\x\AppData\Roaming\npm\claude.cmd";
        var (text, tip) = SettingsWindow.AgentStatusLabel(exe);

        Assert.Equal(Loc.T("Param_Actions_ClaudeDetecte"), text);
        Assert.NotNull(tip);
        Assert.Contains(exe, tip);   // le chemin résolu est réellement montré
    }

    [Fact]
    public void AgentIntrouvable_PasDeCheminNiInfoBulle()
    {
        var (text, tip) = SettingsWindow.AgentStatusLabel(null);

        Assert.Null(tip);
        Assert.Equal(Loc.T("Param_Actions_ClaudeIntrouvable"), text);
    }

    [Fact]
    public void PanneDInterrogation_MessageDistinctDeLaListeVide()
    {
        string failure = SettingsWindow.ServersStatusMessage(failed: true, count: 0, usable: 0);
        string empty = SettingsWindow.ServersStatusMessage(failed: false, count: 0, usable: 0);

        Assert.Equal(Loc.T("Param_Actions_Statut_InterrogationImpossible"), failure);
        Assert.Equal(Loc.T("Param_Actions_Statut_AucunConnecteurConfigure"), empty);
        Assert.NotEqual(empty, failure);
    }

    [Fact]
    public void ListeNonVide_RendLeDecompte()
    {
        string message = SettingsWindow.ServersStatusMessage(failed: false, count: 3, usable: 2);

        Assert.Equal(Loc.F("Param_Actions_Statut_Connecteurs", 3, 2), message);
        Assert.Contains("3", message);
        Assert.Contains("2", message);
    }

    /// <summary>§7.14.3, Annexe D 208 — relevé à l'écran le 06/12/2026 : « MCP_DOCKER »
    /// s'affichait et s'annonçait « MCPDOCKER », le « _ » lu comme une touche d'accès. Le
    /// test monte un vrai `RadioButton` : c'est WPF qui retire la marque, pas notre code.</summary>
    [Fact]
    public void Un_connecteur_au_nom_a_tiret_bas_garde_son_nom_dans_sa_pastille()
    {
        string? announced = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var segment = new RadioButton
                {
                    Content = SettingsWindow.SegmentLabel(
                        new McpServerStatus("MCP_DOCKER", McpServerState.Connected, "✔ Connected")),
                };
                announced = UIElementAutomationPeer.CreatePeerForElement(segment).GetName();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "le fil STA ne s'est pas terminé");
        if (failure is not null) throw failure;

        Assert.Equal("MCP_DOCKER", announced);
    }
}
