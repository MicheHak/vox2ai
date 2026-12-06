// SettingsWindowCodeLocalisationTests.cs — la migration des chaînes VISIBLES du
// code-behind des Paramètres (§18, lot [L3a] du plan 31).
//
// Trois fichiers y passent : `UI/SettingsWindow.Ai.cs`, `UI/SettingsWindow.xaml.cs` et
// `UI/SettingsWindow.Actions.cs`. Le contrat est le même qu'au lot [L2a] : la migration
// DÉPLACE les libellés, elle n'en réécrit aucun — et elle ne touche PAS aux journaux.
//
// La table de référence porte le texte exact que l'écran affichait AVANT la migration
// (extrait des trois fichiers au commit 66728f9, avant que la première chaîne ne bouge).
// Elle ne se régénère jamais depuis le catalogue : ce serait une tautologie. C'est un
// témoin gelé — un libellé « amélioré » au passage doit le faire échouer.
//
// Quatre gardes, chacune discriminante d'un accident distinct :
//   1. le catalogue neutre rend, clé par clé, le français d'avant (une clé absente du
//      .resx rendrait la CLÉ, contrat de `Loc.T` — l'écran afficherait « Param_… ») ;
//   2. chaque clé de la table est réellement posée dans le code, et le code ne référence
//      aucune clé absente de la table (migration partielle, faute de frappe) ;
//   3. aucun message de journal n'a changé de langue — ils sont tous encore là, mot pour
//      mot, dans la source (§18.2 point 1 : les journaux restent en français) ;
//   4. aucun appel de journalisation ne passe par le catalogue — la garde 3 dirait « le
//      message est là », celle-ci dit « et il n'a pas été doublé d'une version traduite ».
//
// Annexe D 206 en ajoute une cinquième, la garde (b) du §18.5 que ce fichier n'avait pas :
//   5. plus aucun littéral visible dans les appels RECENSÉS des trois fichiers et de ceux
//      qui leur fournissent un texte — l'agent Claude Code, la liste des modèles, la table
//      des préréglages —, avec sa contrefaçon qui prouve qu'elle attrape.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using VoxLocal.Resources;
using Xunit;

namespace VoxLocal.Tests;

public class SettingsWindowCodeLocalisationTests
{
    /// <summary>La culture neutre du catalogue, c'est-à-dire le français (§18.1).</summary>
    private static readonly CultureInfo Neutral = CultureInfo.InvariantCulture;

    /// <summary>Les trois fichiers que le lot [L3a] migre, chemins relatifs à la racine.</summary>
    private static readonly string[] Files =
    {
        "UI/SettingsWindow.Ai.cs",
        "UI/SettingsWindow.xaml.cs",
        "UI/SettingsWindow.Actions.cs",
    };

    /// <summary>
    /// Les clés que le code POSE sans les avoir créées : elles viennent du catalogue du
    /// XAML ([L2a]) et sont réutilisées telles quelles. Nommées ici, jamais inférées —
    /// sans cette liste, la garde n° 2 ne verrait pas la différence entre une réutilisation
    /// volontaire et une clé inventée.
    /// </summary>
    private static readonly string[] KeysBorrowedFromXaml =
    {
        "Param_General_TestMicro_Bouton",   // le bouton reprend son libellé de repos
        "Parcours_Bandeau_Produit",         // titre commun des dialogues système
    };

