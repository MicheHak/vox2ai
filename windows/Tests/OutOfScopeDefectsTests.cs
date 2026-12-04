// Tests/OutOfScopeDefectsTests.cs — les défauts que l'agent de campagne a RELEVÉS sans
// les corriger (harness/BUGS.md), traités le 30/07/2026. Chacun était hors du périmètre
// de la tâche du tour où il a été vu ; aucun n'était couvert par un test.
//
// Ils ont un trait commun : tous sont MUETS. Une casse qui n'apparie pas sous une locale
// turque, un `ex.Message` qui contourne le filtre du journal, un pool HTTP jamais fermé —
// rien ne se voit à l'usage, aucun analyseur ne les signale.
//
// Aucun de ces tests n'atteint le réseau, le micro, le presse-papiers ni le disque.
using System.Globalization;
using System.IO;
using Anthropic;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class OutOfScopeDefectsTests
{
    // ─── Vocabulaire : appariement de casse invariant (découvert en L2b) ─────

    /// <summary>Joue une action sous une culture donnée, puis restaure. La culture est
    /// propre au thread : xUnit peut paralléliser, donc on ne la laisse jamais posée.</summary>
    private static void UnderCulture(string name, Action action)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            action();
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    [InlineData("tr-TR")]   // le cas qui cassait : « I » sans point ≠ « i » pointé
    [InlineData("az-Latn-AZ")]
    public void Le_vocabulaire_apparie_la_casse_independamment_de_la_locale(string culture)
    {
        // `RegexOptions.IgnoreCase` SEUL fait suivre la culture courante à l'appariement.
        // En turc, « I » majuscule correspond à « ı » (sans point) et non à « i » : la
        // règle ci-dessous ne matchait donc PAS « Ix » sur une machine turque. Le test
        // L2b avait dû CONTOURNER le problème en choisissant un mot sans « i ».
        var rules = new List<VocabularyRule> { new() { From = "ix", To = "IX" } };

        UnderCulture(culture, () =>
        {
            string output = VocabularyService.Apply("Ix et ix", rules, out int n);
            Assert.Equal(2, n);
            Assert.Equal("IX et IX", output);
        });
    }

    [Fact]
    public void Le_vocabulaire_reste_deterministe_sur_la_casse_de_sortie()
    {
        // Non-régression du CA1304 déjà traité en L2b : la majuscule initiale rendue
        // quand la source en portait une ne doit pas non plus dépendre de la locale.
        var rules = new List<VocabularyRule> { new() { From = "marge", To = "merge" } };
        UnderCulture("tr-TR", () =>
        {
            Assert.Equal("Merge", VocabularyService.Apply("Marge", rules, out _));
            Assert.Equal("merge", VocabularyService.Apply("marge", rules, out _));
        });
    }

    // ─── Journal : le filtre S2 s'applique AUSSI aux avertissements ──────────

    [Fact]
    public void Une_famille_sure_garde_son_message()
    {
        // IO, accès refusé, COM, Win32 : matériel et système, aucun contenu personnel.
        // Le message y est le seul diagnostic utile (quel fichier, quel code d'erreur).
        string detail = Logger.SafeDetail(new IOException("le fichier X est verrouillé"));
        Assert.Contains("IOException", detail, StringComparison.Ordinal);
        Assert.Contains("le fichier X est verrouillé", detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("le texte dicté de l'utilisateur")]
    [InlineData("réponse brute d'une API")]
    public void Une_famille_non_sure_ne_laisse_que_son_type(string sensitiveMessage)
    {
        // Tout le reste : les chemins où le texte est EN VOL. Le type suffit à
        // diagnostiquer, le message pourrait porter une transcription entière.
        string detail = Logger.SafeDetail(new InvalidOperationException(sensitiveMessage));
        Assert.Equal("InvalidOperationException", detail);
        Assert.DoesNotContain(sensitiveMessage, detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Un_avertissement_passe_par_le_meme_filtre_qu_une_erreur()
    {
        // LE défaut : `Warn` n'avait pas de surcharge à exception, donc une quinzaine de
        // sites écrivaient `Warn($"… {ex.Message}")` — hors de portée du filtre. La
        // promesse du §10.3 ne valait en fait que pour `Error`.
        var sensitive = new InvalidOperationException("transcription confidentielle");
        Assert.DoesNotContain("transcription confidentielle",
            Logger.SafeDetail(sensitive), StringComparison.Ordinal);

        // Et la pile n'est PAS jointe à un avertissement (elle l'est à une erreur) :
        // un son introuvable se journalise à chaque lecture.
        Assert.DoesNotContain(Environment.NewLine, Logger.SafeDetail(sensitive), StringComparison.Ordinal);
        Assert.Contains(Environment.NewLine, Logger.FormatError("échec", sensitive), StringComparison.Ordinal);
    }

    [Fact]
    public void Sans_exception_le_message_passe_tel_quel()
    {
        Assert.Equal("simple avertissement", Logger.FormatError("simple avertissement", null));
    }

    // ─── Client IA : le pool HTTP se referme quand la clé change ─────────────

    [Fact]
    public void Le_client_du_SDK_est_bien_liberable()
    {
        // Le correctif teste `is IDisposable` à l'exécution pour ne pas épingler un
        // détail du SDK. Ce test dit si ce chemin sert RÉELLEMENT sur la version
        // épinglée — sinon la « fuite corrigée » ne serait qu'un vœu. S'il tombe après
        // une montée de version, ce n'est pas une régression : c'est le SDK qui a changé
        // d'avis, et la fuite qui redevient (ou cesse d'être) réelle.
        Assert.True(typeof(AnthropicClient).IsAssignableTo(typeof(IDisposable)),
            "AnthropicClient n'est plus IDisposable : DisposeClient() ne libère alors rien, " +
            "et la note de fuite de harness/BUGS.md est à rouvrir.");
    }
}
