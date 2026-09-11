// Services/ModelDownloader.cs — téléchargeur du modèle (§3.4).
// Trois cas d'usage (§3.4) : premier lancement, modèle absent ou corrompu, action
// explicite « Retélécharger le modèle » (§9.5).
// SharpZipLib décompresse le bzip2 (§2.2) ; System.Formats.Tar (natif .NET 8)
// extrait le tar ; la validation finale passe par SpeechEngine.Validate (§3.5).
//
// Révision (audit Astra, 11/09/2026 — constat AST-09a, §3.4) : toute l'installation
// vit sous une ÉCHÉANCE LIÉE (30 min) doublée d'une borne d'INACTIVITÉ de lecture
// (60 s). `HttpClient.Timeout` ne couvrait que les en-têtes en mode
// `ResponseHeadersRead` : un serveur qui répondait puis se taisait bloquait l'écran de
// premier lancement sans fin. L'extraction est une boucle d'entrées consultant le
// jeton — `Task.Run(action, ct)` n'interrompt pas un délégué déjà démarré. Et l'issue
// est rendue comme une CAUSE (annulation, délai, disque plein, archive invalide…),
// plus comme une exception dont l'UI devinait le libellé.
using System.Formats.Tar;
using System.IO;
using System.Net.Http;
using ICSharpCode.SharpZipLib.BZip2;
using VoxLocal.Core;

namespace VoxLocal.Services;

/// <summary>Cause d'arrêt d'une installation de modèle (§3.4, constat AST-09a). Les
/// quatre causes que l'utilisateur doit pouvoir distinguer — annulation volontaire,
/// délai dépassé, disque plein, archive invalide — ont chacune leur valeur.</summary>
public enum ModelInstallIssue
{
    /// <summary>Installé et validé (§3.5).</summary>
    None,

    /// <summary>L'utilisateur a annulé (bouton, croix, fermeture de la fenêtre).</summary>
    Canceled,

    /// <summary>Échéance totale ou inactivité de lecture dépassée.</summary>
    TimedOut,

    /// <summary>Le disque n'a plus la place d'écrire l'archive ou le modèle.</summary>
    DiskFull,

    /// <summary>Archive illisible, tronquée, ou entrée hors du dossier de destination.</summary>
    InvalidArchive,

    /// <summary>Réseau injoignable, réponse HTTP en erreur, lecture interrompue.</summary>
    Network,

    /// <summary>Tout est arrivé, mais §3.5 ne trouve pas un ensemble complet.</summary>
    Incomplete,

    /// <summary>Aucune des causes ci-dessus (repli : jamais un message inventé).</summary>
    Unknown,
}

/// <summary>Issue d'une installation : la cause ET le libellé exact montré à l'écran.
/// §13 : le libellé est fixe et français — jamais une URL ni un chemin utilisateur ;
/// le détail va au journal.</summary>
public sealed record ModelInstallResult(ModelInstallIssue Issue, string Message)
{
    public bool Succeeded => Issue == ModelInstallIssue.None;
}

public sealed class ModelDownloader
{
    private const string BaseUrl = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models";
    private const string ParakeetArchive = "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2";
    private const string SileroFile = "silero_vad.onnx";

    /// <summary>§3.4 (AST-09a) : échéance de bout en bout — en-têtes, corps, écritures
    /// disque ET extraction. 650 Mo sur une ligne lente tiennent largement dedans.</summary>
    public static readonly TimeSpan DefaultOverallTimeout = TimeSpan.FromMinutes(30);

    /// <summary>§3.4 (AST-09a) : au-delà, une lecture qui n'a rien rendu est tenue pour
    /// morte. C'est elle qui ferme le cas « en-têtes immédiats, corps jamais fini ».</summary>
    public static readonly TimeSpan DefaultReadIdleTimeout = TimeSpan.FromSeconds(60);

    private readonly Logger _log;
    private readonly HttpMessageHandler? _transport;
    private readonly string? _modelsDir;
    private readonly Func<string, ModelValidation> _validate;
    private readonly TimeSpan _overallTimeout;
    private readonly TimeSpan _readIdleTimeout;

    public ModelDownloader(Logger log)
        : this(log, null, null, null, DefaultOverallTimeout, DefaultReadIdleTimeout)
    {
    }

    /// <summary>Constructeur de test : transport, dossier de destination, validation et
    /// délais injectés. Aucun octet ne quitte la machine dans la suite de tests.</summary>
    internal ModelDownloader(
        Logger log,
        HttpMessageHandler? transport,
        string? modelsDir,
        Func<string, ModelValidation>? validate,
        TimeSpan overallTimeout,
        TimeSpan readIdleTimeout)
    {
        _log = log;
        _transport = transport;
        _modelsDir = modelsDir;
        _validate = validate ?? (_ => SpeechEngine.Validate());
        _overallTimeout = overallTimeout;
        _readIdleTimeout = readIdleTimeout;
    }

