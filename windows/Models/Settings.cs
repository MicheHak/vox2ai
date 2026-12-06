// Models/Settings.cs — schéma de settings.json (§10.1)
using VoxLocal.Native;

namespace VoxLocal.Models;

public sealed class Settings
{
    // Version 2 (§7.10) : nouveau matériau — migration de l'opacité du badge. L'initialiseur
    // vaut 1 pour qu'un settings.json SANS champ « version » (d'avant le schéma v2) passe
    // par la migration de Sanitize ; CreateDefault() pose 2 — une installation neuve n'a
    // rien à migrer (audit des Paramètres, constat C-6).
    public int Version { get; set; } = 1;
    // C-6 : défaut UNIQUE — un settings.json sans « hotkey » reçoit le raccourci de la
    // disposition clavier (§6.1), pas le Ctrl + ² AZERTY des initialiseurs de champs.
    public HotkeySettings Hotkey { get; set; } = HotkeySettings.CreateDefault();
    public AudioSettings Audio { get; set; } = new();
    public TranscriptionSettings Transcription { get; set; } = new();
    public BadgeSettings Badge { get; set; } = new();
    public BubbleSettings Bubble { get; set; } = new();
    public AppearanceSettings Appearance { get; set; } = new();

    /// <summary>
    /// §10.1 point 4 (plan 31) — « réparer n'est pas armer, et ici cela se lit à l'envers ».
    /// Une fois la désérialisation finie, un nœud <b>absent</b> et un nœud <b>nul</b> sont
    /// indiscernables ; or un <c>settings.json</c> sans ce nœud a forcément été écrit avant
    /// que le parcours existe, donc par une installation EXISTANTE. Le défaut de la
    /// propriété est donc la fabrique de RÉPARATION (parcours TERMINÉ) et non un <c>new()</c>
    /// : <c>new()</c> rejouerait les sept écrans du §17 à tout le parc au premier redémarrage
    /// après la mise à jour. Une installation NEUVE, elle, passe par
    /// <see cref="CreateDefault"/>, qui pose explicitement le nœud à faux.
    /// </summary>
    public OnboardingSettings Onboarding { get; set; } = OnboardingSettings.CreateRepaired();

    public AiSettings Ai { get; set; } = new();
    public SelectionRewriteSettings SelectionRewrite { get; set; } = new();
    public ActionsSettings Actions { get; set; } = new();
    public BehaviorSettings Behavior { get; set; } = new();
    public HistorySettings History { get; set; } = new();
    public FavoritesSettings Favorites { get; set; } = new();
    public VocabularySettings Vocabulary { get; set; } = new();

    public static Settings CreateDefault()
    {
        var s = new Settings
        {
            // C-6 : raccourci et nombre de fils viennent des initialiseurs de leurs propriétés,
            // seule source de défaut ; une installation neuve n'a de plus que la version
            // courante du schéma, sans quoi la migration §7.10 se rejouerait.
            Version = 2,
            // §10.1 point 4, §17.7 : l'installation NEUVE est la seule à ARMER le parcours
            // de premier lancement. Partout ailleurs — nœud absent ou nul — le défaut de la
            // propriété dit « terminé », et c'est délibéré.
            Onboarding = new OnboardingSettings(),
        };

        // Lot 16 (§A2) : seed des termes techniques (domaine dev), injecté UNIQUEMENT
        // pour une nouvelle installation (jamais rétro-appliqué à un settings.json
        // existant → non-régression). CHAQUE terme a été vérifié SANS voisin français
        // proche (distance d'édition) : le fuzzy ne doit jamais abîmer du français
        // correct. Sont VOLONTAIREMENT exclus les termes homophones du français
        // (await≈avait, code≈coder, request≈requête, commit≈commet, merge≈marge,
        // Linux≈lieux, branch≈branche, Rust≈ruse, Vue≈vue, Svelte≈svelte,
        // Vitest≈vitesse, CORS≈corps, Rails≈rails) — voir docs/LOT16-JOURNAL.md.
        s.Vocabulary.TechnicalTerms = new List<string>
        {
            // Projet
            "Parakeet", "Vox2AI",
            // Langages & runtimes
            "TypeScript", "JavaScript", "Python", "Kotlin", "Golang", "Elixir", "Haskell", "Scala",
            // Front
            "React", "Angular", "Vuejs", "Nextjs", "Redux", "Webpack", "ESLint",
            "Prettier", "Tailwind", "Bootstrap", "Storybook", "Playwright",
            // Back & API
            "Django", "Laravel", "Symfony", "Spring", "FastAPI", "Nestjs", "GraphQL",
            "endpoint", "webhook", "middleware", "backend", "frontend",
            // Data & infra
            "PostgreSQL", "MongoDB", "SQLite", "MariaDB", "Kubernetes", "Docker", "Terraform",
            "Ansible", "Jenkins", "Nginx", "Kafka", "RabbitMQ", "Elasticsearch", "Prometheus", "Grafana",
            // Concepts & outils
            "rebase", "refactoring", "pipeline", "runtime", "framework", "namespace",
            "singleton", "localhost", "GitHub", "GitLab", "Bitbucket", "Postman", "Swagger",
            // Hooks React
            "useState", "useEffect", "useRef", "useMemo", "useContext", "useCallback", "useReducer",
        };
        return s;
    }
}

