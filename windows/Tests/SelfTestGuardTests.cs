// Tests/SelfTestGuardTests.cs — les auto-tests facturés restent Anthropic (§7.18.8),
// lot F du plan 27.
//
// Ce qui est vérifié ici, et rien d'autre : la GARDE, c'est-à-dire ce qui décide qu'un
// appel facturé partira ou non. Elle est pure (`SelfTestGuard.IsSupported`) et les deux
// harnais la consultent AVANT la clé et avant tout réseau — c'est la doctrine des
// fonctions de décision testables sans réseau (Annexe D 92-93).
//
// Aucun octet ne quitte la machine : les trois cas s'arrêtent tous sur un code 2, et la
// façade est construite SANS aucun prestataire enregistré.
using System.IO;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class SelfTestGuardTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly SettingsService _settings;
    private readonly CredentialStore _credentials;
    private readonly AiRewriteService _facade;

    public SelfTestGuardTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        // Jamais Load() ni Save() : on part des défauts, et le magasin de clés pointe sur
        // un dossier jetable — la clé réelle de l'utilisateur n'est ni lue ni touchée.
        _settings = new SettingsService(_log);
        _credentials = new CredentialStore(_log, _dir);
        _facade = new AiRewriteService(_log, _settings, _credentials);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        // CA1816 : neutraliser le finaliseur d'un éventuel dérivé (motif des tests voisins).
        GC.SuppressFinalize(this);
    }

    private string Rapport(string nom) => Path.Combine(_dir, nom);

    // ─── §7.18.8 : la garde pure, sur les deux prestataires ──────────────────

    [Fact]
    public void IsSupported_vrai_sur_anthropic()
    {
        var s = new Settings();
        s.Ai.Provider = AnthropicApiProvider.ProviderId;

        Assert.True(SelfTestGuard.IsSupported(s));
    }

    [Fact]
    public void IsSupported_faux_sur_le_prestataire_compatible()
    {
        var s = new Settings();
        s.Ai.Provider = OpenAiCompatProvider.ProviderId;

        Assert.False(SelfTestGuard.IsSupported(s));
    }

    [Fact]
    public void IsSupported_vrai_par_defaut_sur_un_reglage_neuf()
    {
        // Non-régression du parc : un settings.json d'avant la campagne n'a pas de
        // `ai.provider`, il vaut donc `anthropic` — les auto-tests continuent de tourner.
        Assert.True(SelfTestGuard.IsSupported(new Settings()));
    }

    // ─── §7.18.8 : les deux harnais s'arrêtent AVANT le réseau ───────────────

    [Fact]
    public void Correction_refusee_sur_le_prestataire_compatible()
    {
        _settings.Current.Ai.Provider = OpenAiCompatProvider.ProviderId;
        _settings.Current.Ai.Enabled = true;
        var chemin = Rapport("correction.md");

        var code = CorrectionSelfTest.Run(_facade, _settings, _credentials, chemin);

        Assert.Equal(2, code);
        Assert.Contains(SelfTestGuard.MessageRefus, File.ReadAllText(chemin), StringComparison.Ordinal);
    }

    [Fact]
    public void Puissance_refusee_sur_le_prestataire_compatible()
    {
        _settings.Current.Ai.Provider = OpenAiCompatProvider.ProviderId;
        _settings.Current.Ai.Enabled = true;
        var chemin = Rapport("puissance.md");

        var code = PowerSelfTest.Run(_facade, _settings, _credentials, chemin);

        Assert.Equal(2, code);
        Assert.Contains(SelfTestGuard.MessageRefus, File.ReadAllText(chemin), StringComparison.Ordinal);
    }

    [Fact]
    public void Le_refus_tient_en_une_ligne()
    {
        // « un message d'une ligne » (§7.18.8) : le rapport se lit dans une console, pas
        // dans un éditeur. Un retour à la ligne dans le message le couperait en deux.
        Assert.DoesNotContain(SelfTestGuard.MessageRefus, char.IsControl);
    }

    [Fact]
    public void Sur_anthropic_c_est_l_absence_de_cle_qui_arrete_pas_la_garde()
    {
        // Le miroir du cas précédent : sur le prestataire pris en charge, la garde laisse
        // passer et c'est la vérification HISTORIQUE (pas de clé) qui rend le code 2. Sans
        // cette assertion, une garde qui refuserait TOUT passerait les tests ci-dessus.
        _settings.Current.Ai.Provider = AnthropicApiProvider.ProviderId;
        _settings.Current.Ai.Enabled = true;
        var chemin = Rapport("anthropic.md");

        var code = CorrectionSelfTest.Run(_facade, _settings, _credentials, chemin);
        var rapport = File.ReadAllText(chemin);

        Assert.Equal(2, code);
        Assert.DoesNotContain(SelfTestGuard.MessageRefus, rapport, StringComparison.Ordinal);
        Assert.Contains("Aucune clé API", rapport, StringComparison.Ordinal);
    }
}