    /// <summary>Libellé affiché pour une cause (fonction PURE, §3.4). Les huit libellés
    /// sont distincts : c'est ce qui permet à l'utilisateur de savoir quoi faire.</summary>
    public static string Describe(ModelInstallIssue issue) => issue switch
    {
        ModelInstallIssue.None => "Modèle installé et validé.",
        ModelInstallIssue.Canceled => "Téléchargement annulé.",
        ModelInstallIssue.TimedOut => "Délai dépassé : le téléchargement ne progresse plus. Réessayez plus tard.",
        ModelInstallIssue.DiskFull => "Espace disque insuffisant. Libérez de la place, puis réessayez.",
        ModelInstallIssue.InvalidArchive => "L'archive reçue est illisible ou incomplète. Réessayez : elle sera retéléchargée.",
        ModelInstallIssue.Network => "Échec du téléchargement. Vérifiez votre connexion Internet, puis réessayez.",
        ModelInstallIssue.Incomplete => "Le modèle installé est incomplet. Réessayez.",
        _ => "Échec inattendu de l'installation du modèle. Réessayez.",
    };

    /// <summary>Classement de l'échec (fonction PURE, §3.4, AST-09a). L'annulation
    /// volontaire se distingue du délai par le jeton de l'APPELANT : les deux arrivent
    /// en <see cref="OperationCanceledException"/>, seule la source les sépare.</summary>
    public static ModelInstallIssue Classify(Exception error, bool userCanceled)
    {
        for (Exception? e = error; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case OperationCanceledException:
                    return userCanceled ? ModelInstallIssue.Canceled : ModelInstallIssue.TimedOut;
                case TimeoutException:
                    return ModelInstallIssue.TimedOut;
                case IOException io when IsDiskFull(io):
                    return ModelInstallIssue.DiskFull;
                case BZip2Exception:
                case InvalidDataException:
                case EndOfStreamException:
                case FormatException:
                    return ModelInstallIssue.InvalidArchive;
                case HttpRequestException:
                case IOException:
                    return ModelInstallIssue.Network;
                default:
                    break;
            }
        }