public sealed class HotkeySettings
{
    public uint Modifiers { get; set; } = 0x0002;   // MOD_CONTROL
    public uint VirtualKey { get; set; } = 0xDE;    // VK_OEM_7 : « ² » sur AZERTY
    public string Display { get; set; } = "Ctrl + ²";

    /// <summary>Défaut selon la disposition clavier au premier lancement (§6.1, Annexe B).</summary>
    public static HotkeySettings CreateDefault()
    {
        long layout = Win32.GetKeyboardLayout(0).ToInt64();
        int langId = (int)(layout & 0xFFFF);
        bool isFrench = (langId & 0x3FF) == 0x0C;   // LANG_FRENCH
        return isFrench
            ? new HotkeySettings { Modifiers = 0x0002, VirtualKey = 0xDE, Display = "Ctrl + ²" }
            : new HotkeySettings { Modifiers = 0x0002, VirtualKey = 0xC0, Display = "Ctrl + `" };
    }

    /// <summary>§7.13, §6.7 : raccourci de la retouche de sélection. Même touche que la
    /// dictée, avec Alt en plus — un seul geste à retenir, et Ctrl+Alt écarte les
    /// raccourcis d'application courants qu'un `RegisterHotKey` confisquerait
    /// système-wide (§7.13.8, piège n°4).</summary>
    public static HotkeySettings CreateSelectionDefault()
    {
        var dictation = CreateDefault();
        return new HotkeySettings
        {
            Modifiers = dictation.Modifiers | 0x0001,   // + MOD_ALT
            VirtualKey = dictation.VirtualKey,
            Display = "Ctrl + Alt + " + (dictation.VirtualKey == 0xDE ? "²" : "`"),
        };
    }

    /// <summary>§7.19.2, Annexe B : raccourci d'armement de la dictée continue —
    /// Ctrl + é (VK 0x32, la touche « 2 » du rang supérieur), voisin immédiat du
    /// Ctrl + ² de la dictée. Choisi par l'utilisateur le 02/09/2026 (« plus simple »).
    /// Enregistré seulement quand la dictée continue est cochée (§6.7).</summary>
    public static HotkeySettings CreateContinuousDefault()
    {
        long layout = Win32.GetKeyboardLayout(0).ToInt64();
        bool isFrench = ((int)(layout & 0xFFFF) & 0x3FF) == 0x0C;   // LANG_FRENCH
        return new HotkeySettings
        {
            Modifiers = 0x0002,   // MOD_CONTROL
            VirtualKey = 0x32,
            Display = isFrench ? "Ctrl + é" : "Ctrl + 2",
        };
    }
}

public sealed class AudioSettings
{
    public string? DeviceId { get; set; }       // null = périphérique par défaut de Windows
    public string? DeviceName { get; set; }     // second champ de la persistance résiliente (§5.1.3)
    public int SilenceDurationMs { get; set; } = 400;
}

/// <summary>
/// Mode de post-traitement du transcript final (lot 16, §3 du PLAN-LOT16).
/// <see cref="Prompt"/> (défaut) : on parle à un agent ou on rédige de la prose —
/// on applique le vocabulaire exact, le fuzzy technique et le retrait des hésitations.
/// <see cref="Literal"/> : on dicte du code / des identifiants — SEULES les règles
/// exactes s'appliquent, jamais le fuzzy (il transformerait useState, git, TryStart).
/// Prompt = 0 volontairement : un settings.json sans ce champ retombe sur Prompt,
/// c'est-à-dire le comportement historique (le vocabulaire s'applique). Non-régression.
/// </summary>
public enum TranscriptionMode
{
    Prompt,
    Literal,
}

public sealed class TranscriptionSettings
{
    public int PartialIntervalMs { get; set; } = 400;
    // §9.3 : ProcessorCount / 2, borné 1..8. Source UNIQUE du défaut (audit des Paramètres,
    // constat C-6) : un champ ou un nœud absent, ou un nœud nul réparé, retombe sur la même
    // valeur qu'une installation neuve — plus sur un « 4 » divergent.
    public int FinalThreads { get; set; } = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
    public bool ShowPartialText { get; set; } = true;
    public bool LowMemoryMode { get; set; }
    public bool AutoStopEnabled { get; set; } = true;      // arrêt automatique mains libres (§4.4)
    public int AutoStopSilenceMs { get; set; } = 2000;

    // Lot 29 (§7.19) : dictée continue — un raccourci DÉDIÉ (révision du 02/09 : Ctrl + é)
    // arme une veille, chaque phrase (close par AutoStopSilenceMs) est livrée puis
    // l'écoute reprend. Défaut FALSE : le micro ne reste jamais ouvert sans un choix
    // explicite (§7.19.8), et décoché ⇒ le raccourci n'est pas enregistré (§6.7).
    public bool ContinuousEnabled { get; set; }
    public HotkeySettings ContinuousHotkey { get; set; } = HotkeySettings.CreateContinuousDefault();

    // Lot 16 (§3) : mode de post-traitement par défaut d'une nouvelle dictée.
    // Prompt = comportement historique (le vocabulaire exact s'applique déjà aujourd'hui).
    public TranscriptionMode DefaultMode { get; set; } = TranscriptionMode.Prompt;

    // Lot 16 (§A3) : retrait des hésitations (« euh », « heu », « hum ») en mode Prompt.
    // Défaut FALSE : aujourd'hui les « euh » ne sont PAS retirés → défaut = comportement
    // actuel préservé (garde-fou de non-régression, décision n° 2 réservée à l'utilisateur).
    public bool RemoveHesitations { get; set; }
}

