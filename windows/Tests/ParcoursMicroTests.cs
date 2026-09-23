// Tests/ParcoursMicroTests.cs — l'écran ② du parcours, RACCORDÉ (§17.10 points 4, 5, 6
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
// Le micro entre ici par `IMicroDuParcours` (§17.4, ②) : un double le remplit, et la suite
// n'ouvre aucun micro, n'énumère aucun périphérique COM et n'écrit aucun octet audio
// (§13). Le vrai adaptateur, `MicroDuParcours`, n'est que de la transmission.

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

/// <summary>Un double de <see cref="IMicroDuParcours"/> : il compte ce qu'on lui demande
/// et laisse les tests provoquer un débranchement sans toucher au matériel.</summary>
internal sealed class MicroDouble : IMicroDuParcours
{
    private readonly List<AudioDeviceInfo> _appareils = new();

    public int Ouvertures { get; private set; }
    public int Fermetures { get; private set; }
    public string? DernierDemande { get; private set; }
    public bool OuvertureRefusee { get; set; }

    public bool EnCours { get; private set; }
    public float Niveau { get; set; }

    public event EventHandler? ListeChangee;
    public event EventHandler? Arretee;

    public void Poser(params AudioDeviceInfo[] appareils)
    {
        _appareils.Clear();
        _appareils.AddRange(appareils);
    }

    public IReadOnlyList<AudioDeviceInfo> Lister() => _appareils;

    public bool Ouvrir(string? identifiant)
    {
        Ouvertures++;
        DernierDemande = identifiant;
        if (OuvertureRefusee) return false;
        EnCours = true;
        return true;
    }

    public void Fermer()
    {
        Fermetures++;
        EnCours = false;
    }

    /// <summary>Le micro vient d'être débranché : la capture s'arrête toute seule.</summary>
    public void Debrancher()
    {
        EnCours = false;
        Arretee?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Un appareil vient d'être branché ou retiré (§5.1.2).</summary>
    public void SignalerLaListe() => ListeChangee?.Invoke(this, EventArgs.Empty);
}

[Collection("WPF")]
public class ParcoursMicroTests : IDisposable
{
    private static readonly AudioDeviceInfo MicroA =
        new("id-A", "Micro intégré", IsDefault: true, IsAvailable: true);

    private static readonly AudioDeviceInfo MicroB =
        new("id-B", "Casque USB", IsDefault: false, IsAvailable: true);

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();

    public ParcoursMicroTests()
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
    [InlineData(false, MicVerdict.Silencieux, false, true)]
    [InlineData(false, MicVerdict.Entendu, true, true)]
    // fenêtre incomplète : on n'accuse pas un micro avant de l'avoir écouté.
    [InlineData(true, MicVerdict.Silencieux, false, false)]
    [InlineData(true, MicVerdict.TropFaible, false, false)]
    // fenêtre complète : silence ET trop faible donnent la sortie (révision du 14/09).
    [InlineData(true, MicVerdict.Silencieux, true, true)]
    [InlineData(true, MicVerdict.TropFaible, true, true)]
    // entendu : jamais de panne.
    [InlineData(true, MicVerdict.Entendu, true, false)]
    public void Un_micro_durablement_trop_faible_ouvre_la_meme_issue_que_le_silence(
        bool captureOuverte, MicVerdict verdict, bool fenetreComplete, bool attendu)
        => Assert.Equal(attendu, MicCheck.PanneAAfficher(captureOuverte, verdict, fenetreComplete));

    /// <summary>« On ne vous entend pas » serait faux devant un micro qu'on entend trop
    /// faiblement : l'utilisateur irait chercher une panne d'accès là où il n'y a qu'un
    /// niveau bas. Deux titres, deux sous-titres.</summary>
    [Fact]
    public void La_panne_d_un_micro_trop_faible_ne_dit_pas_qu_on_n_entend_rien()
    {
        Assert.Equal("Parcours_Micro_Faible_Titre", MicCheck.CleDuTitreDePanne(true, MicVerdict.TropFaible));
        Assert.Equal("Parcours_Micro_Faible_SousTitre", MicCheck.CleDuSousTitreDePanne(true, MicVerdict.TropFaible));

        Assert.Equal("Parcours_Micro_Panne_Titre", MicCheck.CleDuTitreDePanne(true, MicVerdict.Silencieux));
        Assert.Equal("Parcours_Micro_Panne_Titre", MicCheck.CleDuTitreDePanne(false, MicVerdict.TropFaible));
    }

