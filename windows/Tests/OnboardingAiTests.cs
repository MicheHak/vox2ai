// Tests/OnboardingAiTests.cs — l'écran ⑤ du parcours de premier lancement (§17.4, ⑤).
//
// Cinq contrats, et ce sont EUX qui coûteraient cher s'ils cédaient :
//
//   1. la clé va dans le fichier DU prestataire choisi (§7.18.7) — celle de Claude chez
//      `anthropic`, celle de ChatGPT chez `openai-compat`, et jamais l'inverse : une clé
//      posée chez le mauvais prestataire part, au premier usage, chez un tiers qui n'a
//      jamais été choisi ;
//   2. « Plus tard » — le choix par DÉFAUT — ne touche à RIEN : ni l'interrupteur, ni le
//      prestataire, ni le fichier de réglages ;
//   3. `ai.enabled` ne passe à vrai que si une clé a réellement été saisie (§7.12.1, non
//      négociable) ;
//   4. rien ne s'annonce retenu sans un `PersistResult` réussi (§9.7) — le patron d'AST-10 ;
//   5. la clé n'apparaît NI dans `settings.json` (§7.12.2) NI dans le journal (§13).
//
// Aucun réseau : l'écran ⑤ n'a pas de bouton « Vérifier la clé » (§17.9), et la dernière
// garde de ce fichier le vérifie sur le CODE du parcours, contre-testée sur des lignes
// contrefaites.

using System.IO;
using System.Text.RegularExpressions;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

public class OnboardingAiTests : IDisposable
{
    /// <summary>Une clé de TEST, jamais une vraie : sa forme suffit à éprouver le chemin,
    /// et aucune clé réelle n'entre dans une fixture (§13).</summary>
    private const string TestKey = "sk-ant-api03-CLE-DE-TEST-QUI-N-EXISTE-PAS-0000";

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly FlakyStorage _storage = new();

    public OnboardingAiTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    private SettingsService NewSettingsService()
    {
        var settings = new SettingsService(_log, _dir, _storage);
        settings.Current.Ai.Enabled = false;                             // le défaut, posé (§7.12.1)
        settings.Current.Ai.Provider = SettingsBounds.DefaultProvider;
        return settings;
    }

    private CredentialStore Vault(string? folder = null) => new(_log, folder ?? _dir);

    private string SettingsPath() => Path.Combine(_dir, "settings.json");

    private Settings OnDisk() => new SettingsService(_log, _dir).Load();

    // ------------------------------------------- 1. la clé va chez LE bon prestataire

    [Fact]
    public void La_cle_de_Claude_va_chez_anthropic_et_nulle_part_ailleurs()
    {
        var settings = NewSettingsService();
        var vault = Vault();
        var screen = new OnboardingAi(settings, vault, _log);

        var verdict = screen.Save(AiChoice.Claude, TestKey);

        Assert.Equal(AiVerdict.KeySaved, verdict);
        Assert.True(vault.HasKey(AnthropicApiProvider.ProviderId));
        Assert.False(vault.HasKey(OpenAiCompatProvider.ProviderId));
        Assert.Equal(TestKey, vault.Load(AnthropicApiProvider.ProviderId));
        Assert.Equal(AnthropicApiProvider.ProviderId, OnDisk().Ai.Provider);
        Assert.True(screen.AiConfigured);
    }

    [Fact]
    public void La_cle_de_ChatGPT_va_chez_openai_compat_et_pas_chez_anthropic()
    {
        var settings = NewSettingsService();
        var vault = Vault();
        var screen = new OnboardingAi(settings, vault, _log);

        var verdict = screen.Save(AiChoice.ChatGpt, TestKey);

        Assert.Equal(AiVerdict.KeySaved, verdict);
        Assert.True(vault.HasKey(OpenAiCompatProvider.ProviderId));
        Assert.False(vault.HasKey(AnthropicApiProvider.ProviderId));

        // Le COUPLE, et pas le seul prestataire (§7.18.11) : sans le préréglage, l'adresse
        // et les modèles resteraient ceux d'un autre fournisseur.
        var ai = OnDisk().Ai;
        Assert.Equal(OpenAiCompatProvider.ProviderId, ai.Provider);
        Assert.Equal("openai", ai.Compat.Preset);
        Assert.Equal(SettingsBounds.CompatPresetBaseUrl("openai"), ai.Compat.BaseUrl);
        Assert.Equal(SettingsBounds.CompatPresetDefaultModels("openai").Model, ai.Compat.Model);
    }

