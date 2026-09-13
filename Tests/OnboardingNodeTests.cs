// Tests/OnboardingNodeTests.cs — le nœud `onboarding` de settings.json (§10.1, §17.7, plan 31).
//
// Le piège de ce nœud n'est PAS le nul, c'est l'ABSENT. Tous les settings.json déjà écrits
// sur les machines du parc ignorent `onboarding` : le parcours de premier lancement n'existait
// pas quand ils ont été sauvegardés. Une fois la désérialisation finie, « absent » et « nul »
// sont indiscernables — et si l'un ou l'autre valait `completed = false`, la mise à jour
// rejouerait les sept écrans d'installation à TOUT le parc, au premier redémarrage. D'où la
// règle du §10.1 point 4, lue à l'envers de la règle générale d'AST-14 : réparer, ici, c'est
// déclarer le parcours TERMINÉ ; seule `Settings.CreateDefault()` — l'installation neuve —
// l'arme.
//
// Aucun réseau, aucun micro, aucune fenêtre : des réglages synthétiques, et pour la seule
// écriture réelle un dossier temporaire (§13 — jamais les réglages de qui lance la suite).
using System.IO;
using System.Text.Json;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public sealed class OnboardingNodeTests : IDisposable
{
    /// <summary>CA1869 : options hissées. Ce sont EXACTEMENT celles de
    /// <see cref="SettingsService"/> — le nom camelCase du nœud en dépend.</summary>
    private static readonly JsonSerializerOptions JsonCamel = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private readonly string _dossier = Path.Combine(
        Path.GetTempPath(), "VoxLocalTests-onboarding-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dossier, recursive: true); } catch (IOException) { /* au mieux */ }
        catch (UnauthorizedAccessException) { /* au mieux */ }
    }

    /// <summary>Désérialise SANS assainir : l'état exact dans lequel `Load` remet l'objet
    /// avant d'appeler `Sanitize`, nœuds nuls et nœuds absents compris.</summary>
    private static Settings Deserialiser(string json)
        => JsonSerializer.Deserialize<Settings>(json, JsonCamel)!;

    // ─── §10.1 point 4 : réparer n'est pas armer — et ici cela se lit à l'envers ───

    [Fact]
    public void Un_noeud_onboarding_nul_se_repare_en_parcours_termine()
    {
        var s = Deserialiser(
            """{ "version": 2, "onboarding": null, "history": { "maxEntries": 42 }, "badge": { "opacity": 0.55 } }""");

        SettingsService.Sanitize(s);

        // Réparé, et réparé du bon côté (§10.1 point 4).
        Assert.True(s.Onboarding.Completed);
        Assert.Equal(0, s.Onboarding.Step);
        // Réparation NŒUD PAR NŒUD : les réglages voisins n'ont rien demandé (contrat 6).
        Assert.Equal(42, s.History.MaxEntries);
        Assert.Equal(0.55, s.Badge.Opacity, 3);
    }

    [Fact]
    public void Un_settings_json_ecrit_avant_le_parcours_ne_le_rejoue_pas()
    {
        // Le cas du PARC, et le seul qui ne se voit pas en relisant le code : le nœud n'est
        // pas nul, il est ABSENT. Si le défaut de la propriété était un `new()`, sept écrans
        // d'installation s'ouvriraient sur chaque machine déjà installée.
        var s = Deserialiser("""{ "version": 2, "history": { "maxEntries": 42 } }""");

        SettingsService.Sanitize(s);

        Assert.True(s.Onboarding.Completed);
        Assert.Equal(42, s.History.MaxEntries);
    }

    [Fact]
    public void Une_installation_neuve_est_la_seule_a_armer_le_parcours()
    {
        var s = Settings.CreateDefault();

        SettingsService.Sanitize(s);

        Assert.False(s.Onboarding.Completed);
        Assert.Equal(0, s.Onboarding.Step);
    }

    [Fact]
    public void Un_parcours_interrompu_garde_son_etape_et_reste_inacheve()
    {
        // §17.7 : tuer l'application au troisième écran ne renvoie pas au premier — et
        // surtout, la réparation ne doit pas passer par là pour le déclarer terminé.
        var s = Deserialiser("""{ "onboarding": { "completed": false, "step": 3 } }""");

        SettingsService.Sanitize(s);

        Assert.False(s.Onboarding.Completed);
        Assert.Equal(3, s.Onboarding.Step);
    }

    // ─── §10.1 point 2 : une étape hors bornes est bornée, jamais une exception ───

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(3, 3)]
    [InlineData(6, 6)]
    [InlineData(7, 6)]
    [InlineData(int.MaxValue, 6)]
    [InlineData(int.MinValue, 0)]
    public void Une_etape_hors_bornes_est_ramenee_dans_l_intervalle(int ecrit, int attendu)
    {
        var s = Settings.CreateDefault();
        s.Onboarding.Step = ecrit;

        SettingsService.Sanitize(s);

        Assert.Equal(attendu, s.Onboarding.Step);
    }

    // ─── §10.1 point 5 : `Sanitize` reste idempotente ───

    [Fact]
    public void Deux_appels_a_Sanitize_donnent_exactement_le_meme_resultat()
    {
        var s = Deserialiser(
            """{ "onboarding": { "completed": false, "step": 99 }, "badge": { "opacity": 0.55 } }""");

        SettingsService.Sanitize(s);
        var apresUn = JsonSerializer.Serialize(s, JsonCamel);
        SettingsService.Sanitize(s);
        var apresDeux = JsonSerializer.Serialize(s, JsonCamel);

        Assert.Equal(apresUn, apresDeux);
    }

    // ─── Le nœud voyage vraiment par le fichier ───

    [Fact]
    public void Le_noeud_survit_a_un_aller_retour_par_settings_json()
    {
        Directory.CreateDirectory(_dossier);
        using var log = new Logger(_dossier);

        // Fichier absent ⇒ `CreateDefault` ⇒ le parcours est ARMÉ, et écrit tel quel.
        var premier = new SettingsService(log, _dossier);
        var neuf = premier.Load();
        Assert.False(neuf.Onboarding.Completed);

        // Le parcours avance puis se termine, par le chemin qui rend un `PersistResult` (§9.7).
        neuf.Onboarding.Step = 4;
        neuf.Onboarding.Completed = true;
        Assert.True(premier.Save().Succeeded);

        // Le nom camelCase du nœud fait partie du contrat : un `Onboarding` dans le fichier
        // ne serait relu par personne.
        var json = File.ReadAllText(Path.Combine(_dossier, "settings.json"));
        Assert.Contains("\"onboarding\"", json, StringComparison.Ordinal);

        var relu = new SettingsService(log, _dossier).Load();
        Assert.True(relu.Onboarding.Completed);
        Assert.Equal(4, relu.Onboarding.Step);
    }
}
