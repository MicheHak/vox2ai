// Tests/OnboardingIaTests.cs — l'écran ⑤ du parcours de premier lancement (§17.4, ⑤).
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

public class OnboardingIaTests : IDisposable
{
    /// <summary>Une clé de TEST, jamais une vraie : sa forme suffit à éprouver le chemin,
    /// et aucune clé réelle n'entre dans une fixture (§13).</summary>
    private const string CleDeTest = "sk-ant-api03-CLE-DE-TEST-QUI-N-EXISTE-PAS-0000";

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly StockageCapricieux _stockage = new();

    public OnboardingIaTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    private SettingsService Reglages()
    {
        var reglages = new SettingsService(_log, _dir, _stockage);
        reglages.Current.Ai.Enabled = false;                             // le défaut, posé (§7.12.1)
        reglages.Current.Ai.Provider = SettingsBounds.DefaultProvider;
        return reglages;
    }

    private CredentialStore Coffre(string? dossier = null) => new(_log, dossier ?? _dir);

    private string CheminDesReglages() => Path.Combine(_dir, "settings.json");

    private Settings SurLeDisque() => new SettingsService(_log, _dir).Load();

    // ------------------------------------------- 1. la clé va chez LE bon prestataire

    [Fact]
    public void La_cle_de_Claude_va_chez_anthropic_et_nulle_part_ailleurs()
    {
        var reglages = Reglages();
        var coffre = Coffre();
        var ecran = new OnboardingIa(reglages, coffre, _log);

        var verdict = ecran.Retenir(ChoixIa.Claude, CleDeTest);

        Assert.Equal(IaVerdict.CleRetenue, verdict);
        Assert.True(coffre.HasKey(AnthropicApiProvider.ProviderId));
        Assert.False(coffre.HasKey(OpenAiCompatProvider.ProviderId));
        Assert.Equal(CleDeTest, coffre.Load(AnthropicApiProvider.ProviderId));
        Assert.Equal(AnthropicApiProvider.ProviderId, SurLeDisque().Ai.Provider);
        Assert.True(ecran.IaConfiguree);
    }

    [Fact]
    public void La_cle_de_ChatGPT_va_chez_openai_compat_et_pas_chez_anthropic()
    {
        var reglages = Reglages();
        var coffre = Coffre();
        var ecran = new OnboardingIa(reglages, coffre, _log);

        var verdict = ecran.Retenir(ChoixIa.ChatGpt, CleDeTest);

        Assert.Equal(IaVerdict.CleRetenue, verdict);
        Assert.True(coffre.HasKey(OpenAiCompatProvider.ProviderId));
        Assert.False(coffre.HasKey(AnthropicApiProvider.ProviderId));

        // Le COUPLE, et pas le seul prestataire (§7.18.11) : sans le préréglage, l'adresse
        // et les modèles resteraient ceux d'un autre fournisseur.
        var ai = SurLeDisque().Ai;
        Assert.Equal(OpenAiCompatProvider.ProviderId, ai.Provider);
        Assert.Equal("openai", ai.Compat.Preset);
        Assert.Equal(SettingsBounds.CompatPresetBaseUrl("openai"), ai.Compat.BaseUrl);
        Assert.Equal(SettingsBounds.CompatPresetDefaultModels("openai").Model, ai.Compat.Model);
    }

    // ------------------------------------------------- 2. « Plus tard » ne touche à rien

    [Fact]
    public void Plus_tard_ne_touche_ni_l_interrupteur_ni_le_prestataire()
    {
        var reglages = Reglages();
        // Un prestataire qui n'est PAS le défaut : si « Plus tard » écrivait quoi que ce
        // soit, la valeur retomberait sur `anthropic` et le test le verrait.
        reglages.Current.Ai.Provider = OpenAiCompatProvider.ProviderId;
        var coffre = Coffre();
        var ecran = new OnboardingIa(reglages, coffre, _log);

        var verdict = ecran.Retenir(ChoixIa.PlusTard, CleDeTest);

        Assert.Equal(IaVerdict.PlusTard, verdict);
        Assert.False(ecran.IaConfiguree);
        Assert.False(reglages.Current.Ai.Enabled);
        Assert.Equal(OpenAiCompatProvider.ProviderId, reglages.Current.Ai.Provider);

        // Rien n'a été écrit : ni secret, ni fichier de réglages.
        Assert.False(coffre.HasKey(AnthropicApiProvider.ProviderId));
        Assert.False(coffre.HasKey(OpenAiCompatProvider.ProviderId));
        Assert.False(File.Exists(CheminDesReglages()));
    }