    // ------------------------------------------------- 2. « Plus tard » ne touche à rien

    [Fact]
    public void Plus_tard_ne_touche_ni_l_interrupteur_ni_le_prestataire()
    {
        var settings = NewSettingsService();
        // Un prestataire qui n'est PAS le défaut : si « Plus tard » écrivait quoi que ce
        // soit, la valeur retomberait sur `anthropic` et le test le verrait.
        settings.Current.Ai.Provider = OpenAiCompatProvider.ProviderId;
        var vault = Vault();
        var screen = new OnboardingAi(settings, vault, _log);

        var verdict = screen.Save(AiChoice.Later, TestKey);

        Assert.Equal(AiVerdict.Later, verdict);
        Assert.False(screen.AiConfigured);
        Assert.False(settings.Current.Ai.Enabled);
        Assert.Equal(OpenAiCompatProvider.ProviderId, settings.Current.Ai.Provider);

        // Rien n'a été écrit : ni secret, ni fichier de réglages.
        Assert.False(vault.HasKey(AnthropicApiProvider.ProviderId));
        Assert.False(vault.HasKey(OpenAiCompatProvider.ProviderId));
        Assert.False(File.Exists(SettingsPath()));
    }

    // ---------------------------------------------- 3. `ai.enabled` exige une VRAIE clé

    [Fact]
    public void Une_cle_vide_n_active_jamais_l_IA()
    {
        var settings = NewSettingsService();
        var vault = Vault();
        var screen = new OnboardingAi(settings, vault, _log);

        var verdict = screen.Save(AiChoice.Claude, "   ");

        Assert.Equal(AiVerdict.KeyEmpty, verdict);
        Assert.False(screen.AiConfigured);
        Assert.False(settings.Current.Ai.Enabled);
        Assert.False(vault.HasKey(AnthropicApiProvider.ProviderId));
        Assert.False(File.Exists(SettingsPath()));
    }

    [Fact]
    public void Un_secret_non_ecrit_laisse_les_reglages_intacts()
    {
        // §7.18.7 : le secret d'abord. S'il n'a pas pu être écrit, activer l'IA donnerait
        // un prestataire armé sans clé — incapable de rien, et qui le dirait au premier
        // usage seulement.
        var settings = NewSettingsService();
        var absent = Path.Combine(_dir, "coffre-disparu");
        var vault = Vault(absent);
        Directory.Delete(absent, recursive: true);   // la panne de disque, reproduite

        var screen = new OnboardingAi(settings, vault, _log);
        var verdict = screen.Save(AiChoice.Claude, TestKey);

        Assert.Equal(AiVerdict.SecretFailed, verdict);
        Assert.False(screen.AiConfigured);
        Assert.False(settings.Current.Ai.Enabled);
        Assert.False(File.Exists(SettingsPath()));
    }

    // ------------------------------------------ 4. rien de retenu sans un PersistResult

