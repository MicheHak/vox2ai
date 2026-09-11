// Tests/SettingsRepairTests.cs — §10.1 « réparation nœud par nœud » (constat AST-14, part G3).
//
// Le défaut ne se voyait nulle part : `"audio": null` est un JSON parfaitement VALIDE, et
// `System.Text.Json` l'écrit sans broncher dans une propriété non-nullable à la compilation.
// `Sanitize` déréférençait, jetait, et le `catch` global de `Load` classait l'incident
// « fichier corrompu » : renommage en `.bak`, retour aux défauts, TOUS les autres réglages
// de l'utilisateur perdus — au démarrage, en silence, pour un seul nœud manquant.
//
// Ce que ces tests éprouvent, c'est donc l'inverse d'un crash : la SURVIE des réglages
// voisins, les bonnes fabriques de défauts (contrat 2), les collections filtrées sans perte
// (contrat 3), l'absence de consentement inventé (contrat 4), le vocabulaire de démonstration
// jamais réintroduit (contrat 5), les deux causes distinctes (contrat 6) et l'idempotence
// (contrat 7). Aucun réseau, aucun micro, aucune fenêtre : un dossier temporaire, un
// stockage réel mais jetable, et des réglages synthétiques (§13 — aucune donnée réelle).
using System.IO;
using System.Text.Json;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public sealed class SettingsRepairTests : IDisposable
{
    /// <summary>CA1869 : les options de désérialisation sont hissées — un
    /// `JsonSerializerOptions` neuf à chaque appel est refusé par les analyseurs.
    /// Ce sont EXACTEMENT celles de <see cref="SettingsService"/>.</summary>
    private static readonly JsonSerializerOptions JsonCamel = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>Un fichier qui abîme un peu de tout : nœuds nuls, collections nulles,
    /// éléments nuls, chaînes nulles — et DEUX réglages voisins non-défaut qui doivent
    /// tous les deux survivre.</summary>
    private const string JsonAbime = """
    {
      "version": 2,
      "audio": null,
      "transcription": null,
      "ai": null,
      "selectionRewrite": null,
      "actions": { "enabled": true, "servers": null },
      "behavior": null,
      "appearance": null,
      "bubble": null,
      "favorites": null,
      "badge": { "opacity": 0.55, "textSize": null },
      "history": { "maxEntries": 42 },
      "vocabulary": {
        "rules": [ null, { "from": "kubernétess", "to": "Kubernetes" }, { "from": "sherpaonyx", "to": null } ],
        "technicalTerms": [ null, "Parakeet", "   ", "Parakeet" ]
      }
    }
    """;

    private readonly string _dossier = Path.Combine(
        Path.GetTempPath(), "VoxLocalTests-reparation-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dossier, recursive: true); } catch (IOException) { /* au mieux */ }
        catch (UnauthorizedAccessException) { /* au mieux */ }
    }

    /// <summary>Désérialise SANS assainir : c'est l'état exact dans lequel `Load` remet
    /// l'objet avant d'appeler `Sanitize` — nœuds nuls compris.</summary>
    private static Settings Deserialiser(string json)
        => JsonSerializer.Deserialize<Settings>(json, JsonCamel)!;

    private string EcrireSettings(string json)
    {
        Directory.CreateDirectory(_dossier);
        var chemin = Path.Combine(_dossier, "settings.json");
        File.WriteAllText(chemin, json);
        return chemin;
    }

    /// <summary>Le vrai chemin de production : `Load`, son `catch` global et son repli.
    /// Le dossier est temporaire — sans lui, la suite écraserait les réglages RÉELS de qui
    /// lance la compilation (§10.1, même précaution que <c>CredentialStore</c>).</summary>
    private Settings Charger()
    {
        using var log = new Logger(_dossier);
        return new SettingsService(log, _dossier).Load();
    }

    // ─── Contrat 6 : deux causes distinctes, deux traitements ───

    [Fact]
    public void Un_noeud_nul_ne_remet_pas_les_reglages_voisins_a_zero()
    {
        var chemin = EcrireSettings(
            """{ "version": 2, "audio": null, "history": { "maxEntries": 42 }, "badge": { "opacity": 0.55 } }""");

        var s = Charger();

        // Le nœud absent est réparé avec SES défauts…
        Assert.Equal(400, s.Audio.SilenceDurationMs);
        // …et les réglages qui n'avaient rien demandé sont intacts.
        Assert.Equal(42, s.History.MaxEntries);
        Assert.Equal(0.55, s.Badge.Opacity, 3);
        // Ce n'est PAS un fichier corrompu : aucune sauvegarde, aucun repli global.
        Assert.False(File.Exists(chemin + ".bak"));
    }

    [Fact]
    public void Un_json_syntaxiquement_corrompu_garde_sa_sauvegarde_recuperable()
    {
        var chemin = EcrireSettings("{ ceci n'est pas du JSON");

        var s = Charger();

        // L'autre moitié du contrat 6 : là, le repli documenté reste le bon traitement.
        Assert.True(File.Exists(chemin + ".bak"));
        Assert.Equal(100, s.History.MaxEntries);
    }

    [Fact]
    public void Toutes_les_sections_nulles_a_la_fois_chargent_sans_rien_perdre()
    {
        EcrireSettings(JsonAbime);

        var s = Charger();

        Assert.Equal(42, s.History.MaxEntries);
        Assert.Equal(0.55, s.Badge.Opacity, 3);
        // Les deux nœuds purement locaux de l'interface sont réparés eux aussi : `bubble`
        // est déréférencé par le bornage de `MaxVisible` (§7.9.6) juste après la réparation,
        // `favorites` par le plateau (§7.17) bien plus tard, au premier Ctrl + Ctrl.
        Assert.Equal(5, s.Bubble.MaxVisible);
        Assert.True(s.Favorites.PaletteEnabled);
    }

    [Fact]
    public void Les_bulles_et_le_plateau_nuls_se_reparent_chacun_de_leur_cote()
    {
        // Retouche d'examen (11/09/2026) : `bubble` et `favorites` n'étaient éprouvés que
        // par le fichier « abîmé » collectif — un `??=` oublié sur l'un des deux y restait
        // masqué par les autres réparations. Chacun est donc repris SEUL, avec un voisin
        // non-défaut qui doit survivre.
        var bulles = Deserialiser("""{ "bubble": null, "history": { "maxEntries": 42 } }""");

        SettingsService.Sanitize(bulles);

        Assert.True(bulles.Bubble.Enabled);
        Assert.Equal(5, bulles.Bubble.MaxVisible);   // §7.9.6, borné 1..12
        Assert.Equal(42, bulles.History.MaxEntries);

        var favoris = Deserialiser("""{ "favorites": null, "badge": { "opacity": 0.55 } }""");

        SettingsService.Sanitize(favoris);

        // §7.17 : le plateau est local (aucun réseau) — son défaut vrai n'« arme » rien.
        Assert.True(favoris.Favorites.PaletteEnabled);
        Assert.Equal(0.55, favoris.Badge.Opacity, 3);
    }

    // ─── Contrat 2 : chaque défaut vient de SA fabrique, pas d'un `new()` indistinct ───

    [Fact]
    public void Un_raccourci_repare_vient_de_sa_fabrique_pas_d_un_new_indistinct()
    {
        var s = Deserialiser("""{ "selectionRewrite": null, "transcription": null }""");

        SettingsService.Sanitize(s);

        // §7.13.8 : la retouche, c'est Ctrl + ALT + ² — un `new()` rendrait le raccourci de
        // la DICTÉE, et les deux `RegisterHotKey` entreraient en conflit (§6.7), invisible
        // jusqu'au premier appui.
        Assert.Equal(0x0001u, s.SelectionRewrite.Hotkey.Modifiers & 0x0001u);   // MOD_ALT
        // §7.19.2 : la dictée continue, c'est Ctrl + é (VK 0x32), pas Ctrl + ² (VK 0xDE).
        Assert.Equal(0x32u, s.Transcription.ContinuousHotkey.VirtualKey);
        // §9.3 : le nombre de fils dépend de la MACHINE, pas du 4 de l'initialiseur.
        Assert.Equal(Math.Clamp(Environment.ProcessorCount / 2, 1, 8), s.Transcription.FinalThreads);
    }

    // ─── Contrat 3 : les collections perdent leurs nuls, jamais leurs entrées valides ───

    [Fact]
    public void Une_collection_perd_ses_elements_nuls_sans_perdre_les_valides()
    {
        var s = Deserialiser(JsonAbime);

        SettingsService.Sanitize(s);

        Assert.Equal(2, s.Vocabulary.Rules.Count);
        Assert.Contains(s.Vocabulary.Rules, r => r.From == "kubernétess" && r.To == "Kubernetes");
        // `"to": null` ne jette pas et ne fait pas disparaître la règle : il devient vide.
        Assert.Contains(s.Vocabulary.Rules, r => r.From == "sherpaonyx" && r.To.Length == 0);
        // Nul, blanc et doublon retirés ; la seule entrée réelle reste (§A4).
        Assert.Equal("Parakeet", Assert.Single(s.Vocabulary.TechnicalTerms));
    }

    [Fact]
    public void Une_liste_de_serveurs_Actions_nulle_ne_fait_pas_tomber_le_chargement()
    {
        var s = Deserialiser("""{ "actions": { "enabled": true, "servers": null }, "history": { "maxEntries": 42 } }""");

        SettingsService.Sanitize(s);

        Assert.Empty(s.Actions.Servers);
        // §7.14 : plus un seul droit ⇒ plus rien à activer — le plus restrictif gagne.
        Assert.False(s.Actions.Enabled);
        Assert.Equal(42, s.History.MaxEntries);
    }

    // ─── Contrat 4 : réparer n'arme rien ───

    [Fact]
    public void Une_reparation_n_invente_ni_consentement_ni_fonction_reseau()
    {
        var s = Deserialiser("""{ "ai": null, "behavior": null, "selectionRewrite": null, "actions": null }""");

        SettingsService.Sanitize(s);

        Assert.False(s.Ai.Enabled);                 // §7.12
        Assert.False(s.Ai.ConsentGiven);            // §7.12.1
        Assert.False(s.Ai.AutoCorrect);             // §7.15
        Assert.False(s.Ai.AttachImages);            // §7.13.9
        Assert.False(s.Ai.ImagesConsentGiven);      // §7.13.9
        Assert.False(s.Ai.Compat.SpeakAnswer);      // §7.20
        Assert.False(s.SelectionRewrite.Enabled);   // §7.13.1
        Assert.False(s.Actions.Enabled);            // §7.14.1
        // Le SEUL interrupteur réseau dont le défaut vaut vrai (§12.5) : il s'adresse à une
        // installation neuve, pas à un utilisateur existant qui l'a peut-être décoché.
        Assert.False(s.Behavior.CheckForUpdates);
    }

    // ─── Contrat 5 : le vocabulaire de démonstration reste aux installations neuves ───

    [Fact]
    public void Une_reparation_ne_reinjecte_jamais_le_vocabulaire_de_demonstration()
    {
        var s = Deserialiser("""{ "vocabulary": null, "badge": { "opacity": 0.55 } }""");

        SettingsService.Sanitize(s);

        // §9.6 : réparer avec `Settings.CreateDefault()` sèmerait les termes de démonstration
        // chez un utilisateur existant — le fuzzy se mettrait à corriger un texte qu'il
        // laissait tranquille hier.
        Assert.Empty(s.Vocabulary.TechnicalTerms);
        Assert.Empty(s.Vocabulary.Rules);
        Assert.Equal(0.55, s.Badge.Opacity, 3);
    }

    // ─── Contrat 7 : idempotence ───

    [Fact]
    public void Deux_appels_a_Sanitize_donnent_exactement_le_meme_resultat()
    {
        var s = Deserialiser(JsonAbime);

        SettingsService.Sanitize(s);
        var apresUn = JsonSerializer.Serialize(s, JsonCamel);
        SettingsService.Sanitize(s);
        var apresDeux = JsonSerializer.Serialize(s, JsonCamel);

        Assert.Equal(apresUn, apresDeux);
    }
}
