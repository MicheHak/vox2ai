// Tests/OnboardingMicScreenTests.cs — l'écran ② du parcours, RACCORDÉ (§17.10 points 4, 5, 6
// et 7).
//
// Trois défauts de la relecture du 14/09/2026 vivaient tous dans le même écran, et aucun
// n'était atteignable par les 21 tests de `MicCheckTests` — ils éprouvaient la fonction
// pure et l'anneau de mesures, jamais la fenêtre :
//
//   G04 — le micro choisi restait dans un champ privé de la vue. La vraie session résout
//         `_settings.Current.Audio` (§5.1.3) : sur un profil neuf, l'écran ④ ouvrait donc
//         toujours le défaut de Windows, et la démonstration se faisait sur un autre
//         appareil que le test.
//   G05 — l'écran n'écoutait ni l'arrêt de la capture ni le branchement d'un appareil.
//         L'horloge recopiait le dernier RMS d'un micro débranché : « On vous entend »
//         restait affiché sur un flux mort.
//   G06 — seul le silence TOTAL ouvrait l'écran de panne. Un niveau durablement
//         intermédiaire désarmait « Continuer » sans jamais offrir de sortie.
//
// Le micro entre ici par `IOnboardingMicDevice` (§17.4, ②) : un double le remplit, et la suite
// n'ouvre aucun micro, n'énumère aucun périphérique COM et n'écrit aucun octet audio
// (§13). Le vrai adaptateur, `OnboardingMicDevice`, n'est que de la transmission.

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Un double de <see cref="IOnboardingMicDevice"/> : il compte ce qu'on lui demande
/// et laisse les tests provoquer un débranchement sans toucher au matériel.</summary>
internal sealed class MicDeviceDouble : IOnboardingMicDevice
{
    private readonly List<AudioDeviceInfo> _devices = new();

    public int Opens { get; private set; }
    public int Closes { get; private set; }
    public string? LastRequested { get; private set; }
    public bool OpenRefused { get; set; }

    public bool IsRunning { get; private set; }
    public float Level { get; set; }

    public event EventHandler? ListChanged;
    public event EventHandler? Stopped;

    public void Place(params AudioDeviceInfo[] devices)
    {
        _devices.Clear();
        _devices.AddRange(devices);
    }

    public IReadOnlyList<AudioDeviceInfo> ListDevices() => _devices;

    public bool Open(string? id)
    {
        Opens++;
        LastRequested = id;
        if (OpenRefused) return false;
        IsRunning = true;
        return true;
    }

    public void Close()
    {
        Closes++;
        IsRunning = false;
    }

    /// <summary>Le micro vient d'être débranché : la capture s'arrête toute seule.</summary>
    public void Unplug()
    {
        IsRunning = false;
        Stopped?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Un appareil vient d'être branché ou retiré (§5.1.2).</summary>
    public void SignalList() => ListChanged?.Invoke(this, EventArgs.Empty);
}

[Collection("WPF")]
public class OnboardingMicScreenTests : IDisposable
{
    private static readonly AudioDeviceInfo MicA =
        new("id-A", "Micro intégré", IsDefault: true, IsAvailable: true);

    private static readonly AudioDeviceInfo MicB =
        new("id-B", "Casque USB", IsDefault: false, IsAvailable: true);

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();

    public OnboardingMicScreenTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    // ════════════ §17.10 point 6 — un micro durablement trop faible a une issue ══════════

    /// <summary>
    /// Le constat G06, à la source. La fenêtre d'observation COMPLÈTE sans avoir été
    /// entendu ouvre l'issue — que rien n'arrive ou que tout arrive trop bas.
    /// </summary>
    [Theory]
    // capture fermée : la panne, tout de suite, sans attendre la fenêtre.
    [InlineData(false, MicVerdict.Silent, false, true)]
    [InlineData(false, MicVerdict.Heard, true, true)]
    // fenêtre incomplète : on n'accuse pas un micro avant de l'avoir écouté.
    [InlineData(true, MicVerdict.Silent, false, false)]
    [InlineData(true, MicVerdict.TooQuiet, false, false)]
    // fenêtre complète : silence ET trop faible donnent la sortie (révision du 14/09).
    [InlineData(true, MicVerdict.Silent, true, true)]
    [InlineData(true, MicVerdict.TooQuiet, true, true)]
    // entendu : jamais de panne.
    [InlineData(true, MicVerdict.Heard, true, false)]
    public void Un_micro_durablement_trop_faible_ouvre_la_meme_issue_que_le_silence(
        bool captureOpened, MicVerdict verdict, bool windowFull, bool expected)
        => Assert.Equal(expected, MicCheck.FailureToShow(captureOpened, verdict, windowFull));