    [Fact]
    public void Des_reglages_non_enregistres_n_annoncent_jamais_une_IA_active()
    {
        var settings = NewSettingsService();
        var vault = Vault();
        var screen = new OnboardingAi(settings, vault, _log);
        _storage.WriteFailure = new IOException("disque plein");

        var verdict = screen.Save(AiChoice.ChatGpt, TestKey);

        Assert.Equal(AiVerdict.WriteFailed, verdict);
        Assert.False(screen.LastWrite.Succeeded);
        Assert.False(screen.AiConfigured);

        // La mémoire est REVENUE à ce que le fichier porte (§9.7) : sans ce retour, la
        // prochaine écriture réussie persisterait par surprise une IA que l'utilisateur
        // croit désactivée.
        Assert.False(settings.Current.Ai.Enabled);
        Assert.Equal(SettingsBounds.DefaultProvider, settings.Current.Ai.Provider);

        // La clé, elle, avait bien été chiffrée avant : c'est l'ORDRE du contrat, et le
        // dire ici empêche de l'inverser par distraction.
        Assert.True(vault.HasKey(OpenAiCompatProvider.ProviderId));
    }

    // --------------------------------------- 5. la clé ne fuit ni au fichier ni au journal

    [Fact]
    public void La_cle_n_est_jamais_dans_settings_json()
    {
        var settings = NewSettingsService();
        var screen = new OnboardingAi(settings, Vault(), _log);

        Assert.Equal(AiVerdict.KeySaved, screen.Save(AiChoice.Claude, TestKey));

        var json = File.ReadAllText(SettingsPath());
        Assert.DoesNotContain(TestKey, json, StringComparison.Ordinal);
        Assert.DoesNotContain(TestKey[..12], json, StringComparison.Ordinal);
    }

    [Fact]
    public void Le_journal_ne_porte_jamais_la_cle_ni_un_fragment_de_cle()
    {
        // §13 : un prestataire et une longueur. Même masquée, une clé vivrait des jours
        // dans un fichier texte — `CredentialStore.Mask` est fait pour un écran qu'on
        // referme, pas pour le journal.
        var folder = Path.Combine(Path.GetTempPath(), "voxlocal-ia-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var journal = new Logger(folder))
            {
                var settings = new SettingsService(journal, _dir, _storage);
                var screen = new OnboardingAi(settings, Vault(), journal);
                screen.Save(AiChoice.Claude, TestKey);
            }   // Dispose attend le thread d'écriture

            foreach (var file in Directory.GetFiles(folder, "voxlocal-*.log"))
            {
                var content = File.ReadAllText(file);
                Assert.DoesNotContain(TestKey, content, StringComparison.Ordinal);
                Assert.DoesNotContain(TestKey[..12], content, StringComparison.Ordinal);
                Assert.DoesNotContain(TestKey[^8..], content, StringComparison.Ordinal);
                Assert.Contains("écran ⑤", content, StringComparison.Ordinal);
            }
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { /* rien à nettoyer */ }
        }
    }

    // ------------------------------------------------------ les fonctions pures (§17.4)

    [Fact]
    public void Les_trois_cartes_portent_le_couple_prestataire_prereglage()
    {
        var claude = OnboardingAi.CardFor(AiChoice.Claude);
        var chatgpt = OnboardingAi.CardFor(AiChoice.ChatGpt);
        var later = OnboardingAi.CardFor(AiChoice.Later);

        Assert.Equal(AnthropicApiProvider.ProviderId, claude.Provider);
        Assert.Equal(OpenAiCompatProvider.ProviderId, chatgpt.Provider);
        Assert.Equal("openai", chatgpt.Preset);
        Assert.Equal("", later.Provider);

        // §7.18.11, Annexe D 167 : la marque se décide sur le COUPLE. Le même prestataire
        // SANS son préréglage ne donne pas la même marque — c'est exactement ce qui
        // poserait la fleur d'OpenAI sur un Mistral si la carte ne portait que l'un.
        Assert.Equal(BrandKind.Claude, ProviderBrand.Of(claude.Provider, claude.Preset).Kind);
        Assert.Equal(BrandKind.OpenAi, ProviderBrand.Of(chatgpt.Provider, chatgpt.Preset).Kind);
        Assert.NotEqual(BrandKind.OpenAi, ProviderBrand.Of(chatgpt.Provider, "mistral").Kind);
    }

