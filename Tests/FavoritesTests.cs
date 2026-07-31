// Tests/FavoritesTests.cs — palette des favoris (§7.17).
//
// Deux fonctions décident ici de ce que voit et de ce que reçoit l'utilisateur, et toutes
// deux vivent normalement au fond d'un hook ou d'un gestionnaire d'événement :
//
//   • `CtrlTap.Feed` — le double-appui sur Ctrl. Impossible à recetter à la main sans se
//     mentir : ce qu'on veut vérifier, ce sont les cas où le geste NE DOIT PAS partir
//     (Ctrl+C répété, Ctrl tenu, AltGr), et ceux-là ne se prouvent pas en tapotant.
//   • `FavoritesService.Rank` / `Matches` / `MakeLabel` — le classement et la recherche.
//
// Le stock lui-même est exercé dans un DOSSIER TEMPORAIRE (même précaution que
// `CredentialStoreTests`) : écrire dans %APPDATA%\VoxLocal écraserait les favoris réels
// de qui lance la suite.
using System.IO;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Native;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

public class CtrlTapTests
{
    private const int Ctrl = 0xA2;    // VK_LCONTROL
    private const int CtrlDroit = 0xA3;
    private const int ToucheC = 0x43;
    private const int AltDroit = 0x12;   // VK_MENU — la moitié droite d'AltGr

    /// <summary>Rejoue une suite d'événements et rend le nombre de déclenchements.
    /// Chaque élément : (touche, relâchement, horodatage).</summary>
    private static int Rejouer(params (int Vk, bool Up, long Ticks)[] evenements)
    {
        var etat = default(CtrlTapState);
        int declenchements = 0;
        foreach (var (vk, up, ticks) in evenements)
        {
            var (suivant, declenche) = CtrlTap.Feed(etat, vk, up, ticks);
            etat = suivant;
            if (declenche) declenchements++;
        }
        return declenchements;
    }

    [Fact]
    public void Deux_tapotements_rapides_declenchent()
    {
        Assert.Equal(1, Rejouer(
            (Ctrl, false, 1000), (Ctrl, true, 1060),
            (Ctrl, false, 1200), (Ctrl, true, 1260)));
    }

    [Fact]
    public void Un_seul_tapotement_ne_declenche_pas()
    {
        // Le cas de tous les jours : un Ctrl relâché seul. C'est CE test qui interdit
        // l'appui simple comme geste d'ouverture (§7.17.1).
        Assert.Equal(0, Rejouer((Ctrl, false, 1000), (Ctrl, true, 1060)));
    }

    [Fact]
    public void Deux_tapotements_trop_espaces_ne_declenchent_pas()
    {
        Assert.Equal(0, Rejouer(
            (Ctrl, false, 1000), (Ctrl, true, 1060),
            (Ctrl, false, 1600), (Ctrl, true, 1660)));   // 600 ms > 400
    }

    [Fact]
    public void Ctrl_tenu_nest_pas_un_tapotement()
    {
        // Sélection multiple à la souris : Ctrl reste enfoncé une seconde entière.
        // Le hook ne voit pas les clics — c'est la DURÉE qui doit trancher.
        Assert.Equal(0, Rejouer(
            (Ctrl, false, 1000), (Ctrl, true, 2000),
            (Ctrl, false, 2100), (Ctrl, true, 3100)));
    }

    [Fact]
    public void Un_raccourci_repete_ne_declenche_pas()
    {
        // Ctrl+C, Ctrl+C : deux relâchements de Ctrl rapprochés, et pourtant rien à ouvrir.
        Assert.Equal(0, Rejouer(
            (Ctrl, false, 1000), (ToucheC, false, 1020), (ToucheC, true, 1040), (Ctrl, true, 1060),
            (Ctrl, false, 1200), (ToucheC, false, 1220), (ToucheC, true, 1240), (Ctrl, true, 1260)));
    }