    // Table témoin — clé du catalogue, puis le français d'AVANT la migration.
    private static readonly (string Key, string French)[] Reference =
    {
        ("Param_Actions_Bouton_Decouvrir",
            "Découvrir les outils"),
        ("Param_Actions_Bouton_Redecouvrir",
            "Redécouvrir les outils"),
        // Ajouté après la migration (audit des Paramètres, constat C-4) : le texte d'origine.
        ("Param_Actions_ClaudeChemin",
            "Chemin résolu : {0}"),
        ("Param_Actions_ClaudeDetecte",
            "Claude Code est détecté sur ce poste. Vox2AI l'utilise avec les connecteurs que vous y avez déjà autorisés — il ne stocke aucun jeton et n'utilise pas la clé API de l'onglet IA."),
        ("Param_Actions_ClaudeIntrouvable",
            "Claude Code est introuvable sur ce poste. Les actions en dépendent : installez-le, puis cliquez sur « Actualiser »."),
        ("Param_Actions_Connecteurs_Aucun",
            "Aucun connecteur détecté — cliquez sur « Actualiser », ou ajoutez-en un dans Claude Code."),
        ("Param_Actions_Connecteurs_ClaudeAbsent",
            "Claude Code n'étant pas détecté, aucun connecteur n'est listé."),
        ("Param_Actions_EtatServeur_AApprouver",
            "à approuver"),
        ("Param_Actions_EtatServeur_AAuthentifier",
            "à authentifier"),
        ("Param_Actions_EtatServeur_HorsService",
            "hors service"),
        ("Param_Actions_Etat_Actif",
            "Dictez une demande depuis une bulle, confirmez, Vox2AI exécute."),
        ("Param_Actions_Etat_AucunOutilAutorise",
            "Autorisez d'abord au moins un outil ci-dessous : sans lui, il n'y a rien à activer."),
        ("Param_Actions_Etat_BullesRequises",
            "Les actions nécessitent les bulles de notes : c'est là que se confirme une opération. Réactivez-les dans Apparence."),
        ("Param_Actions_Etat_ClaudeRequis",
            "Claude Code doit être installé sur ce poste : c'est lui qui porte vos connecteurs."),
        ("Param_Actions_Etat_Desactive",
            "Désactivé, aucun bouton « Agir » n'apparaît et aucune requête n'est possible."),
        ("Param_Actions_Mode_Aucun",
            "Aucun"),
        ("Param_Actions_Mode_Ecriture",
            "Écriture"),
        ("Param_Actions_Mode_EcritureIndispo",
            "Indisponible : Vox2AI ne peut pas garantir que l'opération exécutée serait exactement celle que vous auriez confirmée. La lecture reste entière."),
        ("Param_Actions_Mode_Lecture",
            "Lecture"),
        ("Param_Actions_Outils_AucunConnu",
            "Aucun outil connu pour ce connecteur. « Découvrir les outils » interroge Claude Code une fois pour établir la liste."),
        ("Param_Actions_Outils_Inutilisable",
            "Ce connecteur n'est pas utilisable en l'état : ses outils ne peuvent pas être découverts."),
        ("Param_Actions_Serveur_Etat",
            "État : {0}."),
        ("Param_Actions_Serveur_EtatIndice",
            "État : {0}.\n{1}"),
        ("Param_Actions_Statut_AucunConnecteurConfigure",
            "Aucun connecteur n'est configuré dans Claude Code."),
        ("Param_Actions_Statut_AucunOutilVisible",
            "Aucun outil visible pour « {0} »."),
        ("Param_Actions_Statut_ClaudeIntrouvable",
            "Claude Code est introuvable sur ce poste."),
        ("Param_Actions_Statut_Connecteurs",
            "{0} connecteur(s) vu(s), {1} utilisable(s)."),
        ("Param_Actions_Statut_Decouverte",
            "Découverte des outils de « {0} »…"),
        ("Param_Actions_Statut_DecouverteImpossible",
            "Découverte impossible."),
        ("Param_Actions_Statut_DecouverteImpossibleJournal",
            "Découverte impossible — voir le journal."),
        ("Param_Actions_Statut_DroitsRetires",
            "Outils et droits retirés pour « {0} »."),
        // Ajouté après la migration (audit des Paramètres, constat C-7b) : le texte d'origine.
        ("Param_Actions_Statut_InterrogationImpossible",
            "Impossible d'interroger Claude Code — voir le journal."),
        ("Param_Actions_Statut_OutilsTrouves",
            "{0} outil(s) trouvé(s). Choisissez ceux que vous autorisez."),
        ("Param_Apparence_Verre_Actif",
            "Verre actif — le badge et les bulles laissent voir le fond, flouté."),
        ("Param_Apparence_Verre_ContrasteEleve",
            "Contraste élevé actif : les surfaces restent opaques (accessibilité)."),
        ("Param_Apparence_Verre_Inactif",
            "Verre inactif — les effets de transparence sont désactivés dans Windows (Paramètres → Personnalisation → Couleurs). Choisissez « Toujours activés » pour les conserver dans Vox2AI uniquement."),
        ("Param_Epingles_Aucun",
            "Aucun message épinglé pour l'instant — le bouton ★ d'une bulle de note en ajoute un."),
        ("Param_Epingles_Plusieurs",
            "{0} messages épinglés."),
        ("Param_Epingles_Un",
            "1 message épinglé."),
        ("Param_Etat_Chargement",
            "Chargement du modèle…"),
        ("Param_Etat_Decodage",
            "Décodage en cours…"),
        ("Param_Etat_Dictee",
            "Dictée en cours"),
        ("Param_Etat_Ecoute",
            "À l'écoute — micro ouvert"),
        ("Param_Etat_Erreur",
            "Erreur — voir le journal"),
        ("Param_Etat_Insertion",
            "Insertion du texte…"),
        ("Param_Etat_ModeleCharge",
            "Modèle chargé — tout est traité localement"),
        ("Param_Etat_ModeleNonCharge",
            "Modèle non chargé"),
        ("Param_General_Peripherique_DefautWindows",
            "Périphérique par défaut de Windows"),
        ("Param_General_Peripherique_Occupe",
            "Terminez la dictée en cours pour changer de micro"),
        ("Param_General_Peripherique_Suffixe_Defaut",
            "{0}  (défaut)"),
        ("Param_General_Raccourci_Actif",
            "Raccourci actif dans toutes les applications : {0}"),
        ("Param_Historique_Effacer_Question",
            "Effacer tout l'historique des transcriptions ?"),
        ("Param_Ia_AutoCorrect_Actif",
            "Actif : chaque dictée part chez {0} avant d'être insérée, y compris dans une bulle de note."),
        ("Param_Ia_AutoCorrect_Actif_Compat",
            " Le modèle employé est le « modèle rapide » du prestataire, à défaut son modèle principal."),
        ("Param_Ia_AutoCorrect_ActiverDabord",
            "Activez d'abord la retouche IA en haut de cet onglet : c'est le même service, la même clé et la même facture."),
        ("Param_Ia_AutoCorrect_CleRequise",
            "Renseignez d'abord une clé API : sans elle, aucune correction n'est possible."),
        ("Param_Ia_AutoCorrect_CompletezPrestataire",
            "Complétez d'abord le prestataire en haut de cet onglet : sans base URL ni modèle, aucune correction n'est possible."),
        ("Param_Ia_AutoCorrect_Dialogue_Titre",
            "Vox2AI — correction automatique"),
        ("Param_Ia_AutoCorrect_Inactif",
            "Décoché, rien ne change : vos dictées restent exactement telles que le moteur local les produit."),
        ("Param_Ia_Avance_Ferme",
            "Avancé : modèles ▸"),
        ("Param_Ia_Avance_Ouvert",
            "Avancé : modèles ▾"),
        ("Param_Ia_Bouton_Absent_Cle",
            "Renseignez une clé API pour que le bouton IA apparaisse dans les bulles."),
        ("Param_Ia_Bouton_Absent_Compat",
            "Complétez le prestataire ci-dessus (base URL, modèle, clé) pour que le bouton IA apparaisse dans les bulles."),
        ("Param_Ia_ClePlaceholder_Compat",
            "clé du fournisseur (facultative en local)"),
        ("Param_Ia_CleTitre_Anthropic",
            "Clé API Anthropic"),
        ("Param_Ia_CleTitre_Compat",
            "Clé API du prestataire"),
        ("Param_Ia_Cle_Aide_Anthropic",
            "À créer sur console.anthropic.com. Les appels sont facturés sur VOTRE compte Anthropic, pas sur Vox2AI. La clé est chiffrée sur ce poste, pour votre compte Windows uniquement : elle ne sera pas lisible depuis une autre session ni après restauration sur une autre machine."),
        ("Param_Ia_Cle_Aide_Compat",
            "À créer chez le fournisseur choisi ci-dessus. Elle est FACULTATIVE pour un service tournant sur cette machine (Ollama) : sans clé, aucun en-tête d'autorisation n'est envoyé. Elle est chiffrée sur ce poste, pour votre compte Windows uniquement, dans un fichier distinct de celle d'Anthropic — changer de prestataire n'efface ni ne dévoile l'autre."),
        ("Param_Ia_Cle_Bouton_Enregistrer",
            "Enregistrer"),
        ("Param_Ia_Cle_Bouton_Modifier",
            "Modifier"),
        ("Param_Ia_Cle_Collez",
            "Collez d'abord votre clé API."),
        ("Param_Ia_Cle_EchecEnregistrement",
            "Impossible d'enregistrer la clé (voir le journal)."),
        ("Param_Ia_Cle_Effacee",
            "Clé effacée. La retouche IA est inutilisable tant qu'aucune clé n'est renseignée."),
        ("Param_Ia_Cle_Enregistree_Activez",
            "Clé enregistrée. Activez la retouche IA ci-dessus pour vous en servir."),
        ("Param_Ia_Cle_Enregistree_Testez",
            "Clé enregistrée et chiffrée. Testez-la pour vérifier qu'elle fonctionne."),
        ("Param_Ia_Cle_Illisible",
            "La clé enregistrée n'est pas lisible sous cette session Windows — saisissez-la de nouveau."),
        ("Param_Ia_Compat_AdresseRefusee",
            "Adresse refusée : une adresse en HTTPS est exigée. HTTP n'est admis que pour un service local (localhost, 127.0.0.1). Une adresse ne doit porter aucun identifiant."),
        ("Param_Ia_Compat_BaseUrlManquante",
            "Renseignez la base URL du service : c'est la racine de son API, elle finit en général par /v1."),
        ("Param_Ia_Compat_CleManquante",
            "Renseignez une clé API : elle n'est facultative que pour un service tournant sur cette machine."),
        ("Param_Ia_Compat_Configure",
            "Prestataire configuré. « Tester la clé » vérifie d'un coup la base URL, le modèle et la clé, avant le premier usage réel."),
        ("Param_Ia_Compat_Local",
            "Service local : aucune clé n'est nécessaire, et rien ne quitte cette machine."),
        ("Param_Ia_Compat_ModeleManquant",
            "Renseignez un modèle dans « Avancé » : ce préréglage n'en propose pas par défaut, et sans lui le bouton IA n'apparaît dans aucune bulle."),
        ("Param_Ia_Compat_RessembleCle",
            "Ceci ressemble à une clé API : elle se colle dans le champ « Clé API » plus bas, jamais ici. Un modèle est un nom court, par exemple gpt-5.6-terra."),
        ("Param_Ia_Consentement_Correction",
            "Activer la correction automatique ?\n\nTant que ce réglage est activé, CHAQUE dictée sera envoyée à {0} pour être corrigée, sans autre confirmation et sans que vous ayez rien à cliquer.\n\nLa transcription elle-même reste entièrement sur cette machine : c'est le texte déjà transcrit qui est relu. Les appels sont facturés sur votre clé API."),
        ("Param_Ia_Consentement_Images",
            "Joindre une image de votre presse-papiers à vos questions ?\n\nJusqu'ici, seul du texte déjà transcrit quittait cette machine. Une fois ce réglage activé, quand vous poserez une question sans rien avoir sélectionné, l'image présente dans votre presse-papiers — une capture d'écran, une figure, une photo — sera envoyée à {0} avec votre question : ce sont des PIXELS qui partent, et plus seulement du texte.\n\nUne image copiée depuis moins d'une minute est jointe d'office — un aperçu vous la montre pendant que vous dictez, et une croix la retire ; plus ancienne, elle attend un clic. Vox2AI ne l'écrit jamais sur le disque, ni dans son historique, ni dans son journal. Vos dictées ordinaires et la correction automatique n'y touchent jamais. Les appels sont facturés sur votre clé API."),
        ("Param_Ia_Consentement_Retouche",
            "Activer la retouche IA ?\n\nUne fois la retouche activée, quand vous cliquerez le bouton IA d'une bulle (ou lancerez une retouche de la sélection), le texte concerné et l'instruction que vous dictez seront envoyés à {0} pour être retouchés. Rien ne part automatiquement : il faut cliquer, à chaque fois.\n\nLa transcription elle-même reste entièrement sur cette machine : c'est le texte déjà transcrit qui est relu. Les appels sont facturés sur votre clé API."),
        ("Param_Ia_Dialogue_Titre_Retouche",
            "Vox2AI — retouche IA"),
        ("Param_Ia_Echelle_Claude",
            "Cinq crans, du plus rapide au plus soigné : Haiku 4.5 (corrections mécaniques uniquement, aucune réécriture) · Sonnet 5 en effort faible, puis moyen — c'est le réglage par défaut et le meilleur compromis · Opus 5 en effort moyen, puis élevé, le plus capable sur une reformulation ou une traduction, mais aussi le plus lent et le plus cher. Une retouche de phrase coûte une fraction de centime aux crans bas ; monter la puissance monte la facture et l'attente."),
        ("Param_Ia_Echelle_OpenAi",
            "Cinq crans, du plus rapide au plus soigné : GPT-5.6 Luna en effort faible (corrections mécaniques) puis moyen · GPT-5.6 Terra en effort moyen — c'est le réglage par défaut · GPT-5.6 Sol en effort moyen, puis élevé, le plus capable mais le plus cher (4 $ / 20 $ le million de jetons, contre 0,20 $ / 1,20 $ pour Luna). Noms et tarifs vérifiés sur la documentation d'OpenAI le 28/08/2026 ; le modèle du panneau « Avancé » suit la molette."),
        ("Param_Ia_Image_Actif",
            "Une image présente dans le presse-papiers vous sera proposée à chaque question ; sans image, rien ne change et rien ne s'affiche."),
        ("Param_Ia_Image_CochezDabord",
            "Cochez d'abord « Sans sélection, poser une question à l'IA » ci-dessus : c'est la seule chose à laquelle une image se joint."),
        ("Param_Ia_Image_Dialogue_Titre",
            "Vox2AI — image jointe aux questions"),
        ("Param_Ia_Image_Inactif",
            "Décoché, vos questions restent strictement textuelles : aucun pixel ne quitte cette machine."),
        ("Param_Ia_Legende_Images",
            "Coché, l'image de votre presse-papiers part avec la question chez {0} — ce que vous avez sous les yeux, sans avoir à le décrire. Copiée depuis moins d'une minute : jointe d'office, avec un aperçu et une croix pour la retirer ; plus ancienne ou d'âge inconnu, l'aperçu reste grisé tant que vous ne cliquez pas « Joindre ». L'image n'est écrite ni sur le disque, ni dans l'historique de Vox2AI, ni dans le journal — mais elle est déjà dans l'historique du presse-papiers de Windows (Win+V), où Vox2AI ne l'a pas mise et ne peut pas l'en retirer."),
        ("Param_Ia_Legende_Retouche",
            "La transcription reste 100 % hors ligne, comme toujours. Cette fonctionnalité est la seule exception : quand vous demandez une retouche depuis une bulle de note, le texte de la bulle et l'instruction que vous dictez sont envoyés à {0} pour être traités. Rien d'autre ne sort jamais, et rien ne part tant que vous ne cliquez pas sur le bouton IA d'une bulle."),
        ("Param_Ia_Puissance_EffortAucun",
            "aucun"),
        ("Param_Ia_Puissance_Infobulle",
            "Puissance de l'IA : {0}/{1} — {2}, effort {3}. Ctrl + Alt + molette pour changer."),
        ("Param_Ia_Question_Actif",
            "Sans sélection, {0} ouvre le micro : dictez votre question."),
        ("Param_Ia_Question_Decoche",
            "Décoché, le même raccourci pressé sans rien avoir sélectionné affiche « Aucun texte sélectionné » et s'arrête là."),
        ("Param_Ia_Selection_Actif",
            "Sélectionnez du texte, pressez le raccourci, dictez la modification."),
        ("Param_Ia_Selection_CleRequise",
            "Activez la retouche IA ci-dessus et enregistrez une clé API : sans elles, ce raccourci ne peut rien faire."),
        ("Param_Ia_Selection_Decoche",
            "Décoché, le raccourci n'est pas enregistré du tout : la combinaison reste libre pour vos autres applications."),
        ("Param_Ia_Selection_Raccourci_Actif",
            "Actif dans toutes les applications : {0}"),
        ("Param_Ia_Selection_Raccourci_Inactif",
            "Raccourci inactif."),
        ("Param_Ia_Test_AucuneCle",
            "Aucune clé à tester."),
        ("Param_Ia_Test_Echoue",
            "Test échoué."),
        ("Param_Ia_Test_EnCours",
            "Test en cours…"),
        ("Param_Ia_Test_Joignable",
            "Prestataire joignable — {0} a répondu."),
        ("Param_Ia_Titre_Claude",
            "Retouche d'une note par Claude"),
        ("Param_Ia_Titre_Compat",
            "Retouche d'une note par l'IA"),
        ("Param_Modele_Absent",
            "Modèle absent — utilisez « Retélécharger le modèle… »."),
        ("Param_Modele_Details",
            "Parakeet TDT 0.6B v3 int8 · sherpa-onnx · {0} Mo · installé le {1}"),
        ("Param_Modele_Indisponible",
            "Modèle indisponible."),
        ("Param_Modele_Pret",
            "Modèle prêt."),
        ("Param_Modele_RechargementMoteur",
            "  Rechargement du moteur…"),
        ("Param_Modele_Retelecharger_Question",
            "Retélécharger le modèle (~650 Mo) ?\n\nLe moteur sera indisponible pendant l'opération, puis rechargé."),
        ("Param_TestMicro_Arreter",
            "Arrêter"),
        ("Param_TestMicro_AucunMicro",
            "Aucun micro détecté."),
        ("Param_TestMicro_Echec",
            "Échec du test micro."),
        ("Param_TestMicro_Parlez",
            "Parlez — {0}"),
        ("Param_Transcription_DicteeContinue_Libelle",
            "Dictée continue — {0} arme et désarme l'écoute"),

        // Annexe D 206, relevés au commit e0a5a20 : le nom UIA d'un cran d'outil (« : »
        // espacé, typographie française) et le masque du modèle dans l'info-bulle de
        // puissance — ce dernier reste tel quel au JOURNAL (§18.2).
        ("A11y_Settings_ToolMode_Format",
            "{0} : {1}"),
        ("Settings_Power_MaskedModel",
            "(modèle masqué)"),
    };

