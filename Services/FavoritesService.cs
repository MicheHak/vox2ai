// Services/FavoritesService.cs — messages épinglés (§7.17.2).
// %APPDATA%\VoxLocal\favorites.json — écriture atomique, comme l'historique.
//
// POURQUOI UN FICHIER À PART, et pas un drapeau dans history.json. L'historique est un
// tampon tournant borné par `History.MaxEntries` (25 à 1 000) que « Effacer l'historique »
// vide d'un clic (§9.5). Un favori est choisi à la main pour être réemployé : il doit
// survivre à la rotation ET au bouton d'effacement. Deux durées de vie, deux fichiers —
// et l'engagement du §10.2 vaut ici aussi, seul du TEXTE est écrit, jamais d'audio.
using System.Globalization;
using System.IO;
using System.Text.Json;
using VoxLocal.Models;

namespace VoxLocal.Services;

/// <summary>Ce qu'a donné un épinglage — la bulle en fait une phrase (§7.17.4).</summary>
public enum PinOutcome
{
    Pinned,
    AlreadyPinned,
    Full,
    Empty,
}

public sealed class FavoritesService
{
    /// <summary>Plafond du stock. Une palette est un lanceur, pas une archive : au-delà
    /// d'une poignée d'écrans de cartes, la recherche remplace le coup d'œil et l'objet
    /// change de nature. Non réglable — un réglage de plus ici n'achèterait rien.</summary>
    public const int MaxEntries = 200;

    /// <summary>Longueur du titre dérivé. Au-delà, la carte tronque de toute façon.</summary>
    private const int LabelMaxChars = 60;

    /// <summary>CA1861 : tableau constant hissé hors de l'appel (règle du dépôt).</summary>
    private static readonly char[] LineBreaks = { '\r', '\n' };

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly Logger _log;
    private readonly object _gate = new();
    private readonly string _path;
    private List<FavoriteEntry> _entries = new();

    /// <param name="directory">Dossier de stockage. Null = %APPDATA%\VoxLocal (production).
    /// Paramétrable UNIQUEMENT pour les tests, comme <see cref="CredentialStore"/> : sans
    /// ça, la suite écraserait les favoris RÉELS de qui lance la compilation.</param>
    public FavoritesService(Logger log, string? directory = null)
    {
        _log = log;
        var dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoxLocal");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "favorites.json");
        Load();
    }

    /// <summary>Levé après toute modification du stock — la palette ouverte se rafraîchit
    /// sans se faire réouvrir (§7.17.3). Levé sur le thread appelant : tous les chemins
    /// d'écriture partent du fil d'interface.</summary>
    public event Action? Changed;

    public int Count
    {
        get { lock (_gate) return _entries.Count; }
    }

    /// <summary>Instantané du stock. Copie délibérée : la palette classe et filtre
    /// dessus pendant que le service peut être modifié par ailleurs.</summary>
    public IReadOnlyList<FavoriteEntry> All
    {
        get { lock (_gate) return _entries.ToList(); }
    }

    /// <summary>
    /// Épingle un texte. Le doublon EXACT (aux espaces de bord près) est refusé plutôt
    /// qu'ajouté : épingler deux fois la même formule est un geste d'utilisateur qui
    /// croit que le premier n'a pas marché, pas une demande de deux cartes identiques.
    /// </summary>
    public PinOutcome Pin(string text)
    {
        var trimmed = text?.Trim() ?? "";
        if (trimmed.Length == 0) return PinOutcome.Empty;

        lock (_gate)
        {
            if (_entries.Any(e => string.Equals(e.Text.Trim(), trimmed, StringComparison.Ordinal)))
                return PinOutcome.AlreadyPinned;
            if (_entries.Count >= MaxEntries) return PinOutcome.Full;

            _entries.Add(new FavoriteEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Text = trimmed,
                Label = MakeLabel(trimmed),
                CreatedAt = DateTime.Now,
                Slot = FirstFreeSlotLocked(),
            });
            SaveLocked();
        }

