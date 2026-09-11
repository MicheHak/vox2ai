// Core/TranscriptionSession.cs — orchestration d'une session de dictée :
// machine à états (§4.3), limites de durée (§4.4), VAD par blocs de 512 (§5.4),
// segments accumulés puis restitués en une seule fois (§5.6). En dictée continue
// (§7.19), une session EST une phrase : App relance une veille après chaque livraison.
using System.Diagnostics;
using SherpaOnnx;
using VoxLocal.Models;
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>Devenir du texte final (§7.9.1) — décide si une bulle de note est due.</summary>
public enum TextDelivery
{
    None,           // texte vide, session annulée, ou aucune remise demandée
    Injected,       // collé dans la fenêtre cible (§8)
    NoTarget,       // aucune cible : bureau, barre des tâches, ou pas de champ focalisé (§7.9.2)
    TargetLost,     // cible disparue ou irrécupérable pendant la dictée (§8.6)
}

/// <param name="AiCorrected">§7.15, §7.18.11 — la correction automatique a RÉELLEMENT
/// remplacé le texte de cette dictée. Faux quand le mode est éteint, quand la garde
/// <see cref="AiRewriteService.ShouldAutoCorrect"/> a refusé, et quand l'appel a échoué :
/// le fail-open rend le texte d'origine, qui n'a alors rien à annoncer. C'est ce drapeau,
/// et lui seul, qui pose la marque du prestataire sur le bandeau d'une dictée — sans quoi
/// une transcription 100 % locale porterait le logo de quelqu'un.</param>
/// <param name="SessionId">§5.6.1, contrat 2 (AST-01) — identifiant IMMUABLE de la session
/// qui publie ce résultat, réservé dans <c>TryStart</c> avant qu'un callback du démarrage
/// puisse survenir. Un consommateur ne retient un résultat que si l'identifiant est LE SIEN :
/// jamais sur « une session est active », jamais sur « je suis abonné » — c'est ainsi que le
/// texte d'une dictée humaine partait chez un appelant MCP. Le défaut <c>0</c> ne désigne
/// aucune session : un résultat fabriqué sans identifiant n'appartient à personne, et une
/// attente en cours ne peut donc jamais le prendre pour le sien.</param>
public sealed record SessionResult(
    string Text, double AudioSeconds, bool Cancelled, string? Notice,
    TextDelivery Delivery = TextDelivery.None, bool AiCorrected = false, long SessionId = 0);

public sealed class TranscriptionSession : IDisposable, IDictationSession
{
    // §4.4 — délai de silence initial avant l'abandon « Aucune parole détectée ».
    // Défaut dictée manuelle : 15 s. Rendu paramétrable au lot 14 : les sessions
    // MCP passent 45 s, le temps que l'utilisateur lise la question de l'agent
    // et réfléchisse avant de parler (piège n°2 du plan LOT 14).
    private const int DefaultInitialSilenceTimeoutMs = 15_000;
    private const int MaxSessionMs = 55_000;              // §4.4 — < capacité de l'anneau (60 s)
    private const int VadBlockSize = 512;                 // §5.4 — exactement 512 échantillons

    // Qualité (v1.2, test terrain) : redécodage intégral en fin de session pour
    // une ponctuation cohérente, et rembourrage des segments pour ne pas rogner
    // les mots courts aux frontières (§5.6).
    private const int FullRedecodeMaxSeconds = 20;
    private const int SegmentPadPreMs = 250;
    private const int SegmentPadPostMs = 150;

    // §7.19.5 — rognage de veille (dictée continue) : au-delà de 30 s d'audio accumulé
    // sans parole, seule la queue de 1,5 s est conservée — latence de détection du VAD
    // (~300 ms) + amont de 0,5 s du redécodage intégral, marge comprise.
    private const int StandbyTrimThresholdSamples = 30 * SpeechEngine.SampleRate;
    private const int StandbyKeepSamples = 3 * SpeechEngine.SampleRate / 2;

    private readonly Logger _log;
    private readonly StateMachine _state;
    private readonly AudioCapture _capture;
    private readonly AudioDeviceManager _devices;
    private readonly SpeechEngine _engine;
    private readonly SettingsService _settings;
    private readonly TextInjector _injector;
    private readonly HistoryService _history;
    private IntPtr _targetWindow;
    private bool _clipboardFallback;
    // §7.9.2 : sonde « y a-t-il un champ de saisie ? », lancée par l'appelant au
    // démarrage et consommée en fin de session. null = pas de sonde → on injecte
    // (comportement v1.2 : sessions MCP, fenêtre de debug).
    private Task<bool>? _targetHasTextInput;
    // lot 14 : paramètres de session portés par TryStart. Valeurs par défaut =
    // comportement de la dictée manuelle inchangé.
    private int _initialSilenceMs = DefaultInitialSilenceTimeoutMs;
    private bool _forceAutoStop;   // force l'arrêt sur silence même si AutoStopEnabled=false (sessions MCP)
    // Lot 17 : une dictée qui sert de CONSIGNE (instruction de retouche IA, §7.12) n'est
    // pas une transcription de l'utilisateur — « mets ça au passé » n'a rien à faire
    // dans l'historique des dictées. Les réponses MCP (lot 14) y restent, elles : ce
    // sont de vraies phrases de l'utilisateur, qu'il peut vouloir récupérer.
    private bool _addToHistory = true;
    // lot 16 : mode de post-traitement de la session (§3). Résolu au démarrage depuis
    // le paramètre optionnel de TryStart, ou à défaut TranscriptionSettings.DefaultMode.
    private TranscriptionMode _mode = TranscriptionMode.Prompt;
    // Lot 20 (§7.15) : correcteur IA, ATTACHÉ après construction — App crée le service
    // de retouche bien après la session (§7.15.6, piège 4). null = pas de correction,
    // et c'est un état normal : tests d'intégration, `--transcribe`, fenêtre de debug.
    private AiRewriteService? _aiCorrector;
    // Annule l'appel réseau de la correction quand Échap tombe pendant Processing
    // (§7.15.6, piège 1) : sans lui, la fin de session attendrait le délai entier.
    private CancellationTokenSource? _sessionCts;
    // §7.15.6, piège 7 : une clé refusée est un échec RÉPARABLE, donc on le dit — mais
    // une seule fois par exécution. Le répéter à chaque dictée serait le même défaut
    // que celui d'Annexe D 82, à la cadence de la parole.
    private bool _keyNoticeShown;

