// AppAndBubbleLocalisationTests.cs — la migration des chaînes VISIBLES de la zone de
// notification, de la palette de favoris et de la bulle de note (§18, lot [L3b] du plan 31).
//
// Six fichiers y passent : `App.xaml.cs`, `UI/FavoritesWindow.xaml.cs`,
// `UI/NoteBubbleWindow.xaml.cs`, `UI/NoteBubbleWindow.Actions.cs`,
// `UI/NoteBubbleWindow.Edit.cs` et `UI/NoteBubbleWindow.Reveal.cs`. Le contrat est celui
// des lots [L2a] et [L3a] : la migration DÉPLACE les libellés, elle n'en réécrit aucun —
// et elle ne touche PAS aux journaux (§18.2 point 1).
//
// La table de référence porte le texte exact que l'écran affichait AVANT la migration
// (relevé dans les six fichiers au commit 44c7d43, avant que la première chaîne ne bouge).
// Elle ne se régénère jamais depuis le catalogue : ce serait une tautologie. C'est un
// témoin gelé — un libellé « amélioré » au passage doit le faire échouer.
//
// Quatre gardes, chacune discriminante d'un accident distinct :
//   1. le catalogue neutre rend, clé par clé, le français d'avant (une clé absente du
//      .resx rendrait la CLÉ, contrat de `Loc.T` — l'utilisateur lirait « App_Notif_… ») ;
//   2. chaque clé de la table est réellement posée dans le code, et le code ne référence
//      aucune clé absente de la table (migration partielle, faute de frappe) ;
//   3. aucun appel de journalisation ne passe par le catalogue — les journaux restent
//      en français, les traduire serait une régression (§18.2) ;
//   4. plus aucun littéral visible en dur dans les appels d'interface RECENSÉS de ces six
//      fichiers (notification, statut de bulle, étape, en-tête de menu, infobulle de
//      l'icône) : c'est la garde (b) du §18.5, portée au périmètre du lot.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using VoxLocal.Resources;
using Xunit;

namespace VoxLocal.Tests;

public class AppAndBubbleLocalisationTests
{
    /// <summary>La culture neutre du catalogue, c'est-à-dire le français (§18.1).</summary>
    private static readonly CultureInfo Neutre = CultureInfo.InvariantCulture;

    /// <summary>Les six fichiers que le lot [L3b] migre, chemins relatifs à la racine.</summary>
    private static readonly string[] Fichiers =
    {
        "App.xaml.cs",
        "UI/FavoritesWindow.xaml.cs",
        "UI/NoteBubbleWindow.xaml.cs",
        "UI/NoteBubbleWindow.Actions.cs",
        "UI/NoteBubbleWindow.Edit.cs",
        "UI/NoteBubbleWindow.Reveal.cs",
    };

    /// <summary>
    /// Les clés que ces fichiers POSENT sans les avoir créées : elles viennent du catalogue
    /// du XAML ([L2b]) et sont réutilisées telles quelles. Nommées ici, jamais inférées —
    /// sans cette liste, la garde n° 2 ne verrait pas la différence entre une réutilisation
    /// volontaire et une clé inventée.
    /// </summary>
    private static readonly string[] CleesEmprunteesAuXaml =
    {
        "Note_Bandeau_Pret",   // le bandeau de repos, déjà migré avec NoteBubbleWindow.xaml
    };