        _log.Info($"§7.17 : favori épinglé ({trimmed.Length} caractères).");
        Changed?.Invoke();
        return PinOutcome.Pinned;
    }

    public void Remove(string id)
    {
        lock (_gate)
        {
            if (_entries.RemoveAll(e => string.Equals(e.Id, id, StringComparison.Ordinal)) == 0) return;
            SaveLocked();
        }
        _log.Info("§7.17 : favori retiré.");
        Changed?.Invoke();
    }

    /// <summary>Compte un emploi — c'est ce compteur qui remonte les cartes les plus
    /// utilisées en tête (§7.17.3). Écrit tout de suite : l'application est fermée par
    /// l'utilisateur sans préavis, un compteur gardé en mémoire serait perdu.</summary>
    public void MarkUsed(string id)
    {
        lock (_gate)
        {
            var entry = _entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
            if (entry is null) return;
            entry.UseCount++;
            entry.LastUsedAt = DateTime.Now;
            SaveLocked();
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// §7.17.3 — RANGER une carte : la déposer sur <paramref name="toSlot"/>. Si la case
    /// est occupée, les deux cartes ÉCHANGENT leur place (jamais d'écrasement, jamais de
    /// décalage en cascade : on doit pouvoir défaire son geste en refaisant l'inverse).
    /// </summary>
    public void Move(string id, int toSlot)
    {
        if (toSlot < 0) return;
        lock (_gate)
        {
            var moved = _entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
            if (moved is null || moved.Slot == toSlot) return;

            var occupant = _entries.FirstOrDefault(e => e.Slot == toSlot);
            if (occupant is not null) occupant.Slot = moved.Slot;
            moved.Slot = toSlot;
            SaveLocked();
        }
        Changed?.Invoke();
    }

    /// <summary>Première case libre, en partant du début — c'est là qu'atterrit un
    /// nouveau favori. Sous verrou : appelée depuis <see cref="Pin"/>.</summary>
    private int FirstFreeSlotLocked()
    {
        var occupees = new HashSet<int>(_entries.Where(e => e.Slot >= 0).Select(e => e.Slot));
        for (int i = 0; i < MaxEntries; i++)
            if (!occupees.Contains(i)) return i;
        return _entries.Count;
    }

    /// <summary>
    /// §7.17.3 — répare les emplacements au chargement : une entrée d'avant les
    /// emplacements (Slot = −1) ou deux entrées sur la même case doivent atterrir quelque
    /// part de déterministe, sinon des cartes se recouvriraient et l'une serait
    /// invisible. Les places DÉJÀ valides et distinctes ne bougent pas — c'est tout
    /// l'intérêt d'un plateau.
    /// </summary>
    private static void AssignMissingSlots(List<FavoriteEntry> entries)
    {
        var prises = new HashSet<int>();
        foreach (var entry in entries.Where(e => e.Slot >= 0).OrderBy(e => e.Slot))
            if (!prises.Add(entry.Slot)) entry.Slot = -1;   // doublon : à replacer

        int libre = 0;
        foreach (var entry in entries.Where(e => e.Slot < 0))
        {
            while (prises.Contains(libre)) libre++;
            entry.Slot = libre;
            prises.Add(libre);
        }
    }

    // ─── Fonctions PURES (§7.17.3) ───────────────────────────────────────────
    // Même règle que partout ailleurs dans le dépôt : ce qui décide de ce que
    // l'utilisateur voit et insère est isolé et testé, jamais noyé dans un
    // gestionnaire d'événement.

    /// <summary>
    /// Titre dérivé d'un texte : sa PREMIÈRE ligne, espaces normalisés, tronquée.
    /// La première ligne et non les 60 premiers caractères — une formule type commence
    /// presque toujours par sa propre étiquette (« Bonjour, », « Merci pour votre
    /// retour… »), et couper au milieu d'un mot ne dit rien de plus.
    /// </summary>
    public static string MakeLabel(string text)
    {
        var line = (text ?? "").Trim();
        int cut = line.IndexOfAny(LineBreaks);
        if (cut >= 0) line = line[..cut];
        line = string.Join(' ', line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length > LabelMaxChars ? line[..LabelMaxChars].TrimEnd() + "…" : line;
    }

    /// <summary>
    /// Une entrée répond-elle à la recherche ? Insensible à la casse ET aux accents
    /// (<c>IgnoreNonSpace</c>) : on tape « reponse » et on trouve « réponse » — sans quoi
    /// la barre de recherche punirait exactement les textes français qu'elle sert à
    /// retrouver. Tous les mots de la requête doivent être présents (ET), dans n'importe
    /// quel ordre, dans le titre ou dans le texte.
    /// </summary>
    public static bool Matches(FavoriteEntry entry, string query)
    {
        var tokens = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return true;

        var compare = CultureInfo.CurrentCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        foreach (var token in tokens)
        {
            if (compare.IndexOf(entry.Text, token, options) < 0 &&
                compare.IndexOf(entry.Title, token, options) < 0)
                return false;
        }
        return true;
    }

    /// <summary>
    /// L'ordre des cartes : filtre puis classement. Le plus employé d'abord, à égalité le
    /// plus récemment employé, puis le plus récemment épinglé.
    ///
    /// Classer par usage plutôt que par date d'ajout est le cœur de la demande — « ceux
    /// que j'utilise souvent ». Le prix est que les cartes bougent ; il reste modeste
    /// parce qu'un compteur d'usage évolue lentement, et la recherche rattrape le reste.
    /// </summary>
    public static IReadOnlyList<FavoriteEntry> Rank(IEnumerable<FavoriteEntry> entries, string query)
        => entries.Where(e => Matches(e, query))
                  .OrderByDescending(e => e.UseCount)
                  .ThenByDescending(e => e.LastUsedAt ?? DateTime.MinValue)
                  .ThenByDescending(e => e.CreatedAt)
                  .ToList();

    // ─── Persistance ─────────────────────────────────────────────────────────

    /// <summary>Applique le plafond à une liste tout juste désérialisée : conserve les
    /// <paramref name="max"/> PREMIÈRES entrées de l'ordre du fichier — pour les favoris,
    /// l'ordre d'épinglage — et rend le nombre d'entrées écartées. Fonction PURE (aucune
    /// E/S, aucun état) : c'est elle que la suite de tests éprouve (plan 25 §3.7).</summary>
    internal static int CapLoaded(List<FavoriteEntry> entries, int max)
    {
        max = Math.Max(1, max);   // un plafond nul viderait le plateau
        if (entries.Count <= max) return 0;
        int ecartees = entries.Count - max;
        entries.RemoveRange(max, ecartees);
        return ecartees;
    }

    private void Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path)) return;
            try
            {
                _entries = JsonSerializer.Deserialize<List<FavoriteEntry>>(File.ReadAllText(_path), JsonOpts) ?? new();
                // Plan 25 §3.7 : le plafond vaut AUSSI au chargement. Un favorites.json écrit
                // à la main restait sinon intégralement en mémoire, et réécrit tel quel : la
                // borne ne mordait qu'au prochain Pin. Tronquer AVANT d'identifier et de ranger
                // les cartes, pour ne rien calculer sur des entrées écartées.
                int ecartees = CapLoaded(_entries, MaxEntries);
                if (ecartees > 0)
                    _log.Info($"§7.17 : {ecartees} favori(s) au-delà du plafond écarté(s) au chargement.");
                // Un fichier écrit à la main peut arriver sans identifiant : sans lui, la
                // carte serait impossible à retirer et à compter.
                foreach (var entry in _entries.Where(e => string.IsNullOrWhiteSpace(e.Id)))
                    entry.Id = Guid.NewGuid().ToString("N");
                AssignMissingSlots(_entries);
                _log.Info($"§7.17 : {_entries.Count} favori(s) chargé(s).");
            }
            catch (Exception ex)
            {
                _log.Error("favorites.json illisible — favoris réinitialisés", ex);
                try
                {
                    var bak = _path + ".bak";
                    if (File.Exists(bak)) File.Delete(bak);
                    File.Move(_path, bak);
                }
                catch
                {
                    // best-effort : le fichier corrompu reste en place, il sera écrasé
                }
                _entries = new();
            }
        }
    }

    private void SaveLocked()
    {
        try
        {
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_entries, JsonOpts));
            // `File.Replace` échoue si la destination n'existe pas — première écriture.
            if (File.Exists(_path)) File.Replace(tmp, _path, destinationBackupFileName: null);
            else File.Move(tmp, _path);
        }
        catch (Exception ex)
        {
            _log.Error("Échec d'écriture de favorites.json", ex);
        }
    }
}
