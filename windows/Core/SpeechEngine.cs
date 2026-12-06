// Core/SpeechEngine.cs — sherpa-onnx : validation du modèle (§3.5), chargement
// séquentiel des deux instances OfflineRecognizer (§5.5.3, §5.7, §5.8), VAD (§5.4).
using System.Diagnostics;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SherpaOnnx;
using VoxLocal.Models;
using VoxLocal.Resources;
using VoxLocal.Services;

namespace VoxLocal.Core;

public sealed record ModelPaths(string Encoder, string Decoder, string Joiner, string Tokens);

public sealed record ModelValidation(
    bool IsValid,
    string? ModelDir,
    ModelPaths? Paths,
    string? SileroVadPath,
    IReadOnlyList<string> MissingFiles);

/// <summary>
/// Moteur de reconnaissance. Deux instances distinctes de OfflineRecognizer
/// (§5.5.3) : « final » (source de vérité) et « partiel » (affichage seulement,
/// lot 9). Jamais partagées : une instance sherpa-onnx n'est pas conçue pour des
/// appels concurrents. Chargées séquentiellement, une seule fois, résidentes (§5.8).
/// </summary>
public sealed class SpeechEngine : IDisposable, ISpeechDecoder
{
    public const int SampleRate = 16000;

    private readonly Logger _log;
    private readonly object _finalGate = new();     // sérialisation FIFO des décodages finaux (§5.6)
    private readonly object _partialGate = new();
    private OfflineRecognizer? _finalRecognizer;
    private OfflineRecognizer? _partialRecognizer;
    private string? _sileroVadPath;

    public SpeechEngine(Logger log)
    {
        _log = log;
    }

    public bool IsLoaded { get; private set; }

    public string? LoadFailureMessage { get; private set; }

    /// <summary>Levé (sur le thread de chargement) à la fin de la tentative de chargement.</summary>
    public event Action<bool>? LoadCompleted;

    // §3.2 (correction v1.2, auto-update) : le modèle vit HORS de la racine que
    // Velopack possède (%LOCALAPPDATA%\VoxLocal, packId « VoxLocal »). Sinon une
    // désinstallation Velopack — ou l'ancien uninstaller Inno (DelTree du dossier) —
    // effacerait les 650 Mo. Placé dans un dossier voisin, il survit à
    // install / update / désinstallation du logiciel.
    public static string ModelsRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VoxLocalData", "models");

    /// <summary>Ancien emplacement (v1.0.0 Inno), à l'intérieur de la racine Velopack.</summary>
    private static string LegacyModelsRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VoxLocal", "models");