    // Table témoin — clé du catalogue, puis le français d'AVANT la migration.
    private static readonly (string Cle, string Francais)[] Reference =
    {
        ("App_APropos_Corps",
            @"VoxLocal — dictée vocale 100 % locale." + "\n" + @"Parakeet TDT v3 via sherpa-onnx." + "\n" + @"" + "\n" + @"En cours de développement — lots 1-3 : socle, périphériques, capture."),
        ("App_APropos_Titre",
            @"À propos de VoxLocal"),
        ("App_Badge_AucunTexteSelectionne",
            @"Aucun texte sélectionné"),
        ("App_Badge_Lecture",
            @"Lecture… (Échap pour arrêter)"),
        ("App_Badge_Question",
            @"Question…"),
        ("App_Badge_Retouche",
            @"Retouche…"),
        ("App_Badge_SelectionNonTextuelle",
            @"Sélection non textuelle"),
        ("App_Menu_APropos",
            @"À propos"),
        ("App_Menu_Dicter",
            @"Démarrer / arrêter la dictée"),
        ("App_Menu_Favoris",
            @"Favoris…"),
        ("App_Menu_Historique",
            @"Historique récent"),
        ("App_Menu_Historique_Infobulle_Format",
            @"{0:HH:mm} — {1:F0} s — cliquer pour copier"),
        ("App_Menu_Parametres",
            @"Paramètres…"),
        ("App_Menu_Quitter",
            @"Quitter"),
        ("App_Menu_Vide",
            @"(vide)"),
        ("App_Notif_AucunTexte",
            @"Aucun texte n'a été transcrit."),
        ("App_Notif_AucuneAppActive",
            @"Aucune application active — sélectionnez du texte avant d'utiliser ce raccourci."),
        ("App_Notif_AucuneInstruction",
            @"Aucune instruction entendue — retouche abandonnée."),
        ("App_Notif_AucuneQuestion",
            @"Aucune question entendue — abandon."),
        ("App_Notif_AutreDictee",
            @"Une autre dictée est en cours."),
        ("App_Notif_ContinueInterrompue_Format",
            @"Dictée continue interrompue — {0}"),
        ("App_Notif_ContinueInterrompue_Session",
            @"Dictée continue interrompue — la session précédente ne s'est pas terminée."),
        ("App_Notif_DicteeContinue_Format",
            @"Dictée continue : {0}"),
        ("App_Notif_DicteeEnCours",
            @"Une dictée est en cours — terminez-la d'abord."),
        ("App_Notif_DicteeImpossible",
            @"Dictée impossible."),
        ("App_Notif_IaIndisponible",
            @"Activez la retouche IA et enregistrez une clé API (Paramètres → IA)."),
        ("App_Notif_MajPrete",
            @"Une mise à jour de VoxLocal est prête : elle s'installera à la fermeture."),
        ("App_Notif_ModeleCharge",
            @"Le modèle se charge encore — réessayez dans quelques secondes."),
        ("App_Notif_ModeleIntrouvable",
            @"Modèle introuvable."),
        ("App_Notif_ModeleNonTelecharge",
            @"Le modèle n'a pas été téléchargé. Ouvrez les Paramètres pour réessayer."),
        ("App_Notif_QuestionImpossible",
            @"Question impossible."),
        ("App_Notif_RedigeCopie",
            @"Texte rédigé copié dans le presse-papiers."),
        ("App_Notif_RelanceImpossible",
            @"relance impossible."),
        ("App_Notif_RetoucheCopie",
            @"Texte retouché copié dans le presse-papiers."),
        ("App_Notif_RetoucheEnCours",
            @"Une retouche de sélection est déjà en cours."),
        ("App_Notif_RetoucheImpossible",
            @"Retouche impossible."),
        ("App_Notif_RetoucheNonRemise",
            @"Texte retouché : impossible de le remettre (presse-papiers occupé)."),
        ("App_Notif_RetoucheSelection_Format",
            @"Retouche de la sélection : {0}"),
        ("App_Notif_TexteCopie",
            @"Texte copié dans le presse-papiers."),
        ("App_Tray_Chargement",
            @"VoxLocal — Chargement du modèle…"),
        ("App_Tray_Demarrage",
            @"VoxLocal — Chargement…"),
        ("App_Tray_Ecoute",
            @"VoxLocal — À l'écoute…"),
        ("App_Tray_Erreur",
            @"VoxLocal — Erreur"),
        ("App_Tray_Insertion",
            @"VoxLocal — Insertion du texte"),
        ("App_Tray_Parole",
            @"VoxLocal — Parole détectée"),
        ("App_Tray_Repos",
            @"VoxLocal — Au repos"),
        ("App_Tray_Transcription",
            @"VoxLocal — Transcription…"),
        ("Favoris_Compte_AucunResultat",
            @"aucun résultat"),
        ("Favoris_Compte_Favoris_Format",
            @"{0} favoris"),
        ("Favoris_Compte_Resultats_Format",
            @"{0} résultats"),
        ("Favoris_Compte_UnFavori",
            @"1 favori"),
        ("Favoris_Compte_UnResultat",
            @"1 résultat"),
        ("Favoris_Couloir1_Indice",
            @"Rédaction, ton, reformulation"),
        ("Favoris_Couloir1_Nom",
            @"Écriture"),
        ("Favoris_Couloir2_Indice",
            @"Revue, refacto, debug"),
        ("Favoris_Couloir2_Nom",
            @"Développement"),
        ("Favoris_Couloir3_Indice",
            @"Comptes rendus et suivis"),
        ("Favoris_Couloir3_Nom",
            @"Réunions"),
        ("Favoris_Couloir4_Indice",
            @"Usage quotidien"),
        ("Favoris_Couloir4_Nom",
            @"Perso"),
        ("Favoris_Couloir5_Indice",
            @"Non classés, en cours"),
        ("Favoris_Couloir5_Nom",
            @"Brouillons"),
        ("Favoris_Couloir_Rangee_Format",
            @"Rangée {0}"),
        ("Favoris_Toast_AucuneCible",
            @"Aucune fenêtre cible — texte copié dans le presse-papiers."),
        ("Favoris_Toast_Conserve_Format",
            @"Favori conservé — non enregistré ({0})."),
        ("Favoris_Toast_DejaEpingle",
            @"Ce texte est déjà dans vos favoris."),
        ("Favoris_Toast_Disparu",
            @"Ce favori n'existe plus."),
        ("Favoris_Toast_Epingle",
            @"Épinglé."),
        ("Favoris_Toast_EpingleSession_Format",
            @"Épinglé pour cette session — non enregistré ({0})."),
        ("Favoris_Toast_Pleins_Format",
            @"Favoris pleins ({0}) — retirez-en un."),
        ("Favoris_Toast_PressePapiersInaccessible",
            @"Presse-papiers inaccessible — réessayez."),
        ("Favoris_Toast_Retire",
            @"Favori retiré."),
        ("Favoris_Toast_RienACopier",
            @"Le presse-papiers ne contient aucun texte."),
        ("Favoris_Toast_TexteCopie",
            @"Texte copié dans le presse-papiers."),
        ("Favoris_Vide_Message",
            @"Aucun favori pour l'instant." + "\n" + @"" + "\n" + @"Copiez un texte puis cliquez « ★ Épingler le presse-papiers » en bas à droite — ou utilisez le bouton ★ d'une bulle de note. Le double-appui sur Ctrl vous rendra ensuite ce texte depuis n'importe quelle application."),
        ("Note_Action_AConfirmer",
            @"⏸ RIEN N'EST ENCORE FAIT — à confirmer :"),
        ("Note_Activite_Confirmation",
            @"En attente de confirmation"),
        ("Note_Activite_Execution",
            @"Exécution de l'action…"),
        ("Note_Activite_Preparation",
            @"Préparation de l'action…"),
        ("Note_Bandeau_Executee",
            @"ACTION EXÉCUTÉE"),
        ("Note_Bandeau_Indeterminee",
            @"ISSUE INDÉTERMINÉE"),
        ("Note_Bandeau_NonExecutee",
            @"ACTION NON EXÉCUTÉE"),
        ("Note_Bandeau_Reponse",
            @"RÉPONSE"),
        ("Note_Bandeau_Retouche",
            @"RETOUCHÉ PAR IA"),
        ("Note_Etape_Confirmer_Format",
            @"CONFIRMER · {0}"),
        ("Note_Etape_DitesAction",
            @"DITES L'ACTION…"),
        ("Note_Etape_DitesModification",
            @"DITES LA MODIFICATION…"),
        ("Note_Etape_Execution",
            @"EXÉCUTION…"),
        ("Note_Etape_Modification",
            @"MODIFICATION — ÉCHAP POUR ANNULER"),
        ("Note_Etape_Preparation",
            @"PRÉPARATION…"),
        ("Note_Etape_RetoucheEnCours",
            @"RETOUCHE EN COURS…"),
        ("Note_Statut_ActionAbandonnee",
            @"Action abandonnée — rien n'a été exécuté."),
        ("Note_Statut_ActionImpossible",
            @"Action impossible."),
        ("Note_Statut_AucuneCible",
            @"Aucune fenêtre cible — texte copié."),
        ("Note_Statut_AucuneInstruction",
            @"Aucune instruction entendue."),
        ("Note_Statut_AutreDictee",
            @"Une autre dictée est en cours."),
        ("Note_Statut_DicteeImpossible",
            @"Dictée impossible."),
        ("Note_Statut_Epingle",
            @"Épinglé — double-appui sur Ctrl pour le retrouver."),
        ("Note_Statut_ExecutionImpossible",
            @"Exécution impossible."),
        ("Note_Statut_InsertionImpossible",
            @"Insertion impossible — texte copié."),
        ("Note_Statut_ModificationAnnulee",
            @"Modification annulée."),
        ("Note_Statut_ModificationEnregistree",
            @"Modification enregistrée."),
        ("Note_Statut_OperationEnCours",
            @"Opération en cours — puissance inchangée."),
        ("Note_Statut_PressePapiersInaccessible",
            @"Presse-papiers inaccessible."),
        ("Note_Statut_RetoucheAnnulee",
            @"Retouche annulée."),
        ("Note_Statut_RetoucheImpossible",
            @"Retouche impossible."),
        ("Note_Statut_RienAEpingler",
            @"Rien à épingler."),
        ("Note_Statut_TexteCopie",
            @"Texte copié dans le presse-papiers."),
        ("Note_Statut_TexteInsere",
            @"Texte inséré."),
    };

