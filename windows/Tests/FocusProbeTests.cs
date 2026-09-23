// §7.9.2 — la table de décision « la cible a-t-elle un champ de saisie focalisé ? »,
// désormais surcharge PURE `FocusProbe.IsTextEntry(bool, bool, ControlType, bool)`
// (audit du 29/07/2026, O2/T1, Annexe D 148).
//
// Pourquoi ces tests existent : cette table, corrigée sur mesures réelles le 25/07/2026
// (Annexe D 27), ne dépend que de quatre signaux — mais vivait accrochée à un
// `AutomationElement`, intestable sans Chrome. La régression documentée (« la bulle
// n'apparaissait jamais » : un corps de page en LECTURE SEULE injecté au lieu d'être remis
// en bulle) était donc indétectable en test. Les huit cas ci-dessous figent la table entière.
//
// Aucun de ces tests n'atteint UI Automation, le micro, ni une fenêtre réelle.
using System;
using System.Windows.Automation;
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class FocusProbeTests
{
    // `ControlType` n'est pas une constante de compilation (champ statique en lecture seule),
    // donc les `[InlineData]` portent une étiquette, résolue ici.
    private static ControlType Resolve(string type) => type switch
    {
        "Edit" => ControlType.Edit,
        "Document" => ControlType.Document,
        "Text" => ControlType.Text,
        "Button" => ControlType.Button,
        "ComboBox" => ControlType.ComboBox,
        _ => throw new ArgumentException($"type de contrôle inconnu : {type}", nameof(type)),
    };

    // La table du §7.9.2, huit cas mesurés. `hasValue`/`isReadOnly` = ValuePattern et son
    // IsReadOnly ; `hasText` = TextPattern présent.
    [Theory]
    // ValuePattern éditable → champ (il PRIME sur le type de contrôle) :
    [InlineData(true, false, "Document", true, true)]    // Bloc-notes (Win11, éditable)
    [InlineData(true, false, "ComboBox", false, true)]   // liste déroulante éditable
    // ValuePattern en LECTURE SEULE → PAS de champ = la régression du 25/07 :
    [InlineData(true, true, "Document", true, false)]    // corps de page Chrome (lecture seule)
    // Aucun ValuePattern, type Edit → champ :
    [InlineData(false, false, "Edit", false, true)]      // champ de saisie Win32 classique
    // Aucun ValuePattern, Document/Text AVEC TextPattern → champ :
    [InlineData(false, false, "Document", true, true)]   // VS Code (Document + TextPattern)
    [InlineData(false, false, "Text", true, true)]       // Windows Terminal
    // Aucun ValuePattern, Document SANS TextPattern → pas de champ (Group Chromium inerte) :
    [InlineData(false, false, "Document", false, false)]
    // Type non textuel, aucun pattern → pas de champ :
    [InlineData(false, false, "Button", false, false)]   // Calculatrice (bouton)
    public void LaTableDeDecisionDuParagraphe792(
        bool hasValue, bool isReadOnly, string type, bool hasText, bool expected)
    {
        bool result = FocusProbe.IsTextEntry(hasValue, isReadOnly, Resolve(type), hasText, out string reason);

        Assert.Equal(expected, result);
        Assert.False(string.IsNullOrWhiteSpace(reason)); // chaque décision journalise un motif (§7.9.2)
    }
}