    /// <summary>§7.18.11 — la correction automatique a remplacé le texte de la session en
    /// cours. Porté jusqu'au <see cref="SessionResult"/>, où la bulle le lit pour poser (ou
    /// non) la marque du prestataire sur son bandeau.</summary>
    private bool _aiCorrected;

    private readonly object _vadGate = new();
    private VoiceActivityDetector? _vad;
    private readonly float[] _block = new float[VadBlockSize];
    private int _blockFill;

    private readonly object _segmentsGate = new();
    private readonly List<string> _segments = new();
    private Task _decodeChain = Task.CompletedTask;

    // Pseudo-streaming (§5.5) : boucle des décodages partiels
    private Thread? _partialThread;
    private volatile bool _partialLoopStop;
    private int _partialBusy;                 // Interlocked : tick ignoré si décodage en cours
    private long _currentSegmentStart;        // début (échantillons session) du segment ouvert

    private long _sessionSamples;
    private long _lastSpeechSample;
    private long _firstSpeechSample = -1;
    private bool _speechSeen;
    // §7.19.5 — indice GLOBAL du premier échantillon encore présent dans _sessionAudio.
    // N'avance que par le rognage de veille du mode continu ; 0 en mode normal, donc
    // « position tampon = indice global − _audioBase » y est l'identité (non-régression).
    private long _audioBase;
    private float _maxRms;   // diagnostic : niveau micro maximal observé (§10.3, métrique)

    // Audio complet de la session (≤ 56 s, ~3,6 Mo) : sert au redécodage intégral
    // et au rembourrage des segments. Jamais écrit sur disque, effacé à chaque
    // fin de session (§10.2). Protégé par _vadGate.
    private readonly float[] _sessionAudio = new float[(MaxSessionMs / 1000 + 2) * SpeechEngine.SampleRate];
    private int _stopRequested;   // Interlocked : une seule fin de session
    private bool _cancelled;
    private string? _endNotice;

    // §C1 (Annexe D 144) : signalé à la toute fin de FinalizeSession (dans son finally).
    // Dispose l'attend — borné à ~2 s, HORS de tout verrou — avant de libérer le VAD et de
    // rendre la main à App, qui disposera ensuite le moteur. Sans ça, « Quitter » pendant
    // Processing rendrait la main pendant qu'un décodage est encore en vol, et
    // SpeechEngine.Dispose libérerait le recognizer natif sous ses pieds. Initialement
    // signalé : aucune session en cours à attendre.
    private readonly ManualResetEventSlim _finalized = new(initialState: true);

    public TranscriptionSession(
        Logger log,
        StateMachine state,
        AudioCapture capture,
        AudioDeviceManager devices,
        SpeechEngine engine,
        SettingsService settings,
        TextInjector injector,
        HistoryService history)
    {
        _log = log;
        _state = state;
        _capture = capture;
        _devices = devices;
        _engine = engine;
        _settings = settings;
        _injector = injector;
        _history = history;
    }

    /// <summary>Texte accumulé (segments décodés) — thread d'arrière-plan, marshaler côté UI.</summary>
    public event Action<string>? AccumulatedTextChanged;

    /// <summary>Aperçu provisoire (accumulé, provisoire du segment en cours) —
    /// thread des partiels, marshaler côté UI (§5.5.1).</summary>
    public event Action<string, string>? PartialTextChanged;

    /// <summary>Fin de session — thread d'arrière-plan, marshaler côté UI.</summary>
    public event Action<SessionResult>? SessionEnded;

    /// <summary>§7.15.6, piège 4 — attache APRÈS construction, jamais par le
    /// constructeur : dans <c>App</c>, la session existe bien avant le service de
    /// retouche. Ne pas l'appeler laisse la session dans son comportement d'avant le
    /// lot 20, ce dont dépendent les tests et <c>--transcribe</c>.</summary>
    public void AttachAiCorrector(AiRewriteService corrector) => _aiCorrector = corrector;

    public bool IsActive { get; private set; }

    // §5.6.1, contrat 1 (AST-01) — compteur de sessions du processus. Monotone, jamais
    // remis à zéro, jamais réutilisé : deux sessions successives ne peuvent pas porter le
    // même identifiant, même après une erreur de démarrage. Statique parce que rien
    // n'interdit deux TranscriptionSession dans un même processus (--transcribe, tests) :
    // un identifiant doit rester unique de bout en bout, y compris entre elles.
    private static long _sessionIdSequence;
    private long _currentSessionId;

    /// <summary>§5.6.1, contrat 1 — identifiant IMMUABLE de la session en cours (0 tant
    /// qu'aucune n'a démarré). Réservé en tête de <see cref="TryStart"/>, AVANT l'ouverture
    /// du micro et avant le premier worker : tout ce qui peut publier un événement connaît
    /// déjà le sien. Il ne dépend d'aucun champ que <c>TryStart</c> réinitialise, et il ne
    /// change pas quand la session s'achève — c'est ce qui permet à une annulation différée
    /// de constater qu'elle vise une session qui n'est plus là (§5.6.1, contrat 3).</summary>
    public long CurrentSessionId => Interlocked.Read(ref _currentSessionId);

    /// <summary>
    /// §7.11.3 — cette dictée est-elle une CONSIGNE adressée à l'IA (« mets ça au
    /// passé ») plutôt qu'une transcription destinée à un document ?
    ///
    /// C'est exactement l'inverse d'<c>addToHistory</c>, et ce n'est pas un raccourci
    /// d'écriture : le drapeau porte ce sens-là depuis le §7.12.3 (une consigne n'a rien
    /// à faire dans l'historique) et le §7.15 s'en sert déjà pour ne pas faire corriger
    /// les instructions. Une définition, trois lecteurs — un drapeau « mode action »
    /// séparé finirait par en diverger.
    ///
    /// Les réponses MCP du lot 14 en sont exclues (<c>addToHistory: true</c>), et c'est
    /// le bon verdict : répondre à la question d'un agent, c'est dicter une vraie phrase.
    /// </summary>
    public bool IsInstruction => !_addToHistory;

    /// <summary>§7.19 — la session en cours est une session de dictée continue (veille
    /// sans délai initial, phrase livrée sur silence, relance par App). Lu par le badge
    /// pour rester CALME en veille (§7.19.3) : aucune horloge d'animation.</summary>
    public bool IsContinuous { get; private set; }