    [Fact]
    public void Un_tapotement_sali_ne_fait_pas_paire_avec_le_suivant()
    {
        // Ctrl+C puis un vrai tapotement : un seul tapotement valide, donc rien.
        Assert.Equal(0, Rejouer(
            (Ctrl, false, 1000), (ToucheC, false, 1020), (ToucheC, true, 1040), (Ctrl, true, 1060),
            (Ctrl, false, 1200), (Ctrl, true, 1260)));
    }

    [Fact]
    public void AltGr_ne_declenche_pas()
    {
        // Clavier français : AltGr = Ctrl gauche synthétique + Alt droit. Deux AltGr
        // rapprochés (@ puis @, par exemple) ne doivent rien ouvrir.
        Assert.Equal(0, Rejouer(
            (Ctrl, false, 1000), (AltDroit, false, 1002), (AltDroit, true, 1050), (Ctrl, true, 1052),
            (Ctrl, false, 1200), (AltDroit, false, 1202), (AltDroit, true, 1250), (Ctrl, true, 1252)));
    }

    [Fact]
    public void La_repetition_automatique_ne_fausse_pas_la_duree()
    {
        // Maintenir Ctrl envoie des WM_KEYDOWN en rafale : seul le premier date l'appui,
        // sinon un maintien de deux secondes passerait pour un tapotement de 30 ms.
        Assert.Equal(0, Rejouer(
            (Ctrl, false, 1000), (Ctrl, false, 1400), (Ctrl, false, 1800), (Ctrl, true, 1830),
            (Ctrl, false, 1900), (Ctrl, true, 1930)));
    }

    [Fact]
    public void Les_deux_touches_Ctrl_sont_equivalentes()
    {
        Assert.Equal(1, Rejouer(
            (Ctrl, false, 1000), (Ctrl, true, 1060),
            (CtrlDroit, false, 1200), (CtrlDroit, true, 1260)));
    }

    [Fact]
    public void Un_troisieme_tapotement_ne_redeclenche_pas_seul()
    {
        // Après un déclenchement, la séquence repart de zéro : trois tapotements font UNE
        // ouverture, pas deux. Sans cette remise à zéro, tapoter en rafale empilerait les
        // palettes.
        Assert.Equal(1, Rejouer(
            (Ctrl, false, 1000), (Ctrl, true, 1060),
            (Ctrl, false, 1200), (Ctrl, true, 1260),
            (Ctrl, false, 1400), (Ctrl, true, 1460)));
    }

    [Fact]
    public void Les_codes_du_hook_sont_ceux_de_Windows()
    {
        // Écrits en dur ici : un test qui relirait les constantes qu'il vérifie passerait
        // sur une faute de frappe — or c'est Windows qui envoie ces valeurs.
        Assert.Equal(0xA2, Win32.VK_LCONTROL);
        Assert.Equal(0xA3, Win32.VK_RCONTROL);
        Assert.Equal(0x0101, Win32.WM_KEYUP_MSG);
        Assert.Equal(0x0104, Win32.WM_SYSKEYDOWN_MSG);
        Assert.Equal(0x0105, Win32.WM_SYSKEYUP_MSG);
    }
}

