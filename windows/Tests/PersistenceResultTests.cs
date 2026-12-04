// Tests/PersistenceResultTests.cs — persistance explicite (§10.1, constat AST-10, part G1).
//
// Ce qu'on éprouve ici n'est PAS « le fichier finit par s'écrire » : c'est ce que dit le
// service quand l'écriture ÉCHOUE. Avant la correction, `SaveLocked` attrapait l'exception
// et rendait `void` — disque plein, profil en lecture seule, fichier tenu par un antivirus,
// l'appelant n'apprenait rien et l'UI annonçait « enregistré ».
//
// Un disque plein ne se provoque pas dans une suite de tests : on injecte le stockage
// (§10.1 contrat 6). Le dossier est temporaire ET le stockage est un double — sans les deux,
// éprouver un échec d'écriture toucherait aux réglages et à l'historique RÉELS de qui lance
// la compilation. Aucun texte d'utilisateur ici : des phrases synthétiques (§13).
using System.IO;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Système de fichiers réel, mais qui refuse d'écrire quand on le lui demande —
/// et qui COMPTE ce qu'on lui a demandé, pour prouver que l'écriture reste atomique.</summary>
internal sealed class FlakyStorage : IPersistentStore
{
    private readonly FileSystemStore _inner = FileSystemStore.Instance;

    /// <summary>Armé : la prochaine écriture de temporaire lève.</summary>
    public Exception? WriteFailure { get; set; }

    /// <summary>Armé : le prochain remplacement de la destination lève.</summary>
    public Exception? ReplaceFailure { get; set; }

    public int Replacements { get; private set; }
    public int Moves { get; private set; }

    public void CreateDirectory(string path) => _inner.CreateDirectory(path);

    public bool Exists(string path) => _inner.Exists(path);

    public string ReadAllText(string path) => _inner.ReadAllText(path);

    public void WriteAllText(string path, string contents)
    {
        if (WriteFailure is { } ex) throw ex;
        _inner.WriteAllText(path, contents);
    }

    public void Replace(string sourceFileName, string destinationFileName)
    {
        if (ReplaceFailure is { } ex) throw ex;
        Replacements++;
        _inner.Replace(sourceFileName, destinationFileName);
    }

    public void Move(string sourceFileName, string destinationFileName)
    {
        if (ReplaceFailure is { } ex) throw ex;
        Moves++;
        _inner.Move(sourceFileName, destinationFileName);
    }

    public void Delete(string path) => _inner.Delete(path);
}

/// <summary>Le classement d'une exception d'écriture en cause du domaine — fonction PURE,
/// c'est elle qui remplace « une exception système brute remontée à l'UI ».</summary>
public class PersistIssueClassificationTests
{
    /// <summary>ERROR_DISK_FULL, tel que le CLR l'enveloppe.</summary>
    private static IOException DiskFull() => new("plein") { HResult = unchecked((int)0x80070070) };

    [Fact]
    public void Un_disque_plein_ne_se_confond_pas_avec_un_dossier_absent()
    {
        Assert.Equal(PersistIssue.DiskFull, AtomicWrite.Classify(DiskFull()));
        Assert.Equal(PersistIssue.DestinationUnavailable,
            AtomicWrite.Classify(new DirectoryNotFoundException()));
        Assert.Equal(PersistIssue.AccessDenied,
            AtomicWrite.Classify(new UnauthorizedAccessException()));
        Assert.Equal(PersistIssue.DestinationUnavailable, AtomicWrite.Classify(new IOException()));
        Assert.Equal(PersistIssue.Unknown, AtomicWrite.Classify(new InvalidOperationException()));
    }

    [Fact]
    public void Un_echec_sans_cause_ne_reste_jamais_None()
    {
        // Un `PersistResult(false, None)` serait illisible pour l'UI : « échoué, tout va bien ».
        var result = PersistResult.Failed(PersistIssue.None);
        Assert.False(result.Succeeded);
        Assert.Equal(PersistIssue.Unknown, result.Issue);
    }