public sealed class BadgeSettings
{
    public bool Enabled { get; set; } = true;
    public double? Left { get; set; }    // null = position par défaut au premier affichage (§7.4)
    public double? Top { get; set; }

    /// <summary>Opacité du MATÉRIAU (§7.10.4, règle 11.6) — badge et bulles. 0,72 laisse
    /// voir le fond flouté ; 1,00 rend la surface opaque (mode dépoli).</summary>
    public double Opacity { get; set; } = 0.72;
    public string TextSize { get; set; } = "Normal";
}

/// <summary>Apparence globale (§7.10.6). Le défaut « Auto » suit les réglages
/// d'accessibilité de Windows, comme l'exige la règle 11 ; « Toujours » permet de
/// conserver le verre malgré des effets de transparence coupés au niveau système.</summary>
public sealed class AppearanceSettings
{
    public string GlassEffects { get; set; } = "Auto";   // Auto | Toujours | Jamais

    /// <summary>Thème des fenêtres classiques (§9.7). « Auto » suit Windows — c'est le
    /// défaut et le comportement de toutes les versions jusqu'à 1.1.0. Les deux autres
    /// valeurs forcent le clair ou le sombre pour VoxLocal seul, ce que Windows ne sait
    /// pas faire par application. N'affecte NI le badge NI les bulles : leur matériau
    /// est toujours clair (§7.10.11).</summary>
    public string Theme { get; set; } = "Auto";          // Auto | Clair | Sombre

    /// <summary>Aura d'énergie (§7.11) : halo coloré qui respire autour du badge et
    /// des bulles, et raconte l'état — écoute, parole, décodage. Indépendant du verre :
    /// on peut vouloir le matériau sans la couleur. Décocher rétablit exactement
    /// l'apparence 1.1.0.</summary>
    public bool Aura { get; set; } = true;

    /// <summary>
    /// §18.4 (plan 31) — la langue de l'INTERFACE : <c>"fr"</c> ou <c>"en"</c>. Elle
    /// change les libellés, jamais la transcription (le moteur détecte sa langue tout
    /// seul, §2.2). Écrite par l'écran ① du parcours de premier lancement (§17.4) et
    /// modifiable dans Paramètres › Apparence, dans les deux cas par un chemin qui rend
    /// un <c>PersistResult</c> (§9.7).
    ///
    /// <para>Le défaut est la chaîne VIDE et non « fr » : « vide » veut dire « pas
    /// encore choisie », et c'est <c>Sanitize</c> qui la ramène au défaut du poste — la
    /// culture de Windows si c'est du français, sinon l'anglais (§10.1 point 3). Poser
    /// ici une valeur dépendante de la machine ferait dépendre chaque
    /// <c>new AppearanceSettings()</c> de la culture du thread courant, y compris au
    /// milieu d'une désérialisation.</para>
    /// </summary>
    public string Language { get; set; } = "";
}

/// <summary>
/// §10.1 / §17.7 (plan 31) — le nœud <c>onboarding</c> de <c>settings.json</c>. Le parcours
/// de premier lancement n'a besoin de retenir que deux choses : est-il terminé, et où il en
/// était. Rien d'autre ne se persiste — la langue choisie à l'écran ① vit dans
/// <c>appearance.language</c> (§18.4), et tout le reste du parcours se déduit de l'état de
/// la machine (modèle présent, raccourci enregistré, clé API posée).
/// </summary>
public sealed class OnboardingSettings
{
    /// <summary>§17.7 : le parcours est terminé — par l'écran ⑦ ou par « Passer » (§17.6).
    /// Défaut FAUX : c'est l'état d'une installation neuve, celle que
    /// <see cref="Settings.CreateDefault"/> fabrique. N'est <b>jamais</b> écrit sans un
    /// <c>PersistResult</c> réussi (§9.7, §10.1 point 1) : une écriture ratée ne s'annonce
    /// pas « c'est prêt », sinon le parcours se rejouerait à chaque démarrage sur un disque
    /// plein — panne invisible sur toute machine saine (même patron qu'AST-10).</summary>
    public bool Completed { get; set; }

    /// <summary>§17.7 : l'écran atteint, écrit à chaque changement d'écran — tuer
    /// l'application au troisième écran ne renvoie pas au premier. Borné par
    /// <c>Sanitize</c> (§10.1 point 2) : une valeur hors bornes est ramenée dans
    /// l'intervalle, jamais une exception.
    ///
    /// <para>Seuls les SEPT écrans nominaux du §17.1 sont des points de reprise, d'où les
    /// bornes 0..6 de <c>SettingsBounds.ClampOnboardingStep</c> : l'écran d'attente est
    /// <b>conditionnel</b> et les trois écrans de panne se déduisent de l'état (modèle en
    /// cours, micro muet, raccourci pris) — les persister ferait rouvrir une panne qui
    /// n'existe peut-être plus.</para></summary>
    public int Step { get; set; }

    /// <summary>§10.1 point 4 — la fabrique de RÉPARATION d'un nœud nul ou absent. Elle rend
    /// <c>Completed = true</c>, et c'est l'inverse du défaut de la classe : le nœud manque
    /// parce que le fichier est ANTÉRIEUR au parcours, donc parce que l'installation existe
    /// déjà. La règle générale d'AST-14 (« une réparation n'invente jamais un consentement ni
    /// n'arme une fonction ») est respectée et non contredite — armer, ici, ce serait
    /// rejouer l'installation à tout le parc.</summary>
    public static OnboardingSettings CreateRepaired() => new() { Completed = true };
}

