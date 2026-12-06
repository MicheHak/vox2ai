// Services/AiPower.cs — l'échelle de puissance de l'IA (§7.16, lot 22)
using VoxLocal.Models;
using VoxLocal.Resources;

namespace VoxLocal.Services;

/// <summary>
/// Un cran de l'échelle : ce que la molette désigne, et ce que l'appel réseau enverra.
/// </summary>
/// <param name="Level">1..5.</param>
/// <param name="Model">Identifiant de <see cref="AiSettings.AvailableModels"/>.</param>
/// <param name="Effort">
/// <c>null</c> signifie « le champ est OMIS de la requête », pas « effort faible ».
/// C'est le cran 1 (Haiku 4.5), dont l'API REFUSE le paramètre — 400 systématique,
/// Annexe D 113. Faire porter l'omission par le TYPE plutôt que par un <c>if</c> enfoui
/// est l'unique raison pour laquelle ce champ est nullable.
/// </param>
/// <param name="LabelKey">Clé du libellé complet (§18), pour la bulle de puissance et
/// l'onglet IA.</param>
/// <param name="ShortLabelKey">Clé du mot de la légende du pas-à-pas.</param>
public readonly record struct AiRung(
    int Level, string Model, string? Effort, string LabelKey, string ShortLabelKey)
{
    /// <summary>Le thinking adaptatif suit exactement l'effort : les deux sont arrivés
    /// avec la génération 4.6 et le modèle du cran 1 n'accepte ni l'un ni l'autre.
    /// Dérivé plutôt que stocké — deux champs à tenir en phase finissent déphasés.</summary>
    public bool Thinking => Effort is not null;

    /// <summary>Annexe D 201 : résolus à la LECTURE, jamais dans la table. Celle-ci est
    /// statique, et rien ne garantit qu'elle ne soit pas construite avant que la langue
    /// soit posée (§18.3) — elle figerait alors le français pour toute la session.</summary>
    public string Label => Loc.T(LabelKey);

    public string ShortLabel => Loc.T(ShortLabelKey);
}

/// <summary>
/// §7.16 — l'échelle de puissance de la retouche IA, en cinq crans qui mêlent le MODÈLE
/// et l'EFFORT de raisonnement. Le cran 3 reproduit exactement le comportement d'avant
/// le lot 22 (Sonnet 5, <c>Effort.Medium</c>, thinking adaptatif, 8192 jetons, délai 30 s).
///
/// Tout est PUR et sans état : c'est le patron du dépôt pour ce qui décide de la forme
/// d'un appel réseau — <see cref="AiRewriteService.SupportsEffort"/>,
/// <see cref="AiRewriteService.ShouldAutoCorrect"/>, <c>ClaudeCodeAgent.BuildInvocation</c>,
/// <c>DragLift.OriginFor</c>. Ce qui décide d'un envoi ne vit pas au milieu de l'envoi :
/// autrement rien ne peut s'y accrocher en test, et le lot 19 est tombé deux fois pour
/// cette seule raison.
///
/// DEUX SOURCES DE VÉRITÉ ÉCARTÉES (Annexe D 120). Le cran n'est PAS persisté : il se
/// DÉDUIT de la paire (<see cref="AiSettings.Model"/>, <see cref="AiSettings.Effort"/>),
/// qui reste la seule vérité. Un champ <c>ai.powerLevel</c> se serait périmé dès qu'un
/// autre chemin aurait touché le modèle, et <c>Sanitize</c> aurait dû arbitrer entre deux
/// champs décrivant la même chose — sans arbitrage correct possible. L'invariant
/// <c>LevelOf(Rung(n)) == n</c> est ce qui rend la déduction sûre ; il est testé.
///
/// L'ÉCHELLE EST UN CHEMIN, PAS UNE CAGE. <c>Sanitize</c> borne le vocabulaire de
/// l'effort, il ne « snappe » pas la paire sur l'échelle : <c>opus + low</c> écrit à la
/// main dans settings.json reste légitime et sera servi tel quel. <see cref="LevelOf"/>
/// rend alors le cran le plus PROCHE, et l'interface nomme la paire réelle plutôt que le
/// libellé du cran.
/// </summary>
public static class AiPower
{
    public const int MinLevel = 1;
    public const int MaxLevel = 5;

