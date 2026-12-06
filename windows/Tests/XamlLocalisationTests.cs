// XamlLocalisationTests.cs — la garde (b) du §18.5 : plus aucun libellé visible en dur
// dans les `UI/*.xaml` (lot [L2b] du plan 31).
//
// Pourquoi une garde et pas seulement une migration : sans elle, la localisation se
// défait au premier lot suivant. Il suffit qu'un `Content="Enregistrer"` soit ajouté
// dans six mois pour qu'un écran redevienne monolingue — personne ne le verrait, la
// suite resterait verte et l'anglais serait faux sans un seul message d'erreur.
//
// Le balayage est une fonction PURE (`Reperer`) : il prend le texte d'un XAML et rend
// la liste des attributs visibles encore littéraux. C'est ce qui le rend prouvable —
// on l'applique à l'arbre réel (il doit être muet) ET à des fixtures (il doit parler
// sur un littéral réintroduit, se taire sur un signe, un nombre ou une liaison).
//
// Trois choses ne sont PAS des libellés et sortent du balayage, par construction :
//   • une liaison ou une extension de balisage — la valeur commence par « { » ;
//   • une valeur sans la moindre lettre, une fois les entités XML décodées — un
//     nombre, une croix « &#x2715; », une flèche : les mêmes dans toutes les langues ;
//   • les valeurs de la liste blanche NOMMÉE ci-dessous, et elles seules.
//
// La table de référence porte, elle, le texte exact que chaque écran affichait AVANT
// la migration (relevé dans les cinq fichiers au commit 8ca4fd8). Elle ne se régénère
// jamais depuis le catalogue — ce serait une tautologie : c'est le témoin d'avant, et
// un libellé « amélioré » au passage doit la faire échouer.

using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using VoxLocal.Resources;
using Xunit;

namespace VoxLocal.Tests;

public class XamlLocalisationTests
{
    /// <summary>La culture neutre du catalogue, c'est-à-dire le français (§18.1).</summary>
    private static readonly System.Globalization.CultureInfo Neutral =
        System.Globalization.CultureInfo.InvariantCulture;

    /// <summary>
    /// Les seules valeurs laissées en dur qui portent des lettres, et la raison de
    /// chacune. La liste est NOMMÉE, jamais inférée : c'est elle qui empêche qu'un vrai
    /// libellé se glisse dans l'exception. Un test vérifie plus bas qu'elle n'est pas
    /// du poids mort — chaque entrée est réellement présente dans l'arbre.
    /// </summary>
    private static readonly string[] AllowedSymbols =
    {
        "sk-ant-…",  // le FORMAT d'une clé Anthropic affiché en filigrane, pas une phrase
    };

