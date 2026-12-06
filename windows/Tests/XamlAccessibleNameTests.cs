// XamlAccessibleNameTests.cs — la garde des boutons à SIGNE (§9.7, §18.5, Annexe D 205).
//
// Un bouton dont le contenu n'est qu'un signe (« ✕ », « ⧉ », « ★ », « − ») est annoncé
// par ce signe : un lecteur d'écran dit « croix », pas « Retirer des favoris ». La garde
// du §18.5 laisse passer ces valeurs, et à raison — un signe ne se traduit pas —, donc
// aucune garde ne les voyait : relevé par UI Automation le 06/12/2026 sur le plateau des
// favoris, puis dans la bulle, le badge et les Paramètres.
//
// La règle, mécanique : dans tout XAML de l'interface, un bouton dont le `Content` est
// littéral et sans aucune lettre porte un `AutomationProperties.Name`. Le balayage est
// une fonction pure, prouvée sur des fixtures dans les deux sens.

using System.IO;
using System.Xml.Linq;
using Xunit;

namespace VoxLocal.Tests;

public class XamlAccessibleNameTests
{
    [Fact]
    public void Tout_bouton_a_signe_porte_un_nom_accessible()
    {
        var offenders = new List<string>();
        foreach (var path in XamlFiles())
            foreach (var hit in GlyphButtonsWithoutName(File.ReadAllText(path)))
                offenders.Add($"{Path.GetFileName(path)}:{hit}");

        Assert.Empty(offenders);
    }

    [Fact]
    public void Le_balayage_couvre_les_sous_dossiers_de_l_interface()
        => Assert.Contains(XamlFiles(), p => p.EndsWith(Path.Combine("Glass", "Theme.xaml"), StringComparison.Ordinal));

    [Fact]
    public void La_garde_repere_un_bouton_a_signe_sans_nom_dans_une_fixture()
    {
        const string fixture = """
            <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
              <Button Content="✕" />
              <ToggleButton Content="&#x2605;" />
              <RepeatButton Content="+" />
            </Grid>
            """;

        var hits = GlyphButtonsWithoutName(fixture);

        Assert.Equal(3, hits.Count);
        Assert.Contains(hits, h => h.Contains("ToggleButton", StringComparison.Ordinal));
    }

    [Fact]
    public void La_garde_laisse_passer_un_bouton_nomme_un_libelle_ou_une_liaison()
    {
        const string fixture = """
            <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                  xmlns:loc="clr-namespace:VoxLocal.Resources">
              <Button Content="✕" AutomationProperties.Name="{loc:T Fixture_Nom}" />
              <Button Content="{loc:T Fixture_Libelle}" />
              <Button Content="{Binding Label}" />
              <Button Content="OK" />
              <Button />
            </Grid>
            """;

        Assert.Empty(GlyphButtonsWithoutName(fixture));
    }

    /// <summary>
    /// Les boutons dont le contenu littéral n'a aucune lettre et qui n'ont pas de nom
    /// accessible, sous la forme « ligne : élément « contenu » ». Pure.
    /// </summary>
    internal static List<string> GlyphButtonsWithoutName(string xaml)
    {
        var document = XDocument.Parse(xaml, LoadOptions.SetLineInfo);
        var hits = new List<string>();

        foreach (var element in document.Descendants())
        {
            if (!element.Name.LocalName.EndsWith("Button", StringComparison.Ordinal)) continue;

            // Le parseur XML a déjà décodé les entités : « &#x2715; » arrive en « ✕ ».
            var content = element.Attribute("Content")?.Value;
            if (string.IsNullOrEmpty(content) || content.StartsWith('{') || content.Any(char.IsLetter))
                continue;
            if (element.Attribute("AutomationProperties.Name") is not null) continue;

            var line = ((System.Xml.IXmlLineInfo)element).LineNumber;
            hits.Add($"{line} : {element.Name.LocalName} « {content} »");
        }

        return hits;
    }

    /// <summary>Tous les XAML de l'interface, sous-dossiers compris (styles et contrôles) :
    /// un bouton à signe peut vivre dans un gabarit.</summary>
    private static List<string> XamlFiles()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "VoxLocal.csproj")))
            folder = folder.Parent;
        Assert.True(folder is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);

        var ui = Path.Combine(folder!.FullName, "UI");
        return Directory.GetFiles(ui, "*.xaml", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal).ToList();
    }
}