    /// <summary>« On ne vous entend pas » serait faux devant un micro qu'on entend trop
    /// faiblement : l'utilisateur irait chercher une panne d'accès là où il n'y a qu'un
    /// niveau bas. Deux titres, deux sous-titres.</summary>
    [Fact]
    public void La_panne_d_un_micro_trop_faible_ne_dit_pas_qu_on_n_entend_rien()
    {
        Assert.Equal("Parcours_Micro_Faible_Titre", MicCheck.FailureTitleKey(true, MicVerdict.TooQuiet));
        Assert.Equal("Parcours_Micro_Faible_SousTitre", MicCheck.FailureSubtitleKey(true, MicVerdict.TooQuiet));

        Assert.Equal("Parcours_Micro_Panne_Titre", MicCheck.FailureTitleKey(true, MicVerdict.Silent));
        Assert.Equal("Parcours_Micro_Panne_Titre", MicCheck.FailureTitleKey(false, MicVerdict.TooQuiet));
    }

    /// <summary>Le scénario exact du rapport : 90 mesures à 0,02 — soit six secondes de
    /// niveau intermédiaire. Avant la révision, l'écran restait bloqué sans issue.</summary>
    [Fact]
    public void Quatre_vingt_dix_mesures_trop_faibles_donnent_l_ecran_de_panne()
    {
        var screen = MicScreen(out _);
        for (var i = 0; i < 90; i++) screen.Measure(0.02f);

        Assert.Equal(MicVerdict.TooQuiet, screen.Verdict);
        Assert.False(screen.CanContinue);
        Assert.True(screen.FailureScreen);

        // Et l'issue fonctionne : « Continuer quand même » arme le bouton et referme
        // l'écran de panne, sans prétendre avoir réparé le micro.
        screen.ContinueAnyway();
        Assert.True(screen.CanContinue);
        Assert.False(screen.FailureScreen);
    }

    // ═════════ §17.10 point 4 — le micro validé est celui de la première dictée ═══════════

    [Fact]
    public void Le_peripherique_choisi_est_ecrit_dans_les_reglages()
    {
        var screen = MicScreen(out var settings);
        Assert.Null(screen.SelectedDevice);

        var write = screen.Save(MicB.Id, MicB.FriendlyName);

        Assert.True(write.Succeeded);
        Assert.Equal(MicB.Id, screen.SelectedDevice);
        Assert.Equal(MicB.Id, settings.Current.Audio.DeviceId);

        // §5.1.3 : le NOM est le second champ de la persistance résiliente — c'est lui qui
        // retrouve un micro dont l'identifiant a changé.
        Assert.Equal(MicB.FriendlyName, settings.Current.Audio.DeviceName);
    }

    /// <summary>Et il voyage vraiment par le fichier : c'est `Resolve` (§5.1.3) qui ouvre
    /// le micro de l'écran ④, et il ne lit que `settings.json`.</summary>
    [Fact]
    public void Le_peripherique_retenu_survit_a_un_aller_retour_par_settings_json()
    {
        var screen = MicScreen(out var settings);
        Assert.True(screen.Save(MicB.Id, MicB.FriendlyName).Succeeded);

        var reread = new SettingsService(_log, _dir).Load();
        Assert.Equal(MicB.Id, reread.Audio.DeviceId);
        Assert.Equal(MicB.FriendlyName, reread.Audio.DeviceName);
    }

    /// <summary>
    /// §9.7 : une écriture ratée ne s'annonce JAMAIS retenue, et la mémoire revient à ce
    /// que le fichier porte — sans ce retour, la prochaine écriture réussie (celle d'un
    /// tout autre réglage) persisterait par surprise un micro annoncé comme non retenu.
    /// </summary>
    [Fact]
    public void Un_peripherique_non_ecrit_ne_s_annonce_pas_retenu_et_la_memoire_revient()
    {
        var storage = new FlakyStorage();
        var settings = new SettingsService(_log, _dir, storage);
        var screen = new OnboardingMic(settings, _log, () => { });

        storage.WriteFailure = new IOException("disque plein");
        var write = screen.Save(MicB.Id, MicB.FriendlyName);

        Assert.False(write.Succeeded);
        Assert.Null(screen.SelectedDevice);
        Assert.Null(settings.Current.Audio.DeviceId);
        Assert.Null(settings.Current.Audio.DeviceName);
    }

    /// <summary>Une reprise à l'écran ② repart du micro que le FICHIER porte, jamais du
    /// défaut de Windows (§17.7).</summary>
    [Fact]
    public void Une_reprise_repart_du_peripherique_deja_retenu()
    {
        var settings = new SettingsService(_log, _dir);
        settings.Current.Audio.DeviceId = MicB.Id;

        Assert.Equal(MicB.Id, new OnboardingMic(settings, _log, () => { }).SelectedDevice);
    }