    /// <summary>
    /// Annexe D 206 — les phrases rendues par le MODÈLE et par l'agent Claude Code, qui
    /// atteignent les Paramètres (liste des modèles de correction, préréglage, onglet
    /// Actions) et la bulle de note par <c>ActionService</c>. Le français d'avant, relevé au
    /// commit e0a5a20 dans <c>Models/Settings.cs</c>, <c>Models/SettingsBounds.cs</c> et
    /// <c>Services/ClaudeCodeAgent.cs</c>. Ces clés ne sont pas posées par un
    /// <c>Loc.T("…")</c> des trois fichiers d'interface : une fonction pure peut les rendre
    /// (<c>StateKey</c>, <c>HintKey</c>), d'où une table et une garde de placement à part.
    /// </summary>
    private static readonly (string Key, string French)[] ModelAndAgentReference =
    {
        ("Settings_Model_Sonnet5", "Claude Sonnet 5 — équilibré (recommandé)"),
        ("Settings_Model_Opus5", "Claude Opus 5 — le plus capable"),
        ("Settings_Model_Haiku45", "Claude Haiku 4.5 — le plus rapide et le moins cher"),
        ("Settings_CompatPreset_Custom", "Personnalisé"),
        ("Agent_NotInstalled", "Claude Code n'est pas installé sur cette machine."),
        ("Agent_ServerListUnavailable",
            "Impossible de lire la liste des connecteurs de Claude Code. Réessayez, ou cliquez sur « Actualiser » dans les paramètres."),
        ("Agent_OutputTooLarge", "Sortie de l'agent trop volumineuse."),
        // Emprunt : la même phrase était déjà au catalogue pour ActionService ([L3c]).
        ("Actions_ReponseInattendue", "Réponse inattendue de l'agent."),
        ("Agent_EndedWithError", "L'agent s'est terminé en erreur."),
        ("Agent_TimedOut", "L'agent n'a pas répondu dans le délai imparti."),
        ("Agent_Cancelled", "Action annulée."),
        ("Agent_Failed", "Action impossible — voir le journal."),
        ("Agent_Blocked_Invocation",
            "Un outil inattendu a été appelé — le résultat est écarté ; l'opération a pu avoir lieu."),
        ("Agent_Blocked_Receipt",
            "Action annulée par sécurité : l'agent a exposé ou appelé un outil inattendu."),
        ("Agent_ServerState_Connected", "Connecté"),
        ("Agent_ServerState_NeedsAuthentication", "Authentification requise"),
        ("Agent_ServerState_PendingApproval", "En attente d'approbation"),
        ("Agent_ServerState_Failed", "Échec de connexion"),
        ("Agent_ServerHint_Login_Format", "Ouvrez un terminal et lancez :  claude mcp login \"{0}\""),
        ("Agent_ServerHint_Approve",
            "Lancez « claude » dans un terminal, puis approuvez ce serveur quand il vous le demande."),
        ("Agent_ServerHint_Check", "Vérifiez ce serveur dans Claude Code."),
    };