    /// <summary>
    /// Démarre une session. targetWindow : fenêtre au premier plan au moment du
    /// déclenchement (§8.6) — IntPtr.Zero pour une dictée sans injection.
    /// clipboardFallbackIfNoTarget : sans cible, copier le texte final dans le
    /// presse-papiers et le signaler (déclenchement via l'icône) ; false pour la
    /// fenêtre de debug, qui affiche elle-même le texte.
    /// initialSilenceTimeoutMs : délai d'abandon si aucune parole n'est détectée
    /// (null = défaut §4.4, 15 s ; lot 14 : 45 s pour les appels MCP, le temps de
    /// lire la question). forceAutoStop : termine la session sur silence même si
    /// l'utilisateur a désactivé l'arrêt automatique (obligatoire pour les
    /// sessions MCP, sinon l'agent attend jusqu'à MaxSessionMs — piège n°3).
    /// mode : mode de post-traitement du transcript (lot 16, §3) — null = défaut
    /// utilisateur (TranscriptionSettings.DefaultMode). Les sessions MCP passent Prompt.
    /// targetHasTextInput : sonde §7.9.2 lancée par l'appelant sur targetWindow.
    /// null = pas de sonde, on injecte comme en v1.2.
    /// continuous : §7.19 — session de dictée continue : veille sans délai initial,
    /// arrêt sur silence forcé (frontière de phrase), plafond compté depuis la première
    /// parole, rognage de veille, cible refixée par Retarget au début de la phrase.
    /// </summary>
    public bool TryStart(IntPtr targetWindow, bool clipboardFallbackIfNoTarget, out string? error,
                         int? initialSilenceTimeoutMs = null, bool forceAutoStop = false,
                         TranscriptionMode? mode = null, Task<bool>? targetHasTextInput = null,
                         bool addToHistory = true, bool continuous = false)
    {
        error = null;
        if (IsActive)
        {
            error = "Une session est déjà en cours.";
            return false;
        }
        if (!_engine.IsLoaded)
        {
            error = _engine.LoadFailureMessage ?? "Le moteur de reconnaissance n'est pas encore chargé.";
            return false;
        }

        var resolution = _devices.Resolve(_settings.Current.Audio);   // §5.1.3
        if (resolution.Device is null)
        {
            error = "Aucun micro détecté.";
            _state.TryTransition(AppState.Error, "aucun micro");
            return false;
        }
        if (resolution.Kind == DeviceResolutionKind.ByNameIdUpdated)
            _settings.Save();

        // §7.11.3 : AVANT la transition, et seul de tout le bloc de réinitialisation à
        // devoir l'être. Le badge lit `IsInstruction` SUR l'événement d'état pour choisir
        // sa roue de teintes : affecté quatre lignes plus bas comme les autres, il peindrait
        // la session PRÉCÉDENTE — une dictée ordinaire suivant une retouche partirait en
        // orange, et inversement (Annexe D 121).
        _addToHistory = addToHistory;

        if (!_state.TryTransition(AppState.Listening, "début de session"))
        {
            error = $"État courant incompatible ({_state.State}).";
            return false;
        }

        // §5.6.1, contrat 1 : l'identifiant est réservé ICI — avant l'ouverture du micro,
        // avant le fil des partiels, avant le moindre champ réarmé ci-dessous. Tout ce qui
        // publiera un événement pour cette session connaît déjà son identifiant, et une
        // publication attardée de la session précédente porte encore l'ancien.
        Interlocked.Exchange(ref _currentSessionId, Interlocked.Increment(ref _sessionIdSequence));

        // Réinitialisation complète
        _targetWindow = targetWindow;
        _clipboardFallback = clipboardFallbackIfNoTarget;
        _targetHasTextInput = targetHasTextInput;
        _initialSilenceMs = initialSilenceTimeoutMs ?? DefaultInitialSilenceTimeoutMs;
        // §7.19.4 : en continu, le silence est la frontière de phrase — arrêt forcé,
        // même mécanisme que les sessions MCP du lot 14.
        _forceAutoStop = forceAutoStop || continuous;
        IsContinuous = continuous;
        _audioBase = 0;
        _mode = mode ?? _settings.Current.Transcription.DefaultMode;
        lock (_segmentsGate) _segments.Clear();
        _decodeChain = Task.CompletedTask;
        _blockFill = 0;
        _sessionSamples = 0;
        _lastSpeechSample = 0;
        _firstSpeechSample = -1;
        _speechSeen = false;
        _maxRms = 0f;
        _stopRequested = 0;
        _cancelled = false;
        _aiCorrected = false;   // §7.18.11 : par session, comme tout ce qui précède
        _endNotice = resolution.UserNotice;
        // Jeton neuf à chaque session (§7.15.6, piège 1). L'ancien est libéré ici, où
        // IsActive est faux : personne ne peut plus l'annuler.
        _sessionCts?.Dispose();
        _sessionCts = new CancellationTokenSource();
        lock (_vadGate)
        {
            _vad?.Dispose();
            _vad = _engine.CreateVad(_settings.Current.Audio.SilenceDurationMs);
        }

        _currentSegmentStart = 0;
        _partialLoopStop = false;
        _partialBusy = 0;

        _capture.SamplesAvailable += OnSamples;
        _capture.CaptureStopped += OnCaptureLost;
        try
        {
            _capture.Start(resolution.Device);
        }
        catch (Exception ex)
        {
            _capture.SamplesAvailable -= OnSamples;
            _capture.CaptureStopped -= OnCaptureLost;
            _log.Error("Échec du démarrage de la capture", ex);
            _state.TryTransition(AppState.Idle, "échec de capture");
            // §13 (audit 29/07, S3) : libellé français fixe à l'écran — le champ `Error`
            // de fin de session n'embarque plus `ex.Message` (notification + toasts de
            // bulle en dérivent) ; le détail part au journal ci-dessus, filtré par S2 (§10.3).
            error = "Impossible d'ouvrir le micro.";
            return false;
        }

        // §5.5.1 : boucle partielle sur thread dédié en BelowNormal — jamais en
        // concurrence avec le décodage final. Désactivée si l'utilisateur a coupé
        // l'aperçu ou en mode mémoire réduite (§5.5.3).
        if (_settings.Current.Transcription.ShowPartialText &&
            !_settings.Current.Transcription.LowMemoryMode)
        {
            _partialThread = new Thread(PartialLoop)
            {
                IsBackground = true,
                Priority = ThreadPriority.BelowNormal,
                Name = "VoxLocal.Partials",
            };
            _partialThread.Start();
        }

        IsActive = true;
        _log.Info("Session de dictée démarrée.");
        return true;
    }

