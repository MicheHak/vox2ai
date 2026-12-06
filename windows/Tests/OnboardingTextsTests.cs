// Tests/OnboardingTextsTests.cs — la langue, les textes et la reprise d'un téléchargement
// coupé (§18.4, §17.10 point 16, §3.4). Constats A01 à A04 et A06 de la relecture du
// 14/09/2026.
//
//   A01 — le VRAI premier lancement partait en français sur un Windows anglais : `Load()`
//         ne normalisait pas les réglages neufs, ni sur « fichier absent », ni sur
//         « fichier illisible ». `Loc.Appliquer("")` retombait sur le neutre, et la ligne
//         « English » de l'écran ① n'était même pas montrée comme retenue.
//   A02 — choisir English ne traduisait pas les surfaces déjà CONSTRUITES : le menu de la
//         zone de notification, les libellés du badge, le titre natif de la fenêtre.
//   A03 — plusieurs erreurs visibles restaient en français sous une interface anglaise :
//         le conflit de raccourci, l'invite du champ de capture, la notice de micro
//         introuvable, et « Maj » sur les capuchons.
//   A04 — des textes copiés des maquettes affirmaient des éléments absents : des
//         combinaisons « libres » qui n'étaient pas proposées, « deux raccourcis » sous
//         une seule ligne, une palette de favoris présentée comme à activer alors qu'elle
//         est active par défaut.
//   A06 — une réponse 503 détruisait le partiel de reprise que la campagne venait
//         d'introduire : à 95 %, un quart d'heure perdu pour quelques secondes de panne.
//
// Aucun réseau : la reprise s'éprouve par sa fonction pure, la langue par un dossier de
// réglages jetable, et les surfaces par la vraie fenêtre sur un thread STA.

using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

