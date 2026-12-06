// Test de fumée du badge, état par état (§7.5, §7.11.6, §7.13.5).
//
// POURQUOI CE TEST EXISTE (Annexe D 141) : la suite comptait 270 tests verts pendant
// que `BadgeWindow.StopWaiting()` s'appelait LUI-MÊME. La méthode est invoquée à
// presque chaque transition d'état, donc la première dictée épuisait la pile et
// Windows affichait « Impossible de créer une nouvelle page de garde pour la pile ».
// Rien ne l'a vu : les deux tests de fumée existants CONSTRUISENT des fenêtres, mais
// aucun ne les fait VIVRE — le badge n'avait pas une seule transition sous test.
//
// Ce que ce fichier garde n'est donc pas une règle métier, c'est un PARCOURS : chaque
// état du §4.3 et chaque entrée du canal d'activité du §7.13.5 sont réellement joués
// sur un badge réel. Toute la classe de défauts qui ne se voit ni à la compilation ni
// au démarrage — clé de style absente, gestionnaire qui déréférence, méthode qui se
// rappelle — tombe ici plutôt que chez l'utilisateur.
//
// Note sur la forme de l'échec : une récursion infinie ne se rattrape pas. En .NET,
// `StackOverflowException` termine le processus sans passer par un `catch`, donc ce
// test ne « rougirait » pas — il ferait tomber l'hôte xUnit tout entier. C'est une
// détection valable (la série échoue, bruyamment), et c'est la seule possible.
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Même collection que les autres fenêtres : une seule <see cref="Application"/>
/// par AppDomain, et xUnit paralléliserait les classes.</summary>
[Collection("WPF")]
public class BadgeStateSmokeTests
{
    private static void RunOnStaThread(Action action)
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

    /// <summary>Les vraies dépendances, aucune ressource lourde : le moteur n'est pas
    /// chargé, le micro n'est pas ouvert, rien n'est écrit sur disque.</summary>
    private static BadgeWindow NewBadge(out StateMachine state)
    {
        var log = TestLog.Create();
        var settings = new SettingsService(log);
        var devices = new AudioDeviceManager(log);
        var capture = new AudioCapture(log);
        state = new StateMachine(log);
        var engine = new SpeechEngine(log);
        var injector = new TextInjector(log);
        var history = new HistoryService(log, settings);
        var session = new TranscriptionSession(
            log, state, capture, devices, engine, settings, injector, history);
        return new BadgeWindow(log, settings, state, capture, session);
    }

    /// <summary>`OnStateChanged` marshale par `Dispatcher.BeginInvoke` : sans vidage de
    /// la file, le test observerait un badge qui n'a jamais rien traité.</summary>
    private static void Pump()
        => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

    private static void Go(StateMachine state, AppState to)
    {
        Assert.True(state.TryTransition(to, "test de fumée"), $"Transition refusée vers {to}.");
        Pump();
    }

    [Fact]
    public void LeBadgeTraverseTousSesEtatsSansSAbimer()
    {
        RunOnStaThread(() =>
        {
            var badge = NewBadge(out var state);

            // Trois cycles complets : une récursion tombe au premier, un état qui fuit
            // (minuterie laissée armée, largeur figée jamais relâchée) tombe au second.
            for (int i = 0; i < 3; i++)
            {
                Go(state, AppState.Idle);
                Go(state, AppState.Listening);
                Go(state, AppState.Speaking);
                Go(state, AppState.Processing);
                Go(state, AppState.Injecting);
            }

            // « * → Error » est toujours permis (§4.3) — y compris depuis Injecting.
            Go(state, AppState.Error);
            Go(state, AppState.Idle);

            state.Dispose();
            badge.Close();
        });
    }

    /// <summary>§7.13.5 : le canal d'activité vit HORS de la machine à états (pendant un
    /// appel réseau, elle est à `Idle`). Ses quatre entrées appellent le même
    /// `StopWaiting` que les transitions — c'est par là que le défaut se propageait.</summary>
    [Fact]
    public void LeCanalDActiviteSupporteSesQuatreEntrees()
    {
        RunOnStaThread(() =>
        {
            var badge = NewBadge(out var state);
            Go(state, AppState.Idle);

            badge.ShowActivity("Préparation…");
            Pump();
            badge.UpdateActivity("Exécution…");
            Pump();
            badge.ClearActivity();
            Pump();

            badge.FlashActivity("Aucun texte sélectionné");
            Pump();
            badge.ClearActivity();
            Pump();

            state.Dispose();
            badge.Close();
        });
    }