    /// <summary>
    /// Boucle des décodages partiels (§5.5.1) — affichage seulement, jamais la
    /// source de vérité. Garde-fou de durée : 400 ms jusqu'à 12 s de parole,
    /// 1 000 ms jusqu'à 25 s, désactivée au-delà (dégradation silencieuse).
    /// </summary>
    private void PartialLoop()
    {
        while (!_partialLoopStop && _stopRequested == 0)
        {
            long speechMs = 0;
            if (_speechSeen && _firstSpeechSample >= 0)
                speechMs = (_sessionSamples - _firstSpeechSample) * 1000 / SpeechEngine.SampleRate;

            int interval = speechMs < 12_000
                ? _settings.Current.Transcription.PartialIntervalMs
                : speechMs < 25_000 ? 1000 : -1;

            Thread.Sleep(interval < 0 ? 500 : interval);
            if (_partialLoopStop || _stopRequested != 0) break;
            if (!_speechSeen || interval < 0) continue;

            // Non-réentrance : tick ignoré, jamais mis en file (§5.5.1)
            if (Interlocked.CompareExchange(ref _partialBusy, 1, 0) != 0) continue;
            try
            {
                // §5.5.1 (P4) : sous _vadGate on ne LIT que les bornes du segment
                // ouvert ; l'allocation et la copie (jusqu'à ~1,9 Mo à 30 s) se font
                // DEHORS. Sûr : _sessionAudio n'est écrit que vers l'avant, au-delà de
                // `end`, donc la tranche [start ; end) est stable une fois les bornes
                // figées, et le verrou ne couvre plus la copie (qui retardait le
                // callback WASAPI → DiscardOnBufferOverflow).
                // §7.19.5 : le rognage de veille réécrit le tampon, mais UNIQUEMENT tant
                // qu'aucune parole n'est vue — or ce bloc n'est atteint qu'après la
                // première parole (garde ci-dessus), et _speechSeen bascule sous _vadGate :
                // une fois les bornes figées ici, plus aucun rognage n'est possible.
                long start, end, audioBase;
                lock (_vadGate)
                {
                    audioBase = _audioBase;
                    start = Math.Max(audioBase, _currentSegmentStart);
                    end = Math.Min(_sessionSamples, audioBase + _sessionAudio.Length);
                }
                float[]? chunk = CopyPartialChunk(_sessionAudio, start - audioBase, end - audioBase);
                if (chunk is null) continue;

                string? partial = _engine.DecodePartial(chunk);
                if (partial is { Length: > 0 } && _stopRequested == 0 && !_partialLoopStop)
                {
                    string accumulated;
                    lock (_segmentsGate)
                        accumulated = string.Join(" ", _segments);
                    PartialTextChanged?.Invoke(accumulated, partial);
                }
            }
            catch (Exception ex)
            {
                _log.Error("Échec d'un décodage partiel", ex);
            }
            finally
            {
                Interlocked.Exchange(ref _partialBusy, 0);
            }
        }
    }

    /// <summary>
    /// Copie la tranche [start ; end) de l'audio de session pour un décodage partiel,
    /// ou null si le segment ouvert fait moins de 0,5 s (§5.5.1). Fonction PURE, appelée
    /// HORS de _vadGate (P4) : les bornes sont figées sous verrou, l'allocation et la
    /// copie restent dehors — _sessionAudio n'étant écrit que vers l'avant, [start ; end)
    /// est stable. Des bornes inversées (segment ouvert au-delà de _sessionSamples)
    /// donnent une longueur négative, donc null : jamais d'exception sur le fil audio.
    /// </summary>
    internal static float[]? CopyPartialChunk(float[] sessionAudio, long start, long end)
    {
        int length = (int)(end - start);
        if (length < SpeechEngine.SampleRate / 2) return null;   // moins de 0,5 s
        var chunk = new float[length];
        Array.Copy(sessionAudio, (int)start, chunk, 0, length);
        return chunk;
    }

    /// <summary>
    /// Compaction bornée du Large Object Heap, UNE fois en fin de session (§5.5.1, P3).
    /// La boucle des partiels alloue par tick un <c>new float[length]</c> croissant qui,
    /// passé ~85 Ko, part sur le LOH non compacté par défaut : la fragmentation classique.
    /// L'allocation par tick reste imposée par l'API (<c>AcceptWaveform</c> consomme le
    /// tableau entier — le « buffer réutilisé » est une impasse), donc on traite la
    /// fragmentation résiduelle, pas la cause. Armer <c>CompactOnce</c> puis un
    /// <c>GC.Collect()</c> bloquant gen2 déclenche la compaction ; le runtime remet ensuite
    /// le mode à <c>Default</c> de lui-même. Appelée HORS de _vadGate et après l'
    /// <c>Array.Clear</c> du buffer audio — jamais sur le chemin chaud (un GC bloquant sous
    /// le verrou du fil audio serait un contresens).
    /// </summary>
    internal static void CompactLohOnce()
    {
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
            System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect();
    }

    /// <summary>
    /// §7.19.5 — rognage de veille. Si l'audio accumulé depuis <paramref name="audioBase"/>
    /// atteint <paramref name="thresholdSamples"/>, ne conserve que la queue de
    /// <paramref name="keepSamples"/> — recopiée en tête du tampon (Array.Copy gère le
    /// recouvrement) — et rend la nouvelle base ; sinon rend la base inchangée, tampon
    /// intact. Appeler sous _vadGate, et JAMAIS après la première parole : la queue ne
    /// couvre que la latence de détection du VAD (~300 ms) et l'amont de 0,5 s du
    /// redécodage intégral (§5.6).
    /// </summary>
    internal static long ApplyStandbyTrim(float[] audio, long audioBase, long sessionSamples,
                                          long thresholdSamples, long keepSamples)
    {
        long filled = sessionSamples - audioBase;
        if (filled < thresholdSamples) return audioBase;
        long newBase = sessionSamples - keepSamples;
        Array.Copy(audio, (int)(newBase - audioBase), audio, 0, (int)keepSamples);
        return newBase;
    }