    /// <summary>Le périmètre de la garde n° 5 : les trois fichiers d'interface, plus ceux
    /// qui leur fournissent un texte (Annexe D 206).</summary>
    private static readonly string[] DisplayFiles = Files.Concat(new[]
    {
        "Services/ClaudeCodeAgent.cs",
        "Models/SettingsBounds.cs",
        "Models/Settings.cs",
    }).ToArray();

    // Les messages de journal des trois fichiers, tels qu'ils étaient écrits AVANT le lot.
    // §18.2 point 1 : ils ne se localisent pas, les traduire serait une régression.
    private static readonly string[] LogMessages =
    {
        @"$""Prestataire d'IA : {id} (§7.18.2).""",
        @"$""Retouche IA {(enabled ? """,
        @"$""§7.16 : geste global Ctrl+Alt+molette {(active ? """,
        @"$""Correction automatique des dictées {(enabled ? """,
        @"$""Modèle de correction automatique : {id}.""",
        @"$""Question sans sélection {(enabled ? """,
        @"$""Retouche de la sélection {(enabled ? """,
        @"$""Pièce jointe image des questions {(enabled ? """,
        @"$""Lecture de la réponse à voix haute {(read ? """,
        @"$""Attestation « le modèle accepte les images » {(attested ? """,
        @"""Écriture de la clé Run impossible""",
        @"""Périphérique sélectionné : défaut Windows""",
        @"""Échec du test micro""",
        @"$""Apparence : {GlassEnvironment.Describe()}""",
        @"$""Apparence : {GlassEnvironment.Describe()}""",
        @"$""Apparence : {GlassEnvironment.Describe()}""",
        @"""Lecture du dossier du modèle impossible""",
        @"""Ouverture du dossier impossible""",
        @"""Échec inattendu du retéléchargement du modèle""",
        @"""Actions activées.""",
        @"""Actions : échec de la liste des connecteurs""",
        @"""Actions : échec de la découverte des outils""",
    };