[Collection("WPF")]
public class OnboardingTextsTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();

    public OnboardingTextsTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    // ═══════════ A01 — des réglages NEUFS sont normalisés avant d'être écrits ════════════

    /// <summary>
    /// Le cœur d'A01 : un profil ABSENT. C'est le vrai premier lancement, et c'est le seul
    /// chemin que les tests du défaut culturel n'empruntaient pas — ils appelaient
    /// <c>Sanitize</c> directement.
    /// </summary>
    [Fact]
    public void Un_profil_absent_recoit_la_langue_du_poste_avant_la_premiere_ecriture()
    {
        var loaded = new SettingsService(_log, _dir).Load();

        // Jamais vide : « vide » veut dire « pas encore choisie », et l'écran ① doit
        // pouvoir montrer la ligne retenue (§17.4, ①).
        Assert.False(string.IsNullOrEmpty(loaded.Appearance.Language));
        Assert.Contains(loaded.Appearance.Language, LocalizationCatalog.AllowedLanguages);

        // Et c'est bien celle du poste (§18.4, §10.1 point 3).
        Assert.Equal(LocalizationCatalog.ClampLanguage(null, CultureInfo.InstalledUICulture),
                     loaded.Appearance.Language);

        // Le FICHIER la porte : c'est lui que le démarrage suivant relira.
        Assert.Equal(loaded.Appearance.Language,
                     new SettingsService(_log, _dir).Load().Appearance.Language);
    }

    /// <summary>L'autre chemin de création : un fichier ILLISIBLE. La récupération produit
    /// elle aussi des réglages neufs, et hérite du même contrat (§18.4).</summary>
    [Fact]
    public void Un_profil_corrompu_recoit_lui_aussi_la_langue_du_poste()
    {
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{ ceci n'est pas du JSON");

        var loaded = new SettingsService(_log, _dir).Load();

        Assert.False(string.IsNullOrEmpty(loaded.Appearance.Language));
        Assert.Equal(LocalizationCatalog.ClampLanguage(null, CultureInfo.InstalledUICulture),
                     loaded.Appearance.Language);
    }

    /// <summary>Et l'écran ① part donc de la langue RETENUE, pas du vide : c'est ce qui
    /// lui permet de marquer la bonne ligne (§17.4, ①).</summary>
    [Fact]
    public void L_ecran_de_bienvenue_part_de_la_langue_que_le_fichier_porte()
    {
        var settings = new SettingsService(_log, _dir);
        var loaded = settings.Load();

        var welcome = new OnboardingWelcome(settings, _log, _ => { }, () => { });

        Assert.Equal(loaded.Appearance.Language, welcome.ChosenLanguage);
        Assert.False(string.IsNullOrEmpty(welcome.ChosenLanguage));
    }

    // ═══════════ A02 — les surfaces déjà construites suivent le choix ════════════════════

    /// <summary>
    /// Le titre NATIF de la fenêtre du parcours est posé par <c>{loc:T}</c> à la
    /// construction, donc avant le choix de l'écran ①. Il se relit à chaque écran.
    /// </summary>
    [Fact]
    public void Le_titre_de_la_fenetre_du_parcours_suit_la_langue_choisie()
    {
        OnAStaThread(() =>
        {
            var before = Loc.Culture;
            // `Loc.Apply` pose aussi les cultures PAR DÉFAUT du processus (§18.3) : les
            // remettre telles quelles, sinon les tests suivants formateraient autrement.
            var uiDefault = CultureInfo.DefaultThreadCurrentUICulture;
            var formatsDefault = CultureInfo.DefaultThreadCurrentCulture;
            try
            {
                Loc.Apply("fr");
                var window = new OnboardingWindow(0);
                Assert.Equal(Loc.TIn("Parcours_Titre", new CultureInfo("fr")), window.Title);

                Loc.Apply("en");
                window.ShowScreen(OnboardingScreen.Welcome);
                Assert.Equal(Loc.TIn("Parcours_Titre", new CultureInfo("en")), window.Title);
            }
            finally
            {
                Loc.Apply(before.TwoLetterISOLanguageName);
                CultureInfo.DefaultThreadCurrentUICulture = uiDefault;
                CultureInfo.DefaultThreadCurrentCulture = formatsDefault;
            }
        });
    }

    /// <summary>
    /// Le badge est construit AVANT le parcours — c'est lui qui l'affiche à l'écran ④. Ses
    /// libellés sont donc réappliquables : c'est la moitié d'A02 qui ne pouvait pas se
    /// résoudre en construisant plus tard.
    /// </summary>
    [Fact]
    public void Les_libelles_du_badge_sont_reapplicables_apres_un_changement_de_langue()
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "UI", "BadgeWindow.xaml.cs"));
        Assert.Contains("internal void ApplyLabels()", code, StringComparison.Ordinal);

        var app = File.ReadAllText(Path.Combine(RepoRoot(), "App.xaml.cs"));

        // Le point d'appel : la langue de l'écran ① passe par `ApplyLanguage`, qui
        // reconstruit le menu de la zone de notification et réapplique le badge.
        Assert.Contains("Welcome = new OnboardingWelcome(_settings, _log,\r\n                                            ApplyLanguage,",
                        app.Replace("\r\n", "\r\n"), StringComparison.Ordinal);

        var method = app.IndexOf("private void ApplyLanguage(string language)", StringComparison.Ordinal);
        Assert.True(method > 0, "App n'expose plus d'application de la langue");

        var body = app.Substring(method, Math.Min(900, app.Length - method));
        Assert.Contains("Loc.Apply(language)", body, StringComparison.Ordinal);
        Assert.Contains("BuildTrayMenu()", body, StringComparison.Ordinal);
        Assert.Contains("ApplyLabels()", body, StringComparison.Ordinal);
    }

    // ═══════════ A03 — les erreurs visibles du parcours se traduisent ════════════════════

    [Theory]
    [InlineData("Hotkey_DejaPris")]
    [InlineData("Hotkey_ConflitInterne_Format")]
    [InlineData("Hotkey_AjoutezUnModificateur")]
    [InlineData("Hotkey_Touche_Maj")]
    [InlineData("Audio_AucunMicro")]
    [InlineData("Audio_MicroIntrouvable_Format")]
    public void Les_erreurs_visibles_du_parcours_existent_dans_les_deux_cultures(string key)
    {
        var fr = Loc.TIn(key, new CultureInfo("fr"));
        var en = Loc.TIn(key, new CultureInfo("en"));

        Assert.NotEqual(key, fr);          // `Loc.T` rend la CLÉ quand elle manque
        Assert.NotEqual(key, en);
        Assert.NotEqual(fr, en);           // et l'anglais n'est pas resté français
    }

    /// <summary>« Maj » est « Shift » en anglais : le capuchon d'un raccourci enseigné doit
    /// dire ce qui est écrit sur le clavier de qui lit.</summary>
    [Fact]
    public void La_touche_majuscule_se_nomme_Shift_en_anglais()
    {
        Assert.Equal("Maj", Loc.TIn("Hotkey_Touche_Maj", new CultureInfo("fr")));
        Assert.Equal("Shift", Loc.TIn("Hotkey_Touche_Maj", new CultureInfo("en")));

        // Ctrl, Alt et Win, eux, sont gravés pareil sur les deux claviers.
        foreach (var key in new[] { "Hotkey_Touche_Ctrl", "Hotkey_Touche_Alt", "Hotkey_Touche_Win" })
            Assert.Equal(Loc.TIn(key, new CultureInfo("fr")), Loc.TIn(key, new CultureInfo("en")));
    }

    // ═══════════ A04 — un texte ne décrit que ce qui est affiché ═════════════════════════

    /// <summary>
    /// « Deux raccourcis à retenir » au-dessus d'UNE seule ligne : le texte venait de la
    /// maquette, où les deux gestes étaient toujours là.
    /// </summary>
    [Fact]
    public void Le_sous_titre_des_gestes_compte_les_lignes_reellement_rendues()
    {
        Assert.Equal("Parcours_Gestes_SousTitre_Un", OnboardingGestures.SubtitleKey(1));
        Assert.Equal("Parcours_Gestes_SousTitre", OnboardingGestures.SubtitleKey(2));

        // Et les deux disent bien un nombre différent, dans les deux cultures.
        foreach (var culture in new[] { "fr", "en" })
        {
            var one = Loc.TIn("Parcours_Gestes_SousTitre_Un", new CultureInfo(culture));
            var two = Loc.TIn("Parcours_Gestes_SousTitre", new CultureInfo(culture));
            Assert.NotEqual(one, two);
        }
    }

    /// <summary>
    /// La palette de favoris est ACTIVE par défaut (§7.17.1) et son hook est déjà posé
    /// quand l'écran ⑥ s'affiche : lui dire « s'active dans les Paramètres » était faux.
    /// </summary>
    [Theory]
    [InlineData(false, false, "Parcours_Gestes_Mention_AActiver")]
    [InlineData(false, true, "Parcours_Gestes_Mention_Palette")]
    [InlineData(true, false, "Parcours_Gestes_Mention_Continue")]
    [InlineData(true, true, "Parcours_Gestes_Mention_ToutActif")]
    public void La_mention_de_l_ecran_des_gestes_decrit_l_etat_reel(
        bool continuous, bool palette, string expected)
        => Assert.Equal(expected, OnboardingGestures.MentionKey(continuous, palette));

    /// <summary>Le cas du PARC : palette active, dictée continue non — c'est le défaut de
    /// `Settings.CreateDefault()`, donc ce que voit quelqu'un qui installe.</summary>
    [Fact]
    public void Le_defaut_d_une_installation_neuve_ne_dit_pas_d_activer_la_palette()
    {
        var fresh = Settings.CreateDefault();

        Assert.True(fresh.Favorites.PaletteEnabled);
        Assert.False(fresh.Transcription.ContinuousEnabled);
        Assert.Equal("Parcours_Gestes_Mention_Palette",
                     OnboardingGestures.MentionKey(fresh.Transcription.ContinuousEnabled,
                                                     fresh.Favorites.PaletteEnabled));
    }

    /// <summary>L'écran de conflit ne propose aucune combinaison : il ne peut pas en
    /// déclarer de « libres » (§17.10 point 16).</summary>
    [Theory]
    [InlineData("fr")]
    [InlineData("en")]
    public void L_ecran_de_conflit_ne_declare_pas_libres_des_suggestions_inexistantes(string culture)
    {
        var text = Loc.TIn("Parcours_Conflit_SousTitre", new CultureInfo(culture));

        Assert.DoesNotContain("libres", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Celles-ci", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("these", text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Et sur la VRAIE fenêtre : l'écran ⑥ à une seule ligne porte bien le
    /// sous-titre au singulier.</summary>
    [Fact]
    public void La_vue_des_gestes_accorde_son_sous_titre_au_nombre_de_lignes()
    {
        OnAStaThread(() =>
        {
            var window = new OnboardingWindow(0)
            {
                State = new OnboardingState(ModelReady: true, HotkeyInConflict: false, AiConfigured: false),
            };
            window.ShowScreen(OnboardingScreen.Gestures);

            var subtitle = (TextBlock)window.FindName("SubtitleText");
            Assert.Equal(Loc.T("Parcours_Gestes_SousTitre_Un"), subtitle.Text);

            window.State = window.State with { AiConfigured = true, RewriteEnabled = true };
            window.ShowScreen(OnboardingScreen.Gestures);
            Assert.Equal(Loc.T("Parcours_Gestes_SousTitre"), subtitle.Text);
        });
    }

    // ═══════════ A06 — une panne passagère ne détruit pas le partiel ═════════════════════

    private const string Validator = "\"etag-de-test\"";

    /// <summary>
    /// Le cœur d'A06 : 503, 500, 429, 408 — des indisponibilités. Le partiel est CONSERVÉ,
    /// la tentative échoue sur sa cause existante, et la suivante reprendra ici.
    /// </summary>
    [Theory]
    [InlineData(503)]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(429)]
    [InlineData(408)]
    [InlineData(404)]
    [InlineData(403)]
    public void Une_reponse_passagere_conserve_le_partiel(int code)
        => Assert.Equal(ModelPartialCache.ResumeVerdict.TransientUnavailability,
                        ModelPartialCache.Verdict(code, 2_000, Validator, null, -1));

    /// <summary>Trois preuves, et trois seulement, condamnent un partiel (§3.4).</summary>
    [Fact]
    public void Seules_trois_preuves_condamnent_le_partiel()
    {
        // 416 : le serveur dit que la plage est impossible.
        Assert.Equal(ModelPartialCache.ResumeVerdict.PartialDoomed,
                     ModelPartialCache.Verdict(416, 2_000, Validator, Validator, 10_000));

        // Valideur différent : l'archive a changé sous nos pieds.
        Assert.Equal(ModelPartialCache.ResumeVerdict.PartialDoomed,
                     ModelPartialCache.Verdict(206, 2_000, Validator, "\"autre\"", 10_000));

        // Partiel plus gros que l'annoncé : ce n'est plus un partiel.
        Assert.Equal(ModelPartialCache.ResumeVerdict.PartialDoomed,
                     ModelPartialCache.Verdict(206, 10_000, Validator, Validator, 10_000));
    }

    /// <summary>Le chemin nominal : 206 et partiel compatible ⇒ on ajoute à la suite.</summary>
    [Fact]
    public void Un_206_compatible_poursuit_le_telechargement()
        => Assert.Equal(ModelPartialCache.ResumeVerdict.Continue,
                        ModelPartialCache.Verdict(206, 2_000, Validator, Validator, 10_000));

    /// <summary>La garde de non-régression : le code ne doit plus supprimer le partiel sur
    /// la seule absence de 206. C'est la ligne exacte que le rapport pointait.</summary>
    [Fact]
    public void Le_telechargement_ne_purge_le_partiel_que_sur_un_verdict_de_condamnation()
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "Services", "ModelDownloader.cs"));
        var purge = code.IndexOf("ModelPartialCache.Remove(modelsDir, ParakeetArchive, _log);\n                resume = false;",
                                 StringComparison.Ordinal);
        if (purge < 0)
        {
            purge = code.IndexOf("ModelPartialCache.Remove(modelsDir, ParakeetArchive, _log);\r\n                resume = false;",
                                 StringComparison.Ordinal);
        }

        Assert.True(purge > 0, "la purge du partiel sur réponse a disparu de ModelDownloader");

        var before = code.Substring(Math.Max(0, purge - 500), Math.Min(500, purge));
        Assert.Contains("ResumeVerdict.PartialDoomed", before, StringComparison.Ordinal);
    }

    // ────────────────────────────────────────────────────────────────────────── outillage

    private static void OnAStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

                if (Application.Current is null)
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("pack://application:,,,/VoxLocal;component/UI/Glass/Theme.xaml"),
                    });
                }

                VoxLocal.UI.Glass.GlassTheme.Initialize();
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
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