/// <summary>
/// Retouche IA d'une bulle de note (§7.12, lot 17). SEULE fonctionnalité de VoxLocal
/// qui envoie quelque chose sur le réseau au nom de l'utilisateur : la transcription
/// reste 100 % locale, la retouche est un service en ligne facturé sur SA clé.
/// D'où <see cref="Enabled"/> à FALSE par défaut et <see cref="ConsentGiven"/> :
/// tant que l'utilisateur n'a pas explicitement accepté, aucun texte ne sort.
/// La clé API elle-même n'est PAS ici — settings.json est en clair (§10.1) ;
/// elle vit chiffrée par DPAPI dans credentials.dat (§10.4, CredentialStore).
/// </summary>
public sealed class AiSettings
{
    public bool Enabled { get; set; }               // défaut FALSE — non négociable (§7.12.1)

    /// <summary>
    /// §7.18.2 (plan 27) — le PRESTATAIRE d'IA : <c>anthropic</c> (défaut) ou
    /// <c>openai-compat</c>. Borné par <see cref="Services.SettingsService.Sanitize"/> :
    /// absent, vide, inconnu ou d'une casse inattendue ⇒ <c>anthropic</c>.
    ///
    /// Le défaut n'est pas un goût, c'est la NON-RÉGRESSION : un <c>settings.json</c>
    /// d'avant ce lot n'a pas ce champ, il vaut donc « anthropic » et produit exactement
    /// le câblage d'avant — mêmes destinataires, donc aucun re-consentement à demander
    /// au parc existant (§2.1.9 du plan).
    /// </summary>
    public string Provider { get; set; } = SettingsBounds.DefaultProvider;

    /// <summary>
    /// §7.18.4 (plan 27) — les réglages du prestataire « compatible OpenAI ». Un objet
    /// à part et non trois champs de plus ici : <see cref="Model"/>, <see cref="Effort"/>
    /// et <see cref="AutoCorrectModel"/> appartiennent au prestataire Anthropic (§7.16),
    /// et les mélanger ferait qu'un aller-retour entre prestataires écraserait les
    /// réglages de l'autre.
    /// </summary>
    public CompatProviderSettings Compat { get; set; } = new();

    public string Model { get; set; } = SettingsBounds.DefaultModel;   // §2-O3 : défaut déclaré une fois
    public bool ConsentGiven { get; set; }          // confirmation du tout premier envoi
    public int TimeoutSeconds { get; set; } = 30;   // borné 5..120 dans Sanitize

    /// <summary>
    /// Effort de raisonnement de la retouche (§7.16, lot 22) — <c>low</c> | <c>medium</c> |
    /// <c>high</c>, borné par <see cref="Services.AiPower.SanitizeEffort"/>. Avec
    /// <see cref="Model"/>, il forme le CRAN de puissance que la molette déplace.
    ///
    /// Le défaut « medium » n'est pas un goût, c'est la NON-RÉGRESSION : jusqu'au lot 21
    /// la retouche envoyait <c>Effort.Medium</c> en dur (§7.12.4). Un settings.json
    /// d'avant ce lot n'a pas ce champ, il vaut donc « medium », et produit exactement
    /// la même requête qu'avant. Changer ce défaut change le comportement de tout le
    /// parc à la mise à jour.
    ///
    /// Ne concerne PAS la correction automatique (§7.15), qui garde son propre modèle et
    /// son effort en dur : elle tourne à CHAQUE dictée, sa latence est un budget à part.
    /// </summary>
    public string Effort { get; set; } = "medium";

    /// <summary>
    /// §7.16.4 — <b>Ctrl+Alt+molette partout</b>, via un hook souris bas niveau. Sans lui,
    /// le geste ne vaut qu'au survol d'une fenêtre de VoxLocal : la molette n'atteint que
    /// les fenêtres de son processus, et le badge est masqué au repos.
    ///
    /// Réglable parce qu'un hook global CONFISQUE une combinaison à toutes les
    /// applications. Ctrl+Alt a été retenu précisément pour que la confiscation soit
    /// indolore — Ctrl+molette seul est le zoom dans à peu près tout —, mais un
    /// utilisateur qui l'a lié à autre chose doit pouvoir le récupérer.
    ///
    /// Défaut VRAI, contrairement aux réglages réseau du §7.12 : ce geste n'envoie rien.
    /// Le hook ne consomme d'ailleurs l'événement que lorsque la retouche IA est
    /// réellement utilisable — sinon il repart intact vers l'application dessous.
    /// </summary>
    public bool PowerWheelGlobal { get; set; } = true;

    /// <summary>
    /// Correction automatique de CHAQUE dictée (§7.15, lot 20). Rupture de promesse
    /// assumée : activé, ce mode envoie tout ce qui est dicté à Anthropic — là où le
    /// §7.12 n'envoie que ce que l'utilisateur désigne d'un clic. D'où un défaut FALSE
    /// non négociable, un interrupteur distinct de <see cref="Enabled"/> (les deux sont
    /// requis), et un consentement propre au moment de l'activation (§7.15.4).
    /// </summary>
    public bool AutoCorrect { get; set; }

