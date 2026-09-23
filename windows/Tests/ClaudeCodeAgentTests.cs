// Localisation de l'exécutable `claude` — la liste ORDONNÉE des candidats (§7.14.7, piège 6).
//
// Même doctrine que `Logger.CandidatePaths` (§10.3) : la décision « où chercher » est pure et
// l'ordre EST le comportement — l'install npm globale avant le PATH, et `.cmd` avant `.exe`
// (npm pose un shim `.cmd`, pas un `.exe`). Un bouton « ⚡ Agir » invisible est une panne
// totale silencieuse (le mode de l'Annexe D 93), exactement ce qu'aucun test ne voyait tant
// que la construction vivait dans `Locate()`, noyée dans des `File.Exists`.
using System.IO;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class ClaudeCodeAgentTests
{
    [Fact]
    public void L_installation_npm_globale_est_essayee_avant_le_PATH()
    {
        // npm en tête : `npm i -g @anthropic-ai/claude-code` pose l'exécutable dans
        // `%APPDATA%\npm`, c'est le cas nominal ; le PATH n'est qu'un repli.
        var c = ClaudeCodeAgent.LocateCandidates(@"C:\Users\x\AppData\Roaming", @"C:\bin");

        Assert.Equal(4, c.Count);
        Assert.Equal(Path.Combine(@"C:\Users\x\AppData\Roaming", "npm", "claude.cmd"), c[0]);
        Assert.Equal(Path.Combine(@"C:\Users\x\AppData\Roaming", "npm", "claude.exe"), c[1]);
        Assert.Equal(Path.Combine(@"C:\bin", "claude.cmd"), c[2]);
        Assert.Equal(Path.Combine(@"C:\bin", "claude.exe"), c[3]);
    }

    [Fact]
    public void Le_shim_cmd_precede_l_exe_a_chaque_emplacement()
    {
        // Piège 6 : npm installe `claude.cmd`, jamais `claude.exe`. Inverser l'ordre
        // ferait manquer l'installation la plus courante.
        var c = ClaudeCodeAgent.LocateCandidates(@"C:\a", @"C:\b");

        Assert.EndsWith("claude.cmd", c[0]);
        Assert.EndsWith("claude.exe", c[1]);
        Assert.EndsWith("claude.cmd", c[2]);
        Assert.EndsWith("claude.exe", c[3]);
    }

    [Fact]
    public void Un_appData_vide_ou_nul_n_ajoute_aucun_candidat_npm()
    {
        // `Environment.GetFolderPath` rend "" (jamais null) si le dossier n'existe pas ;
        // la signature accepte quand même null par sûreté. Les deux cas : zéro candidat npm.
        Assert.Empty(ClaudeCodeAgent.LocateCandidates(null, null));
        Assert.Empty(ClaudeCodeAgent.LocateCandidates("", ""));

        var c = ClaudeCodeAgent.LocateCandidates("", @"C:\bin");
        Assert.Equal(2, c.Count);
        Assert.DoesNotContain(c, p => p.Contains("npm"));
    }

    [Fact]
    public void Chaque_dossier_du_PATH_donne_deux_candidats_dans_l_ordre()
    {
        var c = ClaudeCodeAgent.LocateCandidates(null, @"C:\a;C:\b");

        Assert.Equal(new[]
        {
            Path.Combine(@"C:\a", "claude.cmd"),
            Path.Combine(@"C:\a", "claude.exe"),
            Path.Combine(@"C:\b", "claude.cmd"),
            Path.Combine(@"C:\b", "claude.exe"),
        }, c);
    }

    [Fact]
    public void Une_entree_de_PATH_vide_ou_blanche_est_ignoree()
    {
        // Un PATH réel se termine souvent par « ; » (entrée vide) et porte des blancs ;
        // `Path.Combine("", "claude.cmd")` rendrait un chemin RELATIF piégeux. Une entrée
        // non vide, elle, est utilisée après `Trim` (` C:\b ` → `C:\b`).
        var c = ClaudeCodeAgent.LocateCandidates(null, @"C:\a;;   ; C:\b ");

        Assert.Equal(4, c.Count);
        Assert.Equal(Path.Combine(@"C:\a", "claude.cmd"), c[0]);
        Assert.Equal(Path.Combine(@"C:\a", "claude.exe"), c[1]);
        Assert.Equal(Path.Combine(@"C:\b", "claude.cmd"), c[2]);
        Assert.Equal(Path.Combine(@"C:\b", "claude.exe"), c[3]);
    }
}