    /// <summary>Le cran de <see cref="AiSettings"/> par défaut — celui d'avant le lot 22.</summary>
    public const int DefaultLevel = 3;

    private const string ModelHaiku = "claude-haiku-4-5";
    private const string ModelSonnet = "claude-sonnet-5";
    private const string ModelOpus = "claude-opus-5";

    /// <summary>
    /// L'échelle. Le cran 1 stocke « medium » comme tous les autres : rien de <c>null</c>
    /// dans settings.json, et l'omission reste décidée à un seul endroit
    /// (<see cref="EffortFor"/>, qui replie <see cref="AiRewriteService.SupportsEffort"/>).
    ///
    /// Le libellé du cran 1 annonce sa limite plutôt que de la taire : sans effort NI
    /// thinking, ce modèle rend une COMPRESSION là où on demandait une amélioration —
    /// c'est le test terrain du 26/07 (§7.12.4), qui portait sur une configuration déjà
    /// SUPÉRIEURE à celle-ci (Sonnet, effort faible). Le cran existe parce que le bout
    /// bon marché de l'échelle a un usage réel — corriger des fautes, traduire — mais
    /// promettre du jugement à ce niveau serait un mensonge mesuré.
    /// </summary>
    private static readonly AiRung[] Scale =
    {
        new(1, ModelHaiku,  "medium", "Power_Claude_Rung1", "Power_Rung_Minimum"),
        new(2, ModelSonnet, "low",    "Power_Claude_Rung2", "Power_Rung_Fast"),
        new(3, ModelSonnet, "medium", "Power_Claude_Rung3", "Power_Rung_Balanced"),
        new(4, ModelOpus,   "medium", "Power_Claude_Rung4", "Power_Rung_Careful"),
        new(5, ModelOpus,   "high",   "Power_Claude_Rung5", "Power_Rung_Maximum"),
    };

    /// <summary>Le cran <paramref name="level"/>, borné. Ne lève jamais.</summary>
    public static AiRung Rung(int level)
    {
        var n = Math.Clamp(level, MinLevel, MaxLevel);
        // Le cran 1 ne peut PAS porter d'effort, quoi que dise la table : EffortFor
        // tranche, pour que la règle vive à un seul endroit.
        var r = Scale[n - 1];
        return r with { Effort = EffortFor(r.Model, r.Effort) };
    }

    /// <summary>
    /// Le cran le plus PROCHE de la paire donnée. Une paire hors échelle (settings.json
    /// bricolé, ou modèle choisi avant le lot 22) doit rendre un cran affichable, pas une
    /// exception ni un défaut arbitraire.
    ///
    /// À égalité de distance, le cran le plus BAS : on ne surclasse jamais silencieusement
    /// la dépense sur la clé de l'utilisateur.
    /// </summary>
    public static int LevelOf(string? model, string? effort)
    {
        var score = ScoreOf(model, effort);
        var best = DefaultLevel;
        var bestDistance = int.MaxValue;
        for (var n = MinLevel; n <= MaxLevel; n++)
        {
            var r = Scale[n - 1];
            var d = Math.Abs(ScoreOf(r.Model, r.Effort) - score);
            if (d < bestDistance) { bestDistance = d; best = n; }   // strict : l'égalité garde le plus bas
        }
        return best;
    }