    [Fact]
    public void Chaque_cause_a_un_libelle_fixe_sans_chemin_ni_exception()
    {
        foreach (PersistIssue cause in Enum.GetValues<PersistIssue>())
        {
            var label = PersistResult.Describe(cause);
            Assert.False(string.IsNullOrWhiteSpace(label));
            Assert.DoesNotContain(":", label, StringComparison.Ordinal);
            Assert.DoesNotContain("Exception", label, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Aucun_libelle_de_cause_ne_nomme_le_service_qui_ecrit()
    {
        // `Describe` sert les réglages, l'historique et les favoris. Un libellé qui nomme
        // l'un d'eux ment pour les deux autres : « réglages non sérialisables » affiché
        // lors d'un échec d'écriture de l'historique (retouche d'examen du lot [G1]).
        // Le sujet de l'écriture appartient à l'APPELANT, la cause reste générique.
        string[] serviceWords = ["réglage", "historique", "favori"];
        foreach (PersistIssue cause in Enum.GetValues<PersistIssue>())
        {
            var label = PersistResult.Describe(cause);
            foreach (var word in serviceWords)
                Assert.DoesNotContain(word, label, StringComparison.OrdinalIgnoreCase);
        }
    }
}

/// <summary>Réglages et historique : ce que rend une écriture, et ce que devient la
/// mémoire quand le disque refuse.</summary>
public class PersistenceServicesTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly FlakyStorage _storage = new();

    public PersistenceServicesTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    private SettingsService NewSettings() => new(_log, _dir, _storage);

    private HistoryService NewHistory(SettingsService settings) =>
        new(_log, settings, _dir, _storage);

    // ---- Réglages -------------------------------------------------------------------

    [Fact]
    public void Reglages_une_ecriture_qui_echoue_ne_dit_jamais_reussi()
    {
        var settings = NewSettings();
        _storage.WriteFailure = new UnauthorizedAccessException("lecture seule");

        var result = settings.Save();

        Assert.False(result.Succeeded);
        Assert.Equal(PersistIssue.AccessDenied, result.Issue);
        Assert.Equal(result, settings.LastSave);
        Assert.False(File.Exists(Path.Combine(_dir, "settings.json")));
    }

    [Fact]
    public void Reglages_un_remplacement_qui_echoue_ne_dit_jamais_reussi()
    {
        var settings = NewSettings();
        Assert.True(settings.Save().Succeeded);        // le fichier existe : la suite REMPLACE

        _storage.ReplaceFailure = new IOException("plein") { HResult = unchecked((int)0x80070070) };
        var result = settings.Save();

        Assert.False(result.Succeeded);
        Assert.Equal(PersistIssue.DiskFull, result.Issue);
    }

    [Fact]
    public void Reglages_premiere_ecriture_par_deplacement_puis_remplacement_atomique()
    {
        // §10.1 contrat 5 : `File.Replace` échoue si la destination n'existe pas — la
        // première écriture passe par `Move`. Les suivantes remplacent, jamais en place.
        var settings = NewSettings();
        Assert.True(settings.Save().Succeeded);
        Assert.Equal(1, _storage.Moves);
        Assert.Equal(0, _storage.Replacements);

        Assert.True(settings.Save().Succeeded);
        Assert.Equal(1, _storage.Moves);
        Assert.Equal(1, _storage.Replacements);
    }

    [Fact]
    public void Reglages_le_disque_redevenu_disponible_reprend_sans_reessai_automatique()
    {
        var settings = NewSettings();
        settings.Current.Badge.Opacity = 0.55;
        _storage.WriteFailure = new IOException("volume déconnecté");
        Assert.False(settings.Save().Succeeded);
        Assert.False(File.Exists(Path.Combine(_dir, "settings.json")));

        // Rien ne réessaie tout seul : c'est le prochain Save() qui écrit.
        _storage.WriteFailure = null;
        var result = settings.Save();

        Assert.True(result.Succeeded);
        Assert.Contains("0.55", File.ReadAllText(Path.Combine(_dir, "settings.json")),
            StringComparison.Ordinal);
    }

    // ---- Historique -----------------------------------------------------------------

    [Fact]
    public void Historique_Add_qui_echoue_garde_le_texte_recuperable()
    {
        // §10.1 contrat 3 : on ne jette JAMAIS une dictée parce que le disque a refusé.
        var history = NewHistory(NewSettings());
        _storage.WriteFailure = new IOException("plein") { HResult = unchecked((int)0x80070070) };

        var result = history.Add("phrase de test numero un", 1.5);

        Assert.False(result.Succeeded);
        Assert.Equal(PersistIssue.DiskFull, result.Issue);
        var memory = Assert.Single(history.GetRecent(10));
        Assert.Equal("phrase de test numero un", memory.Text);
    }

    [Fact]
    public void Historique_Clear_qui_echoue_laisse_memoire_et_disque_coherents()
    {
        // §10.1 contrat 2 : le candidat vide est persisté AVANT d'être publié. Sans ça,
        // la mémoire était vidée puis l'écriture échouait : suppression annoncée, historique
        // intact au prochain démarrage.
        var settings = NewSettings();
        var history = NewHistory(settings);
        Assert.True(history.Add("phrase de test numero deux", 2.0).Succeeded);
        var path = Path.Combine(_dir, "history.json");
        Assert.Contains("phrase de test numero deux", File.ReadAllText(path), StringComparison.Ordinal);

        _storage.WriteFailure = new UnauthorizedAccessException("fichier tenu");
        var result = history.Clear();

        Assert.False(result.Succeeded);
        Assert.Equal("phrase de test numero deux", Assert.Single(history.GetRecent(10)).Text);
        Assert.Contains("phrase de test numero deux", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void Historique_Clear_qui_reussit_vide_la_memoire_et_le_disque()
    {
        var history = NewHistory(NewSettings());
        Assert.True(history.Add("phrase de test numero trois", 3.0).Succeeded);

        Assert.True(history.Clear().Succeeded);

        Assert.Empty(history.GetRecent(10));
        Assert.DoesNotContain("phrase de test numero trois",
            File.ReadAllText(Path.Combine(_dir, "history.json")), StringComparison.Ordinal);
    }

    [Fact]
    public void Historique_le_repertoire_injecte_ne_touche_jamais_celui_de_l_utilisateur()
    {
        // §10.1 contrat 6 : sans ce paramètre, les trois tests ci-dessus écriraient dans
        // %APPDATA%\VoxLocal\history.json — l'historique réel de qui lance la suite.
        var history = NewHistory(NewSettings());
        Assert.True(history.Add("phrase de test numero quatre", 4.0).Succeeded);

        Assert.True(File.Exists(Path.Combine(_dir, "history.json")));
    }
}
