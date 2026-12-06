// LocalisationTests.cs — l'infrastructure de localisation du §18 (lot [L1], plan 31).
//
// Trois familles, dans cet ordre :
//   1. le CATALOGUE PUR — parité, clé orpheline, valeur vide : des dictionnaires
//      synthétiques, aucun fichier, aucune culture ambiante ;
//   2. les BORNES du réglage `appearance.language` (§10.1 point 3, §18.4) ;
//   3. le catalogue RÉEL — les deux .resx embarqués, lus sans repli, et
//      `{loc:T Cle}` rendu par XamlReader.
//
// Aucun test ne mute la culture du processus : `Loc.TIn` prend la culture en
// paramètre, précisément pour ça (la suite tourne en parallèle).

using System.Globalization;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using VoxLocal.Models;
using VoxLocal.Resources;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class LocalisationTests
{
    // ---------------------------------------------------------------- catalogue pur

    private static Dictionary<string, string?> Cat(params (string Key, string? Value)[] entries)
    {
        var d = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, value) in entries) d[key] = value;
        return d;
    }

    [Fact]
    public void Parite_deux_catalogues_identiques_ne_signale_rien()
    {
        var neutral = Cat(("A", "Un"), ("B", "Deux"));
        var translated = Cat(("A", "One"), ("B", "Two"));

        Assert.Empty(LocalizationCatalog.CheckParity("en", neutral, translated));
    }

    [Fact]
    public void Parite_cle_absente_de_la_traduction_est_signalee()
    {
        var neutral = Cat(("A", "Un"), ("B", "Deux"));
        var translated = Cat(("A", "One"));

        var anomalies = LocalizationCatalog.CheckParity("en", neutral, translated);

        Assert.Single(anomalies);
        Assert.Contains("clé manquante", anomalies[0], StringComparison.Ordinal);
        Assert.Contains("B", anomalies[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Parite_cle_orpheline_est_signalee()
    {
        var neutral = Cat(("A", "Un"));
        var translated = Cat(("A", "One"), ("Z", "Zed"));

        var anomalies = LocalizationCatalog.CheckParity("en", neutral, translated);

        Assert.Single(anomalies);
        Assert.Contains("clé orpheline", anomalies[0], StringComparison.Ordinal);
        Assert.Contains("Z", anomalies[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Parite_valeur_vide_est_signalee_des_deux_cotes(string? empty)
    {
        var translatedAnomalies = LocalizationCatalog.CheckParity("en", Cat(("A", "Un")), Cat(("A", empty)));
        var neutralAnomalies = LocalizationCatalog.CheckParity("en", Cat(("A", empty)), Cat(("A", "One")));

        Assert.Contains(translatedAnomalies, a => a.Contains("valeur vide", StringComparison.Ordinal));
        Assert.Contains(neutralAnomalies, a => a.Contains("valeur vide", StringComparison.Ordinal));
        // La valeur vide du neutre est annoncée COMME telle : sans ça, le rapport
        // désignerait l'anglais alors que c'est le français qui manque.
        Assert.Contains(neutralAnomalies, a => a.StartsWith("neutre :", StringComparison.Ordinal));
    }

    [Fact]
    public void Parite_le_verdict_est_trie_donc_stable()
    {
        var neutral = Cat(("C", "Trois"), ("A", "Un"), ("B", "Deux"));
        var translated = Cat(("Z", "Zed"));

        var anomalies = LocalizationCatalog.CheckParity("en", neutral, translated);

        Assert.Equal(anomalies.OrderBy(a => a, StringComparer.Ordinal).ToArray(), anomalies.ToArray());
    }

    // ------------------------------------------------------ défaut et bornes (§18.4)

    [Theory]
    [InlineData("fr", "fr")]
    [InlineData("fr-FR", "fr")]
    [InlineData("fr-CA", "fr")]
    [InlineData("en-US", "en")]
    [InlineData("de-DE", "en")]
    [InlineData("", "en")]          // culture invariante : on ne suppose pas un francophone
    public void LangueParDefaut_suit_la_culture_de_Windows(string systemCulture, string expected)
        => Assert.Equal(expected, LocalizationCatalog.DefaultLanguage(CultureInfo.GetCultureInfo(systemCulture)));

    [Fact]
    public void LangueParDefaut_sans_culture_connue_rend_l_anglais()
        => Assert.Equal("en", LocalizationCatalog.DefaultLanguage(null));

    [Theory]
    [InlineData("fr", "fr")]
    [InlineData("en", "en")]
    [InlineData("EN", "en")]        // la casse n'est pas une valeur inconnue
    [InlineData("  fr  ", "fr")]
    public void BornerLangue_accepte_les_langues_admises(string value, string expected)
        => Assert.Equal(expected, LocalizationCatalog.ClampLanguage(value, CultureInfo.GetCultureInfo("de-DE")));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("klingon")]
    public void BornerLangue_ramene_l_inconnu_au_defaut_du_poste(string? value)
    {
        Assert.Equal("fr", LocalizationCatalog.ClampLanguage(value, CultureInfo.GetCultureInfo("fr-FR")));
        Assert.Equal("en", LocalizationCatalog.ClampLanguage(value, CultureInfo.GetCultureInfo("de-DE")));
    }

    [Fact]
    public void BornerLangue_est_idempotente()
    {
        var system = CultureInfo.GetCultureInfo("de-DE");
        var one = LocalizationCatalog.ClampLanguage("klingon", system);
        Assert.Equal(one, LocalizationCatalog.ClampLanguage(one, system));
    }

    [Fact]
    public void Sanitize_borne_appearance_language_sans_toucher_au_reste_du_noeud()
    {
        var s = Settings.CreateDefault();
        s.Appearance.Language = "klingon";
        s.Appearance.Theme = "Sombre";
        s.Appearance.Aura = false;

        SettingsService.Sanitize(s);

        Assert.Contains(s.Appearance.Language, LocalizationCatalog.AllowedLanguages);
        // Réparer un champ ne remet pas le nœud à zéro (§10.1).
        Assert.Equal("Sombre", s.Appearance.Theme);
        Assert.False(s.Appearance.Aura);

        var afterSecondPass = s.Appearance.Language;
        SettingsService.Sanitize(s);
        Assert.Equal(afterSecondPass, s.Appearance.Language);
    }

    // ------------------------------------------------------------- culture (§18.3)

    [Theory]
    [InlineData("en")]
    [InlineData("EN")]
    public void ResoudreCulture_rend_l_anglais_quand_il_est_demande(string language)
        => Assert.Equal("en", LocalizationCatalog.ResolveCulture(language).Name);

    [Theory]
    [InlineData("fr")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("klingon")]
    [InlineData("zz-ZZ")]
    public void ResoudreCulture_retombe_sur_la_neutre_pour_toute_culture_inconnue(string? language)
        => Assert.Equal("fr", LocalizationCatalog.ResolveCulture(language).Name);

    // ------------------------------------------- culture des formats (§18.3, Annexe D 203)

    [Theory]
    [InlineData("fr-FR", "fr", "fr-FR")]   // le cas courant : rien ne change
    [InlineData("fr-CA", "fr", "fr-CA")]   // un Québécois garde ses dates
    [InlineData("en-GB", "en", "en-GB")]   // un Britannique aussi
    [InlineData("fr-FR", "en", "en")]      // l'écran anglais l'emporte sur la région
    [InlineData("de-DE", "en", "en")]
    [InlineData("en-US", "fr", "fr")]
    public void La_culture_des_formats_garde_le_regional_qui_parle_la_langue_de_l_interface(
        string regional, string language, string expected)
        => Assert.Equal(expected, LocalizationCatalog.FormatCulture(
            CultureInfo.GetCultureInfo(regional), LocalizationCatalog.ResolveCulture(language)).Name);

    /// <summary>Le témoin du défaut vu le 06/12/2026 sur le plateau des favoris : une
    /// interface anglaise sur un Windows au format français écrivait « 28 août ».</summary>
    [Fact]
    public void Une_date_affichee_sous_une_interface_anglaise_ne_parle_plus_francais()
    {
        var formats = LocalizationCatalog.FormatCulture(
            CultureInfo.GetCultureInfo("fr-FR"), LocalizationCatalog.ResolveCulture("en"));
        Assert.Equal("28 Aug", new DateTime(2026, 8, 28).ToString("d MMM", formats));
    }

    // ------------------------------------------------------- catalogue réel (§18.5)

    private static readonly CultureInfo Neutral = CultureInfo.InvariantCulture;
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

    [Fact]
    public void Le_catalogue_neutre_embarque_n_est_pas_vide()
        => Assert.NotEmpty(Loc.Snapshot(Neutral));

    [Fact]
    public void Garde_1_les_catalogues_reels_sont_a_parite()
    {
        var neutral = Loc.Snapshot(Neutral);

        foreach (var language in LocalizationCatalog.TranslatedLanguages)
        {
            var translated = Loc.Snapshot(CultureInfo.GetCultureInfo(language));
            var anomalies = LocalizationCatalog.CheckParity(language, neutral, translated);
            Assert.True(anomalies.Count == 0, string.Join(" | ", anomalies));
        }
    }

    [Fact]
    public void La_marque_visible_est_Vox2AI_dans_les_deux_catalogues()
    {
        foreach (var culture in new[] { Neutral, English })
        {
            var catalogue = Loc.Snapshot(culture);
            Assert.Equal("Vox2AI", catalogue["Parcours_Bandeau_Produit"]);
            Assert.DoesNotContain(catalogue,
                entry => entry.Value?.Contains("VoxLocal", StringComparison.OrdinalIgnoreCase) == true);
        }
    }

    [Fact]
    public void T_rend_le_francais_pour_la_culture_neutre_et_l_anglais_pour_en()
    {
        Assert.Equal("Continuer", Loc.TIn("Commun_Continuer", Neutral));
        Assert.Equal("Continue", Loc.TIn("Commun_Continuer", English));
        // Une culture régionale hérite bien de sa langue.
        Assert.Equal("Continue", Loc.TIn("Commun_Continuer", CultureInfo.GetCultureInfo("en-GB")));
    }

    [Fact]
    public void T_d_une_culture_sans_catalogue_retombe_sur_le_francais()
        => Assert.Equal("Réessayer", Loc.TIn("Commun_Reessayer", CultureInfo.GetCultureInfo("de-DE")));

    [Fact]
    public void T_d_une_cle_inexistante_ne_jette_pas_et_rend_la_cle()
    {
        Assert.Equal("Cle_Qui_N_Existe_Pas", Loc.TIn("Cle_Qui_N_Existe_Pas", Neutral));
        Assert.Equal("Cle_Qui_N_Existe_Pas", Loc.TIn("Cle_Qui_N_Existe_Pas", English));
        Assert.Equal("", Loc.TIn("", Neutral));
    }

    // ------------------------------------------- traduction anglaise réelle ([L4])

    /// <summary>Les SEULES clés dont la valeur anglaise a le droit d'être identique au
    /// mot pour mot français, parce que ce sont des noms propres du produit ou un terme
    /// technique qui ne se traduit pas (§18.1). La liste est NOMMÉE ici, jamais
    /// déduite : sans elle, une valeur laissée en français passerait pour une
    /// traduction. Toute entrée neuve exige une justification écrite dans ce
    /// commentaire.</summary>
    private static readonly Dictionary<string, string> UntranslatedProperNames = new(StringComparer.Ordinal)
    {
        ["Badge_Titre"] = "titre de fenêtre — nom du produit",
        ["Note_Titre"] = "titre de fenêtre — nom du produit",
        ["Param_Actions_ClaudeCode_Titre"] = "nom du produit d'Anthropic",
        ["Param_Ia_BaseUrl_Titre"] = "terme technique anglais, déjà anglais en français",
        ["Param_Onglet_Actions"] = "le mot s'écrit pareil dans les deux langues",
        ["Param_Onglet_Transcription"] = "le mot s'écrit pareil dans les deux langues",
        ["Parcours_Bandeau_Produit"] = "bandeau du parcours (§17.2) — nom du produit",
        ["Parcours_Ia_Claude_Nom"] = "carte de l'écran ⑤ (§17.4) — nom du produit d'Anthropic",
        ["Parcours_Ia_ChatGpt_Nom"] = "carte de l'écran ⑤ (§17.4) — nom du produit d'OpenAI",
        ["Parcours_Langue_fr"] = "nom NATIF d'une langue à l'écran ① (§17.4) — une langue se nomme dans sa propre langue, dans les deux catalogues",
        ["Parcours_Langue_en"] = "nom NATIF d'une langue à l'écran ① (§17.4) — idem",
        ["Hotkey_Touche_Ctrl"] = "nom gravé sur la touche — identique sur un clavier français et anglais",
        ["Hotkey_Touche_Alt"] = "nom gravé sur la touche — identique sur un clavier français et anglais",
        ["Hotkey_Touche_Win"] = "nom gravé sur la touche — identique sur un clavier français et anglais",
    };

    [Fact]
    public void L_anglais_n_est_jamais_le_francais_hors_liste_blanche_nommee()
    {
        var neutral = Loc.Snapshot(Neutral);
        var english = Loc.Snapshot(English);

        var remaining = neutral
            .Where(e => english.TryGetValue(e.Key, out var translation)
                        && string.Equals(e.Value, translation, StringComparison.Ordinal)
                        && !UntranslatedProperNames.ContainsKey(e.Key))
            .Select(e => e.Key)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        Assert.True(remaining.Length == 0,
            "Valeurs restées en français dans Strings.en.resx : " + string.Join(", ", remaining));
    }

    [Fact]
    public void La_liste_blanche_ne_nomme_que_des_cles_reellement_identiques()
    {
        // Une entrée devenue inutile doit SORTIR de la liste, sinon celle-ci grossit en
        // silence et finit par couvrir une vraie traduction oubliée.
        var neutral = Loc.Snapshot(Neutral);
        var english = Loc.Snapshot(English);

        foreach (var (key, justification) in UntranslatedProperNames)
        {
            Assert.True(neutral.ContainsKey(key), $"Clé inconnue dans la liste blanche : {key}.");
            Assert.False(string.IsNullOrWhiteSpace(justification));
            Assert.True(string.Equals(neutral[key], english[key], StringComparison.Ordinal),
                $"« {key} » est désormais traduite : retirez-la de la liste blanche.");
        }
    }

    [Fact]
    public void Les_trous_de_format_survivent_a_la_traduction()
    {
        // Un « {0} » perdu en route, c'est une FormatException au premier affichage.
        var neutral = Loc.Snapshot(Neutral);
        var english = Loc.Snapshot(English);

        static SortedSet<string> Holes(string? value) => new(
            System.Text.RegularExpressions.Regex.Matches(value ?? "", @"\{(\d+)")
                .Select(m => m.Groups[1].Value),
            StringComparer.Ordinal);

        var gaps = neutral
            .Where(e => !Holes(e.Value).SetEquals(Holes(english[e.Key])))
            .Select(e => e.Key)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        Assert.True(gaps.Length == 0, "Trous de format divergents : " + string.Join(", ", gaps));
    }

}

/// <summary>Collection « WPF » : ces deux-là construisent un visuel réel sur un thread
/// STA — l'extension de balisage `{loc:T Cle}` du §18.3 ne se prouve qu'en passant par
/// l'analyseur XAML, un appel direct à <c>ProvideValue</c> ne dirait rien du nom de la
/// balise ni du constructeur positionnel.</summary>
[Collection("WPF")]
public class LocalisationXamlTests
{
    private static void OnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { captured = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
    }

    private static string RenderOf(string key)
    {
        string text = "";
        OnStaThread(() =>
        {
            var xaml =
                "<TextBlock xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'"
                + " xmlns:loc='clr-namespace:VoxLocal.Resources;assembly=VoxLocal'"
                + $" Text='{{loc:T {key}}}' />";
            text = ((TextBlock)XamlReader.Parse(xaml)).Text;
        });
        return text;
    }

    [Fact]
    public void L_extension_de_balisage_rend_la_chaine_en_XAML()
    {
        // `{loc:T Cle}` : le suffixe « Extension » est retiré par XAML. La culture en
        // vigueur est la neutre — aucun test ne mute la culture du processus.
        Assert.Equal("Fermer", RenderOf("Commun_Fermer"));
    }

    [Fact]
    public void L_extension_de_balisage_d_une_cle_inexistante_ne_fait_pas_echouer_le_rendu()
    {
        Assert.Equal("Cle_Absente", RenderOf("Cle_Absente"));
    }
}