    // ---------------------------------------------- 3. `ai.enabled` exige une VRAIE clé

    [Fact]
    public void Une_cle_vide_n_active_jamais_l_IA()
    {
        var reglages = Reglages();
        var coffre = Coffre();
        var ecran = new OnboardingIa(reglages, coffre, _log);

        var verdict = ecran.Retenir(ChoixIa.Claude, "   ");

        Assert.Equal(IaVerdict.CleVide, verdict);
        Assert.False(ecran.IaConfiguree);
        Assert.False(reglages.Current.Ai.Enabled);
        Assert.False(coffre.HasKey(AnthropicApiProvider.ProviderId));
        Assert.False(File.Exists(CheminDesReglages()));
    }

    [Fact]
    public void Un_secret_non_ecrit_laisse_les_reglages_intacts()
    {
        // §7.18.7 : le secret d'abord. S'il n'a pas pu être écrit, activer l'IA donnerait
        // un prestataire armé sans clé — incapable de rien, et qui le dirait au premier
        // usage seulement.
        var reglages = Reglages();
        var absent = Path.Combine(_dir, "coffre-disparu");
        var coffre = Coffre(absent);
        Directory.Delete(absent, recursive: true);   // la panne de disque, reproduite

        var ecran = new OnboardingIa(reglages, coffre, _log);
        var verdict = ecran.Retenir(ChoixIa.Claude, CleDeTest);

        Assert.Equal(IaVerdict.EchecDuSecret, verdict);
        Assert.False(ecran.IaConfiguree);
        Assert.False(reglages.Current.Ai.Enabled);
        Assert.False(File.Exists(CheminDesReglages()));
    }

    // ------------------------------------------ 4. rien de retenu sans un PersistResult

    [Fact]
    public void Des_reglages_non_enregistres_n_annoncent_jamais_une_IA_active()
    {
        var reglages = Reglages();
        var coffre = Coffre();
        var ecran = new OnboardingIa(reglages, coffre, _log);
        _stockage.EchecEcriture = new IOException("disque plein");

        var verdict = ecran.Retenir(ChoixIa.ChatGpt, CleDeTest);

        Assert.Equal(IaVerdict.EchecDEcriture, verdict);
        Assert.False(ecran.DerniereEcriture.Succeeded);
        Assert.False(ecran.IaConfiguree);

        // La mémoire est REVENUE à ce que le fichier porte (§9.7) : sans ce retour, la
        // prochaine écriture réussie persisterait par surprise une IA que l'utilisateur
        // croit désactivée.
        Assert.False(reglages.Current.Ai.Enabled);
        Assert.Equal(SettingsBounds.DefaultProvider, reglages.Current.Ai.Provider);

        // La clé, elle, avait bien été chiffrée avant : c'est l'ORDRE du contrat, et le
        // dire ici empêche de l'inverser par distraction.
        Assert.True(coffre.HasKey(OpenAiCompatProvider.ProviderId));
    }

    // --------------------------------------- 5. la clé ne fuit ni au fichier ni au journal

    [Fact]
    public void La_cle_n_est_jamais_dans_settings_json()
    {
        var reglages = Reglages();
        var ecran = new OnboardingIa(reglages, Coffre(), _log);

        Assert.Equal(IaVerdict.CleRetenue, ecran.Retenir(ChoixIa.Claude, CleDeTest));

        var json = File.ReadAllText(CheminDesReglages());
        Assert.DoesNotContain(CleDeTest, json, StringComparison.Ordinal);
        Assert.DoesNotContain(CleDeTest[..12], json, StringComparison.Ordinal);
    }

    [Fact]
    public void Le_journal_ne_porte_jamais_la_cle_ni_un_fragment_de_cle()
    {
        // §13 : un prestataire et une longueur. Même masquée, une clé vivrait des jours
        // dans un fichier texte — `CredentialStore.Mask` est fait pour un écran qu'on
        // referme, pas pour le journal.
        var dossier = Path.Combine(Path.GetTempPath(), "voxlocal-ia-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var journal = new Logger(dossier))
            {
                var reglages = new SettingsService(journal, _dir, _stockage);
                var ecran = new OnboardingIa(reglages, Coffre(), journal);
                ecran.Retenir(ChoixIa.Claude, CleDeTest);
            }   // Dispose attend le thread d'écriture

            foreach (var fichier in Directory.GetFiles(dossier, "voxlocal-*.log"))
            {
                var contenu = File.ReadAllText(fichier);
                Assert.DoesNotContain(CleDeTest, contenu, StringComparison.Ordinal);
                Assert.DoesNotContain(CleDeTest[..12], contenu, StringComparison.Ordinal);
                Assert.DoesNotContain(CleDeTest[^8..], contenu, StringComparison.Ordinal);
                Assert.Contains("écran ⑤", contenu, StringComparison.Ordinal);
            }
        }
        finally
        {
            try { Directory.Delete(dossier, recursive: true); } catch (IOException) { /* rien à nettoyer */ }
        }
    }