public class FavoritesRankingTests
{
    private static FavoriteEntry Entree(string texte, int usages = 0, int jours = 0)
        => new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Text = texte,
            Label = FavoritesService.MakeLabel(texte),
            CreatedAt = new DateTime(2026, 7, 30, 12, 0, 0, DateTimeKind.Local).AddDays(-jours),
            UseCount = usages,
            LastUsedAt = usages > 0
                ? new DateTime(2026, 7, 30, 12, 0, 0, DateTimeKind.Local).AddDays(-jours)
                : null,
        };

    [Fact]
    public void Le_titre_est_la_premiere_ligne()
    {
        Assert.Equal("Bonjour,", FavoritesService.MakeLabel("Bonjour,\nMerci pour votre message."));
    }

    [Fact]
    public void Le_titre_normalise_les_espaces()
    {
        Assert.Equal("Merci pour votre retour", FavoritesService.MakeLabel("  Merci   pour\tvotre  retour  "));
    }

    [Fact]
    public void Le_titre_long_est_tronque()
    {
        var titre = FavoritesService.MakeLabel(new string('a', 200));
        Assert.EndsWith("…", titre, StringComparison.Ordinal);
        Assert.True(titre.Length <= 61, $"titre de {titre.Length} caractères");
    }

    [Fact]
    public void Une_recherche_vide_garde_tout()
    {
        var entrees = new[] { Entree("alpha"), Entree("beta") };
        Assert.Equal(2, FavoritesService.Rank(entrees, "").Count);
        Assert.Equal(2, FavoritesService.Rank(entrees, "   ").Count);
    }

    [Fact]
    public void La_recherche_ignore_la_casse_et_les_accents()
    {
        // Le vrai enjeu de la fonctionnalité : on tape vite et sans accent. Sans
        // IgnoreNonSpace, la recherche punirait exactement les textes français.
        var entree = Entree("Réponse à votre demande de congés");
        Assert.True(FavoritesService.Matches(entree, "reponse"));
        Assert.True(FavoritesService.Matches(entree, "CONGES"));
        Assert.True(FavoritesService.Matches(entree, "Congés"));
    }

    [Fact]
    public void Tous_les_mots_doivent_correspondre_dans_nimporte_quel_ordre()
    {
        var entree = Entree("Merci pour votre message, je reviens vers vous rapidement.");
        Assert.True(FavoritesService.Matches(entree, "merci rapidement"));
        Assert.True(FavoritesService.Matches(entree, "rapidement merci"));
        Assert.False(FavoritesService.Matches(entree, "merci facture"));
    }

    [Fact]
    public void Le_titre_est_cherchable_comme_le_texte()
    {
        var entree = new FavoriteEntry { Id = "1", Text = "Cordialement,\nMichel", Label = "Signature" };
        Assert.True(FavoritesService.Matches(entree, "signature"));
        Assert.True(FavoritesService.Matches(entree, "michel"));
    }

    [Fact]
    public void Le_plus_utilise_arrive_en_tete()
    {
        var rare = Entree("rarement employé", usages: 1, jours: 0);
        var courant = Entree("tous les jours", usages: 42, jours: 3);
        var jamais = Entree("jamais servi");

        var classe = FavoritesService.Rank(new[] { jamais, rare, courant }, "");

        Assert.Equal("tous les jours", classe[0].Text);
        Assert.Equal("rarement employé", classe[1].Text);
        Assert.Equal("jamais servi", classe[2].Text);
    }

    [Fact]
    public void A_egalite_dusage_le_plus_recent_passe_devant()
    {
        var ancien = Entree("ancien", usages: 5, jours: 30);
        var recent = Entree("récent", usages: 5, jours: 1);

        var classe = FavoritesService.Rank(new[] { ancien, recent }, "");

        Assert.Equal("récent", classe[0].Text);
    }

    [Fact]
    public void Le_classement_filtre_avant_de_trier()
    {
        var entrees = new[] { Entree("facture client", usages: 1), Entree("congés", usages: 99) };
        var classe = FavoritesService.Rank(entrees, "facture");
        Assert.Single(classe);
        Assert.Equal("facture client", classe[0].Text);
    }

    [Fact]
    public void Le_titre_remplace_un_libelle_vide()
    {
        var entree = new FavoriteEntry { Id = "1", Text = "  Bonjour  ", Label = "" };
        Assert.Equal("Bonjour", entree.Title);
    }
}

/// <summary>La teinte d'une carte (§7.17.3).</summary>
public class FavoriteAccentTests
{
    [Fact]
    public void La_teinte_est_stable_dune_execution_a_lautre()
    {
        // LE défaut que ce test existe pour interdire : `string.GetHashCode()` est
        // randomisé par processus depuis .NET Core. L'employer ici donnerait des couleurs
        // différentes à chaque lancement — le repère visuel serait détruit par le premier
        // redémarrage, sans que rien ne casse ni ne se voie en développement.
        // Valeurs figées EN DUR : les relire depuis la fonction ne prouverait rien.
        Assert.Equal(3, VoxLocal.UI.FavoriteAccent.IndexOf("a1b2c3"));
        Assert.Equal(4, VoxLocal.UI.FavoriteAccent.IndexOf("00000000000000000000000000000000"));
        Assert.Equal(3, VoxLocal.UI.FavoriteAccent.IndexOf("bonjour"));
    }

