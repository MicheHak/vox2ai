// Tests/ImageAttachmentDecisionTests.cs — la décision de joindre (§7.13.9, lot W1).
//
// Pourquoi ces tests existent : c'est ici, et nulle part ailleurs, que se décide si des
// PIXELS partent sur le réseau. La doctrine du dépôt (Annexe D 92-93, `BuildInvocation`)
// veut qu'une telle décision soit une fonction pure, réfutable sans réseau, sans
// presse-papiers et sans machine graphique — précisément parce qu'une erreur ici ne se
// verrait ni au build, ni au micro, mais dans le corps d'une requête.
//
// Deux fonctions et une traduction :
//   • `ImageAttachmentRule.Plan`        — ce que l'utilisateur voit AVANT de dicter ;
//   • `ImageAttachmentRule.Attachment`  — ce qui part, une fois l'état de l'aperçu lu ;
//   • `AttachmentPreviewWindow.ModeOf`  — le pont entre le verdict (Core) et la fenêtre (UI).
using VoxLocal.Core;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

public class ImageAttachmentDecisionTests
{
    /// <summary>Les quatre feux au vert : bascule, consentement, question, capacité.</summary>
    private static readonly ImageAttachmentContext Arme = new(true, true, true, true);

    private static readonly byte[] Octets = [1, 2, 3, 4];

    private static ClipboardImageAttachment Jointe() =>
        new(ClipboardImageStatus.Jointe, Octets, 1568, 900);

    // ─── ShouldRead : ouvre-t-on seulement le presse-papiers ? ───────────────

    [Fact]
    public void ShouldRead_Exige_Les_Quatre_Conditions()
    {
        Assert.True(Arme.ShouldRead);
        Assert.False((Arme with { AttachImages = false }).ShouldRead);
        Assert.False((Arme with { ConsentGiven = false }).ShouldRead);
        Assert.False((Arme with { AskWhenNoSelection = false }).ShouldRead);
        Assert.False((Arme with { SupportsImages = false }).ShouldRead);
    }

    /// <summary>La capacité n'entre PAS dans `Wanted` : quand elle manque, il reste à le
    /// dire (étape 7). C'est la nuance qui distingue « rien à faire » de « rien ne peut
    /// être fait chez ce prestataire ».</summary>
    [Fact]
    public void Wanted_Ignore_La_Capacite()
    {
        Assert.True((Arme with { SupportsImages = false }).Wanted);
        Assert.False((Arme with { ConsentGiven = false }).Wanted);
    }

    // ─── Plan : ce que l'aperçu montre ───────────────────────────────────────

    /// <summary>Fonctionnalité désarmée : silence complet, même avec une image fraîche
    /// dans le presse-papiers. Aucune fenêtre, aucun avertissement.</summary>
    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void Plan_Desarme_Ne_Montre_Rien(bool bascule, bool consentement, bool question)
    {
        var plan = ImageAttachmentRule.Plan(
            new ImageAttachmentContext(bascule, consentement, question, true),
            Jointe(), ClipboardFreshness.Fraiche, "Claude");

        Assert.Equal(AttachmentPlanKind.Aucun, plan.Kind);
        Assert.Null(plan.Warning);
        Assert.False(plan.ShowsPreview);
    }

    /// <summary>Étape 7 — capacité absente : aucun pixel n'a été lu (donc `image` est nul),
    /// et l'avertissement NOMME le prestataire. Ce cas parle sans image : c'est le réglage
    /// qui est en défaut, pas le geste.</summary>
    [Fact]
    public void Plan_Sans_Capacite_Avertit_En_Nommant_Le_Prestataire()
    {
        var plan = ImageAttachmentRule.Plan(
            Arme with { SupportsImages = false }, null, ClipboardFreshness.Inconnue, "Mon modèle local");

        Assert.Equal(AttachmentPlanKind.Avertissement, plan.Kind);
        Assert.Contains("Mon modèle local", plan.Warning);
        Assert.True(plan.ShowsPreview);
    }

    /// <summary>Étape 5 — le cas le plus fréquent : on dicte une question sans avoir rien
    /// copié. Rien n'est affiché, rien n'est signalé.</summary>
    [Fact]
    public void Plan_Sans_Image_Est_Muet()
    {
        Assert.Equal(AttachmentPlanKind.Aucun,
            ImageAttachmentRule.Plan(Arme, null, ClipboardFreshness.Fraiche, "Claude").Kind);

        Assert.Equal(AttachmentPlanKind.Aucun,
            ImageAttachmentRule.Plan(Arme, new ClipboardImageAttachment(ClipboardImageStatus.Aucune),
                ClipboardFreshness.Fraiche, "Claude").Kind);
    }

