// SettingsWindowLocalisationTests.cs — la migration des libellés de la fenêtre des
// Paramètres (§18, lot [L2a] du plan 31).
//
// Le contrat de la tâche est une NON-RÉGRESSION : la migration DÉPLACE les libellés,
// elle n'en réécrit aucun. La table de référence ci-dessous porte le texte exact que
// l'écran affichait AVANT la migration (relevé dans `UI/SettingsWindow.xaml` au commit
// 12e54f7). Elle ne se régénère jamais depuis le catalogue — ce serait une tautologie :
// c'est le témoin d'avant, et un libellé « amélioré » au passage doit la faire échouer.
//
// Trois gardes, chacune discriminante d'un accident distinct :
//   1. le catalogue neutre rend, clé par clé, le français d'avant (une clé absente du
//      .resx rendrait la CLÉ, contrat de `Loc.T` — donc l'écran afficherait
//      « Param_… » et personne ne le verrait sans cette garde) ;
//   2. chaque clé de la table est réellement POSÉE dans le XAML, et le XAML ne
//      référence aucune clé absente de la table (migration partielle, faute de frappe) ;
//   3. plus aucun attribut visible du fichier ne porte un littéral, hors la liste
//      blanche NOMMÉE ici (symboles typographiques et format de clé API).
//
// La garde générale à tous les `UI/*.xaml` est le lot [L2b] ; celle-ci est bornée au
// seul fichier que cette tâche migre.

using System.IO;
using System.Text.RegularExpressions;
using VoxLocal.Resources;
using Xunit;

namespace VoxLocal.Tests;

public class SettingsWindowLocalisationTests
{
    /// <summary>La culture neutre du catalogue, c'est-à-dire le français (§18.1).</summary>
    private static readonly System.Globalization.CultureInfo Neutral =
        System.Globalization.CultureInfo.InvariantCulture;

    /// <summary>
    /// Les valeurs laissées EN DUR dans le XAML, et la raison de chacune : ce ne sont
    /// pas des libellés mais des signes — ils sont les mêmes dans toutes les langues,
    /// les traduire n'aurait aucun sens et les migrer coûterait une clé par symbole.
    /// La liste est NOMMÉE, jamais inférée : c'est elle qui empêche qu'un vrai libellé
    /// se glisse dans l'exception.
    /// </summary>
    private static readonly string[] AllowedSymbols =
    {
        "→",         // la flèche entre les deux colonnes des remplacements
        "✕",         // la croix de suppression d'une ligne
        "−",         // le moins des compteurs (le plus « + » n'a aucune lettre)
        "sk-ant-…",  // le format d'une clé Anthropic, pas une phrase
    };

