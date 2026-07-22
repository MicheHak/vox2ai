// Services/ModelDownloader.cs — téléchargeur de secours (§3.4).
// Jamais sur le chemin nominal : utilisé uniquement si le modèle est absent ou
// corrompu, ou sur action explicite « Retélécharger le modèle » (§9.5).
// SharpZipLib décompresse le bzip2 (§2.2) ; System.Formats.Tar (natif .NET 8)
// extrait le tar ; la validation finale passe par SpeechEngine.Validate (§3.5).
using System.Formats.Tar;
using System.IO;
using System.Net.Http;
using ICSharpCode.SharpZipLib.BZip2;
using VoxLocal.Core;

namespace VoxLocal.Services;

public sealed class ModelDownloader
{
    private const string BaseUrl = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models";
    private const string ParakeetArchive = "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2";
    private const string SileroFile = "silero_vad.onnx";

    private readonly Logger _log;

    public ModelDownloader(Logger log)
    {
        _log = log;
    }

    /// <summary>
    /// Télécharge, décompresse et valide le modèle. progressText reçoit la phase
    /// courante ; progressPercent la progression (0-100) ou -1 (indéterminée).
    /// Lève OperationCanceledException sur annulation, Exception sinon.
    /// L'appelant doit avoir libéré le moteur (fichiers verrouillés sinon).
    /// </summary>
    public async Task DownloadAndInstallAsync(
        IProgress<string> progressText,
        IProgress<double> progressPercent,
        CancellationToken ct)
    {
        var modelsDir = SpeechEngine.ModelsRoot;
        Directory.CreateDirectory(modelsDir);

        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };

        // 1. VAD (~640 Ko)
        progressText.Report("Téléchargement du détecteur de parole…");
        progressPercent.Report(-1);
        var sileroBytes = await http.GetByteArrayAsync($"{BaseUrl}/{SileroFile}", ct);
        await File.WriteAllBytesAsync(Path.Combine(modelsDir, SileroFile), sileroBytes, ct);
        _log.Info($"silero_vad.onnx téléchargé ({sileroBytes.Length / 1024} Ko).");

        // 2. Archive Parakeet (~460 Mo), en flux avec progression
        progressText.Report("Téléchargement du modèle Parakeet (~650 Mo)…");
        var tmpArchive = Path.Combine(modelsDir, ParakeetArchive + ".download");
        try
        {
            using (var response = await http.GetAsync($"{BaseUrl}/{ParakeetArchive}",
                       HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                long total = response.Content.Headers.ContentLength ?? -1;
                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var target = File.Create(tmpArchive);
                var buffer = new byte[1 << 16];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    if (total > 0)
                        progressPercent.Report(done * 100.0 / total);
                }
            }
            _log.Info("Archive Parakeet téléchargée.");

            // 3. Décompression bz2 + tar (plusieurs minutes : 650 Mo décompressés)
            progressText.Report("Décompression du modèle (plusieurs minutes)…");
            progressPercent.Report(-1);
            await Task.Run(() =>
            {
                using var archive = File.OpenRead(tmpArchive);
                using var bzip2 = new BZip2InputStream(archive);
                TarFile.ExtractToDirectory(bzip2, modelsDir, overwriteFiles: true);
            }, ct);
            _log.Info("Modèle décompressé.");
        }
        finally
        {
            try { if (File.Exists(tmpArchive)) File.Delete(tmpArchive); } catch { }
        }

        // 4. Validation par motif (§3.5)
        var validation = SpeechEngine.Validate();
        if (!validation.IsValid)
            throw new InvalidOperationException(
                "Le modèle téléchargé est incomplet : " + string.Join(" ; ", validation.MissingFiles));
        progressText.Report("Modèle installé et validé.");
        progressPercent.Report(100);
    }
}