    /// <summary>Le scénario exact du rapport : 90 mesures à 0,02 — soit six secondes de
    /// niveau intermédiaire. Avant la révision, l'écran restait bloqué sans issue.</summary>
    [Fact]
    public void Quatre_vingt_dix_mesures_trop_faibles_donnent_l_ecran_de_panne()
    {
        var ecran = Ecran(out _);
        for (var i = 0; i < 90; i++) ecran.Mesurer(0.02f);

        Assert.Equal(MicVerdict.TropFaible, ecran.Verdict);
        Assert.False(ecran.PeutContinuer);
        Assert.True(ecran.EcranDePanne);

        // Et l'issue fonctionne : « Continuer quand même » arme le bouton et referme
        // l'écran de panne, sans prétendre avoir réparé le micro.
        ecran.ContinuerQuandMeme();
        Assert.True(ecran.PeutContinuer);
        Assert.False(ecran.EcranDePanne);
    }

    // ═════════ §17.10 point 4 — le micro validé est celui de la première dictée ═══════════

    [Fact]
    public void Le_peripherique_choisi_est_ecrit_dans_les_reglages()
    {
        var ecran = Ecran(out var reglages);
        Assert.Null(ecran.PeripheriqueRetenu);

        var ecriture = ecran.Retenir(MicroB.Id, MicroB.FriendlyName);

        Assert.True(ecriture.Succeeded);
        Assert.Equal(MicroB.Id, ecran.PeripheriqueRetenu);
        Assert.Equal(MicroB.Id, reglages.Current.Audio.DeviceId);

        // §5.1.3 : le NOM est le second champ de la persistance résiliente — c'est lui qui
        // retrouve un micro dont l'identifiant a changé.
        Assert.Equal(MicroB.FriendlyName, reglages.Current.Audio.DeviceName);
    }

    /// <summary>Et il voyage vraiment par le fichier : c'est `Resolve` (§5.1.3) qui ouvre
    /// le micro de l'écran ④, et il ne lit que `settings.json`.</summary>
    [Fact]
    public void Le_peripherique_retenu_survit_a_un_aller_retour_par_settings_json()
    {
        var ecran = Ecran(out var reglages);
        Assert.True(ecran.Retenir(MicroB.Id, MicroB.FriendlyName).Succeeded);

        var relu = new SettingsService(_log, _dir).Load();
        Assert.Equal(MicroB.Id, relu.Audio.DeviceId);
        Assert.Equal(MicroB.FriendlyName, relu.Audio.DeviceName);
    }

    /// <summary>
    /// §9.7 : une écriture ratée ne s'annonce JAMAIS retenue, et la mémoire revient à ce
    /// que le fichier porte — sans ce retour, la prochaine écriture réussie (celle d'un
    /// tout autre réglage) persisterait par surprise un micro annoncé comme non retenu.
    /// </summary>
    [Fact]
    public void Un_peripherique_non_ecrit_ne_s_annonce_pas_retenu_et_la_memoire_revient()
    {
        var stockage = new StockageCapricieux();
        var reglages = new SettingsService(_log, _dir, stockage);
        var ecran = new OnboardingMicro(reglages, _log, () => { });

        stockage.EchecEcriture = new IOException("disque plein");
        var ecriture = ecran.Retenir(MicroB.Id, MicroB.FriendlyName);

        Assert.False(ecriture.Succeeded);
        Assert.Null(ecran.PeripheriqueRetenu);
        Assert.Null(reglages.Current.Audio.DeviceId);
        Assert.Null(reglages.Current.Audio.DeviceName);
    }

