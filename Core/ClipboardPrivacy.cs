// Core/ClipboardPrivacy.cs — §8.4 (correction v1.3, Annexe D 155) : tout texte
// ISSU de VoxLocal écrit dans le presse-papiers porte les trois formats
// d'exclusion documentés par Microsoft. Sans eux, l'historique Win+V et sa
// synchronisation entre appareils conservent chaque dictée — le seul chemin par
// lequel une transcription pouvait quitter la machine sans consentement.
using System.IO;
using System.Windows;

namespace VoxLocal.Core;

/// <summary>
/// Point d'écriture UNIQUE du presse-papiers pour le texte produit par VoxLocal.
/// Passer par ici, jamais par <c>Clipboard.SetText</c> directement — c'est ce qui
/// rend l'exclusion vérifiable par grep plutôt que dépendante de la vigilance.
///
/// Ne concerne PAS la <b>restauration</b> du contenu qui précédait (§8.4) : ce
/// contenu appartient à l'utilisateur, l'exclure le retirerait de son propre
/// historique. Les sites de restauration écrivent donc en clair, délibérément.
/// </summary>
internal static class ClipboardPrivacy
{
    /// <summary>Les trois formats, dans l'ordre où Microsoft les documente. Chacun
    /// reçoit un DWORD 0. Exposé pour que le test énumère exactement cette liste :
    /// un format oublié ne casse rien de visible, il rouvre juste la fuite.</summary>
    internal static readonly string[] ExclusionFormats =
    [
        "ExcludeClipboardContentFromMonitorProcessing",  // gestionnaires tiers (Ditto…)
        "CanIncludeInClipboardHistory",                  // historique Win+V
        "CanUploadToCloudClipboard",                     // synchronisation entre appareils
    ];

    /// <summary>
    /// Construit l'objet à déposer : le texte, plus les trois exclusions. Fonction
    /// PURE (aucun accès au presse-papiers) — c'est elle que les tests exercent.
    ///
    /// La valeur est un <see cref="MemoryStream"/> de quatre octets nuls, pas un
    /// <c>bool</c> ni un <c>int</c> : Windows attend un DWORD binaire, et
    /// <c>DataObject.SetData</c> sérialiserait un objet .NET via BinaryFormatter,
    /// désactivé depuis .NET 5 — le format serait posé vide ou l'appel jetterait.
    /// </summary>
    internal static DataObject BuildExcludedData(string text)
    {
        var data = new DataObject();
        data.SetText(text ?? string.Empty);
        foreach (string format in ExclusionFormats)
            data.SetData(format, new MemoryStream([0, 0, 0, 0]));
        return data;
    }

    /// <summary>
    /// Dépose le texte en l'excluant des historiques. <c>copy: true</c> reproduit le
    /// comportement de <c>Clipboard.SetText</c> : le contenu survit à la fermeture de
    /// l'application, sans quoi un collage différé rendrait du vide.
    ///
    /// §7.13.3 : <c>SetDataObject</c> incrémente <c>GetClipboardSequenceNumber</c>
    /// comme n'importe quelle écriture — la sentinelle de capture de sélection
    /// continue donc de voir le changement.
    /// </summary>
    internal static void SetText(string text) =>
        Clipboard.SetDataObject(BuildExcludedData(text), copy: true);
}