    /// <summary>
    /// Le RACCORDEMENT : changer de micro dans le sélecteur de la VRAIE fenêtre écrit le
    /// choix. Sans lui, le constat G04 revient intact — la classe savait retenir, personne
    /// ne le lui demandait.
    /// </summary>
    [Fact]
    public void Changer_de_micro_dans_la_vue_ecrit_le_choix_dans_les_reglages()
    {
        OnAStaThread(() =>
        {
            var mics = new MicDeviceDouble();
            mics.Place(MicA, MicB);

            var settings = new SettingsService(_log, _dir);
            var window = new OnboardingWindow(0)
            {
                MicDevice = mics,
                Mic = new OnboardingMic(settings, _log, () => { }),
            };
            window.ShowScreen(OnboardingScreen.Mic);

            var list = Selector(window);
            Assert.Equal(0, list.SelectedIndex);     // le défaut de Windows est coché

            list.SelectedIndex = 1;                  // l'utilisateur choisit le casque

            Assert.Equal(MicB.Id, settings.Current.Audio.DeviceId);
            Assert.Equal(MicB.FriendlyName, settings.Current.Audio.DeviceName);

            // Et la capture a suivi : on referme, puis on rouvre SUR CE micro-là.
            Assert.Equal(MicB.Id, mics.LastRequested);
        });
    }

    /// <summary>§18.5, Annexe D 207 : le sélecteur n'avait qu'une infobulle, qui n'est pas
    /// un nom accessible — un lecteur d'écran annonçait « liste déroulante », sans plus.</summary>
    [Fact]
    public void Le_selecteur_de_micro_porte_un_nom_accessible()
    {
        OnAStaThread(() =>
        {
            var mics = new MicDeviceDouble();
            mics.Place(MicA, MicB);

            var window = new OnboardingWindow(0) { MicDevice = mics, Mic = MicScreen(out _) };
            window.ShowScreen(OnboardingScreen.Mic);

            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Micro_Peripherique"),
                System.Windows.Automation.AutomationProperties.GetName(Selector(window)));
        });
    }

    // ══════════ §17.10 point 5 — le verdict suit une capture VIVANTE ═════════════════════

    /// <summary>
    /// Le constat G05, sur la vraie fenêtre : débrancher pendant que « On vous entend » est
    /// affiché doit faire retomber le verdict. L'ancien écran gardait le dernier RMS et son
    /// verdict indéfiniment — l'horloge recopiait une mesure d'un flux mort.
    /// </summary>
    [Fact]
    public void Debrancher_le_micro_fait_retomber_le_verdict_et_ouvre_la_panne()
    {
        OnAStaThread(() =>
        {
            var mics = new MicDeviceDouble();
            mics.Place(MicA);

            var screen = MicScreen(out _);
            var window = new OnboardingWindow(0) { MicDevice = mics, Mic = screen };
            window.ShowScreen(OnboardingScreen.Mic);

            // On a été entendu : le bouton est armé, aucune panne.
            for (var i = 0; i < 45; i++) screen.Measure(0.30f);
            Assert.Equal(MicVerdict.Heard, screen.Verdict);
            Assert.True(screen.CanContinue);

            mics.Unplug();
            Clear();

            Assert.False(screen.CaptureOpen);
            Assert.NotEqual(MicVerdict.Heard, screen.Verdict);
            Assert.False(screen.CanContinue);
            Assert.True(screen.FailureScreen);
        });
    }

    /// <summary>
    /// L'autre moitié de G05 : brancher le PREMIER micro alors que l'écran est déjà affiché
    /// et qu'aucune capture ne tourne. La page ne se reconstruisait pas — il fallait quitter
    /// l'écran et y revenir, ce que le parcours ne permet pas.
    /// </summary>
    [Fact]
    public void Brancher_un_micro_relance_l_ouverture_et_rafraichit_la_liste()
    {
        OnAStaThread(() =>
        {
            var mics = new MicDeviceDouble { OpenRefused = true };   // aucun appareil au départ
            var screen = MicScreen(out _);
            var window = new OnboardingWindow(0) { MicDevice = mics, Mic = screen };
            window.ShowScreen(OnboardingScreen.Mic);

            Assert.Equal(1, mics.Opens);
            Assert.False(screen.CaptureOpen);

            // Un micro est branché : la liste change, et cette fois l'ouverture réussit.
            mics.Place(MicA);
            mics.OpenRefused = false;
            mics.SignalList();
            Clear();

            Assert.Equal(2, mics.Opens);
            Assert.True(screen.CaptureOpen);
        });
    }