    /// <summary>Garde n° 1 — le catalogue rend le français d'avant, clé par clé.</summary>
    [Fact]
    public void Le_catalogue_neutre_rend_le_francais_d_avant_la_migration()
    {
        var gaps = new List<string>();

        foreach (var (key, french) in Reference.Concat(ModelAndAgentReference))
        {
            var rendered = Loc.TIn(key, Neutral);
            if (!string.Equals(rendered, french, StringComparison.Ordinal))
                gaps.Add($"« {key} » rend « {rendered} » au lieu de « {french} »");
        }

        Assert.True(gaps.Count == 0, string.Join("\n", gaps));
    }

    /// <summary>Garde n° 2 — les clés posées dans le code et la table se recouvrent exactement.</summary>
    [Fact]
    public void Chaque_cle_migree_est_posee_dans_le_code_et_le_code_n_en_invente_aucune()
    {
        var placed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Files)
            foreach (Match m in Regex.Matches(ReadTool(file), @"Loc\.[TF]\(""([A-Za-z0-9_]+)"""))
                placed.Add(m.Groups[1].Value);

        var expected = new HashSet<string>(Reference.Select(r => r.Key), StringComparer.Ordinal);
        foreach (var borrowed in KeysBorrowedFromXaml) expected.Add(borrowed);

