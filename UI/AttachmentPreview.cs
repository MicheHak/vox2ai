// UI/AttachmentPreview.cs — les états peints de la pièce jointe image (§7.13.9).
//
// Révision du 01/09/2026 (Annexe D 166) : ces deux types vivaient dans
// `AttachmentPreviewWindow`, la fenêtre d'aperçu. La recette réelle a montré que cette
// fenêtre n'était jamais VUE — pendant qu'on dicte, l'œil ne quitte pas la pastille. La
// surface est donc le badge, et la fenêtre a disparu ; l'ÉTAT à peindre, lui, n'a pas
// changé d'un iota et n'a jamais eu besoin d'une fenêtre pour exister.
using VoxLocal.Core;

namespace VoxLocal.UI;

/// <summary>Les trois états que peut prendre la pièce jointe sur la pastille (§7.13.9).</summary>
internal enum AttachmentPreviewMode
{
    /// <summary>Image de moins de 60 s : jointe d'office, retirable d'un clic.</summary>
    Jointe,

    /// <summary>Image ancienne ou d'âge inconnu : affichée grisée, jointe seulement
    /// après un clic sur « Joindre ».</summary>
    Grisee,

    /// <summary>Rien à montrer, seulement à dire : la question partira seule.</summary>
    Avertissement,
}

/// <summary>§7.13.9 — la traduction du verdict en état à peindre.</summary>
internal static class AttachmentPreview
{
    /// <summary>Opacité de la vignette dans l'état grisé. Assez basse pour se lire comme
    /// « pas encore joint », assez haute pour qu'on reconnaisse l'image.</summary>
    internal const double DimmedOpacity = 0.45;

    /// <summary>
    /// Traduit le verdict de <see cref="ImageAttachmentRule.Plan"/> en état à peindre.
    /// Deux énumérations plutôt qu'une, et la traduction ici : la décision de joindre vit
    /// dans <c>Core</c>, où elle se teste sans WPF ni presse-papiers, et rien de <c>Core</c>
    /// ne connaît une surface. <c>null</c> pour <see cref="AttachmentPlanKind.Aucun"/> — ce
    /// cas-là ne montre RIEN, il n'a donc pas d'état à peindre (§7.13.9, étape 5).
    /// </summary>
    internal static AttachmentPreviewMode? ModeOf(AttachmentPlanKind kind) => kind switch
    {
        AttachmentPlanKind.Jointe => AttachmentPreviewMode.Jointe,
        AttachmentPlanKind.Grisee => AttachmentPreviewMode.Grisee,
        AttachmentPlanKind.Avertissement => AttachmentPreviewMode.Avertissement,
        _ => null,
    };
}
