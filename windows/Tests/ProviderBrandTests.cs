// Tests/ProviderBrandTests.cs — la marque du prestataire (§7.18.11).
//
// Pourquoi ces tests existent : c'est ici que se décide ce que l'utilisateur croira de
// l'identité de son interlocuteur. Une erreur ne casse rien — elle MENT, en silence, sur
// une capture d'écran comme dans une bulle épinglée. Le défaut à empêcher est nommé à
// l'Annexe D 167 : router la marque sur le seul `ai.provider` poserait la fleur d'OpenAI
// sur un Mistral, puisque `openai-compat` couvre six préréglages.
//
// La fonction est pure (deux chaînes en entrée) : aucun réglage sur disque, aucun réseau,
// aucune fenêtre.
using VoxLocal.Models;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

public class ProviderBrandTests
{
    private const string Compat = OpenAiCompatProvider.ProviderId;

    /// <summary>Le seul préréglage dont le logo a été vérifié (§7.18.6). En allonger la
    /// liste est une décision de spec, pas une retouche de test.</summary>
    private static readonly string[] SeulPrereglageAvecLogoVerifie = { "openai" };

    // ─── Le prestataire de référence, et le repli qui le protège ─────────────

    [Fact]
    public void Anthropic_Donne_Claude()
    {
        var marque = ProviderBrand.Of(AnthropicApiProvider.ProviderId, null);
        Assert.Equal(BrandKind.Claude, marque.Kind);
        Assert.Equal("Claude", marque.Name);
    }

    /// <summary>§7.18.2 : un <c>settings.json</c> qui ignore <c>ai.provider</c> est une
    /// installation Anthropic. La marque suit la même règle que tout le reste — sinon un
    /// fichier d'avant le plan 27 afficherait une identité inventée.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("inconnu")]
    [InlineData("ANTHROPIC")]        // casse inattendue : comparaison ordinale, donc repli
    [InlineData("OpenAI-Compat")]    // idem — ce n'est PAS l'identifiant du compatible
    public void Prestataire_Hors_Table_Retombe_Sur_Claude(string? provider)
        => Assert.Equal(BrandKind.Claude, ProviderBrand.Of(provider, null).Kind);

    /// <summary>Le préréglage n'a aucun effet hors du prestataire compatible : sur Claude,
    /// <c>ai.compat.preset</c> traîne dans les réglages sans rien commander (§7.18.4).</summary>
    [Theory]
    [InlineData("openai")]
    [InlineData("mistral")]
    [InlineData("custom")]
    public void Sur_Anthropic_Le_Prereglage_Ne_Change_Rien(string preset)
        => Assert.Equal(BrandKind.Claude,
            ProviderBrand.Of(AnthropicApiProvider.ProviderId, preset).Kind);

    // ─── Le compatible : la marque tient au PRÉRÉGLAGE (Annexe D 167) ────────

    [Fact]
    public void Compatible_Sur_Prereglage_OpenAI_Donne_OpenAI()
    {
        var marque = ProviderBrand.Of(Compat, "openai");
        Assert.Equal(BrandKind.OpenAi, marque.Kind);
        Assert.Equal("OpenAI", marque.Name);
    }

    /// <summary>LE test de la révision : quatre préréglages sur six ne sont pas OpenAI, et
    /// aucun ne doit hériter de sa fleur.</summary>
    [Theory]
    [InlineData("mistral", "Mistral", "M")]
    [InlineData("groq", "Groq", "G")]
    [InlineData("openrouter", "OpenRouter", "O")]
    [InlineData("ollama", "Ollama (local)", "O")]
    [InlineData("custom", "Personnalisé", "P")]
    public void Compatible_Hors_OpenAI_Donne_Le_Repli_Neutre(string preset, string nom, string initiale)
    {
        var marque = ProviderBrand.Of(Compat, preset);
        Assert.Equal(BrandKind.Neutre, marque.Kind);
        Assert.Equal(nom, marque.Name);
        Assert.Equal(initiale, marque.Initial);
        Assert.Null(marque.Glyph);      // aucun tracé : un logo non vérifié ne s'invente pas
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("fournisseur-de-demain")]
    [InlineData("OPENAI")]   // casse inattendue : ordinale, donc PAS le préréglage OpenAI
    public void Compatible_Sur_Prereglage_Inconnu_Retombe_Sur_Personnalise(string? preset)
    {
        var marque = ProviderBrand.Of(Compat, preset);
        Assert.Equal(BrandKind.Neutre, marque.Kind);
        Assert.Equal(SettingsBounds.CompatPresetCustomLabel, marque.Name);
    }