    /// <summary>Consentement du §7.15.4, distinct de <see cref="ConsentGiven"/> : celui-ci
    /// couvre un envoi déclenché par clic, celui-là un envoi automatique et systématique.
    /// Une promesse différente se demande à part.</summary>
    public bool AutoCorrectConsentGiven { get; set; }

    /// <summary>Modèle de la correction, distinct de <see cref="Model"/> (§7.15.3) : la
    /// retouche à la demande exige du jugement, la correction est mécanique et sa latence
    /// est payée à CHAQUE dictée. Défaut Haiku — mêmes choix que
    /// <see cref="AvailableModels"/>.</summary>
    public string AutoCorrectModel { get; set; } = SettingsBounds.DefaultAutoCorrectModel;   // §2-O3 : défaut déclaré une fois

    /// <summary>Délai dédié, borné 5..30 dans Sanitize (§7.15.5). Court, et pour une
    /// raison précise : ici l'utilisateur attend son texte AU CURSEUR — au-delà d'une
    /// dizaine de secondes, un texte brut immédiat vaut mieux qu'un texte parfait en
    /// retard. Les 30 s du §7.12 valent pour quelqu'un qui attend devant une bulle.</summary>
    public int AutoCorrectTimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// §7.13.9 (plan 28) — joindre l'image du presse-papiers à la <b>question</b> dictée
    /// du §7.13.7, et à elle seule. Défaut FALSE, comme les trois autres options réseau
    /// (§1.1), et pour une raison plus forte encore : c'est la première qui fasse sortir
    /// des <b>pixels</b> et non du texte déjà transcrit (§13). Le consentement se demande
    /// pour le geste qui ENVOIE.
    ///
    /// <para>Ni la dictée <c>Ctrl+²</c>, ni la correction automatique (§7.15), ni la
    /// retouche de sélection (§7.13.4) ne voient jamais d'image — réglage activé ou non.</para>
    /// </summary>
    public bool AttachImages { get; set; }

    /// <summary>
    /// §7.13.9 — consentement image, DISTINCT de <see cref="ConsentGiven"/>, et il le doit :
    /// celui du §7.12.1 promet mot pour mot « Rien d'autre ne sort jamais », une phrase que
    /// des pixels contrediraient. Il nomme le prestataire effectivement configuré (§7.18.8).
    ///
    /// <para>Sans lui, <see cref="AttachImages"/> est ramené à FALSE par
    /// <see cref="Services.SettingsService.Sanitize"/> : un settings.json bricolé à la main
    /// ne fait sortir aucun pixel.</para>
    /// </summary>
    public bool ImagesConsentGiven { get; set; }

    /// <summary>En dessous, aucune correction n'est demandée (§7.15.2). « Oui », « ok »,
    /// « ferme la fenêtre » n'ont rien à gagner d'un aller-retour réseau, et payer
    /// 300 ms de latence pour trois mots est le meilleur moyen de faire décocher le
    /// réglage.</summary>
    public const int AutoCorrectMinChars = 15;

    /// <summary>§7.18.2 : les identifiants de prestataire ADMIS, dans l'ordre où les
    /// Paramètres les proposent. Tout ce qui n'y figure pas — à la casse près — retombe
    /// sur <see cref="SettingsBounds.DefaultProvider"/> dans Sanitize. Le nom AFFICHÉ
    /// n'est pas ici : il vient de <see cref="Services.IAiProvider.DisplayName"/>, seule
    /// source de vérité des consentements (§7.18.8).</summary>
    public static readonly string[] AvailableProviders = { "anthropic", "openai-compat" };

    /// <summary>Modèles proposés (§7.12.3). Le libellé porte le tarif : c'est la clé de
    /// l'utilisateur, il doit pouvoir arbitrer coût/qualité en connaissance de cause. Le
    /// libellé est une CLÉ du catalogue, résolue à l'affichage (§18, Annexe D 206).</summary>
    public static readonly (string Id, string LabelKey)[] AvailableModels =
    {
        ("claude-sonnet-5", "Settings_Model_Sonnet5"),
        ("claude-opus-5",   "Settings_Model_Opus5"),
        ("claude-haiku-4-5", "Settings_Model_Haiku45"),
    };
}

/// <summary>
/// §7.18.4 (plan 27) — le prestataire « compatible OpenAI » : une base URL, un modèle,
/// et rien d'autre. Aucun défaut n'est écrit ici, et c'est la décision §7.18.6 : un
/// identifiant de modèle tiers en dur est faux dès la publication suivante du
/// fournisseur, et invisible avant le premier 404. Vide ⇒ prestataire NON disponible,
/// dit par les Paramètres, plutôt qu'une retouche qui échoue.
///
/// La clé, elle, n'est jamais ici : DPAPI dans <c>credentials-openai-compat.dat</c>
/// (§7.18.7, §10.4).
/// </summary>
public sealed class CompatProviderSettings
{
    // Plan 28 (§7.13.9, décision §2.4-16) : `Preset` et `Model` ne sont plus des
    // propriétés automatiques — toute écriture qui CHANGE leur valeur révoque
    // `ImagesAttested`. D'où ces deux champs, et eux seuls.
    private string _preset = SettingsBounds.CompatPresetCustom;
    private string _model = "";

