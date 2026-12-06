// App.xaml.cs — démarrage : instance unique (§2.5), journal, paramètres,
// machine à états, périphériques, icône de zone de notification (§11).
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;      // §7.13.9 : la vignette, décodée EN MÉMOIRE
using H.NotifyIcon;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Native;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI;
using VoxLocal.UI.Glass;   // §7.16.4 : WheelNotch, l'accumulation des crans

namespace VoxLocal;

// CA1001 (audit 29/07, H1 / lot L2) : un Application se libère à OnExit, pas via
// Dispose. Ses champs supprimables sont relâchés par TeardownOnce() (lot B/C3),
// appelé depuis OnExit/SessionEnding — implémenter IDisposable ajouterait un
// Dispose() que le framework n'appelle jamais. Faux positif structurel, justifié.
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "Champs libérés par TeardownOnce() à OnExit/SessionEnding (lot B) ; un Application ne se Dispose pas.")]
public partial class App : Application
{
    private Mutex? _singleInstanceMutex;

    /// <summary>§2.5 : ce que la surcharge de <see cref="Mutex"/> rend réellement, c'est
    /// <c>createdNew</c> — pas « nous détenons le mutex ». Les deux coïncident dans la
    /// branche prise (<c>initiallyOwned: true</c> + création ⇒ possession), mais l'ancien
    /// nom <c>_ownsMutex</c> désignait une propriété que le code ne lit jamais, et c'est
    /// lui qui a rendu crédible le soupçon de zombies d'Annexe D 134.</summary>
    private bool _createdMutex;

    /// <summary>C3 (audit 29/07) : le démontage ne doit courir qu'une fois. Trois portes y
    /// mènent — le menu Quitter (<see cref="ExitApplication"/>), la fin de session Windows
    /// (<c>SessionEnding</c>, qui précède <see cref="OnExit"/>) et <see cref="OnExit"/>
    /// lui-même en filet. Sans ce drapeau, une extinction de Windows disposerait tout deux
    /// fois (SessionEnding puis OnExit). Toutes ces portes courent sur le fil d'interface :
    /// un simple booléen suffit, aucune synchronisation.</summary>
    private bool _teardownDone;
    private Logger? _log;
    private SettingsService? _settings;
    private StateMachine? _state;
    private AudioDeviceManager? _devices;
    private AudioCapture? _capture;
    private SpeechEngine? _engine;
    private TextInjector? _injector;
    private HistoryService? _history;
    private TranscriptionSession? _session;
    private DictationBroker? _broker;
    private McpPipeServer? _pipeServer;
    private HotkeyManager? _hotkeys;
    private EscapeHook? _escapeHook;
    private WheelHook? _wheelHook;              // §7.16.4, lot 22
    private CtrlTapHook? _ctrlTapHook;          // §7.17.1 : double-appui sur Ctrl
    private PowerMonitor? _powerMonitor;

    /// <summary>Reste de molette du geste global et horodatage du dernier cran (§7.16.4) :
    /// un pavé tactile envoie des deltas partiels, et un reste périmé ne doit pas
    /// s'ajouter à une pichenette.</summary>
    private int _wheelRemainder;
    private int _wheelTick;
    private ModelDownloader? _downloader;
    private UpdateService? _updateService;
    private SoundService? _sounds;
    private TaskbarIcon? _tray;
    private BadgeWindow? _badge;
    private NoteBubbleManager? _bubbles;
    private CredentialStore? _credentials;
    private AiRewriteService? _aiRewrite;
    private SpeechService? _speech;          // §7.20 : la réponse lue à voix haute
    private AiPowerController? _aiPower;
    private ClaudeCodeAgent? _agent;
    private ActionService? _actions;
    private FavoritesService? _favorites;        // §7.17.2 : messages épinglés
    private FavoritesWindow? _favoritesWindow;
    private SettingsWindow? _settingsWindow;
    private UpdateWindow? _updateWindow;
    private string? _updateAvailableVersion;
    private bool _updatePromptShown;
    private bool _restartAfterUpdate;

    // §17.5 point 2 : la cause du refus de `RegisterHotKey` au démarrage, retenue pour
    // l'écran de conflit du parcours — null quand le raccourci a bien été pris.
    private string? _hotkeyConflictAtStartup;

    // §3.4 point 6 : le moteur ne se charge qu'APRÈS la bascule du modèle, et une seule
    // fois — le parcours peut le réclamer depuis le fil de l'installation comme depuis le
    // fil d'interface (fin du téléchargement, puis fermeture de la fenêtre).
    private int _engineLoadStarted;

    // §17.10 point 3 : le parcours de premier lancement, tant qu'il est ouvert. Non nul,
    // il capte les appuis de raccourci global : l'écran ③ les fait avancer, l'écran ④ en
    // fait une session d'essai, les autres les ignorent — aucun n'ouvre de dictée
    // ordinaire. Lu et écrit sur le fil d'interface uniquement.
    private OnboardingWindow? _onboarding;

    private MenuItem? _dictateMenuItem;

    // §12.5 (audit Astra, AST-13) : l'adresse du flux de mise à jour est désormais une
    // CONFIGURATION DE BUILD — métadonnées d'assembly posées par VoxLocal.csproj et
    // surchargeables par `-p:UpdateFeedUrl=… -p:UpdateChannel=…` (UpdateFeedResolver).
    // Ce qui suit n'est plus qu'un REPLI, pour un build qui n'aurait pas posé ses
    // métadonnées ; aucun secret n'y figure, jamais (§12.5 point 2).
    private const string FallbackUpdateFeedUrl = "https://github.com/MicheHak/vox2ai/releases/latest/download";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Mode utilitaire sans interface : VoxLocal.exe --transcribe entrée.wav sortie.txt
        // (§16.1 étape 4 : « décodage d'un WAV de test »). Contourne le mutex : opération batch.
        if (e.Args.Length >= 3 && e.Args[0] == "--transcribe")
        {
            RunHeadlessTranscribe(e.Args[1], e.Args[2]);
            return;
        }

        // Lot 20 : VoxLocal.exe --selftest-correction rapport.md — déroule la part de la
        // recette du §7.15.7 qui ne demande pas de micro (tests 1, 2 et 7). Contourne le
        // mutex comme --transcribe : il doit pouvoir tourner pendant que l'app est ouverte.
        if (e.Args.Length >= 2 && e.Args[0] == "--selftest-correction")
        {
            RunHeadlessCorrectionSelfTest(e.Args[1]);
            return;
        }

        // Lot 22 : VoxLocal.exe --selftest-puissance rapport.md — déroule les cinq crans
        // du §7.16 sur deux textes témoins et mesure latence, longueur et statuts. APPELS
        // RÉELS, facturés : jamais déclenché depuis l'interface (§7.16.10).
        if (e.Args.Length >= 2 && e.Args[0] == "--selftest-puissance")
        {
            RunHeadlessPowerSelfTest(e.Args[1]);
            return;
        }

        // §2.5 : instance unique — la seconde instance se termine silencieusement.
        // Les quatre modes ci-dessus (--transcribe, --selftest-*, et --mcp-stdio traité
        // dans Program.Main) passent DÉLIBÉRÉMENT avant ce garde : ils doivent pouvoir
        // tourner pendant que l'application est ouverte. C'est ce qui rend un
        // « plusieurs VoxLocal.exe » parfaitement normal (§2.5, Annexe D 134).
        _singleInstanceMutex = new Mutex(initiallyOwned: true, @"Local\VoxLocal.SingleInstance", out _createdMutex);
        if (!_createdMutex)
        {
            Shutdown(0);
            return;
        }

        _log = new Logger();
        _log.Info("— Démarrage de Vox2AI —");
        InstallExceptionHandlers();

        // §7.10 : langage visuel Liquid Glass. À poser AVANT toute fenêtre — les
        // jetons de couleur alimentent les styles par DynamicResource.
        UI.Glass.GlassTheme.Initialize();

        _settings = new SettingsService(_log);
        _settings.Load();

        // §18.3 : la langue de l'interface est posée UNE fois, ici, avant la
        // construction de la première fenêtre — il n'y a pas de rechargement à chaud,
        // un changement depuis les Paramètres annonce un redémarrage. `Load()` a déjà
        // borné la valeur (§10.1 point 3), une langue inconnue retomberait de toute
        // façon sur la culture neutre (le français).
        // `Resources` seul désignerait ici le ResourceDictionary d'Application : chemin complet.
        var language = VoxLocal.Resources.Loc.Apply(_settings.Current.Appearance.Language);
        _log.Info($"Langue de l'interface : {language.Name}");

        // §7.10.6 : le réglage utilisateur arbitre avec les réglages Windows. Posé
        // après le chargement des paramètres, il réémet les jetons de couleur.
        UI.Glass.GlassEnvironment.SetMode(
            UI.Glass.GlassEnvironment.ParseMode(_settings.Current.Appearance.GlassEffects));
        UI.Glass.GlassEnvironment.SetAura(_settings.Current.Appearance.Aura);   // §7.11
        UI.Glass.GlassEnvironment.SetTheme(                                     // §9.7
            UI.Glass.GlassEnvironment.ParseTheme(_settings.Current.Appearance.Theme));
        _log.Info($"Apparence : {UI.Glass.GlassEnvironment.Describe()}");

        _state = new StateMachine(_log);
        _devices = new AudioDeviceManager(_log);
        _capture = new AudioCapture(_log);
        _engine = new SpeechEngine(_log);
        _injector = new TextInjector(_log);
        _history = new HistoryService(_log, _settings);
        _session = new TranscriptionSession(_log, _state, _capture, _devices, _engine, _settings, _injector, _history);

        // Lot 14 : passerelle async au-dessus de la session pour les dictées
        // déclenchées par un agent MCP. Le serveur named pipe n'est démarré
        // qu'une fois le moteur chargé (voir plus bas, branche Loading → Idle).
        _broker = new DictationBroker(_session, Dispatcher, _log);

        CreateTrayIcon();
        _state.StateChanged += (_, args) =>
            Dispatcher.BeginInvoke(new Action(() =>
            {
                UpdateTrayForState(args.To);
                if (args.To == AppState.Idle) TryShowUpdatePrompt();
            }));

        // Lot 17 (§7.12) : retouche IA. Le magasin de clés et le service d'appel sont
        // créés même quand la fonctionnalité est désactivée — ils ne coûtent rien tant
        // qu'on ne les sollicite pas, et les Paramètres en ont besoin pour saisir la clé.
        _credentials = new CredentialStore(_log);
        // Plan 27 (§7.18.2) : le registre des prestataires. `anthropic` est posé d'office
        // par la façade — il EST le repli —, on n'enregistre donc ici que le second.
        // Le construire toujours ne coûte rien : il ne tient ni client HTTP ni clé tant
        // que `ai.provider` ne le désigne pas.
        _aiRewrite = new AiRewriteService(_log, _settings, _credentials,
            new IAiProvider[] { new OpenAiCompatProvider(_log, _settings, _credentials) });
        // §7.20 (lot 30) : la lecture de la réponse d'une question dictée. Construit
        // toujours, comme le prestataire compatible ci-dessus : il ne tient ni client HTTP
        // ni clé tant que `ShouldSpeak` ne l'autorise pas (§7.20.3).
        _speech = new SpeechService(_log, _settings, _credentials);
        // §7.16 : le cran de puissance, partagé par les bulles, le badge et les Paramètres.
        // Un seul porteur de la politique — deux anti-rebonds concurrents donneraient une
        // course à l'écriture de settings.json.
        _aiPower = new AiPowerController(_log, _settings, _aiRewrite);
        // §7.16.5 : la bulle de puissance est survolable, donc elle prend la molette à son
        // compte — il lui faut le contrôleur, sinon elle avalerait le geste sans rien régler.
        // §7.18.11 : les réglages en second, pour la marque du prestataire.
        PowerHudWindow.Attach(_aiPower, _settings);

        // Lot 20 (§7.15) : correction automatique des dictées. Attache APRÈS coup — la
        // session est construite plus haut, bien avant ce service (§7.15.6, piège 4).
        // Elle reste parfaitement fonctionnelle sans, et le réglage est à FALSE par
        // défaut : attacher ne déclenche rien.
        _session.AttachAiCorrector(_aiRewrite);

        // Lot 19 (§7.14, décision D1′) : actions déléguées au CLI Claude Code. Aucun
        // identifiant de service tiers côté VoxLocal (§10.5). Services créés même
        // désactivés — les Paramètres en ont besoin pour détecter Claude Code, lister
        // ses connecteurs et découvrir leurs outils.
        _agent = new ClaudeCodeAgent(_log);
        _actions = new ActionService(_log, _settings, _agent);

        // §7.17 : messages épinglés. Créé sans condition — le stock doit être lisible même
        // si le geste d'ouverture est décoché (l'entrée de menu reste, §7.17.5), et le
        // service ne coûte qu'une lecture de fichier au démarrage.
        _favorites = new FavoritesService(_log);

