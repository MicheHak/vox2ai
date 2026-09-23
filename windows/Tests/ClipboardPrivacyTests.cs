// Tests/ClipboardPrivacyTests.cs — exclusion du presse-papiers (§8.4 v1.3, Annexe D 155).
//
// Pourquoi ces tests existent : c'était le SEUL chemin par lequel une transcription
// pouvait quitter la machine sans consentement (historique Win+V et sa synchronisation
// entre appareils). La panne est muette dans les deux sens — un format mal nommé, mal
// typé ou oublié ne casse rien de visible : le texte se colle toujours, il continue
// simplement d'être archivé par Windows. Rien ne le rattraperait à l'usage.
//
// La valeur est un flux de quatre octets nuls et non un `bool` ou un `int` : Windows
// attend un DWORD binaire, et `DataObject.SetData` sérialiserait un objet .NET via
// BinaryFormatter, désactivé depuis .NET 5. Le test le fige.
//
// Aucun de ces tests n'écrit dans le presse-papiers réel : ils n'exercent que le
// constructeur PUR de l'objet de données.
using System.IO;
using System.Windows;
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class ClipboardPrivacyTests
{
    // Écrits EN DUR, jamais relus depuis le code : un test qui reprend la chaîne qu'il
    // vérifie passerait sur une faute de frappe — or c'est Windows qui lit ces noms, au
    // caractère près, et qui ignore silencieusement ce qu'il ne reconnaît pas.
    private const string Moniteurs = "ExcludeClipboardContentFromMonitorProcessing";
    private const string Historique = "CanIncludeInClipboardHistory";
    private const string Nuage = "CanUploadToCloudClipboard";

    [Fact]
    public void Le_texte_reste_collable()
    {
        // La confidentialité ne doit pas coûter la fonction principale : si le format
        // texte disparaissait de l'objet, plus rien ne se collerait nulle part.
        var data = ClipboardPrivacy.BuildExcludedData("bonjour");
        Assert.True(data.GetDataPresent(DataFormats.UnicodeText));
        Assert.Equal("bonjour", data.GetText());
    }

    [Theory]
    [InlineData(Moniteurs)]
    [InlineData(Historique)]
    [InlineData(Nuage)]
    public void Les_trois_formats_d_exclusion_sont_poses(string format)
    {
        var data = ClipboardPrivacy.BuildExcludedData("texte dicté");
        Assert.True(data.GetDataPresent(format), $"format d'exclusion absent : {format}");
    }

    [Theory]
    [InlineData(Moniteurs)]
    [InlineData(Historique)]
    [InlineData(Nuage)]
    public void Chaque_exclusion_porte_un_DWORD_nul(string format)
    {
        // Quatre octets à zéro, pas un booléen sérialisé : c'est ce que Windows lit.
        var data = ClipboardPrivacy.BuildExcludedData("texte dicté");
        var stream = Assert.IsAssignableFrom<Stream>(data.GetData(format));
        var octets = new byte[8];
        stream.Position = 0;
        int lus = stream.Read(octets, 0, octets.Length);
        Assert.Equal(4, lus);
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, octets[..4]);
    }

    [Fact]
    public void La_liste_des_formats_est_exactement_celle_attendue()
    {
        // Garde DISCRIMINANTE : un format ajouté par mégarde, ou l'un des trois retiré
        // « parce qu'il ne servait à rien », se voit ici et nulle part ailleurs.
        Assert.Equal(
            new[] { Moniteurs, Historique, Nuage },
            ClipboardPrivacy.ExclusionFormats);
    }

    [Fact]
    public void Un_texte_vide_ne_jette_pas()
    {
        // Chemin réel : une dictée sans parole détectée, ou une bulle vidée avant copie.
        // `DataObject.SetText` refuse `null` par exception — d'où le repli sur la chaîne
        // vide dans le constructeur.
        var data = ClipboardPrivacy.BuildExcludedData("");
        Assert.True(data.GetDataPresent(Historique));

        var nul = ClipboardPrivacy.BuildExcludedData(null!);
        Assert.True(nul.GetDataPresent(Historique));
    }

    [Fact]
    public void Les_exclusions_ne_dependent_pas_du_contenu()
    {
        // Aucune heuristique sur le texte : court, long, multiligne ou vide, la garantie
        // du §1.1 est la même. Un jour où l'on voudrait « n'exclure que les textes
        // sensibles », c'est ce test qu'il faudra affronter — et c'est voulu.
        foreach (string texte in new[] { "a", new string('x', 5000), "deux\nlignes", " " })
        {
            var data = ClipboardPrivacy.BuildExcludedData(texte);
            foreach (string format in ClipboardPrivacy.ExclusionFormats)
                Assert.True(data.GetDataPresent(format), $"{format} manquant pour un texte de {texte.Length} caractères");
        }
    }
}
