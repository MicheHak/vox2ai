// Tests/AiPowerTests.cs — l'échelle de puissance de l'IA (§7.16), lot 22.
//
// Ce que ce fichier protège tient en une phrase : le cran 3 doit produire, au bit près,
// la requête que le code envoyait AVANT ce lot. Une échelle de puissance qui déplace
// silencieusement le comportement par défaut de tout le parc à la mise à jour serait pire
// que pas d'échelle du tout.
//
// Le reste ancre ce qui décide de la FORME de l'appel réseau : l'omission de l'effort au
// cran 1 (Annexe D 113 — Haiku 4.5 refuse le paramètre, onze appels, onze 400, et le
// fail-open rendait la panne invisible), le plancher de délai (Annexe D 121), et le
// pare-feu qui interdit à la molette d'emporter la correction automatique du §7.15.
//
// Rien ici n'atteint le réseau : ce sont des fonctions pures, exactement comme
// `SupportsEffort`, `ShouldAutoCorrect` et `BuildInvocation`.
using System.Globalization;
using System.IO;
using System.Text.Json;
using VoxLocal.Models;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI;
using VoxLocal.UI.Glass;
using Xunit;

namespace VoxLocal.Tests;

public class AiPowerTests
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    // ─── La non-régression : le cran 3 EST le comportement d'avant ───────────

    /// <summary>Les quatre grandeurs qui composent la requête de retouche — modèle,
    /// effort, plafond de jetons, délai du client — telles qu'elles étaient codées en dur
    /// avant le lot 22. Si ce test tombe, la mise à jour change le comportement de tout
    /// le monde sans que personne ne l'ait demandé.</summary>
    [Fact]
    public void Le_cran_3_reproduit_le_comportement_d_avant_le_lot()
    {
        var r = AiPower.Rung(3);

        Assert.Equal("claude-sonnet-5", r.Model);
        Assert.Equal("medium", r.Effort);
        Assert.True(r.Thinking);                                   // adaptatif, comme avant
        Assert.Equal(8192, AiPower.MaxTokensFor(r.Effort));
        Assert.Equal(0, AiPower.TimeoutFloorFor(3));
        // Les défauts historiques : 30 s de retouche, 10 s de correction.
        Assert.Equal(30, AiPower.ClientTimeoutSeconds(30, 10, 3));
    }

    /// <summary>C'est le cran des réglages par défaut — donc d'une installation neuve.</summary>
    [Fact]
    public void Les_reglages_par_defaut_sont_au_cran_3()
    {
        var s = Settings.CreateDefault();

        Assert.Equal("medium", s.Ai.Effort);
        Assert.Equal(AiPower.DefaultLevel, AiPower.LevelOf(s.Ai.Model, s.Ai.Effort));
        Assert.Equal(3, AiPower.DefaultLevel);
    }

    /// <summary>Un settings.json d'avant le lot 22 n'a pas de champ `ai.effort`. Il doit
    /// donc valoir « medium » et rendre la requête d'avant — y compris quand l'utilisateur
    /// avait choisi Opus dans l'ancienne liste déroulante.</summary>
    [Fact]
    public void Un_fichier_d_avant_le_lot_rend_la_requete_d_avant_le_lot()
    {
        const string json = """
            {
              "version": 2,
              "hotkey": { "modifiers": 2, "virtualKey": 222, "display": "Ctrl + ²" },
              "ai": { "enabled": true, "model": "claude-opus-5", "consentGiven": true, "timeoutSeconds": 45 },
              "behavior": { "preserveClipboard": true }
            }
            """;

        var loaded = JsonSerializer.Deserialize<Settings>(json, JsonOpts);
        Assert.NotNull(loaded);
        SettingsService.Sanitize(loaded!);

        Assert.Equal("claude-opus-5", loaded!.Ai.Model);
        Assert.Equal("medium", loaded.Ai.Effort);
        // La requête : effort moyen + adaptatif + 8192 — exactement l'ancien code en dur.
        var effort = AiPower.EffortFor(loaded.Ai.Model, loaded.Ai.Effort);
        Assert.Equal("medium", effort);
        Assert.Equal(8192, AiPower.MaxTokensFor(effort));
        // Et son délai personnel de 45 s n'est pas raccourci.
        Assert.Equal(4, AiPower.LevelOf(loaded.Ai.Model, loaded.Ai.Effort));
        Assert.Equal(60, AiPower.ClientTimeoutSeconds(45, 10, 4));
    }

    // ─── Le cran 1 : l'effort est OMIS, pas mis à « faible » ─────────────────

    /// <summary>Annexe D 113. `claude-haiku-4-5` est antérieur à la génération qui a
    /// introduit `effort` : l'API le REFUSE, 400 systématique. Le cran 1 doit donc omettre
    /// le champ quoi que contienne settings.json.</summary>
    [Theory]
    [InlineData("low")]
    [InlineData("medium")]
    [InlineData("high")]
    [InlineData("xhigh")]
    [InlineData(null)]
    [InlineData("")]
    public void Le_cran_1_omet_toujours_le_reglage_d_effort(string? stored)
    {
        Assert.Null(AiPower.EffortFor("claude-haiku-4-5", stored));
        // Recoupement avec la garde historique : les deux doivent dire la même chose.
        Assert.False(AiRewriteService.SupportsEffort("claude-haiku-4-5"));
    }

    [Fact]
    public void Le_cran_1_ne_pense_pas_non_plus()
    {
        var r = AiPower.Rung(1);

        Assert.Equal("claude-haiku-4-5", r.Model);
        Assert.Null(r.Effort);
        Assert.False(r.Thinking);   // le thinking adaptatif suit l'effort, il est refusé de même
        Assert.Equal(8192, AiPower.MaxTokensFor(r.Effort));
    }

    /// <summary>Ce que la molette ÉCRIT au cran 1 : « medium » comme partout ailleurs.
    /// Rien de nul dans settings.json ; l'omission se décide à l'envoi, à un seul
    /// endroit.</summary>
    [Fact]
    public void Le_cran_1_stocke_un_effort_nominal_mais_ne_l_envoie_pas()
    {
        var ai = new AiSettings();

        AiPower.Apply(ai, 1);

        Assert.Equal("claude-haiku-4-5", ai.Model);
        Assert.Equal("medium", ai.Effort);
        Assert.Null(AiPower.EffortFor(ai.Model, ai.Effort));
    }

    // ─── L'échelle : monotone, close, et réversible ─────────────────────────

    [Fact]
    public void Les_cinq_crans_sont_dans_le_catalogue_et_monotones()
    {
        var modelRank = new Dictionary<string, int>
        {
            ["claude-haiku-4-5"] = 0, ["claude-sonnet-5"] = 1, ["claude-opus-5"] = 2,
        };
        var previous = -1;
        for (var n = AiPower.MinLevel; n <= AiPower.MaxLevel; n++)
        {
            var r = AiPower.Rung(n);
            Assert.Equal(n, r.Level);
            Assert.Contains(AiSettings.AvailableModels, m => m.Id == r.Model);
            Assert.False(string.IsNullOrWhiteSpace(r.Label));
            Assert.False(string.IsNullOrWhiteSpace(r.ShortLabel));
            Assert.True(modelRank[r.Model] >= previous, $"le cran {n} recule de modèle");
            previous = modelRank[r.Model];
        }
    }

    /// <summary>Annexe D 201 — les libellés des deux échelles passent par le catalogue
    /// (§18). Table témoin : le français est celui d'AVANT, mot pour mot (la migration
    /// DÉPLACE, elle ne réécrit pas), et l'anglais n'est pas le français recopié. Lu par
    /// <c>Loc.TIn</c> : basculer la culture du processus ferait courir les tests qui
    /// tournent en parallèle.</summary>
    [Fact]
    public void Les_libelles_des_crans_viennent_du_catalogue_et_le_francais_n_a_pas_bouge()
    {
        var french = CultureInfo.InvariantCulture;
        var english = CultureInfo.GetCultureInfo("en");
        var cases = new (AiRung Rung, string FrenchLabel, string FrenchShort, string EnglishLabel, string EnglishShort)[]
        {
            (AiPower.Rung(1), "Claude Haiku 4.5 — corrections mécaniques, pas de réécriture", "Minimal",
                "Claude Haiku 4.5 — mechanical corrections, no rewriting", "Minimum"),
            (AiPower.Rung(2), "Claude Sonnet 5 · effort faible", "Rapide", "Claude Sonnet 5 · low effort", "Fast"),
            (AiPower.Rung(3), "Claude Sonnet 5 · effort moyen", "Équilibré", "Claude Sonnet 5 · medium effort", "Balanced"),
            (AiPower.Rung(4), "Claude Opus 5 · effort moyen", "Soigné", "Claude Opus 5 · medium effort", "Careful"),
            (AiPower.Rung(5), "Claude Opus 5 · effort élevé", "Maximal", "Claude Opus 5 · high effort", "Maximum"),
            (AiPower.CompatRung("openai", 1), "GPT-5.6 Luna · effort faible — corrections mécaniques", "Minimal",
                "GPT-5.6 Luna · low effort — mechanical corrections", "Minimum"),
            (AiPower.CompatRung("openai", 2), "GPT-5.6 Luna · effort moyen", "Rapide", "GPT-5.6 Luna · medium effort", "Fast"),
            (AiPower.CompatRung("openai", 3), "GPT-5.6 Terra · effort moyen", "Équilibré", "GPT-5.6 Terra · medium effort", "Balanced"),
            (AiPower.CompatRung("openai", 4), "GPT-5.6 Sol · effort moyen", "Soigné", "GPT-5.6 Sol · medium effort", "Careful"),
            (AiPower.CompatRung("openai", 5), "GPT-5.6 Sol · effort élevé", "Maximal", "GPT-5.6 Sol · high effort", "Maximum"),
        };

        foreach (var (rung, frenchLabel, frenchShort, englishLabel, englishShort) in cases)
        {
            Assert.Equal(frenchLabel, Loc.TIn(rung.LabelKey, french));
            Assert.Equal(frenchShort, Loc.TIn(rung.ShortLabelKey, french));
            Assert.Equal(englishLabel, Loc.TIn(rung.LabelKey, english));
            Assert.Equal(englishShort, Loc.TIn(rung.ShortLabelKey, english));
        }

        var neutralRung = AiPower.CompatRung("ollama", 3);
        Assert.Equal("Pas d'échelle sur ce préréglage", Loc.TIn(neutralRung.LabelKey, french));
        Assert.Equal("No scale for this preset", Loc.TIn(neutralRung.LabelKey, english));
    }

    /// <summary>L'invariant qui rend sûre la DÉDUCTION du cran (Annexe D 120) : rien n'est
    /// persisté sous le nom de « niveau », il se relit de la paire. Si l'aller-retour
    /// n'était pas fidèle, la molette dériverait d'un cran à chaque redémarrage.</summary>
    [Fact]
    public void Un_cran_ecrit_puis_relu_est_le_meme_cran()
    {
        for (var n = AiPower.MinLevel; n <= AiPower.MaxLevel; n++)
        {
            var ai = new AiSettings();
            AiPower.Apply(ai, n);
            Assert.Equal(n, AiPower.LevelOf(ai.Model, ai.Effort));
        }
    }

    /// <summary>
    /// §7.13.7, Annexe D 132 — le raisonnement de la QUESTION suit le cran, et la frontière
    /// passe sous le 3. Deux propriétés à tenir ensemble :
    ///
    /// • les crans bas ne pensent pas, sans quoi « Rapide » ne veut rien dire — mesuré à
    ///   11,0 s pour douze jetons de réponse au cran 2 ;
    /// • le cran 3 pense, parce qu'il est le comportement de référence (§7.16.2) : déplacer
    ///   la coupure au-dessus de lui casserait cet invariant sans que rien ne le signale.
    /// </summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]    // le comportement de référence : ne doit JAMAIS basculer
    [InlineData(4, true)]
    [InlineData(5, true)]
    [InlineData(-7, false)]  // hors bornes : borné, jamais d'exception
    [InlineData(99, true)]
    public void Le_raisonnement_de_la_question_suit_le_cran(int level, bool expected)
        => Assert.Equal(expected, AiPower.ThinksAt(level));

    /// <summary>L'échelle est un chemin, pas une cage : une paire écrite à la main reste
    /// servie telle quelle, l'indicateur montre le cran le plus proche. À égalité, le plus
    /// BAS — on ne surclasse jamais la dépense en silence.</summary>
    [Theory]
    [InlineData("claude-opus-5", "low", 3)]        // à mi-chemin des crans 3 et 4 ⇒ le plus bas
    [InlineData("claude-sonnet-5", "high", 3)]     // idem
    [InlineData("claude-haiku-4-5", "high", 1)]    // l'effort ne compte pas : il n'est jamais envoyé
    [InlineData("gpt-5", "medium", 3)]             // modèle inconnu : présumé de la classe Sonnet
    [InlineData(null, null, 3)]
    [InlineData("", "  ", 3)]
    public void Une_paire_hors_echelle_retombe_sur_le_cran_le_plus_proche(
        string? model, string? effort, int expected)
        => Assert.Equal(expected, AiPower.LevelOf(model, effort));

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-7, 1)]
    [InlineData(99, 5)]
    [InlineData(int.MinValue, 1)]
    [InlineData(int.MaxValue, 5)]
    public void Le_cran_est_borne_et_ne_leve_jamais(int requested, int expected)
        => Assert.Equal(expected, AiPower.Rung(requested).Level);

    /// <summary>Une rafale d'inertie de pavé tactile peut présenter un nombre de crans
    /// absurde : le pas doit saturer, jamais déborder ni repartir dans l'autre sens.</summary>
    [Theory]
    [InlineData(3, 1, 4)]
    [InlineData(3, 5, 5)]
    [InlineData(3, -9, 1)]
    [InlineData(1, -1, 1)]
    [InlineData(5, 1, 5)]
    [InlineData(3, int.MaxValue, 5)]
    [InlineData(3, int.MinValue, 1)]
    public void Le_pas_sature_aux_deux_bouts(int start, int notches, int expected)
        => Assert.Equal(expected, AiPower.Step(start, notches));

    // ─── L'assainissement ───────────────────────────────────────────────────

    /// <summary>`xhigh` et `max` sont rabattus sur `high` — ils expriment une intention que
    /// l'échelle sait honorer à son maximum. Tout le reste retombe sur « medium », le
    /// comportement d'avant le lot.</summary>
    [Theory]
    [InlineData("low", "low")]
    [InlineData("  HIGH ", "high")]
    [InlineData("xhigh", "high")]
    [InlineData("max", "high")]
    [InlineData("Medium", "medium")]
    [InlineData("gpt", "medium")]
    [InlineData(null, "medium")]
    [InlineData("", "medium")]
    public void L_effort_est_assaini_contre_un_fichier_bricole(string? raw, string expected)
    {
        var s = Settings.CreateDefault();
        s.Ai.Effort = raw!;

        SettingsService.Sanitize(s);

        Assert.Equal(expected, s.Ai.Effort);
    }

    /// <summary>L'assainissement borne le VOCABULAIRE ; il ne ramène pas la paire sur un
    /// cran. Un utilisateur qui a écrit `opus + low` garde `opus + low`.</summary>
    [Fact]
    public void L_assainissement_ne_ramene_pas_la_paire_sur_l_echelle()
    {
        var s = Settings.CreateDefault();
        s.Ai.Model = "claude-opus-5";
        s.Ai.Effort = "low";

        SettingsService.Sanitize(s);

        Assert.Equal("claude-opus-5", s.Ai.Model);
        Assert.Equal("low", s.Ai.Effort);
        Assert.Equal("low", AiPower.EffortFor(s.Ai.Model, s.Ai.Effort));
    }

    /// <summary>§7.16.4 : le geste global confisque Ctrl+Alt+molette à toutes les
    /// applications. Il est actif par défaut — il n'envoie rien, contrairement aux réglages
    /// du §7.12 — mais il doit être repris d'un clic, et survivre à l'aller-retour du
    /// fichier. Un settings.json d'avant le lot 22 n'a pas le champ : il doit se relire
    /// ACTIF, sans quoi la fonctionnalité serait muette à la mise à jour.</summary>
    [Fact]
    public void Le_geste_global_est_actif_par_defaut_et_reglable()
    {
        Assert.True(new AiSettings().PowerWheelGlobal);

        const string beforeTheBatch = """
            { "version": 2, "ai": { "enabled": true, "model": "claude-sonnet-5" } }
            """;
        var old = JsonSerializer.Deserialize<Settings>(beforeTheBatch, JsonOpts);
        Assert.NotNull(old);
        SettingsService.Sanitize(old!);
        Assert.True(old!.Ai.PowerWheelGlobal);

        var s = Settings.CreateDefault();
        s.Ai.PowerWheelGlobal = false;
        var round = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(s, JsonOpts), JsonOpts);
        Assert.NotNull(round);
        Assert.False(round!.Ai.PowerWheelGlobal);
    }

    [Fact]
    public void Aller_retour_json_de_l_effort()
    {
        var s = Settings.CreateDefault();
        s.Ai.Effort = "high";

        var round = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(s, JsonOpts), JsonOpts);

        Assert.NotNull(round);
        Assert.Equal("high", round!.Ai.Effort);
        Assert.Contains("\"effort\"", JsonSerializer.Serialize(s, JsonOpts));   // camelCase, contrat du fichier
    }

    // ─── Le plafond de jetons et le plancher de délai ────────────────────────

    /// <summary>Le plafond couvre le raisonnement ET la réponse (§7.12.4) : à 8192, un
    /// effort élevé rendrait un JSON coupé en plein milieu, que l'appelant diagnostiquerait
    /// « schéma non respecté » (Annexe D 122).</summary>
    [Theory]
    [InlineData(null, 8192)]        // cran 1 : champ omis
    [InlineData("low", 8192)]
    [InlineData("medium", 8192)]
    [InlineData("high", 16384)]
    public void Le_plafond_de_jetons_monte_avec_l_effort(string? effort, int expected)
        => Assert.Equal(expected, AiPower.MaxTokensFor(effort));

    /// <summary>Annexe D 121 : sans plancher, monter la molette rendrait un « La retouche
    /// a pris trop de temps ». Mais le plancher ne doit JAMAIS raccourcir un réglage de
    /// l'utilisateur — c'est un plancher, pas une écriture.</summary>
    [Theory]
    [InlineData(30, 10, 3, 30)]     // le cran 3, à l'identique
    [InlineData(30, 10, 5, 90)]     // le cran 5 relève le délai
    [InlineData(30, 10, 4, 60)]
    [InlineData(120, 10, 5, 120)]   // un réglage plus long n'est jamais raccourci
    [InlineData(5, 30, 1, 30)]      // le délai de la correction reste le plancher partagé
    [InlineData(5, 5, 1, 5)]
    [InlineData(999, 999, 5, 120)]  // borne dure du client
    public void Le_plancher_de_delai_ne_raccourcit_jamais_un_reglage(
        int rewrite, int correction, int notch, int expected)
        => Assert.Equal(expected, AiPower.ClientTimeoutSeconds(rewrite, correction, notch));

    // ─── Le pare-feu du §7.15 ───────────────────────────────────────────────

    /// <summary>La molette ne touche QUE la retouche. La correction automatique tourne à
    /// chaque dictée : sa latence médiane mesurée (1 229 ms, Annexe D 114) tient parce
    /// qu'elle est sur Haiku, et l'y arracher renchérirait et ralentirait toutes les
    /// dictées à l'insu de l'utilisateur. Ancré par un test, pas par une phrase de spec.</summary>
    [Fact]
    public void La_molette_ne_touche_jamais_la_correction_automatique()
    {
        var s = Settings.CreateDefault();
        s.Ai.Enabled = true;
        s.Ai.ConsentGiven = true;
        s.Ai.AutoCorrect = true;
        s.Ai.AutoCorrectConsentGiven = true;

        AiPower.Apply(s.Ai, 5);

        Assert.Equal("claude-haiku-4-5", s.Ai.AutoCorrectModel);
        Assert.Equal(10, s.Ai.AutoCorrectTimeoutSeconds);
        Assert.True(s.Ai.AutoCorrect);
        Assert.True(s.Ai.AutoCorrectConsentGiven);
        // Ni les réglages d'accès : un cran n'est pas un consentement.
        Assert.True(s.Ai.Enabled);
        Assert.True(s.Ai.ConsentGiven);
        Assert.Equal(30, s.Ai.TimeoutSeconds);
    }

    [Fact]
    public void Appliquer_le_cran_deja_en_place_ne_change_rien()
    {
        var ai = new AiSettings();

        Assert.False(AiPower.Apply(ai, 3));    // le défaut
        Assert.True(AiPower.Apply(ai, 5));
        Assert.False(AiPower.Apply(ai, 5));
    }

    // ─── L'accumulation de la molette (§7.16.4) ─────────────────────────────

    [Theory]
    [InlineData(0, 120, 1, 0)]
    [InlineData(0, -120, -1, 0)]
    [InlineData(0, 240, 2, 0)]
    public void Une_molette_a_crans_fait_un_cran_par_encoche(
        int remainder, int delta, int notches, int rest)
        => Assert.Equal((notches, rest), WheelNotch.Accumulate(remainder, delta, resume: false));

    /// <summary>Un pavé tactile de précision envoie des deltas partiels : ils doivent
    /// s'accumuler, sinon soit rien ne bouge, soit tout bouge d'un coup.</summary>
    [Theory]
    [InlineData(0, 40, 0, 40)]
    [InlineData(40, 40, 0, 80)]
    [InlineData(80, 40, 1, 0)]
    [InlineData(0, -40, 0, -40)]
    [InlineData(-80, -40, -1, 0)]
    public void Les_deltas_partiels_s_accumulent(int remainder, int delta, int notches, int rest)
        => Assert.Equal((notches, rest), WheelNotch.Accumulate(remainder, delta, resume: false));

    /// <summary>Hésiter puis repartir dans l'autre sens ne doit pas franchir un cran :
    /// la troncature vers zéro de C# rend exactement ce comportement.</summary>
    [Theory]
    [InlineData(119, -119, 0, 0)]
    [InlineData(100, -120, 0, -20)]
    [InlineData(-100, 120, 0, 20)]
    public void Un_changement_de_sens_ne_saute_pas_de_cran(
        int remainder, int delta, int notches, int rest)
        => Assert.Equal((notches, rest), WheelNotch.Accumulate(remainder, delta, resume: false));

    /// <summary>Sans cela, 119 accumulés il y a cinq minutes plus une pichenette feraient
    /// un cran — et une facture.</summary>
    [Fact]
    public void Un_geste_repris_apres_une_pause_jette_le_residu()
    {
        Assert.Equal((0, 40), WheelNotch.Accumulate(119, 40, resume: true));
        Assert.Equal((1, 39), WheelNotch.Accumulate(119, 40, resume: false));
    }

    /// <summary>Une traîne d'inertie ne doit pas pouvoir déborder et repartir dans l'autre
    /// sens : la somme se fait en long, et le pas sature.</summary>
    [Fact]
    public void Une_rafale_ne_deborde_pas()
    {
        var (notches, rest) = WheelNotch.Accumulate(0, 600, resume: false);
        Assert.Equal(5, notches);
        Assert.Equal(0, rest);
        Assert.Equal(5, AiPower.Step(1, notches));

        // Le pire cas d'un pilote qui s'emballe.
        var (huge, _) = WheelNotch.Accumulate(int.MaxValue, int.MaxValue, resume: false);
        Assert.Equal(5, AiPower.Step(3, huge));
    }

    // ─── §7.18.8 (plan 27) : la molette et les libellés suivent le prestataire ───

    /// <summary>
    /// Les DEUX prestataires réels, rendus disponibles sans le moindre appel réseau :
    /// Anthropic avec une clé chiffrée dans un dossier temporaire (jamais %APPDATA%, qui
    /// contient la vraie clé de qui lance la suite), le compatible avec une base URL en
    /// BOUCLE LOCALE, où la clé est facultative (§7.18.4.2).
    ///
    /// <para>Les rendre tous deux disponibles n'est pas un détail : sans cela, « la molette
    /// ne s'applique pas au compatible » passerait pour la mauvaise raison — un prestataire
    /// incomplet — et ne prouverait rien de la CAPACITÉ, qui est la seule chose testée
    /// ici.</para>
    /// </summary>
    private static (SettingsService Settings, IAiProvider Anthropic, IAiProvider Compat, string Folder)
        Providers()
    {
        var folder = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        var log = TestLog.Create();
        var settings = new SettingsService(log, folder);
        settings.Current.Ai.Enabled = true;
        settings.Current.Ai.Compat.BaseUrl = "http://localhost:11434/v1";
        settings.Current.Ai.Compat.Model = "modele-local";   // §7.18.6 : jamais d'identifiant tiers en dur

        var keys = new CredentialStore(log, folder);
        keys.Save("sk-ant-api03-EXEMPLE-pour-le-test-0123456789");

        return (settings,
                new AnthropicApiProvider(log, settings, keys),
                new OpenAiCompatProvider(log, settings, keys),
                folder);
    }

    private static void Cleanup(string folder)
    {
        try { Directory.Delete(folder, recursive: true); } catch { /* best-effort */ }
    }

    /// <summary>
    /// §7.18.8, §2.1.5 du plan — le hook global est le SEUL endroit du projet qui avale une
    /// entrée : il ne doit consommer Ctrl+Alt+molette que là où les cinq crans commandent
    /// réellement quelque chose. Chez le prestataire compatible, le modèle est un champ
    /// saisi et il n'y a pas d'effort à déplacer : la molette repart intacte vers
    /// l'application dessous, sinon elle serait confisquée pour rien.
    /// </summary>
    [Fact]
    public void La_molette_ne_s_applique_qu_au_prestataire_qui_porte_l_echelle()
    {
        var (settings, anthropic, compat, folder) = Providers();
        try
        {
            // Les deux sont DISPONIBLES : ce qui suit ne peut donc parler que de capacité.
            Assert.True(anthropic.IsAvailable);
            Assert.True(compat.IsAvailable);

            Assert.True(AiPowerController.WheelApplies(settings.Current, anthropic));
            Assert.False(AiPowerController.WheelApplies(settings.Current, compat));
            // Aucun prestataire (service pas encore construit) : on ne confisque rien.
            Assert.False(AiPowerController.WheelApplies(settings.Current, null));

            // §7.16.4 : le réglage global reste le premier terme — le couper suffit.
            settings.Current.Ai.PowerWheelGlobal = false;
            Assert.False(AiPowerController.WheelApplies(settings.Current, anthropic));
        }
        finally { Cleanup(folder); }
    }

    /// <summary>§7.12.1 — un prestataire indisponible n'a pas de puissance à régler, quelle
    /// que soit sa capacité : c'est la règle d'avant le plan 27, elle ne bouge pas.</summary>
    [Fact]
    public void La_molette_ne_s_applique_pas_sans_prestataire_disponible()
    {
        var (settings, _, _, folder) = Providers();
        try
        {
            var log = TestLog.Create();
            var off = new SettingsService(log, folder);
            off.Current.Ai.Enabled = false;          // retouche IA non activée
            var anthropic = new AnthropicApiProvider(log, off, new CredentialStore(log, folder));

            Assert.False(anthropic.IsAvailable);
            Assert.False(AiPowerController.WheelApplies(settings.Current, anthropic));
        }
        finally { Cleanup(folder); }
    }

    /// <summary>
    /// §7.18.8 — un consentement qui annonce le mauvais destinataire n'est pas un
    /// consentement. Les deux dialogues (§7.12.4, §7.15.4) et la légende de la carte
    /// nomment le prestataire CHOISI, par son nom d'affichage et jamais par son
    /// identifiant.
    /// </summary>
    [Fact]
    public void Les_libelles_de_consentement_nomment_le_prestataire_choisi()
    {
        const string claude = AnthropicApiProvider.ProviderDisplayName;
        const string other = OpenAiCompatProvider.ProviderDisplayName;

        foreach (var text in new[]
                 {
                     SettingsWindow.RewriteConsentText(AnthropicApiProvider.ProviderId),
                     SettingsWindow.CorrectionConsentText(AnthropicApiProvider.ProviderId),
                     SettingsWindow.RewriteCaption(AnthropicApiProvider.ProviderId),
                 })
        {
            Assert.Contains(claude, text, StringComparison.Ordinal);
            Assert.DoesNotContain(other, text, StringComparison.Ordinal);
        }

        foreach (var text in new[]
                 {
                     SettingsWindow.RewriteConsentText(OpenAiCompatProvider.ProviderId),
                     SettingsWindow.CorrectionConsentText(OpenAiCompatProvider.ProviderId),
                     SettingsWindow.RewriteCaption(OpenAiCompatProvider.ProviderId),
                 })
        {
            Assert.Contains(other, text, StringComparison.Ordinal);
            // Le point qui compte : plus une trace du destinataire d'origine.
            Assert.DoesNotContain("Anthropic", text, StringComparison.Ordinal);
        }
    }

    /// <summary>§7.18.2 — même repli que partout : un identifiant absent, vide ou inconnu
    /// est une installation Anthropic. Un libellé ne doit jamais rester sans destinataire
    /// nommé.</summary>
    [Fact]
    public void Un_prestataire_inconnu_nomme_le_prestataire_de_reference()
    {
        foreach (var id in new string?[] { null, "", "  ", "ANTHROPIC", "inconnu" })
        {
            Assert.Contains(AnthropicApiProvider.ProviderDisplayName,
                SettingsWindow.RewriteConsentText(id), StringComparison.Ordinal);
            Assert.Contains(AnthropicApiProvider.ProviderDisplayName,
                SettingsWindow.CorrectionConsentText(id), StringComparison.Ordinal);
        }
    }
}
