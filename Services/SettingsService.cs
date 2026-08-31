// Services/SettingsService.cs — persistance JSON atomique (§10.1)
using System.IO;
using System.Text.Json;
using VoxLocal.Models;

namespace VoxLocal.Services;

/// <summary>
/// %APPDATA%\VoxLocal\settings.json. Écriture atomique : fichier temporaire puis
/// File.Replace (File.Move à la toute première écriture). Un fichier corrompu ne
/// bloque jamais le démarrage : renommé en .bak, valeurs par défaut recréées.
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private readonly Logger _log;
    private readonly object _gate = new();
    private readonly string _path;

    /// <param name="directory">Dossier de stockage. Null = %APPDATA%\VoxLocal (production).
    /// Paramétrable UNIQUEMENT pour les tests, sur le modèle exact de
    /// <see cref="CredentialStore"/> : le test de fumée du sélecteur de prestataire (§9.8,
    /// §7.18.4) doit passer par <c>Save()</c> — sans ce paramètre, il écraserait le vrai
    /// settings.json de qui lance la suite.</param>
    public SettingsService(Logger log, string? directory = null)
    {
        _log = log;
        var dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoxLocal");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "settings.json");
        Current = Settings.CreateDefault();
    }

    public Settings Current { get; private set; }

    public Settings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path))
            {
                Current = Settings.CreateDefault();
                SaveLocked();
                _log.Info("settings.json absent — valeurs par défaut créées.");
                return Current;
            }

            try
            {
                var json = File.ReadAllText(_path);
                var loaded = JsonSerializer.Deserialize<Settings>(json, JsonOpts)
                             ?? throw new JsonException("Désérialisation nulle");
                Sanitize(loaded);
                Current = loaded;
                _log.Info("settings.json chargé.");
            }
            catch (Exception ex)
            {
                _log.Error("settings.json illisible — retour aux valeurs par défaut", ex);
                TryBackupCorrupt();
                Current = Settings.CreateDefault();
                SaveLocked();
            }
            return Current;
        }
    }

    public void Save()
    {
        lock (_gate)
        {
            SaveLocked();
        }
    }

    private void SaveLocked()
    {
        try
        {
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, JsonOpts));
            if (File.Exists(_path))
                File.Replace(tmp, _path, destinationBackupFileName: null);
            else
                File.Move(tmp, _path);
        }
        catch (Exception ex)
        {
            _log.Error("Échec d'écriture de settings.json", ex);
        }
    }

    private void TryBackupCorrupt()
    {
        try
        {
            var bak = _path + ".bak";
            if (File.Exists(bak)) File.Delete(bak);
            File.Move(_path, bak);
        }
        catch
        {
            // best-effort
        }
    }

    /// <summary>Bornes des réglages (§9.3, §4.4) appliquées au chargement.</summary>
    /// <summary>Public parce que TESTABLE : le chemin de <c>settings.json</c> est fixe, et
    /// un test qui passerait par <see cref="Load"/> écraserait les réglages réels de
    /// l'utilisateur. L'assainissement, lui, est une fonction pure sur un objet.</summary>
    public static void Sanitize(Settings s)
    {
        s.Audio.SilenceDurationMs = Math.Clamp(s.Audio.SilenceDurationMs, 200, 1500);
        s.Transcription.PartialIntervalMs = Math.Clamp(s.Transcription.PartialIntervalMs, 200, 1000);
        s.Transcription.FinalThreads = Math.Clamp(s.Transcription.FinalThreads, 1, 8);
        s.Transcription.AutoStopSilenceMs = Math.Clamp(s.Transcription.AutoStopSilenceMs, 1000, 5000);
        // AutoStopSilenceMs strictement supérieur à SilenceDurationMs (§4.4)
        if (s.Transcription.AutoStopSilenceMs <= s.Audio.SilenceDurationMs)
            s.Transcription.AutoStopSilenceMs = SettingsBounds.AutoStopFloor(s.Audio.SilenceDurationMs);
        // §7.10 : le matériau n'est plus un simple aplat translucide — il montre ce
        // qu'il y a derrière, flouté. L'ancien défaut (92 %) le rendait quasi opaque
        // et le verre invisible. Migration une-fois, gardée à la valeur exacte de
        // l'ancien défaut pour ne pas écraser un choix délibéré de l'utilisateur.
        if (s.Version < 2)
        {
            if (Math.Abs(s.Badge.Opacity - 0.92) < 0.001) s.Badge.Opacity = 0.72;
            s.Version = 2;
        }
        s.Badge.Opacity = Math.Clamp(s.Badge.Opacity, 0.40, 1.00);
        s.Bubble.MaxVisible = SettingsBounds.ClampMaxVisible(s.Bubble.MaxVisible);   // §7.9.6
        s.History.MaxEntries = Math.Clamp(s.History.MaxEntries, 1, 10_000);

        // Plan 27 (§7.18.2) : le PRESTATAIRE. Comparaison ordinale contre les deux
        // identifiants connus — absent, vide, inconnu ou d'une casse inattendue ⇒
        // `anthropic`. C'est la règle de non-régression écrite une fois : un
        // settings.json qui ignore ce champ est une installation Anthropic. Un
        // identifiant bricolé à la main ne doit PAS laisser la façade sans prestataire.
        if (!AiSettings.AvailableProviders.Contains(s.Ai.Provider, StringComparer.Ordinal))
            s.Ai.Provider = SettingsBounds.DefaultProvider;

        SanitizeCompat(s.Ai.Compat);

        // Lot 17 (§7.12) : délai de la retouche IA. En dessous de 5 s aucun appel
        // n'aboutit ; au-delà de 120 s l'utilisateur croit l'application figée.
        s.Ai.TimeoutSeconds = Math.Clamp(s.Ai.TimeoutSeconds, 5, 120);
        // Un modèle inconnu (settings.json bricolé à la main, ou modèle retiré du
        // catalogue) ferait échouer chaque retouche par un 404 incompréhensible.
        if (!AiSettings.AvailableModels.Any(m => m.Id == s.Ai.Model))
            s.Ai.Model = SettingsBounds.DefaultModel;
        // Lot 22 (§7.16) : l'effort de la retouche. On borne le VOCABULAIRE, on ne
        // « snappe » PAS la paire (modèle, effort) sur les cinq crans de l'échelle —
        // opus + effort faible écrit à la main reste un choix légitime, servi tel quel.
        // L'échelle est un chemin, pas une cage ; AiPower.LevelOf rend alors le cran le
        // plus proche, et l'interface nomme la paire réelle.
        s.Ai.Effort = AiPower.SanitizeEffort(s.Ai.Effort);

        // §7.12.1 (audit du 29/07/2026, S4) : migration du consentement. Une installation
        // où la retouche IA était DÉJÀ activée avant l'ajout du dialogue (§7.12.1) avait
        // opté en substance — on pose `ConsentGiven` sans jamais re-demander un consentement
        // donné. Symétrique du champ mort d'avant ce lot : sans la garde `Enabled`, on
        // armerait le consentement d'une installation qui n'a jamais rien activé.
        if (s.Ai.Enabled && !s.Ai.ConsentGiven)
            s.Ai.ConsentGiven = true;

        // Plan 28 (§7.13.9, §13) : la pièce jointe image ne part que si TROIS conditions
        // sont réunies — réglage, consentement image, capacité `SupportsImages`. Les deux
        // premières sont des réglages : elles se bornent ICI, et dans le sens sûr. Un
        // settings.json bricolé à la main qui activerait `attachImages` sans
        // `imagesConsentGiven` ne fera sortir aucun pixel.
        //
        // Aucune migration symétrique de celle du §7.12.1 ci-dessus, et c'est délibéré :
        // personne n'a pu « opter en substance » pour une fonctionnalité qui n'existait
        // pas — armer le consentement ici l'inventerait.
        if (s.Ai.AttachImages && !s.Ai.ImagesConsentGiven)
            s.Ai.AttachImages = false;

        // Lot 20 (§7.15.5) : délai DÉDIÉ de la correction automatique, borné plus court
        // que celui de la retouche. Ici l'utilisateur attend son texte au curseur, pas
        // devant une bulle : au-delà d'une dizaine de secondes, un texte brut immédiat
        // vaut mieux qu'un texte parfait en retard.
        s.Ai.AutoCorrectTimeoutSeconds = Math.Clamp(s.Ai.AutoCorrectTimeoutSeconds, 5, 30);
        if (!AiSettings.AvailableModels.Any(m => m.Id == s.Ai.AutoCorrectModel))
            s.Ai.AutoCorrectModel = SettingsBounds.DefaultAutoCorrectModel;

        // Lot 18 (§7.13.3) : borne de la sélection. Sous 200 caractères la
        // fonctionnalité n'aurait plus d'objet, au-delà de 100 000 l'appel serait
        // refusé par l'API après avoir fait patienter l'utilisateur pour rien.
        s.SelectionRewrite.MaxCharacters = Math.Clamp(s.SelectionRewrite.MaxCharacters, 200, 100_000);
        // Un raccourci sans modificateur (settings.json bricolé à la main) confisquerait
        // une touche nue dans TOUTES les applications (§6.5) : retour au défaut.
        if ((s.SelectionRewrite.Hotkey.Modifiers & 0x000B) == 0 || s.SelectionRewrite.Hotkey.VirtualKey == 0)
            s.SelectionRewrite.Hotkey = HotkeySettings.CreateSelectionDefault();

        SanitizeActions(s);
        s.Vocabulary.Rules.RemoveAll(r => string.IsNullOrWhiteSpace(r.From));

        // Lot 16 (§A4) : termes techniques — retirer les entrées vides, dédupliquer
        // (insensible à la casse, on garde la première graphie saisie).
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        s.Vocabulary.TechnicalTerms = s.Vocabulary.TechnicalTerms
            .Select(t => t?.Trim() ?? "")
            .Where(t => t.Length > 0 && seen.Add(t))
            .ToList();
    }

    /// <summary>
    /// Plan 27 (§7.18.4.1) : les réglages du prestataire « compatible OpenAI ».
    ///
    /// <para>Le PRÉRÉGLAGE fait foi hors « Personnalisé » : la base URL est réécrite
    /// depuis la table à chaque chargement. C'est délibéré — deux sources de vérité pour
    /// une même valeur donneraient un champ que l'utilisateur croit avoir modifié et que
    /// le prochain démarrage réécrit sous lui (§9.8). Sur « Personnalisé », l'URL saisie
    /// est la seule vérité : on la nettoie sans jamais la remplacer.</para>
    ///
    /// <para>Une base URL qui n'est pas une adresse http(s) ABSOLUE est vidée plutôt que
    /// gardée : <c>BuildEndpoint</c> en ferait une requête qui échoue au premier appel,
    /// avec un message de transport incompréhensible ; vide, c'est un prestataire non
    /// configuré, ce que les Paramètres savent dire. Les schémas exotiques
    /// (<c>file:</c>, <c>ftp:</c>) sont refusés au même titre.</para>
    /// </summary>
    private static void SanitizeCompat(CompatProviderSettings c)
    {
        // Préréglage inconnu, absent ou d'une casse inattendue ⇒ « Personnalisé ».
        var presetUrl = SettingsBounds.CompatPresetBaseUrl(c.Preset);
        if (presetUrl is null && !string.Equals(c.Preset, SettingsBounds.CompatPresetCustom, StringComparison.Ordinal))
            c.Preset = SettingsBounds.CompatPresetCustom;

        if (presetUrl is not null)
        {
            c.BaseUrl = presetUrl;              // le préréglage fait foi
        }
        else
        {
            var url = (c.BaseUrl ?? "").Trim();
            c.BaseUrl = IsAbsoluteHttpUrl(url) ? url : "";
        }

        // §7.18.6 (révision du 28/08/2026, Annexe D 164) : une saisie qui a la FORME d'une
        // clé n'est pas un modèle — elle est VIDÉE, jamais gardée : sinon la clé reste en
        // clair dans settings.json (vécu à la recette du 28/08). Puis un champ vide reçoit
        // le défaut VÉRIFIÉ du préréglage, s'il en a un — c'est ce qui rend « coller la
        // clé » suffisant sur OpenAI. Un modèle saisi par l'utilisateur n'est jamais écrasé.
        var (modeleParDefaut, rapideParDefaut) = SettingsBounds.CompatPresetDefaultModels(c.Preset);
        c.Model = SettingsBounds.ClampCompatModel(c.Model);
        if (SettingsBounds.LooksLikeSecret(c.Model)) c.Model = "";
        if (c.Model.Length == 0) c.Model = modeleParDefaut;
        c.FastModel = SettingsBounds.ClampCompatModel(c.FastModel);
        if (SettingsBounds.LooksLikeSecret(c.FastModel)) c.FastModel = "";
        if (c.FastModel.Length == 0) c.FastModel = rapideParDefaut;
        // §7.16.2 : le vocabulaire de l'effort, comme chez Claude — jamais « snappé ».
        c.Effort = AiPower.SanitizeEffort(c.Effort);
    }

    /// <summary>§7.18.4.1 : une base URL exploitable est absolue et en http(s) — rien
    /// d'autre ne peut être posté par <c>HttpClient</c>. Fonction pure, testée avec
    /// <see cref="SanitizeCompat"/>.</summary>
    private static bool IsAbsoluteHttpUrl(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
           && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)
               || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal));

    /// <summary>
    /// Lot 19 (§7.14, §9.9) : droits accordés aux outils. Depuis la décision D1′ il n'y a
    /// plus ni URL ni jeton à valider — le registre des serveurs appartient à Claude Code
    /// (§7.14.1). Restent quatre invariants dont la violation ne se verrait qu'à l'appel :
    /// un nom de serveur vide ou dupliqué, un outil listé deux fois, un outil autorisé
    /// qui n'est pas un nom d'outil MCP, et — le seul qui protège vraiment —
    /// <c>mcp__voxlocal__*</c>, dont l'autorisation garantirait un interblocage
    /// (§7.14.7, piège 8).
    /// </summary>
    private static void SanitizeActions(Settings s)
    {
        s.Actions.TimeoutSeconds = Math.Clamp(s.Actions.TimeoutSeconds, 20, 600);

        // §7.14.8 — ces deux valeurs partent en ARGUMENTS de ligne de commande. Elles
        // sont donc bornées à une liste close : `settings.json` est un fichier en clair
        // que l'utilisateur édite, et un `--model` arbitraire est au mieux un appel qui
        // échoue, au pire une chaîne qu'on n'a pas choisie sur la ligne de commande.
        var modele = (s.Actions.Model ?? "").Trim().ToLowerInvariant();
        s.Actions.Model = modele is "sonnet" or "opus" or "fable" or "haiku" ? modele : "sonnet";

        var effort = (s.Actions.Effort ?? "").Trim().ToLowerInvariant();
        s.Actions.Effort = effort is "low" or "medium" or "high" or "xhigh" or "max" ? effort : "low";

        var names = new HashSet<string>(StringComparer.Ordinal);
        var kept = new List<McpServerPermissions>();
        foreach (var server in s.Actions.Servers)
        {
            if (server is null) continue;
            server.Name = (server.Name ?? "").Trim();
            if (server.Name.Length == 0 || !names.Add(server.Name)) continue;

            server.KnownTools = DistinctTools(server.KnownTools);
            server.ReadTools = Distinct(server.ReadTools);
            server.WriteTools = Distinct(server.WriteTools);

            // v1.7 — deux invariants que l'interface tient déjà mais que le FICHIER ne
            // tenait pas, et qui ne se verraient qu'à l'appel :
            //
            // 1. un droit ne porte que sur un outil du cache. Un nom hors cache ne serait
            //    jamais refusé nommément (§7.14.4, règle 2 bis) tout en étant autorisé —
            //    exactement le trou qu'on vient de fermer ;
            // 2. lecture et écriture sont EXCLUSIVES. Un outil dans les deux listes
            //    entrerait dans l'allowlist de l'appel 1, qui doit être en lecture seule.
            //    L'écriture gagne : c'est l'intention la plus restrictive à l'appel 1.
            var known = server.KnownTools.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
            server.WriteTools.RemoveAll(t => !known.Contains(t));
            server.ReadTools.RemoveAll(t => !known.Contains(t) || server.WriteTools.Contains(t, StringComparer.Ordinal));

            // Une entrée sans le moindre outil connu ni le moindre droit ne sert à rien.
            // C'est le cas des entrées héritées de la voie connector abandonnée
            // (Annexe D 83) : `{ "name": "linear", "url": … }` ne correspondra jamais à
            // « claude.ai Linear », le nom que rend `claude mcp list` (§7.14.3).
            if (server.KnownTools.Count == 0 && server.ReadTools.Count == 0 && server.WriteTools.Count == 0)
                continue;

            kept.Add(server);
        }
        s.Actions.Servers = kept;

        // Plus un seul droit ⇒ plus rien à activer. Sans cela, `Enabled` resterait vrai
        // sur une configuration devenue vide et le bouton « Agir » s'afficherait pour
        // échouer au premier clic.
        if (!s.Actions.Servers.Any(x => x.ReadTools.Count > 0 || x.WriteTools.Count > 0))
            s.Actions.Enabled = false;

        static List<string> Distinct(List<string>? tools)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return (tools ?? new List<string>())
                .Select(t => t?.Trim() ?? "")
                .Where(t => ClaudeCodeAgent.IsAllowableMcpTool(t) && seen.Add(t))
                .ToList();
        }

        static List<McpKnownTool> DistinctTools(List<McpKnownTool>? tools)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return (tools ?? new List<McpKnownTool>())
                .Where(t => t is not null)
                .Select(t => { t.Name = (t.Name ?? "").Trim(); t.Description = (t.Description ?? "").Trim(); return t; })
                .Where(t => ClaudeCodeAgent.IsAllowableMcpTool(t.Name) && seen.Add(t.Name))
                .ToList();
        }
    }
}