    // Table de référence — fichier, attribut, clé du catalogue, puis le français d'AVANT.
    private static readonly (string File, string Attribute, string Key, string French)[] Reference =
    {
        ("UI/NoteBubbleWindow.xaml", "Title", "Note_Titre", "Vox2AI Note"),
        ("UI/NoteBubbleWindow.xaml", "ToolTip", "Note_Deplacer_Infobulle", "Glisser n'importe où sur la carte pour la déplacer"),
        ("UI/NoteBubbleWindow.xaml", "Text", "Note_Bandeau_Pret", "TRANSCRIPTION PRÊTE"),
        ("UI/NoteBubbleWindow.xaml", "Content", "Note_Ia_Bouton", "✨ IA"),
        ("UI/NoteBubbleWindow.xaml", "ToolTip", "Note_Ia_Infobulle", "Dicter une modification à appliquer à ce texte"),
        ("UI/NoteBubbleWindow.xaml", "Content", "Note_Agir_Bouton", "⚡ Agir"),
        ("UI/NoteBubbleWindow.xaml", "ToolTip", "Note_Agir_Infobulle", "Dicter une action à exécuter dans vos services"),
        ("UI/NoteBubbleWindow.xaml", "Content", "Note_Executer_Bouton", "Exécuter maintenant"),
        ("UI/NoteBubbleWindow.xaml", "ToolTip", "Note_Executer_Infobulle", "Exécuter l'action proposée"),
        ("UI/NoteBubbleWindow.xaml", "Content", "Note_Renoncer_Bouton", "Renoncer"),
        ("UI/NoteBubbleWindow.xaml", "ToolTip", "Note_Renoncer_Infobulle", "Renoncer — rien ne sera exécuté"),
        ("UI/NoteBubbleWindow.xaml", "Content", "Note_AnnulerRetouche_Bouton", "Annuler"),
        ("UI/NoteBubbleWindow.xaml", "ToolTip", "Note_AnnulerRetouche_Infobulle", "Annuler la retouche — revenir au texte dicté d'origine"),
        ("UI/NoteBubbleWindow.xaml", "ToolTip", "Note_Epingler_Infobulle", "Épingler dans les favoris (double-appui sur Ctrl pour les rouvrir)"),
        ("UI/NoteBubbleWindow.xaml", "Content", "Note_Inserer_Bouton", "Insérer"),
        ("UI/NoteBubbleWindow.xaml", "ToolTip", "Note_Inserer_Infobulle", "Coller dans la fenêtre active"),
        ("UI/NoteBubbleWindow.xaml", "Content", "Note_Copier_Bouton", "Copier"),
        ("UI/NoteBubbleWindow.xaml", "ToolTip", "Note_Copier_Infobulle", "Copier dans le presse-papiers"),
        ("UI/NoteBubbleWindow.xaml", "ToolTip", "Note_Fermer_Infobulle", "Fermer — le texte reste dans l'historique"),
        ("UI/FavoritesWindow.xaml", "Title", "Favoris_Titre", "Vox2AI — Favoris"),
        ("UI/FavoritesWindow.xaml", "Text", "Favoris_Depot_Invite", "Déposer ici"),
        ("UI/FavoritesWindow.xaml", "ToolTip", "Favoris_Carte_Copier_Infobulle", "Copier dans le presse-papiers"),
        ("UI/FavoritesWindow.xaml", "ToolTip", "Favoris_Carte_Retirer_Infobulle", "Retirer des favoris"),
        ("UI/FavoritesWindow.xaml", "Text", "Favoris_Surtitre", "BUREAU · VOX2AI"),
        ("UI/FavoritesWindow.xaml", "Text", "Favoris_GrandTitre", "Bibliothèque de favoris"),
        ("UI/FavoritesWindow.xaml", "Text", "Favoris_Recherche_Invite", "Rechercher un favori…"),
        ("UI/FavoritesWindow.xaml", "ToolTip", "Favoris_Recherche_Effacer_Infobulle", "Effacer la recherche"),
        ("UI/FavoritesWindow.xaml", "Content", "Favoris_Fermer_Bouton", "Fermer"),
        ("UI/FavoritesWindow.xaml", "ToolTip", "Favoris_Fermer_Infobulle", "Échap"),
        ("UI/FavoritesWindow.xaml", "Text", "Favoris_Aide_Pied", "Clic : insérer  ·  Glisser une carte : la ranger ailleurs  ·  Échap : fermer"),
        ("UI/FavoritesWindow.xaml", "Content", "Favoris_EpinglerPressePapiers_Bouton", "★  Épingler le presse-papiers"),
        ("UI/FavoritesWindow.xaml", "ToolTip", "Favoris_EpinglerPressePapiers_Infobulle", "Ajouter le texte actuellement copié à vos favoris"),
        ("UI/ModelDownloadWindow.xaml", "Title", "Modele_Titre", "Vox2AI — Installation du modèle"),
        ("UI/ModelDownloadWindow.xaml", "Text", "Modele_Bienvenue", "Bienvenue dans Vox2AI"),
        ("UI/ModelDownloadWindow.xaml", "Text", "Modele_Explication", "Téléchargement du modèle de reconnaissance vocale (~460 Mo). Cette opération n'a lieu qu'une seule fois ; le modèle est ensuite conservé sur votre ordinateur. Aucune donnée n'est envoyée : seul le modèle public est téléchargé."),
        ("UI/ModelDownloadWindow.xaml", "Text", "Modele_Etat_Preparation", "Préparation…"),
        ("UI/ModelDownloadWindow.xaml", "Content", "Modele_Reessayer_Bouton", "Réessayer"),
        ("UI/ModelDownloadWindow.xaml", "Content", "Modele_Fermer_Bouton", "Fermer"),
        ("UI/ModelDownloadWindow.xaml", "Content", "Modele_Annuler_Bouton", "Annuler"),
        ("UI/BadgeWindow.xaml", "Title", "Badge_Titre", "Vox2AI Badge"),
        ("UI/BadgeWindow.xaml", "Content", "Badge_Image_Joindre_Bouton", "Joindre"),
        ("UI/BadgeWindow.xaml", "ToolTip", "Badge_Image_Joindre_Infobulle", "Joindre cette image à la question"),
        ("UI/BadgeWindow.xaml", "ToolTip", "Badge_Image_Retirer_Infobulle", "Retirer l'image — la question partira seule"),
        ("UI/BadgeWindow.xaml", "ToolTip", "Badge_Continue_Arreter_Infobulle", "Arrêter la dictée continue"),
        ("UI/PowerHudWindow.xaml", "Title", "Puissance_Titre", "Vox2AI Puissance"),

        // Annexe D 202 : les noms accessibles, relevés au commit 90de920.
        ("UI/FavoritesWindow.xaml", "AutomationProperties.Name", "A11y_Favorites_Search", "Rechercher dans les favoris"),
        ("UI/FavoritesWindow.xaml", "AutomationProperties.Name", "A11y_Favorites_Board", "Plateau des favoris"),

        // Annexe D 205 : les contrôles qu'un lecteur d'écran annonçait par leur glyphe, ou
        // pas du tout. Ces noms n'avaient pas de français d'avant : le témoin est celui posé
        // ce jour-là. Les noms qui reprennent une infobulle réutilisent sa clé, déjà témoin.
        ("UI/FavoritesWindow.xaml", "AutomationProperties.Name", "A11y_Favorites_PinClipboard", "Épingler le presse-papiers"),
        ("UI/NoteBubbleWindow.xaml", "AutomationProperties.Name", "A11y_Note_Pin", "Épingler dans les favoris"),
        ("UI/NoteBubbleWindow.xaml", "AutomationProperties.Name", "A11y_Note_Close", "Fermer la note"),
        ("UI/NoteBubbleWindow.xaml", "AutomationProperties.Name", "A11y_Note_Ai", "IA"),
        ("UI/NoteBubbleWindow.xaml", "AutomationProperties.Name", "A11y_Note_Act", "Agir"),
        ("UI/NoteBubbleWindow.xaml", "AutomationProperties.Name", "A11y_Note_Editor", "Texte de la note"),
        ("UI/BadgeWindow.xaml", "AutomationProperties.Name", "A11y_Badge_RemoveImage", "Retirer l'image"),
        ("UI/BadgeWindow.xaml", "AutomationProperties.Name", "A11y_Badge_Thumbnail", "Image du presse-papiers"),
        ("UI/UpdateWindow.xaml", "AutomationProperties.Name", "A11y_Update_Progress", "Progression de la mise à jour"),
        ("UI/ModelDownloadWindow.xaml", "AutomationProperties.Name", "A11y_ModelDownload_Progress", "Progression du téléchargement du modèle"),
    };