    /// <summary>§7.19.7 — la relance du mode continu tient en une conjonction : mode
    /// encore armé, réglage encore coché, session non annulée. Échap, la suspension
    /// système et le désarmement passent tous par l'annulation ou par le drapeau
    /// d'armement — il n'y a AUCUN autre canal d'arrêt à connaître ici.</summary>
    internal static bool ShouldRearmContinuous(bool armed, bool settingEnabled, bool cancelled)
        => armed && settingEnabled && !cancelled;

    /// <summary>Fin volontaire (raccourci au lot 6, bouton en attendant). Immédiate : le VAD est forcé.</summary>
    public void RequestStop()
    {
        if (!IsActive) return;
        EndSession(_speechSeen ? null : "Aucune parole détectée", decode: _speechSeen, "arrêt demandé");
    }

    /// <summary>Annulation (Échap au lot 12) : audio et accumulateur jetés, rien n'est
    /// restitué (§5.6). notice null = annulation SILENCIEUSE — désarmement de la dictée
    /// continue depuis la veille (§7.19.2) : aucun avis à montrer, l'utilisateur vient
    /// d'éteindre le mode lui-même.</summary>
    public void Cancel(string? notice = "Dictée annulée")
    {
        if (!IsActive) return;
        _cancelled = true;
        // §7.15.6, piège 1 : abandonner l'appel de correction s'il est en cours — Échap
        // pendant Processing doit rendre la main tout de suite, pas au bout du délai.
        // Le catch couvre la course avec la libération du jeton en fin de session.
        try { _sessionCts?.Cancel(); } catch (ObjectDisposedException) { }
        EndSession(notice, decode: false, "annulation");
    }

    /// <summary>
    /// §5.6.1, contrat 3 — annulation CIBLÉE : n'annule que si la session en cours est
    /// bien <paramref name="sessionId"/>. Une annulation postée en différé
    /// (<c>Dispatcher.BeginInvoke</c> : abandon d'un appel d'outil, dépassement de délai)
    /// peut s'exécuter longtemps après son émission — assez tard pour que la session visée
    /// soit finie et qu'une AUTRE ait démarré. Sans cette garde, l'annulation d'une demande
    /// abandonnée coupait la dictée suivante, celle d'un humain qui n'a rien demandé.
    /// </summary>
    public void CancelSession(long sessionId, string? notice = "Dictée annulée")
    {
        if (CurrentSessionId != sessionId)
        {
            // §13 : un identifiant de session n'est pas une donnée utilisateur.
            _log.Info($"Annulation tardive ignorée : la session {sessionId} n'est plus la session en cours.");
            return;
        }
        Cancel(notice);
    }

    /// <summary>
    /// §7.19.6 — dictée continue : fixe la cible d'injection au début de la PHRASE
    /// (transition Listening → Speaking, observée par App sur le thread UI). La
    /// livraison n'arrive jamais moins d'AutoStopSilenceMs plus tard, et le passage
    /// par Task.Run de la finalisation publie l'écriture : la course est théorique.
    /// </summary>
    public void Retarget(IntPtr targetWindow, Task<bool>? targetHasTextInput)
    {
        if (!IsActive || _stopRequested != 0) return;
        _targetWindow = targetWindow;
        _targetHasTextInput = targetHasTextInput;
    }

    // ─── Thread audio ────────────────────────────────────────────────────────

    private void OnSamples(float[] buffer, int count)
    {
        if (_stopRequested != 0) return;

        float rms = _capture.RmsLevel;
        if (rms > _maxRms) _maxRms = rms;

        lock (_vadGate)
        {
            var vad = _vad;
            if (vad is null) return;

            // Copie dans l'audio de session (redécodage final + rembourrage).
            // §7.19.5 : les indices restent GLOBAUX, la position tampon est
            // « indice − _audioBase » (identité en mode normal, base 0).
            long fillPos = _sessionSamples - _audioBase;
            if (fillPos < _sessionAudio.Length)
            {
                int toCopy = (int)Math.Min(count, _sessionAudio.Length - fillPos);
                Array.Copy(buffer, 0, _sessionAudio, (int)fillPos, toCopy);
            }

            int index = 0;
            while (index < count)
            {
                int take = Math.Min(VadBlockSize - _blockFill, count - index);
                Array.Copy(buffer, index, _block, _blockFill, take);
                _blockFill += take;
                index += take;

                if (_blockFill == VadBlockSize)   // exactement 512, jamais autre chose (§5.4)
                {
                    vad.AcceptWaveform(_block);
                    _blockFill = 0;

                    if (vad.IsSpeechDetected())
                    {
                        _lastSpeechSample = _sessionSamples + index;
                        if (!_speechSeen)
                        {
                            _speechSeen = true;
                            // La parole réelle a commencé un peu avant la détection :
                            // le redécodage intégral part 0,5 s en amont.
                            _firstSpeechSample = Math.Max(0,
                                _sessionSamples + index - SpeechEngine.SampleRate / 2);
                            _currentSegmentStart = _firstSpeechSample;
                            _state.TryTransition(AppState.Speaking,
                                $"parole détectée (RMS {_capture.RmsLevel:F3})");
                        }
                    }
                }
            }
            // §5.5.1 (P4) : les segments clos sont drainés UNE fois par lot de blocs,
            // après la boucle — jamais par bloc de 512. `AcceptWaveform` reste sérialisé
            // (§5.4) et le drain reste sous _vadGate (vad.Front/Pop) ; comme _sessionSamples
            // n'est incrémenté qu'ensuite, ExtractPaddedLocked voit le même « disponible »
            // qu'avant, donc l'extraction rembourrée est identique.
            DrainClosedSegmentsLocked(vad);
            _sessionSamples += count;

            // §7.19.5 : rognage de veille — en continu, tant qu'aucune parole n'est vue,
            // seule la queue de StandbyKeepSamples est conservée. Cesse dès la première
            // parole ; la queue couvre la latence de détection du VAD et l'amont du
            // redécodage intégral, donc rien d'utile n'est jamais rogné.
            if (IsContinuous && !_speechSeen)
                _audioBase = ApplyStandbyTrim(_sessionAudio, _audioBase, _sessionSamples,
                    StandbyTrimThresholdSamples, StandbyKeepSamples);
        }

        EvaluateTimeouts();
    }

