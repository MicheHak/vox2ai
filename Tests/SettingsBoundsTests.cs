// Tests/SettingsBoundsTests.cs — §2-O3 (audit du 29/07/2026) : le point unique des bornes,
// formules et défauts qui vivaient en double/triple exemplaire. Fonctions PURES : aucun
// réseau, aucun micro, aucune fenêtre. La discrimination se prouve en mutant une constante
// de `SettingsBounds` (le défaut O3 exact : une copie corrigée, pas les autres).
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class SettingsBoundsTests
{
    // ─── §9.4 : taille de police du badge (deux appelants : badge + aperçu Apparence) ───

    [Theory]
    [InlineData("Petite", 12.0)]
    [InlineData("Grande", 16.0)]
    [InlineData("Moyenne", 14.0)]   // libellé « moyenne » explicite
    [InlineData("", 14.0)]          // inconnu → défaut
    [InlineData(null, 14.0)]        // null → défaut
    public void BadgeFontSize_mappe_chaque_libelle(string? libelle, double attendu)
        => Assert.Equal(attendu, SettingsBounds.BadgeFontSize(libelle));

    // ─── §4.4 : plancher de l'arrêt automatique (deux appelants : Sanitize + fenêtre) ───

    [Fact]
    public void AutoStopFloor_ajoute_la_marge_puis_plafonne()
    {
        Assert.Equal(1000, SettingsBounds.AutoStopFloor(400));   // 400 + 600, sous le plafond
        Assert.Equal(5000, SettingsBounds.AutoStopFloor(4400));  // 4400 + 600 = 5000 pile
        Assert.Equal(5000, SettingsBounds.AutoStopFloor(4600));  // 5200 écrêté à 5000
    }

    // ─── §7.9.6 : plafond du nombre de bulles (trois appelants) ───

    [Theory]
    [InlineData(0, 1)]      // sous la borne basse
    [InlineData(1, 1)]
    [InlineData(5, 5)]      // dans la plage
    [InlineData(12, 12)]
    [InlineData(999, 12)]   // au-dessus de la borne haute
    public void ClampMaxVisible_borne_entre_1_et_12(int entree, int attendu)
        => Assert.Equal(attendu, SettingsBounds.ClampMaxVisible(entree));

    // ─── §7.12/§7.15 : modèles par défaut, déclarés une fois ───

    [Fact]
    public void Les_modeles_par_defaut_valent_ce_qu_ils_valaient()
    {
        Assert.Equal("claude-sonnet-5", SettingsBounds.DefaultModel);
        Assert.Equal("claude-haiku-4-5", SettingsBounds.DefaultAutoCorrectModel);
    }

    // ─── Le point unique EST bien celui que lisent les appelants ───

    [Fact]
    public void Les_defauts_du_modele_de_reglages_lisent_le_point_unique()
    {
        // Settings initialise ses propriétés via les mêmes constantes (§2-O3) : le témoin
        // qu'un seul endroit fait foi côté valeurs par défaut.
        var s = Settings.CreateDefault();
        Assert.Equal(SettingsBounds.DefaultModel, s.Ai.Model);
        Assert.Equal(SettingsBounds.DefaultAutoCorrectModel, s.Ai.AutoCorrectModel);
    }

    [Fact]
    public void Sanitize_borne_et_calcule_via_le_point_unique()
    {
        // Appel DIRECT de l'assainissement (jamais via Load : le chemin settings.json est
        // fixe). MaxVisible hors plage et arrêt auto ≤ silence : les deux doublons O3
        // exercés en un tour, comparés à ce que le point unique calcule.
        var s = Settings.CreateDefault();
        s.Bubble.MaxVisible = 999;                  // au-delà du plafond
        s.Audio.SilenceDurationMs = 1200;
        s.Transcription.AutoStopSilenceMs = 500;    // ≤ silence après clamp (→ 1000) → plancher
        SettingsService.Sanitize(s);

        Assert.Equal(SettingsBounds.BubbleMaxVisibleMax, s.Bubble.MaxVisible);
        Assert.Equal(SettingsBounds.AutoStopFloor(1200), s.Transcription.AutoStopSilenceMs);
    }
}