    // ------------------------------------------------------------------- la garde (b)

    [Fact]
    public void Aucun_litteral_visible_ne_subsiste_dans_les_xaml_de_l_interface()
    {
        var remaining = new List<string>();

        foreach (var path in XamlFiles())
            foreach (var found in Locate(File.ReadAllText(path), AllowedSymbols))
                remaining.Add($"{Path.GetFileName(path)} : {found}");

        Assert.True(remaining.Count == 0, "littéraux visibles restés en dur : " + string.Join(" | ", remaining));
    }

    [Fact]
    public void Le_balayage_couvre_bien_toutes_les_fenetres_de_l_interface()
    {
        // Une garde qui ne lit aucun fichier passerait toujours : c'est le pire des
        // tests verts. Les six fenêtres de `UI/` sont le plancher.
        var files = XamlFiles();
        Assert.True(files.Count >= 6, "fenêtres balayées : " + files.Count);
    }

    [Fact]
    public void Le_garde_repere_un_litteral_reintroduit_dans_une_fixture()
    {
        // La fixture est exactement ce qu'un lot futur écrirait sans y penser.
        const string fixture = """
            <Window Title="{loc:T Fixture_Titre}">
              <StackPanel>
                <TextBlock Text="{loc:T Fixture_Aide}" />
                <Button Content="Enregistrer" Click="OnSaveClick" />
                <Button Content="{loc:T Fixture_Annuler}" ToolTip="Ferme sans rien garder" />
                <TextBox AutomationProperties.Name="Nom du fichier" />
              </StackPanel>
            </Window>
            """;

        var found = Locate(fixture, AllowedSymbols);

        Assert.Equal(3, found.Count);
        Assert.Contains(found, t => t.Contains("Enregistrer", StringComparison.Ordinal));
        Assert.Contains(found, t => t.Contains("Ferme sans rien garder", StringComparison.Ordinal));
        Assert.Contains(found, t => t.Contains("Nom du fichier", StringComparison.Ordinal));
    }