    /// <summary>Une reprise à l'écran ② repart du micro que le FICHIER porte, jamais du
    /// défaut de Windows (§17.7).</summary>
    [Fact]
    public void Une_reprise_repart_du_peripherique_deja_retenu()
    {
        var reglages = new SettingsService(_log, _dir);
        reglages.Current.Audio.DeviceId = MicroB.Id;

        Assert.Equal(MicroB.Id, new OnboardingMicro(reglages, _log, () => { }).PeripheriqueRetenu);
    }

    /// <summary>
    /// Le RACCORDEMENT : changer de micro dans le sélecteur de la VRAIE fenêtre écrit le
    /// choix. Sans lui, le constat G04 revient intact — la classe savait retenir, personne
    /// ne le lui demandait.
    /// </summary>
    [Fact]
    public void Changer_de_micro_dans_la_vue_ecrit_le_choix_dans_les_reglages()
    {
        SurUnThreadSta(() =>
        {
            var micros = new MicroDouble();
            micros.Poser(MicroA, MicroB);

            var reglages = new SettingsService(_log, _dir);
            var fenetre = new OnboardingWindow(0)
            {
                Micros = micros,
                Micro = new OnboardingMicro(reglages, _log, () => { }),
            };
            fenetre.Afficher(OnboardingScreen.Micro);

            var liste = Selecteur(fenetre);
            Assert.Equal(0, liste.SelectedIndex);     // le défaut de Windows est coché

            liste.SelectedIndex = 1;                  // l'utilisateur choisit le casque

            Assert.Equal(MicroB.Id, reglages.Current.Audio.DeviceId);
            Assert.Equal(MicroB.FriendlyName, reglages.Current.Audio.DeviceName);

            // Et la capture a suivi : on referme, puis on rouvre SUR CE micro-là.
            Assert.Equal(MicroB.Id, micros.DernierDemande);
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
        SurUnThreadSta(() =>
        {
            var micros = new MicroDouble();
            micros.Poser(MicroA);

            var ecran = Ecran(out _);
            var fenetre = new OnboardingWindow(0) { Micros = micros, Micro = ecran };
            fenetre.Afficher(OnboardingScreen.Micro);

            // On a été entendu : le bouton est armé, aucune panne.
            for (var i = 0; i < 45; i++) ecran.Mesurer(0.30f);
            Assert.Equal(MicVerdict.Entendu, ecran.Verdict);
            Assert.True(ecran.PeutContinuer);

            micros.Debrancher();
            Vider();

            Assert.False(ecran.CaptureOuverte);
            Assert.NotEqual(MicVerdict.Entendu, ecran.Verdict);
            Assert.False(ecran.PeutContinuer);
            Assert.True(ecran.EcranDePanne);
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
        SurUnThreadSta(() =>
        {
            var micros = new MicroDouble { OuvertureRefusee = true };   // aucun appareil au départ
            var ecran = Ecran(out _);
            var fenetre = new OnboardingWindow(0) { Micros = micros, Micro = ecran };
            fenetre.Afficher(OnboardingScreen.Micro);

            Assert.Equal(1, micros.Ouvertures);
            Assert.False(ecran.CaptureOuverte);

            // Un micro est branché : la liste change, et cette fois l'ouverture réussit.
            micros.Poser(MicroA);
            micros.OuvertureRefusee = false;
            micros.SignalerLaListe();
            Vider();

            Assert.Equal(2, micros.Ouvertures);
            Assert.True(ecran.CaptureOuverte);
        });
    }

    /// <summary>Un périphérique choisi qui a disparu ne se redemande pas : on repart du
    /// défaut de Windows (§5.1.4) plutôt que de réclamer un identifiant que plus personne
    /// ne porte.</summary>
    [Fact]
    public void Un_micro_choisi_qui_disparait_laisse_la_place_au_defaut_de_windows()
    {
        SurUnThreadSta(() =>
        {
            var micros = new MicroDouble();
            micros.Poser(MicroA, MicroB);

            var reglages = new SettingsService(_log, _dir);
            reglages.Current.Audio.DeviceId = MicroB.Id;

            var fenetre = new OnboardingWindow(0)
            {
                Micros = micros,
                Micro = new OnboardingMicro(reglages, _log, () => { }),
            };
            fenetre.Afficher(OnboardingScreen.Micro);
            Assert.Equal(MicroB.Id, micros.DernierDemande);

            // Le casque est débranché : il disparaît de la liste, et la capture s'arrête.
            micros.Poser(MicroA);
            micros.Debrancher();
            micros.SignalerLaListe();
            Vider();

            Assert.Null(micros.DernierDemande);
        });
    }

    // ══════════ §17.10 point 7 — la capture ne se referme qu'à la sortie de l'écran ② ═════

    /// <summary>
    /// La moitié observable de G07 : la vue ne demande la fermeture qu'en QUITTANT
    /// l'écran ②, et ne l'a jamais demandée sur un écran qui n'a rien ouvert. L'autre
    /// moitié — « ne fermer que ce qu'on a ouvert » — vit dans `MicroDuParcours` et se lit
    /// au code : la prouver à l'exécution demanderait un vrai micro sous une vraie session.
    /// </summary>
    [Fact]
    public void La_vue_ne_referme_la_capture_qu_en_quittant_l_ecran_du_micro()
    {
        SurUnThreadSta(() =>
        {
            var micros = new MicroDouble();
            micros.Poser(MicroA);

            var fenetre = new OnboardingWindow(0) { Micros = micros, Micro = Ecran(out _) };

            fenetre.Afficher(OnboardingScreen.Micro);
            Assert.Equal(1, micros.Ouvertures);

            fenetre.Afficher(OnboardingScreen.Touche);
            Assert.Equal(1, micros.Fermetures);

            // Aucun autre écran n'ouvre ni ne referme quoi que ce soit — et surtout PAS
            // de fermeture : sur l'écran ④, elle couperait le flux d'une dictée vivante.
            fenetre.Afficher(OnboardingScreen.Dictee);
            fenetre.Afficher(OnboardingScreen.Ia);
            fenetre.Afficher(OnboardingScreen.Gestes);
            Assert.Equal(1, micros.Ouvertures);
            Assert.Equal(1, micros.Fermetures);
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
        var code = File.ReadAllText(Path.Combine(RacineDepot(), "Core", "MicroDuParcours.cs"));
        var fermer = code.IndexOf("public void Fermer()", StringComparison.Ordinal);
        Assert.True(fermer > 0, "MicroDuParcours.Fermer est introuvable");

        var arret = code.IndexOf("_capture.Stop()", fermer, StringComparison.Ordinal);
        var sortie = code.IndexOf("if (!_notre) return;", fermer, StringComparison.Ordinal);

        Assert.True(sortie > 0, "Fermer() ne sort pas quand la capture n'est pas la sienne (§17.10 point 7)");
        Assert.True(arret > sortie, "Fermer() arrête la capture avant d'avoir vérifié qu'elle lui appartient");
    }

    // ────────────────────────────────────────────────────────────────────────── outillage

    private OnboardingMicro Ecran(out SettingsService reglages)
    {
        reglages = new SettingsService(_log, _dir);
        return new OnboardingMicro(reglages, _log, () => { });
    }

    private static ComboBox Selecteur(OnboardingWindow fenetre)
    {
        var contenu = (StackPanel)((ContentControl)fenetre.FindName("Contenu")).Content;
        return contenu.Children.OfType<ComboBox>().Single();
    }

    /// <summary>Vide la file du dispatcher : les événements du micro arrivent d'un thread
    /// COM ou audio et sont marshalés par <c>BeginInvoke</c> — sans ce vidage, le test
    /// observerait l'écran avant qu'il ait réagi.</summary>
    private static void Vider()
        => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

    private static void SurUnThreadSta(Action action)
    {
        Exception? capturee = null;
        var fil = new Thread(() =>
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
                capturee = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });

        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        Assert.True(fil.Join(TimeSpan.FromSeconds(60)), "Le thread STA ne s'est pas terminé.");
        if (capturee is not null) throw capturee;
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