    /// <summary>
    /// Les fins de ligne ne sont pas de la traduction : un `.resx` extrait d'un dépôt
    /// normalisé en CRLF rendrait « \r\n » là où la source portait « \n ». Comparer sur
    /// le texte, pas sur la convention de fichier.
    /// </summary>
    private static string Normaliser(string valeur) => valeur.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Racine()
    {
        var dossier = new DirectoryInfo(AppContext.BaseDirectory);
        while (dossier is not null && !File.Exists(Path.Combine(dossier.FullName, "VoxLocal.csproj")))
            dossier = dossier.Parent;
        Assert.NotNull(dossier);
        return dossier!.FullName;
    }

    private static string Source(string relatif)
        => File.ReadAllText(Path.Combine(Racine(), relatif.Replace('/', Path.DirectorySeparatorChar)));

    private static string ToutesLesSources()
        => string.Join("\n", Fichiers.Select(Source));

    // ─── Garde 1 : le catalogue rend le français d'avant ─────────────────────

    [Fact]
    public void Le_catalogue_neutre_rend_le_francais_d_avant_la_migration()
    {
        var manquantes = new List<string>();
        foreach (var (cle, francais) in Reference)
        {
            var rendu = Loc.TDans(cle, Neutre);
            if (!string.Equals(Normaliser(rendu), Normaliser(francais), StringComparison.Ordinal))
                manquantes.Add($"{cle} : attendu « {francais} », rendu « {rendu} »");
        }

        Assert.Empty(manquantes);
    }

