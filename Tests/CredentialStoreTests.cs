// Tests du stockage chiffré de la clé API Claude (lot 17, §10.3).
// Chaque test travaille dans un dossier temporaire : écrire dans %APPDATA%\VoxLocal
// écraserait la vraie clé de la personne qui lance la suite.
using System.IO;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class CredentialStoreTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();

    public CredentialStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        // CA1816 : un type non scellé qui implémente IDisposable doit neutraliser
        // le finaliseur d'un éventuel dérivé, sinon celui-ci serait libéré deux fois.
        GC.SuppressFinalize(this);
    }

    private CredentialStore NewStore() => new(_log, _dir);

    [Fact]
    public void SansCleAucunFichier()
    {
        var store = NewStore();
        Assert.False(store.HasKey());
        Assert.Null(store.Load());
    }

    [Fact]
    public void AllerRetourChiffrement()
    {
        const string key = "sk-ant-api03-EXEMPLE-de-cle-pour-le-test-0123456789";
        var store = NewStore();

        Assert.True(store.Save(key));
        Assert.True(store.HasKey());
        Assert.Equal(key, store.Load());

        // Une nouvelle instance relit le même fichier : c'est le cas réel
        // (redémarrage de l'application).
        Assert.Equal(key, NewStore().Load());
    }

    [Fact]
    public void LeFichierNeContientPasLaCleEnClair()
    {
        const string key = "sk-ant-api03-SECRET-A-NE-PAS-RETROUVER";
        NewStore().Save(key);

        var onDisk = File.ReadAllText(Path.Combine(_dir, "credentials.dat"));
        Assert.DoesNotContain("SECRET-A-NE-PAS-RETROUVER", onDisk);
        Assert.DoesNotContain("sk-ant", onDisk);
    }

    [Fact]
    public void ReecritureRemplaceLAncienneCle()
    {
        var store = NewStore();
        store.Save("sk-ant-premiere");
        store.Save("sk-ant-seconde");
        Assert.Equal("sk-ant-seconde", store.Load());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SauverDuVideEfface(string? blank)
    {
        var store = NewStore();
        store.Save("sk-ant-quelque-chose");
        Assert.True(store.HasKey());

        Assert.True(store.Save(blank));
        Assert.False(store.HasKey());
        Assert.Null(store.Load());
    }

    [Fact]
    public void EffacerSupprimeLeFichier()
    {
        var store = NewStore();
        store.Save("sk-ant-quelque-chose");
        store.Clear();
        Assert.False(store.HasKey());
    }

    [Fact]
    public void EffacerSansCleNeLevePas()
    {
        NewStore().Clear();   // ne doit pas jeter
        Assert.False(NewStore().HasKey());
    }

    [Fact]
    public void FichierCorrompuEquivautAAucuneCle()
    {
        // Cas réel : credentials.dat restauré depuis une sauvegarde faite sous un
        // autre compte Windows. DPAPI refuse de déchiffrer — l'application doit
        // repartir sur « pas de clé », pas jeter une exception au démarrage.
        File.WriteAllText(Path.Combine(_dir, "credentials.dat"), "ceci n'est pas du base64 DPAPI");
        var store = NewStore();
        Assert.True(store.HasKey());    // le fichier existe…
        Assert.Null(store.Load());    // …mais ne donne rien
    }

    [Fact]
    public void LesEspacesAutourDeLaCleSontIgnores()
    {
        var store = NewStore();
        store.Save("  sk-ant-avec-espaces  ");
        Assert.Equal("sk-ant-avec-espaces", store.Load());
    }

    // ---- §7.18.7 : une clé par prestataire (plan 27) ----

    [Fact]
    public void DeuxPrestatairesSontIsoles()
    {
        var store = NewStore();
        store.Save("anthropic", "sk-ant-la-cle-anthropic");
        store.Save("openai-compat", "sk-proj-la-cle-compatible");

        // Chacun relit la sienne : c'est tout l'intérêt du fichier séparé — enregistrer
        // une clé chez l'un ne doit jamais écraser celle de l'autre.
        Assert.Equal("sk-ant-la-cle-anthropic", store.Load("anthropic"));
        Assert.Equal("sk-proj-la-cle-compatible", store.Load("openai-compat"));
        Assert.True(File.Exists(Path.Combine(_dir, "credentials.dat")));
        Assert.True(File.Exists(Path.Combine(_dir, "credentials-openai-compat.dat")));

        // Effacer l'un laisse l'autre intact (retirer sa clé compatible ne doit pas
        // déconnecter Claude).
        store.Clear("openai-compat");
        Assert.False(store.HasKey("openai-compat"));
        Assert.True(store.HasKey("anthropic"));
        Assert.Equal("sk-ant-la-cle-anthropic", store.Load());
    }

    [Fact]
    public void LePrestataireHistoriqueRelitLeFichierSansIdentifiant()
    {
        // Le parc existant : credentials.dat écrit par une version d'avant le plan 27.
        // « anthropic » doit le retrouver tel quel — aucune migration, aucun renommage.
        var store = NewStore();
        store.Save("sk-ant-ecrite-sans-identifiant");

        Assert.True(store.HasKey("anthropic"));
        Assert.Equal("sk-ant-ecrite-sans-identifiant", store.Load("anthropic"));
        Assert.False(File.Exists(Path.Combine(_dir, "credentials-anthropic.dat")));

        // Et réciproquement : écrire par l'identifiant retombe sur le même fichier.
        store.Save("anthropic", "sk-ant-ecrite-avec-identifiant");
        Assert.Equal("sk-ant-ecrite-avec-identifiant", store.Load());
    }

    [Fact]
    public void LEntropieEstPropreAuPrestataire()
    {
        // L'entropie porte l'identifiant : un blob d'un autre prestataire, même déposé
        // sous le nom du fichier historique, ne se déchiffre pas — il est traité comme
        // « pas de clé », jamais rendu à la place de la bonne.
        var store = NewStore();
        store.Save("openai-compat", "sk-proj-cle-compatible");
        File.Copy(
            Path.Combine(_dir, "credentials-openai-compat.dat"),
            Path.Combine(_dir, "credentials.dat"));

        Assert.Null(store.Load());
        Assert.Equal("sk-proj-cle-compatible", store.Load("openai-compat"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Anthropic")]                             // majuscule
    [InlineData("openai_compat")]                         // souligné
    [InlineData("openai compat")]                         // espace
    [InlineData("../evasion")]                            // séparateur de chemin
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]     // 33 caractères
    public void UnIdentifiantInvalideLeveUneException(string providerId)
    {
        // L'identifiant devient un nom de fichier : le motif [a-z0-9-]{1,32} est la
        // seule barrière. Les quatre portes d'entrée la franchissent.
        var store = NewStore();
        Assert.Throws<ArgumentException>(() => store.HasKey(providerId));
        Assert.Throws<ArgumentException>(() => store.Load(providerId));
        Assert.Throws<ArgumentException>(() => store.Save(providerId, "sk-peu-importe"));
        Assert.Throws<ArgumentException>(() => store.Clear(providerId));
    }

    [Theory]
    [InlineData("sk-ant-api03-abcdefghijklmnop", "sk-ant-…mnop")]
    [InlineData("court", "•••••")]
    [InlineData("", "")]
    public void LeMasqueNeRevelePasLaCle(string key, string expected)
        => Assert.Equal(expected, CredentialStore.Mask(key));
}

/// <summary>
/// §7.12.1 : la porte d'entrée de la fonctionnalité. Tant que ces deux conditions ne
/// sont pas réunies, le bouton IA n'apparaît dans aucune bulle et aucun texte ne peut
/// sortir de la machine. C'est le garde-fou de la promesse « hors ligne » (§1.1) —
/// s'il cède, la fonctionnalité s'expose sur une installation qui n'a rien demandé.
/// </summary>
public class AiAvailabilityTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly SettingsService _settings;
    private readonly CredentialStore _credentials;
    private readonly AiRewriteService _ai;

    public AiAvailabilityTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _settings = new SettingsService(_log);
        _settings.Load();                       // jamais Save() : on ne touche pas au vrai fichier
        _credentials = new CredentialStore(_log, _dir);
        _ai = new AiRewriteService(_log, _settings, _credentials);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        // CA1816 : un type non scellé qui implémente IDisposable doit neutraliser
        // le finaliseur d'un éventuel dérivé, sinon celui-ci serait libéré deux fois.
        GC.SuppressFinalize(this);
    }

    [Theory]
    [InlineData(false, false)]   // ni activé ni clé
    [InlineData(true, false)]    // activé mais sans clé
    [InlineData(false, true)]    // clé présente mais désactivé
    public void IndisponibleTantQueLesDeuxConditionsNeSontPasReunies(bool enabled, bool withKey)
    {
        _settings.Current.Ai.Enabled = enabled;
        if (withKey) _credentials.Save("sk-ant-test");

        Assert.False(_ai.IsAvailable);
    }

    [Fact]
    public void DisponibleUniquementAvecActivationEtCle()
    {
        _settings.Current.Ai.Enabled = true;
        _credentials.Save("sk-ant-test");

        Assert.True(_ai.IsAvailable);
    }

    [Fact]
    public void EffacerLaCleRendIndisponibleImmediatement()
    {
        _settings.Current.Ai.Enabled = true;
        _credentials.Save("sk-ant-test");
        Assert.True(_ai.IsAvailable);

        _credentials.Clear();
        Assert.False(_ai.IsAvailable);
    }

    [Fact]
    public async Task DesactiveeAucunAppelNEstTente()
    {
        // Même avec une clé, une retouche demandée alors que le réglage est décoché
        // doit être refusée AVANT toute requête réseau.
        _settings.Current.Ai.Enabled = false;
        _credentials.Save("sk-ant-test");

        var result = await _ai.RewriteAsync("texte", "corrige", CancellationToken.None);
        Assert.Equal(AiRewriteStatus.Disabled, result.Status);
    }

    [Fact]
    public async Task SansCleAucunAppelNEstTente()
    {
        _settings.Current.Ai.Enabled = true;

        var result = await _ai.RewriteAsync("texte", "corrige", CancellationToken.None);
        Assert.Equal(AiRewriteStatus.NoKey, result.Status);
    }

    [Theory]
    [InlineData("", "corrige")]
    [InlineData("   ", "corrige")]
    [InlineData("texte", "")]
    [InlineData("texte", "   ")]
    public async Task EntreeVideRefuseeSansAppel(string text, string instruction)
    {
        _settings.Current.Ai.Enabled = true;
        _credentials.Save("sk-ant-test");

        var result = await _ai.RewriteAsync(text, instruction, CancellationToken.None);
        Assert.Equal(AiRewriteStatus.Failed, result.Status);
        Assert.NotNull(result.Message);
    }
}