        var missingKeys = expected.Except(placed).OrderBy(c => c, StringComparer.Ordinal).ToList();
        var unknown = placed.Except(expected).OrderBy(c => c, StringComparer.Ordinal).ToList();

        Assert.True(missingKeys.Count == 0, "clés de la table absentes du code : " + string.Join(", ", missingKeys));
        Assert.True(unknown.Count == 0, "clés posées par le code et absentes de la table : " + string.Join(", ", unknown));
    }

    /// <summary>Garde n° 3 — aucun message de journal n'a changé de langue (§18.2).</summary>
    [Fact]
    public void Aucun_message_de_journal_n_a_change_de_langue()
    {
        var sources = Files.Select(ReadTool).ToList();
        var lost = LogMessages
            .Where(m => !sources.Any(s => s.Contains(m, StringComparison.Ordinal)))
            .ToList();

        Assert.True(lost.Count == 0,
            "message(s) de journal introuvable(s) — traduits, réécrits ou supprimés : "
            + string.Join(" | ", lost));
    }

    /// <summary>Garde n° 4 — aucun appel de journalisation ne passe par le catalogue. Portée
    /// au périmètre de la garde n° 5 (Annexe D 206) : l'agent journalise beaucoup.</summary>
    [Fact]
    public void Aucun_appel_de_journal_ne_passe_par_le_catalogue()
    {
        var offenders = new List<string>();

        foreach (var file in DisplayFiles)
        {
            var rows = ReadTool(file).Split('\n');
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i].TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;

                int start = rows[i].IndexOf("_log.", StringComparison.Ordinal);
                if (start < 0) continue;

                // L'appel court jusqu'à la fin de son instruction : c'est ce qui empêche
                // une ligne d'interface VOISINE de déclencher un faux positif.
                var call = new StringBuilder();
                for (int k = i; k < rows.Length; k++)
                {
                    call.Append(k == i ? rows[k][start..] : rows[k]);
                    if (rows[k].TrimEnd().EndsWith(';')) break;
                }

                if (call.ToString().Contains("Loc.", StringComparison.Ordinal))
                    offenders.Add($"{file} ligne {i + 1}");
            }
        }

        Assert.True(offenders.Count == 0,
            "appel(s) de journalisation passés au catalogue (§18.2) : " + string.Join(", ", offenders));
    }

    /// <summary>Garde n° 2 bis (Annexe D 206) — chaque clé de la table du modèle et de
    /// l'agent est réellement écrite dans l'un des fichiers du périmètre : une clé témoin
    /// que plus rien ne pose serait un témoin de rien.</summary>
    [Fact]
    public void Chaque_cle_du_modele_et_de_l_agent_est_posee_dans_le_code()
    {
        var sources = string.Join("\n", DisplayFiles.Select(ReadTool));
        var orphans = ModelAndAgentReference
            .Select(r => r.Key)
            .Where(k => !sources.Contains($"\"{k}\"", StringComparison.Ordinal))
            .ToList();

        Assert.True(orphans.Count == 0, "clés témoins posées nulle part : " + string.Join(", ", orphans));
    }

    // ─── Garde n° 5 : plus de littéral visible dans les appels recensés ─────────

    /// <summary>
    /// Annexe D 206 — la garde (b) du §18.5 portée aux Paramètres et à ce qui les nourrit,
    /// sur le modèle de la garde 4 de <c>ServicesLocalisationTests</c> : des formes d'appel
    /// RECENSÉES, appliquées au texte entier (<c>\s*</c> traverse les retours à la ligne),
    /// la valeur dans le groupe <c>v</c>. Une forme qui n'est pas ici n'est pas gardée :
    /// c'est le prix d'une garde sans faux positifs sur des valeurs persistées comme
    /// « Clair » ou « Petite ».
    /// </summary>
    private static readonly string[] InterfaceCalls =
    {
        // Propriétés visibles d'un contrôle, en affectation ou en initialiseur.
        @"\b(?:Text|Content|ToolTip|Header|Title)\s*=\s*\$?""(?<v>[^""]*)""",
        // Nom accessible posé depuis le code (§18.5, Annexe D 202).
        @"SetName\([^,()]+,\s*\$?""(?<v>[^""]*)""",
        // Repli d'un message absent (`message ?? "…"`).
        @"\?\?\s*\$?""(?<v>[^""]*)""",
        // Les messages de l'agent, qui remontent jusqu'à la bulle.
        @"AgentRunResult\.Fail\([A-Za-z0-9_.]+,\s*\$?""(?<v>[^""]*)""",
        // Une branche choisie sur un statut, un état ou une origine (switch ou ternaire).
        @"(?:AgentStatus|McpServerState|BlockOrigin)\.[A-Za-z]+\s*(?:=>|\?)\s*\$?""(?<v>[^""]*)""",
        // Les libellés constants des réglages (`…Label = "…"`).
        @"Label\s*=\s*\$?""(?<v>[^""]*)""",
        // La liste des modèles de correction : (identifiant, libellé).
        @"\(\s*""claude-[^""]*"",\s*\$?""(?<v>[^""]*)""",
        // La table des préréglages : (identifiant, libellé, base URL).
        @"\(\s*""[a-z]+"",\s*\$?""(?<v>[^""]*)"",\s*""https?://",
    };

    /// <summary>
    /// Ce qui reste légitimement en dur, NOMMÉ et non inféré (§18.5) — chaque entrée avec
    /// sa raison. La comparaison porte sur la valeur sans ses trous d'interpolation.
    /// </summary>
    private static readonly string[] Allowlist =
    {
        "s",                                          // le symbole des secondes (« 30 s »), le même partout
        "Parakeet TDT 0.6B v3 int8 · sherpa-onnx",    // noms propres du modèle et du moteur
        "(modèle masqué)",                            // MaskedModelLabel : le masque du JOURNAL (§18.2) ; l'écran lit Settings_Power_MaskedModel
        "OpenAI", "Mistral", "Groq", "OpenRouter",    // noms propres des préréglages (§7.18.4.1)
        "Ollama (local)",                             // idem, « local » s'écrit pareil en anglais
        "cmd.exe",                                    // un nom de fichier (`ComSpec ?? "cmd.exe"`)
    };

    /// <summary>Une CLÉ de catalogue, pas une phrase : <c>Mot_Mot</c>, sans espace ni
    /// accent. Même définition que la garde 4 de <c>ServicesLocalisationTests</c>.</summary>
    private static bool IsCatalogKey(string value)
        => Regex.IsMatch(value, @"^[A-Z][A-Za-z0-9]*(_[A-Za-z0-9]+)+$");

    /// <summary>Le texte de la valeur une fois ses trous retirés : ce qui reste est ce que
    /// le code écrit lui-même. Une lettre, ou la typographie française d'une ponctuation
    /// espacée (« : », « ; », « ? », « ! », guillemets « »), en fait un libellé —
    /// <c>$"{a} : {b}"</c> n'a aucune lettre et parlait pourtant français.</summary>
    private static bool LooksLikeText(string value)
    {
        var own = Regex.Replace(value, @"\{[^{}]*\}", "");
        return own.Any(char.IsLetter) || Regex.IsMatch(own, @"[   ][:;?!]|[«»]");
    }

    private static List<string> HardcodedLiterals(string file, string source)
    {
        // Commentaires blanchis ligne à ligne, numéros de ligne conservés.
        var text = string.Join('\n', source.Split('\n')
            .Select(l => l.TrimStart().StartsWith("//", StringComparison.Ordinal) ? "" : l));

        var offenders = new List<string>();
        foreach (var call in InterfaceCalls)
        {
            foreach (Match m in Regex.Matches(text, call))
            {
                var value = m.Groups["v"].Value;
                if (!LooksLikeText(value)) continue;
                if (IsCatalogKey(value)) continue;
                if (Allowlist.Contains(Regex.Replace(value, @"\{[^{}]*\}", "").Trim(), StringComparer.Ordinal)) continue;
                var line = text.Take(m.Index).Count(c => c == '\n') + 1;
                offenders.Add($"{file}:{line} → « {value} »");
            }
        }

        return offenders;
    }

    [Fact]
    public void Aucun_litteral_visible_dans_les_appels_recenses()
    {
        var offenders = DisplayFiles.SelectMany(f => HardcodedLiterals(f, ReadTool(f))).ToList();
        Assert.True(offenders.Count == 0, "littéraux visibles restés en dur : " + string.Join(" | ", offenders));
    }

    /// <summary>
    /// La garde n° 5 ne vaut que si elle ATTRAPE : chaque ligne ci-dessous est un libellé
    /// d'avant l'Annexe D 206, réintroduit sous la forme exacte où il vivait. Sans ce
    /// contre-test, un motif mal écrit rendrait le même vert sur un fichier sain et sur un
    /// fichier pourri.
    /// </summary>
    [Theory]
    [InlineData("            return AgentRunResult.Fail(AgentStatus.TimedOut, \"L'agent n'a pas répondu dans le délai imparti.\");")]
    [InlineData("                                      status == AgentStatus.Unreadable\n                                          ? \"Réponse inattendue de l'agent.\"")]
    [InlineData("        BlockOrigin.Invocation =>\n            \"Un outil inattendu a été appelé.\",")]
    [InlineData("        McpServerState.Failed => \"Échec de connexion\",")]
    [InlineData("            System.Windows.Automation.AutomationProperties.SetName(\n                segment, $\"{ActionService.ShortName(tool.Name)} : {label}\");")]
    [InlineData("    internal const string CompatPresetCustomLabel = \"Personnalisé\";")]
    [InlineData("        (\"claude-opus-5\",   \"Claude Opus 5 — le plus capable\"),")]
    [InlineData("        (\"custom\", \"Personnalisé\", \"https://example.invalid/v1\"),")]
    [InlineData("                ActionsStatus.Text = message ?? \"Découverte impossible.\";")]
    [InlineData("                ToolTip = \"Cliquer pour retirer ce terme\",")]
    public void La_garde_attrape_un_litteral_reintroduit(string forgedLine)
        => Assert.NotEmpty(HardcodedLiterals("contrefaçon.cs", forgedLine));

    /// <summary>Le pendant : une clé rendue par une fonction pure, une interpolation sans
    /// texte propre et une entrée de la liste blanche ne sont pas des libellés.</summary>
    [Theory]
    [InlineData("        McpServerState.Failed => \"Agent_ServerState_Failed\",")]
    [InlineData("        (\"claude-opus-5\",   \"Settings_Model_Opus5\"),")]
    [InlineData("        AiPowerValue.Text = $\"{level}/{AiPower.MaxLevel}\";")]
    [InlineData("        AutoCorrectTimeoutText.Text = $\"{next} s\";")]
    public void La_garde_ne_confond_pas_une_cle_avec_un_libelle(string line)
        => Assert.Empty(HardcodedLiterals("clés.cs", line));

    private static string ReadTool(string relative)
        => File.ReadAllText(Path.Combine(RepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>
    /// La racine du dépôt, trouvée en remontant jusqu'au csproj de production. Si elle ne
    /// l'est pas, le test ÉCHOUE — il ne passe jamais par défaut.
    /// </summary>
    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "VoxLocal.csproj")))
            folder = folder.Parent;

        Assert.True(folder is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return folder!.FullName;
    }
}