    /// <summary>Segments clos par le VAD (pause de SilenceDurationMs ou 30 s de parole, §5.6).</summary>
    private void DrainClosedSegmentsLocked(VoiceActivityDetector vad)
    {
        while (!vad.IsEmpty())
        {
            var segment = vad.Front();
            // Rembourrage 250/150 ms depuis l'audio de session : le VAD rogne
            // l'attaque des mots courts en début de segment (v1.2, test terrain).
            var samples = ExtractPaddedLocked(segment.Start, segment.Samples.Length) ?? segment.Samples;
            // Le segment ouvert suivant commence après celui-ci (boucle partielle, §5.5.1)
            _currentSegmentStart = (long)segment.Start + segment.Samples.Length;
            vad.Pop();

            if (_stopRequested == 0 && _speechSeen)
                _state.TryTransition(AppState.Speaking,
                    $"segment clos ({samples.Length / (double)SpeechEngine.SampleRate:F1} s)");
            QueueSegmentDecode(samples);
        }
    }

    /// <summary>Extrait [début-250 ms ; fin+150 ms] depuis l'audio de session — indices
    /// GLOBAUX, le tampon commençant à _audioBase (§7.19.5). Appeler sous _vadGate.</summary>
    private float[]? ExtractPaddedLocked(long segmentStart, int segmentLength)
    {
        long availableEnd = Math.Min(_sessionSamples, _audioBase + _sessionAudio.Length);
        if (segmentStart < _audioBase || segmentStart >= availableEnd) return null;

        int pre = SpeechEngine.SampleRate * SegmentPadPreMs / 1000;
        int post = SpeechEngine.SampleRate * SegmentPadPostMs / 1000;
        long start = Math.Max(_audioBase, segmentStart - pre);
        long end = Math.Min(availableEnd, segmentStart + segmentLength + post);
        int length = (int)(end - start);
        if (length <= 0) return null;

        var result = new float[length];
        Array.Copy(_sessionAudio, (int)(start - _audioBase), result, 0, length);
        return result;
    }

    /// <summary>
    /// Décodage des segments clos pendant que la session continue : sérialisé en
    /// FIFO par chaînage de tâches (§5.6) — jamais deux décodages concurrents.
    /// </summary>
    private void QueueSegmentDecode(float[] samples)
    {
        _decodeChain = _decodeChain.ContinueWith(_ =>
        {
            try
            {
                var sw = Stopwatch.StartNew();
                string text = _engine.DecodeFinal(samples);
                // §10.3 : métriques uniquement, jamais le texte transcrit
                _log.Info($"Segment décodé : {samples.Length / (double)SpeechEngine.SampleRate:F1} s " +
                          $"d'audio → {text.Length} caractères en {sw.ElapsedMilliseconds} ms");
                if (text.Length > 0)
                {
                    string accumulated;
                    lock (_segmentsGate)
                    {
                        _segments.Add(text);
                        accumulated = string.Join(" ", _segments);
                    }
                    AccumulatedTextChanged?.Invoke(accumulated);
                }
            }
            catch (Exception ex)
            {
                _log.Error("Échec du décodage d'un segment", ex);
            }
        }, TaskScheduler.Default);
    }

    /// <summary>Limites de durée (§4.4), mesurées en échantillons — insensible aux aléas d'horloge.</summary>
    private void EvaluateTimeouts()
    {
        if (_stopRequested != 0) return;

        long elapsedMs = _sessionSamples * 1000 / SpeechEngine.SampleRate;

        if (!_speechSeen)
        {
            // §7.19.4 : en veille continue, aucun délai initial — on attend la parole.
            if (IsContinuous) return;
            if (elapsedMs >= _initialSilenceMs)
                EndSession("Aucune parole détectée", decode: false,
                    $"silence initial ({_initialSilenceMs / 1000} s)");
            return;
        }

        // §7.19.4 : en continu, le plafond borne la PHRASE — compté depuis la première
        // parole, la veille qui précède ne compte pas. À l'échéance, la livraison a lieu
        // et la relance (App, §7.19.7) poursuit : on ne s'arrête plus, on tranche.
        long cappedMs = IsContinuous
            ? (_sessionSamples - Math.Max(0, _firstSpeechSample)) * 1000 / SpeechEngine.SampleRate
            : elapsedMs;
        if (cappedMs >= MaxSessionMs)
        {
            EndSession("Dictée trop longue", decode: true, "durée maximale de session (55 s)");
            return;
        }

        var transcription = _settings.Current.Transcription;
        // lot 14 : une session MCP (forceAutoStop) doit toujours pouvoir se
        // terminer d'elle-même sur silence, même si l'utilisateur a désactivé
        // l'arrêt automatique pour sa dictée manuelle (piège n°3 du plan LOT 14).
        if (transcription.AutoStopEnabled || _forceAutoStop)
        {
            long silenceMs = (_sessionSamples - _lastSpeechSample) * 1000 / SpeechEngine.SampleRate;
            if (silenceMs >= transcription.AutoStopSilenceMs)
                EndSession(null, decode: true, "arrêt automatique (silence)");
        }
    }

    // ─── Fin de session ──────────────────────────────────────────────────────

    private void OnCaptureLost(Exception? ex)
    {
        // §5.1.5 : périphérique retiré pendant la dictée → arrêt propre,
        // transcription de l'audio déjà capturé.
        EndSession("Micro déconnecté — transcription de l'audio capturé",
            decode: _speechSeen, "périphérique perdu");
    }

    private void EndSession(string? notice, bool decode, string reason)
    {
        if (Interlocked.Exchange(ref _stopRequested, 1) != 0) return;
        if (notice is not null) _endNotice = notice;

        // §C1 : une (seule) fin de session commence — Dispose devra désormais attendre
        // FinalizeSession avant de rendre la main. Réarmé ici, sous la garde _stopRequested.
        _finalized.Reset();

        // §5.5.2 : la boucle partielle est arrêtée immédiatement pour libérer
        // le CPU au profit du décodage final.
        _partialLoopStop = true;

        // Détachement immédiat — possiblement appelé depuis le thread audio :
        // l'arrêt effectif de la capture se fait sur un thread de travail
        // (StopRecording depuis DataAvailable provoquerait un interblocage).
        _capture.SamplesAvailable -= OnSamples;
        _capture.CaptureStopped -= OnCaptureLost;

        if (decode)
            _state.TryTransition(AppState.Processing, reason);
        else
            _log.Info($"Fin de session sans décodage ({reason}).");

        Task.Run(() => FinalizeSession(decode));
    }