        return ModelInstallIssue.Unknown;
    }

    /// <summary>ERROR_DISK_FULL / ERROR_HANDLE_DISK_FULL tels que Windows les remonte
    /// dans le HResult d'une <see cref="IOException"/> d'écriture.</summary>
    private static bool IsDiskFull(IOException error)
        => error.HResult == unchecked((int)0x80070070)
        || error.HResult == unchecked((int)0x80070027);

    /// <summary>
    /// Télécharge, décompresse et valide le modèle. progressText reçoit la phase
    /// courante ; progressPercent la progression (0-100) ou -1 (indéterminée).
    /// Ne lève pas : l'issue est rendue comme une CAUSE (§3.4, AST-09a), libellé compris.
    /// L'appelant doit avoir libéré le moteur (fichiers verrouillés sinon).
    /// </summary>
    public async Task<ModelInstallResult> DownloadAndInstallAsync(
        IProgress<string> progressText,
        IProgress<double> progressPercent,
        CancellationToken ct)
    {
        // L'échéance LIÉE couvre tout ce qui suit — en-têtes, corps, écritures et
        // extraction —, ce que `HttpClient.Timeout` ne faisait pas (AST-09a).
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_overallTimeout);

        try
        {
            var issue = await InstallCoreAsync(progressText, progressPercent, deadline.Token);
            if (issue == ModelInstallIssue.None)
            {
                progressText.Report(Describe(ModelInstallIssue.None));
                progressPercent.Report(100);
            }

            return new ModelInstallResult(issue, Describe(issue));
        }
        catch (Exception ex)
        {
            var issue = Classify(ex, ct.IsCancellationRequested);
            if (issue == ModelInstallIssue.Canceled)
                _log.Info("Installation du modèle : annulée par l'utilisateur.");
            else
                _log.Error("Installation du modèle interrompue : " + issue, ex);
            return new ModelInstallResult(issue, Describe(issue));
        }
    }

    /// <summary>Le travail lui-même, sous l'échéance liée. Rend None ou Incomplete ;
    /// tout le reste sort en exception, classée par l'appelant.</summary>
    private async Task<ModelInstallIssue> InstallCoreAsync(
        IProgress<string> progressText,
        IProgress<double> progressPercent,
        CancellationToken deadline)
    {
        var modelsDir = _modelsDir ?? SpeechEngine.ModelsRoot;
        Directory.CreateDirectory(modelsDir);

        using var http = _transport is null
            ? new HttpClient()
            : new HttpClient(_transport, disposeHandler: false);
        // AST-09a : le délai global d'HttpClient ne couvre pas la lecture du corps en
        // mode `ResponseHeadersRead`. L'échéance liée et la borne d'inactivité le
        // remplacent — et elles, elles couvrent aussi le disque et l'extraction.
        http.Timeout = Timeout.InfiniteTimeSpan;

        // 1. VAD (~640 Ko)
        progressText.Report("Téléchargement du détecteur de parole…");
        progressPercent.Report(-1);
        var sileroBytes = await WithIdleBoundAsync(
            token => http.GetByteArrayAsync($"{BaseUrl}/{SileroFile}", token), deadline);
        await File.WriteAllBytesAsync(Path.Combine(modelsDir, SileroFile), sileroBytes, deadline);
        _log.Info($"silero_vad.onnx téléchargé ({sileroBytes.Length / 1024} Ko).");

        // 2. Archive Parakeet (~460 Mo), en flux avec progression
        progressText.Report("Téléchargement du modèle Parakeet (~650 Mo)…");
        var tmpArchive = Path.Combine(modelsDir, ParakeetArchive + ".download");
        try
        {
            using (var response = await WithIdleBoundAsync(
                       token => http.GetAsync($"{BaseUrl}/{ParakeetArchive}",
                           HttpCompletionOption.ResponseHeadersRead, token), deadline))
            {
                response.EnsureSuccessStatusCode();
                long total = response.Content.Headers.ContentLength ?? -1;
                await using var source = await response.Content.ReadAsStreamAsync(deadline);
                await using var target = File.Create(tmpArchive);
                var buffer = new byte[1 << 16];
                long done = 0;
                int read;
                // Chaque lecture est bornée : un corps qui se tait expire au lieu
                // d'attendre l'échéance totale, et l'écran ne ment plus (AST-09a).
                while ((read = await WithIdleBoundAsync(
                           token => source.ReadAsync(buffer.AsMemory(), token).AsTask(), deadline)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), deadline);
                    done += read;
                    if (total > 0)
                        progressPercent.Report(done * 100.0 / total);
                }
            }
            _log.Info("Archive Parakeet téléchargée.");

            // 3. Décompression bz2 + tar (plusieurs minutes : 650 Mo décompressés)
            progressText.Report("Décompression du modèle (plusieurs minutes)…");
            progressPercent.Report(-1);
            await Task.Run(() => ExtractArchive(tmpArchive, modelsDir, deadline), deadline);
            _log.Info("Modèle décompressé.");
        }
        finally
        {
            try { if (File.Exists(tmpArchive)) File.Delete(tmpArchive); } catch { }
        }

        // 4. Validation par motif (§3.5)
        var validation = _validate(modelsDir);
        if (!validation.IsValid)
        {
            _log.Info("Modèle incomplet après extraction : " + string.Join(" ; ", validation.MissingFiles));
            return ModelInstallIssue.Incomplete;
        }

        return ModelInstallIssue.None;
    }

    /// <summary>Borne d'inactivité (§3.4, AST-09a) : l'opération dispose de
    /// <see cref="_readIdleTimeout"/> pour rendre quelque chose. Le dépassement devient
    /// un <see cref="TimeoutException"/> — jamais une annulation, qu'on confondrait avec
    /// le geste de l'utilisateur. L'échéance globale, elle, reste une annulation.</summary>
    private async Task<T> WithIdleBoundAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken deadline)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(deadline);
        idle.CancelAfter(_readIdleTimeout);
        try
        {
            return await work(idle.Token);
        }
        catch (OperationCanceledException) when (!deadline.IsCancellationRequested && idle.IsCancellationRequested)
        {
            throw new TimeoutException("Aucune donnée reçue dans le délai d'inactivité.");
        }
    }

    /// <summary>Extraction ENTRÉE PAR ENTRÉE (§3.4, AST-09a) : le jeton est consulté à
    /// chaque entrée et à chaque bloc, seule façon d'interrompre réellement une
    /// décompression déjà commencée — `Task.Run(action, ct)` ne le fait pas (§5.6 du plan
    /// d'audit). La protection contre les chemins sortant du dossier de destination, que
    /// `TarFile.ExtractToDirectory` assurait, est reconduite ici explicitement : une
    /// entrée qui vise ailleurs arrête l'installation (archive invalide).</summary>
    private static void ExtractArchive(string archivePath, string destination, CancellationToken ct)
    {
        string root = Path.GetFullPath(destination);
        string prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;

        using var file = File.OpenRead(archivePath);
        using var bzip2 = new BZip2InputStream(file);
        using var reader = new TarReader(bzip2);
        var buffer = new byte[1 << 16];

        while (reader.GetNextEntry() is { } entry)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(entry.Name))
                continue;

            string full = Path.GetFullPath(Path.Combine(root, entry.Name));
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Entrée d'archive hors du dossier de destination.");

            if (entry.EntryType == TarEntryType.Directory)
            {
                Directory.CreateDirectory(full);
                continue;
            }

            // Liens, périphériques, entrées exotiques : ignorés — le modèle n'en a pas.
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                continue;

            var data = entry.DataStream;
            if (data is null)
                continue;

            Directory.CreateDirectory(Path.GetDirectoryName(full) ?? root);
            using var output = File.Create(full);
            int read;
            while ((read = data.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                output.Write(buffer, 0, read);
            }
        }
    }
}