    [Fact]
    public void Une_valeur_inconnue_retombe_sur_le_choix_qui_n_engage_rien()
    {
        Assert.Equal(AiChoice.Later, OnboardingAi.CardFor((AiChoice)42).Choice);
        Assert.False(OnboardingAi.RequiresKey(AiChoice.Later));
        Assert.True(OnboardingAi.RequiresKey(AiChoice.Claude));
        Assert.True(OnboardingAi.RequiresKey(AiChoice.ChatGpt));
    }

    // ------------------------- le message appartient à la carte qui l'a produit (⑤)

    [Fact]
    public void Un_verdict_ne_deteint_jamais_sur_une_autre_carte()
    {
        // Retouche d'examen d'O8 : la vue se REDESSINE à chaque clic de carte et
        // réappliquait alors le dernier verdict, quelle que soit la carte peinte — l'alerte
        // « aucune clé saisie » constatée sur Claude se lisait donc sous ChatGPT, et
        // « clé enregistrée » sous « Plus tard », qui n'a justement rien enregistré.
        Assert.Equal(AiVerdict.KeyEmpty,
            OnboardingAi.VerdictToShow(AiVerdict.KeyEmpty, AiChoice.Claude, AiChoice.Claude));
        Assert.Equal(AiVerdict.Later,
            OnboardingAi.VerdictToShow(AiVerdict.KeyEmpty, AiChoice.Claude, AiChoice.ChatGpt));
        Assert.Equal(AiVerdict.Later,
            OnboardingAi.VerdictToShow(AiVerdict.KeyEmpty, AiChoice.Claude, AiChoice.Later));
        Assert.Equal(AiVerdict.Later,
            OnboardingAi.VerdictToShow(AiVerdict.KeySaved, AiChoice.Claude, AiChoice.Later));

        // Et le neutre est bien MUET, sans alerte : c'est exactement ce que la vue peint.
        Assert.Equal("", OnboardingAi.MessageKey(
            OnboardingAi.VerdictToShow(AiVerdict.SecretFailed, AiChoice.ChatGpt, AiChoice.Claude)));
        Assert.False(OnboardingAi.IsFailure(
            OnboardingAi.VerdictToShow(AiVerdict.WriteFailed, AiChoice.Claude, AiChoice.Later)));
    }

    [Fact]
    public void L_alerte_de_la_carte_affichee_survit_a_un_aller_retour()
    {
        // Sur l'objet réel : un échec constaté sur Claude, la carte ChatGPT regardée, puis
        // le retour sur Claude. L'alerte n'a pas déteint entre-temps, et elle est TOUJOURS
        // là au retour — une alerte ne s'efface pas toute seule (§9.7).
        var screen = new OnboardingAi(NewSettingsService(), Vault(), _log);

        Assert.Equal(AiVerdict.KeyEmpty, screen.Save(AiChoice.Claude, "   "));
        Assert.Equal(AiChoice.Claude, screen.SavedChoice);

        Assert.Equal(AiVerdict.Later,
            OnboardingAi.VerdictToShow(screen.LastVerdict, screen.SavedChoice, AiChoice.ChatGpt));
        Assert.Equal(AiVerdict.KeyEmpty,
            OnboardingAi.VerdictToShow(screen.LastVerdict, screen.SavedChoice, AiChoice.Claude));
    }

    [Fact]
    public void La_vue_ne_reapplique_aucun_verdict_sans_le_filtrer()
    {
        // Le défaut vivait dans la VUE : la garde vérifie que `LastVerdict` n'y est lu
        // QUE comme argument de la fonction pure. Contre-testée juste en dessous.
        var source = WithoutComments(File.ReadAllText(
            Path.Combine(RepoRoot(), "UI", "OnboardingWindow.xaml.cs")));

        Assert.Empty(UnfilteredReads(source));
    }