    /// <summary>Étape 8 — c'est la FRAÎCHEUR, et elle seule, qui décide du zéro clic.
    /// « Ancienne » et « Inconnue » mènent au même geste (un clic) sans être le même
    /// verdict.</summary>
    [Fact]
    public void Plan_Suit_La_Fraicheur()
    {
        // `Theory` est impossible ici : les énumérations du §7.13.9 sont `internal`, et un
        // `InlineData` sur une méthode publique les rendrait moins accessibles qu'elle.
        (ClipboardFreshness Fraicheur, AttachmentPlanKind Attendu)[] cas =
        [
            (ClipboardFreshness.Fraiche, AttachmentPlanKind.Jointe),
            (ClipboardFreshness.Ancienne, AttachmentPlanKind.Grisee),
            (ClipboardFreshness.Inconnue, AttachmentPlanKind.Grisee),
        ];

        foreach (var (fraicheur, attendu) in cas)
        {
            var plan = ImageAttachmentRule.Plan(Arme, Jointe(), fraicheur, "Claude");

            Assert.Equal(attendu, plan.Kind);
            Assert.Null(plan.Warning);
        }
    }

    /// <summary>Étape 6 — dégradation connue AVANT l'appel : elle se dit sur l'aperçu, et
    /// le message est celui que la lecture a rédigé, jamais un libellé recomposé ici
    /// (point de vérité unique).</summary>
    [Fact]
    public void Plan_Degradation_Avertit_Avec_Le_Message_De_La_Lecture()
    {
        ClipboardImageStatus[] degradations =
        [
            ClipboardImageStatus.Illisible,
            ClipboardImageStatus.Demesuree,
            ClipboardImageStatus.Instable,
            ClipboardImageStatus.TropLourde,
        ];

        foreach (var statut in degradations)
        {
            var image = new ClipboardImageAttachment(statut, Message: "message de la lecture");

            var plan = ImageAttachmentRule.Plan(Arme, image, ClipboardFreshness.Fraiche, "Claude");

            Assert.Equal(AttachmentPlanKind.Avertissement, plan.Kind);
            Assert.Equal("message de la lecture", plan.Warning);
        }
    }

    /// <summary>Un statut `Jointe` sans octets n'est pas joignable : le verdict retombe sur
    /// l'avertissement plutôt que d'annoncer une vignette vide.</summary>
    [Fact]
    public void Plan_Statut_Jointe_Sans_Octets_Avertit()
    {
        var image = new ClipboardImageAttachment(ClipboardImageStatus.Jointe, [], 10, 10, "vide");

        Assert.Equal(AttachmentPlanKind.Avertissement,
            ImageAttachmentRule.Plan(Arme, image, ClipboardFreshness.Fraiche, "Claude").Kind);
    }

    // ─── Attachment : ce qui part réellement ─────────────────────────────────

    /// <summary>Décision gelée 10 : l'état de l'aperçu est lu une fois, et c'est LUI qui
    /// commande. Grisé jamais cliqué, ou croix cliquée ⇒ rien ne part.</summary>
    [Fact]
    public void Attachment_Sans_Clic_Ne_Joint_Rien()
    {
        Assert.Null(ImageAttachmentRule.Attachment(Jointe(), attached: false));
    }

    [Fact]
    public void Attachment_Avec_Clic_Rend_Les_Octets()
    {
        Assert.Same(Octets, ImageAttachmentRule.Attachment(Jointe(), attached: true));
    }

    /// <summary>La charge est revérifiée, pas seulement la promesse : un aperçu resté
    /// « joint » sur une image finalement inutilisable ne doit rien envoyer.</summary>
    [Fact]
    public void Attachment_Verdict_Defavorable_Ne_Joint_Rien()
    {
        ClipboardImageStatus[] defavorables =
        [
            ClipboardImageStatus.Aucune,
            ClipboardImageStatus.Illisible,
            ClipboardImageStatus.Demesuree,
            ClipboardImageStatus.Instable,
            ClipboardImageStatus.TropLourde,
        ];

        foreach (var statut in defavorables)
        {
            var image = new ClipboardImageAttachment(statut, Octets, 100, 100);

            Assert.Null(ImageAttachmentRule.Attachment(image, attached: true));
        }
    }

    [Fact]
    public void Attachment_Sans_Image_Rend_Null()
    {
        Assert.Null(ImageAttachmentRule.Attachment(null, attached: true));
    }

    // ─── ModeOf : le pont entre le verdict et la fenêtre ─────────────────────

    /// <summary>`Aucun` n'a pas d'état à peindre : il n'ouvre PAS l'aperçu. Une traduction
    /// qui rendrait un mode ici ferait apparaître une fenêtre vide à chaque question sans
    /// image — le cas le plus fréquent.</summary>
    [Fact]
    public void ModeOf_Aucun_Nouvre_Aucune_Fenetre()
    {
        Assert.Null(AttachmentPreviewWindow.ModeOf(AttachmentPlanKind.Aucun));
    }

    [Fact]
    public void ModeOf_Traduit_Chaque_Etat()
    {
        Assert.Equal(AttachmentPreviewMode.Jointe,
            AttachmentPreviewWindow.ModeOf(AttachmentPlanKind.Jointe));
        Assert.Equal(AttachmentPreviewMode.Grisee,
            AttachmentPreviewWindow.ModeOf(AttachmentPlanKind.Grisee));
        Assert.Equal(AttachmentPreviewMode.Avertissement,
            AttachmentPreviewWindow.ModeOf(AttachmentPlanKind.Avertissement));
    }
}