    // ------------------------------------------------------ les fonctions pures (§17.4)

    [Fact]
    public void Les_trois_cartes_portent_le_couple_prestataire_prereglage()
    {
        var claude = OnboardingIa.CartePour(ChoixIa.Claude);
        var chatgpt = OnboardingIa.CartePour(ChoixIa.ChatGpt);
        var plusTard = OnboardingIa.CartePour(ChoixIa.PlusTard);

        Assert.Equal(AnthropicApiProvider.ProviderId, claude.Provider);
        Assert.Equal(OpenAiCompatProvider.ProviderId, chatgpt.Provider);
        Assert.Equal("openai", chatgpt.Preset);
        Assert.Equal("", plusTard.Provider);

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
        Assert.Equal(ChoixIa.PlusTard, OnboardingIa.CartePour((ChoixIa)42).Choix);
        Assert.False(OnboardingIa.DemandeUneCle(ChoixIa.PlusTard));
        Assert.True(OnboardingIa.DemandeUneCle(ChoixIa.Claude));
        Assert.True(OnboardingIa.DemandeUneCle(ChoixIa.ChatGpt));
    }

    // ------------------------- le message appartient à la carte qui l'a produit (⑤)

    [Fact]
    public void Un_verdict_ne_deteint_jamais_sur_une_autre_carte()
    {
        // Retouche d'examen d'O8 : la vue se REDESSINE à chaque clic de carte et
        // réappliquait alors le dernier verdict, quelle que soit la carte peinte — l'alerte
        // « aucune clé saisie » constatée sur Claude se lisait donc sous ChatGPT, et
        // « clé enregistrée » sous « Plus tard », qui n'a justement rien enregistré.
        Assert.Equal(IaVerdict.CleVide,
            OnboardingIa.VerdictAAfficher(IaVerdict.CleVide, ChoixIa.Claude, ChoixIa.Claude));
        Assert.Equal(IaVerdict.PlusTard,
            OnboardingIa.VerdictAAfficher(IaVerdict.CleVide, ChoixIa.Claude, ChoixIa.ChatGpt));
        Assert.Equal(IaVerdict.PlusTard,
            OnboardingIa.VerdictAAfficher(IaVerdict.CleVide, ChoixIa.Claude, ChoixIa.PlusTard));
        Assert.Equal(IaVerdict.PlusTard,
            OnboardingIa.VerdictAAfficher(IaVerdict.CleRetenue, ChoixIa.Claude, ChoixIa.PlusTard));

        // Et le neutre est bien MUET, sans alerte : c'est exactement ce que la vue peint.
        Assert.Equal("", OnboardingIa.CleDuMessage(
            OnboardingIa.VerdictAAfficher(IaVerdict.EchecDuSecret, ChoixIa.ChatGpt, ChoixIa.Claude)));
        Assert.False(OnboardingIa.EstUnEchec(
            OnboardingIa.VerdictAAfficher(IaVerdict.EchecDEcriture, ChoixIa.Claude, ChoixIa.PlusTard)));
    }

    [Fact]
    public void L_alerte_de_la_carte_affichee_survit_a_un_aller_retour()
    {
        // Sur l'objet réel : un échec constaté sur Claude, la carte ChatGPT regardée, puis
        // le retour sur Claude. L'alerte n'a pas déteint entre-temps, et elle est TOUJOURS
        // là au retour — une alerte ne s'efface pas toute seule (§9.7).
        var ecran = new OnboardingIa(Reglages(), Coffre(), _log);

        Assert.Equal(IaVerdict.CleVide, ecran.Retenir(ChoixIa.Claude, "   "));
        Assert.Equal(ChoixIa.Claude, ecran.ChoixRetenu);

        Assert.Equal(IaVerdict.PlusTard,
            OnboardingIa.VerdictAAfficher(ecran.DernierVerdict, ecran.ChoixRetenu, ChoixIa.ChatGpt));
        Assert.Equal(IaVerdict.CleVide,
            OnboardingIa.VerdictAAfficher(ecran.DernierVerdict, ecran.ChoixRetenu, ChoixIa.Claude));
    }

