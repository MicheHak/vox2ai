// Tests/ImageSettingsUiTests.cs — §7.13.9 (plan 28, lot G) : la carte « Images » de
// l'onglet IA. Les deux textes qui NOMMENT le destinataire et la règle de visibilité de
// la case d'attestation sont des fonctions PURES : elles se vérifient sans ouvrir la
// fenêtre, comme les consentements du §7.18.8 (doctrine `BuildInvocation`, Annexe D 92-93).
using System;
using VoxLocal.Models;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

public class ImageSettingsUiTests
{
    // ─── Les textes (§7.13.9, décision §2.5-19 ; §7.18.8) ───────────────────────────

    /// <summary>Un consentement qui annonce le mauvais destinataire n'est pas un
    /// consentement : les deux textes de la carte nomment le prestataire CHOISI, par son
    /// nom d'affichage.</summary>
    [Fact]
    public void Les_textes_image_nomment_le_prestataire_choisi()
    {
        const string claude = AnthropicApiProvider.ProviderDisplayName;
        const string autre = OpenAiCompatProvider.ProviderDisplayName;

        foreach (var texte in new[]
                 {
                     SettingsWindow.TexteConsentementImages(AnthropicApiProvider.ProviderId),
                     SettingsWindow.LegendeImages(AnthropicApiProvider.ProviderId),
                 })
        {
            Assert.Contains(claude, texte, StringComparison.Ordinal);
            Assert.DoesNotContain(autre, texte, StringComparison.Ordinal);
        }

        foreach (var texte in new[]
                 {
                     SettingsWindow.TexteConsentementImages(OpenAiCompatProvider.ProviderId),
                     SettingsWindow.LegendeImages(OpenAiCompatProvider.ProviderId),
                 })
        {
            Assert.Contains(autre, texte, StringComparison.Ordinal);
            // Le point qui compte : plus une trace du destinataire d'origine.
            Assert.DoesNotContain("Anthropic", texte, StringComparison.Ordinal);
        }
    }

    /// <summary>§7.18.2 — même repli que partout : identifiant absent, vide ou inconnu ⇒
    /// installation Anthropic. Un texte qui envoie des PIXELS ne reste jamais sans
    /// destinataire nommé.</summary>
    [Fact]
    public void Un_prestataire_inconnu_nomme_le_prestataire_de_reference()
    {
        foreach (var id in new string?[] { null, "", "  ", "ANTHROPIC", "inconnu" })
        {
            Assert.Contains(AnthropicApiProvider.ProviderDisplayName,
                SettingsWindow.TexteConsentementImages(id), StringComparison.Ordinal);
            Assert.Contains(AnthropicApiProvider.ProviderDisplayName,
                SettingsWindow.LegendeImages(id), StringComparison.Ordinal);
        }
    }

    /// <summary>Décision §2.5-19 : le consentement image est DISTINCT des deux autres, et
    /// il le doit — celui du §7.12.4 promet « Rien d'autre ne sort jamais ». Un texte
    /// recopié de l'un des deux autres serait une promesse fausse.</summary>
    [Fact]
    public void Le_consentement_image_est_un_texte_distinct_des_deux_autres()
    {
        var image = SettingsWindow.TexteConsentementImages(AnthropicApiProvider.ProviderId);

        Assert.NotEqual(SettingsWindow.TexteConsentementRetouche(AnthropicApiProvider.ProviderId), image);
        Assert.NotEqual(SettingsWindow.TexteConsentementCorrection(AnthropicApiProvider.ProviderId), image);
        Assert.DoesNotContain("Rien d'autre ne sort jamais", image, StringComparison.Ordinal);
        Assert.DoesNotContain("Rien d'autre ne sort jamais",
            SettingsWindow.LegendeImages(AnthropicApiProvider.ProviderId), StringComparison.Ordinal);
        // Ce qui change par rapport aux deux autres : ce ne sont plus des caractères qui
        // sortent (§13).
        Assert.Contains("PIXELS", image, StringComparison.Ordinal);
    }

    /// <summary>§2.5-20 — la promesse s'arrête où le produit s'arrête : la légende dit que
    /// l'image n'est écrite nulle part par VoxLocal, ET qu'elle est déjà dans l'historique
    /// Win+V de Windows. Promettre plus serait mentir.</summary>
    [Fact]
    public void La_legende_image_borne_la_promesse_de_confidentialite()
    {
        var legende = SettingsWindow.LegendeImages(AnthropicApiProvider.ProviderId);

        Assert.Contains("disque", legende, StringComparison.Ordinal);
        Assert.Contains("journal", legende, StringComparison.Ordinal);
        Assert.Contains("Win+V", legende, StringComparison.Ordinal);
    }

    // ─── La visibilité de l'attestation (§7.18.6, décision §2.4-15) ─────────────────

    /// <summary>La case n'apparaît QUE sur le prestataire compatible, et seulement hors
    /// des préréglages dont la documentation a été vérifiée. Sur `anthropic`, jamais :
    /// la capacité y est acquise.</summary>
    [Fact]
    public void L_attestation_est_masquee_sur_le_prestataire_de_reference()
    {
        foreach (var preset in new[] { "openai", "mistral", "groq", "ollama", "custom" })
            Assert.False(SettingsWindow.AttestationImagesVisible(
                AnthropicApiProvider.ProviderId, preset));

        // Repli du §7.18.2 : tout ce qui n'est pas le compatible est Anthropic.
        foreach (var id in new string?[] { null, "", "inconnu", "ANTHROPIC" })
            Assert.False(SettingsWindow.AttestationImagesVisible(id, "mistral"));
    }

    /// <summary>Le cœur de la tâche : masquée sur le préréglage OpenAI (seul vérifié le
    /// 31/08/2026), visible partout ailleurs sur le compatible — là où l'utilisateur seul
    /// peut répondre.</summary>
    [Fact]
    public void L_attestation_suit_exactement_la_capacite_du_prereglage()
    {
        foreach (var preset in new string?[] { "openai", "mistral", "groq", "openrouter",
                                               "ollama", "custom", null, "" })
        {
            // Une seule source de vérité : la table vérifiée du §7.18.6. Si un préréglage
            // y devient « vrai », la case disparaît du même geste.
            bool attendu = !SettingsBounds.CompatPresetSupportsImages(preset);
            Assert.Equal(attendu, SettingsWindow.AttestationImagesVisible(
                OpenAiCompatProvider.ProviderId, preset));
        }

        // Explicite, pour que la régression saute aux yeux si la table changeait :
        Assert.False(SettingsWindow.AttestationImagesVisible(OpenAiCompatProvider.ProviderId, "openai"));
        Assert.True(SettingsWindow.AttestationImagesVisible(OpenAiCompatProvider.ProviderId, "mistral"));
    }
}
