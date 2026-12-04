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
    private readonly IPersistentStore _store;

    /// <param name="directory">Dossier de stockage. Null = %APPDATA%\VoxLocal (production).
    /// Paramétrable UNIQUEMENT pour les tests, sur le modèle exact de
    /// <see cref="CredentialStore"/> : le test de fumée du sélecteur de prestataire (§9.8,
    /// §7.18.4) doit passer par <c>Save()</c> — sans ce paramètre, il écraserait le vrai
    /// settings.json de qui lance la suite.</param>
    /// <param name="store">Stockage injectable (§10.1 contrat 6). Null = le vrai système de
    /// fichiers. La suite s'en sert pour faire ÉCHOUER une écriture sans disque plein réel.</param>
    public SettingsService(Logger log, string? directory = null, IPersistentStore? store = null)
    {
        _log = log;
        _store = store ?? FileSystemStore.Instance;
        var dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoxLocal");
        _store.CreateDirectory(dir);
        _path = Path.Combine(dir, "settings.json");
        Current = Settings.CreateDefault();
    }

    public Settings Current { get; private set; }

    public Settings Load()
    {
        lock (_gate)
        {
            if (!_store.Exists(_path))
            {
                // §18.4 (révision du 14/09/2026) : des réglages NEUFS se normalisent avant
                // la première écriture et avant le premier affichage. `CreateDefault` pose
                // une langue VIDE — « pas encore choisie » —, et c'est `Sanitize` qui la
                // ramène au défaut du poste : la culture de Windows si c'est du français,
                // sinon l'anglais. Sans cet appel, le VRAI premier lancement partait en
                // français sur un Windows anglais, et la ligne « English » de l'écran ①
                // n'était même pas montrée comme retenue (§17.4, ①).
                Current = FreshSettings();
                LastSave = SaveLocked();
                _log.Info("settings.json absent — valeurs par défaut créées.");
                return Current;
            }

            try
            {
                var json = _store.ReadAllText(_path);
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

                // Même contrat qu'au chemin « fichier absent » (§18.4) : une récupération
                // après corruption produit elle aussi des réglages neufs, et ils doivent
                // être normalisés avant d'être écrits et affichés.
                Current = FreshSettings();
                LastSave = SaveLocked();
            }
            return Current;
        }
    }

    /// <summary>
    /// Des réglages NEUFS, déjà normalisés (§18.4, §10.1). Les deux chemins de création de
    /// <see cref="Load"/> — fichier absent, fichier illisible — passent par ici : ce qui
    /// dépend du poste (la langue du §18.4) est posé par <see cref="Sanitize"/>, jamais par
    /// <c>CreateDefault</c>, dont chaque appel dépendrait alors de la culture du thread
    /// courant, y compris au milieu d'une désérialisation.
    /// </summary>
    private static Settings FreshSettings()
    {
        var fresh = Settings.CreateDefault();
        Sanitize(fresh);
        return fresh;
    }

    /// <summary>Résultat de la DERNIÈRE écriture tentée (§10.1 contrat 1). Observable par
    /// qui n'appelle pas <see cref="Save"/> lui-même — la barre d'état des Paramètres, par
    /// exemple, quand le réglage a été écrit par un autre chemin.</summary>
    public PersistResult LastSave { get; private set; } = PersistResult.Ok;

    /// <summary>Écrit les réglages et rend le RÉSULTAT. Ne lève jamais : un disque plein est
    /// une cause du domaine, pas une exception qui traverse l'UI (§10.1 contrat 1).</summary>
    public PersistResult Save()
    {
        lock (_gate)
        {
            return LastSave = SaveLocked();
        }
    }

    private PersistResult SaveLocked() =>
        AtomicWrite.Write(_store, _path, () => JsonSerializer.Serialize(Current, JsonOpts),
            _log, "settings.json");

    private void TryBackupCorrupt()
    {
        try
        {
            var bak = _path + ".bak";
            if (_store.Exists(bak)) _store.Delete(bak);
            _store.Move(_path, bak);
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
        RepairNodes(s);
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

        // Audit des Paramètres (constat C-5) : chaque LECTEUR de ces trois chaînes a un repli
        // sûr, mais une valeur hors vocabulaire survivait dans settings.json et l'UI affichait
        // le repli — autre chose que le fichier. On ramène la valeur PERSISTÉE à son
        // vocabulaire (repli : le défaut), sensible à la casse comme les lecteurs.
        if (s.Badge.TextSize is not ("Petite" or "Normal" or "Grande"))          // §9.4
            s.Badge.TextSize = "Normal";
        if (s.Appearance.Theme is not ("Auto" or "Clair" or "Sombre"))           // §9.7
            s.Appearance.Theme = "Auto";
        if (s.Appearance.GlassEffects is not ("Auto" or "Toujours" or "Jamais")) // §7.10.6
            s.Appearance.GlassEffects = "Auto";

        s.Bubble.MaxVisible = SettingsBounds.ClampMaxVisible(s.Bubble.MaxVisible);   // §7.9.6
        s.History.MaxEntries = Math.Clamp(s.History.MaxEntries, 1, 10_000);

        // §10.1 point 2 (plan 31) : l'écran atteint du parcours de premier lancement (§17.7).
        // Hors bornes ⇒ borné, jamais une exception — un `step` de 42 ouvrirait le parcours
        // sur une page qui n'existe pas, au tout premier démarrage, sans rien pour le dire.
        s.Onboarding.Step = SettingsBounds.ClampOnboardingStep(s.Onboarding.Step);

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
        // §10.1 contrat 3 : `r` peut être NUL (`"rules": [null]` est un JSON valide) — le
        // test doit venir en premier, sinon la règle nulle jette et emporte tout le fichier.
        s.Vocabulary.Rules.RemoveAll(r => r is null || string.IsNullOrWhiteSpace(r.From));

        // Lot 16 (§A4) : termes techniques — retirer les entrées vides, dédupliquer
        // (insensible à la casse, on garde la première graphie saisie).
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        s.Vocabulary.TechnicalTerms = s.Vocabulary.TechnicalTerms
            .Select(t => t?.Trim() ?? "")
            .Where(t => t.Length > 0 && seen.Add(t))
            .ToList();
    }

    /// <summary>
    /// §10.1 « réparation nœud par nœud » (audit Astra, AST-14, Annexe D 181). Les propriétés
    /// de <see cref="Settings"/> sont non-nullables À LA COMPILATION, ce qui n'empêche pas
    /// <c>System.Text.Json</c> d'y écrire <c>null</c> quand le fichier le porte : un
    /// <c>"audio": null</c> — édition à la main, outil tiers, fichier « réparé » par un
    /// script — faisait jeter <see cref="Sanitize"/>, exception que le <c>catch</c> global de
    /// <see cref="Load"/> confondait avec un fichier CORROMPU. Résultat : <c>.bak</c>, retour
    /// aux défauts, et TOUS les autres réglages perdus pour un seul nœud manquant, en silence
    /// et au démarrage.
    /// <para>Quatre règles, dans cet ordre d'importance :</para>
    /// <list type="number">
    /// <item>chaque défaut vient de SA fabrique (contrat 2) — un raccourci a des valeurs
    /// précises (§4.2, §7.13.8, §7.19.2), un nombre de fils dépend de la machine (§9.3) ;</item>
    /// <item>une collection perd ses éléments nuls, JAMAIS ses entrées valides (contrat 3) ;</item>
    /// <item>réparer n'ARME pas (contrat 4) : aucun consentement inventé, aucune fonction qui
    /// parle au réseau rallumée ;</item>
    /// <item><see cref="Settings.CreateDefault"/> n'est JAMAIS appelée ici (contrat 5).</item>
    /// </list>
    /// </summary>
    private static void RepairNodes(Settings s)
    {
        s.Audio ??= new AudioSettings();
        s.Badge ??= new BadgeSettings();
        s.Bubble ??= new BubbleSettings();
        s.Appearance ??= new AppearanceSettings();
        s.History ??= new HistorySettings();
        s.Favorites ??= new FavoritesSettings();

        // Contrat 2 — les raccourcis : une fabrique PAR usage. Un `new()` indistinct
        // donnerait Ctrl + ² à la retouche ET à la dictée continue, trois enregistrements
        // en conflit (§6.7) invisibles jusqu'au premier appui. Le nombre de fils, lui,
        // dépend du nombre de cœurs : l'initialiseur de `FinalThreads` le calcule (§9.3,
        // constat C-6), donc `new()` retrouve la valeur d'une installation neuve.
        s.Hotkey ??= HotkeySettings.CreateDefault();
        s.Transcription ??= new TranscriptionSettings();
        s.Transcription.ContinuousHotkey ??= HotkeySettings.CreateContinuousDefault();
        s.SelectionRewrite ??= new SelectionRewriteSettings();
        s.SelectionRewrite.Hotkey ??= HotkeySettings.CreateSelectionDefault();

        // Contrat 4 — `CheckForUpdates` est le SEUL interrupteur réseau dont le défaut
        // vaut vrai (§12.5) : ce défaut s'adresse à une installation neuve, pas à un
        // utilisateur existant qui l'a peut-être décoché. Réparer ne le rallume pas.
        s.Behavior ??= BehaviorSettings.CreateRepaired();

        // Contrat 4, lu à l'envers (§10.1 point 4, plan 31) — le parcours de premier
        // lancement (§17). Un nœud `onboarding` nul appartient forcément à une installation
        // EXISTANTE : le parcours n'existait pas quand ce fichier a été écrit. Sa fabrique
        // rend donc `Completed = true`. Réparer en faux serait ici la vraie transgression :
        // ce sont sept écrans rejoués à tout le parc au premier redémarrage après la mise à
        // jour. Le nœud ABSENT, lui, est déjà traité par le défaut de la propriété — même
        // fabrique, même valeur (Models/Settings.cs).
        s.Onboarding ??= OnboardingSettings.CreateRepaired();

        // Contrat 4 (suite) — tous les interrupteurs et consentements d'`AiSettings`, de
        // `CompatProviderSettings` (voix §7.20 comprise), de `SelectionRewriteSettings` et
        // d'`ActionsSettings` sont FAUX par défaut : un nœud réparé est un prestataire non
        // configuré, jamais un envoi silencieux. Rien à forcer ici, mais rien à « améliorer »
        // non plus le jour où l'un de ces défauts changerait.
        s.Ai ??= new AiSettings();
        s.Ai.Compat ??= new CompatProviderSettings();
        s.Actions ??= new ActionsSettings();
        s.Actions.Servers ??= new List<McpServerPermissions>();

        // Contrat 5 — surtout PAS `Settings.CreateDefault()`, qui sèmerait les termes
        // techniques de démonstration (§9.6, réservés aux installations neuves) dans le
        // fichier d'un utilisateur existant : le fuzzy se mettrait à corriger un texte
        // qu'il laissait tranquille hier.
        s.Vocabulary ??= new VocabularySettings();
        s.Vocabulary.Rules ??= new List<VocabularyRule>();
        s.Vocabulary.TechnicalTerms ??= new List<string>();
        // `"from": null` est un JSON valide ; les règles nulles, elles, sont retirées par le
        // `RemoveAll` de `Sanitize` — ici on ne fait que rendre les survivantes exploitables.
        foreach (var r in s.Vocabulary.Rules)
        {
            if (r is null) continue;
            r.From ??= "";
            r.To ??= "";
        }

        // Chaînes à vocabulaire fermé. Les bornes de `Sanitize` tolèrent déjà le nul là où
        // elles COMPARENT (`Provider`, `Model`, `Effort`, `Preset`, droits Actions) ; ces
        // trois-là sont lues telles quelles par l'interface, et un nul y deviendrait une
        // exception loin d'ici, au premier rendu.
        s.Badge.TextSize ??= "Normal";
        s.Appearance.GlassEffects ??= "Auto";
        s.Appearance.Theme ??= "Auto";

        // §18.4 / §10.1 point 3 — la langue de l'interface. Nulle, vide ou inconnue,
        // elle est ramenée au DÉFAUT DU POSTE (culture de Windows si c'est du français,
        // sinon l'anglais) par la fonction pure du catalogue, jamais par une remise à
        // zéro du nœud `appearance`. `InstalledUICulture` et non `CurrentUICulture` :
        // celle de Windows, pas celle que VoxLocal vient peut-être de se poser à
        // lui-même au démarrage précédent — sinon la réparation se mordrait la queue.
        s.Appearance.Language = Resources.LocalizationCatalog.ClampLanguage(
            s.Appearance.Language, System.Globalization.CultureInfo.InstalledUICulture);
        s.Hotkey.Display ??= "";
        s.Transcription.ContinuousHotkey.Display ??= "";
        s.SelectionRewrite.Hotkey.Display ??= "";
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
    /// <para>Une base URL qui n'est pas SÛRE au sens du §7.18.4.1
    /// (<see cref="SettingsBounds.IsSafeCompatBaseUrl"/> : https, ou http en boucle locale
    /// seulement, sans userinfo) est vidée plutôt que gardée : <c>BuildEndpoint</c> en
    /// ferait une requête qui échoue au premier appel, avec un message de transport
    /// incompréhensible ; vide, c'est un prestataire non configuré, ce que les Paramètres
    /// savent dire. Les schémas exotiques (<c>file:</c>, <c>ftp:</c>) et l'HTTP distant
    /// sont refusés au même titre.</para>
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
            // §7.18.4.1 (audit Astra, AST-11) : premier des TROIS points de contrôle. Un
            // settings.json édité à la main ou hérité d'une version antérieure ne réarme
            // pas une adresse HTTP distante — elle emporterait la clé API et le texte de
            // l'utilisateur en clair sur le réseau.
            c.BaseUrl = SettingsBounds.IsSafeCompatBaseUrl(url) ? url : "";
        }

        // §7.18.6 (révision du 28/08/2026, Annexe D 164) : une saisie qui a la FORME d'une
        // clé n'est pas un modèle — elle est VIDÉE, jamais gardée : sinon la clé reste en
        // clair dans settings.json (vécu à la recette du 28/08). Puis un champ vide reçoit
        // le défaut VÉRIFIÉ du préréglage, s'il en a un — c'est ce qui rend « coller la
        // clé » suffisant sur OpenAI. Un modèle saisi par l'utilisateur n'est jamais écrasé.
        var (defaultModel, defaultFast) = SettingsBounds.CompatPresetDefaultModels(c.Preset);
        c.Model = SettingsBounds.ClampCompatModel(c.Model);
        if (SettingsBounds.LooksLikeSecret(c.Model)) c.Model = "";
        if (c.Model.Length == 0) c.Model = defaultModel;
        c.FastModel = SettingsBounds.ClampCompatModel(c.FastModel);
        if (SettingsBounds.LooksLikeSecret(c.FastModel)) c.FastModel = "";
        if (c.FastModel.Length == 0) c.FastModel = defaultFast;
        // §7.16.2 : le vocabulaire de l'effort, comme chez Claude — jamais « snappé ».
        c.Effort = AiPower.SanitizeEffort(c.Effort);
    }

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
        var model = (s.Actions.Model ?? "").Trim().ToLowerInvariant();
        s.Actions.Model = model is "sonnet" or "opus" or "fable" or "haiku" ? model : "sonnet";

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