    [Fact]
    public void L_anglais_definit_toutes_les_clefs_du_lot()
    {
        var anglais = Loc.Instantane(CultureInfo.GetCultureInfo("en"));
        var absentes = Reference
            .Where(r => !anglais.TryGetValue(r.Cle, out var v) || string.IsNullOrWhiteSpace(v))
            .Select(r => r.Cle)
            .ToList();

        Assert.Empty(absentes);
    }

    // ─── Garde 2 : les clés de la table sont celles que le code emploie ──────

    /// <summary>Les clés réellement citées par `Loc.T("…")` / `Loc.F("…", …)` dans les six fichiers.</summary>
    private static HashSet<string> CleesPoseesDansLeCode()
    {
        var trouvees = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(ToutesLesSources(), @"Loc\.[TF]\(""([A-Za-z0-9_]+)"""))
            trouvees.Add(m.Groups[1].Value);
        return trouvees;
    }

    [Fact]
    public void Chaque_clef_de_la_table_est_reellement_posee_dans_le_code()
    {
        var posees = CleesPoseesDansLeCode();

        // Les couloirs de la palette sont posés par une TABLE de clés, pas par un appel
        // littéral : `Loc.T(Lanes[lane].NomCle)`. Ils se vérifient sur la source du nom.
        var source = Source("UI/FavoritesWindow.xaml.cs");
        foreach (Match m in Regex.Matches(source, @"""(Favoris_Couloir\d_(?:Nom|Indice))"""))
            posees.Add(m.Groups[1].Value);

        var orphelines = Reference.Select(r => r.Cle).Where(c => !posees.Contains(c)).ToList();
        Assert.Empty(orphelines);
    }

    [Fact]
    public void Le_code_ne_reference_aucune_clef_absente_de_la_table()
    {
        var connues = new HashSet<string>(Reference.Select(r => r.Cle), StringComparer.Ordinal);
        foreach (var empruntee in CleesEmprunteesAuXaml) connues.Add(empruntee);

        var inventees = CleesPoseesDansLeCode().Where(c => !connues.Contains(c)).ToList();
        Assert.Empty(inventees);
    }

    // ─── Garde 3 : les journaux restent en français ──────────────────────────

    [Fact]
    public void Aucun_message_de_journal_ne_passe_par_le_catalogue()
    {
        var fautifs = new List<string>();
        foreach (var fichier in Fichiers)
        {
            var lignes = Source(fichier).Split('\n');
            for (int i = 0; i < lignes.Length; i++)
            {
                var ligne = lignes[i];
                if (ligne.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                if (!Regex.IsMatch(ligne, @"_log[!?]?\.(Info|Warn|Error|Debug)\(")) continue;
                if (ligne.Contains("Loc.T(", StringComparison.Ordinal) ||
                    ligne.Contains("Loc.F(", StringComparison.Ordinal))
                    fautifs.Add($"{fichier}:{i + 1}");
            }
        }

        Assert.Empty(fautifs);
    }

    // ─── Garde 4 : plus de littéral visible en dur dans les appels recensés ──

    /// <summary>
    /// Les appels qui posent un texte SOUS LES YEUX de l'utilisateur dans ces six fichiers.
    /// Le motif capture l'argument immédiat : un littéral y est une régression.
    /// </summary>
    private static readonly string[] AppelsDInterface =
    {
        @"ShowTrayNotification\(\s*""",
        @"ShowStatus\(\s*""",
        @"ShowToast\(\s*""",
        @"RestoreAfterAi\(\s*""",
        @"SetStatus\(\s*""",
        @"SetStage\(\s*""",
        @"SetWorkingStage\(\s*""",
        @"ShowActivity\(\s*""",
        @"FlashActivity\(\s*""",
        @"UpdateActivity\(\s*""",
        @"Header\s*=\s*""",
        @"ToolTipText\s*=\s*""",
        @"ToolTip\s*=\s*""",
        @"MessageBox\.Show\(\s*""",
    };

    /// <summary>
    /// Ce qui reste légitimement en dur, NOMMÉ et non inféré (§18.5) : les noms propres et
    /// les jetons de ressource. Un motif qui devinerait « ça ressemble à un identifiant »
    /// laisserait passer le prochain libellé oublié.
    /// </summary>
    private static readonly string[] ListeBlanche =
    {
        "VoxLocal",     // nom du produit — il ne se traduit pas
        "Ctrl Ctrl",    // le geste, écrit avec le nom de la touche Windows
    };

    [Fact]
    public void Aucun_litteral_visible_en_dur_dans_les_appels_d_interface()
    {
        var fautifs = new List<string>();
        foreach (var fichier in Fichiers)
        {
            var lignes = Source(fichier).Split('\n');
            for (int i = 0; i < lignes.Length; i++)
            {
                var ligne = lignes[i];
                if (ligne.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                if (ligne.TrimStart().StartsWith("///", StringComparison.Ordinal)) continue;

                foreach (var appel in AppelsDInterface)
                {
                    var m = Regex.Match(ligne, appel + @"([^""]*)""");
                    if (!m.Success) continue;
                    var texte = m.Groups[1].Value;
                    if (ListeBlanche.Contains(texte, StringComparer.Ordinal)) continue;
                    fautifs.Add($"{fichier}:{i + 1} → « {texte} »");
                }
            }
        }

        Assert.Empty(fautifs);
    }

    /// <summary>
    /// La garde 4 ne vaut que si elle ATTRAPE : ce test lui soumet une ligne contrefaite —
    /// un libellé français réintroduit en dur dans un appel recensé — et exige qu'elle la
    /// voie. Sans lui, un motif mal écrit rendrait un verdict vert sur un fichier intact
    /// comme sur un fichier pourri (leçon du `[A-Z_]*` de la campagne Astra).
    /// </summary>
    [Theory]
    [InlineData(@"            ShowTrayNotification(""Le modèle se charge encore."");")]
    [InlineData(@"        ShowStatus(""Texte inséré."");")]
    [InlineData(@"        var quit = new MenuItem { Header = ""Quitter"" };")]
    public void La_garde_attrape_un_litteral_reintroduit(string ligneContrefaite)
    {
        var attrapee = AppelsDInterface
            .Select(appel => Regex.Match(ligneContrefaite, appel + @"([^""]*)"""))
            .Where(m => m.Success)
            .Any(m => !ListeBlanche.Contains(m.Groups[1].Value, StringComparer.Ordinal));

        Assert.True(attrapee);
    }
}