/// <summary>Bornes appliquées au chargement des réglages IA (§7.12, SettingsService.Sanitize).</summary>
public class AiSettingsTests
{
    [Fact]
    public void LeDefautEstDesactiveEtSansConsentement()
    {
        // Garde-fou de la promesse « hors ligne » (§1) : une installation neuve
        // n'envoie rien tant que l'utilisateur n'a pas explicitement agi.
        var s = Settings.CreateDefault();
        Assert.False(s.Ai.Enabled);
        Assert.False(s.Ai.ConsentGiven);
    }

    [Fact]
    public void LeModeleParDefautFaitPartieDesModelesProposes()
    {
        var s = Settings.CreateDefault();
        Assert.Contains(AiSettings.AvailableModels, m => m.Id == s.Ai.Model);
    }

    // ─── §7.12.1 (audit 29/07/2026, S4) : migration du consentement ─────────────

    /// <summary>Une installation d'avant le dialogue du §7.12.1 où la retouche IA était
    /// déjà activée avait opté en substance : `Sanitize` pose `ConsentGiven` pour ne
    /// jamais re-demander un consentement donné.</summary>
    [Fact]
    public void MigrationPoseLeConsentementSiLaRetoucheEtaitDejaActivee()
    {
        var s = Settings.CreateDefault();
        s.Ai.Enabled = true;
        s.Ai.ConsentGiven = false;   // champ mort d'avant ce lot

        SettingsService.Sanitize(s);

        Assert.True(s.Ai.ConsentGiven);
    }

    /// <summary>Le miroir indispensable : une installation où la retouche IA n'a jamais été
    /// activée ne se voit JAMAIS armer un consentement qu'elle n'a pas donné. C'est la
    /// garde `Enabled` de la migration qui le tient (§7.12.1, règle 1).</summary>
    [Fact]
    public void MigrationNArmeJamaisLeConsentementSiLaRetoucheEstDesactivee()
    {
        var s = Settings.CreateDefault();
        s.Ai.Enabled = false;
        s.Ai.ConsentGiven = false;

        SettingsService.Sanitize(s);

        Assert.False(s.Ai.ConsentGiven);
    }

    [Fact]
    public void LesIdentifiantsDeModeleSontUniques()
    {
        var ids = AiSettings.AvailableModels.Select(m => m.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }
}