    [Fact]
    public void Le_garde_laisse_passer_les_signes_les_nombres_les_liaisons_et_la_liste_blanche()
    {
        // Sans ce test, une garde qui hurlerait sur TOUT passerait pour discriminante.
        const string fixture = """
            <Window Title="{loc:T Fixture_Titre}">
              <TextBlock Text="→" />
              <TextBlock Text="&#x2715;" />
              <TextBlock Text="100 %" />
              <TextBlock Text="{Binding Nom}" />
              <TextBlock Text="sk-ant-…" />
              <Button Content="{StaticResource Rien}" ToolTip="{loc:T Fixture_Infobulle}" />
              <TextBox AutomationProperties.Name="{loc:T Fixture_Nom}" />
              <!-- Un commentaire qui cite Content="Enregistrer" n'affiche rien. -->
            </Window>
            """;

        Assert.Empty(Locate(fixture, AllowedSymbols));
    }

    [Fact]
    public void La_liste_blanche_n_est_pas_du_poids_mort()
    {
        // Balayage de l'arbre RÉEL sans liste blanche : ce qui remonte doit être
        // exactement ce que la liste nomme. Une entrée devenue inutile — un libellé
        // migré depuis — ferait échouer ce test au lieu de dormir dans le fichier.
        var withoutList = new List<string>();
        foreach (var path in XamlFiles())
            withoutList.AddRange(Locate(File.ReadAllText(path), Array.Empty<string>()));

        foreach (var symbol in AllowedSymbols)
            Assert.Contains(withoutList, t => t.Contains(symbol, StringComparison.Ordinal));

        Assert.Equal(AllowedSymbols.Length, withoutList.Count);
    }

    // ---------------------------------------------------------------- la non-régression

    [Fact]
    public void Chaque_libelle_migre_rend_le_francais_d_avant_la_migration()
    {
        var gaps = new List<string>();

        foreach (var (_, _, key, french) in Reference)
        {
            var rendered = Loc.TIn(key, Neutral);
            if (!string.Equals(rendered, french, StringComparison.Ordinal))
                gaps.Add($"{key} : rendu « {rendered} » au lieu de « {french} »");
        }

        Assert.True(gaps.Count == 0, string.Join(" | ", gaps));
    }

    [Fact]
    public void Chaque_cle_de_la_table_est_reellement_posee_dans_son_fichier()
    {
        var missing = new List<string>();

        foreach (var group in Reference.GroupBy(r => r.File, StringComparer.Ordinal))
        {
            var xaml = WithoutComments(File.ReadAllText(Path.Combine(RepoRoot(), group.Key.Replace('/', Path.DirectorySeparatorChar))));
            foreach (var (_, attribute, key, _) in group)
            {
                if (!xaml.Contains($"{attribute}=\"{{loc:T {key}}}\"", StringComparison.Ordinal))
                    missing.Add($"{group.Key} : {attribute}=\"{{loc:T {key}}}\"");
            }
        }

        Assert.True(missing.Count == 0, "clés jamais posées dans le XAML : " + string.Join(" | ", missing));
    }