        // §7.9 : bulles de notes — remise du texte quand il n'a pas pu être inséré.
        _bubbles = new NoteBubbleManager(_log, _settings, _injector, _broker, _aiRewrite, _actions,
            _aiPower, _favorites);

        // Fin de session : bulle de note (§7.9.1) si le texte n'a pas trouvé de champ,
        // sinon avis (fenêtre perdue, presse-papiers occupé…) → notification.
        // §7.19.7 : la relance de la dictée continue se décide APRÈS la remise du texte —
        // ici, jamais dans OnSessionDelivered, qui a des sorties anticipées.
        _session.SessionEnded += result =>
            Dispatcher.BeginInvoke(new Action(() =>
            {
                OnSessionDelivered(result);
                ContinuousRearm(result);
            }));

        // §7.8 : retour sonore — début d'enregistrement et fin d'enregistrement
        // (arrêt, annulation ou timeout ; jamais sur les transitions internes).
        // C6 (§5.5.1/§7.8, Annexe D 149) : StateChanged est levé SOUS le verrou de
        // StateMachine, et TryTransition est parfois appelé depuis OnSamples sous
        // _vadGate (chaîne OnSamples → lock(_vadGate) → DrainClosedSegmentsLocked →
        // TryTransition). Un winmm synchrone ici retarderait le callback WASAPI
        // (DiscardOnBufferOverflow, mots perdus) : on marshale le retour sonore sur
        // le Dispatcher, comme SessionEnded ci-dessus. args est figé par transition,
        // sa capture dans la lambda différée est sûre.
        _sounds = new SoundService(_log, _settings);
        _state.StateChanged += (_, args) =>
            Dispatcher.BeginInvoke(new Action(() =>
            {
                // §7.19.2 (seconde révision de recette) : mode continu armé — des sons
                // PAR PHRASE : début à la parole détectée, fin à la clôture. Les
                // relances de veille (Idle → Listening) restent muettes ; l'armement
                // joue son son explicitement (ToggleContinuous), le désarmement retombe
                // sur le chemin normal car le drapeau est déjà baissé.
                if (_continuousArmed)
                {
                    if (args.From == AppState.Listening && args.To == AppState.Speaking)
                        _sounds!.PlayStart();
                    else if (args.From == AppState.Speaking &&
                             args.To is AppState.Processing or AppState.Idle or AppState.Error)
                        _sounds!.PlayEnd();
                }
                else if (args.From == AppState.Idle && args.To == AppState.Listening)
                    _sounds!.PlayStart();
                else if (args.From is AppState.Listening or AppState.Speaking &&
                         args.To is AppState.Processing or AppState.Idle or AppState.Error)
                    _sounds!.PlayEnd();

                // §7.20.5 : DEMI-DUPLEX — le micro s'ouvre, la voix se tait. Non
                // négociable : avec l'AGC ×15 (§5.3) et le VAD (§5.4), un haut-parleur qui
                // récite pendant que le micro est ouvert fait transcrire à VoxLocal sa
                // propre voix, et la session ne se termine JAMAIS puisque le silence de
                // 2 s n'arrive pas. Ici plutôt que dans un second abonnement : même
                // transition, même marshalage C6 (Annexe D 149), un seul BeginInvoke.
                if (args.To == AppState.Listening) _speech!.Suspend();
                else if (args.To == AppState.Idle) _speech!.Resume();
            }));

        // §7 : badge flottant — HWND créé tout de suite (styles étendus appliqués),
        // fenêtre montrée uniquement par les changements d'état
        _badge = new BadgeWindow(_log, _settings, _state, _capture, _session, _aiPower);
        new System.Windows.Interop.WindowInteropHelper(_badge).EnsureHandle();

        // §7.19.3 : la croix de la capsule de veille désarme la dictée continue —
        // même chemin que Ctrl + é (ToggleContinuous gère le désarmement, quel que
        // soit l'état de la phrase). Clic sur le thread UI, comme le raccourci.
        _badge.StandbyCloseRequested += () =>
        {
            if (_continuousArmed) ToggleContinuous();
        };

        // §7.14.6 : une action dure 10 à 40 s et le bandeau de la bulle ne suffit pas —
        // l'utilisateur regarde ailleurs. Le PREMIER libellé allume le badge, les suivants
        // ne font que le réétiqueter : `ShowActivity` rallumerait un badge que
        // l'utilisateur vient de voir s'éteindre.
        bool activityLit = false;
        _bubbles.ActivityChanged += label =>
        {
            if (label is null) { activityLit = false; _badge?.ClearActivity(); }
            else if (activityLit) _badge?.UpdateActivity(label);
            else { activityLit = true; _badge?.ShowActivity(label); }
        };

        // §6.2 : raccourci global sur fenêtre message-only, créée sur le thread UI
        _hotkeys = new HotkeyManager(_log);
        _hotkeys.HotkeyPressed += id =>
        {
            // §17.10 point 3 : pendant le parcours de premier lancement, l'appui appartient
            // au PARCOURS — il fait avancer l'écran ③ (§17.4, ③) ou ouvre la session
            // d'essai de l'écran ④ (§17.10 point 1), et il n'ouvre JAMAIS une dictée
            // ordinaire : l'écran ③ annonce « rien ne sera transcrit », il doit dire vrai.
            if (_onboarding is not null)
            {
                _onboarding.SignalPress(id);
                return;
            }

            if (id == HotkeyManager.DictationId) ToggleDictation();
            else if (id == HotkeyManager.SelectionRewriteId) StartSelectionRewrite();
            else if (id == HotkeyManager.ContinuousId) ToggleContinuous();
        };
        if (!_hotkeys.TryRegister(HotkeyManager.DictationId,
                _settings.Current.Hotkey.Modifiers, _settings.Current.Hotkey.VirtualKey, out var hotkeyError))
        {
            // §17.5 point 2 : pendant le parcours de premier lancement, l'écran de conflit
            // prend la place de l'écran ③ — ni notification, ni fenêtre de paramètres par
            // dessus l'accueil. La cause est retenue telle quelle pour cet écran.
            _hotkeyConflictAtStartup = hotkeyError;
            if (_settings.Current.Onboarding.Completed)
            {
                // §6.4 : au démarrage, notification + ouverture des paramètres
                ShowTrayNotification(hotkeyError!);
                OpenSettingsWindow();
            }
        }

        // §7.13 : second raccourci — retouche de la sélection. Désactivée par défaut,
        // et alors le raccourci n'est PAS enregistré du tout (§6.7) : la combinaison
        // reste disponible pour les autres applications.
        if (_settings.Current.SelectionRewrite.Enabled)
        {
            var selection = _settings.Current.SelectionRewrite.Hotkey;
            if (!_hotkeys.TryRegister(HotkeyManager.SelectionRewriteId,
                    selection.Modifiers, selection.VirtualKey, out var selectionError))
                ShowTrayNotification(Loc.F("App_Notif_RetoucheSelection_Format", selectionError));
        }

        // §7.19.2 : troisième raccourci — armement de la dictée continue (Ctrl + é).
        // Même règle qu'au §6.7 : réglage décoché ⇒ pas enregistré du tout, la
        // combinaison reste libre pour les autres applications.
        if (_settings.Current.Transcription.ContinuousEnabled)
        {
            var continuous = _settings.Current.Transcription.ContinuousHotkey;
            if (!_hotkeys.TryRegister(HotkeyManager.ContinuousId,
                    continuous.Modifiers, continuous.VirtualKey, out var continuousError))
                ShowTrayNotification(Loc.F("App_Notif_DicteeContinue_Format", continuousError));
        }

        // §7.13.9, étape 2 : l'écouteur de presse-papiers tourne EN FOND, et c'est lui seul
        // qui rend le zéro clic possible (décision gelée 6) — sans horodatage préalable,
        // toute image serait d'âge inconnu et réclamerait un clic. Il ne mémorise que le
        // couple (séquence, TickCount64) : jamais le contenu, jamais un format, jamais une
        // taille. Posé seulement si la fonctionnalité est réellement armée.
        ApplyClipboardWatch();

        _downloader = new ModelDownloader(_log);

        // §12.5 : service de mise à jour. La vérification effective n'a lieu qu'après le
        // chargement du modèle (voir StartModelLoad) et seulement si activée dans les réglages.
        _updateService = new UpdateService(
            _log!, UpdateFeedResolver.FromAssembly(typeof(App).Assembly, FallbackUpdateFeedUrl));
        _updateService.UpdateAvailable += version => Dispatcher.BeginInvoke(
            new Action(() => OnUpdateAvailable(version)));

        // §7.16.4 : Ctrl+Alt+molette PARTOUT. Contrairement au hook d'Échap, celui-ci vit
        // toute la session : le geste doit valoir à tout instant, pas seulement pendant une
        // dictée. Il ne consomme l'événement que si le réglage est actif ET la retouche IA
        // réellement utilisable chez un prestataire qui PORTE l'échelle de puissance
        // (§7.18.8) — sinon la molette repart intacte vers l'application dessous, et rien
        // n'est confisqué à personne (§7.12.1). La décision est une fonction PURE, testée.
        _wheelHook = new WheelHook(_log, _hotkeys.Handle,
            () => AiPowerController.WheelApplies(_settings!.Current, _aiRewrite?.CurrentProvider));
        _hotkeys.WheelNotched += OnGlobalWheelNotch;
        _wheelHook.Install();

        // §7.17.1 : double-appui sur Ctrl → palette des favoris. Comme le hook molette, il
        // vit toute la session ; contrairement à lui, il ne CONSOMME jamais rien — Ctrl
        // continue de partir intact vers l'application dessous, quoi qu'il arrive.
        _ctrlTapHook = new CtrlTapHook(_log, _hotkeys.Handle,
            () => _settings!.Current.Favorites.PaletteEnabled);
        _hotkeys.CtrlTapped += OpenFavoritesPalette;
        _ctrlTapHook.Install();

        // §6.6 : Échap annule la dictée — hook installé uniquement pendant la capture.
        // §7.19.2 : Échap jette la phrase ET désarme la dictée continue — fail-safe :
        // après Échap, plus rien n'écoute (l'annulation suffit à empêcher la relance).
        _escapeHook = new EscapeHook(_log, _hotkeys.Handle);
        _hotkeys.EscapePressed += (_, _) =>
        {
            // §7.20.8 : Échap arrête AUSSI la lecture à voix haute. En premier, et sans
            // condition : c'est le geste universel d'interruption de l'application, et
            // `Stop` ne fait rien quand rien ne joue. Sans lui, une réponse de trente
            // secondes partie sur un malentendu ne pouvait s'interrompre qu'en ouvrant
            // une dictée — subir n'est pas une commande.
            _speech!.Stop();
            _continuousArmed = false;
            _session!.Cancel();
        };
        _state.StateChanged += (_, args) => Dispatcher.BeginInvoke(new Action(() =>
        {
            // §7.19.3 : PAS de hook pendant la veille continue (Listening armé) — un
            // Échap de fermeture de menu, des heures après l'armement, désarmerait le
            // mode par accident. Il se pose au début de la phrase (Speaking).
            if (args.To == AppState.Speaking ||
                (args.To == AppState.Listening && !_continuousArmed))
                _escapeHook!.Install();
            // §7.20.8 : ne pas retirer le hook sous une lecture en cours — elle se
            // déroule à `Idle`, l'état même qui déposerait le hook.
            else if (!_speechSpeaking)
                _escapeHook!.Uninstall();
        }));

        // §7.20.8 : pendant qu'on parle — et seulement pendant — Échap est écouté et le
        // badge dit comment s'en servir. Deux surfaces, une seule source : l'événement du
        // service. Le badge est le bon endroit par la leçon 166 (Annexe D) : c'est là que
        // l'œil se trouve quand l'IA travaille. Badge désactivé ⇒ pas d'incrustation, mais
        // Échap fonctionne quand même — la commande ne dépend pas de son affichage.
        _speech!.SpeakingChanged += speaking => Dispatcher.BeginInvoke(new Action(() =>
        {
            _speechSpeaking = speaking;
            if (speaking)
            {
                _escapeHook!.Install();
                _badge?.ShowActivity(Loc.T("App_Badge_Lecture"));
            }
            else
            {
                _badge?.ClearActivity();
                // Le hook ne se retire QUE si aucune dictée ne le réclame par ailleurs.
                if (_state!.State == AppState.Idle) _escapeHook!.Uninstall();
            }
        }));

