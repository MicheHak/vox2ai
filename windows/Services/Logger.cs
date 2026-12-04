// Services/Logger.cs — journalisation asynchrone non bloquante (§10.3)
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text;

namespace VoxLocal.Services;

/// <summary>
/// Journal quotidien dans %LOCALAPPDATA%\VoxLocal\logs, rotation 7 jours au démarrage.
/// Règle absolue (§10.3) : aucune donnée transcrite ne passe par ce journal —
/// uniquement transitions d'état, erreurs et métriques de durée.
/// </summary>
public sealed class Logger : IDisposable
{
    private readonly string _dir;
    private readonly BlockingCollection<string> _queue = new(boundedCapacity: 10_000);
    private readonly Thread _writerThread;

    /// <param name="directory">Dossier des journaux ; par défaut celui du §10.3. Il n'est
    /// paramétrable que pour les tests : le repli sur un fichier par processus ne se
    /// vérifie pas sans écrire réellement, et surtout pas dans le journal de l'utilisateur.</param>
    public Logger(string? directory = null)
    {
        _dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VoxLocal", "logs");
        Directory.CreateDirectory(_dir);
        TryRotate();
        _writerThread = new Thread(WriterLoop) { IsBackground = true, Name = "VoxLocal.Logger" };
        _writerThread.Start();
    }

    /// <summary>Dossier des journaux — utilisé par « Ouvrir le dossier des journaux » (§9.5).</summary>
    public string LogDirectory => _dir;

    /// <summary>
    /// §10.3 : chemins candidats du journal, dans l'ordre d'essai. Le premier est le
    /// fichier partagé du jour ; le second isole un processus surnuméraire — ceux du
    /// §2.5 qui contournent le mutex (`--transcribe`, `--selftest-*`) et tournent donc
    /// pendant que l'application est ouverte, sans pouvoir ouvrir le premier.
    ///
    /// Fonction PURE : c'est elle qui décide OÙ va le journal, et un journal qui se
    /// trompe de fichier est indiscernable d'un journal mort (Annexe D 135).
    /// Les deux noms suivent le motif `voxlocal-*.log` de <see cref="TryRotate"/> :
    /// la rotation à 7 jours les couvre tous les deux.
    /// </summary>
    public static IReadOnlyList<string> CandidatePaths(string directory, DateTime day, int processId)
    {
        string dayStamp = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new[]
        {
            Path.Combine(directory, $"voxlocal-{dayStamp}.log"),
            Path.Combine(directory, $"voxlocal-{dayStamp}-pid{processId}.log"),
        };
    }

    public void Info(string message) => Enqueue("INFO ", message);

    public void Warn(string message) => Enqueue("WARN ", message);

    /// <summary>
    /// §10.3 (audit 29/07, S2 — complément) : surcharge qui manquait. Sans elle, une
    /// quinzaine de sites écrivaient `Warn($"… {ex.Message}")` — le message était
    /// baigné dans la chaîne AVANT d'atteindre le logger, donc <b>hors de portée du
    /// filtre</b> de <see cref="SafeDetail"/>. La promesse « jamais de message brut,
    /// tenue par construction » ne valait en réalité que pour <see cref="Error"/>.
    ///
    /// Pas de pile ici, contrairement à <see cref="Error"/> : un avertissement n'est
    /// pas un plantage, il se répète (un son introuvable à chaque lecture) et vingt
    /// lignes de pile par occurrence noieraient le journal qu'on vient de nettoyer.
    /// </summary>
    public void Warn(string message, Exception? ex)
        => Enqueue("WARN ", ex is null ? message : $"{message} — {SafeDetail(ex)}");

    public void Error(string message, Exception? ex = null)
        => Enqueue("ERROR", FormatError(message, ex));

    /// <summary>
    /// §10.3 (Correction v1.7, S2) : la promesse « jamais de message brut, y compris
    /// dans les exceptions » tenue *par construction*. `ex.Message` n'est joint qu'aux
    /// familles d'une **liste close** — <see cref="IOException"/>,
    /// <see cref="UnauthorizedAccessException"/>,
    /// <see cref="System.Runtime.InteropServices.COMException"/>,
    /// <see cref="System.ComponentModel.Win32Exception"/> : matériel, système, réseau,
    /// aucun contenu personnel. Pour **tout le reste** (attrape-tout des chemins où le
    /// texte est en vol, `JsonException` sur `history.json`, SDK Anthropic hors de notre
    /// contrôle) : le type seul, jamais le message. La pile est **toujours** conservée —
    /// principal outil de diagnostic, elle ne porte pas de contenu.
    ///
    /// Fonction PURE : c'est elle qui décide ce qui atteint le journal, et le motif
    /// existe déjà (`CredentialStore` ne journalise que le type, exprès). Voir Annexe D 146.
    /// </summary>
    internal static string FormatError(string message, Exception? ex)
    {
        if (ex is null) return message;
        return $"{message} — {SafeDetail(ex)}{Environment.NewLine}{ex.StackTrace}";
    }