    [Fact]
    public void Un_identifiant_vide_ne_fait_pas_tomber_la_teinte()
    {
        Assert.Equal(0, VoxLocal.UI.FavoriteAccent.IndexOf(null));
        Assert.Equal(0, VoxLocal.UI.FavoriteAccent.IndexOf(""));
    }

    [Fact]
    public void Les_cinq_teintes_de_la_maquette_sont_toutes_atteignables()
    {
        var vues = new HashSet<int>();
        for (int i = 0; i < 200; i++)
            vues.Add(VoxLocal.UI.FavoriteAccent.IndexOf(Guid.NewGuid().ToString("N")));
        Assert.Equal(VoxLocal.UI.FavoriteAccent.Tones.Length, vues.Count);
    }
}

/// <summary>Ce que voit l'utilisateur PENDANT un glisser (§7.17.3). Sans ces trois états,
/// le geste est aveugle : rien ne suit le curseur, rien ne dit où l'on peut déposer, et la
/// carte saisie reste en place comme si on ne l'avait pas prise.</summary>
public class BoardSlotTests
{
    [Fact]
    public void Au_repos_une_case_libre_reste_discrete()
    {
        var slot = new BoardSlot { Index = 0 };
        Assert.Equal(0.45, slot.EmptyOpacity);
        Assert.Equal(0.0, slot.HintOpacity);    // « Déposer ici » ne s'annonce pas sans geste
        Assert.Equal(0.0, slot.RingOpacity);
    }

    [Fact]
    public void Un_glisser_rend_toutes_les_places_libres_plus_franches()
    {
        var slot = new BoardSlot { Index = 0 } ;
        slot.DragActive = true;
        Assert.Equal(0.75, slot.EmptyOpacity);
        Assert.Equal(0.7, slot.HintOpacity);
        // L'aura discrète de la maquette sur chaque place libre (Annexe D 158) : montrer
        // où l'on PEUT déposer, pas seulement où l'on est.
        Assert.Equal(0.3, slot.RingOpacity);
        Assert.True(slot.RingVisible);
    }

    [Fact]
    public void La_case_visee_allume_son_aura_et_grossit()
    {
        var slot = new BoardSlot { Index = 0 };
        slot.DragActive = true;
        slot.IsOver = true;
        Assert.Equal(1.0, slot.EmptyOpacity);
        Assert.Equal(1.0, slot.HintOpacity);
        Assert.Equal(0.85, slot.RingOpacity);   // l'aura franche de la maquette (D 158)
        Assert.True(slot.RingVisible);
        // Elle déborde de sa cellule : c'est le `scale(1.035)` de la maquette, rendu par
        // une marge (dans un template, un transform de Freezable est figé — §7.10.5).
        Assert.True(slot.SlotMargin.Left < 0, "La case visée doit grossir.");
    }

    [Fact]
    public void La_case_dorigine_ne_sallume_jamais()
    {
        // Y déposer est un non-geste : s'allumer promettrait un dépôt qui ne range rien
        // (maquette : `isOver && !isSource`, Annexe D 158).
        var slot = new BoardSlot
        {
            Index = 0,
            Entry = new FavoriteEntry { Id = "1", Text = "Bonjour", Label = "" },
        };
        slot.DragActive = true;
        slot.IsSource = true;
        slot.IsOver = true;
        Assert.Equal(0.0, slot.RingOpacity);
        Assert.False(slot.RingVisible);
        Assert.Equal(0.0, slot.SlotMargin.Left);
    }

    [Fact]
    public void Au_repos_laura_est_hors_de_larbre_visuel()
    {
        // Un élément à opacité nulle se compose quand même : vingt effets de flou
        // invisibles ne sont pas gratuits (Annexe D 158) — hors geste, elle SORT.
        var slot = new BoardSlot { Index = 0 };
        Assert.False(slot.RingVisible);
        slot.DragActive = true;
        Assert.True(slot.RingVisible);
        slot.DragActive = false;
        Assert.False(slot.RingVisible);
    }

