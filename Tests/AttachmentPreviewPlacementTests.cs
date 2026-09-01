// Tests/AttachmentPreviewPlacementTests.cs — où se pose l'aperçu (§7.13.9, lot U2).
//
// Pourquoi ces tests existent : le placement est la seule partie de l'aperçu qu'aucun
// rendu hors écran ne peut prouver — une fenêtre posée à cheval sur deux écrans, ou
// 200 px sous la barre des tâches, se compile, s'affiche en test, et ne se voit qu'au
// micro, une fois. Or c'est cette fenêtre, et elle seule, qui porte la croix et les
// dégradations annoncées avant l'envoi (décision gelée 11) : hors champ, elle ne serait
// ni vue ni cliquable.
//
// `Place` est PURE : elle ne demande rien à Windows, on lui remet des rectangles. Les
// tests peuvent donc poser un second moniteur en coordonnées négatives, un badge collé
// au bord et un aperçu plus grand que l'écran — trois situations qu'on ne reproduit pas
// à la main sur la machine de développement.
using System.Windows;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

public class AttachmentPreviewPlacementTests
{
    /// <summary>Écran principal, barre des tâches de 40 px déduite.</summary>
    private static readonly Rect Principal = new(0, 0, 1920, 1040);

    private static readonly Size Apercu = new(320, 200);

    /// <summary>Badge activé : l'aperçu se pose juste au-dessus, centré sur LUI — pas sur
    /// l'écran. Le badge est déplaçable (§7.3) : viser le centre de l'écran séparerait les
    /// deux surfaces dès que l'utilisateur a bougé le sien.</summary>
    [Fact]
    public void BadgeActive_LApercuSePoseJusteAuDessusEtCentreSurLui()
    {
        var badge = new Rect(900, 800, 120, 66);

        var p = AttachmentPreviewWindow.Place(Apercu, Principal, badge);

        Assert.Equal(900 + (120 - 320) / 2.0, p.X, 3);                        // centré sur le badge
        Assert.Equal(800 - AttachmentPreviewWindow.BadgeGap - 200, p.Y, 3);   // au-dessus, à l'écart
    }

    /// <summary>Badge désactivé : bas de la zone de travail, centré — la place par défaut
    /// du badge lui-même (§7.4), celle où le regard est déjà habitué.</summary>
    [Fact]
    public void BadgeDesactive_LApercuSePoseEnBasAuCentreDeLaZoneDeTravail()
    {
        var p = AttachmentPreviewWindow.Place(Apercu, Principal, badge: null);

        Assert.Equal((1920 - 320) / 2.0, p.X, 3);
        Assert.Equal(1040 - AttachmentPreviewWindow.ScreenMargin - 200, p.Y, 3);
    }

    /// <summary>Moniteur secondaire, à gauche et plus haut que le principal : coordonnées
    /// NÉGATIVES. C'est la zone de travail remise par l'appelant qui commande, jamais
    /// l'écran principal — la dictée injectera dans la fenêtre cible, qui est là.</summary>
    [Fact]
    public void MoniteurSecondaire_LApercuResteSurCeMoniteurLa()
    {
        var secondaire = new Rect(-1920, -180, 1920, 1080);

        var p = AttachmentPreviewWindow.Place(Apercu, secondaire, badge: null);

        Assert.Equal(-1920 + (1920 - 320) / 2.0, p.X, 3);
        Assert.Equal(-180 + 1080 - AttachmentPreviewWindow.ScreenMargin - 200, p.Y, 3);
        Assert.True(p.X >= secondaire.Left && p.X + 320 <= secondaire.Right, "déborde en largeur");
        Assert.True(p.Y >= secondaire.Top && p.Y + 200 <= secondaire.Bottom, "déborde en hauteur");
    }

    /// <summary>Badge collé au bord droit : centré sur lui, l'aperçu sortirait de l'écran.
    /// Il est ramené contre le bord — l'alignement cède, le contenu à l'écran ne cède
    /// jamais.</summary>
    [Fact]
    public void BadgeAuBordDroit_LApercuEstRameneDansLaZoneDeTravail()
    {
        var badge = new Rect(1880, 900, 120, 66);

        var p = AttachmentPreviewWindow.Place(Apercu, Principal, badge);

        Assert.Equal(1920 - 320, p.X, 3);
        Assert.Equal(900 - AttachmentPreviewWindow.BadgeGap - 200, p.Y, 3);
    }

    /// <summary>Badge remonté tout en haut : il n'y a plus de place au-dessus. L'aperçu se
    /// plaque sous le bord haut de la zone de travail plutôt que de passer derrière lui.</summary>
    [Fact]
    public void BadgeEnHautDeLEcran_LApercuNeMontePasAuDessusDeLaZoneDeTravail()
    {
        var badge = new Rect(900, 4, 120, 66);

        var p = AttachmentPreviewWindow.Place(Apercu, Principal, badge);

        Assert.Equal(Principal.Top, p.Y, 3);
    }

    /// <summary>Cas dégénéré : un aperçu plus grand que la zone de travail (petit écran,
    /// mise à l'échelle élevée). Le bornage doit rendre le coin haut-gauche — et surtout
    /// ne pas lever : `Math.Clamp` refuse une borne basse supérieure à la haute.</summary>
    [Fact]
    public void ApercuPlusGrandQueLaZone_ColleAuCoinHautGaucheSansLever()
    {
        var petite = new Rect(0, 0, 400, 300);

        var p = AttachmentPreviewWindow.Place(new Size(800, 600), petite, badge: null);

        Assert.Equal(0, p.X, 3);
        Assert.Equal(0, p.Y, 3);
    }
}