    /// <summary>§2-O3 : la marque lit le libellé dans la MÊME table que la liste déroulante.
    /// Ce test tombe le jour où quelqu'un recopie un nom au lieu de l'y prendre.</summary>
    [Fact]
    public void Chaque_Prereglage_De_La_Table_Porte_Son_Propre_Libelle()
    {
        foreach (var (id, label, _) in SettingsBounds.CompatPresets)
            Assert.Equal(label, ProviderBrand.Of(Compat, id).Name);
    }

    /// <summary>Un seul préréglage a le droit à la fleur — le seul dont le logo a été
    /// vérifié (§7.18.6). Écrit comme un balayage de la table pour que l'ajout d'un
    /// préréglage demain n'échappe pas à la règle.</summary>
    [Fact]
    public void Un_Seul_Prereglage_Porte_La_Marque_OpenAI()
    {
        var avecGlyphe = SettingsBounds.CompatPresets
            .Where(p => ProviderBrand.Of(Compat, p.Id).Kind != BrandKind.Neutre)
            .Select(p => p.Id)
            .ToList();
        Assert.Equal(SeulPrereglageAvecLogoVerifie, avecGlyphe);
    }

    // ─── Les tracés ──────────────────────────────────────────────────────────

    /// <summary>Les deux marques ont un tracé NON VIDE : un `Geometry.Parse` qui aurait
    /// avalé un path tronqué rendrait une figure de surface nulle, invisible à l'écran et
    /// muette au build.</summary>
    [Theory]
    [InlineData("anthropic", null)]
    [InlineData("openai-compat", "openai")]
    public void Les_Marques_Connues_Ont_Un_Trace_Utilisable(string provider, string? preset)
    {
        var glyphe = ProviderBrand.Of(provider, preset).Glyph;
        Assert.NotNull(glyphe);
        Assert.True(glyphe!.Bounds.Width > 0, "tracé de largeur nulle");
        Assert.True(glyphe.Bounds.Height > 0, "tracé de hauteur nulle");
    }

    /// <summary>Gelés : ces tracés sont partagés par des fenêtres qui ne vivent pas toutes
    /// sur le même fil (badge, bulles, suite STA). Un Freezable non gelé lèverait à la
    /// première peinture depuis un autre fil — panne qui ne se verrait qu'à l'exécution.
    /// </summary>
    [Fact]
    public void Les_Traces_Sont_Geles()
    {
        Assert.True(ProviderBrand.Of("anthropic", null).Glyph!.IsFrozen);
        Assert.True(ProviderBrand.Of(Compat, "openai").Glyph!.IsFrozen);
        Assert.True(ProviderBrand.Of("anthropic", null).OwnBrush!.IsFrozen);
    }

    /// <summary>Seul l'astérisque a une couleur propre ; la fleur est monochrome et prend
    /// l'encre de la surface, faute de quoi elle serait fausse (§7.18.11).</summary>
    [Fact]
    public void Seule_La_Marque_Claude_Impose_Sa_Couleur()
    {
        Assert.NotNull(ProviderBrand.Of("anthropic", null).OwnBrush);
        Assert.Null(ProviderBrand.Of(Compat, "openai").OwnBrush);
        Assert.Null(ProviderBrand.Of(Compat, "mistral").OwnBrush);
    }

    // ─── La surcharge de confort ─────────────────────────────────────────────

    [Fact]
    public void La_Surcharge_Settings_Lit_Le_Couple_Complet()
    {
        var s = new Settings();
        s.Ai.Provider = Compat;
        s.Ai.Compat.Preset = "groq";
        Assert.Equal(ProviderBrand.Of(Compat, "groq"), ProviderBrand.Of(s));
    }
}