    /// <summary>
    /// Le POINT DE DÉCISION du §10.3 : ce qu'une exception a le droit de laisser dans le
    /// journal. Extrait de <see cref="FormatError"/> pour être partagé par
    /// <see cref="Warn(string, Exception?)"/> et par le pont MCP (qui écrit sur stderr,
    /// sans logger) — sans quoi chaque canal réinvente son propre filtrage, et c'est
    /// exactement ainsi que la quinzaine de sites préformatés est apparue.
    /// Fonction PURE, testée.
    /// </summary>
    internal static string SafeDetail(Exception ex)
    {
        bool safeFamily = ex is IOException
            or UnauthorizedAccessException
            or System.Runtime.InteropServices.COMException
            or System.ComponentModel.Win32Exception;

        return safeFamily
            ? $"{ex.GetType().Name}: {ex.Message}"
            : ex.GetType().Name;   // pas de message pour les familles non sûres (S2)
    }

    private void Enqueue(string level, string message)
    {
        // §10.3 : « dégrader, jamais mourir » vaut AUSSI à la fermeture (C7, Annexe D 144).
        // Après Dispose (`CompleteAdding`), `TryAdd` lève `InvalidOperationException` : une
        // journalisation tardive — `FinalizeSession` sur un fil de pool après que l'arrêt a
        // disposé le journal — ne doit pas faire échouer la fin de session. Test d'abord,
        // puis try/catch pour la course résiduelle (Dispose entre le test et le TryAdd).
        if (_queue.IsAddingCompleted) return;
        var line = $"{DateTime.Now:HH:mm:ss.fff} [{level}] {message}";
        try
        {
            _queue.TryAdd(line);   // file pleine → ligne perdue plutôt que de bloquer l'appelant
        }
        catch (InvalidOperationException)
        {
            // course résiduelle : `CompleteAdding` a couru entre le test et le `TryAdd` → ligne perdue
        }
    }

    private void WriterLoop()
    {
        StreamWriter? writer = null;
        string currentDate = "";
        try
        {
            foreach (var line in _queue.GetConsumingEnumerable())
            {
                var now = DateTime.Now;
                var today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

                if (writer is not null && today != currentDate)
                {
                    Release(ref writer);   // minuit : on change de fichier
                }

                if (writer is null)
                {
                    // §10.3 : réessayée à CHAQUE ligne. Avant, une ouverture ratée
                    // sortait de la boucle et le processus restait muet à vie —
                    // exactement le sort des harnais d'auto-test (Annexe D 135).
                    writer = TryOpen(now);
                    currentDate = today;
                    if (writer is null) continue;   // ligne perdue, journal vivant
                }

                try
                {
                    writer.WriteLine(line);
                    if (_queue.Count == 0) writer.Flush();
                }
                catch
                {
                    // Volume retiré, disque plein : on relâche et on rouvrira à la
                    // ligne suivante. Dégrader, jamais mourir (§10.3).
                    Release(ref writer);
                }
            }
        }
        catch
        {
            // le journal ne doit jamais faire planter l'application (§1.1)
        }
        finally
        {
            Release(ref writer);
        }
    }

    /// <summary>
    /// §10.3 : ouvre le premier candidat disponible, ou rien. Le partage reste
    /// <see cref="FileShare.Read"/> — élargir à <c>ReadWrite</c> laisserait entrer un
    /// second écrivain, et deux flux en <c>Append</c> tiennent chacun leur position :
    /// ils s'écraseraient. C'est ce refus qui fait basculer sur le fichier suivant.
    /// </summary>
    private StreamWriter? TryOpen(DateTime day)
    {
        foreach (var path in CandidatePaths(_dir, day, Environment.ProcessId))
        {
            try
            {
                var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
                // StreamWriter n'écrit le BOM que sur un flux en position 0 : un
                // fichier déjà commencé n'en reçoit pas un second.
                return new StreamWriter(stream, Encoding.UTF8);
            }
            catch (IOException)
            {
                // fichier tenu par un autre processus → candidat suivant
            }
            catch (UnauthorizedAccessException)
            {
                // droits refusés → candidat suivant
            }
        }
        return null;
    }

    private static void Release(ref StreamWriter? writer)
    {
        try { writer?.Dispose(); } catch { /* le journal ne fait pas planter (§1.1) */ }
        writer = null;
    }

    private void TryRotate()
    {
        try
        {
            var limit = DateTime.Now.AddDays(-7);
            foreach (var f in System.IO.Directory.EnumerateFiles(_dir, "voxlocal-*.log"))
                if (File.GetLastWriteTime(f) < limit)
                    File.Delete(f);
        }
        catch
        {
            // rotation best-effort
        }
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        _writerThread.Join(TimeSpan.FromSeconds(2));
    }
}
