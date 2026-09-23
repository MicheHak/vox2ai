// Tests/AnthropicAskContentTests.cs — la FORME du message de la question sur le
// prestataire de référence (§7.13.9, lot C du plan 28).
//
// Aucun octet ne quitte la machine : `BuildAskContent` est une fonction PURE, et c'est
// précisément ce qui rend la forme d'une requête réfutable sans réseau (doctrine
// `BuildInvocation`, Annexe D 92-93). Trois choses à épingler :
//   1. sans image, le contenu reste la CHAÎNE d'aujourd'hui — la non-régression du
//      §7.18.4, transposée au transport Anthropic ;
//   2. avec image, deux blocs et dans cet ordre : l'image, puis la question — la voix
//      est l'INSTRUCTION et ferme le message (§7.12, Annexe D 108) ;
//   3. la source est un base64 JPEG, celui des octets reçus, et rien d'autre.
using Anthropic.Models.Messages;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class AnthropicAskContentTests
{
    /// <summary>Des octets reconnaissables — jamais une vraie image : la fonction ne
    /// décode rien, elle encode ce qu'on lui donne (le bornage vit au lot I).</summary>
    private static readonly byte[] Pixels = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];

    [Fact]
    public void Sans_image_le_contenu_reste_la_chaine_d_aujourd_hui()
    {
        var contenu = AnthropicApiProvider.BuildAskContent("quelle heure est-il", null);

        Assert.True(contenu.TryPickString(out var texte));
        Assert.Equal("quelle heure est-il", texte);
        // Pas même un tableau d'UN bloc texte : ce serait une autre requête pour tous
        // les appels sans image.
        Assert.False(contenu.TryPickContentBlockParams(out _));
    }

    [Fact]
    public void Un_tableau_vide_d_octets_n_est_pas_une_image()
    {
        // Un encodage raté ne doit pas changer la forme de la requête.
        var contenu = AnthropicApiProvider.BuildAskContent("bonjour", []);

        Assert.True(contenu.TryPickString(out var texte));
        Assert.Equal("bonjour", texte);
    }

    [Fact]
    public void Avec_image_deux_blocs_l_image_puis_la_question()
    {
        var contenu = AnthropicApiProvider.BuildAskContent("que vois-tu", Pixels);

        Assert.False(contenu.TryPickString(out _));
        Assert.True(contenu.TryPickContentBlockParams(out var blocs));
        Assert.Equal(2, blocs.Count);

        Assert.True(blocs[0].TryPickImage(out var image));
        Assert.True(blocs[1].TryPickText(out var texte));
        Assert.Equal("que vois-tu", texte!.Text);
    }

    [Fact]
    public void La_source_est_le_base64_JPEG_des_octets_recus()
    {
        var contenu = AnthropicApiProvider.BuildAskContent("que vois-tu", Pixels);

        Assert.True(contenu.TryPickContentBlockParams(out var blocs));
        Assert.True(blocs[0].TryPickImage(out var image));
        Assert.True(image!.Source.TryPickBase64Image(out var source));
        Assert.Equal(Convert.ToBase64String(Pixels), source!.Data);
        // Le SDK enveloppe le type de média (une valeur inconnue reste transportable) :
        // c'est le membre RÉSOLU qu'on épingle, pas l'enveloppe.
        Assert.Equal(MediaType.ImageJpeg, source.MediaType.Value());
    }
}
