// Tests/SettingsBoundsTests.cs — §2-O3 (audit du 29/07/2026) : le point unique des bornes,
// formules et défauts qui vivaient en double/triple exemplaire. Fonctions PURES : aucun
// réseau, aucun micro, aucune fenêtre. La discrimination se prouve en mutant une constante
// de `SettingsBounds` (le défaut O3 exact : une copie corrigée, pas les autres).
using System.Text.Json;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class SettingsBoundsTests
{
    /// <summary>CA1861/CA1869 : les valeurs attendues et les options de désérialisation
    /// sont hissées en champs — un tableau littéral ou un `JsonSerializerOptions` neuf à
    /// chaque appel est refusé par les analyseurs (le build reste à 0 avertissement).</summary>
    private static readonly string[] PresetIds =
        { "openai", "mistral", "groq", "openrouter", "ollama" };
    private static readonly string[] OnlyLoopbackPreset = { "ollama" };
    private static readonly JsonSerializerOptions JsonCamel =
        new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    // ─── §9.4 : taille de police du badge (deux appelants : badge + aperçu Apparence) ───

    [Theory]
    [InlineData("Petite", 12.0)]
    [InlineData("Grande", 16.0)]
    [InlineData("Moyenne", 14.0)]   // libellé « moyenne » explicite
    [InlineData("", 14.0)]          // inconnu → défaut
    [InlineData(null, 14.0)]        // null → défaut
    public void BadgeFontSize_mappe_chaque_libelle(string? label, double expected)
        => Assert.Equal(expected, SettingsBounds.BadgeFontSize(label));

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
    public void ClampMaxVisible_borne_entre_1_et_12(int entry, int expected)
        => Assert.Equal(expected, SettingsBounds.ClampMaxVisible(entry));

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

    // ─── §7.18.4.1 (plan 27) : la table des préréglages du prestataire compatible ───

    [Fact]
    public void La_table_porte_les_cinq_prereglages_du_plan()
    {
        // Les cinq du §2.1.1, GELÉS. Ce test est la sentinelle : les base URL sont la
        // SEULE donnée de fournisseur écrite en dur du lot (§7.18.6 interdit les modèles),
        // et l'agent qui les a posées n'avait pas le réseau pour les vérifier.
        Assert.Equal(5, SettingsBounds.CompatPresets.Length);
        Assert.Equal(PresetIds, SettingsBounds.CompatPresets.Select(p => p.Id));
        Assert.Equal("https://api.openai.com/v1", SettingsBounds.CompatPresetBaseUrl("openai"));
        Assert.Equal("https://api.mistral.ai/v1", SettingsBounds.CompatPresetBaseUrl("mistral"));
        Assert.Equal("https://api.groq.com/openai/v1", SettingsBounds.CompatPresetBaseUrl("groq"));
        Assert.Equal("https://openrouter.ai/api/v1", SettingsBounds.CompatPresetBaseUrl("openrouter"));
        Assert.Equal("http://localhost:11434/v1", SettingsBounds.CompatPresetBaseUrl("ollama"));

        // Chaque entrée est nommée ET postable : une URL relative ou un schéma exotique
        // ne serait vu qu'au premier appel réel.
        foreach (var p in SettingsBounds.CompatPresets)
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Label));
            Assert.True(Uri.TryCreate(p.BaseUrl, UriKind.Absolute, out var u));
            Assert.True(u!.Scheme is "http" or "https");
        }

        // Seul Ollama est en boucle locale : c'est ce terme qui autorise l'absence de clé
        // (§7.18.4.2). Un préréglage distant qui y tomberait ouvrirait un envoi nu.
        Assert.Equal(
            OnlyLoopbackPreset,
            SettingsBounds.CompatPresets.Where(p => OpenAiCompatProvider.IsLoopbackBase(p.BaseUrl))
                                        .Select(p => p.Id));
    }

    [Theory]
    [InlineData("custom")]      // « Personnalisé » n'a pas d'URL de table
    [InlineData("OpenAI")]      // casse inattendue : la résolution est ORDINALE
    [InlineData("gemini")]      // inconnu
    [InlineData("")]
    [InlineData(null)]
    public void CompatPresetBaseUrl_rend_null_hors_table(string? preset)
        => Assert.Null(SettingsBounds.CompatPresetBaseUrl(preset));

    [Theory]
    [InlineData("  mon-modele  ", "mon-modele")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void ClampCompatModel_trime(string? entry, string expected)
        => Assert.Equal(expected, SettingsBounds.ClampCompatModel(entry));

    [Fact]
    public void ClampCompatModel_plafonne_a_cent_caracteres()
        => Assert.Equal(100, SettingsBounds.ClampCompatModel(new string('m', 250)).Length);

    // ─── §7.18.4.1 (AST-11) : l'adresse du prestataire compatible est SÛRE ou refusée ───

    /// <summary>
    /// Le prédicat unique des TROIS points de contrôle du §7.18.4.1. Ce qui est admis :
    /// HTTPS partout, HTTP sur la seule boucle locale — c'est Ollama (§7.18.4), qui doit
    /// continuer de marcher sans clé.
    /// </summary>
    [Theory]
    [InlineData("https://api.exemple.tld/v1")]
    [InlineData("https://api.exemple.tld:8443/v1")]
    [InlineData("https://127.0.0.1:8443/v1")]
    [InlineData("http://localhost:11434/v1")]
    [InlineData("http://127.0.0.1:11434/v1")]
    [InlineData("http://127.0.0.5/v1")]
    [InlineData("http://[::1]:11434/v1")]
    [InlineData("  https://api.exemple.tld/v1  ")]
    public void Une_adresse_compatible_sure_est_admise(string url)
        => Assert.True(SettingsBounds.IsSafeCompatBaseUrl(url), url);

    /// <summary>
    /// Ce qui est refusé, et POURQUOI : une adresse HTTP distante emporte en clair la clé
    /// API et le texte de l'utilisateur (AST-11). Les trois premiers cas sont le piège
    /// exact de la fiche — un nom qui RESSEMBLE à la boucle locale n'en est pas une, et
    /// c'est pourquoi la décision se prend sur <c>Uri.IsLoopback</c> et jamais sur une
    /// comparaison de chaînes.
    /// </summary>
    [Theory]
    [InlineData("http://localhost.exemple.tld/v1")]
    [InlineData("http://127.0.0.1.exemple.tld/v1")]
    [InlineData("http://monlocalhost/v1")]
    [InlineData("http://api.exemple.tld/v1")]
    [InlineData("http://192.168.1.10:11434/v1")]
    [InlineData("http://10.0.0.5/v1")]
    [InlineData("http://172.16.0.1/v1")]
    [InlineData("https://secret@api.exemple.tld/v1")]
    [InlineData("https://utilisateur:motdepasse@api.exemple.tld/v1")]
    [InlineData("http://cle@localhost:11434/v1")]
    [InlineData("ftp://exemple.tld/v1")]
    [InlineData("ws://localhost:11434/v1")]
    [InlineData("file:///C:/api/v1")]
    [InlineData("data:text/plain,bonjour")]
    [InlineData("api.exemple.tld/v1")]
    [InlineData("/v1")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Une_adresse_compatible_dangereuse_est_refusee(string? url)
        => Assert.False(SettingsBounds.IsSafeCompatBaseUrl(url), url ?? "(null)");

    /// <summary>Les CINQ préréglages de la table sont sûrs au sens du §7.18.4.1 — sans
    /// quoi Sanitize viderait l'adresse d'un préréglage à chaque chargement, et le
    /// prestataire deviendrait inutilisable sans que rien ne le dise.</summary>
    [Fact]
    public void Chaque_prereglage_de_la_table_porte_une_adresse_sure()
    {
        foreach (var p in SettingsBounds.CompatPresets)
            Assert.True(SettingsBounds.IsSafeCompatBaseUrl(p.BaseUrl), p.Id);
    }

    /// <summary>
    /// PREMIER point de contrôle (§7.18.4.1) : le chargement. Un settings.json édité à la
    /// main — ou hérité d'une version qui acceptait HTTP sans distinction — ne réarme pas
    /// une adresse dangereuse ; elle est VIDÉE, ce qui rend un prestataire « non
    /// configuré », état que les Paramètres savent dire.
    /// </summary>
    [Theory]
    [InlineData("http://api.exemple.tld/v1", "")]
    [InlineData("https://secret@api.exemple.tld/v1", "")]
    [InlineData("http://localhost.exemple.tld/v1", "")]
    [InlineData("http://localhost:11434/v1", "http://localhost:11434/v1")]
    [InlineData("https://api.exemple.tld/v1", "https://api.exemple.tld/v1")]
    public void Sanitize_vide_une_adresse_compatible_dangereuse(string input, string expected)
    {
        var s = Settings.CreateDefault();
        s.Ai.Compat.Preset = SettingsBounds.CompatPresetCustom;
        s.Ai.Compat.BaseUrl = input;

        SettingsService.Sanitize(s);

        Assert.Equal(expected, s.Ai.Compat.BaseUrl);
    }

    // ─── §7.18.4.1 : Sanitize borne le prestataire compatible ───

    [Fact]
    public void Sanitize_ramene_un_prereglage_inconnu_sur_personnalise()
    {
        var s = Settings.CreateDefault();
        s.Ai.Compat.Preset = "gemini";
        s.Ai.Compat.BaseUrl = "https://exemple.test/v1";
        SettingsService.Sanitize(s);

        Assert.Equal(SettingsBounds.CompatPresetCustom, s.Ai.Compat.Preset);
        // « Personnalisé » : l'URL saisie reste la seule vérité, on ne la remplace pas.
        Assert.Equal("https://exemple.test/v1", s.Ai.Compat.BaseUrl);
    }

    [Fact]
    public void Sanitize_force_la_base_url_du_prereglage()
    {
        // Le préréglage fait foi hors « Personnalisé » : une URL bricolée à la main dans
        // settings.json est écrasée, sinon deux sources de vérité pour une même valeur.
        var s = Settings.CreateDefault();
        s.Ai.Compat.Preset = "groq";
        s.Ai.Compat.BaseUrl = "https://un-autre-service.test/v1";
        SettingsService.Sanitize(s);

        Assert.Equal("groq", s.Ai.Compat.Preset);
        Assert.Equal("https://api.groq.com/openai/v1", s.Ai.Compat.BaseUrl);
    }

    [Theory]
    [InlineData("  https://exemple.test/v1  ", "https://exemple.test/v1")]  // trim
    [InlineData("http://localhost:11434/v1", "http://localhost:11434/v1")]  // Ollama saisi à la main
    [InlineData("exemple.test/v1", "")]                                     // pas absolue
    [InlineData("/v1", "")]                                                 // chemin nu
    [InlineData("ftp://exemple.test/v1", "")]                               // schéma exotique
    [InlineData("file:///C:/v1", "")]
    [InlineData("", "")]
    public void Sanitize_vide_une_base_url_qui_n_est_pas_http_absolue(string input, string expected)
    {
        var s = Settings.CreateDefault();
        s.Ai.Compat.Preset = SettingsBounds.CompatPresetCustom;
        s.Ai.Compat.BaseUrl = input;
        SettingsService.Sanitize(s);
        Assert.Equal(expected, s.Ai.Compat.BaseUrl);
    }

    [Fact]
    public void Sanitize_trime_et_plafonne_les_deux_modeles()
    {
        var s = Settings.CreateDefault();
        s.Ai.Compat.Model = "  un-modele  ";
        // Un identifiant à séparateur (éditeur/modèle) : le plafond le tronque, mais il
        // n'a PAS la forme d'une clé — une suite nue de 250 lettres, elle, serait vidée
        // comme telle (§7.18.6, révision du 28/08/2026).
        s.Ai.Compat.FastModel = "fournisseur/" + new string('r', 250);
        SettingsService.Sanitize(s);

        Assert.Equal("un-modele", s.Ai.Compat.Model);
        Assert.Equal(SettingsBounds.CompatModelMaxLength, s.Ai.Compat.FastModel.Length);
    }

    // ─── Critère 5 de la campagne : le parc existant ne bouge pas ───

    [Fact]
    public void Un_settings_json_d_avant_le_plan_27_se_charge_en_anthropic()
    {
        // Un fichier ANTÉRIEUR au plan 27 : ni `provider`, ni `compat`. Il doit produire
        // exactement le câblage d'avant — prestataire `anthropic`, donc mêmes
        // destinataires, donc aucun re-consentement à demander au parc (§2.1.9 du plan).
        const string json = """
        {
          "ai": {
            "enabled": true,
            "consentGiven": true,
            "model": "claude-opus-5",
            "timeoutSeconds": 45
          }
        }
        """;
        var s = JsonSerializer.Deserialize<Settings>(json, JsonCamel)!;
        SettingsService.Sanitize(s);

        Assert.Equal(SettingsBounds.DefaultProvider, s.Ai.Provider);
        Assert.Equal("anthropic", s.Ai.Provider);
        // Les réglages Anthropic du fichier sont servis tels quels.
        Assert.Equal("claude-opus-5", s.Ai.Model);
        Assert.Equal(45, s.Ai.TimeoutSeconds);
        // `Compat` existe et est NEUTRE : rien n'a été inventé sous l'utilisateur — en
        // particulier aucune base URL de fournisseur tiers écrite dans son fichier.
        Assert.NotNull(s.Ai.Compat);
        Assert.Equal(SettingsBounds.CompatPresetCustom, s.Ai.Compat.Preset);
        Assert.Equal("", s.Ai.Compat.BaseUrl);
        Assert.Equal("", s.Ai.Compat.Model);
        Assert.Equal("", s.Ai.Compat.FastModel);
    }

    // ─── Audit des Paramètres (constat C-5) : trois chaînes libres ramenées à leur ───
    // vocabulaire, sinon une valeur aberrante persiste dans settings.json et l'UI affiche
    // le repli du lecteur — une divergence durable fichier ↔ interface.

    [Theory]
    [InlineData("Petite", "Petite")]
    [InlineData("Normal", "Normal")]
    [InlineData("Grande", "Grande")]
    [InlineData("Enorme", "Normal")]    // hors vocabulaire → défaut
    [InlineData("normal", "Normal")]    // casse : le lecteur est sensible à la casse
    [InlineData("", "Normal")]
    public void Sanitize_normalise_la_taille_du_texte_du_badge(string input, string expected)
    {
        var s = Settings.CreateDefault();
        s.Badge.TextSize = input;
        SettingsService.Sanitize(s);
        Assert.Equal(expected, s.Badge.TextSize);
    }

    [Theory]
    [InlineData("Auto", "Auto")]
    [InlineData("Clair", "Clair")]
    [InlineData("Sombre", "Sombre")]
    [InlineData("Dark", "Auto")]        // hors vocabulaire → défaut
    [InlineData("", "Auto")]
    public void Sanitize_normalise_le_theme(string input, string expected)
    {
        var s = Settings.CreateDefault();
        s.Appearance.Theme = input;
        SettingsService.Sanitize(s);
        Assert.Equal(expected, s.Appearance.Theme);
    }

    [Theory]
    [InlineData("Auto", "Auto")]
    [InlineData("Toujours", "Toujours")]
    [InlineData("Jamais", "Jamais")]
    [InlineData("Parfois", "Auto")]     // hors vocabulaire → défaut
    [InlineData("", "Auto")]
    public void Sanitize_normalise_les_effets_de_verre(string input, string expected)
    {
        var s = Settings.CreateDefault();
        s.Appearance.GlassEffects = input;
        SettingsService.Sanitize(s);
        Assert.Equal(expected, s.Appearance.GlassEffects);
    }

    // ─── Audit des Paramètres (constat C-6) : défauts UNIQUES ───
    // Un settings.json amputé d'un champ retombe sur le MÊME défaut qu'une installation
    // neuve, et la migration `if (Version < 2)` est atteignable sur un fichier sans version.

    [Fact]
    public void Un_json_ampute_de_finalThreads_retombe_sur_le_defaut_d_une_installation_neuve()
    {
        var s = JsonSerializer.Deserialize<Settings>("""{ "transcription": {} }""", JsonCamel)!;
        SettingsService.Sanitize(s);
        Assert.Equal(Settings.CreateDefault().Transcription.FinalThreads, s.Transcription.FinalThreads);
        Assert.Equal(Math.Clamp(Environment.ProcessorCount / 2, 1, 8), s.Transcription.FinalThreads);
    }

    [Fact]
    public void Un_json_ampute_du_raccourci_retombe_sur_le_defaut_de_la_disposition()
    {
        var s = JsonSerializer.Deserialize<Settings>("{}", JsonCamel)!;
        SettingsService.Sanitize(s);
        var expected = HotkeySettings.CreateDefault();
        Assert.Equal(expected.Modifiers, s.Hotkey.Modifiers);
        Assert.Equal(expected.VirtualKey, s.Hotkey.VirtualKey);
        Assert.Equal(expected.Display, s.Hotkey.Display);
    }

    [Fact]
    public void Un_json_sans_version_repasse_par_la_migration_de_l_opacite()
    {
        // Fichier d'avant le schéma v2 : badge à l'ancien défaut 0,92, aucun champ « version ».
        var s = JsonSerializer.Deserialize<Settings>("""{ "badge": { "opacity": 0.92 } }""", JsonCamel)!;
        Assert.Equal(1, s.Version);
        SettingsService.Sanitize(s);
        Assert.Equal(0.72, s.Badge.Opacity, 3);
        Assert.Equal(2, s.Version);
    }

    [Fact]
    public void Une_installation_neuve_pose_la_version_2_et_ne_rejoue_pas_la_migration()
        => Assert.Equal(2, Settings.CreateDefault().Version);
}
