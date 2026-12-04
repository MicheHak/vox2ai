// Journal — choix du fichier et repli quand un autre processus le tient (§10.3).
//
// Le défaut d'Annexe D 135 était invisible par construction : un journal qui n'écrit
// rien ne peut pas signaler qu'il n'écrit rien. Il n'a été trouvé qu'en comparant deux
// exécutions du même `--transcribe`, l'une l'application arrêtée, l'autre lancée. Ce que
// ce fichier ancre, c'est la seule partie qui décide — OÙ va la ligne — plus une
// vérification de bout en bout du repli, parce que le partage de fichiers Windows ne se
// raisonne pas de tête (il est symétrique, et c'est justement ce qui piège).
//
// Même doctrine qu'au lot 19 (`BuildInvocation`) et au lot 20 (`ShouldAutoCorrect`).
using System.IO;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class LoggerTests
{
    private static readonly DateTime Day = new(2026, 7, 28);

    // ─── La fonction pure : l'ordre des candidats ────────────────────────────

    [Fact]
    public void LeFichierPartageDuJourEstToujoursEssayeEnPremier()
    {
        var paths = Logger.CandidatePaths(@"C:\logs", Day, 4242);

        Assert.Equal(2, paths.Count);
        Assert.Equal(@"C:\logs\voxlocal-2026-07-28.log", paths[0]);
    }

    [Fact]
    public void LeRepliPorteLeNumeroDeProcessus()
    {
        var paths = Logger.CandidatePaths(@"C:\logs", Day, 4242);

        Assert.Equal(@"C:\logs\voxlocal-2026-07-28-pid4242.log", paths[1]);
    }

    [Fact]
    public void DeuxProcessusNeVisentJamaisLeMemeFichierDeRepli()
    {
        var a = Logger.CandidatePaths(@"C:\logs", Day, 100);
        var b = Logger.CandidatePaths(@"C:\logs", Day, 200);

        Assert.Equal(a[0], b[0]);          // même fichier partagé convoité
        Assert.NotEqual(a[1], b[1]);       // replis disjoints
    }

    [Fact]
    public void LaRotationA7JoursCouvreLesDeuxCandidats()
    {
        // TryRotate énumère `voxlocal-*.log` : un repli qui échapperait au motif
        // s'accumulerait indéfiniment, une session de Claude Code après l'autre.
        foreach (var path in Logger.CandidatePaths(@"C:\logs", Day, 4242))
        {
            string name = Path.GetFileName(path);
            Assert.StartsWith("voxlocal-", name);
            Assert.EndsWith(".log", name);
        }
    }

    [Fact]
    public void LeJourChangeLeNomDesDeuxCandidats()
    {
        var previousDay = Logger.CandidatePaths(@"C:\logs", Day.AddDays(-1), 7);
        var day = Logger.CandidatePaths(@"C:\logs", Day, 7);

        Assert.Equal(@"C:\logs\voxlocal-2026-07-27.log", previousDay[0]);
        Assert.Equal(@"C:\logs\voxlocal-2026-07-27-pid7.log", previousDay[1]);
        Assert.NotEqual(previousDay[0], day[0]);
    }

    // ─── Le repli réel : le comportement qui manquait ────────────────────────

    [Fact]
    public void UnJournalEcritDansLeFichierDuJourQuandIlEstLibre()
    {
        string dir = CreateTempFolder();
        try
        {
            using (var log = new Logger(dir))
            {
                log.Info("ligne témoin");
            }   // Dispose attend le thread d'écriture

            var files = Directory.GetFiles(dir, "voxlocal-*.log");
            string unique = Assert.Single(files);
            Assert.DoesNotContain("-pid", Path.GetFileName(unique));
            Assert.Contains("ligne témoin", File.ReadAllText(unique));
        }
        finally { Delete(dir); }
    }

    [Fact]
    public void UnSecondEcrivainBasculeSurSonPropreFichierAuLieuDeMourir()
    {
        // Le cas exact du §2.5 : `--transcribe` ou un auto-test lancé pendant que
        // l'application tourne. Avant Annexe D 135, ce processus perdait TOUT son
        // journal — silencieusement, et pour le restant de sa vie.
        string dir = CreateTempFolder();
        try
        {
            string share = Logger.CandidatePaths(dir, DateTime.Now, Environment.ProcessId)[0];

            // On tient le fichier du jour exactement comme le fait l'instance vivante.
            using (new FileStream(share, FileMode.Append, FileAccess.Write, FileShare.Read))
            using (var log = new Logger(dir))
            {
                log.Info("ligne du processus surnuméraire");
            }

            string fallback = Logger.CandidatePaths(dir, DateTime.Now, Environment.ProcessId)[1];
            Assert.True(File.Exists(fallback), "le second écrivain n'a créé aucun fichier de repli");
            Assert.Contains("ligne du processus surnuméraire", File.ReadAllText(fallback));
        }
        finally { Delete(dir); }
    }

    [Fact]
    public void LeJournalSurvitAUneIndisponibilitePassagereDuFichier()
    {
        // « Une ligne peut être perdue, jamais le journal entier » (§10.3). On tient
        // les DEUX candidats pendant la première ligne, puis on relâche : la seconde
        // doit passer. Avant, la première exception tuait le thread d'écriture.
        string dir = CreateTempFolder();
        try
        {
            var candidates = Logger.CandidatePaths(dir, DateTime.Now, Environment.ProcessId);
            using (var log = new Logger(dir))
            {
                var locks = candidates
                    .Select(c => new FileStream(c, FileMode.Append, FileAccess.Write, FileShare.Read))
                    .ToList();

                log.Info("ligne perdue");
                Thread.Sleep(300);                       // laisser le thread échouer
                foreach (var v in locks) v.Dispose();  // le disque redevient disponible

                log.Info("ligne rescapée");
                Thread.Sleep(300);
            }   // Dispose relâche le fichier : un lecteur nu ne peut pas l'ouvrir avant

            string content = string.Concat(candidates.Where(File.Exists).Select(File.ReadAllText));
            Assert.Contains("ligne rescapée", content);
        }
        finally { Delete(dir); }
    }

    // ─── L'arrêt : journaliser après Dispose ne tue plus la fin de session ───

    [Fact]
    public void JournaliserApresDisposeNeLevePas()
    {
        // C7 (Annexe D 144) : « Quitter » pendant une dictée fait journaliser
        // `FinalizeSession` (fil de pool) APRÈS que l'arrêt a disposé le journal. Avant,
        // `TryAdd` levait après `CompleteAdding` → `FinalizeSession` échouait en silence,
        // `SessionEnded` jamais levé. Le journal doit dégrader, pas mourir, même à la
        // fermeture (§10.3). Les trois voies — Info, Warn, Error — passent par `Enqueue`.
        string dir = CreateTempFolder();
        try
        {
            var log = new Logger(dir);
            log.Info("avant Dispose");
            log.Dispose();

            var ex = Record.Exception(() =>
            {
                log.Info("après Dispose");
                log.Warn("après Dispose");
                log.Error("après Dispose", new InvalidOperationException("piège"));
            });

            Assert.Null(ex);
        }
        finally { Delete(dir); }
    }

    // ─── S2 : le message d'exception filtré par une liste close de familles sûres ─

    [Fact]
    public void UneExceptionInconnueNeLaissePasSonMessageDansLeJournal()
    {
        // §10.3 (S2, Annexe D 146) : hors de la liste close, `ex.Message` peut porter du
        // contenu personnel (`JsonException` sur `history.json` citant une transcription,
        // attrape-tout d'`AiRewriteService`/`TranscriptionSession`, SDK Anthropic hors de
        // notre contrôle). Seul le type est journalisé — jamais le message. Sans le filtre,
        // l'ancien `Logger.Error` concaténait `ex.Message` pour n'importe quelle exception.
        const string trap = "TRANSCRIPTION-CONFIDENTIELLE";
        var line = Logger.FormatError("échec inattendu", new InvalidOperationException(trap));

        Assert.DoesNotContain(trap, line);                         // message écarté
        Assert.Contains(nameof(InvalidOperationException), line);   // type conservé (diagnostic)
        Assert.Contains("échec inattendu", line);                   // message de code conservé
    }

    [Fact]
    public void UneExceptionDeFamilleSureConserveSonMessage()
    {
        // Matériel, système, réseau : aucun contenu personnel, le message aide au
        // diagnostic. `IOException` est dans la liste close — son message passe.
        var line = Logger.FormatError("écriture impossible", new IOException("disque plein"));

        Assert.Contains("disque plein", line);
        Assert.Contains(nameof(IOException), line);
    }

    [Fact]
    public void LaPileEstConserveePourLesDeuxFamilles()
    {
        // Piège explicite du lot D : ne JAMAIS exclure la pile — elle est le principal
        // outil de diagnostic et ne porte pas de contenu. Vérifié sur une exception
        // réellement levée (StackTrace non nul).
        var line = Logger.FormatError("échec", ThrowAndCatch(new InvalidOperationException("x")));

        Assert.Contains(nameof(ThrowAndCatch), line);   // la pile cite la méthode qui a levé
    }

    private static Exception ThrowAndCatch(Exception toThrow)
    {
        try { throw toThrow; }
        catch (Exception ex) { return ex; }
    }

    // ─── Utilitaires ─────────────────────────────────────────────────────────

    private static string CreateTempFolder()
    {
        string dir = Path.Combine(Path.GetTempPath(), "voxlocal-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void Delete(string dir)
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* nettoyage best-effort */ }
    }
}