    /// <summary>
    /// §7.18.4.1 — le préréglage : l'un des cinq de
    /// <see cref="SettingsBounds.CompatPresets"/>, ou
    /// <see cref="SettingsBounds.CompatPresetCustom"/>. Borné par
    /// <see cref="Services.SettingsService.Sanitize"/> : inconnu ⇒ « Personnalisé ».
    ///
    /// <para>Il n'est PAS une simple étiquette : hors « Personnalisé », c'est lui qui
    /// fait foi et Sanitize réécrit <see cref="BaseUrl"/> depuis la table. Sinon deux
    /// sources de vérité pour une même valeur, et un utilisateur qui édite une URL que
    /// le prochain chargement réécrira sous lui (§9.8).</para>
    ///
    /// <para>Défaut « Personnalisé », avec une base URL vide : aucun fournisseur tiers
    /// n'est désigné à la place de l'utilisateur, et un settings.json d'avant le plan 27
    /// ne se voit pas écrire une URL qu'il n'a jamais demandée.</para>
    ///
    /// <para>Plan 28 (§7.13.9, décision §2.4-16) : toute écriture qui CHANGE ce champ
    /// révoque <see cref="ImagesAttested"/> — une attestation vaut pour un couple
    /// (préréglage, modèle) précis, jamais dans l'absolu.</para>
    /// </summary>
    public string Preset
    {
        get => _preset;
        set
        {
            if (!string.Equals(value, _preset, StringComparison.Ordinal)) ImagesAttested = false;
            _preset = value;
        }
    }

    /// <summary>Racine du service, telle que saisie ou remplie par un préréglage —
    /// <c>…/v1</c>. L'appel y ajoute <c>/chat/completions</c> après normalisation de la
    /// barre finale (<see cref="Services.OpenAiCompatProvider.BuildEndpoint"/>).</summary>
    public string BaseUrl { get; set; } = "";

    /// <summary>Modèle de la retouche et de la question (§7.12, §7.13) — champ TEXTE
    /// saisi par l'utilisateur (§7.18.6).
    ///
    /// <para>Plan 28 (§7.13.9, décision §2.4-16) : comme <see cref="Preset"/>, toute
    /// écriture qui CHANGE ce champ révoque <see cref="ImagesAttested"/>. Sans cela une
    /// attestation donnée pour un modèle multimodal survivrait au passage vers un modèle
    /// qui ne l'est pas, et se périmerait en silence.</para></summary>
    public string Model
    {
        get => _model;
        set
        {
            if (!string.Equals(value, _model, StringComparison.Ordinal)) ImagesAttested = false;
            _model = value;
        }
    }

    /// <summary>Modèle rapide de la correction automatique (§7.15.3), FACULTATIF :
    /// vide, la correction retombe sur <see cref="Model"/> (Annexe D 163). Le pendant
    /// d'<see cref="AiSettings.AutoCorrectModel"/> côté Anthropic.</summary>
    public string FastModel { get; set; } = "";

    /// <summary>§7.16.2 (révision du 28/08/2026) — l'effort du cran sur le préréglage
    /// OpenAI (<c>reasoning_effort</c>), pendant d'<see cref="AiSettings.Effort"/> côté
    /// Claude ; borné par <see cref="Services.AiPower.SanitizeEffort"/>. Avec
    /// <see cref="Model"/>, il forme la paire que la molette déplace — DISTINCTE de la paire
    /// Claude, pour qu'un aller-retour entre prestataires n'écrase rien. Ignoré, et jamais
    /// envoyé, par les préréglages sans échelle.</summary>
    public string Effort { get; set; } = "medium";

    /// <summary>
    /// §7.20.2 (lot 30) — LIRE À VOIX HAUTE la réponse d'une question dictée (§7.13.7).
    ///
    /// <para>Ici, et non dans <see cref="AiSettings"/>, pour la raison du §7.18.4 : les
    /// réglages d'un prestataire vivent chez lui, sinon un aller-retour entre prestataires
    /// écrase ceux de l'autre. La capacité n'existe qu'au préréglage OpenAI (§7.20.1), et
    /// l'onglet IA (§9.8) n'affiche la case que là.</para>
    ///
    /// <para>Défaut FAUX, deux raisons cumulées : le geste ENVOIE sur le réseau, et il fait
    /// du bruit dans une pièce. Jamais lu seul — c'est
    /// <see cref="Services.SpeechService.ShouldSpeak"/> qui décide, parce que masquer une
    /// case ne la remet pas à <c>false</c> dans le fichier (§7.20.3).</para>
    /// </summary>
    public bool SpeakAnswer { get; set; }

    /// <summary>
    /// §7.13.9 (plan 28, décisions §2.4-15 et §2.4-16) — l'utilisateur ATTESTE que le
    /// modèle qu'il a saisi accepte les images. Ne sert QUE hors préréglage OpenAI :
    /// <c>anthropic</c> et le préréglage OpenAI portent <c>SupportsImages</c> d'origine,
    /// vérifié sur la documentation du fournisseur le 31/08/2026 (§7.18.6) ; partout
    /// ailleurs — Mistral, Groq, OpenRouter, Ollama, « Personnalisé » — le catalogue dépend
    /// du compte ou de ce qui est installé, et nul ne peut le vérifier à notre place.
    ///
    /// <para>Défaut FAUX, et <b>révoquée</b> par les accesseurs de <see cref="Preset"/> et
    /// de <see cref="Model"/> dès que l'un des deux change.</para>
    ///
    /// <para>Déclarée EN DERNIER, et ce n'est pas cosmétique : la sérialisation suit
    /// l'ordre de déclaration et <c>System.Text.Json</c> relit dans l'ordre du document —
    /// écrite après <see cref="Preset"/> et <see cref="Model"/>, elle survit au
    /// rechargement. Un fichier édité à la main qui la placerait avant perdrait
    /// l'attestation : c'est le sens sûr, et le seul qu'on accepte de perdre.</para>
    /// </summary>
    public bool ImagesAttested { get; set; }
}