    [Fact]
    public void La_garde_de_la_vue_parle_sur_une_lecture_non_filtree()
    {
        // Contre-test : sans lui, un motif mal écrit déclarerait filtrée une vue qui ne
        // l'est pas. La première ligne est CELLE que l'examen a refusée.
        Assert.NotEmpty(UnfilteredReads("        ApplyAiState(Ai?.LastVerdict ?? AiVerdict.Later);"));
        Assert.NotEmpty(UnfilteredReads("        var v = Ai.LastVerdict;"));
        Assert.Empty(UnfilteredReads(
            "            : OnboardingAi.VerdictToShow(Ai.LastVerdict, Ai.SavedChoice, _aiChoice));"));
        Assert.Empty(UnfilteredReads(
            "        if (OnboardingAi.AlreadySaved(Ai.LastVerdict, Ai.SavedChoice, _aiChoice))"));

        // Et la complaisance reste exclue : une comparaison écrite dans la vue n'est pas
        // un passage à une fonction pure.
        Assert.NotEmpty(UnfilteredReads("        if (Ai.LastVerdict == AiVerdict.KeySaved) return true;"));
    }

    /// <summary>
    /// Fonction PURE — les lectures de <c>LastVerdict</c> qui ne sont PAS l'argument
    /// d'une fonction pure d'`OnboardingAi`, une par ligne fautive.
    ///
    /// <para>Révision du 14/09/2026 (§17.10) : le bouton « Enregistrer » écrit dès le clic,
    /// et « Continuer » consulte donc <c>AlreadySaved</c> pour ne pas réécrire le secret une
    /// seconde fois. C'est la même doctrine — la vue ne JUGE pas le verdict, elle le passe
    /// à une fonction pure —, d'où la seconde tournure admise. Le contre-test ci-dessus
    /// vérifie qu'elle n'a pas rendu la garde complaisante.</para>
    /// </summary>
    private static List<string> UnfilteredReads(string code)
        => Regex.Matches(code, @"[^\n]*\bLastVerdict\b[^\n]*")
                .Select(m => m.Value)
                .Where(line => !Regex.IsMatch(line, @"(VerdictToShow|AlreadySaved)\(\s*(Ai\.)?LastVerdict\b"))
                .ToList();

    [Fact]
    public void Chaque_verdict_a_son_message_et_son_rang()
    {
        Assert.Equal("", OnboardingAi.MessageKey(AiVerdict.Later));
        Assert.Equal("Parcours_Ia_Cle_Retenue", OnboardingAi.MessageKey(AiVerdict.KeySaved));
        Assert.Equal("Parcours_Ia_Cle_Vide", OnboardingAi.MessageKey(AiVerdict.KeyEmpty));
        Assert.Equal("Parcours_Ia_Cle_EchecSecret", OnboardingAi.MessageKey(AiVerdict.SecretFailed));
        Assert.Equal("Parcours_Ia_Cle_EchecEcriture", OnboardingAi.MessageKey(AiVerdict.WriteFailed));

        Assert.False(OnboardingAi.IsFailure(AiVerdict.Later));
        Assert.False(OnboardingAi.IsFailure(AiVerdict.KeySaved));
        Assert.True(OnboardingAi.IsFailure(AiVerdict.KeyEmpty));
        Assert.True(OnboardingAi.IsFailure(AiVerdict.SecretFailed));
        Assert.True(OnboardingAi.IsFailure(AiVerdict.WriteFailed));
    }

    [Fact]
    public void Les_cinq_messages_existent_dans_les_deux_catalogues()
    {
        // §18.1 : un message annoncé par une fonction pure et absent du catalogue
        // s'afficherait comme sa propre clé, en toutes lettres, à l'écran.
        var neutral = Loc.Snapshot(new System.Globalization.CultureInfo("fr"));
        var english = Loc.Snapshot(new System.Globalization.CultureInfo("en"));

        foreach (var card in OnboardingAi.Cards)
        {
            Assert.True(neutral.ContainsKey(card.NameKey), card.NameKey);
            Assert.True(english.ContainsKey(card.DescriptionKey), card.DescriptionKey);
        }

        foreach (var verdict in Enum.GetValues<AiVerdict>())
        {
            var key = OnboardingAi.MessageKey(verdict);
            if (key.Length == 0) continue;
            Assert.True(neutral.ContainsKey(key), key);
            Assert.True(english.ContainsKey(key), key);
        }

        // La frontière du §17.4, AU MOT PRÈS — la seule formulation autorisée là.
        Assert.Equal("Du texte déjà transcrit peut sortir. Votre voix, jamais.",
            neutral["Parcours_Ia_Frontiere"]);
    }