    [Fact]
    public void La_table_de_reference_n_a_ni_doublon_de_cle_ni_libelle_vide()
    {
        Assert.NotEmpty(Reference);
        Assert.Equal(Reference.Length, Reference.Select(r => r.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(Reference, r => string.IsNullOrWhiteSpace(r.French));
    }

    [Fact]
    public void Aucune_cle_posee_dans_un_xaml_n_est_absente_du_catalogue()
    {
        // `Loc.T` d'une clé inconnue rend la CLÉ (contrat du §18.3) : l'écran afficherait
        // « Note_Titre » sans que rien ne casse. Cette garde couvre TOUTES les clés
        // posées, y compris celles des lots passés — une faute de frappe se voit ici.
        var orphans = new List<string>();

        foreach (var path in XamlFiles())
        {
            var xaml = WithoutComments(File.ReadAllText(path));
            foreach (Match m in Regex.Matches(xaml, @"\{loc:T ([A-Za-z0-9_]+)\}"))
            {
                var key = m.Groups[1].Value;
                var rendered = Loc.TIn(key, Neutral);
                if (string.IsNullOrWhiteSpace(rendered) || string.Equals(rendered, key, StringComparison.Ordinal))
                    orphans.Add($"{Path.GetFileName(path)} : {key}");
            }
        }

        Assert.True(orphans.Count == 0, "clés posées mais absentes du catalogue : " + string.Join(" | ", orphans));
    }

    // ---------------------------------------------------------------------- le balayage

    /// <summary>
    /// La fonction PURE de la garde (b) du §18.5 : rend les attributs visibles qui
    /// portent encore un littéral. Aucun accès disque, aucun état — c'est ce qui permet
    /// de la prouver sur une fixture autant que sur l'arbre réel. Le nom accessible en
    /// fait partie : un lecteur d'écran le prononce (§18.5, Annexe D 202).
    /// </summary>
    private static List<string> Locate(string xaml, IReadOnlyCollection<string> allowlist)
    {
        var found = new List<string>();

        foreach (Match m in Regex.Matches(WithoutComments(xaml), @"\b(Text|Content|Header|ToolTip|Title|AutomationProperties\.Name)=""([^""]*)"""))
        {
            // Les entités XML décodées AVANT le test des lettres : « &#x2715; » porte
            // un « x » dans le fichier et pas la moindre lettre à l'écran.
            var value = WebUtility.HtmlDecode(m.Groups[2].Value);

            if (value.StartsWith('{')) continue;
            if (!value.Any(char.IsLetter)) continue;
            if (allowlist.Contains(value, StringComparer.Ordinal)) continue;

            found.Add($"{m.Groups[1].Value}=\"{value}\"");
        }

        return found;
    }

    // ---------------------------------------------------------------------- outillage

    /// <summary>
    /// La racine du dépôt, trouvée en remontant jusqu'au csproj de production. Si elle
    /// ne l'est pas, le test ÉCHOUE — il ne passe jamais par défaut (un test vert faute
    /// de fichier serait pire que pas de test du tout).
    /// </summary>
    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "VoxLocal.csproj")))
            folder = folder.Parent;

        Assert.True(folder is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return folder!.FullName;
    }

    /// <summary>Les XAML de l'interface, lus depuis le dépôt : la migration se prouve sur
    /// le FICHIER, pas sur une copie compilée en BAML où les valeurs sont résolues.</summary>
    private static List<string> XamlFiles()
    {
        var folder = Path.Combine(RepoRoot(), "UI");
        Assert.True(Directory.Exists(folder), "dossier introuvable : " + folder);
        return Directory.GetFiles(folder, "*.xaml").OrderBy(c => c, StringComparer.Ordinal).ToList();
    }

    /// <summary>Les commentaires XML retirés : ils citent des libellés et des attributs
    /// sans rien afficher à l'écran — les balayer donnerait des faux positifs.</summary>
    private static string WithoutComments(string xaml)
        => Regex.Replace(xaml, "<!--.*?-->", "", RegexOptions.Singleline);
}