    [Fact]
    public void La_carte_saisie_sefface_sur_place()
    {
        // Sinon on ne comprend pas que ce qui suit le curseur est bien elle.
        var slot = new BoardSlot { Index = 0, SearchOpacity = 1.0 };
        Assert.Equal(1.0, slot.CardOpacity);
        slot.IsSource = true;
        Assert.Equal(0.32, slot.CardOpacity);
    }

    [Fact]
    public void Les_changements_sont_notifies()
    {
        // C'est ce qui permet de ne PAS reconstruire le plateau à chaque mouvement de
        // souris : les cases se mettent à jour toutes seules.
        var slot = new BoardSlot { Index = 0 };
        var vus = new List<string?>();
        slot.PropertyChanged += (_, e) => vus.Add(e.PropertyName);

        slot.IsOver = true;

        Assert.Contains(nameof(BoardSlot.IsOver), vus);
        Assert.Contains(nameof(BoardSlot.RingOpacity), vus);
        Assert.Contains(nameof(BoardSlot.SlotMargin), vus);
    }

    [Fact]
    public void Reposer_le_meme_etat_ne_notifie_rien()
    {
        var slot = new BoardSlot { Index = 0 };
        slot.IsOver = true;
        int apres = 0;
        slot.PropertyChanged += (_, _) => apres++;
        slot.IsOver = true;
        Assert.Equal(0, apres);
    }
}

/// <summary>Le stock (§7.17.2) — dans un dossier temporaire, jamais dans %APPDATA%.</summary>
public class FavoritesStoreTests : IDisposable
{
    /// <summary>CA1861 : tableaux attendus hissés hors des appels d'assertion.</summary>
    private static readonly int[] TroisPremieresCases = { 0, 1, 2 };
    private static readonly int[] DeuxPremieresCases = { 0, 1 };

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();