    // Table de référence — clé du catalogue, puis le français d'AVANT la migration.
    private static readonly (string Key, string French)[] Reference =
    {
        ("Param_Titre", "Vox2AI — Paramètres"),
        ("Param_Onglet_General", "Général"),
        ("Param_General_Raccourci_Titre", "Raccourci d'activation"),
        ("Param_General_Raccourci_Aide", "Cliquez dans le champ puis appuyez sur la combinaison voulue."),
        ("Param_General_Raccourci_Portee", "Actif dans toutes les applications."),
        ("Param_General_DemarrageWindows", "Démarrer avec Windows"),
        ("Param_General_Sons", "Sons de début et de fin de dictée"),
        ("Param_General_VerifierMaj", "Vérifier les mises à jour au démarrage"),
        ("Param_General_Peripherique_Titre", "Périphérique d'entrée"),
        ("Param_General_Peripherique_Actualiser", "Actualiser"),
        ("Param_General_TestMicro_Titre", "Tester le micro"),
        ("Param_General_TestMicro_Bouton", "Tester (5 s)"),
        ("Param_Onglet_Transcription", "Transcription"),
        ("Param_Transcription_SilenceSegment_Titre", "Durée de silence avant fin de segment"),
        ("Param_Transcription_SilenceSegment_Aide", "Une pause de cette durée termine une phrase, sans arrêter la dictée."),
        ("Param_Transcription_ArretAuto", "Arrêt automatique après silence (mains libres)"),
        ("Param_Transcription_SilenceArret_Titre", "Durée de silence avant arrêt automatique"),
        ("Param_Transcription_SilenceArret_Aide", "Restez silencieux aussi longtemps et la dictée se termine toute seule. Le raccourci reste utilisable pour terminer immédiatement."),
        ("Param_Transcription_DicteeContinue", "Dictée continue"),
        ("Param_Transcription_DicteeContinue_Aide", "Armée, Vox2AI écrit chaque phrase dès que vous marquez une pause, puis se remet à écouter — dans la fenêtre active au moment où vous parlez, avec un son au début et à la fin de chaque phrase. Le même raccourci, celui de la dictée, celui de la retouche ou Échap arrêtent l'écoute. La durée de silence ci-dessus délimite les phrases, même si l'arrêt automatique est décoché. Le micro reste ouvert tant que l'écoute est armée. Décoché, le raccourci n'est pas enregistré du tout : la combinaison reste libre pour vos autres applications."),
        ("Param_Transcription_IntervalleApercus_Titre", "Intervalle des aperçus"),
        ("Param_Transcription_IntervalleApercus_Aide", "Fréquence de rafraîchissement du texte provisoire pendant que vous parlez."),
        ("Param_Transcription_Threads_Titre", "Threads du décodage final"),
        ("Param_Transcription_Threads_Aide", "Prend effet au prochain démarrage de l'application."),
        ("Param_Transcription_AfficherApercus", "Afficher le texte provisoire pendant la dictée"),
        ("Param_Transcription_MemoireReduite_Titre", "Mode mémoire réduite"),
        ("Param_Transcription_MemoireReduite_Aide", "Une seule instance du moteur, pas d'aperçus. Prend effet au prochain démarrage."),
        ("Param_Onglet_Vocabulaire", "Vocabulaire"),
        ("Param_Vocabulaire_Mode_Titre", "Mode de post-traitement par défaut"),
        ("Param_Vocabulaire_Mode_Prompt", "Prompt — prose et agents"),
        ("Param_Vocabulaire_Mode_Litteral", "Littéral — code"),
        ("Param_Vocabulaire_Mode_Aide", "En mode Littéral, seules les corrections exactes ci-dessous s'appliquent : ni correction approximative, ni retrait d'hésitations (utile pour dicter des identifiants comme useState ou git)."),
        ("Param_Vocabulaire_Hesitations_Titre", "Retirer les hésitations (« euh », « heu », « hum »)"),
        ("Param_Vocabulaire_Hesitations_Aide", "Mode Prompt uniquement. Retire les « euh » isolés, jamais « euphorie » ni « heureux »."),
        ("Param_Vocabulaire_Termes_Titre", "Mots et noms propres"),
        ("Param_Vocabulaire_Termes_Aide", "Forme canonique d'un mot technique. En mode Prompt, un mot proche (≥ 4 lettres) est corrigé vers cette forme (« rebaze » → « rebase »). Seuils volontairement stricts : jamais un mot français correct. Évitez les termes proches d'un mot français (await ≈ avait, code ≈ coder)."),
        ("Param_Vocabulaire_Termes_Ajouter", "Ajouter"),
        ("Param_Vocabulaire_Termes_Invite", "Ajouter un terme…"),
        ("Param_Vocabulaire_Termes_Vide", "Aucun terme technique. La correction approximative est inactive."),
        ("Param_Vocabulaire_Remplacements_Titre", "Remplacements automatiques"),
        ("Param_Vocabulaire_Remplacements_Aide", "Appliqués au texte final, juste avant l'insertion — typiquement les mots anglais francisés de travers (« marge » → « merge ») ou vos noms propres. Mots entiers, sans distinction de casse. Actifs dans les deux modes."),
        ("Param_Vocabulaire_Remplacements_InviteSource", "Ce que le modèle écrit (ex. : marge)"),
        ("Param_Vocabulaire_Remplacements_InviteCible", "Ce que vous vouliez dire (ex. : merge)"),
        ("Param_Vocabulaire_Remplacements_Ajouter", "Ajouter"),
        ("Param_Vocabulaire_Remplacements_EnteteDicte", "DICTÉ"),
        ("Param_Vocabulaire_Remplacements_EnteteInsere", "INSÉRÉ"),
        ("Param_Vocabulaire_Remplacements_Supprimer_Infobulle", "Supprimer cette correction"),
        ("Param_Vocabulaire_Remplacements_Vide", "Aucune correction pour l'instant."),
        ("Param_Onglet_Apparence", "Apparence"),
        ("Param_Apparence_Theme_Titre", "Thème"),
        ("Param_Apparence_Theme_Systeme", "Système"),
        ("Param_Apparence_Theme_Clair", "Clair"),
        ("Param_Apparence_Theme_Sombre", "Sombre"),
        ("Param_Apparence_Theme_Aide", "Ne concerne que les fenêtres de Vox2AI."),
        ("Param_Apparence_Verre_Titre", "Effets de verre"),
        ("Param_Apparence_Verre_Auto", "Automatique — suivre les réglages de Windows"),
        ("Param_Apparence_Verre_Toujours", "Toujours activés — malgré les réglages de Windows"),
        ("Param_Apparence_Verre_Desactives", "Désactivés — surfaces opaques"),
        ("Param_Apparence_Aura_Titre", "Aura d'énergie"),
        ("Param_Apparence_Aura_Case", "Halo coloré autour du badge et des bulles"),
        ("Param_Apparence_Aura_Aide", "Le halo respire au rythme de votre voix pendant la dictée, puis passe au cycle complet pendant le décodage. Il s'éteint dès que Vox2AI ne fait rien — aucune animation au repos."),
        ("Param_Apparence_Apercu_Ecoute", "À l'écoute…"),
        ("Param_Apparence_Badge_Afficher", "Afficher le badge pendant la dictée"),
        ("Param_Apparence_Badge_Reinitialiser", "Réinitialiser la position du badge"),
        ("Param_Apparence_Badge_Aide", "Le badge revient en haut au centre."),
        ("Param_Apparence_Opacite_Titre", "Opacité du matériau"),
        ("Param_Apparence_Opacite_Aide", "S'applique au badge et aux bulles de notes. Plus la valeur est basse, plus le verre laisse voir ce qu'il y a derrière ; à 100 % la surface devient dépolie et opaque."),
        ("Param_Apparence_TailleTexte_Titre", "Taille du texte"),
        ("Param_Apparence_TailleTexte_Petite", "Petite"),
        ("Param_Apparence_TailleTexte_Normale", "Normale"),
        ("Param_Apparence_TailleTexte_Grande", "Grande"),
        ("Param_Apparence_Bulles_Titre", "Bulles de notes"),
        ("Param_Apparence_Bulles_Afficher", "Afficher une bulle quand aucun champ de saisie n'a le focus"),
        ("Param_Apparence_Bulles_Afficher_Aide", "Le texte reste à l'écran : glissez-le dans un champ, ou cliquez « Insérer » pour le coller dans la fenêtre active."),
        ("Param_Apparence_Bulles_Fermer", "Fermer la bulle après insertion ou dépôt"),
        ("Param_Apparence_Bulles_Fermer_Aide", "Sinon elle reste jusqu'à ce que vous la fermiez."),
        ("Param_Apparence_Bulles_Nombre_Titre", "Nombre maximum de bulles affichées"),
        ("Param_Apparence_ContrasteEleve_Aide", "Le contraste élevé de Windows rend toujours les surfaces opaques, quels que soient les réglages ci-dessus."),
        ("Param_Onglet_Ia", "IA"),
        ("Param_Ia_Prestataire_Titre", "Prestataire"),
        ("Param_Ia_Prestataire_Aide", "Qui traite vos retouches. Claude (Anthropic) par défaut. « Compatible OpenAI » parle à tout service exposant /chat/completions — OpenAI, Mistral, Groq, OpenRouter, ou un Ollama installé sur cette machine. Chaque prestataire a sa PROPRE clé : passer de l'un à l'autre n'efface ni ne dévoile celle de l'autre."),
        ("Param_Ia_Prereglage_Titre", "Préréglage"),
        ("Param_Ia_Prereglage_Aide", "Un préréglage remplit la base URL et pré-remplit les modèles ; il ne reste qu'à coller la clé plus bas. Choisissez « Personnalisé » pour saisir l'adresse d'un service qui n'est pas dans la liste."),
        ("Param_Ia_BaseUrl_Titre", "Base URL"),
        ("Param_Ia_Avance_Bascule", "Avancé : modèles ▸"),
        ("Param_Ia_Modele_Titre", "Modèle"),
        ("Param_Ia_Modele_Aide", "Pré-rempli d'après le préréglage (vérifié sur la documentation du fournisseur). Sur OpenAI, c'est l'échelle de puissance ci-dessous — ou Ctrl + Alt + molette — qui le choisit. Ne le modifiez que si votre fournisseur nomme ses modèles autrement. Jamais une clé ici : la clé va dans le champ « Clé API » plus bas."),
        ("Param_Ia_ModeleRapide_Titre", "Modèle rapide (facultatif)"),
        ("Param_Ia_ModeleRapide_Aide", "Le modèle de la correction automatique des dictées, qui tourne à chaque phrase : un modèle plus petit y gagne en latence et en facture. Laissé vide, la correction emploie le modèle ci-dessus."),
        ("Param_Ia_Voix_Titre", "Lire la réponse à voix haute"),
        ("Param_Ia_Voix_Aide", "Quand vous posez une question sans rien avoir sélectionné, la réponse est LUE à voix haute en plus de s'afficher dans la bulle. Le texte de la réponse repart chez OpenAI pour y être synthétisé — même clé, même compte, aucun nouveau destinataire ; votre voix, elle, ne sort toujours jamais de cette machine. La lecture s'arrête net dès que vous rouvrez le micro, et rien n'est jamais lu d'une retouche, d'une correction ou d'une dictée."),
        ("Param_Ia_Retouche_Titre", "Retouche d'une note par Claude"),
        ("Param_Ia_Retouche_Aide", "La transcription reste 100 % hors ligne, comme toujours. Cette fonctionnalité est la seule exception : quand vous demandez une retouche depuis une bulle de note, le texte de la bulle et l'instruction que vous dictez sont envoyés à Anthropic pour être traités. Rien d'autre ne sort jamais, et rien ne part tant que vous ne cliquez pas sur le bouton IA d'une bulle."),
        ("Param_Ia_Retouche_Activer", "Activer la retouche IA"),
        ("Param_Ia_Retouche_Activer_Aide", "Désactivé, le bouton IA n'apparaît pas dans les bulles et aucune requête n'est possible."),
        ("Param_Ia_Cle_Titre", "Clé API Anthropic"),
        ("Param_Ia_Cle_Aide", "À créer sur console.anthropic.com. Les appels sont facturés sur VOTRE compte Anthropic, pas sur Vox2AI. La clé est chiffrée sur ce poste, pour votre compte Windows uniquement : elle ne sera pas lisible depuis une autre session ni après restauration sur une autre machine."),
        ("Param_Ia_Cle_Enregistrer", "Enregistrer"),
        ("Param_Ia_Cle_Tester", "Tester la clé"),
        ("Param_Ia_Cle_Effacer", "Effacer la clé"),
        ("Param_Ia_Puissance_Titre", "Puissance de l'IA"),
        ("Param_Ia_Puissance_Aide", "Cinq crans, du plus rapide au plus soigné : Haiku 4.5 (corrections mécaniques uniquement, aucune réécriture) · Sonnet 5 en effort faible, puis moyen — c'est le réglage par défaut et le meilleur compromis · Opus 5 en effort moyen, puis élevé, le plus capable sur une reformulation ou une traduction, mais aussi le plus lent et le plus cher. Une retouche de phrase coûte une fraction de centime aux crans bas ; monter la puissance monte la facture et l'attente."),
        ("Param_Ia_Puissance_Portee", "Ce cran vaut pour les trois usages ci-dessous — le bouton IA d'une bulle, la retouche de la sélection au raccourci, et le test de la clé. Il ne vaut PAS pour la correction automatique des dictées, qui garde son propre modèle plus bas."),
        ("Param_Ia_Molette_Titre", "Régler la puissance à Ctrl + Alt + molette, partout"),
        ("Param_Ia_Molette_Aide", "Tournez la molette en tenant Ctrl + Alt dans n'importe quelle application : une petite bulle affiche le cran atteint puis disparaît. Ctrl + Alt plutôt que Ctrl seul parce que Ctrl + molette est le zoom dans la plupart des logiciels — cette combinaison-ci n'est presque jamais utilisée, mais tant que le réglage est actif Vox2AI se la réserve. Décoché, le geste ne vaut plus qu'au survol d'une bulle de note ou du badge."),
        // Ajoutés après la migration (audit des Paramètres, constat C-2) : le texte d'origine.
        ("Param_Ia_Retouche_Delai_Titre", "Abandonner la retouche au bout de"),
        ("Param_Ia_Retouche_Delai_Aide", "Passé ce délai — ou sans connexion, ou en cas d'erreur — la demande est abandonnée et rien n'est remplacé ni inséré, sans perte. Vaut pour toutes les demandes que vous adressez à l'IA, jamais pour la correction automatique, qui a son propre délai plus bas. Les crans de puissance élevés pensent plus longtemps : montez-le si vos retouches sont coupées."),
        ("Param_Ia_Retouche_ModeEmploi", "Comment s'en servir : dictez sans champ de saisie actif pour obtenir une bulle de note, puis cliquez son bouton IA et dites ce qu'il faut changer (« corrige les fautes », « mets ça au passé », « traduis en anglais »). Le texte de la bulle est remplacé, et un bouton permet d'annuler la retouche."),
        ("Param_Ia_Selection_Titre", "Retoucher la sélection au raccourci"),
        ("Param_Ia_Selection_Aide", "Sélectionnez du texte dans n'importe quelle application, pressez ce raccourci, puis dites ce qu'il faut en faire (« traduis en anglais », « mets ça au passé ») : la sélection est remplacée par sa version retouchée. Le texte sélectionné et votre instruction partent chez Anthropic, exactement comme pour la retouche d'une bulle."),
        ("Param_Ia_Selection_Activer", "Activer la retouche de la sélection"),
        ("Param_Ia_Selection_Activer_Aide", "Décoché, le raccourci n'est pas enregistré du tout : la combinaison reste libre pour vos autres applications."),
        ("Param_Ia_Selection_Longueur_Titre", "Longueur maximale de la sélection"),
        ("Param_Ia_Selection_Longueur_Aide", "Au-delà, la retouche est refusée avec un message plutôt que tronquée : remplacer un courriel par sa moitié retouchée serait pire que ne rien faire. Ce raccourci ne fonctionne pas dans un terminal — Ctrl+C y interrompt le programme en cours, Vox2AI refuse donc d'y capturer la sélection."),
        ("Param_Ia_Question_Titre", "Sans sélection, poser une question à l'IA"),
        ("Param_Ia_Question_Aide", "Décoché, le même raccourci pressé sans rien avoir sélectionné affiche « Aucun texte sélectionné » et s'arrête là."),
        ("Param_Ia_Question_Aide_Detail", "Coché, le raccourci pressé sans sélection ouvre le micro et envoie votre question chez Anthropic : la réponse arrive dans une bulle, d'où vous l'insérez ou la copiez — elle ne remplace jamais ce que vous étiez en train d'écrire. Décoché par défaut : un appui par mégarde ne doit pas déclencher un envoi."),
        ("Param_Ia_Image_Titre", "Joindre une image du presse-papiers à la question"),
        ("Param_Ia_Image_Attestation", "Mon modèle accepte les images"),
        ("Param_Ia_Image_Attestation_Aide", "Vox2AI ne peut pas le vérifier pour ce prestataire : aucune documentation de fournisseur n'a été confrontée ici. Ne cochez que si vous savez le modèle configuré capable de lire une image — sinon l'appel échouera, et Vox2AI le refera une fois sans l'image. Cette attestation est effacée dès que vous changez de préréglage ou de modèle."),
        ("Param_Ia_Correction_Titre", "Corriger automatiquement chaque dictée"),
        ("Param_Ia_Correction_Aide", "La reconnaissance vocale entend parfois « voit sur » pour « vois-tu », ou se trompe de temps et de pronom. Activé, ce mode fait relire chaque dictée par Claude juste avant qu'elle ne soit insérée : orthographe, homophones, accords, ponctuation et noms propres sont corrigés, sans rien reformuler. C'est la seule fonctionnalité de Vox2AI qui envoie du texte sans que vous ayez rien à cliquer — tant qu'elle est active, TOUT ce que vous dictez part chez Anthropic."),
        ("Param_Ia_Correction_Activer", "Corriger chaque dictée par l'IA"),
        ("Param_Ia_Correction_Modele_Titre", "Modèle de correction"),
        ("Param_Ia_Correction_Modele_Aide", "Réglage distinct de celui de la retouche, et pour une bonne raison : corriger est mécanique, alors qu'une retouche demande du jugement. Ici la latence se paie à chaque dictée — Haiku répond en une à deux secondes pour une fraction de centime, et c'est le défaut."),
        ("Param_Ia_Correction_Delai_Titre", "Abandonner la correction au bout de"),
        ("Param_Ia_Correction_Delai_Aide", "Passé ce délai — ou sans connexion, ou en cas d'erreur — votre texte est inséré tel que le moteur local l'a produit, sans message et sans perte. Ici vous attendez votre texte au curseur : un texte brut tout de suite vaut mieux qu'un texte parfait en retard."),
        ("Param_Onglet_Actions", "Actions"),
        ("Param_Actions_Titre", "Agir dans vos services"),
        ("Param_Actions_Aide", "Jusqu'ici, l'IA de Vox2AI transformait du texte. Ici elle agit : « crée un ticket pour ça » exécute réellement l'opération dans votre service. Vox2AI s'appuie sur Claude Code, déjà installé sur ce poste, et donc sur les connecteurs que vous y avez autorisés — il ne vous demande aucun jeton et n'en conserve aucun. Quatre choses à savoir avant d'activer : ce que le service renvoie transite par Anthropic ; une opération exécutée n'est pas annulable depuis Vox2AI ; ce trafic n'est pas couvert par la rétention zéro ; et un processus Claude Code est lancé sur cette machine, bridé aux seuls outils que vous autorisez ci-dessous. Rien ne s'exécute sans votre confirmation, à chaque fois."),
        ("Param_Actions_Activer", "Activer les actions"),
        ("Param_Actions_Activer_Aide", "Désactivé, aucun bouton « Agir » n'apparaît et aucune requête n'est possible."),
        ("Param_Actions_ClaudeCode_Titre", "Claude Code"),
        ("Param_Actions_ClaudeCode_Detection", "Détection en cours…"),
        ("Param_Actions_ClaudeCode_Actualiser", "Actualiser"),
        ("Param_Actions_Connecteurs_Titre", "Connecteurs"),
        ("Param_Actions_Connecteurs_Aide", "Ce sont les serveurs que voit Claude Code sur ce poste. Ils s'ajoutent et s'authentifient dans Claude Code, pas ici — un connecteur visible sur claude.ai n'est pas forcément visible ici."),
        ("Param_Actions_Connecteurs_Vide", "Aucun connecteur détecté pour l'instant."),
        ("Param_Actions_Outils_Decouvrir", "Découvrir les outils"),
        ("Param_Actions_Outils_ToutRetirer", "Tout retirer"),
        ("Param_Actions_Outils_Titre", "Outils autorisés"),
        ("Param_Actions_Outils_Aide", "Les outils d'un connecteur ne sont pas listés par Claude Code : « Découvrir les outils » les demande une fois, puis la liste est conservée. Un outil laissé sur « Aucun » n'est appelable dans aucun cas. Les outils de lecture servent à comprendre votre demande ; ceux d'écriture ne deviennent proposables qu'ensuite — et un seul, celui que vous confirmez, est réellement autorisé au moment d'agir."),
        ("Param_Onglet_Avance", "Avancé"),
        ("Param_Avance_PressePapiers_Titre", "Préserver le presse-papiers après l'injection"),
        ("Param_Avance_PressePapiers_Aide", "Le contenu texte d'avant la dictée est restauré une fois le collage effectué."),
        ("Param_Avance_DossierModele_Titre", "Dossier du modèle"),
        ("Param_Avance_DossierModele_Ouvrir", "Ouvrir"),
        ("Param_Avance_Historique_Titre", "Historique"),
        ("Param_Avance_Historique_Entrees", "Entrées conservées"),
        ("Param_Avance_Historique_Effacer", "Effacer l'historique"),
        ("Param_Avance_Favoris_Titre", "Favoris"),
        ("Param_Avance_Favoris_DoubleCtrl", "Ouvrir les favoris par un double-appui sur Ctrl"),
        ("Param_Avance_Favoris_Aide", "Deux appuis brefs sur Contrôle affichent vos messages épinglés ; un clic les insère dans la fenêtre précédente. Aucune frappe n'est interceptée — Ctrl continue de fonctionner partout."),
        ("Param_Avance_Modele_Titre", "Modèle de reconnaissance"),
        ("Param_Avance_Modele_Retelecharger", "Retélécharger le modèle…"),
        ("Param_Avance_Modele_Annuler", "Annuler"),
        ("Param_Avance_OuvrirJournaux", "Ouvrir le dossier des journaux"),
        ("Param_EtatEnregistre", "Modifications enregistrées"),

        // Annexe D 202 : les noms accessibles (correction n° 72), relevés au commit 90de920.
        // Ceux qui répétaient un libellé visible réutilisent sa clé, déjà témoin plus haut,
        // sauf celle-ci, jusque-là posée seulement depuis le C# (SettingsWindow.Ai.cs).
        ("Param_Ia_CleTitre_Compat", "Clé API du prestataire"),
        ("A11y_Settings_SegmentSilence", "Durée de silence avant fin de segment, en millisecondes"),
        ("A11y_Settings_AutoStopSilence", "Durée de silence avant arrêt automatique, en millisecondes"),
        ("A11y_Settings_PreviewInterval", "Intervalle des aperçus, en millisecondes"),
        ("A11y_Settings_RemoveHesitations", "Retirer les hésitations"),
        ("A11y_Settings_NewTerm", "Nouveau terme technique"),
        ("A11y_Settings_ReplacementSpoken", "Mot dicté à corriger"),
        ("A11y_Settings_ReplacementInserted", "Mot inséré à la place"),
        ("A11y_Settings_Opacity", "Opacité du matériau, en pourcentage"),
        ("A11y_Settings_Bubbles_Decrease", "Diminuer le nombre de bulles"),
        ("A11y_Settings_Bubbles_Increase", "Augmenter le nombre de bulles"),
        ("A11y_Settings_AiProvider", "Prestataire d'IA"),
        ("A11y_Settings_CompatPreset", "Préréglage du prestataire compatible"),
        ("A11y_Settings_CompatBaseUrl", "Base URL du prestataire compatible"),
        ("A11y_Settings_CompatModelsToggle", "Afficher ou masquer les modèles du prestataire compatible"),
        ("A11y_Settings_CompatModel", "Modèle du prestataire compatible"),
        ("A11y_Settings_CompatFastModel", "Modèle rapide du prestataire compatible"),
        ("A11y_Settings_Power_Decrease", "Diminuer la puissance de l'IA"),
        ("A11y_Settings_Power_Increase", "Augmenter la puissance de l'IA"),
        ("A11y_Settings_PowerWheel", "Régler la puissance à Ctrl + Alt + molette partout"),
        ("A11y_Settings_RewriteTimeout_Decrease", "Diminuer le délai de la retouche"),
        ("A11y_Settings_RewriteTimeout_Increase", "Augmenter le délai de la retouche"),
        ("A11y_Settings_SelectionHotkey", "Raccourci de retouche de la sélection"),
        ("A11y_Settings_SelectionLength_Decrease", "Diminuer la longueur maximale de la sélection"),
        ("A11y_Settings_SelectionLength_Increase", "Augmenter la longueur maximale de la sélection"),
        ("A11y_Settings_CorrectionTimeout_Decrease", "Diminuer le délai de correction"),
        ("A11y_Settings_CorrectionTimeout_Increase", "Augmenter le délai de correction"),
        ("A11y_Settings_History_Decrease", "Diminuer le nombre d'entrées d'historique"),
        ("A11y_Settings_History_Increase", "Augmenter le nombre d'entrées d'historique"),

        // Annexe D 206 : la liste des termes, la croix d'une correction et la liste des
        // corrections réutilisent les clés de leur libellé visible, déjà témoins plus haut.
        // L'info-bulle d'un jeton vivait en dur dans UI/Glass/Theme.xaml (commit e0a5a20) ;
        // la barre de progression n'avait AUCUN nom — son français est donc neuf.
        ("Settings_TechTerm_RemoveTooltip", "Cliquer pour retirer ce terme"),
        ("A11y_Settings_ModelDownloadProgress", "Progression du téléchargement du modèle"),
    };