    /// <summary>Position sur l'échelle. L'effort d'un modèle qui le REFUSE ne compte pas :
    /// il n'est jamais envoyé, il ne peut donc pas décrire une puissance.
    ///
    /// Le test <c>m.Length > 0</c> n'est pas de la coquetterie : sur une chaîne vide,
    /// <see cref="AiRewriteService.SupportsEffort"/> répond <c>false</c> pour dire « je ne
    /// peux pas me prononcer », pas « ce modèle refuse ». Sans lui, un modèle absent
    /// (settings.json tronqué) voyait son effort ignoré et retombait au cran 2 au lieu du
    /// cran 3 — trouvé par <c>Une_paire_hors_echelle_retombe_sur_le_cran_le_plus_proche</c>.</summary>
    private static int ScoreOf(string? model, string? effort)
    {
        var m = (model ?? string.Empty).Trim();
        var rank = m.StartsWith(ModelHaiku, StringComparison.OrdinalIgnoreCase) ? 0
                 : m.StartsWith(ModelOpus, StringComparison.OrdinalIgnoreCase) ? 4
                 : 2;   // Sonnet, et tout modèle inconnu — présumé de sa classe, comme SupportsEffort
        if (m.Length > 0 && !AiRewriteService.SupportsEffort(m)) return rank;
        return rank + SanitizeEffort(effort) switch { "low" => 0, "high" => 2, _ => 1 };
    }

    /// <summary>Déplace de <paramref name="notches"/> crans, borné. Ne lève jamais.</summary>
    public static int Step(int level, int notches)
    {
        var start = Math.Clamp(level, MinLevel, MaxLevel);
        // Somme en long : une rafale d'inertie peut présenter un nombre de crans absurde,
        // et un débordement d'entier ferait basculer la molette dans l'autre sens.
        return (int)Math.Clamp((long)start + notches, MinLevel, MaxLevel);
    }

    /// <summary>
    /// Écrit le cran dans les réglages. N'écrit QUE le modèle et l'effort de la retouche :
    /// la correction automatique (§7.15) a son propre modèle et son propre délai, et la
    /// molette ne doit jamais les emporter — elle tourne à chaque dictée, son budget de
    /// latence est un autre budget. Un test l'épingle.
    /// </summary>
    /// <returns>Vrai si quelque chose a changé.</returns>
    public static bool Apply(AiSettings ai, int level)
    {
        var r = Scale[Math.Clamp(level, MinLevel, MaxLevel) - 1];
        // La table est la source : on stocke son effort NOMINAL (jamais null), l'omission
        // se décide à l'envoi.
        if (ai.Model == r.Model && ai.Effort == r.Effort) return false;
        ai.Model = r.Model;
        ai.Effort = r.Effort!;
        return true;
    }

    /// <summary>
    /// Borne le vocabulaire de <see cref="AiSettings.Effort"/>. <c>xhigh</c> et <c>max</c>
    /// sont rabattus sur <c>high</c> plutôt que sur le défaut : ils expriment une intention
    /// que l'échelle sait honorer à son maximum. Le reste retombe sur « medium ».
    ///
    /// Volontairement, l'échelle ne les PROPOSE pas : toute valeur acceptée doit être
    /// atteignable par l'interface, sinon elle n'est ni testée ni observée — c'est la
    /// leçon exacte de l'Annexe D 113, où un réglage inatteignable a fait tomber un lot
    /// entier sans que rien ne le montre.
    /// </summary>
    public static string SanitizeEffort(string? effort)
        => (effort ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "low" => "low",
            "high" or "xhigh" or "max" => "high",
            _ => "medium",
        };

    /// <summary>
    /// L'effort RÉELLEMENT envoyé, ou <c>null</c> si le champ doit être omis.
    ///
    /// C'est LA fonction qui décide de la forme de la requête, et elle replie
    /// <see cref="AiRewriteService.SupportsEffort"/> pour que la garde soit impossible à
    /// oublier : même un settings.json qui associe Haiku à un effort élevé sort ici en
    /// <c>null</c>. Sans elle, chaque appel du cran 1 partirait en 400 avec un journal
    /// muet sur le paramètre fautif (Annexe D 113).
    /// </summary>
    public static string? EffortFor(string? model, string? effort)
        => AiRewriteService.SupportsEffort(model) ? SanitizeEffort(effort) : null;

