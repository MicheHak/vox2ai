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
    private static readonly DateTime Jour = new(2026, 7, 28);

    // ─── La fonction pure : l'ordre des candidats ────────────────────────────

    [Fact]
    public void LeFichierPartageDuJourEstToujoursEssayeEnPremier()
    {
        var chemins = Logger.CandidatePaths(@"C:\logs", Jour, 4242);

        Assert.Equal(2, chemins.Count);
        Assert.Equal(@"C:\logs\voxlocal-2026-07-28.log", chemins[0]);
    }

    [Fact]
    public void LeRepliPorteLeNumeroDeProcessus()
    {
        var chemins = Logger.CandidatePaths(@"C:\logs", Jour, 4242);

        Assert.Equal(@"C:\logs\voxlocal-2026-07-28-pid4242.log", chemins[1]);
    }

    [Fact]
    public void DeuxProcessusNeVisentJamaisLeMemeFichierDeRepli()
    {
        var a = Logger.CandidatePaths(@"C:\logs", Jour, 100);
        var b = Logger.CandidatePaths(@"C:\logs", Jour, 200);

        Assert.Equal(a[0], b[0]);          // même fichier partagé convoité
        Assert.NotEqual(a[1], b[1]);       // replis disjoints
    }

    [Fact]
    public void LaRotationA7JoursCouvreLesDeuxCandidats()
    {
        // TryRotate énumère `voxlocal-*.log` : un repli qui échapperait au motif
        // s'accumulerait indéfiniment, une session de Claude Code après l'autre.
        foreach (var chemin in Logger.CandidatePaths(@"C:\logs", Jour, 4242))
        {
            string nom = Path.GetFileName(chemin);
            Assert.StartsWith("voxlocal-", nom);
            Assert.EndsWith(".log", nom);
        }
    }

    [Fact]
    public void LeJourChangeLeNomDesDeuxCandidats()
    {
        var veille = Logger.CandidatePaths(@"C:\logs", Jour.AddDays(-1), 7);
        var jour = Logger.CandidatePaths(@"C:\logs", Jour, 7);

        Assert.Equal(@"C:\logs\voxlocal-2026-07-27.log", veille[0]);
        Assert.Equal(@"C:\logs\voxlocal-2026-07-27-pid7.log", veille[1]);
        Assert.NotEqual(veille[0], jour[0]);
    }

    // ─── Le repli réel : le comportement qui manquait ────────────────────────

    [Fact]
    public void UnJournalEcritDansLeFichierDuJourQuandIlEstLibre()
    {
        string dir = CreerDossierTemporaire();
        try
        {
            using (var log = new Logger(dir))
            {
                log.Info("ligne témoin");
            }   // Dispose attend le thread d'écriture

            var fichiers = Directory.GetFiles(dir, "voxlocal-*.log");
            string unique = Assert.Single(fichiers);
            Assert.DoesNotContain("-pid", Path.GetFileName(unique));
            Assert.Contains("ligne témoin", File.ReadAllText(unique));
        }
        finally { Supprimer(dir); }
    }

    [Fact]
    public void UnSecondEcrivainBasculeSurSonPropreFichierAuLieuDeMourir()
    {
        // Le cas exact du §2.5 : `--transcribe` ou un auto-test lancé pendant que
        // l'application tourne. Avant Annexe D 135, ce processus perdait TOUT son
        // journal — silencieusement, et pour le restant de sa vie.
        string dir = CreerDossierTemporaire();
        try
        {
            string partage = Logger.CandidatePaths(dir, DateTime.Now, Environment.ProcessId)[0];

            // On tient le fichier du jour exactement comme le fait l'instance vivante.
            using (new FileStream(partage, FileMode.Append, FileAccess.Write, FileShare.Read))
            using (var log = new Logger(dir))
            {
                log.Info("ligne du processus surnuméraire");
            }

            string repli = Logger.CandidatePaths(dir, DateTime.Now, Environment.ProcessId)[1];
            Assert.True(File.Exists(repli), "le second écrivain n'a créé aucun fichier de repli");
            Assert.Contains("ligne du processus surnuméraire", File.ReadAllText(repli));
        }
        finally { Supprimer(dir); }
    }

    [Fact]
    public void LeJournalSurvitAUneIndisponibilitePassagereDuFichier()
    {
        // « Une ligne peut être perdue, jamais le journal entier » (§10.3). On tient
        // les DEUX candidats pendant la première ligne, puis on relâche : la seconde
        // doit passer. Avant, la première exception tuait le thread d'écriture.
        string dir = CreerDossierTemporaire();
        try
        {
            var candidats = Logger.CandidatePaths(dir, DateTime.Now, Environment.ProcessId);
            using (var log = new Logger(dir))
            {
                var verrous = candidats
                    .Select(c => new FileStream(c, FileMode.Append, FileAccess.Write, FileShare.Read))
                    .ToList();

                log.Info("ligne perdue");
                Thread.Sleep(300);                       // laisser le thread échouer
                foreach (var v in verrous) v.Dispose();  // le disque redevient disponible

                log.Info("ligne rescapée");
                Thread.Sleep(300);
            }   // Dispose relâche le fichier : un lecteur nu ne peut pas l'ouvrir avant

            string contenu = string.Concat(candidats.Where(File.Exists).Select(File.ReadAllText));
            Assert.Contains("ligne rescapée", contenu);
        }
        finally { Supprimer(dir); }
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
        string dir = CreerDossierTemporaire();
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
        finally { Supprimer(dir); }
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
        const string piege = "TRANSCRIPTION-CONFIDENTIELLE";
        var ligne = Logger.FormatError("échec inattendu", new InvalidOperationException(piege));

        Assert.DoesNotContain(piege, ligne);                         // message écarté
        Assert.Contains(nameof(InvalidOperationException), ligne);   // type conservé (diagnostic)
        Assert.Contains("échec inattendu", ligne);                   // message de code conservé
    }

    [Fact]
    public void UneExceptionDeFamilleSureConserveSonMessage()
    {
        // Matériel, système, réseau : aucun contenu personnel, le message aide au
        // diagnostic. `IOException` est dans la liste close — son message passe.
        var ligne = Logger.FormatError("écriture impossible", new IOException("disque plein"));

        Assert.Contains("disque plein", ligne);
        Assert.Contains(nameof(IOException), ligne);
    }

    [Fact]
    public void LaPileEstConserveePourLesDeuxFamilles()
    {
        // Piège explicite du lot D : ne JAMAIS exclure la pile — elle est le principal
        // outil de diagnostic et ne porte pas de contenu. Vérifié sur une exception
        // réellement levée (StackTrace non nul).
        var ligne = Logger.FormatError("échec", LeverEtAttraper(new InvalidOperationException("x")));

        Assert.Contains(nameof(LeverEtAttraper), ligne);   // la pile cite la méthode qui a levé
    }

    private static Exception LeverEtAttraper(Exception aLever)
    {
        try { throw aLever; }
        catch (Exception ex) { return ex; }
    }

    // ─── Utilitaires ─────────────────────────────────────────────────────────

    private static string CreerDossierTemporaire()
    {
        string dir = Path.Combine(Path.GetTempPath(), "voxlocal-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void Supprimer(string dir)
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* nettoyage best-effort */ }
    }
}