    // ------------------------------------------------------ aucun réseau (§17.9, ⑤)

    [Fact]
    public void Le_parcours_n_appelle_jamais_le_reseau()
    {
        // La décision 3 du 13/09/2026 : aucun appel réseau depuis le parcours, donc aucun
        // bouton « Vérifier la clé ». Vérifié sur le CODE (commentaires retirés : ils
        // nomment `HttpClient` précisément pour dire qu'il n'est pas là).
        foreach (var file in OnboardingFiles())
        {
            var forbidden = Locate(File.ReadAllText(file));
            Assert.True(
                forbidden.Count == 0,
                Path.GetFileName(file) + " touche " + string.Join(", ", forbidden) + " (§17.9)");
        }
    }

    [Fact]
    public void Le_balayage_parle_quand_un_appel_reseau_est_reintroduit()
    {
        // Contre-test : sans lui, la garde ci-dessus pourrait être muette par erreur de
        // motif et déclarer hors ligne un parcours qui appelle (vécu : un `[A-Z_]*` qui
        // ratait les noms à chiffres a fait déclarer manquante une variable présente).
        Assert.Contains("HttpClient", Locate("        private readonly HttpClient _client;"));
        Assert.Contains("HttpMessageHandler", Locate("    public HttpMessageHandler? Handler { get; set; }"));
        Assert.Contains("SendAsync", Locate("        var r = await _client.SendAsync(requete);"));
        Assert.Contains("AiRewriteService", Locate("        _ia = new AiRewriteService(log);"));

        // …et elle se tait sur un commentaire, qui est justement là pour dire le contraire.
        Assert.Empty(Locate("// Rien ici ne connaît `HttpClient` : aucun appel réseau (§17.9)."));
        Assert.Empty(Locate("/// <summary>Ni `SendAsync`, ni `AiRewriteService` (§17.9).</summary>"));
        Assert.Empty(Locate("/* HttpMessageHandler est hors de ce chemin\n   et SendAsync aussi. */"));
    }

    /// <summary>Les quatre noms qui trahiraient un appel réseau depuis le parcours (§17.9).
    /// Fonction PURE : elle prend le texte d'un fichier, en retire les commentaires, et
    /// rend ceux qui restent — d'où sa contre-épreuve sur des lignes contrefaites.</summary>
    private static List<string> Locate(string source)
    {
        var code = WithoutComments(source);
        return ForbiddenNames.Where(name => Regex.IsMatch(code, @"\b" + name + @"\b")).ToList();
    }

    private static readonly string[] ForbiddenNames =
        { "HttpClient", "HttpMessageHandler", "SendAsync", "AiRewriteService" };

    private static string WithoutComments(string source)
        => Regex.Replace(Regex.Replace(source, @"/\*.*?\*/", " ", RegexOptions.Singleline), @"//[^\n]*", " ");

    /// <summary>Tout le code du parcours (§17) : les écrans et leur fenêtre. Un fichier
    /// neuf du parcours entre dans la garde sans qu'on y pense.</summary>
    private static IEnumerable<string> OnboardingFiles()
    {
        var root = RepoRoot();
        foreach (var file in Directory.GetFiles(Path.Combine(root, "Core"), "Onboarding*.cs"))
            yield return file;

        yield return Path.Combine(root, "UI", "OnboardingWindow.xaml.cs");
        yield return Path.Combine(root, "UI", "OnboardingWindow.xaml");
    }

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "VoxLocal.csproj")))
            folder = folder.Parent;

        Assert.True(folder is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return folder!.FullName;
    }
}