    /// <summary>
    /// Plafond de jetons de la retouche. ATTENTION : il couvre le raisonnement ET la
    /// réponse (§7.12.4). Un effort élevé peut consommer une large part du budget en
    /// pensée, donc le plafond monte avec lui — à 8192, le cran 5 rendrait un JSON coupé
    /// en plein milieu, que l'appelant diagnostiquerait « schéma non respecté ».
    /// </summary>
    public static int MaxTokensFor(string? effectiveEffort)
        => SanitizeEffort(effectiveEffort) == "high" ? 16384 : 8192;

    /// <summary>
    /// §7.13.7 — ce cran RAISONNE-T-IL ? Vrai à partir du cran 3.
    ///
    /// GARDE-FOU, ET NON CORRECTIF DE LATENCE — la nuance est la seule chose à retenir
    /// ici, parce que la première version de ce commentaire affirmait le contraire.
    /// Mesuré depuis (Annexe D 133) : sur une question, le raisonnement adaptatif produit
    /// **0 jeton au cran 3 et 30 au cran 5**. Le modèle a le droit de penser et choisit de
    /// ne pas le faire — une question n'en a pas besoin. Couper la pensée sous le cran 3
    /// ne retire donc rien de mesurable, et l'attente vient d'ailleurs : de la LONGUEUR de
    /// la réponse produite, à débit constant d'environ 52 jetons/seconde tous crans
    /// confondus.
    ///
    /// Ce qui reste vrai, et vaut de garder la fonction : elle GARANTIT que le bas de
    /// l'échelle ne paiera jamais une pensée, y compris si un futur modèle devient zélé.
    /// La frontière est celle que les LIBELLÉS annoncent déjà à la molette — « Minimal »,
    /// « Rapide », puis « Équilibré », « Puissant », « Maximal » — et elle passe SOUS le
    /// cran 3, donc le comportement de référence du §7.16.2 ne bouge pas.
    ///
    /// Ne vaut QUE pour la question. La retouche (§7.12) garde l'adaptatif à tous les
    /// crans, et ce n'est pas un oubli : le test terrain du 26/07 a mesuré qu'un effort
    /// trop bas y produit une COMPRESSION au lieu d'une amélioration (§7.12.4) — et là,
    /// contrairement à la question, le modèle pense pour de bon (73 jetons au cran 4,
    /// 185 au cran 5, Annexe D 133).
    /// </summary>
    public static bool ThinksAt(int level) => Math.Clamp(level, MinLevel, MaxLevel) >= 3;

    /// <summary>
    /// Plancher de délai du cran, en secondes (0 = aucun). Les crans hauts pensent
    /// longtemps : sans plancher, monter la molette rendrait un « La retouche a pris trop
    /// de temps » — demander plus de puissance produirait un ÉCHEC, et
    /// <c>MaxRetries = 1</c> le ferait facturer deux fois (Annexe D 121).
    ///
    /// Un PLANCHER, jamais une écriture de <see cref="AiSettings.TimeoutSeconds"/> :
    /// celui-ci est un réglage de l'utilisateur, et l'écraser ferait que le cran 3 ne
    /// serait plus le comportement d'avant pour qui l'a porté à 45 s.
    /// </summary>
    public static int TimeoutFloorFor(int level)
        => Math.Clamp(level, MinLevel, MaxLevel) switch { 5 => 90, 4 => 60, _ => 0 };

    /// <summary>
    /// Délai du client SDK, PARTAGÉ entre la retouche et la correction (§7.15.5) : le plus
    /// long des deux réglages, plus le plancher du cran. Le délai court de la correction
    /// est tenu par son propre jeton d'annulation, pas par le client — sans ce maximum,
    /// régler la retouche à 5 s couperait aussi les corrections.
    ///
    /// Au cran 3 : <c>max(30, 10, 0) = 30</c> — strictement le comportement d'avant.
    /// </summary>
    public static int ClientTimeoutSeconds(int rewriteSeconds, int autoCorrectSeconds, int level)
        => Math.Clamp(
            Math.Max(Math.Max(rewriteSeconds, autoCorrectSeconds), TimeoutFloorFor(level)), 5, 120);

