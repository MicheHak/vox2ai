// Tests/CompatPowerScaleTests.cs — l'échelle du prestataire compatible et le refus des
// saisies à forme de clé (§7.16.2, §7.18.4, §7.18.6 — révision du 28/08/2026, Annexe D 164).
//
// Ce que ce fichier protège : sur le préréglage OpenAI, l'utilisateur ne fait que COLLER SA
// CLÉ — les modèles sont pré-remplis et la molette commande le cran, comme chez Claude. Et
// une clé collée au mauvais endroit n'atteint ni settings.json ni le journal. Tout est en
// fonctions pures ; rien n'atteint le réseau.
using System.Text.Json;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class CompatPowerScaleTests
{
    // ─── 1. Les saisies à forme de clé (§7.18.6, §7.18.5) ───

    [Theory]
    [InlineData("sk-proj-abcdefghijklmnop", true)]                          // OpenAI
    [InlineData("sk-ant-api03-xxxx", true)]                                  // Anthropic
    [InlineData("sk-or-v1-xxxx", true)]                                      // OpenRouter
    [InlineData("gsk_abcdefgh", true)]                                       // Groq
    [InlineData("AIzaSyD-abcdefghijklmnopqrstuvwxyz0123456", true)]          // Google
    [InlineData("0123456789abcdef0123456789abcdef", true)]                    // 32 car. nus : une clé Mistral
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0", true)]  // 49 car. nus
    [InlineData("0123456789abcdef0123456789abcde", false)]                    // 31 car. nus : sous le seuil
    [InlineData("fournisseur/" + "rrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrrr", false)]   // long mais structuré
    [InlineData("gpt-5.6-terra", false)]
    [InlineData("openai/gpt-oss-120b", false)]
    [InlineData("mistral-small-latest", false)]
    [InlineData("anthropic/claude-3.5-sonnet-20241022", false)]              // OpenRouter, long mais légitime
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void LooksLikeSecret_reconnait_la_forme_d_une_cle(string? saisie, bool attendu)
        => Assert.Equal(attendu, SettingsBounds.LooksLikeSecret(saisie));

    [Fact]
    public void Le_journal_masque_un_modele_a_forme_de_cle()
    {
        Assert.Equal(SettingsBounds.MaskedModelLabel, SettingsBounds.MaskModelForLog("sk-proj-abcdef"));
        Assert.Equal(SettingsBounds.MaskedModelLabel, SettingsBounds.MaskModelForLog("gsk_abcdef"));
        Assert.Equal("gpt-5.6-luna", SettingsBounds.MaskModelForLog("  gpt-5.6-luna "));
        Assert.Equal("", SettingsBounds.MaskModelForLog(null));
    }

    [Fact]
    public void Sanitize_vide_un_modele_a_forme_de_cle_et_remet_le_defaut_du_prereglage()
    {
        // Le scénario exact de la recette du 28/08 : la clé collée dans « Modèle ».
        var s = Settings.CreateDefault();
        s.Ai.Provider = OpenAiCompatProvider.ProviderId;
        s.Ai.Compat.Preset = "openai";
        s.Ai.Compat.Model = "sk-proj-collee-par-erreur-dans-le-mauvais-champ";
        s.Ai.Compat.FastModel = "gsk_collee-aussi";
        s.Ai.Compat.Effort = "bidon";
        SettingsService.Sanitize(s);

        Assert.Equal("gpt-5.6-terra", s.Ai.Compat.Model);
        Assert.Equal("gpt-5.6-luna", s.Ai.Compat.FastModel);
        Assert.Equal("medium", s.Ai.Compat.Effort);
        // Rien de ce qui a la forme d'une clé ne survit dans les réglages.
        Assert.False(SettingsBounds.LooksLikeSecret(s.Ai.Compat.Model));
        Assert.False(SettingsBounds.LooksLikeSecret(s.Ai.Compat.FastModel));
    }

    [Fact]
    public void Sanitize_laisse_vide_un_prereglage_sans_defaut()
    {
        var s = Settings.CreateDefault();
        s.Ai.Compat.Preset = "ollama";
        s.Ai.Compat.Model = "sk-pas-un-modele";
        SettingsService.Sanitize(s);
        Assert.Equal("", s.Ai.Compat.Model);
        Assert.Equal("", s.Ai.Compat.FastModel);

        // Et un modèle légitime saisi à la main reste tel quel : le défaut ne s'impose pas.
        s.Ai.Compat.Model = "llama3.2";
        SettingsService.Sanitize(s);
        Assert.Equal("llama3.2", s.Ai.Compat.Model);
    }

    [Fact]
    public void Sanitize_pre_remplit_les_defauts_verifies_d_un_prereglage()
    {
        var s = Settings.CreateDefault();
        s.Ai.Compat.Preset = "groq";
        SettingsService.Sanitize(s);
        Assert.Equal("openai/gpt-oss-120b", s.Ai.Compat.Model);
        Assert.Equal("openai/gpt-oss-20b", s.Ai.Compat.FastModel);

        // Un modèle saisi par l'utilisateur n'est JAMAIS écrasé par le défaut.
        s.Ai.Compat.Model = "llama-3.3-70b-versatile";
        SettingsService.Sanitize(s);
        Assert.Equal("llama-3.3-70b-versatile", s.Ai.Compat.Model);
    }

    [Theory]
    [InlineData("openai", "gpt-5.6-terra", "gpt-5.6-luna")]
    [InlineData("mistral", "mistral-small-latest", "mistral-small-latest")]
    [InlineData("groq", "openai/gpt-oss-120b", "openai/gpt-oss-20b")]
    [InlineData("openrouter", "", "")]
    [InlineData("ollama", "", "")]
    [InlineData("custom", "", "")]
    [InlineData(null, "", "")]
    public void Les_defauts_d_un_prereglage_sont_ceux_verifies_le_28_08(string? preset, string modele, string rapide)
    {
        var (m, r) = SettingsBounds.CompatPresetDefaultModels(preset);
        Assert.Equal(modele, m);
        Assert.Equal(rapide, r);
    }

    // ─── 2. L'échelle OpenAI (§7.16.2) ───

    [Fact]
    public void Seul_le_prereglage_openai_porte_une_echelle()
    {
        Assert.True(AiPower.HasCompatScale("openai"));
        foreach (var p in new[] { "mistral", "groq", "openrouter", "ollama", "custom", "", null })
            Assert.False(AiPower.HasCompatScale(p));
    }

    /// <summary>L'invariant qui rend la déduction sûre (Annexe D 120), transposé : le cran
    /// n'est jamais stocké, il se déduit de la paire — et la paire de chaque cran redonne
    /// le cran.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Le_cran_openai_se_deduit_de_sa_propre_paire(int n)
    {
        var r = AiPower.CompatRung("openai", n);
        Assert.Equal(n, r.Level);
        Assert.Equal(n, AiPower.CompatLevelOf("openai", r.Model, r.Effort));
        // Modèles à raisonnement : l'effort part TOUJOURS, même au cran 1.
        Assert.NotNull(r.Effort);
        Assert.False(SettingsBounds.LooksLikeSecret(r.Model));
    }

    [Fact]
    public void Le_cran_3_openai_est_terra_effort_moyen_et_c_est_le_defaut_du_prereglage()
    {
        var r = AiPower.CompatRung("openai", 3);
        Assert.Equal("gpt-5.6-terra", r.Model);
        Assert.Equal("medium", r.Effort);

        // Coller la clé suffit : les défauts du préréglage SONT le cran 3.
        var (modele, _) = SettingsBounds.CompatPresetDefaultModels("openai");
        Assert.Equal(3, AiPower.CompatLevelOf("openai", modele, "medium"));
    }

    [Fact]
    public void Une_paire_hors_echelle_retombe_sur_le_cran_le_plus_proche()
    {
        Assert.Equal(3, AiPower.CompatLevelOf("openai", "gpt-5.4-mini", "medium"));   // modèle inconnu ⇒ le milieu
        Assert.Equal(2, AiPower.CompatLevelOf("openai", "gpt-5.6-luna", "xhigh"));    // effort rabattu sur high ⇒ cran 2
        Assert.Equal(5, AiPower.CompatLevelOf("openai", "GPT-5.6-SOL", "high"));     // casse indifférente
        Assert.Equal(AiPower.DefaultLevel, AiPower.CompatLevelOf("ollama", "llama3.2", "high"));
        Assert.Equal("", AiPower.CompatRung("ollama", 5).Model);                       // cran neutre, jamais un modèle Claude
    }

    [Fact]
    public void Appliquer_un_cran_ecrit_la_paire_compatible_et_rien_d_autre()
    {
        var compat = new CompatProviderSettings
        {
            Preset = "openai", Model = "gpt-5.6-terra", Effort = "medium", FastModel = "gpt-5.6-luna",
        };
        Assert.False(AiPower.CompatApply(compat, 3));   // déjà là : rien à écrire

        Assert.True(AiPower.CompatApply(compat, 5));
        Assert.Equal("gpt-5.6-sol", compat.Model);
        Assert.Equal("high", compat.Effort);
        Assert.Equal("gpt-5.6-luna", compat.FastModel);   // la molette n'emporte JAMAIS la correction (§7.15.3)

        var sansEchelle = new CompatProviderSettings { Preset = "groq", Model = "openai/gpt-oss-120b" };
        Assert.False(AiPower.CompatApply(sansEchelle, 5));
        Assert.Equal("openai/gpt-oss-120b", sansEchelle.Model);
    }

    [Fact]
    public void Les_surcharges_reglages_suivent_le_prestataire_en_service()
    {
        var s = Settings.CreateDefault();   // anthropic, Sonnet 5 · medium
        Assert.True(AiPower.HasScaleFor(s.Ai));
        Assert.Equal(3, AiPower.CurrentLevel(s.Ai));

        s.Ai.Provider = OpenAiCompatProvider.ProviderId;
        s.Ai.Compat.Preset = "openai";
        Assert.True(AiPower.ApplyFor(s.Ai, 5));
        Assert.Equal(5, AiPower.CurrentLevel(s.Ai));
        Assert.Equal("gpt-5.6-sol", AiPower.RungFor(s.Ai, 5).Model);
        var paire = AiPower.PairFor(s.Ai);
        Assert.Equal("gpt-5.6-sol", paire.Model);
        Assert.Equal("high", paire.Effort);

        // La paire Claude n'a PAS bougé : un aller-retour entre prestataires n'écrase rien.
        Assert.Equal("claude-sonnet-5", s.Ai.Model);
        Assert.Equal("medium", s.Ai.Effort);
        Assert.Equal(3, AiPower.LevelOf(s.Ai.Model, s.Ai.Effort));

        // Un préréglage sans échelle : pas d'échelle, cran par défaut, rien d'écrit.
        s.Ai.Compat.Preset = "ollama";
        Assert.False(AiPower.HasScaleFor(s.Ai));
        Assert.Equal(AiPower.DefaultLevel, AiPower.CurrentLevel(s.Ai));
        Assert.False(AiPower.ApplyFor(s.Ai, 1));
        Assert.Null(AiPower.PairFor(s.Ai).Effort);
    }

    [Fact]
    public void La_paire_journalisee_masque_un_modele_a_forme_de_cle()
    {
        var s = Settings.CreateDefault();
        s.Ai.Provider = OpenAiCompatProvider.ProviderId;
        s.Ai.Compat.Preset = "openai";
        s.Ai.Compat.Model = "sk-proj-une-cle";   // avant Sanitize : le journal ne doit rien voir
        Assert.Equal(SettingsBounds.MaskedModelLabel, AiPower.PairFor(s.Ai).Model);
    }

    // ─── 3. Le corps de la requête sur un préréglage à échelle (§7.18.4.4) ───

    [Fact]
    public void Sur_openai_le_budget_est_max_completion_tokens_et_l_effort_part_avec_le_cran()
    {
        var corps = OpenAiCompatProvider.BuildChatBody("gpt-5.6-terra", "s", "u", 8192,
            completionTokens: true, reasoningEffort: "medium");

        using var doc = JsonDocument.Parse(corps);
        Assert.Equal(8192, doc.RootElement.GetProperty("max_completion_tokens").GetInt32());
        Assert.False(doc.RootElement.TryGetProperty("max_tokens", out _));
        Assert.Equal("medium", doc.RootElement.GetProperty("reasoning_effort").GetString());
        Assert.False(doc.RootElement.TryGetProperty("temperature", out _));
        Assert.False(doc.RootElement.TryGetProperty("response_format", out _));
    }

    [Fact]
    public void Hors_openai_ni_max_completion_tokens_ni_reasoning_effort()
    {
        Assert.True(SettingsBounds.CompatPresetUsesCompletionTokens("openai"));
        foreach (var p in new[] { "mistral", "groq", "openrouter", "ollama", "custom", null })
            Assert.False(SettingsBounds.CompatPresetUsesCompletionTokens(p));

        var groq = new CompatProviderSettings { Preset = "groq", Effort = "high" };
        Assert.Null(OpenAiCompatProvider.EffortFor(groq));
        Assert.Null(OpenAiCompatProvider.CorrectionEffortFor(groq));

        var openai = new CompatProviderSettings { Preset = "openai", Effort = "high" };
        Assert.Equal("high", OpenAiCompatProvider.EffortFor(openai));
        Assert.Equal("low", OpenAiCompatProvider.CorrectionEffortFor(openai));   // D3 : jamais celui de la molette

        // Le budget suit l'effort comme chez Claude ; sans effort, le plafond historique.
        Assert.Equal(16384, OpenAiCompatProvider.BudgetFor("high"));
        Assert.Equal(8192, OpenAiCompatProvider.BudgetFor("medium"));
        Assert.Equal(4096, OpenAiCompatProvider.BudgetFor(null));
    }
}