    /// <summary>
    /// §3.2 : déplace une seule fois le modèle de l'ancien emplacement (sous la racine
    /// Velopack) vers le nouveau, hors de cette racine. Même volume ⇒ renommage
    /// instantané, aucun retéléchargement. Idempotent ; ne jette jamais (§13).
    /// </summary>
    public static void MigrateLegacyModelIfNeeded(Logger? log = null)
    {
        try
        {
            var legacy = LegacyModelsRoot;
            var target = ModelsRoot;
            if (string.Equals(legacy, target, StringComparison.OrdinalIgnoreCase)) return;
            if (!Directory.Exists(legacy)) return;

            if (Directory.Exists(target))
            {
                // déjà migré si le nouvel emplacement contient un modèle
                if (Directory.EnumerateFileSystemEntries(target).Any()) return;
                Directory.Delete(target);   // vide ⇒ on peut le remplacer par le Move
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Directory.Move(legacy, target);
            log?.Info("Modèle déplacé hors de la racine Velopack (§3.2, migration auto-update).");
        }
        catch (Exception ex)
        {
            // §13 : un échec de migration ne doit pas empêcher l'app de démarrer ;
            // au pire, le modèle sera retéléchargé au nouvel emplacement.
            log?.Warn("Migration du modèle impossible", ex);
        }
    }

    /// <summary>Résolution par motif (§3.5) — jamais de noms codés en dur.</summary>
    public static ModelPaths? ResolveModelPaths(string modelDir)
    {
        if (!Directory.Exists(modelDir)) return null;

        var encoder = Find(modelDir, "*encoder*.onnx");
        var decoder = Find(modelDir, "*decoder*.onnx");
        var joiner = Find(modelDir, "*joiner*.onnx");
        var tokens = Find(modelDir, "tokens.txt") ?? Find(modelDir, "*token*.txt");

        if (encoder is null || decoder is null || joiner is null || tokens is null)
            return null;

        return new ModelPaths(encoder, decoder, joiner, tokens);
    }

    private static string? Find(string dir, string pattern)
        => Directory.EnumerateFiles(dir, pattern, SearchOption.TopDirectoryOnly)
            .OrderBy(f => f.Length)   // privilégie le nom le plus court
            .FirstOrDefault();

    /// <summary>
    /// Validation complète (§3.5 v1.2) : le dossier du modèle est lui aussi résolu
    /// par motif — d'abord le nom canonique, puis le premier sous-dossier valide
    /// (l'archive officielle se décompresse sous son propre nom). En cas d'échec,
    /// MissingFiles nomme précisément ce qui manque.
    /// </summary>
    public static ModelValidation Validate() => Validate(ModelSetLayout.ResolveActive(ModelsRoot, Validate));

    /// <summary>
    /// §3.5 (révision audit Astra, AST-09b) : validation d'un dossier DONNÉ. Le
    /// téléchargeur s'en sert sur son staging — le `Validate()` global, qui regarde la
    /// racine, pouvait rendre `IsValid` grâce à l'ANCIENNE installation et déclarer bon
    /// un candidat incomplet.
    /// </summary>
    public static ModelValidation Validate(string root)
    {
        var missing = new List<string>();

        // VAD : nom exact, puis motif
        string? silero = null;
        if (Directory.Exists(root))
        {
            var exact = Path.Combine(root, "silero_vad.onnx");
            silero = File.Exists(exact) ? exact : Find(root, "*vad*.onnx");
        }
        if (silero is null)
            missing.Add(@"silero_vad.onnx (attendu dans %LOCALAPPDATA%\VoxLocal\models)");

        // Dossier du modèle : canonique, puis balayage des sous-dossiers
        string? dir = null;
        ModelPaths? paths = null;
        var canonical = Path.Combine(root, "parakeet-tdt-0.6b-v3-int8");
        paths = ResolveModelPaths(canonical);
        if (paths is not null)
        {
            dir = canonical;
        }
        else if (Directory.Exists(root))
        {
            foreach (var sub in Directory.EnumerateDirectories(root))
            {
                // §3.5 (AST-09b) : les noms réservés — tentative en cours, ensemble
                // versionné — ne sont JAMAIS élus par le balayage, sans quoi un
                // téléchargement à moitié fini remplacerait un modèle qui marche.
                var name = Path.GetFileName(sub);
                if (name.Equals("test_wavs", StringComparison.OrdinalIgnoreCase)
                    || ModelSetLayout.IsReservedName(name))
                    continue;
                paths = ResolveModelPaths(sub);
                if (paths is not null)
                {
                    dir = sub;
                    break;
                }
            }
        }

        if (paths is null)
        {
            // Nommer précisément les manques dans le meilleur candidat (§3.5)
            string? candidate = Directory.Exists(canonical)
                ? canonical
                : Directory.Exists(root)
                    ? Directory.EnumerateDirectories(root)
                        .FirstOrDefault(d => !Path.GetFileName(d).Equals("test_wavs", StringComparison.OrdinalIgnoreCase)
                            && !ModelSetLayout.IsReservedName(Path.GetFileName(d)))
                    : null;

            if (candidate is null)
            {
                missing.Add(@"dossier du modèle Parakeet (aucun sous-dossier valide dans %LOCALAPPDATA%\VoxLocal\models)");
            }
            else
            {
                var name = Path.GetFileName(candidate);
                if (Find(candidate, "*encoder*.onnx") is null) missing.Add($"{name}\\*encoder*.onnx");
                if (Find(candidate, "*decoder*.onnx") is null) missing.Add($"{name}\\*decoder*.onnx");
                if (Find(candidate, "*joiner*.onnx") is null) missing.Add($"{name}\\*joiner*.onnx");
                if (Find(candidate, "tokens.txt") is null && Find(candidate, "*token*.txt") is null)
                    missing.Add($"{name}\\tokens.txt");
            }
        }

        bool valid = paths is not null && silero is not null;
        return new ModelValidation(valid, dir, paths, silero, missing);
    }

    /// <summary>
    /// Chargement séquentiel (§5.8) : final puis partiel, jamais en parallèle.
    /// En mode mémoire réduite (§5.5.3), seule l'instance finale est créée.
    /// À appeler sur un thread d'arrière-plan : 2 à 5 s par instance.
    /// </summary>
    public bool Load(Settings settings)
    {
        // Plan 25 §3.6.2 (sûreté structurelle) : aucun résidu d'un chargement précédent ne
        // survit à l'entrée. Le seul re-Load d'aujourd'hui (SettingsWindow §9.7) dispose le
        // moteur d'abord — l'invariant devient vrai par construction, sans dépendre de
        // l'appelant. IsLoaded suit : sans instance native, se dire chargé serait un mensonge.
        IsLoaded = false;
        ReleaseRecognizers();

        try
        {
            var validation = Validate();
            if (!validation.IsValid)
            {
                // §18.2 (Annexe D 207) : le JOURNAL garde les noms de fichiers et le renvoi au
                // guide de build, en français ; l'ÉCRAN lit une phrase du catalogue qui dit
                // quoi faire — BUILD.md ne parle pas à un utilisateur.
                _log.Error("Fichier(s) de modèle manquant(s) : "
                    + string.Join(" ; ", validation.MissingFiles)
                    + ". Consultez BUILD.md section 2.");
                LoadFailureMessage = Loc.T("Engine_ModelMissing");
                // §3.4 point 6 (AST-09b) : l'ensemble tout juste activé ne tient pas ses
                // promesses — on revient au précédent s'il en existe un.
                ModelSetLayout.AfterLoad(ModelsRoot, loaded: false, Validate, _log);
                LoadCompleted?.Invoke(false);
                return false;
            }

            _sileroVadPath = validation.SileroVadPath;
            _log.Info($"Modèle : {validation.ModelDir}");

            int cores = Environment.ProcessorCount;
            int finalThreads = Math.Clamp(settings.Transcription.FinalThreads, 1, 8);
            int partialThreads = Math.Clamp(cores / 4, 1, 2);   // plafonné à 2 (§5.7)

            var sw = Stopwatch.StartNew();
            _finalRecognizer = CreateRecognizer(validation.Paths!, finalThreads);
            _log.Info($"Reconnaisseur final chargé ({finalThreads} threads) en {sw.ElapsedMilliseconds} ms");

            if (!settings.Transcription.LowMemoryMode)
            {
                sw.Restart();
                _partialRecognizer = CreateRecognizer(validation.Paths!, partialThreads);
                _log.Info($"Reconnaisseur partiel chargé ({partialThreads} threads) en {sw.ElapsedMilliseconds} ms");
            }
            else
            {
                _log.Info("Mode mémoire réduite : pas d'instance partielle (§5.5.3).");
            }

            IsLoaded = true;
            // §3.4 point 6 (AST-09b) : c'est ICI, et pas à la validation par motif, que
            // le nouvel ensemble est confirmé — l'ancien ne meurt qu'après un
            // chargement réellement réussi.
            ModelSetLayout.AfterLoad(ModelsRoot, loaded: true, Validate, _log);
            LoadCompleted?.Invoke(true);
            return true;
        }
        catch (Exception ex)
        {
            // §13 (audit 29/07, S3) : libellé FIXE à l'écran, du catalogue (Annexe D 207). Cette surface
            // manquait à l'énumération du constat, qui n'en listait que six — elle
            // s'affiche pourtant en notification (App: échec de chargement, échec de
            // TryStart) et dans le rapport de `--transcribe`. Le détail part au journal
            // ci-dessous, filtré par S2 (§10.3) : un `ex.Message` d'IO expose un chemin
            // complet, celui d'une dépendance native expose une trace de bibliothèque.
            LoadFailureMessage = Loc.T("Engine_LoadFailed");
            _log.Error("Échec du chargement du modèle", ex);
            // Plan 25 §3.6.2 : un chargement partiellement réussi ne retient plus ses natifs.
            // Cas nominal : le partiel échoue APRÈS un final réussi — sans cette libération,
            // ~600-700 Mo restaient alloués en état d'échec, sans aucune utilité (IsLoaded
            // est faux, plus personne ne décode). IsLoaded remis à faux ici aussi : un
            // abonné de LoadCompleted(true) qui lève passerait par ce catch après l'avoir
            // mis à vrai, et se dirait chargé sans instance.
            IsLoaded = false;
            ReleaseRecognizers();
            // §3.4 point 6 (AST-09b) : des fichiers valides par motif ne prouvent pas
            // qu'`OfflineRecognizer` les acceptera — retour à l'ensemble précédent.
            ModelSetLayout.AfterLoad(ModelsRoot, loaded: false, Validate, _log);
            LoadCompleted?.Invoke(false);
            return false;
        }
    }

    /// <summary>Configuration §5.7 — identique pour les deux instances, sauf NumThreads.</summary>
    private static OfflineRecognizer CreateRecognizer(ModelPaths paths, int numThreads)
    {
        var config = new OfflineRecognizerConfig();
        config.ModelConfig.Transducer.Encoder = paths.Encoder;
        config.ModelConfig.Transducer.Decoder = paths.Decoder;
        config.ModelConfig.Transducer.Joiner = paths.Joiner;
        config.ModelConfig.Tokens = paths.Tokens;
        config.ModelConfig.ModelType = "nemo_transducer";
        config.ModelConfig.NumThreads = numThreads;
        config.ModelConfig.Provider = "cpu";
        config.ModelConfig.Debug = 0;
        config.DecodingMethod = "greedy_search";
        config.FeatConfig.SampleRate = SampleRate;
        config.FeatConfig.FeatureDim = 80;
        return new OfflineRecognizer(config);
    }

    /// <summary>
    /// Un VAD neuf par session : l'objet est à état, le recréer garantit un
    /// départ propre. Configuration §5.4 — alimenté ensuite par blocs de 512.
    /// </summary>
    public VoiceActivityDetector CreateVad(int silenceDurationMs)
    {
        if (_sileroVadPath is null)
            throw new InvalidOperationException("Moteur non chargé.");

        var vadConfig = new VadModelConfig();
        vadConfig.SileroVad.Model = _sileroVadPath;
        // 0,4 au lieu du 0,5 de la spec : à 0,5, le micro-réseau du portable de
        // test passait sous le seuil et la parole n'était pas détectée.
        vadConfig.SileroVad.Threshold = 0.4f;
        vadConfig.SileroVad.MinSilenceDuration = silenceDurationMs / 1000.0f;
        vadConfig.SileroVad.MinSpeechDuration = 0.25f;
        vadConfig.SileroVad.MaxSpeechDuration = 30.0f;
        vadConfig.SileroVad.WindowSize = 512;
        vadConfig.SampleRate = SampleRate;
        vadConfig.NumThreads = 1;
        return new VoiceActivityDetector(vadConfig, bufferSizeInSeconds: 60.0f);
    }

    /// <summary>Décodage final (source de vérité). Sérialisé par verrou : FIFO (§5.6).</summary>
    public string DecodeFinal(float[] samples)
    {
        lock (_finalGate)
        {
            // §5.6 (Annexe D 159) : la référence se lit SOUS le verrou. Dispose met le
            // champ à null sous ce même verrou, donc la course au démontage disparaît par
            // construction — au lieu de dépendre de l'attente bornée à 2 s de
            // TranscriptionSession.Dispose. Comportement observable inchangé : moteur
            // absent ou déjà libéré ⇒ « Moteur non chargé ».
            var recognizer = _finalRecognizer
                ?? throw new InvalidOperationException("Moteur non chargé.");
            using var stream = recognizer.CreateStream();
            stream.AcceptWaveform(SampleRate, samples);
            recognizer.Decode(stream);
            return stream.Result.Text.Trim();
        }
    }

    /// <summary>
    /// Décodage partiel (affichage seulement, lot 9). Renvoie null en mode
    /// mémoire réduite : l'appelant n'affiche simplement pas d'aperçu.
    /// </summary>
    public string? DecodePartial(float[] samples)
    {
        lock (_partialGate)
        {
            // §5.6 (Annexe D 159) : lecture SOUS le verrou, cf. DecodeFinal. Moteur absent
            // (mémoire réduite) ou déjà libéré ⇒ null, l'appelant n'affiche pas d'aperçu.
            var recognizer = _partialRecognizer;
            if (recognizer is null) return null;
            using var stream = recognizer.CreateStream();
            stream.AcceptWaveform(SampleRate, samples);
            recognizer.Decode(stream);
            return stream.Result.Text.Trim();
        }
    }

    /// <summary>
    /// Transcription d'un fichier WAV (§16.1 étape 4 : « décodage d'un WAV de
    /// test »). Pipeline NAudio : mono par moyenne + rééchantillonnage 16 kHz.
    /// </summary>
    public string TranscribeWavFile(string path)
    {
        using var reader = new AudioFileReader(path);
        ISampleProvider provider = reader;
        if (reader.WaveFormat.Channels > 1)
            provider = new AnyToMonoSampleProvider(provider);
        if (provider.WaveFormat.SampleRate != SampleRate)
            provider = new WdlResamplingSampleProvider(provider, SampleRate);

        var all = new List<float>(capacity: SampleRate * 30);
        var buffer = new float[SampleRate];
        int read;
        while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
            for (int i = 0; i < read; i++)
                all.Add(buffer[i]);

        return DecodeFinal(all.ToArray());
    }

    public void Dispose()
    {
        IsLoaded = false;
        ReleaseRecognizers();
    }

    /// <summary>
    /// Libère les deux instances natives, chacune SOUS son verrou de décodage, et remet les
    /// champs à null. Partagé par <see cref="Dispose"/> et par <see cref="Load"/> (entrée et
    /// échec, plan 25 §3.6.2) : une même séquence, un seul endroit à relire.
    /// </summary>
    private void ReleaseRecognizers()
    {
        // §C1 (Annexe D 144) : libérer chaque instance native SOUS son verrou de
        // décodage — hors verrou, on tirerait le recognizer natif sous les pieds d'un
        // décodage en vol (AccessViolationException non rattrapable, sans une ligne de
        // journal). Depuis l'Annexe D 159, DecodeFinal/DecodePartial lisent le champ SOUS
        // ce même verrou : le mettre à null ici suffit à faire échouer proprement tout
        // décodage qui perd la course, sans dépendre de l'attente bornée à 2 s de
        // TranscriptionSession.Dispose (ordre d'arrêt d'App.xaml.cs).
        lock (_finalGate)
        {
            _finalRecognizer?.Dispose();
            _finalRecognizer = null;
        }
        lock (_partialGate)
        {
            _partialRecognizer?.Dispose();
            _partialRecognizer = null;
        }
    }
}