    private void FinalizeSession(bool decode)
    {
        try
        {
            _partialThread?.Join(500);
            _partialThread = null;
            _capture.Stop();

            if (decode && !_cancelled)
            {
                lock (_vadGate)
                {
                    var vad = _vad;
                    if (vad is not null)
                    {
                        // Dernier bloc partiel complété de silence : toujours 512 (§5.4)
                        if (_blockFill > 0)
                        {
                            Array.Clear(_block, _blockFill, VadBlockSize - _blockFill);
                            vad.AcceptWaveform(_block);
                            _blockFill = 0;
                        }
                        vad.Flush();   // clôture du segment encore ouvert (§5.4, §5.6)
                        DrainClosedSegmentsLocked(vad);
                    }
                }
            }

            if (!_decodeChain.Wait(TimeSpan.FromSeconds(30)))
                _log.Warn("File de décodage non drainée après 30 s.");

            string text;
            lock (_segmentsGate)
                text = string.Join(" ", _segments).Trim();   // concaténation, espace (§5.6)
            // §7.19 : en continu, la durée portée à l'historique est celle de la PHRASE
            // (depuis la première parole) — pas la veille qui l'a précédée.
            double audioSeconds = (IsContinuous
                ? (_speechSeen && _firstSpeechSample >= 0 ? _sessionSamples - _firstSpeechSample : 0)
                : _sessionSamples) / (double)SpeechEngine.SampleRate;

            // Diagnostic niveau micro : un RMS max < 0,01 signale un micro muet ou
            // très faible ; la parole normale se situe typiquement entre 0,02 et 0,3.
            _log.Info($"RMS max de la session : {_maxRms:F3} (gain auto ×{_capture.CurrentAgcGain:F1}) — " +
                      $"parole détectée : {(_speechSeen ? "oui" : "non")}");

            // Redécodage intégral (v1.2, test terrain) : les segments décodés
            // isolément produisent une ponctuation hachée (« Le nouveau. Repertoire. »)
            // et perdent les mots courts aux frontières. Pour les dictées courtes,
            // une passe unique sur tout l'audio donne au modèle le contexte complet.
            // Au-delà de FullRedecodeMaxSeconds, la concaténation rapide est conservée.
            if (decode && !_cancelled && _speechSeen && _firstSpeechSample >= 0)
            {
                // §7.19.5 : indices globaux, tampon depuis _audioBase (0 en mode normal).
                long availableEnd = Math.Min(_sessionSamples, _audioBase + _sessionAudio.Length);
                long start = Math.Clamp(_firstSpeechSample, _audioBase, availableEnd);
                int length = (int)(availableEnd - start);
                if (length > 0 && length <= FullRedecodeMaxSeconds * SpeechEngine.SampleRate)
                {
                    try
                    {
                        var full = new float[length];
                        lock (_vadGate)
                            Array.Copy(_sessionAudio, (int)(start - _audioBase), full, 0, length);
                        var sw = Stopwatch.StartNew();
                        string fullText = _engine.DecodeFinal(full);
                        _log.Info($"Redécodage intégral : {length / (double)SpeechEngine.SampleRate:F1} s " +
                                  $"→ {fullText.Length} caractères en {sw.ElapsedMilliseconds} ms");
                        if (fullText.Length > 0)
                            text = fullText;
                    }
                    catch (Exception ex)
                    {
                        _log.Error("Échec du redécodage intégral — texte segmenté conservé", ex);
                    }
                }
            }

            if (_cancelled)
                text = "";

            // Lot 16 (§2) : post-traitement du texte final, avant l'historique et
            // l'injection (jamais le texte dans le journal, §10.3). Le wrapper enchaîne
            // vocabulaire exact (tous modes), fuzzy technique + retrait des hésitations
            // (mode Prompt). En mode Prompt sans nouveau terme ni hésitation activée,
            // la sortie est identique à l'ancien VocabularyService.Apply (non-régression).
            if (text.Length > 0)
            {
                text = TranscriptPostProcessor.Process(text, _mode, _settings.Current, out var report);
                if (report.HasChanges)
                    _log.Info($"Post-traitement ({_mode}) : {report}.");
            }

            // Lot 20 (§7.15.1) : correction IA du texte final. Point d'insertion unique,
            // entre le post-traitement et l'historique — le seul endroit du parcours où
            // le texte définitif existe sans être encore livré. Le post-traitement
            // déterministe (lot 16) est passé AVANT : la correction reçoit un texte à qui
            // le vocabulaire de l'utilisateur a déjà été appliqué, et ne peut donc pas
            // ressusciter une hésitation retirée.
            if (text.Length > 0 && !_cancelled)
                text = ApplyAiCorrection(text);

            var delivery = TextDelivery.None;

            if (!_cancelled && text.Length > 0)
            {
                if (_addToHistory)
                    _history.Add(text, audioSeconds);   // §4.2 : [TextInjector] → [HistoryService]

                if (_targetWindow != IntPtr.Zero && TargetAcceptsText())
                {
                    // §4.3 : Processing → Injecting → Idle
                    _state.TryTransition(AppState.Injecting, "insertion du texte");
                    var report = _injector.Inject(text, _targetWindow,
                        _settings.Current.Behavior.PreserveClipboard);
                    delivery = report.Outcome == InjectionOutcome.Injected
                        ? TextDelivery.Injected
                        : TextDelivery.TargetLost;   // le texte a déjà été copié par l'injecteur
                    if (report.UserNotice is not null)
                        _endNotice = _endNotice is null
                            ? report.UserNotice
                            : $"{_endNotice} — {report.UserNotice}";
                }
                else if (_clipboardFallback)
                {
                    // Déclenchement sans cible (icône, barre des tâches au premier plan)
                    // ou fenêtre sans champ de saisie focalisé (§7.9.2).
                    _injector.CopyToClipboard(text);
                    delivery = TextDelivery.NoTarget;
                    var notice = "Texte copié dans le presse-papiers (aucune fenêtre cible).";
                    _endNotice = _endNotice is null ? notice : $"{_endNotice} — {notice}";
                }
            }

            _state.TryTransition(AppState.Idle,
                text.Length > 0
                    ? $"session terminée — {text.Length} caractères, {audioSeconds:F1} s d'audio"
                    : "session terminée — texte vide");

            // §5.6.1, contrat 2 : le résultat porte l'identifiant de SA session — publié
            // avant que `IsActive` retombe (dans le `finally`), c'est lui, et pas le
            // drapeau global, qui dit à qui ce texte appartient.
            SessionEnded?.Invoke(new SessionResult(
                text, audioSeconds, _cancelled, _endNotice, delivery, _aiCorrected, CurrentSessionId));
        }
        catch (Exception ex)
        {
            _log.Error("Échec de la fin de session", ex);
            _state.TryTransition(AppState.Error, "fin de session");
            SessionEnded?.Invoke(new SessionResult("", 0, true, "Erreur interne — voir le journal",
                SessionId: CurrentSessionId));
        }
        finally
        {
            lock (_vadGate)
            {
                _vad?.Dispose();
                _vad = null;
                // §10.2 : l'audio est libéré à la fin de chaque session (§7.19.5 : la
                // portion réellement remplie commence à _audioBase)
                Array.Clear(_sessionAudio, 0,
                    (int)Math.Min(_sessionSamples - _audioBase, _sessionAudio.Length));
            }
            // §5.5.1 (P3) : compaction LOH bornée, une seule fois, HORS de _vadGate — l'audio
            // vient d'être libéré et le fil des partiels est déjà joint (l.600).
            CompactLohOnce();
            IsActive = false;
            // §C1 : la fin de session est effective — Dispose peut rendre la main.
            _finalized.Set();
        }
    }

