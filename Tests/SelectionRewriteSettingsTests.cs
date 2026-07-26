// Tests des réglages de la retouche de sélection (lot 18, §7.13, §9.8).
// Ce qui est vérifié ici tient en une phrase : un settings.json d'avant le lot doit
// se relire À L'IDENTIQUE, avec la fonctionnalité éteinte — c'est le critère
// d'acceptation n°8 du plan, et le seul qu'on puisse tenir sans micro ni réseau.
using System.Text.Json;
using VoxLocal.Models;
using Xunit;

namespace VoxLocal.Tests;

public class SelectionRewriteSettingsTests
{
    // Win32 est `internal` : les constantes sont reprises ici plutôt que d'ouvrir
    // l'assembly aux tests pour deux entiers (§6.2).
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;

    /// <summary>Mêmes options que SettingsService : le camelCase fait partie du
    /// contrat de compatibilité du fichier.</summary>
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    [Fact]
    public void DesactiveParDefaut()
    {
        var s = Settings.CreateDefault();
        Assert.False(s.SelectionRewrite.Enabled);
        Assert.Equal(20_000, s.SelectionRewrite.MaxCharacters);
    }

    /// <summary>§7.13.7, piège n°4 : le défaut ajoute Alt à la touche de dictée. Sans
    /// Alt, la combinaison serait celle de la dictée et le conflit interne du §6.7
    /// interdirait l'enregistrement.</summary>
    [Fact]
    public void RaccourciParDefautAjouteAltALaDictee()
    {
        var dictation = HotkeySettings.CreateDefault();
        var selection = HotkeySettings.CreateSelectionDefault();

        Assert.Equal(dictation.VirtualKey, selection.VirtualKey);
        Assert.NotEqual(dictation.Modifiers, selection.Modifiers);
        Assert.Equal(ModAlt, selection.Modifiers & ModAlt);
        Assert.Equal(ModControl, selection.Modifiers & ModControl);
        Assert.StartsWith("Ctrl + Alt + ", selection.Display);
    }

    /// <summary>Non-régression : un settings.json écrit par la 1.2.0 ne connaît pas la
    /// section. Il doit se relire sans erreur, avec la fonctionnalité éteinte et le
    /// reste des réglages intact.</summary>
    [Fact]
    public void FichierDAvantLeLotSeRelitAvecLaFonctionnaliteEteinte()
    {
        const string json = """
            {
              "version": 2,
              "hotkey": { "modifiers": 2, "virtualKey": 222, "display": "Ctrl + ²" },
              "badge": { "enabled": true, "opacity": 0.72, "textSize": "Normal" },
              "ai": { "enabled": true, "model": "claude-sonnet-5", "timeoutSeconds": 30 },
              "behavior": { "preserveClipboard": true, "soundFeedback": true }
            }
            """;

        var loaded = JsonSerializer.Deserialize<Settings>(json, JsonOpts);

        Assert.NotNull(loaded);
        Assert.False(loaded!.SelectionRewrite.Enabled);
        Assert.Equal(20_000, loaded.SelectionRewrite.MaxCharacters);
        // Le reste n'a pas bougé
        Assert.True(loaded.Ai.Enabled);
        Assert.Equal(222u, loaded.Hotkey.VirtualKey);
        Assert.True(loaded.Behavior.PreserveClipboard);
    }

    /// <summary>La section se sérialise et se relit sans perte — un raccourci
    /// personnalisé doit survivre au redémarrage.</summary>
    [Fact]
    public void AllerRetourJson()
    {
        var s = Settings.CreateDefault();
        s.SelectionRewrite.Enabled = true;
        s.SelectionRewrite.MaxCharacters = 35_000;
        s.SelectionRewrite.Hotkey = new HotkeySettings
        {
            Modifiers = ModControl | ModAlt,
            VirtualKey = 0x52,   // R
            Display = "Ctrl + Alt + R",
        };

        var round = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(s, JsonOpts), JsonOpts);

        Assert.NotNull(round);
        Assert.True(round!.SelectionRewrite.Enabled);
        Assert.Equal(35_000, round.SelectionRewrite.MaxCharacters);
        Assert.Equal("Ctrl + Alt + R", round.SelectionRewrite.Hotkey.Display);
        Assert.Equal(0x52u, round.SelectionRewrite.Hotkey.VirtualKey);
    }
}