    /// <summary>§7.11.6 : le battement s'arme sur l'ATTENTE et se désarme en sortant.
    /// Il est posé par `SetAura` sans consulter <see cref="Glass.GlassEnvironment"/> —
    /// l'invariant est donc vrai que l'aura soit affichée ou non, sur n'importe quelle
    /// machine. C'est ce désarmement qui portait la récursion.</summary>
    [Fact]
    public void LeBattementDAttenteSArmeEnDecodageEtSeDesarmeApres()
    {
        RunOnStaThread(() =>
        {
            var badge = NewBadge(out var state);

            Go(state, AppState.Idle);
            Go(state, AppState.Listening);
            Assert.False(badge.Aura.IsPulsing, "À l'écoute, la machine n'attend pas : elle entend.");

            Go(state, AppState.Speaking);
            Assert.False(badge.Aura.IsPulsing, "Pendant la parole non plus.");

            Go(state, AppState.Processing);
            Assert.True(badge.Aura.IsPulsing, "Le décodage est l'attente type (§7.11.6).");

            Go(state, AppState.Injecting);
            Assert.False(badge.Aura.IsPulsing, "L'injection conclut : le battement s'arrête.");

            Go(state, AppState.Idle);
            Assert.False(badge.Aura.IsPulsing, "Et rien ne bat au repos (règle 12.4).");

            state.Dispose();
            badge.Close();
        });
    }

    /// <summary>§7.13.5, B7 — le minuteur du message bref (`_flashTimer`) était le seul
    /// des cinq à ne pas être arrêté dans `OnClosed`. Un badge fermé pendant qu'un refus
    /// s'affiche laissait donc une horloge armée, dont le `Tick` (`ClearActivity`)
    /// touchait une fenêtre morte. On crée le HWND sans afficher la fenêtre pour que
    /// `Close()` passe bien par `WmDestroy` → `OnClosed` (un `Close()` sur une fenêtre
    /// jamais réalisée ne le garantit pas).</summary>
    [Fact]
    public void FermerLeBadgeArreteLeMinuteurDuMessageBref()
    {
        RunOnStaThread(() =>
        {
            var badge = NewBadge(out var state);
            new WindowInteropHelper(badge).EnsureHandle();
            Go(state, AppState.Idle);

            badge.FlashActivity("Aucun texte sélectionné");   // arme _flashTimer (2,2 s)
            Assert.True(badge.IsFlashTimerRunning, "FlashActivity doit armer le minuteur.");

            badge.Close();
            Assert.False(badge.IsFlashTimerRunning,
                "OnClosed doit arrêter _flashTimer (B7, §7.13.5).");

            state.Dispose();
        });
    }

    /// <summary>§18.2, Annexe D 205 : la raison d'une transition vers Error est un diagnostic
    /// en français (« aucun micro », un nom de type d'exception). Le badge l'affichait telle
    /// quelle, donc en français sous une interface anglaise ; il montre le libellé du
    /// catalogue, la cause étant dite ailleurs dans la langue de l'écran.</summary>
    [Fact]
    public void En_erreur_le_badge_montre_le_catalogue_jamais_la_raison_de_transition()
    {
        RunOnStaThread(() =>
        {
            var badge = NewBadge(out var state);

            Assert.True(state.TryTransition(AppState.Error, "aucun micro"));
            Pump();
            Assert.Equal(Loc.T("Badge_Error"), badge.PartialRun.Text);

            state.Dispose();
            badge.Close();
        });
    }

    /// <summary>§18.3 (A02), Annexe D 205 : le badge naît avant le choix de la langue. Ses
    /// noms accessibles se réappliquent avec ses libellés ; sinon un lecteur d'écran les
    /// annoncerait dans la langue d'avant le choix.</summary>
    [Fact]
    public void Les_noms_accessibles_du_badge_suivent_la_langue_choisie_apres_sa_construction()
    {
        RunOnStaThread(() =>
        {
            var before = Loc.Culture;
            // `Loc.Apply` pose aussi les cultures PAR DÉFAUT du processus (§18.3).
            var uiDefault = CultureInfo.DefaultThreadCurrentUICulture;
            var formatsDefault = CultureInfo.DefaultThreadCurrentCulture;
            try
            {
                Loc.Apply("fr");
                var badge = NewBadge(out var state);

                Loc.Apply("en");
                badge.ApplyLabels();

                var english = CultureInfo.GetCultureInfo("en");
                Assert.Equal(Loc.TIn("A11y_Badge_RemoveImage", english), AutomationProperties.GetName(badge.RemoveButton));
                Assert.Equal(Loc.TIn("A11y_Badge_Thumbnail", english), AutomationProperties.GetName(badge.Thumb));
                Assert.Equal(Loc.TIn("Badge_Continue_Arreter_Infobulle", english), AutomationProperties.GetName(badge.StandbyClose));

                state.Dispose();
                badge.Close();
            }
            finally
            {
                Loc.Apply(before.TwoLetterISOLanguageName);
                CultureInfo.DefaultThreadCurrentUICulture = uiDefault;
                CultureInfo.DefaultThreadCurrentCulture = formatsDefault;
            }
        });
    }
}