    // ------------------------------------------------------------------ le catalogue

    [Fact]
    public void Chaque_libelle_rendu_en_francais_est_celui_d_avant_la_migration()
    {
        var gaps = new List<string>();

        foreach (var (key, french) in Reference)
        {
            var rendered = Loc.TIn(key, Neutral);
            if (!string.Equals(rendered, french, StringComparison.Ordinal))
                gaps.Add($"{key} : rendu « {rendered} » au lieu de « {french} »");
        }

        Assert.True(gaps.Count == 0, string.Join(" | ", gaps));
    }

    [Fact]
    public void La_table_de_reference_n_a_ni_doublon_de_cle_ni_libelle_vide()
    {
        Assert.Equal(Reference.Length, Reference.Select(r => r.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(Reference, r => string.IsNullOrWhiteSpace(r.French));
    }

    // ------------------------------------------------------------------------ le XAML

    [Fact]
    public void Chaque_cle_migree_est_reellement_posee_dans_le_xaml_des_parametres()
    {
        var xaml = WithoutComments(ReadSettingsXaml());

        var placed = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(xaml, @"\{loc:T ([A-Za-z0-9_]+)\}"))
            placed.Add(m.Groups[1].Value);

        var expected = new HashSet<string>(Reference.Select(r => r.Key), StringComparer.Ordinal);

        var missing = expected.Except(placed, StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToList();
        var unknown = placed.Except(expected, StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToList();

        Assert.True(missing.Count == 0, "clés jamais posées dans le XAML : " + string.Join(", ", missing));
        Assert.True(unknown.Count == 0, "clés posées mais absentes de la table : " + string.Join(", ", unknown));
    }

    [Fact]
    public void Aucun_litteral_visible_ne_subsiste_dans_le_xaml_des_parametres()
    {
        var xaml = WithoutComments(ReadSettingsXaml());
        var remaining = new List<string>();

        // AutomationProperties.Name : un lecteur d'écran le prononce (§18.5, Annexe D 202).
        foreach (Match m in Regex.Matches(xaml, @"\b(Text|Content|Header|ToolTip|Title|AutomationProperties\.Name)=""([^""]*)"""))
        {
            var value = m.Groups[2].Value;

            // Une liaison ou une extension de balisage n'est pas un littéral.
            if (value.StartsWith('{')) continue;
            // Une valeur sans la moindre lettre est un nombre ou un signe : rien à traduire.
            if (!value.Any(char.IsLetter)) continue;
            if (AllowedSymbols.Contains(value, StringComparer.Ordinal)) continue;

            remaining.Add($"{m.Groups[1].Value}=\"{value}\"");
        }

        Assert.True(remaining.Count == 0, "littéraux visibles restés en dur : " + string.Join(" | ", remaining));
    }

    /// <summary>
    /// Annexe D 206 — le thème est fusionné au démarrage, AVANT <c>Loc.Apply</c> (§18.3) :
    /// un texte posé par un <c>Setter</c> y resterait en dur, et même un <c>{loc:T}</c> y
    /// serait résolu trop tôt. L'info-bulle du jeton de vocabulaire vivait là, en français
    /// sous une interface anglaise ; aucun balayage ne la voyait, `UI/Glass/` étant hors
    /// du garde des `UI/*.xaml`.
    /// </summary>
    [Fact]
    public void Aucun_setter_du_theme_ne_pose_un_texte_visible()
    {
        var theme = WithoutComments(File.ReadAllText(Path.Combine(
            Path.GetDirectoryName(SettingsXamlPath())!, "Glass", "Theme.xaml")));

        var found = Regex.Matches(theme,
                @"<Setter\s+Property=""(ToolTip|Content|Text|Header|Title|AutomationProperties\.Name)""\s+Value=""([^""]*)""")
            .Where(m => m.Groups[2].Value.Any(char.IsLetter))
            .Select(m => $"{m.Groups[1].Value}=\"{m.Groups[2].Value}\"")
            .ToList();

        Assert.True(found.Count == 0, "texte visible posé par le thème : " + string.Join(" | ", found));
    }

    // ---------------------------------------------------------------------- outillage

    /// <summary>
    /// Le XAML source, lu depuis le dépôt : la migration se prouve sur le FICHIER,
    /// pas sur une copie compilée en BAML où les valeurs sont déjà résolues. La racine
    /// est trouvée en remontant jusqu'au csproj de production ; si elle ne l'est pas,
    /// le test ÉCHOUE — il ne passe jamais par défaut (un test vert faute de fichier
    /// serait pire que pas de test du tout).
    /// </summary>
    private static string ReadSettingsXaml() => File.ReadAllText(SettingsXamlPath());

    private static string SettingsXamlPath()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "VoxLocal.csproj")))
            folder = folder.Parent;

        Assert.True(folder is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);

        var path = Path.Combine(folder!.FullName, "UI", "SettingsWindow.xaml");
        Assert.True(File.Exists(path), "fichier introuvable : " + path);
        return path;
    }

    /// <summary>Les commentaires XML retirés : ils citent des libellés et des attributs
    /// sans rien afficher à l'écran — les balayer donnerait des faux positifs.</summary>
    private static string WithoutComments(string xaml)
        => Regex.Replace(xaml, "<!--.*?-->", "", RegexOptions.Singleline);
}