    /// <summary>
    /// §7.15 — correction IA de la dictée, bornée et fail-open. Appelée sur le thread de
    /// finalisation, donc de façon SYNCHRONE : la machine à états reste à
    /// <c>Processing</c>, dont les points animés couvrent l'attente. Aucun état neuf,
    /// aucune transition ajoutée (§7.15.1).
    ///
    /// **Fail-open strict** : tout statut ≠ <c>Ok</c> rend le texte d'origine. Une dictée
    /// n'est jamais perdue ni bloquée par le réseau — c'est ce qui rend le mode
    /// supportable, puisqu'il s'interpose entre l'utilisateur et son texte à chaque fois.
    /// </summary>
    private string ApplyAiCorrection(string text)
    {
        var corrector = _aiCorrector;
        if (corrector is null) return text;
        // §7.18.4 (plan 27) : c'est le PRESTATAIRE courant qui dit s'il peut travailler —
        // « une clé existe » n'est sa réponse que chez `anthropic`.
        if (!AiRewriteService.ShouldAutoCorrect(
                _settings.Current, corrector.IsAvailable, _addToHistory, text))
            return text;

        try
        {
            var result = corrector
                .CorrectAsync(text, _sessionCts?.Token ?? CancellationToken.None)
                .GetAwaiter().GetResult();

            if (result.IsOk)
            {
                // §7.18.11 : ici, et nulle part ailleurs — c'est le seul point du parcours
                // où la dictée a VRAIMENT été relue par un tiers. Tous les chemins qui
                // suivent rendent le texte d'origine (fail-open, §7.15).
                _aiCorrected = true;
                return result.Text!;
            }

            // §7.15.6, piège 7 : Offline / TimedOut / RateLimited sont SILENCIEUX — le
            // journal suffit. Une notification à chaque dictée dans un train serait
            // insupportable, et l'utilisateur ne peut rien y faire. Seule la clé refusée
            // est un échec qu'il peut réparer : on le dit, une fois par exécution.
            if (result.Status == AiRewriteStatus.NoKey && !_keyNoticeShown)
            {
                _keyNoticeShown = true;
                var notice = result.Message ?? "Correction IA impossible — vérifiez la clé API.";
                _endNotice = _endNotice is null ? notice : $"{_endNotice} — {notice}";
            }
            return text;
        }
        catch (Exception ex)
        {
            // CorrectAsync ne lève pas ; ce filet couvre tout ce qui viendrait d'ailleurs
            // (jeton libéré, épuisement). Une dictée ne se perd pas sur un imprévu réseau.
            _log.Error("Correction IA : échec inattendu — texte brut conservé", ex);
            return text;
        }
    }

    /// <summary>
    /// §7.9.2 : la cible avait-elle un champ de saisie au démarrage ? Appelé sur
    /// un thread de travail, jamais sur le thread UI. La sonde a son propre
    /// timeout (400 ms) et a démarré au moins une seconde plus tôt : la courte
    /// attente ici ne sert que de filet. Toute incertitude ⇒ true (on injecte).
    /// </summary>
    private bool TargetAcceptsText()
    {
        if (_targetHasTextInput is null) return true;
        try
        {
            if (!_targetHasTextInput.Wait(600))
            {
                _log.Warn("§7.9.2 : sonde du champ de saisie non résolue — injection maintenue.");
                return true;
            }
            if (_targetHasTextInput.Result) return true;
            _log.Info("§7.9.2 : aucun champ de saisie focalisé au démarrage — bulle de note (§7.9).");
            return false;
        }
        catch (Exception ex)
        {
            _log.Warn($"§7.9.2 : sonde en échec ({ex.GetType().Name}) — injection maintenue.");
            return true;
        }
    }

    public void Dispose()
    {
        if (IsActive) Cancel();
        // §C1 (Annexe D 144) : attendre la fin de FinalizeSession AVANT de libérer le VAD
        // et de rendre la main à App (qui disposera ensuite le moteur). Attente bornée
        // (~2 s) et HORS de tout verrou : FinalizeSession prend _vadGate et, via
        // DecodeFinal, _finalGate — attendre sous l'un d'eux serait l'interblocage inverse.
        bool finalise = _finalized.Wait(TimeSpan.FromSeconds(2));
        if (!finalise)
            _log.Warn("§C1 : fin de session non terminée après 2 s à la fermeture — libération forcée.");
        lock (_vadGate)
        {
            _vad?.Dispose();
            _vad = null;
        }
        _sessionCts?.Dispose();
        _sessionCts = null;
        // Ne disposer l'événement que si l'attente a abouti : sinon FinalizeSession vit
        // encore et son `finally` appellerait Set() sur un objet libéré.
        if (finalise) _finalized.Dispose();
    }
}
