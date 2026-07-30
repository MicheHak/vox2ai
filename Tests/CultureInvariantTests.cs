// Lot L (audit 29/07/2026, L2b) — les conversions de nombres/dates/casse ne doivent plus
// dépendre des paramètres régionaux de la MACHINE là où le résultat part au journal, dans un
// rapport ou dans un traitement de texte déterministe (CA1305 / CA1304, §2.3, §10.3, §9.6).
//
// Ces deux fonctions sont pures et déjà éprouvées ailleurs (`Logger.CandidatePaths`,
// `VocabularyService.Apply`). On force ici une culture non latine/non grégorienne pour rendre
// la régression VISIBLE : sans `InvariantCulture`/`ToUpperInvariant`, le nom du fichier journal
// dériverait (calendrier bouddhiste) et le vocabulaire capitaliserait avec le « i » turc.
using System.Collections.Generic;
using System.Globalization;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class CultureInvariantTests
{
    // ─── CA1305 : le nom du fichier journal reste stable quelle que soit la locale ──────
    [Fact]
    public void LeNomDuFichierJournalResteGregorienSousUneCultureNonGregorienne()
    {
        // th-TH utilise par défaut le calendrier bouddhiste (année + 543) : sans provider
        // invariant, `2026` s'écrirait `2569` et la rotation `voxlocal-*.log` (§10.3) verrait
        // un fichier différent à chaque changement de machine — un journal qui se trompe de
        // fichier est indiscernable d'un journal mort (Annexe D 135).
        var sauvegarde = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("th-TH");
            var chemins = Logger.CandidatePaths(@"C:\logs", new System.DateTime(2026, 7, 28), 4242);

            Assert.Equal(@"C:\logs\voxlocal-2026-07-28.log", chemins[0]);
            Assert.Equal(@"C:\logs\voxlocal-2026-07-28-pid4242.log", chemins[1]);
        }
        finally { CultureInfo.CurrentCulture = sauvegarde; }
    }

    // ─── CA1304 : la majuscule initiale du vocabulaire est invariante (§9.6) ────────────
    [Fact]
    public void LaMajusculeInitialeDuVocabulaireEstInvariante()
    {
        // Remplacement déterministe « ax » → « ixe » sur un mot capitalisé. Le mot SOURCE
        // évite « i »/« I » (leur appariement de casse est lui-même dépendant de la locale
        // dans `Regex.IgnoreCase` — autre écueil, hors périmètre L2b) ; c'est la CIBLE qui
        // commence par « i » minuscule. Sous tr-TR, `char.ToUpper('i')` rend le i majuscule
        // POINTÉ (U+0130) : le remplacement dépendrait de la locale, ce que §9.6
        // (« déterministe ») interdit. `ToUpperInvariant` rend « I » quelle que soit la machine.
        var sauvegarde = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            var regles = new List<VocabularyRule> { new() { From = "ax", To = "ixe" } };

            var resultat = VocabularyService.Apply("Ax", regles, out int remplacements);

            Assert.Equal(1, remplacements);
            Assert.Equal("Ixe", resultat);          // « I » latin, pas « İ » turc
            Assert.DoesNotContain("\u0130", resultat);
        }
        finally { CultureInfo.CurrentCulture = sauvegarde; }
    }
}
