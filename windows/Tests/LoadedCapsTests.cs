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
    private static readonly string[] FourMostRecent = { "entrée 0", "entrée 1", "entrée 2", "entrée 3" };
    private static readonly string[] ThreeEntries = { "entrée 0", "entrée 1", "entrée 2" };

    private static List<HistoryEntry> History(int n)
        => Enumerable.Range(0, n)
                     .Select(i => new HistoryEntry { Text = $"entrée {i}", Timestamp = DateTime.Now })
                     .ToList();

    private static List<FavoriteEntry> Favorites(int n)
        => Enumerable.Range(0, n)
                     .Select(i => new FavoriteEntry { Id = i.ToString(CultureInfo.InvariantCulture), Text = $"favori {i}" })
                     .ToList();

    [Fact]
    public void HistoriqueAuDelaDuPlafondTronqueEnTete()
    {
        var entries = History(10);

        int discarded = HistoryService.CapLoaded(entries, 4);

        Assert.Equal(6, discarded);
        Assert.Equal(4, entries.Count);
        // Les PREMIÈRES de l'ordre du fichier, c'est-à-dire les plus récentes (§10.2).
        Assert.Equal(FourMostRecent, entries.Select(e => e.Text));
    }

    [Fact]
    public void HistoriqueSousLePlafondResteIntact()
    {
        var entries = History(3);

        int discarded = HistoryService.CapLoaded(entries, 25);

        Assert.Equal(0, discarded);
        Assert.Equal(ThreeEntries, entries.Select(e => e.Text));
    }

    [Fact]
    public void FavorisAuDelaDuPlafondTronquesDansLOrdreDEpinglage()
    {
        var entries = Favorites(FavoritesService.MaxEntries + 7);

        int discarded = FavoritesService.CapLoaded(entries, FavoritesService.MaxEntries);

        Assert.Equal(7, discarded);
        Assert.Equal(FavoritesService.MaxEntries, entries.Count);
        Assert.Equal("favori 0", entries[0].Text);
        Assert.Equal($"favori {FavoritesService.MaxEntries - 1}", entries[^1].Text);
    }

    [Fact]
    public void FavorisSousLePlafondRestentIntacts()
    {
        var entries = Favorites(5);

        int discarded = FavoritesService.CapLoaded(entries, FavoritesService.MaxEntries);

        Assert.Equal(0, discarded);
        Assert.Equal(5, entries.Count);
    }

    [Fact]
    public void UnPlafondNulNeVidePasLaListe()
    {
        var entries = History(3);

        // Garde d'Add reprise telle quelle : un réglage aberrant ne doit pas tout effacer.
        Assert.Equal(2, HistoryService.CapLoaded(entries, 0));
        Assert.Single(entries);
    }
}