    /// <summary>Un périphérique choisi qui a disparu ne se redemande pas : on repart du
    /// défaut de Windows (§5.1.4) plutôt que de réclamer un identifiant que plus personne
    /// ne porte.</summary>
    [Fact]
    public void Un_micro_choisi_qui_disparait_laisse_la_place_au_defaut_de_windows()
    {
        OnAStaThread(() =>
        {
            var mics = new MicDeviceDouble();
            mics.Place(MicA, MicB);

            var settings = new SettingsService(_log, _dir);
            settings.Current.Audio.DeviceId = MicB.Id;

            var window = new OnboardingWindow(0)
            {
                MicDevice = mics,
                Mic = new OnboardingMic(settings, _log, () => { }),
            };
            window.ShowScreen(OnboardingScreen.Mic);
            Assert.Equal(MicB.Id, mics.LastRequested);

            // Le casque est débranché : il disparaît de la liste, et la capture s'arrête.
            mics.Place(MicA);
            mics.Unplug();
            mics.SignalList();
            Clear();

            Assert.Null(mics.LastRequested);
        });
    }

    // ══════════ §17.10 point 7 — la capture ne se referme qu'à la sortie de l'écran ② ═════

    /// <summary>
    /// La moitié observable de G07 : la vue ne demande la fermeture qu'en QUITTANT
    /// l'écran ②, et ne l'a jamais demandée sur un écran qui n'a rien ouvert. L'autre
    /// moitié — « ne fermer que ce qu'on a ouvert » — vit dans `OnboardingMicDevice` et se lit
    /// au code : la prouver à l'exécution demanderait un vrai micro sous une vraie session.
    /// </summary>
    [Fact]
    public void La_vue_ne_referme_la_capture_qu_en_quittant_l_ecran_du_micro()
    {
        OnAStaThread(() =>
        {
            var mics = new MicDeviceDouble();
            mics.Place(MicA);

            var window = new OnboardingWindow(0) { MicDevice = mics, Mic = MicScreen(out _) };

            window.ShowScreen(OnboardingScreen.Mic);
            Assert.Equal(1, mics.Opens);

            window.ShowScreen(OnboardingScreen.Hotkey);
            Assert.Equal(1, mics.Closes);

            // Aucun autre écran n'ouvre ni ne referme quoi que ce soit — et surtout PAS
            // de fermeture : sur l'écran ④, elle couperait le flux d'une dictée vivante.
            window.ShowScreen(OnboardingScreen.Dictation);
            window.ShowScreen(OnboardingScreen.Ai);
            window.ShowScreen(OnboardingScreen.Gestures);
            Assert.Equal(1, mics.Opens);
            Assert.Equal(1, mics.Closes);
        });
    }

    /// <summary>
    /// L'appartenance de la capture, lue au code : <c>Fermer</c> doit SORTIR avant tout
    /// arrêt quand la capture n'est pas la nôtre. C'est la garde qui empêche le retour de
    /// G07 — une session de dictée vivante ne doit jamais se faire couper son flux.
    /// </summary>
    [Fact]
    public void L_adaptateur_ne_referme_jamais_une_capture_qu_il_n_a_pas_ouverte()
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "Core", "OnboardingMicDevice.cs"));
        var close = code.IndexOf("public void Close()", StringComparison.Ordinal);
        Assert.True(close > 0, "OnboardingMicDevice.Close est introuvable");

        var stop = code.IndexOf("_capture.Stop()", close, StringComparison.Ordinal);
        var output = code.IndexOf("if (!_ownsCapture) return;", close, StringComparison.Ordinal);

        Assert.True(output > 0, "Close() ne sort pas quand la capture n'est pas la sienne (§17.10 point 7)");
        Assert.True(stop > output, "Close() arrête la capture avant d'avoir vérifié qu'elle lui appartient");
    }

    // ────────────────────────────────────────────────────────────────────────── outillage

    private OnboardingMic MicScreen(out SettingsService settings)
    {
        settings = new SettingsService(_log, _dir);
        return new OnboardingMic(settings, _log, () => { });
    }

    private static ComboBox Selector(OnboardingWindow window)
    {
        var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
        return content.Children.OfType<ComboBox>().Single();
    }

    /// <summary>Vide la file du dispatcher : les événements du micro arrivent d'un thread
    /// COM ou audio et sont marshalés par <c>BeginInvoke</c> — sans ce vidage, le test
    /// observerait l'écran avant qu'il ait réagi.</summary>
    private static void Clear()
        => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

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