    // ─── §7.16.2 (révision du 28/08/2026) : l'échelle du prestataire compatible ────────
    //
    // Le seul préréglage du prestataire compatible qui porte une échelle est OpenAI. Les
    // noms et les tarifs de la famille GPT-5.6 ont été VÉRIFIÉS sur la documentation
    // d'OpenAI le 28/08/2026 (§7.18.6) — jamais devinés, c'est la condition qui lève
    // l'interdit des identifiants tiers en dur. Même invariant que l'échelle Claude
    // (CompatLevelOf(CompatRung(n)) == n, testé), même « chemin, pas une cage ».

    private const string PresetOpenAi = "openai";
    private const string ModelLuna = "gpt-5.6-luna";
    private const string ModelTerra = "gpt-5.6-terra";
    private const string ModelSol = "gpt-5.6-sol";

    /// <summary>Tous les crans portent un effort : ce sont des modèles à raisonnement, et
    /// <c>reasoning_effort</c> y est accepté partout — le cran 1 n'a donc pas l'omission
    /// forcée de Haiku (Annexe D 113), il a l'effort le plus bas.</summary>
    private static readonly AiRung[] OpenAiScale =
    {
        new(1, ModelLuna,  "low",    "Power_OpenAi_Rung1", "Power_Rung_Minimum"),
        new(2, ModelLuna,  "medium", "Power_OpenAi_Rung2", "Power_Rung_Fast"),
        new(3, ModelTerra, "medium", "Power_OpenAi_Rung3", "Power_Rung_Balanced"),
        new(4, ModelSol,   "medium", "Power_OpenAi_Rung4", "Power_Rung_Careful"),
        new(5, ModelSol,   "high",   "Power_OpenAi_Rung5", "Power_Rung_Maximum"),
    };

    private static AiRung[]? CompatScale(string? preset)
        => string.Equals(preset, PresetOpenAi, StringComparison.Ordinal) ? OpenAiScale : null;

    /// <summary>Ce préréglage a-t-il une échelle ? C'est ce que le prestataire compatible
    /// déclare en capacité (<c>SupportsPowerScale</c>) — la molette n'interroge jamais un
    /// identifiant (§7.18.1).</summary>
    public static bool HasCompatScale(string? preset) => CompatScale(preset) is not null;

    /// <summary>Le cran d'un préréglage à échelle, borné. Sans échelle : un cran NEUTRE
    /// (niveau par défaut, modèle vide, libellé explicite) — jamais une exception, jamais
    /// un modèle Claude servi par erreur à un autre fournisseur.</summary>
    public static AiRung CompatRung(string? preset, int level)
    {
        var scale = CompatScale(preset);
        // Légende vide : ce cran ne s'affiche jamais, la section et la bulle sont masquées
        // sans échelle (§7.16.4).
        if (scale is null) return new AiRung(DefaultLevel, "", null, "Power_NoScale", "");
        return scale[Math.Clamp(level, MinLevel, MaxLevel) - 1];
    }

    /// <summary>Le cran le plus PROCHE de la paire compatible — même règle que
    /// <see cref="LevelOf(string?, string?)"/> : une paire hors échelle rend un cran
    /// affichable, à égalité le plus bas. Sans échelle, le cran par défaut.</summary>
    public static int CompatLevelOf(string? preset, string? model, string? effort)
    {
        var scale = CompatScale(preset);
        if (scale is null) return DefaultLevel;

        var score = CompatScore(scale, model, effort);
        var best = DefaultLevel;
        var bestDistance = int.MaxValue;
        for (var n = MinLevel; n <= MaxLevel; n++)
        {
            var d = Math.Abs(CompatScore(scale, scale[n - 1].Model, scale[n - 1].Effort) - score);
            if (d < bestDistance) { bestDistance = d; best = n; }   // strict : l'égalité garde le plus bas
        }
        return best;
    }