        // §7.19.6 : en dictée continue, la cible d'injection est la fenêtre au premier
        // plan au DÉBUT de la phrase — pas celle de l'armement. Mêmes règles qu'au
        // déclenchement manuel (§8.6, §7.9.2), appliquées sur le thread UI.
        _state.StateChanged += (_, args) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_continuousArmed) return;
            if (args.From != AppState.Listening || args.To != AppState.Speaking) return;
            var target = Win32.GetForegroundWindow();
            if (Win32.IsShellWindow(target)) target = IntPtr.Zero;
            var hasInput = _settings!.Current.Bubble.Enabled
                ? FocusProbe.HasTextInputAsync(target, _log!)
                : null;
            _session!.Retarget(target, hasInput);
        }));

        // §5.1.8 : reprise après veille — réénumération après 2 s
        _powerMonitor = new PowerMonitor(_log, _hotkeys.Handle);

        // §5.1.8 point 4 (correction v1.3, Annexe D 154) : la SUSPENSION annule la
        // dictée. Cancel, jamais RequestStop — en veille l'audio ne coule plus, donc
        // aucun délai de session ne peut expirer (ils se comptent en échantillons), et
        // décoder au réveil injecterait le fragment d'avant-veille dans la fenêtre au
        // premier plan à cet instant, pas dans la cible mémorisée (§8.6).
        _hotkeys.SystemSuspending += (_, _) =>
        {
            // §7.19.7 : au réveil de la machine, rien ne doit écouter sans un geste.
            if (_continuousArmed)
            {
                _continuousArmed = false;
                _log!.Info("Suspension du système — dictée continue désarmée (§7.19.7).");
            }
            if (_session is null || !_session.IsActive) return;
            _log!.Info("Suspension du système — dictée en cours ANNULÉE, audio jeté (§5.1.8).");
            _session.Cancel();
        };

        _hotkeys.SystemResumed += async (_, _) =>
        {
            // §5.1.8 point 5 : lambda `async void` — une exception y est NON rattrapable
            // et terminerait le processus. Invisible à un grep « async void », d'où ce
            // rappel sur place plutôt qu'en note de spec seule.
            try
            {
                _log!.Info("Reprise du système — réénumération des périphériques dans 2 s (§5.1.8).");
                await Task.Delay(2000);
                // La session d'avant-veille a normalement été annulée à la suspension.
                // Ce filet ne sert qu'aux cas où PBT_APMSUSPEND n'est pas venu (veille
                // hybride écourtée, arrêt brutal du canal) : on annule, on n'injecte pas.
                if (_session!.IsActive)
                {
                    _log.Info("Reprise : une dictée était encore active (suspension non notifiée) — annulation.");
                    _session.Cancel();
                }
                int count = _devices!.EnumerateCaptureDevices().Count;
                _log.Info($"Reprise : {count} périphérique(s) de capture actif(s).");
            }
            catch (Exception ex)
            {
                _log?.Error("Échec du traitement de la reprise après veille (§5.1.8)", ex);
            }
        };

        // Résolution du périphérique au démarrage (§5.1.3), journalisée
        var resolution = _devices.Resolve(_settings.Current.Audio);
        if (resolution.Kind == DeviceResolutionKind.ByNameIdUpdated)
            _settings.Save();
        if (resolution.UserNotice is not null)
            ShowTrayNotification(resolution.UserNotice);
        _log.Info($"Périphérique résolu : {resolution.Kind}" +
                  (resolution.Device is null ? "" : $" — {resolution.Device.FriendlyName}"));

        // §3.2, §3.4, §5.8 : le chargement — et, au premier lancement (installeur
        // léger), le téléchargement — du modèle est déclenché une fois la boucle de
        // messages démarrée, pour pouvoir afficher l'écran de téléchargement si besoin.
        // L'état reste Loading (icône bleue, raccourci inopérant) pendant l'opération.
        Dispatcher.BeginInvoke(new Action(EnsureModelThenLoad));
    }

    /// <summary>
    /// §17.8 : le branchement au démarrage. Le CHOIX appartient à une fonction pure
    /// (<see cref="OnboardingFlow.StartupRoute"/>) ; il ne reste ici que l'obéissance.
    /// Trois issues, et les deux écrans ne se fondent jamais : le parcours de premier
    /// lancement est un accueil, l'écran de téléchargement est une réparation.
    /// L'état reste <c>Loading</c> pendant toute l'opération, comme avant (§4.3).
    /// </summary>
    private void EnsureModelThenLoad()
    {
        // §3.2 : migrer le modèle hors de la racine Velopack si nécessaire (auto-update).
        SpeechEngine.MigrateLegacyModelIfNeeded(_log);

        // §3.5 : la présence du modèle est CONSTATÉE ici, une fois, et donnée à la
        // fonction pure — qui ne touche ni au disque ni aux réglages.
        bool modelPresent = SpeechEngine.Validate().IsValid;

        switch (OnboardingFlow.StartupRoute(_settings!.Current.Onboarding, modelPresent))
        {
            case StartupRouteKind.Onboarding:
                StartOnboarding(modelPresent);
                break;

            case StartupRouteKind.Download:
                RepairMissingModel();
                break;

            default:
                StartModelLoad();
                break;
        }
    }

    /// <summary>
    /// §17.8 deuxième point : le modèle est absent alors que le parcours est terminé
    /// (dossier supprimé, installation corrompue). Le chemin actuel, <b>inchangé</b> :
    /// une barre de progression, pas sept écrans devant quelqu'un qui utilise
    /// l'application depuis six mois.
    /// </summary>
    private void RepairMissingModel()
    {
        _log!.Info("Modèle absent alors que le parcours est terminé — écran de téléchargement, réparation (§17.8).");
        var window = new ModelDownloadWindow(_log!, _downloader!);
        window.ShowDialog();

        if (window.Succeeded)
        {
            StartModelLoad();
        }
        else
        {
            // §13 : l'utilisateur a fermé ou annulé sans installer le modèle.
            // L'application reste ouverte ; le modèle reste retéléchargeable depuis
            // les Paramètres (§9.3).
            _state!.TryTransition(AppState.Error, "modèle non installé");
            ShowTrayNotification(Loc.T("App_Notif_ModeleNonTelecharge"));
        }
    }

    /// <summary>
    /// §17.8 premier point : le premier lancement ouvre le parcours d'accueil, qui pilote
    /// lui-même le téléchargement (§17.4, ①). Cette méthode ne DÉCIDE de rien — elle
    /// câble les collaborateurs de la fenêtre, chacun testé de son côté, et laisse le
    /// parcours se dérouler pendant que l'état reste <c>Loading</c>.
    /// </summary>
    private void StartOnboarding(bool modelPresent)
    {
        int step = _settings!.Current.Onboarding.Step;
        _log!.Info($"Premier lancement — parcours d'accueil, reprise à l'étape {step} " +
                   $"(§17.7) ; modèle déjà présent : {modelPresent}.");

        // ⟳ L'installation du modèle (§3.4), observée par l'écran d'attente CONDITIONNEL :
        // elle part à la sortie de l'écran ① et court derrière les écrans suivants (§17.4).
        var download = new OnboardingDownload(
            _log,
            (phase, percent, token) => _downloader!.DownloadAndInstallAsync(phase, percent, token),
            modelPresent);

        // §3.4 point 6 : le moteur ne se charge qu'une fois la bascule faite. Modèle déjà
        // là, on charge tout de suite — l'écran ④ a besoin d'un moteur prêt pour démontrer
        // une vraie dictée (§17.4, ④) ; sinon, à la fin réussie de l'installation.
        if (modelPresent) StartEngineLoad();
        else download.Finished += (_, _) => { if (download.ModelReady) StartEngineLoad(); };

        // ② Le micro de l'écran ② (§17.4, ②) : de la transmission vers les briques
        // existantes. Il est jeté avec le parcours — ses deux abonnements COM/audio ne
        // doivent pas survivre à la fenêtre (§17.10 point 5).
        using var mics = new OnboardingMicDevice(_devices!, _capture!, _log);

        var onboardingWindow = new OnboardingWindow(step)
        {
            // Les trois sauts conditionnels du §17.3 partent de l'état constaté, jamais
            // deviné : modèle prêt, raccourci refusé au démarrage, IA déjà configurée.
            State = new OnboardingState(modelPresent,
                                       _hotkeyConflictAtStartup is not null,
                                       _settings.Current.Ai.Enabled),
            DictateHotkeyLabel = _settings.Current.Hotkey.Display,
            RewriteHotkeyLabel = _settings.Current.SelectionRewrite.Hotkey.Display,

            // §17.10 point 16 : la mention de l'écran ⑥ décrit ce qui EST, pas ce que la
            // maquette supposait — la palette de favoris est active par défaut (§7.17.1).
            ContinuousDictationActive = _settings.Current.Transcription.ContinuousEnabled,
            FavoritesPaletteActive = _settings.Current.Favorites.PaletteEnabled,
            // §17.4 ② : l'exacte surface dont l'écran ② a besoin du micro, servie par les
            // vraies briques (§5.1.2, §5.2) — aucun chemin audio neuf (§17.10 points 5, 7).
            MicDevice = mics,
            Welcome = new OnboardingWelcome(_settings, _log,
                                            ApplyLanguage,
                                            () => download.Start()),
            Mic = new OnboardingMic(_settings, _log,
                                        () => System.Diagnostics.Process.Start(MicCheck.PrivacySettings())),
            Hotkey = new OnboardingHotkey(_settings, _log, TryRegisterHotkey,
                                          _hotkeyConflictAtStartup),
            Download = download,
            Trial = new OnboardingTrial(_log, _session!),
            // §17.10 point 8 : une clé retenue arme AUSSI le geste « Retoucher » — et son
            // raccourci part vraiment, sinon l'écran ⑥ ne l'enseignera pas.
            Ai = new OnboardingAi(_settings, _credentials!, _log, EnableSelectionRewrite),
            Finish = new OnboardingFinish(_settings, _log),
            OnScreenChanged = PersistOnboardingStep,

            // §17.10 point 1 : la session d'essai de l'écran ④ — sans cible, sans sonde de
            // focus, sans repli presse-papiers. §17.10 point 7 : et elle se termine par son
            // orchestrateur quand on quitte l'écran, jamais en coupant sa capture.
            ToggleTrial = ToggleTrialDictation,
            EndRunningTrial = EndTrialDictation,
        };

        // §17.10 point 3 : à partir d'ici, les appuis de raccourci global appartiennent au
        // parcours. Posé AVANT le premier affichage : l'écran de reprise peut être le ③.
        _onboarding = onboardingWindow;

        // §17.10 point 12 : l'écran ④ distingue le chargement du moteur de l'écoute réelle.
        // Les deux lui sont POUSSÉS — il ne va rien constater lui-même.
        onboardingWindow.SignalEngine(_engine!.IsLoaded);
        void TrackState(object? _, AppStateChangedEventArgs args)
            => Dispatcher.BeginInvoke(new Action(() =>
            {
                onboardingWindow.SignalEngine(_engine!.IsLoaded);
                onboardingWindow.SignalSession(args.To is AppState.Listening or AppState.Speaking);
            }));
        _state!.StateChanged += TrackState;

        try
        {
            // La coquille s'affiche dès sa construction, quand rien n'est encore câblé
            // (§17.1) : on la repeint UNE fois les collaborateurs posés, sans quoi un écran
            // de reprise ② n'ouvrirait aucune capture et un écran ⑥ ne saurait pas quels
            // gestes citer.
            // §17.10 point 13 : la reprise RÉÉVALUE les écrans conditionnels — le conflit
            // de raccourci à la place de l'écran ③, l'attente à la place de l'écran ④ —,
            // exactement comme `NextStep` l'aurait fait si l'on y était arrivé par le
            // parcours normal. Ils ne sont jamais persistés (§17.7) : ils se déduisent.
            onboardingWindow.ShowScreen(OnboardingFlow.Resume(step, onboardingWindow.State));

            // §17.10 point 13 : reprendre à l'écran ② ou ③, c'est ne jamais revisiter
            // l'écran ①, donc ne jamais déclencher le départ du téléchargement. On le
            // reconstruit ici, après l'affichage — les prérequis de l'étape reprise, pas
            // ceux du premier écran.
            RebuildPrerequisites(onboardingWindow, download);

            onboardingWindow.ShowDialog();
        }
        finally
        {
            _state.StateChanged -= TrackState;
            _onboarding = null;
        }

        // §17.10 point 10 : la fermeture n'annule la tentative que si c'est un ABANDON.
        // Une fin volontaire — écran ⑦ validé, ou « Passer » — la laisse courir : sans
        // modèle, l'application ne transcrit rien, et le §17.6 dit expressément que
        // « Passer » n'annule pas le téléchargement.
        if (!_settings.Current.Onboarding.Completed)
        {
            _log.Info("Parcours abandonné avant la fin — la tentative d'installation est annulée (§5.3 du plan 31).");
            download.Cancel();
            download.Dispose();
        }
        else if (download.State == DownloadState.IsRunning)
        {
            // Elle court encore : on ne la jette pas, on attend sa fin. L'application reste
            // `Loading` jusque-là, comme pendant tout le parcours (§4.3), et le jeton
            // d'annulation vit jusqu'à la fin du processus — l'annuler ici serait
            // exactement l'erreur que ce correctif ferme.
            _log.Info("Parcours terminé, installation encore en cours — elle continue (§17.6).");
            download.Finished += (_, _) => Dispatcher.BeginInvoke(new Action(ConcludeInstallation));
            return;
        }

        download.Dispose();
        ConcludeInstallation();
    }

    /// <summary>
    /// La suite du parcours, une fois l'installation du modèle sortie de scène (§17.8) :
    /// le moteur se charge s'il y a de quoi, sinon l'application le dit et reste ouverte.
    /// Appelée depuis le fil d'interface — directement, ou par la fin d'une installation
    /// que la fin volontaire du parcours a laissée courir (§17.10 point 10).
    /// </summary>
    private void ConcludeInstallation()
    {
        if (SpeechEngine.Validate().IsValid)
        {
            StartEngineLoad();
            return;
        }

        // §17.6 : « Passer » n'annule pas le téléchargement, mais rien ne garantit qu'il
        // ait abouti. Même issue qu'au chemin de réparation : l'application reste ouverte,
        // le modèle reste retéléchargeable depuis les Paramètres (§9.3).
        _state!.TryTransition(AppState.Error, "modèle non installé");
        ShowTrayNotification(Loc.T("App_Notif_ModeleNonTelecharge"));
    }

    /// <summary>
    /// §17.10 point 13 : les prérequis de l'étape REPRISE. L'écran ① est le seul à lancer
    /// le téléchargement (§17.4, ①) ; reprendre à l'écran ② ou plus loin ne le revisite
    /// jamais, et sans ce raccord l'installation resterait à « pas démarré » indéfiniment
    /// — l'écran d'attente montrerait une progression qui n'existe pas.
    ///
    /// <para>Le départ reste gardé par <see cref="OnboardingWelcome.Quitter"/> (« exactement
    /// une fois ») et par <see cref="OnboardingDownload.Demarrer"/> : on ne contourne ni le
    /// compteur, ni le verrou `install.lock` (§3.4 point 7).</para>
    /// </summary>
    private void RebuildPrerequisites(OnboardingWindow window, OnboardingDownload download)
    {
        if (!OnboardingFlow.PendingDownloadStart(
                window.CurrentScreen,
                download.ModelReady,
                download.State != DownloadState.NotStarted))
            return;

        _log!.Info($"Parcours repris à l'écran {window.CurrentScreen} : le téléchargement du "
                  + "modèle n'avait jamais démarré — départ maintenant (§17.10 point 13).");
        window.Welcome?.Leave();
    }

    /// <summary>
    /// §17.10 point 1 : la bascule de la session d'ESSAI de l'écran ④. Toute la différence
    /// avec <see cref="ToggleDictation"/> tient dans les arguments : <b>aucune fenêtre
    /// cible</b>, <b>aucune sonde <c>FocusProbe</c></b> (§7.9) et <b>aucun repli
    /// presse-papiers</b> — le texte ne quitte pas le processus, l'écran l'affiche
    /// lui-même (§17.9 point 4). L'historique (§10.2), lui, reste servi : une dictée
    /// réussie n'est pas jetée parce qu'elle a servi de démonstration.
    ///
    /// <para>Rend le message à afficher SUR l'écran quand la session n'a pas pu démarrer,
    /// <c>null</c> sinon : pendant le parcours, un refus ne part pas en notification de la
    /// zone de notification, qui passerait derrière la fenêtre d'accueil.</para>
    /// </summary>
    /// <summary>
    /// §17.10 point 8 : enregistre le raccourci de retouche de sélection (§7.13) au moment
    /// où une clé vient d'être retenue à l'écran ⑤. Rend <c>false</c> si Windows refuse la
    /// combinaison — l'écran ⑥ retirera alors la ligne « Retoucher » plutôt que d'enseigner
    /// un geste qui ne produit rien.
    ///
    /// <para>Au démarrage, ce raccourci n'est pas enregistré quand le réglage est faux
    /// (§6.7) : la combinaison reste libre pour les autres applications. Il l'est ici
    /// parce que le réglage vient, à l'instant, de passer à vrai.</para>
    /// </summary>
    private bool EnableSelectionRewrite()
    {
        var selection = _settings!.Current.SelectionRewrite.Hotkey;
        if (_hotkeys!.TryRegister(HotkeyManager.SelectionRewriteId,
                                  selection.Modifiers, selection.VirtualKey, out var error))
            return true;

        _log!.Warn("Parcours, écran ⑤ : raccourci de retouche refusé par Windows — "
                   + error + " (§6.2, §17.10).");
        return false;
    }

    private string? ToggleTrialDictation() => DictationTrial().Toggle(_state!.State);

    /// <summary>
    /// §17.10 point 7 : termine une dictée d'essai encore vivante quand l'écran ④ est
    /// quitté — par l'ORCHESTRATEUR, et par une annulation : l'utilisateur passe à la
    /// suite, il n'attend pas le texte.
    /// </summary>
    private void EndTrialDictation()
        => DictationTrial().EndIfAlive(_session?.IsActive == true);

    /// <summary>
    /// Le raccordement de la dictée d'essai à la vraie session (§17.10 point 1). Les trois
    /// délégués sont de la transmission pure : ce qui DÉCIDE, et surtout les ARGUMENTS
    /// passés à <c>TryStart</c>, vivent dans <see cref="OnboardingDictation"/>, où ils sont
    /// éprouvés sans micro ni moteur.
    /// </summary>
    private OnboardingDictation DictationTrial() => new(
        _log!,
        (TrialArguments arguments, out string? error) => _session!.TryStart(
            arguments.Target,
            arguments.ClipboardFallback,
            out error,
            targetHasTextInput: arguments.FocusProbing ? FocusProbe.HasTextInputAsync(arguments.Target, _log!) : null),
        () => _session!.RequestStop(),
        () => _session!.Cancel(null));

    /// <summary>§17.7 : <c>step</c> est écrit à chaque changement d'écran — tuer
    /// l'application au troisième écran ne renvoie pas au premier. Une écriture ratée est
    /// journalisée et rien d'autre : elle ne coûte qu'une reprise plus en amont, là où
    /// <c>completed</c>, lui, ne s'écrit jamais sans un <c>PersistResult</c> réussi
    /// (§9.7, écran ⑦).</summary>
    private void PersistOnboardingStep(OnboardingScreen screen)
    {
        _settings!.Current.Onboarding.Step = OnboardingFlow.StepToPersist(screen);
        var write = _settings.Save();
        if (!write.Succeeded)
            _log!.Info("Parcours : étape non retenue — " + PersistResult.Describe(write.Issue) + " (§17.7).");
    }

    /// <summary>§17.4, ③ : l'essai d'enregistrement d'un raccourci de dictée, tel que
    /// l'écran ③ le demande. Le jugement est chez <see cref="OnboardingHotkey"/> ; ici,
    /// seulement l'appel système (§6.2).</summary>
    private bool TryRegisterHotkey(uint modifiers, uint virtualKey, out string? error)
        => _hotkeys!.TryRegister(HotkeyManager.DictationId, modifiers, virtualKey, out error);

    /// <summary>§3.4 point 6 : le chargement du moteur, une seule fois. Le parcours peut
    /// le réclamer depuis le fil de l'installation (fin du téléchargement) puis depuis le
    /// fil d'interface (fermeture de la fenêtre) : deux chargements concurrents sur une
    /// instance sherpa-onnx ne se font jamais (§5.8).</summary>
    private void StartEngineLoad()
    {
        if (Interlocked.Exchange(ref _engineLoadStarted, 1) != 0) return;
        StartModelLoad();
    }

    /// <summary>§5.8 : chargement du modèle sur un thread d'arrière-plan, une seule fois.</summary>
    private void StartModelLoad()
    {
        Task.Run(() =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool ok = _engine!.Load(_settings!.Current);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (ok)
                {
                    _state!.TryTransition(AppState.Idle, $"modèle chargé en {sw.Elapsed.TotalSeconds:F1} s");
                    // Lot 14 : le serveur MCP n'est utile qu'une fois le moteur prêt
                    // (une dictée sans moteur échouerait). Un échec de démarrage du
                    // pipe ne doit jamais empêcher l'app de fonctionner (§13).
                    try
                    {
                        _pipeServer = new McpPipeServer(_broker!, _log!);
                        _pipeServer.DictationFailed += error =>
                            Dispatcher.BeginInvoke(() => ShowTrayNotification(error));
                        _pipeServer.Start();
                    }
                    catch (Exception ex)
                    {
                        _log!.Error("Démarrage du serveur MCP impossible — dictée manuelle intacte", ex);
                    }

                    // §12.5 : vérification des mises à jour en arrière-plan, une fois le
                    // moteur prêt, si l'utilisateur ne l'a pas désactivée dans les réglages.
                    // §17.10 point 2 : et seulement si le parcours de premier lancement est
                    // TERMINÉ — le moteur se charge pendant les écrans, et `checkForUpdates`
                    // vaut vrai sur une installation neuve : sans cette garde, un accueil qui
                    // annonce que tout reste hors ligne contacte le service de mise à jour
                    // (§17.9 point 1). La décision est une fonction pure, testée.
                    if (OnboardingFlow.UpdateCheckAllowed(
                            _settings!.Current.Behavior.CheckForUpdates, _settings.Current.Onboarding))
                        _ = _updateService!.CheckForUpdateAsync();
                }
                else
                {
                    // §4.3 Loading → Error, §3.5 : l'écran dit quoi faire, le journal
                    // a déjà nommé les fichiers manquants
                    _state!.TryTransition(AppState.Error, "modèle absent ou invalide");
                    ShowTrayNotification(_engine.LoadFailureMessage ?? Loc.T("App_Notif_ModeleIntrouvable"));
                }
            }));
        });
    }

    /// <summary>Transcrit un WAV vers un fichier texte puis quitte. Aucune fenêtre, aucune icône.</summary>
    private void RunHeadlessTranscribe(string wavPath, string outputPath)
    {
        Logger? log = null;
        try
        {
            log = new Logger();
            var settings = Settings.CreateDefault();
            settings.Transcription.LowMemoryMode = true;   // une seule instance suffit ici
            using var engine = new SpeechEngine(log);
            if (!engine.Load(settings))
            {
                File.WriteAllText(outputPath, "ERREUR: " + (engine.LoadFailureMessage ?? "chargement impossible"));
                Shutdown(2);
                return;
            }
            var text = engine.TranscribeWavFile(wavPath);
            File.WriteAllText(outputPath, text);
            Shutdown(0);
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(outputPath, "ERREUR: " + ex.Message); } catch { }
            Shutdown(1);
        }
        finally
        {
            log?.Dispose();
        }
    }

    /// <summary>
    /// Lot 20 (§7.15.7) — auto-test de la correction IA, sans micro ni moteur : seuls le
    /// service de retouche, les réglages et la clé sont construits. Aucune fenêtre, aucun
    /// chargement de modèle, donc quelques secondes au lieu de quelques dizaines.
    /// </summary>
    private void RunHeadlessCorrectionSelfTest(string reportPath)
    {
        Logger? log = null;
        try
        {
            log = new Logger();
            var settings = new SettingsService(log);
            settings.Load();
            var credentials = new CredentialStore(log);
            // §7.18.2 : même registre qu'au démarrage normal — un auto-test qui câblerait
            // Anthropic malgré `ai.provider` mesurerait autre chose que l'installation.
            var service = new AiRewriteService(log, settings, credentials,
                new IAiProvider[] { new OpenAiCompatProvider(log, settings, credentials) });
            Shutdown(CorrectionSelfTest.Run(service, settings, credentials, reportPath));
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(reportPath, "ERREUR: " + ex.Message); } catch { }
            Shutdown(1);
        }
        finally
        {
            log?.Dispose();
        }
    }

    /// <summary>
    /// Lot 22 (§7.16.10) — mesure des cinq crans de puissance. Même forme que l'auto-test
    /// du lot 20 : ni micro, ni moteur, ni fenêtre. Contrairement à lui, il déplace le
    /// cran EN MÉMOIRE puis le restaure : rien n'est enregistré.
    /// </summary>
    private void RunHeadlessPowerSelfTest(string reportPath)
    {
        Logger? log = null;
        try
        {
            log = new Logger();
            var settings = new SettingsService(log);
            settings.Load();
            var credentials = new CredentialStore(log);
            // §7.18.2 : même registre qu'au démarrage normal — un auto-test qui câblerait
            // Anthropic malgré `ai.provider` mesurerait autre chose que l'installation.
            var service = new AiRewriteService(log, settings, credentials,
                new IAiProvider[] { new OpenAiCompatProvider(log, settings, credentials) });
            Shutdown(PowerSelfTest.Run(service, settings, credentials, reportPath));
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(reportPath, "ERREUR: " + ex.Message); } catch { }
            Shutdown(1);
        }
        finally
        {
            log?.Dispose();
        }
    }

    /// <summary>§13 : ne jamais planter — journaliser et tenter de poursuivre.</summary>
    private void InstallExceptionHandlers()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            _log?.Error("Exception non gérée (AppDomain)", args.ExceptionObject as Exception);
            // §10.3 : le journal écrit sur un thread de FOND. Si le processus s'arrête,
            // la ligne qu'on vient de mettre en file n'atteint jamais le disque — et un
            // plantage devient indiscernable d'une disparition silencieuse. `Dispose`
            // vide la file et attend l'écrivain : c'est la seule chance de savoir.
            if (args.IsTerminating) { _log?.Dispose(); _log = null; }
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _log?.Error("Exception non observée (Task)", args.Exception);
            args.SetObserved();
        };

        DispatcherUnhandledException += (_, args) =>
        {
            _log?.Error("Exception non gérée (Dispatcher)", args.Exception);
            args.Handled = true;
            _state?.TryTransition(AppState.Error, args.Exception.GetType().Name);
        };

        // §10.3 — TOUTE sortie doit laisser une ligne, et c'est ce qui rend l'ABSENCE de
        // ligne informative. Sans cette garantie, « l'application a disparu sans trace »
        // ne distingue pas un « Quitter » d'un plantage ni d'un processus tué : c'est
        // exactement là que l'enquête du 29/07 s'est arrêtée, faute de pouvoir trancher.
        //
        // Table de décision, une fois les quatre chemins couverts :
        //   « (menu Quitter) »            → l'utilisateur a quitté proprement
        //   « (fin de session Windows) »  → arrêt ou fermeture de session
        //   « (sortie par OnExit…) »      → arrêt déclenché ailleurs dans l'application
        //   « Exception non gérée … »     → plantage, avec sa pile
        //   ligne de démarrage SEULE      → TerminateProcess : Gestionnaire des tâches,
        //                                   `Stop-Process -Force`, ou un tiers. Aucun
        //                                   code géré ne s'exécute dans ce cas — c'est la
        //                                   seule hypothèse qui reste, et elle devient
        //                                   une CONCLUSION au lieu d'une supposition.
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            _log?.Info("— Arrêt de Vox2AI — (sortie du processus)");
            _log?.Dispose();
            _log = null;
        };

        SessionEnding += (_, args) =>
        {
            _log?.Info($"— Arrêt de Vox2AI — (fin de session Windows : {args.ReasonSessionEnding})");
            // C3 (audit 29/07) : `ShutdownMode="OnExplicitShutdown"` ne déclenche pas
            // `ExitApplication` sur un arrêt de Windows. On rejoue donc le démontage ici, avant
            // qu'`OnExit` ne suive — sinon cran de puissance et MAJ Velopack seraient perdus.
            TeardownOnce();
        };
    }

    /// <summary>
    /// §7.16.4 — un cran de Ctrl+Alt+molette, capté n'importe où sur le bureau. Le hook
    /// n'a fait que poster le delta : c'est ici, sur le fil d'interface, que tout le reste
    /// se passe.
    ///
    /// Même accumulation que dans les fenêtres (<see cref="WheelNotch"/>) : elle n'est pas
    /// dupliquée pour le plaisir, un pavé tactile de précision envoie des deltas partiels
    /// et une traîne d'inertie qui, prise au signe, traverserait les cinq crans d'un geste.
    /// L'horodatage vient d'<c>Environment.TickCount</c> et non de l'événement : un message
    /// posté n'en porte pas.
    /// </summary>
    private void OnGlobalWheelNotch(int delta)
    {
        if (_aiPower is null || !_aiPower.IsAvailable) return;

        var now = Environment.TickCount;
        var resume = unchecked(now - _wheelTick) > 500;
        _wheelTick = now;
        var (notches, remainder) = WheelNotch.Accumulate(_wheelRemainder, delta, resume);
        _wheelRemainder = remainder;
        if (notches == 0) return;

        if (!_aiPower.TryStep(notches, "molette globale", out var rung)) return;   // butée
        PowerHudWindow.Display(rung);
    }

    private void CreateTrayIcon()
    {
        _tray = new TaskbarIcon
        {
            ToolTipText = Loc.T("App_Tray_Demarrage"),
            ContextMenu = BuildTrayMenu(),
            Icon = TrayIconFactory.For(AppState.Loading),
        };
        // §11.2 : double-clic sur l'icône = déclencher une dictée
        _tray.TrayMouseDoubleClick += (_, _) => ToggleDictationDeferred();
        _tray.ForceCreate(enablesEfficiencyMode: false);
    }

    /// <summary>
    /// §18.3, révision du 14/09/2026 (constat A02) : le menu de la zone de notification est
    /// construit AVANT le parcours de premier lancement, donc avant que la langue ne soit
    /// choisie. Ses en-têtes étaient résolus une fois pour toutes et restaient français
    /// sous une interface passée en anglais. Il se RECONSTRUIT donc quand l'écran ①
    /// tranche — ce n'est pas un rechargement à chaud général, c'est une surface nommée.
    /// </summary>
    private ContextMenu BuildTrayMenu()
    {
        var menu = new ContextMenu();

        menu.Items.Add(new MenuItem { Header = Loc.T("Parcours_Bandeau_Produit"), IsEnabled = false, FontWeight = FontWeights.SemiBold });
        menu.Items.Add(new Separator());

        _dictateMenuItem = new MenuItem
        {
            Header = Loc.T("App_Menu_Dicter"),
            InputGestureText = _settings!.Current.Hotkey.Display,
        };
        _dictateMenuItem.Click += (_, _) => ToggleDictationDeferred();
        menu.Items.Add(_dictateMenuItem);
        menu.Items.Add(new Separator());

        var history = new MenuItem { Header = Loc.T("App_Menu_Historique") };
        history.Items.Add(new MenuItem { Header = Loc.T("App_Menu_Vide"), IsEnabled = false });
        history.SubmenuOpened += (_, _) => PopulateHistoryMenu(history);
        menu.Items.Add(history);

        // §7.17.5 : la palette au menu, et pas seulement au geste. Le double-appui peut
        // être décoché ; la fonction, elle, doit rester atteignable — et c'est aussi ce
        // qui la fait DÉCOUVRIR.
        var favorites = new MenuItem
        {
            Header = Loc.T("App_Menu_Favoris"),
            InputGestureText = "Ctrl Ctrl",
        };
        favorites.Click += (_, _) => OpenFavoritesPaletteDeferred();
        menu.Items.Add(favorites);

        var settingsItem = new MenuItem { Header = Loc.T("App_Menu_Parametres") };
        settingsItem.Click += (_, _) => OpenSettingsWindow();
        menu.Items.Add(settingsItem);
        menu.Items.Add(new Separator());

        var about = new MenuItem { Header = Loc.T("App_Menu_APropos") };
        about.Click += (_, _) => MessageBox.Show(
            Loc.T("App_APropos_Corps"),
            Loc.T("App_APropos_Titre"), MessageBoxButton.OK, MessageBoxImage.Information);
        menu.Items.Add(about);

        var quit = new MenuItem { Header = Loc.T("App_Menu_Quitter") };
        quit.Click += (_, _) => ExitApplication();
        menu.Items.Add(quit);

        return menu;
    }

    /// <summary>
    /// §17.4 ①, §18.3 : la langue vient d'être retenue à l'écran ①. Les surfaces déjà
    /// CONSTRUITES — le menu de la zone de notification et les libellés du badge — sont
    /// réactualisées ; tout le reste est construit après, et lira la nouvelle culture de
    /// lui-même. L'infobulle de l'icône, elle, se réécrit à chaque changement d'état.
    /// </summary>
    private void ApplyLanguage(string language)
    {
        Loc.Apply(language);

        if (_tray is not null)
        {
            _tray.ContextMenu = BuildTrayMenu();
            _tray.ToolTipText = Loc.T("App_Tray_Chargement");
        }

        _badge?.ApplyLabels();
    }

    /// <summary>§7.19.2 — la dictée continue est armée : chaque fin de session non
    /// annulée relance une veille (ContinuousRearm) ; Ctrl + é et Échap désarment.
    /// Lu et écrit sur le thread UI uniquement.</summary>
    private bool _continuousArmed;

    /// <summary>§7.20.8 — une lecture à voix haute est en cours. Sert à ne pas retirer le
    /// hook Échap sous elle : la lecture se déroule à `Idle`, l'état qui le déposerait.
    /// Lu et écrit sur le thread UI uniquement.</summary>
    private bool _speechSpeaking;

    /// <summary>
    /// Bascule dictée (§6.1) : premier appui = démarrer, second = arrêter et
    /// transcrire — le raccourci de dictée garde partout son sens historique
    /// (§7.19.2, révision : l'armement du mode continu a son raccourci DÉDIÉ).
    /// Mode continu armé : COUPE la veille (phrase en cours livrée, veille éteinte
    /// en silence — seconde révision de recette). Appelé sur le thread UI par
    /// HotkeyManager, le menu et le double-clic sur l'icône.
    /// </summary>
    private void ToggleDictation()
    {
        switch (_state!.State)
        {
            case AppState.Loading:
                // §5.8 : raccourci inopérant pendant le chargement, avec retour visuel
                ShowTrayNotification(Loc.T("App_Notif_ModeleCharge"));
                break;

            case AppState.Idle:
            {
                // §8.6 : la cible de l'injection est la fenêtre au premier plan
                // au moment du déclenchement. La barre des tâches (déclenchement
                // via l'icône) n'est pas une cible : le texte sera copié.
                var target = Win32.GetForegroundWindow();
                if (Win32.IsShellWindow(target))
                    target = IntPtr.Zero;

                // §7.9.2 : la fenêtre est-elle une cible valide MAIS sans champ de
                // saisie focalisé ? Sonde asynchrone — jamais d'attente sur le
                // thread UI, le verdict est consommé en fin de session.
                var hasInput = _settings!.Current.Bubble.Enabled
                    ? FocusProbe.HasTextInputAsync(target, _log!)
                    : null;

                if (!_session!.TryStart(target, clipboardFallbackIfNoTarget: true, out var error,
                        targetHasTextInput: hasInput) && error is not null)
                    ShowTrayNotification(error);
                break;
            }

            case AppState.Listening:
            case AppState.Speaking:
                if (_continuousArmed)
                {
                    // §7.19.2 (seconde révision de recette) : tout geste vocal COUPE la
                    // veille. En phrase : livrée puis fin de mode ; en veille :
                    // extinction silencieuse. Le prochain appui repart en dictée simple.
                    _continuousArmed = false;
                    if (_state.State == AppState.Speaking) _session!.RequestStop();
                    else _session!.Cancel(null);
                    break;
                }
                _session!.RequestStop();
                break;

            // Processing / Injecting / Error : appui ignoré
        }
    }

    /// <summary>
    /// §7.19.2 (révision du 02/09/2026) — Ctrl + é : ARME la dictée continue depuis
    /// Idle, la DÉSARME depuis n'importe quel état ; ignoré pendant une dictée SIMPLE.
    /// Le son d'armement est joué ici (le gestionnaire du §7.8 se tait dès que le
    /// drapeau est levé) ; au désarmement le drapeau est déjà baissé, donc les
    /// transitions de fin sonnent normalement — sauf pendant une finalisation, où
    /// aucune transition éligible ne suivra, d'où le PlayEnd explicite.
    /// </summary>
    private void ToggleContinuous()
    {
        if (_state!.State == AppState.Loading)
        {
            ShowTrayNotification(Loc.T("App_Notif_ModeleCharge"));
            return;
        }

        if (_continuousArmed)
        {
            _continuousArmed = false;
            if (_session!.IsActive && _state.State == AppState.Listening)
                _session.Cancel(null);      // veille : annulation silencieuse (§7.19.2)
            else if (_session.IsActive && _state.State == AppState.Speaking)
                _session.RequestStop();     // phrase : livrée, puis la relance s'abstient
            else
                _sounds!.PlayEnd();         // finalisation en cours : le drapeau suffit
            return;
        }

        if (_state.State != AppState.Idle)
        {
            _log!.Info("§7.19.2 : armement de la dictée continue ignoré — une dictée simple est en cours.");
            return;
        }

        _continuousArmed = true;
        if (StartContinuousStandby(out var error))
        {
            _sounds!.PlayStart();
        }
        else
        {
            _continuousArmed = false;
            if (error is not null) ShowTrayNotification(error);
        }
    }

    /// <summary>§7.19 — démarre une veille de dictée continue : cible vide (fixée au
    /// début de la phrase par Retarget, §7.19.6), repli presse-papiers si une phrase
    /// se termine malgré tout sans cible.</summary>
    private bool StartContinuousStandby(out string? error)
        => _session!.TryStart(IntPtr.Zero, clipboardFallbackIfNoTarget: true, out error,
            continuous: true);

    /// <summary>
    /// §7.19.7 — relance de la veille après chaque phrase. La finalisation (compaction
    /// LOH comprise) peut déborder SessionEnded de quelques dizaines de ms : tant
    /// qu'IsActive n'est pas retombé, on réessaie sur le Dispatcher, borné à ~2 s.
    /// Tout échec de relance désarme et LE DIT (jamais un silence, §7.19.7).
    /// </summary>
    private void ContinuousRearm(SessionResult result, int attempt = 0)
    {
        if (!TranscriptionSession.ShouldRearmContinuous(
                _continuousArmed, _settings!.Current.Transcription.ContinuousEnabled, result.Cancelled))
        {
            _continuousArmed = false;
            return;
        }

        if (_session!.IsActive)
        {
            if (attempt >= 40)
            {
                _continuousArmed = false;
                _sounds!.PlayEnd();
                ShowTrayNotification(Loc.T("App_Notif_ContinueInterrompue_Session"));
                return;
            }
            var retry = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(50),
            };
            retry.Tick += (_, _) =>
            {
                retry.Stop();
                ContinuousRearm(result, attempt + 1);
            };
            retry.Start();
            return;
        }

        if (!StartContinuousStandby(out var error))
        {
            _continuousArmed = false;
            _sounds!.PlayEnd();
            ShowTrayNotification(Loc.F("App_Notif_ContinueInterrompue_Format",
                error ?? Loc.T("App_Notif_RelanceImpossible")));
        }
    }

    /// <summary>
    /// §7.9.1 : remise du texte final. Si l'injection n'a pas eu lieu (aucune cible,
    /// aucun champ de saisie focalisé, cible perdue), le texte est présenté dans une
    /// bulle flottante plutôt que dans une notification qui disparaît. Le texte est
    /// de toute façon déjà dans l'historique et le presse-papiers.
    /// </summary>
    private void OnSessionDelivered(SessionResult result)
    {
        bool bubbled = false;
        if (!result.Cancelled &&
            result.Text.Length > 0 &&
            result.Delivery is TextDelivery.NoTarget or TextDelivery.TargetLost &&
            _settings!.Current.Bubble.Enabled)
        {
            // §7.18.11, quatrième point : une dictée ne porte de marque que si la
            // correction automatique l'a RÉELLEMENT relue (§7.15) — c'est la seule
            // fonctionnalité qui envoie du texte sans que l'utilisateur ait rien cliqué,
            // et rien ne le disait après coup. Sans correction, le bandeau reste nu et la
            // promesse du 100 % hors ligne reste lisible à l'œil.
            bubbled = _bubbles!.Show(result.Text, result.AudioSeconds, null,
                result.AiCorrected ? ProviderBrand.Of(_settings.Current) : null);
        }

        // La bulle remplace la notification : elle dit la même chose, en persistant.
        if (result.Notice is not null && !bubbled)
        {
            ShowTrayNotification(result.Notice);
            return;
        }

        // §7.9.1 : une dictée qui ne produit aucun texte ne doit JAMAIS être muette.
        // Sans ce retour, « pas de bulle faute de texte » est indistinguable de
        // « pas de bulle parce qu'un champ de saisie a été détecté » — confusion
        // vécue au test terrain du 25/07/2026, l'utilisateur a conclu à une panne.
        // §7.19.8 : SAUF en dictée continue armée — une toux qui réveille le VAD
        // produirait une notification par quinte ; le journal garde la trace.
        if (!result.Cancelled && result.Text.Length == 0 && result.Notice is null &&
            !_continuousArmed)
            ShowTrayNotification(Loc.T("App_Notif_AucunTexte"));
    }

    // ─── Retouche de la sélection (§7.13, lot 18) ────────────────────────────

    /// <summary>Une seule retouche de sélection à la fois : la seconde trouverait la
    /// dictée d'instruction occupée (le broker est sérialisé) après avoir copié la
    /// sélection pour rien.</summary>
    private bool _selectionRewriteBusy;

    /// <summary>
    /// §7.13 : le texte SÉLECTIONNÉ dans l'application active est remplacé par sa
    /// version retouchée. Aucune brique d'appel n'est réécrite — capture (§7.13.3),
    /// puis DictationBroker, AiRewriteService et TextInjector tels quels.
    /// </summary>
    private async void StartSelectionRewrite()
    {
        var settings = _settings!.Current;
        if (!settings.SelectionRewrite.Enabled) return;   // le raccourci ne devrait même pas exister

        // §7.19.8 (seconde révision de recette) : le geste de retouche/question COUPE
        // la veille continue et ENCHAÎNE — le refus du premier jet obligeait à désarmer
        // d'abord, à contre-sens du geste. Une phrase en cours est JETÉE : qui presse ce
        // raccourci a changé d'intention. La capture de sélection qui suit (~1 s) laisse
        // largement le temps à la finalisation de rendre la session.
        if (_continuousArmed)
        {
            _continuousArmed = false;
            if (_session!.IsActive) _session.Cancel(null);
        }

        if (!_aiRewrite!.IsAvailable)
        {
            ShowTrayNotification(Loc.T("App_Notif_IaIndisponible"));
            return;
        }
        if (_selectionRewriteBusy)
        {
            ShowTrayNotification(Loc.T("App_Notif_RetoucheEnCours"));
            return;
        }
        // Copier la sélection puis se faire refuser la dictée serait le pire des deux
        // mondes : on aurait touché au presse-papiers de l'utilisateur pour rien. La
        // dictée d'instruction exige Idle (§4.3) — on le vérifie AVANT de capturer.
        if (_state!.State != AppState.Idle)
        {
            ShowTrayNotification(_state.State == AppState.Loading
                ? Loc.T("App_Notif_ModeleCharge")
                : Loc.T("App_Notif_DicteeEnCours"));
            return;
        }

        // §8.6 : la cible est la fenêtre au premier plan au moment du déclenchement.
        var target = Win32.GetForegroundWindow();
        if (Win32.IsShellWindow(target))
        {
            ShowTrayNotification(Loc.T("App_Notif_AucuneAppActive"));
            return;
        }

        // Le verrou est posé AVANT la capture : celle-ci dure jusqu'à ~1 s, largement
        // de quoi laisser passer un second appui (le debounce ne couvre que 250 ms).
        _selectionRewriteBusy = true;
        var cts = new CancellationTokenSource();
        try
        {
            // §7.13.2 : FocusProbe ne garde PAS l'entrée (une sélection en lecture seule
            // est un cas d'usage, pas une erreur) — il choisit la remise. Sonde lancée
            // maintenant, verdict consommé plusieurs secondes plus tard.
            var hasInputProbe = FocusProbe.HasTextInputAsync(target, _log!);

            // Task.Run : la capture attend le relâchement des modificateurs puis sonde
            // la sentinelle. Sur le thread UI, l'interface serait figée pendant ce
            // temps, badge et bulles compris.
            // §7.13.9 : quatre conditions cumulatives — la bascule, le consentement image
            // DISTINCT (celui du §7.13.1 promet « Rien d'autre ne sort jamais » : des pixels
            // le contrediraient), la bascule « poser une question » (sans elle le geste sans
            // sélection est refusé, et lire des pixels serait lire pour rien) et la CAPACITÉ
            // du prestataire, qu'on demande sans jamais demander son nom (§7.18.1). L'une
            // manque ⇒ le presse-papiers n'est même pas ouvert, et le parcours retouche ne
            // paie rien du tout (plan 28, §4, ligne « lire l'image avant le Ctrl+C »).
            // §7.13.9, révision du 01/09/2026 (Annexe D 166) : PAS DE PASTILLE, PAS DE PIÈCE
            // JOINTE. L'aperçu vit désormais sur le badge ; badge désactivé, il n'existe ni
            // moyen de voir ce qui part, ni croix pour le retirer — des pixels quitteraient
            // la machine sans que rien ne l'annonce. On s'abstient AVANT la lecture : le
            // presse-papiers n'est alors même pas ouvert.
            bool surface = settings.Badge.Enabled;
            if (settings.Ai.AttachImages && !surface)
                _log!.Info("§7.13.9 : badge désactivé — aucune image ne sera jointe (pas de surface).");

            var imageContext = new ImageAttachmentContext(
                settings.Ai.AttachImages && surface,
                settings.Ai.ImagesConsentGiven,
                settings.SelectionRewrite.AskWhenNoSelection,
                _aiRewrite.CurrentProvider.Capabilities.SupportsImages);

            var capture = await Task.Run(() => SelectionCapture.Capture(
                target, settings.SelectionRewrite.MaxCharacters, settings.Behavior.PreserveClipboard, _log!,
                captureImage: imageContext.ShouldRead));

            // §7.13.7 — RIEN N'ÉTAIT SÉLECTIONNÉ : deux lectures du même geste, et c'est
            // un réglage qui tranche. Refuser (comportement d'origine, seul sûr par
            // défaut), ou comprendre « je te parle directement » et poser une question.
            bool question = false;
            if (!capture.IsOk)
            {
                // La bascule n'accepte QUE la sélection vraiment vide. Une copie non
                // textuelle (image, fichier de l'Explorateur) est un `NonTextual` depuis
                // la même vérification : l'utilisateur a DÉSIGNÉ quelque chose, sa demande
                // porte dessus — ouvrir le micro pour une question serait un contresens,
                // et son presse-papiers vient d'être écrasé sans être restaurable (§8.4).
                if (SelectionCaptureResult.ShouldAskInstead(
                        capture.Status, settings.SelectionRewrite.AskWhenNoSelection))
                {
                    question = true;
                    _log!.Info("§7.13.7 : aucune sélection — le raccourci pose une question.");

                    // §7.13.9 — ce que l'utilisateur verra PENDANT qu'il dicte : l'aperçu de
                    // la pièce jointe, ou rien. Ce qui est décidé là l'est par une fonction
                    // PURE ; ici on ne fait qu'ouvrir la fenêtre qu'elle réclame.
                    OpenAttachmentPreview(imageContext, capture.Image, target, settings);
                }
                // §7.13.5 : un refus se dit SUR LE BADGE, pas dans une notification
                // système. L'utilisateur vient de presser une touche : il regarde son
                // texte, pas le coin de son écran. Vécu au test terrain du 26/07 — trois
                // appuis sans sélection, trois refus corrects, et l'impression que le
                // raccourci était mort.
                else if (settings.Badge.Enabled &&
                         capture.Status is SelectionCaptureStatus.NothingSelected
                                        or SelectionCaptureStatus.NonTextual)
                {
                    _badge!.FlashActivity(capture.Status == SelectionCaptureStatus.NonTextual
                        ? Loc.T("App_Badge_SelectionNonTextuelle")
                        : Loc.T("App_Badge_AucunTexteSelectionne"));
                    return;
                }
                else
                {
                    if (capture.Message is not null) ShowTrayNotification(capture.Message);
                    return;
                }
            }
            // Avis non bloquant : presse-papiers non textuel, non restaurable (§8.4).
            else if (capture.Message is not null) ShowTrayNotification(capture.Message);

            // 1) Instruction dictée — mêmes paramètres qu'au §7.12.3 : 12 s de silence
            //    initial (l'utilisateur vient de presser le raccourci, il sait quoi
            //    dire) et hors historique (une consigne n'est pas une transcription).
            //    §7.11.3 : `addToHistory: false` fait aussi passer le badge sur la roue
            //    des actions — une question à l'IA n'est pas une dictée, et se voit.
            var dictation = await _broker!.DictateAsync(
                reason: question ? "question à l'IA" : "instruction de retouche de sélection",
                timeout: TimeSpan.FromSeconds(90),
                ct: cts.Token,
                initialSilenceMs: DictationBroker.InstructionInitialSilenceMs,
                addToHistory: false);

            switch (dictation.Kind)
            {
                case DictationOutcomeKind.Ok:
                    break;
                case DictationOutcomeKind.Busy:
                    ShowTrayNotification(Loc.T("App_Notif_AutreDictee"));
                    return;
                case DictationOutcomeKind.Cancelled:
                    return;   // Échap : rien n'est remplacé, silence assumé (§6.6)
                case DictationOutcomeKind.TimedOut:
                    ShowTrayNotification(question
                        ? Loc.T("App_Notif_AucuneQuestion")
                        : Loc.T("App_Notif_AucuneInstruction"));
                    return;
                default:
                    ShowTrayNotification(dictation.Error ?? Loc.T("App_Notif_DicteeImpossible"));
                    return;
            }

            var instruction = dictation.Text ?? "";
            if (string.IsNullOrWhiteSpace(instruction))
            {
                ShowTrayNotification(question
                    ? Loc.T("App_Notif_AucuneQuestion")
                    : Loc.T("App_Notif_AucuneInstruction"));
                return;
            }

            // 2) Appel API. §7.13.5 : la machine à états est à Idle, donc le badge
            //    serait invisible — canal d'activité parallèle, surtout pas un détour
            //    par Error ou Processing.
            // §7.13.9, décision gelée 10 — PAS de fenêtre de grâce : l'état de la pièce
            // jointe est lu UNE FOIS, sous le verrou de l'aperçu, et l'aperçu se ferme dans
            // le MÊME geste, avant l'appel. L'affordance disparaît exactement quand elle
            // cesse d'agir : aucune course à arbitrer, aucune latence ajoutée à chaque
            // question. Un aperçu déjà fermé — la croix — rend « non jointe », ce qui est
            // très exactement ce que la croix voulait dire. La décision reste une fonction
            // PURE (`ImageAttachmentRule.Attachment`), testée sans réseau ni presse-papiers.
            byte[]? attachedImage = null;
            if (question)
            {
                attachedImage = ImageAttachmentRule.Attachment(
                    capture.Image, _badge?.IsAttachmentAttached ?? false);
                CloseAttachmentPreview();
                if (attachedImage is not null)
                    // §13 : des dimensions et un poids, jamais un pixel.
                    _log!.Info($"§7.13.9 : image jointe à la question — {capture.Image!.Width} × " +
                               $"{capture.Image.Height} px, {attachedImage.Length / 1024} Ko.");
            }

            _badge!.ShowActivity(question ? Loc.T("App_Badge_Question") : Loc.T("App_Badge_Retouche"));
            var result = question
                ? await _aiRewrite.AskAsync(instruction, attachedImage, cts.Token)
                : await _aiRewrite.RewriteAsync(capture.Text!, instruction, cts.Token);
            _badge.ClearActivity();

            if (!result.IsOk)
            {
                ShowTrayNotification(result.Message
                    ?? (question ? Loc.T("App_Notif_QuestionImpossible") : Loc.T("App_Notif_RetoucheImpossible")));
                return;
            }

            // 3) Remise. §7.13.7 : une réponse ne passe JAMAIS par la cascade du §7.13.4
            //    — celle-ci arbitre un remplacement, et il n'y a rien à remplacer. Elle
            //    part en bulle, d'où l'utilisateur l'insère s'il la veut.
            if (question)
            {
                // §7.13.9, lot R : le bandeau dit si l'image n'est PAS partie — capacité
                // `SupportsImages` fausse, ou repli sans image après un 400. Le libellé est
                // choisi par la fonction PURE `SelectionDelivery.Banner`, jamais composé ici.
                await HandOffSelectionRewrite(result.Text!, AiOutputKind.Draft,
                    SelectionDelivery.Banner(AiOutputKind.Draft, question: true, result.ImageOmitted));
                // §7.20 : la réponse est POSÉE, puis lue — cet ordre est normatif
                // (§7.20.7). La lecture est un épiphénomène de la remise : elle ne la
                // conditionne pas, et son échec ne se voit nulle part (§7.20.4). Elle
                // n'attend rien non plus quand elle n'est pas armée : `SpeakAsync` rend
                // la main aussitôt si `ShouldSpeak` est faux, ce qui est le cas de tout
                // le parc par défaut (§7.20.1).
                await _speech!.SpeakAsync(result.Text!, cts.Token);
                return;
            }

            bool hasInput = await hasInputProbe;
            await DeliverSelectionRewrite(result.Text!, result.Kind, target, hasInput, cts.Token);
        }
        catch (Exception ex)
        {
            _log!.Error("Retouche de la sélection : échec inattendu", ex);
            ShowTrayNotification(Loc.T("App_Notif_RetoucheImpossible"));
        }
        finally
        {
            // §7.13.9, étape 10 : Échap, silence initial, échec micro — tout est nettoyé et
            // AUCUN appel n'a lieu. Idempotent : le chemin nominal a déjà fermé l'aperçu
            // avant l'appel, et la croix a pu le fermer bien plus tôt.
            CloseAttachmentPreview();
            _badge?.ClearActivity();
            cts.Dispose();
            _selectionRewriteBusy = false;
        }
    }

    /// <summary>
    /// §7.13.9, étape 2 — pose ou retire l'écouteur de presse-papiers selon les réglages.
    /// Appelé au démarrage et à la fermeture des Paramètres, jamais au moment de la
    /// question : un écouteur posé là n'aurait rien vu passer, et tout serait « âge
    /// inconnu ». Un échec d'inscription est journalisé UNE fois par
    /// <see cref="HotkeyManager.TryStartClipboardWatch"/> et dégrade en âge inconnu — il
    /// n'empêche jamais la question.
    /// </summary>
    private void ApplyClipboardWatch()
    {
        var ai = _settings!.Current.Ai;
        if (ai.AttachImages && ai.ImagesConsentGiven) _hotkeys!.TryStartClipboardWatch();
        else _hotkeys!.StopClipboardWatch();
    }

    /// <summary>
    /// §7.13.9 — ouvre l'aperçu de la pièce jointe, s'il y a quelque chose à montrer ou à
    /// dire. Ce qui est décidé ici l'est par <see cref="ImageAttachmentRule.Plan"/>, une
    /// fonction PURE : cette méthode ne fait que lui remettre ce que Windows vient de dire
    /// — la séquence courante du presse-papiers et l'heure — puis peindre son verdict.
    /// Aucune image dans le presse-papiers ⇒ aucune fenêtre, silence complet (étape 5).
    /// </summary>
    private void OpenAttachmentPreview(
        ImageAttachmentContext context, ClipboardImageAttachment? image, IntPtr target, Settings settings)
    {
        var freshness = _hotkeys!.ClipboardWatch.Freshness(
            Win32.GetClipboardSequenceNumber(), Environment.TickCount64);

        var plan = ImageAttachmentRule.Plan(
            context, image, freshness, AiRewriteService.DisplayNameOf(settings.Ai.Provider));

        // §13 : dimensions, poids et âge — jamais un pixel, jamais une vignette.
        if (plan.Kind != AttachmentPlanKind.None)
            _log!.Info($"§7.13.9 : aperçu de la pièce jointe — {plan.Kind}, fraîcheur {freshness}" +
                       (image is { Status: ClipboardImageStatus.Attached }
                           ? $", {image.Width} × {image.Height} px, {(image.Jpeg?.Length ?? 0) / 1024} Ko."
                           : "."));

        if (AttachmentPreview.ModeOf(plan.Kind) is not AttachmentPreviewMode mode) return;

        // La pastille porte l'aperçu (révision du 01/09/2026) : elle est DÉJÀ à l'écran et
        // c'est le seul endroit que l'œil suit pendant qu'on dicte. Rien à créer, rien à
        // placer — d'où la disparition de `AttachmentPreviewWindow` et de son placement.
        _badge!.ShowAttachment(DecodeThumbnail(image?.Jpeg), mode, plan.Warning);
    }

    /// <summary>Décode le JPEG pour la vignette, EN MÉMOIRE et jamais depuis un chemin :
    /// l'image n'est écrite nulle part (§13). Un décodage raté n'est pas une panne — l'aperçu
    /// s'affiche sans vignette plutôt que de faire échouer la question.</summary>
    private BitmapFrame? DecodeThumbnail(byte[]? jpeg)
    {
        if (jpeg is not { Length: > 0 }) return null;
        try
        {
            using var feed = new MemoryStream(jpeg);
            var thumbnail = BitmapFrame.Create(feed, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            thumbnail.Freeze();
            return thumbnail;
        }
        catch (Exception ex)
        {
            _log!.Error("§7.13.9 : vignette non décodable — l'aperçu s'affiche sans elle", ex);
            return null;
        }
    }

    /// <summary>Ferme l'aperçu s'il est encore ouvert. Idempotent : la croix a pu le fermer
    /// bien avant, et le chemin nominal le ferme dans le même geste que la lecture de son
    /// état (décision gelée 10).</summary>
    private void CloseAttachmentPreview() => _badge?.ClearAttachment();

    /// <summary>
    /// §7.13.4 : remise du texte retouché, en cascade — injection, sinon bulle, sinon
    /// presse-papiers. TROIS raisons de ne PAS coller, toutes définitives : le modèle a
    /// RÉDIGÉ au lieu de retoucher (lot 21), la cible est en lecture seule (une page
    /// web), ou elle n'est plus au premier plan — la réactiver ferait écraser ce qui est
    /// MAINTENANT sélectionné, ailleurs (§7.13.6). Depuis le §8.7 (AST-07) ce refus n'est
    /// plus seulement une garde d'appelant : il est PORTÉ par l'appel
    /// (<see cref="ForegroundPolicy.RequireForeground"/>) et rejoué dans le worker, car
    /// entre la décision et l'effet il y a maintenant une attente.
    /// </summary>
    private async Task DeliverSelectionRewrite(string text, AiOutputKind kind, IntPtr target,
        bool hasInput, CancellationToken ct)
    {
        // §7.13.4 — le verdict est porté par la fonction PURE `SelectionDelivery.Decide`
        // (audit O2/T1, Annexe D 148) : trois raisons de ne PAS coller, toutes définitives,
        // testées AVANT l'injection — leur ORDRE est le comportement (Annexe D 109). La
        // lecture du premier plan (§7.13.6) est faite ici, sans effet de bord, et passée
        // à `Decide` comme troisième garde.
        bool stillForeground = Win32.GetForegroundWindow() == target;
        if (SelectionDelivery.Decide(kind, hasInput, stillForeground) == SelectionDeliveryMode.Bubble)
        {
            // Journal contextuel : les trois raisons restent distinctes (table de décision
            // §10.3). Le ternaire suit l'ordre des gardes de `Decide` — le premier motif vrai
            // gagne, exactement comme les `return` en cascade d'origine.
            _log!.Info(
                kind == AiOutputKind.Draft
                    ? "§7.13.4 : rédaction — la sélection reste intacte, le texte part en bulle."
                    : !hasInput
                        ? "§7.13.4 : cible en lecture seule — le résultat part en bulle."
                        : "§7.13.6 : la cible n'est plus au premier plan — aucun collage, remise en bulle.");
            await HandOffSelectionRewrite(text, kind);
            return;
        }

        // §8.7 : le fil UI ne fait plus `Join()` — il confie la séquence au thread STA et
        // retourne à sa boucle de messages, donc à ses hooks (§7.16, §7.17, §7.8). La
        // politique est EXPLICITE (contrat 5) : la retouche ne réactive jamais sa cible
        // (§7.13.6) ; si elle a changé pendant l'attente, le worker le revoit et dégrade.
        var report = await _injector!.InjectAsync(text, target,
            _settings!.Current.Behavior.PreserveClipboard, ForegroundPolicy.RequireForeground, ct);
        if (report.Outcome != InjectionOutcome.Injected)
        {
            await HandOffSelectionRewrite(text, kind);
            return;
        }
        if (report.UserNotice is not null)
            ShowTrayNotification(report.UserNotice);
    }

    /// <summary>Filet du §7.13.6 : le texte retouché n'est jamais perdu. La bulle porte le
    /// bandeau permanent du §7.12.1 — ce texte est passé par un service en ligne, et
    /// jusqu'au lot 21 elle s'annonçait « TRANSCRIPTION PRÊTE », ce qu'elle n'est pas.</summary>
    private async Task HandOffSelectionRewrite(string text, AiOutputKind kind, string? banner = null)
    {
        // §7.13.7 : une RÉPONSE n'est ni une retouche ni une rédaction tirée d'un texte —
        // le bandeau le dit, sans quoi la bulle annoncerait un travail sur un original
        // qui n'a jamais existé. Même exigence qu'au lot 21 (Annexe D 110) : ce bandeau
        // est le seul endroit qui dise à l'utilisateur d'où vient ce texte.
        // §7.13.9, lot R : plus aucun libellé composé sur place — `SelectionDelivery.Banner`
        // est le point de vérité unique des quatre bandeaux de remise. Ce chemin n'est jamais
        // celui de la question (elle passe son bandeau), d'où `question: false` : aucune image
        // n'y est jointe, donc rien à dégrader.
        banner ??= SelectionDelivery.Banner(kind, question: false, imageOmitted: false);

        // §7.18.11 : ce texte vient d'un appel qui vient d'avoir lieu — la marque est
        // celle du prestataire de MAINTENANT, et elle part figée avec le bandeau.
        if (_settings!.Current.Bubble.Enabled
            && _bubbles!.Show(text, 0, banner, ProviderBrand.Of(_settings.Current)))
            return;
        // §8.7 contrats 1 et 8 : asynchrone comme l'injection — mais SANS jeton. Ce chemin
        // est le filet du §7.13.6 : le texte n'est jamais perdu, même quand la retouche
        // vient d'être annulée. L'annuler lui aussi le jetterait.
        if (await _injector!.CopyToClipboardAsync(text))
            ShowTrayNotification(kind == AiOutputKind.Draft
                ? Loc.T("App_Notif_RedigeCopie")
                : Loc.T("App_Notif_RetoucheCopie"));
        else
            ShowTrayNotification(Loc.T("App_Notif_RetoucheNonRemise"));
    }

    /// <summary>
    /// Variante différée pour le menu et le double-clic : laisse le menu se fermer
    /// et le focus revenir à l'application de l'utilisateur avant de mémoriser la
    /// fenêtre cible.
    /// </summary>
    private void ToggleDictationDeferred()
        => Task.Delay(300).ContinueWith(_ =>
            Dispatcher.BeginInvoke(new Action(ToggleDictation)));

    /// <summary>§7.17.1, même raison que ci-dessus : laisser le menu se fermer et le focus
    /// revenir à l'application de l'utilisateur AVANT de mémoriser la fenêtre cible —
    /// sinon la cible serait la barre des tâches, et l'insertion n'aurait nulle part où
    /// aller.</summary>
    private void OpenFavoritesPaletteDeferred()
        => Task.Delay(300).ContinueWith(_ =>
            Dispatcher.BeginInvoke(new Action(OpenFavoritesPalette)));

    /// <summary>§10.2, §11.2 : les 10 dernières transcriptions, clic pour recopier.</summary>
    private void PopulateHistoryMenu(MenuItem parent)
    {
        parent.Items.Clear();
        var entries = _history!.GetRecent(10);
        if (entries.Count == 0)
        {
            parent.Items.Add(new MenuItem { Header = Loc.T("App_Menu_Vide"), IsEnabled = false });
            return;
        }

        foreach (var entry in entries)
        {
            string label = entry.Text.Length > 45 ? entry.Text[..45] + "…" : entry.Text;
            var item = new MenuItem
            {
                Header = label.Replace("_", "__"),   // « _ » est l'accélérateur des menus
                ToolTip = Loc.F("App_Menu_Historique_Infobulle_Format",
                    entry.Timestamp, entry.DurationSeconds),
            };
            var text = entry.Text;
            item.Click += (_, _) =>
            {
                try
                {
                    // §8.4 v1.3 : une entrée d'historique EST une transcription —
                    // exclue de l'historique Windows comme toute écriture de VoxLocal.
                    ClipboardPrivacy.SetText(text);
                    ShowTrayNotification(Loc.T("App_Notif_TexteCopie"));
                }
                catch (Exception ex)
                {
                    _log?.Warn("Copie impossible", ex);
                }
            };
            parent.Items.Add(item);
        }
    }

    private void UpdateTrayForState(AppState state)
    {
        if (_tray is null) return;
        try
        {
            _tray.Icon = TrayIconFactory.For(state);
            _tray.ToolTipText = state switch
            {
                AppState.Loading => Loc.T("App_Tray_Chargement"),
                AppState.Idle => Loc.T("App_Tray_Repos"),
                AppState.Listening => Loc.T("App_Tray_Ecoute"),
                AppState.Speaking => Loc.T("App_Tray_Parole"),
                AppState.Processing => Loc.T("App_Tray_Transcription"),
                AppState.Injecting => Loc.T("App_Tray_Insertion"),
                AppState.Error => Loc.T("App_Tray_Erreur"),
                _ => Loc.T("Parcours_Bandeau_Produit"),
            };
        }
        catch (Exception ex)
        {
            // Ne jamais laisser l'icône provoquer une boucle d'erreurs (§13) :
            // une mise à jour d'icône ratée se journalise et s'oublie.
            _log?.Warn("Mise à jour de l'icône impossible", ex);
        }
    }

    private void ShowTrayNotification(string message)
    {
        try
        {
            _tray?.ShowNotification(Loc.T("Parcours_Bandeau_Produit"), message);
        }
        catch (Exception ex)
        {
            _log?.Warn("Notification impossible", ex);
        }
    }

    /// <summary>
    /// §7.17.1 — le double-appui sur Ctrl ouvre la palette des favoris.
    ///
    /// Deux gardes, et chacune répare un vrai défaut :
    ///
    /// 1. <b>Hors repos, on ne fait rien.</b> Pendant une dictée, ouvrir une fenêtre
    ///    activable volerait le premier plan à la cible d'injection mémorisée au
    ///    déclenchement (§8.6) — et Échap, capté par <see cref="EscapeHook"/>, servirait
    ///    alors à deux choses à la fois.
    /// 2. <b>La cible est lue AVANT l'ouverture.</b> Une fois la palette au premier plan,
    ///    la fenêtre de l'utilisateur est irrécupérable — même règle qu'au §7.9.3.
    /// </summary>
    private void OpenFavoritesPalette()
    {
        if (_favoritesWindow is { IsLoaded: true })
        {
            _favoritesWindow.ClaimForeground();   // §7.17.1 : Activate() seul ne suffit pas
            return;
        }
        if (_state!.State != AppState.Idle)
        {
            _log!.Info($"§7.17 : double-appui sur Ctrl ignoré — état {_state.State}.");
            return;
        }

        var target = Win32.GetForegroundWindow();
        if (Win32.IsShellWindow(target)) target = IntPtr.Zero;

        _favoritesWindow = new FavoritesWindow(_log!, _settings!, _favorites!, _injector!,
            target, ShowTrayNotification);
        _favoritesWindow.Closed += (_, _) => _favoritesWindow = null;
        _favoritesWindow.Show();
        // §7.17.1 : le geste vient d'un hook global, donc la dernière entrée est allée à
        // l'application de l'utilisateur — sans ce rappel, le plateau s'affiche sans focus
        // clavier et Échap ne le ferme pas.
        _favoritesWindow.ClaimForeground();
    }

    private void OpenSettingsWindow()
    {
        if (_settingsWindow is { IsLoaded: true })
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(
            _log!, _settings!, _devices!, _capture!, _state!, _session!, _engine!,
            _hotkeys!, _history!, _badge!, _downloader!, _credentials!, _aiRewrite!,
            _actions!, _aiPower!,
            hotkeyChanged: () =>
            {
                if (_dictateMenuItem is not null)
                    _dictateMenuItem.InputGestureText = _settings!.Current.Hotkey.Display;
            },
            favorites: _favorites,
            // §12.5 point 3 (AST-13) : l'état de vérification des mises à jour se consulte
            // dans les Paramètres — c'est le seul endroit où l'utilisateur peut apprendre
            // que son application ne se met plus à jour (panne muette, Annexe D 141).
            updates: _updateService,
            // §9.4 (correction C-1) : l'opacité du matériau atteint les bulles et le HUD à
            // chaud, comme le badge — la fenêtre de paramètres ne connaît ni l'un ni l'autre.
            appearanceChanged: () =>
            {
                _bubbles?.RefreshAppearance();
                PowerHudWindow.RefreshAppearance();
            });
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            // §7.13.9 : la bascule et le consentement image ont pu changer — l'écouteur se
            // pose ou se retire ici, jamais au moment de la question (il serait alors trop
            // tard pour dater quoi que ce soit).
            ApplyClipboardWatch();
            // §7.19.2/§7.19.7 : la case « dictée continue » a pu changer — le raccourci
            // dédié suit (enregistré coché, libéré décoché, §6.7), et un mode encore
            // armé avec la case décochée est désarmé ici : la relance relit aussi le
            // réglage, mais une veille en cours n'aurait sinon aucune fin.
            if (_settings!.Current.Transcription.ContinuousEnabled)
            {
                var continuous = _settings.Current.Transcription.ContinuousHotkey;
                if (!_hotkeys!.TryRegister(HotkeyManager.ContinuousId,
                        continuous.Modifiers, continuous.VirtualKey, out var continuousError))
                    ShowTrayNotification(Loc.F("App_Notif_DicteeContinue_Format", continuousError));
            }
            else
            {
                _hotkeys!.Unregister(HotkeyManager.ContinuousId);
                if (_continuousArmed)
                {
                    _continuousArmed = false;
                    if (_session!.IsActive) _session.Cancel(null);
                }
            }
        };
        _settingsWindow.Show();
    }

    /// <summary>§12.5 : retient la version annoncée sur le fil d'interface, puis ouvre la
    /// proposition immédiatement si l'application est au repos. Sinon, le prochain passage
    /// à <see cref="AppState.Idle"/> la présentera — jamais au milieu d'une dictée.</summary>
    private void OnUpdateAvailable(string version)
    {
        _updateAvailableVersion = version;
        TryShowUpdatePrompt();
    }

    private void TryShowUpdatePrompt()
    {
        if (_teardownDone || _updatePromptShown || _updateWindow is not null ||
            _onboarding is not null || _state?.State != AppState.Idle ||
            string.IsNullOrWhiteSpace(_updateAvailableVersion) || _updateService is null)
            return;

        _updatePromptShown = true;
        _updateWindow = new UpdateWindow(
            _updateService,
            _updateAvailableVersion,
            restartRequested: () =>
            {
                _restartAfterUpdate = true;
                _log?.Info("Mises à jour : redémarrage accepté par l'utilisateur.");
                ExitApplication();
            });
        _updateWindow.Closed += (_, _) => _updateWindow = null;
        _updateWindow.Show();
        _updateWindow.Activate();
    }

    private void ExitApplication()
    {
        _log?.Info("— Arrêt de Vox2AI — (menu Quitter)");
        TeardownOnce();
        Shutdown(0);
    }

    /// <summary>C3 (audit 29/07) : tout le démontage d'<see cref="ExitApplication"/> sauf le
    /// <c>Shutdown(0)</c>, extrait pour être rejoué depuis les portes qui ne passaient pas par
    /// le menu Quitter — <c>SessionEnding</c> (arrêt / fermeture de session Windows) et
    /// <see cref="OnExit"/>. Sans lui, une extinction de Windows perdait le cran de puissance
    /// non encore vidé (<see cref="AiPowerController.Flush"/>) et n'appliquait pas la mise à jour
    /// Velopack téléchargée (§12.5). Gardé par <see cref="_teardownDone"/> pour ne courir
    /// qu'une fois. Tous les <c>?.</c> sont conservés : <see cref="OnExit"/> peut être appelé
    /// sur un état partiellement construit (échec au démarrage).</summary>
    private void TeardownOnce()
    {
        if (_teardownDone) return;
        _teardownDone = true;
        // §7.16.7 : le cran de puissance s'écrit après un anti-rebond. Sans ce vidage, un
        // dernier cran suivi d'une fermeture rapide serait perdu — « global et persistant »
        // deviendrait « global et parfois persistant ».
        _aiPower?.Flush();
        // §12.5 : si une mise à jour a été téléchargée, l'installer après la fermeture.
        // Seul le bouton « Mettre à jour » demande une relance ; une extinction Windows
        // applique le paquet sans rouvrir l'application.
        _updateService?.ApplyPendingOnExit(_restartAfterUpdate);
        // C5 (audit 29/07, §7.14.4) : tuer tout arbre d'agent cmd→node→CLI encore vivant.
        // Sans ce vidage, quitter pendant une action de 10-112 s laisse le CLI et ses
        // connecteurs MCP orphelins. Statique, donc sans `?.` : aucune instance à sonder.
        ClaudeCodeAgent.KillLiveProcesses();
        _settingsWindow?.Close();
        _favoritesWindow?.Close();      // §7.17.3 : palette éventuellement ouverte
        _updateWindow?.Close();         // §12.5 : proposition éventuellement ouverte
        PowerHudWindow.CloseShared();   // §7.16.5 : instance partagée, créée à la demande
        _bubbles?.CloseAll();   // §7.9.6 : aucune persistance, l'historique joue ce rôle
        CloseAttachmentPreview();   // §7.13.9 : aperçu éventuellement ouvert
        _badge?.Close();
        _escapeHook?.Dispose();
        _wheelHook?.Dispose();
        _ctrlTapHook?.Dispose();   // §7.17.1 : hook clavier permanent
        _powerMonitor?.Dispose();
        _pipeServer?.Dispose();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _tray = null;
        _session?.Dispose();
        _capture?.Dispose();
        _engine?.Dispose();
        _devices?.Dispose();
        _sounds?.Dispose();
        _speech?.Dispose();     // §7.20 : coupe la lecture en cours et rend le périphérique
        _state?.Dispose();
        if (_createdMutex)
        {
            try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        }
        _singleInstanceMutex?.Dispose();
        _log?.Dispose();
        _log = null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Filet de sécurité si l'arrêt vient d'ailleurs que du menu Quitter.
        // `ExitApplication` a déjà mis `_log` à null après l'avoir vidé : cette ligne
        // n'apparaît donc QUE si l'arrêt est passé à côté de lui (§10.3).
        _log?.Info($"— Arrêt de Vox2AI — (sortie par OnExit, code {e.ApplicationExitCode})");
        // C3 (audit 29/07) : rejouer le démontage complet si aucune autre porte ne l'a fait
        // (le drapeau le neutralise sinon). Avant, OnExit ne disposait que `_tray` et `_log`,
        // laissant capture, hooks, cran de puissance et MAJ Velopack en plan sur un arrêt
        // Windows.
        TeardownOnce();
        base.OnExit(e);
    }
}