/// <summary>
/// Retouche de la sélection au raccourci (§7.13, lot 18). Étend le geste du §7.12 à
/// n'importe quel texte déjà à l'écran : on sélectionne, on presse le raccourci, on
/// dicte l'instruction, la sélection est remplacée.
///
/// Deux interrupteurs sont nécessaires (§7.13.1) : celui-ci ET <c>Ai.Enabled</c>, car
/// c'est le même service, la même clé et la même facture. Défaut FALSE : tant qu'il
/// est décoché, le raccourci n'est PAS enregistré — la combinaison reste libre pour
/// les autres applications, et le comportement est exactement celui de la 1.2.0.
/// </summary>
public sealed class SelectionRewriteSettings
{
    public bool Enabled { get; set; }                       // défaut FALSE (§7.13.1)
    public HotkeySettings Hotkey { get; set; } = HotkeySettings.CreateSelectionDefault();

    /// <summary>§7.13.3 : au-delà, la retouche est REFUSÉE avec un message — jamais
    /// tronquée. Remplacer un courriel par sa moitié retouchée serait pire que ne
    /// rien faire. Borné 200..100 000 dans Sanitize.</summary>
    public int MaxCharacters { get; set; } = 20_000;

    /// <summary>
    /// §7.13.7 — sans sélection, le raccourci POSE une question au lieu de refuser.
    ///
    /// FALSE par défaut, et ce n'est pas de la timidité de principe : aujourd'hui un
    /// appui accidentel sans sélection coûte un refus de 2,2 s sur le badge, activé il
    /// ouvre le micro et part sur le réseau. Le consentement se demande pour le geste
    /// qui ENVOIE, pas pour celui qui refuse — c'est la même règle qu'au §7.15, dont le
    /// consentement est distinct de celui de la retouche pour exactement ce motif.
    /// </summary>
    public bool AskWhenNoSelection { get; set; }
}

/// <summary>
/// Actions dictées (§7.14, lot 19). Aux §7.12 et §7.13 le modèle TRANSFORME un texte ;
/// ici il AGIT — une opération est exécutée dans un service tiers, au nom de
/// l'utilisateur. D'où <see cref="Enabled"/> à FALSE par défaut et une confirmation
/// humaine obligatoire avant toute écriture.
///
/// AUCUN SECRET ICI, et aucun ailleurs (§10.5) : depuis la décision D1′ (§7.14.1),
/// l'action passe par le CLI Claude Code, qui porte déjà les autorisations du compte de
/// l'utilisateur. VoxLocal ne détient ni URL de serveur, ni jeton — seulement des noms de
/// serveurs, des noms d'outils, et les droits que l'utilisateur leur accorde.
/// </summary>
public sealed class ActionsSettings
{
    public bool Enabled { get; set; }                       // défaut FALSE (§7.14.1)

    /// <summary>Délai d'un appel d'action. Plus long qu'au §7.12 : l'agent peut
    /// enchaîner plusieurs outils, et le lancement du processus coûte déjà 1 à 3 s
    /// (§7.14.1). Borné 20..600 (Sanitize).
    ///
    /// 240 et non 120 (v1.7) : MESURÉ de bout en bout sur Linear (Annexe D 99) —
    /// découverte 67 s, appel 1 **112,6 s** (12 tours, 11 appels d'outil), appel 2 28 s.
    /// À 120 s l'appel 1 passait à 7 s près, et un connecteur plus fourni ou une demande
    /// qui exige plus de lectures dépassait. Un plafond qu'on frôle n'est pas un
    /// plafond.</summary>
    public int TimeoutSeconds { get; set; } = 240;

    /// <summary>
    /// Modèle et effort passés au CLI (§7.14.8). MESURÉ (Annexe D 102) : sans ces deux
    /// drapeaux, Claude Code emploie le modèle de session — ici `claude-opus-4-8` à
    /// l'effort par défaut — et l'appel 1 prend **107 à 112 s**. Le même appel, même
    /// prompt, même allowlist, en `sonnet` + `low` : **36 s**, avec 11 tours et 10 appels
    /// d'outil, donc exactement le même travail et les mêmes identifiants résolus.
    ///
    /// Le goulot n'était pas le réseau ni le nombre d'outils : c'était le modèle. Trois
    /// fois plus rapide sans rien perdre — et la proposition passe de toute façon sous
    /// les yeux de l'utilisateur avant la moindre écriture.
    /// </summary>
    public string Model { get; set; } = "sonnet";

    /// <summary>low | medium | high | xhigh | max (Sanitize borne à cette liste).</summary>
    public string Effort { get; set; } = "low";

    /// <summary>Serveurs connus, indexés par le nom que rend <c>claude mcp list</c>.
    /// Décision D1′ (§7.14.1) : ni URL ni jeton — ils n'appartiennent pas à VoxLocal.</summary>
    public List<McpServerPermissions> Servers { get; set; } = new();

    public McpServerPermissions? Find(string server)
        => Servers.FirstOrDefault(s => string.Equals(s.Name, server, StringComparison.Ordinal));
}

