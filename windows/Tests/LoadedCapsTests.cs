// Tests/LoadedCapsTests.cs — plafonds appliqués AU CHARGEMENT (plan 25 §3.7).
//
// Jusqu'ici, `HistoryService.Load` et `FavoritesService.Load` gardaient TOUT ce que le
// fichier contenait : un history.json écrit sous un réglage `MaxEntries` élevé — ou un
// favorites.json édité à la main — restait intégralement en mémoire, et était réécrit tel
// quel ; la borne ne mordait qu'au prochain `Add`/`Pin`. La troncature est isolée dans une
// fonction PURE par service (`CapLoaded`), justement pour être éprouvée ici sans disque,
// sans %APPDATA% et sans réglages.
using System.Globalization;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class LoadedCapsTests
{
    /// <summary>CA1861 : tableaux attendus hissés hors des appels (règle du dépôt).</summary>
    private static readonly string[] QuatrePlusRecentes = { "entrée 0", "entrée 1", "entrée 2", "entrée 3" };
    private static readonly string[] TroisEntrees = { "entrée 0", "entrée 1", "entrée 2" };

    private static List<HistoryEntry> Historique(int n)
        => Enumerable.Range(0, n)
                     .Select(i => new HistoryEntry { Text = $"entrée {i}", Timestamp = DateTime.Now })
                     .ToList();

    private static List<FavoriteEntry> Favoris(int n)
        => Enumerable.Range(0, n)
                     .Select(i => new FavoriteEntry { Id = i.ToString(CultureInfo.InvariantCulture), Text = $"favori {i}" })
                     .ToList();

    [Fact]
    public void HistoriqueAuDelaDuPlafondTronqueEnTete()
    {
        var entrees = Historique(10);

        int ecartees = HistoryService.CapLoaded(entrees, 4);

        Assert.Equal(6, ecartees);
        Assert.Equal(4, entrees.Count);
        // Les PREMIÈRES de l'ordre du fichier, c'est-à-dire les plus récentes (§10.2).
        Assert.Equal(QuatrePlusRecentes, entrees.Select(e => e.Text));
    }

    [Fact]
    public void HistoriqueSousLePlafondResteIntact()
    {
        var entrees = Historique(3);

        int ecartees = HistoryService.CapLoaded(entrees, 25);

        Assert.Equal(0, ecartees);
        Assert.Equal(TroisEntrees, entrees.Select(e => e.Text));
    }

    [Fact]
    public void FavorisAuDelaDuPlafondTronquesDansLOrdreDEpinglage()
    {
        var entrees = Favoris(FavoritesService.MaxEntries + 7);

        int ecartees = FavoritesService.CapLoaded(entrees, FavoritesService.MaxEntries);

        Assert.Equal(7, ecartees);
        Assert.Equal(FavoritesService.MaxEntries, entrees.Count);
        Assert.Equal("favori 0", entrees[0].Text);
        Assert.Equal($"favori {FavoritesService.MaxEntries - 1}", entrees[^1].Text);
    }

    [Fact]
    public void FavorisSousLePlafondRestentIntacts()
    {
        var entrees = Favoris(5);

        int ecartees = FavoritesService.CapLoaded(entrees, FavoritesService.MaxEntries);

        Assert.Equal(0, ecartees);
        Assert.Equal(5, entrees.Count);
    }

    [Fact]
    public void UnPlafondNulNeVidePasLaListe()
    {
        var entrees = Historique(3);

        // Garde d'Add reprise telle quelle : un réglage aberrant ne doit pas tout effacer.
        Assert.Equal(2, HistoryService.CapLoaded(entrees, 0));
        Assert.Single(entrees);
    }
}