    public FavoritesStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        // CA1816 : cf. CredentialStoreTests — neutraliser le finaliseur d'un dérivé.
        GC.SuppressFinalize(this);
    }

    private FavoritesService NewStore() => new(_log, _dir);

    [Fact]
    public void Epingler_ajoute_et_derive_le_titre()
    {
        var store = NewStore();
        Assert.Equal(PinOutcome.Pinned, store.Pin("Bonjour,\nMerci de votre message."));

        var entree = Assert.Single(store.All);
        Assert.Equal("Bonjour,\nMerci de votre message.", entree.Text);
        Assert.Equal("Bonjour,", entree.Label);
        Assert.NotEqual("", entree.Id);
    }

    [Fact]
    public void Un_doublon_est_refuse_et_non_ajoute()
    {
        // Épingler deux fois la même formule est le geste de quelqu'un qui croit que le
        // premier clic n'a pas pris, pas une demande de deux cartes identiques.
        var store = NewStore();
        store.Pin("Merci !");
        Assert.Equal(PinOutcome.AlreadyPinned, store.Pin("   Merci !  "));
        Assert.Single(store.All);
    }

    [Fact]
    public void Un_texte_vide_nest_jamais_epingle()
    {
        var store = NewStore();
        Assert.Equal(PinOutcome.Empty, store.Pin("   \r\n  "));
        Assert.Empty(store.All);
    }

    [Fact]
    public void Le_retrait_et_le_compteur_dusage_survivent_au_rechargement()
    {
        // Le compteur est ce qui classe la grille : perdu à la fermeture, l'ordre des
        // cartes redeviendrait arbitraire à chaque session.
        var store = NewStore();
        store.Pin("garde-moi");
        store.Pin("retire-moi");
        var garde = store.All.First(e => e.Text == "garde-moi");
        var retire = store.All.First(e => e.Text == "retire-moi");

        store.MarkUsed(garde.Id);
        store.MarkUsed(garde.Id);
        store.Remove(retire.Id);

        var relu = NewStore();   // relit favorites.json depuis le disque
        var entree = Assert.Single(relu.All);
        Assert.Equal("garde-moi", entree.Text);
        Assert.Equal(2, entree.UseCount);
        Assert.NotNull(entree.LastUsedAt);
    }

    [Fact]
    public void Un_fichier_illisible_ne_fait_pas_tomber_le_service()
    {
        // §13 : jamais d'exception au démarrage à cause d'un fichier de données. Le
        // service repart vide, le fichier corrompu est mis de côté.
        File.WriteAllText(Path.Combine(_dir, "favorites.json"), "{ ceci n'est pas du JSON");
        var store = NewStore();
        Assert.Empty(store.All);
        Assert.Equal(PinOutcome.Pinned, store.Pin("après la casse, ça marche encore"));
    }

    [Fact]
    public void Chaque_favori_recoit_une_case_distincte()
    {
        // §7.17.3 : deux cartes sur la même case, et l'une des deux serait invisible.
        var store = NewStore();
        store.Pin("un"); store.Pin("deux"); store.Pin("trois");
        var cases = store.All.Select(e => e.Slot).OrderBy(c => c);
        Assert.Equal(TroisPremieresCases, cases);
    }

    [Fact]
    public void Ranger_sur_une_case_libre_deplace_la_carte()
    {
        var store = NewStore();
        store.Pin("un");
        var un = store.All[0];

        store.Move(un.Id, 7);

        Assert.Equal(7, store.All.Single().Slot);
    }

    [Fact]
    public void Ranger_sur_une_case_occupee_ECHANGE_les_deux()
    {
        // Jamais d'écrasement ni de décalage en cascade : on doit pouvoir défaire son
        // geste en refaisant l'inverse.
        var store = NewStore();
        store.Pin("un"); store.Pin("deux");
        var un = store.All.First(e => e.Text == "un");
        var deux = store.All.First(e => e.Text == "deux");
        int caseUn = un.Slot, caseDeux = deux.Slot;

        store.Move(un.Id, caseDeux);

        Assert.Equal(caseDeux, store.All.First(e => e.Text == "un").Slot);
        Assert.Equal(caseUn, store.All.First(e => e.Text == "deux").Slot);
    }

    [Fact]
    public void Les_emplacements_survivent_au_rechargement()
    {
        var store = NewStore();
        store.Pin("un"); store.Pin("deux");
        store.Move(store.All.First(e => e.Text == "deux").Id, 12);

        var relu = NewStore();
        Assert.Equal(12, relu.All.First(e => e.Text == "deux").Slot);
        Assert.Equal(0, relu.All.First(e => e.Text == "un").Slot);
    }

    [Fact]
    public void Un_fichier_sans_emplacement_en_recoit_un()
    {
        // Non-régression : les favoris épinglés AVANT les emplacements ont Slot = −1 dans
        // favorites.json. Sans réparation au chargement, ils s'empileraient tous sur la
        // même case et une seule carte serait visible.
        var json = "[{\"id\":\"a\",\"text\":\"un\",\"label\":\"un\",\"slot\":-1}," +
                   "{\"id\":\"b\",\"text\":\"deux\",\"label\":\"deux\",\"slot\":-1}]";
        File.WriteAllText(Path.Combine(_dir, "favorites.json"), json);

        var store = NewStore();
        var cases = store.All.Select(e => e.Slot).OrderBy(s => s);
        Assert.Equal(DeuxPremieresCases, cases);
    }

    [Fact]
    public void Le_signal_de_changement_est_leve()
    {
        // C'est lui qui rafraîchit une palette DÉJÀ ouverte (§7.17.3).
        var store = NewStore();
        int signaux = 0;
        store.Changed += () => signaux++;

        store.Pin("un");
        store.MarkUsed(store.All[0].Id);
        store.Remove(store.All[0].Id);

        Assert.Equal(3, signaux);
    }

    [Fact]
    public void Un_refus_ne_leve_aucun_signal()
    {
        var store = NewStore();
        store.Pin("un");
        int signaux = 0;
        store.Changed += () => signaux++;

        store.Pin("un");                 // doublon
        store.Pin("  ");                 // vide
        store.Remove("identifiant-inconnu");
        store.MarkUsed("identifiant-inconnu");

        Assert.Equal(0, signaux);
    }
}