/// <summary>
/// Droits accordés aux outils d'un serveur (§7.14.3). VoxLocal n'intègre AUCUN service :
/// ni Linear, ni Sentry, ni Gmail — un nom rendu par <c>claude mcp list</c> et deux
/// listes de noms d'outils.
///
/// <see cref="KnownTools"/> est le CACHE de l'appel de découverte : les outils d'un
/// connecteur de compte ne sont pas énumérables autrement (§7.14.3, Annexe D 91). Ce sont
/// des noms techniques publics — rien de sensible ne va dans <c>settings.json</c>.
///
/// <see cref="ReadTools"/> alimente l'allowlist de l'appel 1 ; <see cref="WriteTools"/>
/// rend un outil PROPOSABLE, sans le rendre appelable : à l'appel 2, seul l'outil que
/// l'utilisateur vient de confirmer est passé (§7.14.5).
/// </summary>
public sealed class McpServerPermissions
{
    public string Name { get; set; } = "";
    public List<McpKnownTool> KnownTools { get; set; } = new();
    public List<string> ReadTools { get; set; } = new();
    public List<string> WriteTools { get; set; } = new();
}

/// <summary>Une entrée du cache de découverte : nom technique complet
/// (<c>mcp__serveur__outil</c>) et description d'une ligne, telle que le modèle l'a
/// rendue.</summary>
public sealed class McpKnownTool
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
}

/// <summary>Bulles de notes (§7.9) : remise du texte quand aucun champ de saisie
/// n'a le focus. Décocher <see cref="Enabled"/> rétablit exactement le comportement
/// v1.2 (copie presse-papiers + notification) — porte de sortie si la sonde
/// <see cref="Core.FocusProbe"/> se trompait sur une application donnée.</summary>
public sealed class BubbleSettings
{
    public bool Enabled { get; set; } = true;
    public int MaxVisible { get; set; } = 5;        // §7.9.6, borné 1..12
    public bool CloseAfterUse { get; set; } = true; // fermer après insertion ou dépôt réussi
}

public sealed class BehaviorSettings
{
    // H2 (audit du 29/07/2026) : MIROIR jamais relu. La vérité du « démarrer avec Windows »
    // est la clé de registre Run (SettingsWindow.ReadStartWithWindows / OnStartWithWindowsChanged) ;
    // ce champ est écrit mais jamais lu, il peut diverger silencieusement du registre. Conservé
    // pour la seule rétro-compatibilité du schéma settings.json — ne jamais s'en servir comme source.
    public bool StartWithWindows { get; set; }
    public bool PreserveClipboard { get; set; } = true;
    public bool SoundFeedback { get; set; } = true;   // sons de début/fin de dictée (§7.8)

    // Phase 2 (§12.5) : vérification automatique des mises à jour au démarrage.
    // Défaut TRUE (l'utilisateur n'a rien à faire) ; désactivable pour préserver la
    // promesse « aucune donnée envoyée » (un contrôle de MAJ = une requête réseau).
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>§10.1 contrat 4 : <b>réparer, ce n'est pas armer</b>. Le défaut TRUE ci-dessus
    /// vaut pour une installation NEUVE, qui a vu l'écran d'accueil ; un nœud <c>behavior</c>
    /// nul appartient à un utilisateur existant, qui a peut-être décoché la vérification des
    /// mises à jour (§12.5, une requête réseau). La réparation ne la rallume pas.</summary>
    public static BehaviorSettings CreateRepaired() => new() { CheckForUpdates = false };
}

public sealed class HistorySettings
{
    public int MaxEntries { get; set; } = 100;
}

/// <summary>
/// Palette des favoris (§7.17). Le stock lui-même n'est PAS ici : les messages épinglés
/// vivent dans <c>favorites.json</c> (§7.17.2), pas dans les réglages — ce sont des
/// données de l'utilisateur, pas une préférence, et elles ne doivent pas être emportées
/// par une réinitialisation des paramètres.
///
/// Défaut VRAI, comme le geste du §7.16.4 et contrairement aux réglages réseau du §7.12 :
/// rien ne sort de la machine ici, et le hook clavier n'intercepte AUCUNE frappe — il
/// observe et laisse tout passer (§7.17.1). Reste réglable pour une seule raison, mais
/// elle suffit : un hook global s'installe sur toutes les frappes du bureau, et
/// l'utilisateur qui n'en veut pas doit pouvoir le retirer.
/// </summary>
public sealed class FavoritesSettings
{
    public bool PaletteEnabled { get; set; } = true;
}

/// <summary>Vocabulaire personnel (§9.6) : corrections déterministes du texte final,
/// principalement pour les mots anglais francisés de travers par le modèle.</summary>
public sealed class VocabularySettings
{
    public List<VocabularyRule> Rules { get; set; } = new();

    // Lot 16 (§A2) : termes techniques canoniques, corrigés en FUZZY (distance d'édition)
    // en mode Prompt uniquement. Liste vide par défaut ici → un settings.json existant
    // reste sans fuzzy (non-régression) ; le seed n'est injecté que pour une nouvelle
    // installation via Settings.CreateDefault(). Voir FuzzyVocabularyService.
    public List<string> TechnicalTerms { get; set; } = new();
}

public sealed class VocabularyRule
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";

    // Nom UIA d'une ligne des Paramètres : sans lui, « VoxLocal.Models.VocabularyRule » (Annexe D 206).
    public override string ToString() => $"{From} → {To}";
}