    [Fact]
    public void La_vue_ne_reapplique_aucun_verdict_sans_le_filtrer()
    {
        // Le défaut vivait dans la VUE : la garde vérifie que `DernierVerdict` n'y est lu
        // QUE comme argument de la fonction pure. Contre-testée juste en dessous.
        var source = SansCommentaires(File.ReadAllText(
            Path.Combine(RacineDepot(), "UI", "OnboardingWindow.xaml.cs")));

        Assert.Empty(LecturesNonFiltrees(source));
    }

    [Fact]
    public void La_garde_de_la_vue_parle_sur_une_lecture_non_filtree()
    {
        // Contre-test : sans lui, un motif mal écrit déclarerait filtrée une vue qui ne
        // l'est pas. La première ligne est CELLE que l'examen a refusée.
        Assert.NotEmpty(LecturesNonFiltrees("        AppliquerLEtatDeLIa(Ia?.DernierVerdict ?? IaVerdict.PlusTard);"));
        Assert.NotEmpty(LecturesNonFiltrees("        var v = Ia.DernierVerdict;"));
        Assert.Empty(LecturesNonFiltrees(
            "            : OnboardingIa.VerdictAAfficher(Ia.DernierVerdict, Ia.ChoixRetenu, _choixIa));"));
        Assert.Empty(LecturesNonFiltrees(
            "        if (OnboardingIa.DejaRetenue(Ia.DernierVerdict, Ia.ChoixRetenu, _choixIa))"));

        // Et la complaisance reste exclue : une comparaison écrite dans la vue n'est pas
        // un passage à une fonction pure.
        Assert.NotEmpty(LecturesNonFiltrees("        if (Ia.DernierVerdict == IaVerdict.CleRetenue) return true;"));
    }

    /// <summary>
    /// Fonction PURE — les lectures de <c>DernierVerdict</c> qui ne sont PAS l'argument
    /// d'une fonction pure d'`OnboardingIa`, une par ligne fautive.
    ///
    /// <para>Révision du 14/09/2026 (§17.10) : le bouton « Enregistrer » écrit dès le clic,
    /// et « Continuer » consulte donc <c>DejaRetenue</c> pour ne pas réécrire le secret une
    /// seconde fois. C'est la même doctrine — la vue ne JUGE pas le verdict, elle le passe
    /// à une fonction pure —, d'où la seconde tournure admise. Le contre-test ci-dessus
    /// vérifie qu'elle n'a pas rendu la garde complaisante.</para>
    /// </summary>
    private static List<string> LecturesNonFiltrees(string code)
        => Regex.Matches(code, @"[^\n]*\bDernierVerdict\b[^\n]*")
                .Select(m => m.Value)
                .Where(ligne => !Regex.IsMatch(ligne, @"(VerdictAAfficher|DejaRetenue)\(\s*(Ia\.)?DernierVerdict\b"))
                .ToList();

    [Fact]
    public void Chaque_verdict_a_son_message_et_son_rang()
    {
        Assert.Equal("", OnboardingIa.CleDuMessage(IaVerdict.PlusTard));
        Assert.Equal("Parcours_Ia_Cle_Retenue", OnboardingIa.CleDuMessage(IaVerdict.CleRetenue));
        Assert.Equal("Parcours_Ia_Cle_Vide", OnboardingIa.CleDuMessage(IaVerdict.CleVide));
        Assert.Equal("Parcours_Ia_Cle_EchecSecret", OnboardingIa.CleDuMessage(IaVerdict.EchecDuSecret));
        Assert.Equal("Parcours_Ia_Cle_EchecEcriture", OnboardingIa.CleDuMessage(IaVerdict.EchecDEcriture));

        Assert.False(OnboardingIa.EstUnEchec(IaVerdict.PlusTard));
        Assert.False(OnboardingIa.EstUnEchec(IaVerdict.CleRetenue));
        Assert.True(OnboardingIa.EstUnEchec(IaVerdict.CleVide));
        Assert.True(OnboardingIa.EstUnEchec(IaVerdict.EchecDuSecret));
        Assert.True(OnboardingIa.EstUnEchec(IaVerdict.EchecDEcriture));
    }