    /// <summary>Position sur l'échelle : rang du modèle (ordre d'apparition — Luna 0,
    /// Terra 1, Sol 2 ; inconnu ⇒ le milieu, comme un modèle inconnu chez Claude) fois
    /// trois, plus le rang de l'effort.</summary>
    private static int CompatScore(AiRung[] scale, string? model, string? effort)
    {
        var m = (model ?? string.Empty).Trim();
        int rank = -1, distinct = 0;
        string? previous = null;
        foreach (var r in scale)
        {
            if (string.Equals(r.Model, previous, StringComparison.Ordinal)) continue;
            if (string.Equals(r.Model, m, StringComparison.OrdinalIgnoreCase)) rank = distinct;
            distinct++;
            previous = r.Model;
        }
        if (rank < 0) rank = distinct / 2;
        return rank * 3 + SanitizeEffort(effort) switch { "low" => 0, "high" => 2, _ => 1 };
    }

    /// <summary>Écrit le cran dans la paire compatible — le modèle et l'effort, JAMAIS le
    /// modèle rapide (la correction garde le sien, §7.15.3). Faux si le préréglage n'a pas
    /// d'échelle ou si rien ne change.</summary>
    public static bool CompatApply(CompatProviderSettings compat, int level)
    {
        var scale = CompatScale(compat.Preset);
        if (scale is null) return false;
        var r = scale[Math.Clamp(level, MinLevel, MaxLevel) - 1];
        if (compat.Model == r.Model && compat.Effort == r.Effort) return false;
        compat.Model = r.Model;
        compat.Effort = r.Effort!;
        return true;
    }

    /// <summary>L'effort RÉELLEMENT envoyé au prestataire compatible : celui du cran sur un
    /// préréglage à échelle, <c>null</c> (champ omis) partout ailleurs — un
    /// <c>reasoning_effort</c> fait répondre 400 à qui ne le connaît pas (§7.18.4).</summary>
    public static string? CompatEffortFor(string? preset, string? effort)
        => HasCompatScale(preset) ? SanitizeEffort(effort) : null;

    // ─── Les surcharges « réglages » : QUELLE paire porte le cran ───────────────────
    //
    // Ce n'est pas « est-ce Anthropic ? » posé à un prestataire — ce que le §7.18.1
    // proscrit — c'est une propriété du modèle de données : la paire Claude vit dans
    // (ai.model, ai.effort), celle du compatible dans (ai.compat.model, ai.compat.effort),
    // et ai.provider dit laquelle est en service. Le contrôleur de la molette et l'onglet
    // IA ne connaissent que ces quatre fonctions.

    private static bool UsesCompatPair(AiSettings ai)
        => string.Equals(ai.Provider, OpenAiCompatProvider.ProviderId, StringComparison.Ordinal);

    /// <summary>Le prestataire en service a-t-il une échelle ? Claude toujours ; le
    /// compatible selon son préréglage.</summary>
    public static bool HasScaleFor(AiSettings ai)
        => !UsesCompatPair(ai) || HasCompatScale(ai.Compat.Preset);

    public static int CurrentLevel(AiSettings ai)
        => UsesCompatPair(ai)
            ? CompatLevelOf(ai.Compat.Preset, ai.Compat.Model, ai.Compat.Effort)
            : LevelOf(ai.Model, ai.Effort);

    public static AiRung RungFor(AiSettings ai, int level)
        => UsesCompatPair(ai) ? CompatRung(ai.Compat.Preset, level) : Rung(level);

    public static bool ApplyFor(AiSettings ai, int level)
        => UsesCompatPair(ai) ? CompatApply(ai.Compat, level) : Apply(ai, level);

    /// <summary>La paire RÉELLE en service, prête pour le journal : le modèle est MASQUÉ
    /// s'il a la forme d'une clé (§7.18.5 — sur le compatible c'est une saisie libre), et
    /// l'effort est celui qui part (ou <c>null</c> s'il est omis).</summary>
    public static (string Model, string? Effort) PairFor(AiSettings ai)
        => UsesCompatPair(ai)
            ? (SettingsBounds.MaskModelForLog(ai.Compat.Model), CompatEffortFor(ai.Compat.Preset, ai.Compat.Effort))
            : (ai.Model, EffortFor(ai.Model, ai.Effort));
}