    [Fact]
    public void Les_cinq_messages_existent_dans_les_deux_catalogues()
    {
        // §18.1 : un message annoncé par une fonction pure et absent du catalogue
        // s'afficherait comme sa propre clé, en toutes lettres, à l'écran.
        var neutre = Loc.Instantane(new System.Globalization.CultureInfo("fr"));
        var anglais = Loc.Instantane(new System.Globalization.CultureInfo("en"));

        foreach (var carte in OnboardingIa.Cartes)
        {
            Assert.True(neutre.ContainsKey(carte.CleDuNom), carte.CleDuNom);
            Assert.True(anglais.ContainsKey(carte.CleDeLaDescription), carte.CleDeLaDescription);
        }

        foreach (var verdict in Enum.GetValues<IaVerdict>())
        {
            var cle = OnboardingIa.CleDuMessage(verdict);
            if (cle.Length == 0) continue;
            Assert.True(neutre.ContainsKey(cle), cle);
            Assert.True(anglais.ContainsKey(cle), cle);
        }

        // La frontière du §17.4, AU MOT PRÈS — la seule formulation autorisée là.
        Assert.Equal("Du texte déjà transcrit peut sortir. Votre voix, jamais.",
            neutre["Parcours_Ia_Frontiere"]);
    }

    // ------------------------------------------------------ aucun réseau (§17.9, ⑤)

    [Fact]
    public void Le_parcours_n_appelle_jamais_le_reseau()
    {
        // La décision 3 du 13/09/2026 : aucun appel réseau depuis le parcours, donc aucun
        // bouton « Vérifier la clé ». Vérifié sur le CODE (commentaires retirés : ils
        // nomment `HttpClient` précisément pour dire qu'il n'est pas là).
        foreach (var fichier in FichiersDuParcours())
        {
            var interdits = Reperer(File.ReadAllText(fichier));
            Assert.True(
                interdits.Count == 0,
                Path.GetFileName(fichier) + " touche " + string.Join(", ", interdits) + " (§17.9)");
        }
    }

    [Fact]
    public void Le_balayage_parle_quand_un_appel_reseau_est_reintroduit()
    {
        // Contre-test : sans lui, la garde ci-dessus pourrait être muette par erreur de
        // motif et déclarer hors ligne un parcours qui appelle (vécu : un `[A-Z_]*` qui
        // ratait les noms à chiffres a fait déclarer manquante une variable présente).
        Assert.Contains("HttpClient", Reperer("        private readonly HttpClient _client;"));
        Assert.Contains("HttpMessageHandler", Reperer("    public HttpMessageHandler? Handler { get; set; }"));
        Assert.Contains("SendAsync", Reperer("        var r = await _client.SendAsync(requete);"));
        Assert.Contains("AiRewriteService", Reperer("        _ia = new AiRewriteService(log);"));

        // …et elle se tait sur un commentaire, qui est justement là pour dire le contraire.
        Assert.Empty(Reperer("// Rien ici ne connaît `HttpClient` : aucun appel réseau (§17.9)."));
        Assert.Empty(Reperer("/// <summary>Ni `SendAsync`, ni `AiRewriteService` (§17.9).</summary>"));
        Assert.Empty(Reperer("/* HttpMessageHandler est hors de ce chemin\n   et SendAsync aussi. */"));
    }

    /// <summary>Les quatre noms qui trahiraient un appel réseau depuis le parcours (§17.9).
    /// Fonction PURE : elle prend le texte d'un fichier, en retire les commentaires, et
    /// rend ceux qui restent — d'où sa contre-épreuve sur des lignes contrefaites.</summary>
    private static List<string> Reperer(string source)
    {
        var code = SansCommentaires(source);
        return NomsInterdits.Where(nom => Regex.IsMatch(code, @"\b" + nom + @"\b")).ToList();
    }

    private static readonly string[] NomsInterdits =
        { "HttpClient", "HttpMessageHandler", "SendAsync", "AiRewriteService" };

    private static string SansCommentaires(string source)
        => Regex.Replace(Regex.Replace(source, @"/\*.*?\*/", " ", RegexOptions.Singleline), @"//[^\n]*", " ");

    /// <summary>Tout le code du parcours (§17) : les écrans et leur fenêtre. Un fichier
    /// neuf du parcours entre dans la garde sans qu'on y pense.</summary>
    private static IEnumerable<string> FichiersDuParcours()
    {
        var racine = RacineDepot();
        foreach (var fichier in Directory.GetFiles(Path.Combine(racine, "Core"), "Onboarding*.cs"))
            yield return fichier;

        yield return Path.Combine(racine, "UI", "OnboardingWindow.xaml.cs");
        yield return Path.Combine(racine, "UI", "OnboardingWindow.xaml");
    }

    private static string RacineDepot()
    {
        var dossier = new DirectoryInfo(AppContext.BaseDirectory);
        while (dossier is not null && !File.Exists(Path.Combine(dossier.FullName, "VoxLocal.csproj")))
            dossier = dossier.Parent;

        Assert.True(dossier is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return dossier!.FullName;
    }
}
