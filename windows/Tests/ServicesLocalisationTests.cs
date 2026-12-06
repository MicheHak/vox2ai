// ServicesLocalisationTests.cs — la migration des messages RENDUS À L'UTILISATEUR par
// `Services/` et `Core/` (§18, lot [L3c] du plan 31).
//
// Neuf fichiers y passent : `Services/ModelDownloader.cs` (les causes du §3.4 et les
// trois étapes de progression), `Services/AnthropicApiProvider.cs`,
// `Services/OpenAiCompatProvider.cs` (§7.12.4, §7.18.5), `Services/ActionService.cs`
// (§7.14.5, §7.14.9), `Core/TranscriptionSession.cs`, `Core/SelectionCapture.cs`,
// `Core/TextInjector.cs`, `Core/ClipboardImage.cs` et `Core/DictationBroker.cs`.
//
// Le contrat est celui des lots [L2a], [L3a] et [L3b] : la migration DÉPLACE les
// libellés, elle n'en réécrit aucun. Et elle ne touche PAS à ce que le §18.2 gèle en
// français — les journaux, les raisons de transition d'état, les messages d'exception
// (diagnostic) et les PROMPTS envoyés au modèle, qui ne sont pas de l'interface.
//
// La table de référence porte le texte exact que l'utilisateur lisait AVANT la
// migration (relevé dans les neuf fichiers au commit 30dfd22). Elle ne se régénère
// jamais depuis le catalogue : ce serait une tautologie. C'est un témoin gelé — un
// libellé « amélioré » au passage doit le faire échouer.
//
// Cinq gardes, chacune discriminante d'un accident distinct :
//   1. le catalogue neutre rend, clé par clé, le français d'avant (une clé absente du
//      .resx rendrait la CLÉ, contrat de `Loc.T` — l'utilisateur lirait « Ia_… ») ;
//   2. chaque clé de la table est réellement posée dans le code, et le code ne référence
//      aucune clé absente de la table (migration partielle, faute de frappe) ;
//   3. aucun appel de journalisation ne passe par le catalogue (§18.2 point 1) ;
//   4. plus aucun littéral en dur dans les appels d'interface RECENSÉS de ces neuf
//      fichiers : c'est la garde (b) du §18.5, portée au périmètre du lot. Elle balaie
//      le texte ENTIER, pas ligne à ligne : ici la valeur est le plus souvent seule sur
//      sa ligne, l'appel ouvert sur la précédente (`new InjectionReport(X,\n "…")`) ;
//   5. `ModelDownloader.Describe` rend, pour CHAQUE cause du §3.4, le texte d'avant.
//
// C'est la garde 4 qui a trouvé le seul libellé que le relevé à la main avait manqué :
// « Impossible d'ouvrir le micro. » ne porte aucun accent, et le balayage d'inventaire
// cherchait des accents.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using VoxLocal.Core;
using VoxLocal.Resources;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class ServicesLocalisationTests
{
    /// <summary>La culture neutre du catalogue, c'est-à-dire le français (§18.1).</summary>
    private static readonly CultureInfo Neutral = CultureInfo.InvariantCulture;

    /// <summary>Les neuf fichiers que le lot [L3c] migre, chemins relatifs à la racine.</summary>
    private static readonly string[] Files =
    {
        "Services/ModelDownloader.cs",
        "Services/AnthropicApiProvider.cs",
        "Services/OpenAiCompatProvider.cs",
        "Services/ActionService.cs",
        "Core/TranscriptionSession.cs",
        "Core/SelectionCapture.cs",
        "Core/TextInjector.cs",
        "Core/ClipboardImage.cs",
        // Le contrat `IDictationSession` porte le défaut de `Cancel` / `CancelSession` :
        // tant qu'il valait « Dictée annulée », le libellé repartait du CONTRAT, pas de
        // l'implémentation, et la migration de `TranscriptionSession` ne servait à rien
        // pour tout ce que le courtier MCP annule.
        "Core/DictationBroker.cs",

        // Révision du 14/09/2026 (constat A03) : trois fichiers de plus. Ils portaient des
        // phrases VISIBLES restées en français sous une interface anglaise — le message de
        // conflit de raccourci, la notice de micro introuvable, l'invite du champ de
        // capture. Ils ne sont pas entrés dans la liste au lot [L3c] parce qu'aucun d'eux
        // n'a l'air d'un fichier d'interface : ils sont dans `Core/` et dans un contrôle.
        "Core/HotkeyManager.cs",
        "Core/AudioDeviceManager.cs",
        "UI/Controls/HotkeyRecorder.cs",

        // Révision du 06/12/2026 (Annexe D 204) : l'état des mises à jour et l'accusé
        // d'enregistrement des Paramètres, écrits en français DANS le code — la même
        // raison qu'A03 : ni l'un ni l'autre n'a l'air d'un fichier d'interface.
        "Services/UpdateFeed.cs",
        "Services/Persistence.cs",

        // Révision du 06/12/2026 (Annexe D 207) : le moteur. Son message d'échec de
        // chargement s'affiche en notification, dans les Paramètres et au parcours — et il
        // était AUSSI la ligne du journal, donc français par construction.
        "Core/SpeechEngine.cs",
    };

    // Table témoin — clé du catalogue, puis le français d'AVANT la migration.
    private static readonly (string Key, string French)[] Reference =
    {
        ("Actions_DecouverteIllisible",
            @"Réponse inattendue — impossible de lister les outils."),
        ("Actions_Divergence_Format",
            @"Attention : l'agent n'a pas envoyé ce que vous aviez confirmé pour : {0}."),
        ("Actions_EcritureIndisponible_Format",
            @"« {0} » modifierait des données chez un service tiers, et c'est désormais indisponible : Vox2AI ne peut pas garantir que l'opération exécutée serait exactement celle que vous auriez confirmée. La lecture reste entière."),
        ("Actions_EffetAcquis",
            @"L'action a bien été exécutée ; l'agent s'est terminé anormalement ensuite — ne la relancez pas."),
        ("Actions_ExecuteeSansCompteRendu",
            @"L'action a été exécutée ; l'agent n'en a rendu aucun compte rendu."),
        ("Actions_IssueIndeterminee_Appel_Format",
            @"Issue indéterminée : « {0} » a été appelé, mais son résultat n'a pas été reçu. Vérifiez avant de recommencer."),
        ("Actions_IssueIndeterminee_Lancement_Format",
            @"Issue indéterminée : l'agent a été lancé et n'a pas rendu son verdict{0}. Vérifiez avant de recommencer."),
        ("Actions_IssueIndeterminee_Outil",
            @"Issue indéterminée : l'outil a été appelé, mais son résultat n'a pas été reçu. Vérifiez avant de recommencer."),
        ("Actions_NonExecutee",
            @"L'action n'a PAS été exécutée."),
        ("Actions_NonExecutee_Erreur_Format",
            @"L'action n'a PAS été exécutée : « {0} » a rendu une erreur."),
        ("Actions_NonExecutee_JamaisAppele_Format",
            @"L'action n'a PAS été exécutée : l'agent n'a jamais appelé « {0} »."),
        ("Actions_OutilInexistant",
            @"L'agent a nommé un outil qui n'existe pas. Relancez une découverte des outils dans les paramètres."),
        ("Actions_OutilNonAutorise_Format",
            @"Cette action utiliserait « {0} », que vous n'avez pas autorisé."),
        ("Actions_ReponseInattendue",
            @"Réponse inattendue de l'agent."),
        ("Actions_RienAExecuter",
            @"Rien à exécuter."),
        ("Dictee_Annulee",
            @"Dictée annulée"),
        ("Dictee_AucunMicro",
            @"Aucun micro détecté."),
        ("Dictee_AucuneParole",
            @"Aucune parole détectée"),
        ("Dictee_CorrectionImpossible",
            @"Correction IA impossible — vérifiez la clé API."),
        ("Dictee_EtatIncompatible_Format",
            @"État courant incompatible ({0})."),
        ("Dictee_MicroDeconnecte",
            @"Micro déconnecté — transcription de l'audio capturé"),
        ("Dictee_MicroImpossible",
            @"Impossible d'ouvrir le micro."),
        ("Dictee_MoteurNonCharge",
            @"Le moteur de reconnaissance n'est pas encore chargé."),
        ("Dictee_MoteurOccupe",
            @"Le moteur termine la dictée précédente."),
        ("Dictee_SessionEnCours",
            @"Une session est déjà en cours."),
        ("Dictee_TexteCopieSansCible",
            @"Texte copié dans le presse-papiers (aucune fenêtre cible)."),
        ("Dictee_TranscriptionPartielle",
            @"Transcription partielle : un décodage n'est pas revenu à temps."),
        ("Dictee_TropLongue",
            @"Dictée trop longue"),
        ("Ia_AucuneCle",
            @"Aucune clé API — renseignez-la dans Paramètres → IA."),
        ("Ia_AucuneInstruction",
            @"Aucune instruction n'a été comprise."),
        ("Ia_AucuneQuestion",
            @"Aucune question n'a été comprise."),
        ("Ia_CleRefusee",
            @"Clé API refusée — vérifiez-la dans Paramètres → IA."),
        ("Ia_CleSansAcces",
            @"Cette clé n'a pas accès à ce modèle."),
        ("Ia_Compat_AdresseAbsente",
            @"Adresse du service absente — renseignez-la dans Paramètres → IA."),
        ("Ia_Compat_AdresseRefusee",
            @"Adresse du service refusée — HTTPS est exigé (HTTP seulement pour un service local). Corrigez-la dans Paramètres → IA."),
        ("Ia_Compat_AucunModele",
            @"Aucun modèle saisi — renseignez-le dans Paramètres → IA."),
        ("Ia_Compat_DemandeRefusee",
            @"Demande refusée par le service — vérifiez le modèle et l'adresse dans Paramètres → IA."),
        ("Ia_Compat_ModeleIndisponible",
            @"Modèle indisponible — vérifiez le modèle et l'adresse du service dans Paramètres → IA."),
        ("Ia_Compat_Redirection",
            @"Le service renvoie vers une autre adresse — redirection refusée ; vérifiez l'adresse dans Paramètres → IA."),
        ("Ia_Compat_ReponseIncomplete",
            @"Réponse incomplète — la sortie a été tronquée ; raccourcissez le texte."),
        ("Ia_Compat_ReponseVolumineuse",
            @"Réponse du service trop volumineuse — elle a été ignorée."),
        ("Ia_Compat_ServiceIndisponible",
            @"Service momentanément indisponible."),
        ("Ia_Compat_ServiceInjoignable",
            @"Service injoignable — vérifiez votre connexion et l'adresse du service."),
        ("Ia_Compat_ServiceLent",
            @"Le service a mis trop de temps à répondre."),
        ("Ia_CorrectionDesactivee",
            @"La correction automatique est désactivée."),
        ("Ia_CorrectionEcartee",
            @"Correction écartée (texte trop différent)."),
        ("Ia_CorrectionLente",
            @"Correction trop lente — texte brut conservé."),
        ("Ia_LimiteAppels",
            @"Limite d'appels atteinte — réessayez dans un instant."),
        ("Ia_ModeleIndisponible",
            @"Modèle indisponible — changez-le dans Paramètres → IA."),
        ("Ia_PasDeConnexion",
            @"Pas de connexion — la retouche IA nécessite Internet."),
        ("Ia_Refus",
            @"Le modèle a refusé cette demande."),
        ("Ia_RefusCorrection",
            @"Le modèle a refusé cette correction."),
        ("Ia_ReponseInattendue",
            @"Réponse inattendue du modèle."),
        ("Ia_ReponseTropLongue",
            @"La réponse était trop longue pour être rendue d'un coup."),
        ("Ia_ReponseVide",
            @"Réponse vide du modèle."),
        ("Ia_RetoucheDesactivee",
            @"La retouche IA est désactivée (Paramètres → IA)."),
        ("Ia_RetoucheImpossible",
            @"Retouche impossible."),
        ("Ia_RetoucheImpossibleService",
            @"Retouche impossible (erreur du service)."),
        ("Ia_RetoucheTropLente",
            @"La retouche a pris trop de temps — annulée."),
        ("Ia_RienACorriger",
            @"Rien à corriger."),
        ("Ia_RienARetoucher",
            @"Rien à retoucher."),
        ("Ia_SaisirCle",
            @"Saisissez d'abord une clé API."),
        ("Ia_ServiceClaudeIndisponible",
            @"Service Claude momentanément indisponible."),
        ("Ia_TropLongCorrection",
            @"Texte trop long pour être corrigé."),
        ("Ia_TropLongPuissance",
            @"Texte trop long à ce niveau de puissance — redescendez d'un cran à la molette."),
        ("Ia_TropLongRetouche",
            @"Le texte est trop long pour être retouché d'un coup."),
        ("Image_Demesuree_Format",
            @"Image trop grande pour être jointe ({0} × {1} pixels) — la question part sans elle."),
        ("Image_Illisible",
            @"Le presse-papiers n'a pas pu être lu — la question part sans image."),
        ("Image_IllisibleApresCalcul",
            @"L'image du presse-papiers est illisible — la question part sans elle."),
        ("Image_Instable",
            @"Le presse-papiers a changé pendant la lecture — l'image n'a pas été jointe."),
        ("Image_NonPreparee",
            @"L'image du presse-papiers n'a pas pu être préparée — la question part sans elle."),
        ("Image_TropLourde",
            @"Image trop lourde pour être jointe — la question part sans elle."),
        ("Injection_CibleFermee",
            @"Fenêtre cible fermée — texte copié dans le presse-papiers"),
        ("Injection_CiblePerdue",
            @"Fenêtre cible perdue — texte copié dans le presse-papiers"),
        ("Injection_PressePapiersInaccessible",
            @"Presse-papiers inaccessible — texte conservé dans l'historique"),
        ("Modele_Cause_AlreadyRunning",
            @"Une installation du modèle est déjà en cours."),
        ("Modele_Cause_Canceled",
            @"Téléchargement annulé."),
        ("Modele_Cause_DiskFull",
            @"Espace disque insuffisant. Libérez de la place, puis réessayez."),
        ("Modele_Cause_Inattendu",
            @"Échec inattendu de l'installation du modèle. Réessayez."),
        ("Modele_Cause_Incomplete",
            @"Le modèle installé est incomplet. Réessayez."),
        ("Modele_Cause_IntegrityFailed",
            @"Le modèle reçu ne correspond pas à son empreinte de référence. Réessayez."),
        ("Modele_Cause_InvalidArchive",
            @"L'archive reçue est illisible ou incomplète. Réessayez : elle sera retéléchargée."),
        ("Modele_Cause_Network",
            @"Échec du téléchargement. Vérifiez votre connexion Internet, puis réessayez."),
        ("Modele_Cause_None",
            @"Modèle installé et validé."),
        ("Modele_Cause_TimedOut",
            @"Délai dépassé : le téléchargement ne progresse plus. Réessayez plus tard."),
        ("Modele_Cause_TooLarge",
            @"Le téléchargement ne correspond pas au modèle attendu (taille hors limites). Réessayez plus tard."),
        ("Modele_Progres_Decompression",
            @"Décompression du modèle (plusieurs minutes)…"),
        ("Modele_Progres_Parakeet",
            @"Téléchargement du modèle Parakeet (~650 Mo)…"),
        ("Modele_Progres_Vad",
            @"Téléchargement du détecteur de parole…"),
        ("Selection_AucunTexte",
            @"Aucun texte sélectionné — sélectionnez du texte avant d'utiliser ce raccourci."),
        ("Selection_ConsoleRefusee",
            @"Retouche de sélection indisponible dans un terminal : Ctrl+C y interrompt le programme en cours."),
        ("Selection_NonTextuelNonPreserve",
            @"Le contenu non textuel du presse-papiers n'a pas pu être préservé."),
        ("Selection_NonTextuelle",
            @"La sélection ne contient pas de texte."),
        ("Selection_PressePapiersInaccessible",
            @"Presse-papiers inaccessible — la sélection n'a pas pu être lue."),
        ("Selection_TropLongue_Format",
            @"Sélection trop longue ({0} caractères, maximum {1}) — sélectionnez un passage plus court."),

        // ─── Révision du 14/09/2026, constat A03 : les phrases visibles des trois fichiers
        // ajoutés à la liste. Le français est celui d'AVANT, mot pour mot : ces libellés
        // étaient déjà lus par des utilisateurs, la localisation les DÉPLACE.
        ("Audio_AucunMicro",
            @"Aucun micro détecté"),
        ("Audio_MicroIntrouvable_Format",
            @"Micro « {0} » introuvable, utilisation du périphérique par défaut"),
        ("Hotkey_AjoutezUnModificateur",
            @"Ajoutez un modificateur (Ctrl, Alt ou Win)."),
        ("Hotkey_ConflitInterne_Format",
            @"Cette combinaison est déjà utilisée par Vox2AI pour {0}."),
        ("Hotkey_DejaPris",
            @"Ce raccourci est déjà utilisé par une autre application. Choisissez-en un autre."),
        ("Hotkey_Nom_Autre",
            @"un autre raccourci"),
        ("Hotkey_Nom_Continu",
            @"la dictée continue"),
        ("Hotkey_Nom_Dictee",
            @"la dictée"),
        ("Hotkey_Nom_Retouche",
            @"la retouche de la sélection"),
        ("Hotkey_Touche_Alt", @"Alt"),
        ("Hotkey_Touche_Ctrl", @"Ctrl"),
        ("Hotkey_Touche_Maj", @"Maj"),
        ("Hotkey_Touche_Win", @"Win"),

        // ─── Révision du 06/12/2026, Annexe D 204 : l'état des mises à jour et l'accusé
        // d'enregistrement. Le français d'avant, à UNE correction près, voulue : la marque
        // visible est Vox2AI (§18.5), le code écrivait encore « VoxLocal ».
        ("UpdateStatus_NeverChecked", @"Mises à jour : pas encore vérifiées."),
        ("UpdateStatus_NotConfigured",
            @"Mises à jour : aucun flux configuré pour cette version — Vox2AI fonctionne normalement."),
        ("UpdateStatus_NotApplicable",
            @"Mises à jour : gérées hors de l'application pour cette installation."),
        ("UpdateStatus_UpToDate", @"Vox2AI est à jour — vérifié le {0}."),
        ("UpdateStatus_Available", @"Version {0} disponible — en attente de votre choix."),
        ("UpdateStatus_Downloading", @"Téléchargement de la version {0} en cours…"),
        ("UpdateStatus_Ready",
            @"Version {0} prête : elle s'installera à la fermeture (vérifié le {1})."),
        ("UpdateStatus_PackageRejected",
            @"Version {0} annoncée, mais son paquet n'a pas pu être préparé ({1}) — Vox2AI fonctionne normalement."),
        ("UpdateStatus_Unavailable", @"Vérification impossible ({0}) — Vox2AI fonctionne normalement."),
        ("UpdateStatus_Unknown", @"Mises à jour : état inconnu."),
        ("UpdateStatus_UnknownDate", @"date inconnue"),
        ("Param_EtatEnregistre", @"Modifications enregistrées"),
        ("Persist_Issue_None", @"enregistré"),
        ("Persist_Issue_DestinationUnavailable", @"dossier de destination inaccessible"),
        ("Persist_Issue_DiskFull", @"disque plein"),
        ("Persist_Issue_AccessDenied", @"accès au fichier refusé"),
        ("Persist_Issue_Serialization", @"données non sérialisables"),
        ("Persist_Issue_Unknown", @"cause inconnue"),
        ("Persist_NotSaved_Format", @"Non enregistré ({0}) — réglage actif jusqu'à la fermeture"),

        // ─── Révision du 06/12/2026, Annexe D 207 : les phrases du moteur et des services
        // qui atteignaient l'écran sans passer par le catalogue. Le français d'avant, à UNE
        // correction près, voulue : l'avis de modèle manquant listait des fichiers et
        // renvoyait à « BUILD.md section 2 », un guide de DÉVELOPPEUR. Ce détail reste au
        // journal (§18.2) ; l'écran dit désormais quoi faire, avec le bouton qui existe.
        ("Engine_ModelMissing",
            @"Modèle de transcription absent ou incomplet — retéléchargez-le dans Paramètres → Avancé."),
        ("Engine_LoadFailed", @"Échec du chargement du modèle de transcription."),
        ("Session_InternalError", @"Erreur interne — voir le journal"),
        ("Image_ProviderNoImages_Format",
            @"« {0} » n'accepte pas les images — la question part sans image."),
        ("AiProvider_OpenAiCompat_Name", @"Compatible OpenAI"),
        ("Action_ArgumentLine_Format", @"{0} : {1}"),
    };

    private static string Normalise(string value)
        => value.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "VoxLocal.csproj")))
            folder = folder.Parent;
        Assert.NotNull(folder);
        return folder!.FullName;
    }

    private static string Source(string relative)
        => File.ReadAllText(Path.Combine(Root(), relative.Replace('/', Path.DirectorySeparatorChar)));

    private static string AllSources()
        => string.Join("\n", Files.Select(Source));

    // ─── Garde 1 : le catalogue rend le français d'avant ─────────────────────

    [Fact]
    public void Le_catalogue_neutre_rend_le_francais_d_avant_la_migration()
    {
        var missingKeys = new List<string>();
        foreach (var (key, french) in Reference)
        {
            var rendered = Loc.TIn(key, Neutral);
            if (!string.Equals(Normalise(rendered), Normalise(french), StringComparison.Ordinal))
                missingKeys.Add($"{key} : attendu « {french} », rendu « {rendered} »");
        }

        Assert.Empty(missingKeys);
    }

    [Fact]
    public void L_anglais_definit_toutes_les_clefs_du_lot()
    {
        var english = Loc.Snapshot(CultureInfo.GetCultureInfo("en"));
        var missing = Reference
            .Where(r => !english.TryGetValue(r.Key, out var v) || string.IsNullOrWhiteSpace(v))
            .Select(r => r.Key)
            .ToList();

        Assert.Empty(missing);
    }

    // ─── Garde 2 : les clés de la table sont celles que le code emploie ──────

    private static HashSet<string> KeysPlacedInCode()
    {
        var sources = AllSources();
        var found = new HashSet<string>(StringComparer.Ordinal);

        foreach (Match m in Regex.Matches(sources, @"Loc\.[TF]\(""([A-Za-z0-9_]+)"""))
            found.Add(m.Groups[1].Value);

        // Révision du 14/09/2026 : une clé n'est pas toujours écrite DANS l'appel. Une
        // fonction pure peut la rendre (`NameKey`, §18.2) — c'est même la forme que la
        // doctrine du dépôt préfère. Sans ce second balayage, la table aurait déclaré
        // orphelines quatre clés bel et bien posées, et la seule façon de la satisfaire
        // aurait été d'écrire la phrase en dur.
        foreach (Match m in Regex.Matches(sources, @"=>\s*""([A-Za-z0-9_]+)""\s*,"))
            if (IsCatalogKey(m.Groups[1].Value))
                found.Add(m.Groups[1].Value);

        return found;
    }

    [Fact]
    public void Chaque_clef_de_la_table_est_reellement_posee_dans_le_code()
    {
        var placed = KeysPlacedInCode();
        var orphans = Reference.Select(r => r.Key).Where(c => !placed.Contains(c)).ToList();
        Assert.Empty(orphans);
    }

    [Fact]
    public void Le_code_ne_reference_aucune_clef_absente_de_la_table()
    {
        var known = new HashSet<string>(Reference.Select(r => r.Key), StringComparer.Ordinal);
        var invented = KeysPlacedInCode().Where(c => !known.Contains(c)).ToList();
        Assert.Empty(invented);
    }

    // ─── Garde 3 : les journaux restent en français ──────────────────────────

    [Fact]
    public void Aucun_message_de_journal_ne_passe_par_le_catalogue()
    {
        var offenders = new List<string>();
        foreach (var file in Files)
        {
            var rows = Source(file).Split('\n');
            for (int i = 0; i < rows.Length; i++)
            {
                var line = rows[i];
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                if (!Regex.IsMatch(line, @"\b_?[Ll]og[!?]?\.(Info|Warn|Error|Debug)\(")) continue;
                if (line.Contains("Loc.T(", StringComparison.Ordinal) ||
                    line.Contains("Loc.F(", StringComparison.Ordinal))
                    offenders.Add($"{file}:{i + 1}");
            }
        }

        Assert.Empty(offenders);
    }

    // ─── Garde 4 : plus de littéral en dur dans les appels recensés ──────────

    /// <summary>
    /// Les appels qui posent un texte SOUS LES YEUX de l'utilisateur dans ces neuf
    /// fichiers. Le motif capture l'argument immédiat : un littéral y est une régression.
    ///
    /// <para>Ces motifs s'appliquent au texte ENTIER du fichier, `\s*` traversant les
    /// retours à la ligne : ici la valeur est le plus souvent seule sur sa ligne, l'appel
    /// ouvert sur la précédente. Un balayage ligne à ligne ne verrait rien.</para>
    /// </summary>
    private static readonly string[] InterfaceCalls =
    {
        @"Message:\s*\$?""",
        @"Message\s*=\s*\$?""",
        @"progressText\.Report\(\s*\$?""",
        @"error\s*=\s*\$?""",
        @"\?\?\s*\$?""",
        @"EndSession\(\s*\$?""",
        @"null\s*:\s*\$?""",
        @"ModelInstallIssue\.[A-Za-z]+\s*=>\s*\$?""",
        @"AgentStatus\.[A-Za-z]+\s*=>\s*\$?""",
        @"_\s*=>\s*\$?""",
        @"AgentRunResult\.Fail\([A-Za-z0-9_.]+,\s*\$?""",
        @"new ActionProposalResult\([A-Za-z0-9_.]+,\s*[A-Za-z0-9_.]+,\s*\$?""",
        @"new InjectionReport\([A-Za-z0-9_.]+,\s*\$?""",
        @"WithNotice\([A-Za-z0-9_.]+,\s*\$?""",
        @"notice\s*=\s*\$?""",

        // Révision du 14/09/2026 (constat A03) : les trois formes d'appel des fichiers
        // ajoutés ci-dessus. Sans elles, les phrases visibles de `AudioDeviceManager` et de
        // `HotkeyRecorder` seraient entrées dans la liste sans jamais être regardées.
        @"new DeviceResolution\([A-Za-z0-9_.]+,\s*[A-Za-z0-9_.]+,\s*\$?""",
        @"parts\.Add\(\s*\$?""",
        @"Text\s*=\s*\$?""",
        @"sessionActive\s*\?\s*\$?""",
        @"previousWorkersInFlight\s*\?\s*\$?""",
        @"preserveClipboard\s*\?\s*\$?""",
        @"Length: 0 \}\s*\?\s*\$?""",

        // Révision du 06/12/2026 (Annexe D 207) : les formes migrées par ce lot. L'avis
        // d'une session est son QUATRIÈME argument, d'où le saut paresseux jusqu'à la
        // première virgule suivie d'un littéral ; un nom d'affichage de prestataire est une
        // constante, lue telle quelle par les Paramètres et les consentements.
        @"new SessionResult\([^;]*?,\s*\$?""",
        @"new AttachmentPlan\(\s*[A-Za-z0-9_.]+,\s*\$?""",
        @"const string \w*DisplayName\s*=\s*\$?""",
        @"lines\.Add\(\s*\$?""",
    };

    /// <summary>
    /// Ce qui reste légitimement en dur, NOMMÉ et non inféré (§18.5). Aucun de ces trois
    /// n'est de l'interface : la chaîne vide n'a rien à traduire, « omis » et « OK » sont
    /// des fragments de JOURNAL interpolés (`effort ?? "omis"`), gelés en français par le
    /// §18.2. Un motif qui devinerait « ça ressemble à du technique » laisserait passer
    /// le prochain libellé oublié.
    /// </summary>
    private static readonly string[] Allowlist =
    {
        "", "omis", "OK", "…",
        // `PersistResult.Describe` : la cause pour le JOURNAL, française par le §18.2 ;
        // l'écran lit `PersistResult.Label`, qui passe par le catalogue (Annexe D 204).
        "cause inconnue",
        // `AnthropicApiProvider.ProviderDisplayName` : un nom propre, le même dans les deux
        // langues — à l'inverse de « Compatible OpenAI », tournure française (Annexe D 207).
        "Claude (Anthropic)",
    };

    /// <summary>
    /// Une valeur qui est une CLÉ de catalogue, et non une phrase : `Mot_Mot`, sans espace
    /// ni accent. Une fonction pure qui rend des clés (`NameKey`, `MessageKey`…) tombe
    /// sous les mêmes motifs d'appel qu'un libellé en dur — sans cette distinction, la
    /// garde accuserait exactement le code qui fait ce qu'elle demande. Contre-testée.
    /// </summary>
    private static bool IsCatalogKey(string value)
        => Regex.IsMatch(value, @"^[A-Z][A-Za-z0-9]*(_[A-Za-z0-9]+)+$");

    private static List<string> HardcodedLiterals(string file, string source)
    {
        // Les commentaires sont blanchis LIGNE À LIGNE avant le balayage — un `Message:`
        // cité dans une explication n'est pas du code —, mais les lignes sont conservées
        // pour que le numéro rapporté reste celui du fichier.
        var text = string.Join('\n', source.Split('\n')
            .Select(l => l.TrimStart().StartsWith("//", StringComparison.Ordinal) ? "" : l));

        var offenders = new List<string>();
        foreach (var call in InterfaceCalls)
        {
            foreach (Match m in Regex.Matches(text, call + @"([^""]*)"""))
            {
                var value = m.Groups[1].Value;
                if (Allowlist.Contains(value, StringComparer.Ordinal)) continue;
                if (IsCatalogKey(value)) continue;
                var line = text.Take(m.Index).Count(c => c == '\n') + 1;
                offenders.Add($"{file}:{line} → « {value} »");
            }
        }

        return offenders;
    }

    [Fact]
    public void Aucun_litteral_en_dur_dans_les_appels_d_interface()
    {
        var offenders = Files.SelectMany(f => HardcodedLiterals(f, Source(f))).ToList();
        Assert.Empty(offenders);
    }

    /// <summary>
    /// La garde 4 ne vaut que si elle ATTRAPE : on lui soumet, pour chacune des formes
    /// d'appel réellement employées dans les neuf fichiers, un libellé réintroduit en dur,
    /// et on exige qu'elle le voie. Sans ce contre-test, un motif mal écrit rendrait un
    /// verdict vert sur un fichier intact comme sur un fichier pourri (leçon du `[A-Z_]*`
    /// de la campagne Astra).
    /// </summary>
    [Theory]
    [InlineData("            ModelInstallIssue.Network => \"Échec du téléchargement.\",")]
    [InlineData("        progressText.Report(\"Décompression du modèle…\");")]
    [InlineData("            return new(AiRewriteStatus.Failed, Message: \"Rien à retoucher.\");")]
    [InlineData("                Message = \"L'action n'a PAS été exécutée.\",")]
    [InlineData("            ? AgentRunResult.Fail(AgentStatus.Failed, \"Rien à exécuter.\")")]
    [InlineData("            error = \"Aucun micro détecté.\";")]
    [InlineData("        EndSession(\"Dictée trop longue\", decode: true, \"durée maximale\");")]
    [InlineData("                Message: \"La sélection ne contient pas de texte.\");")]
    [InlineData("            new InjectionReport(InjectionOutcome.TargetLost,\n                \"Fenêtre cible perdue\"),")]
    [InlineData("                Message: \"Image trop lourde pour être jointe.\");")]
    [InlineData("    public void Cancel(string? notice = \"Dictée annulée\")")]
    [InlineData("            SessionEnded?.Invoke(new SessionResult(\"\", 0, true, \"Erreur interne — voir le journal\",")]
    [InlineData("            return new AttachmentPlan(\n                AttachmentPlanKind.Warning,\n                $\"« {providerName} » n'accepte pas les images.\");")]
    [InlineData("    public const string ProviderDisplayName = \"Compatible OpenAI\";")]
    [InlineData("                lines.Add($\"{field.Name} : {value}\");")]
    [InlineData("                LoadFailureMessage = \"Échec du chargement du modèle de transcription.\";")]
    public void La_garde_attrape_un_litteral_reintroduit(string forgedLine)
        => Assert.NotEmpty(HardcodedLiterals("contrefaçon.cs", forgedLine));

    /// <summary>
    /// Le pendant du contre-test : une fonction pure qui rend des CLÉS ne doit pas être
    /// accusée. Sans cette distinction, la garde rougirait sur le code qui fait exactement
    /// ce qu'elle demande — et la seule façon de la faire taire serait d'écrire la phrase
    /// en dur, c'est-à-dire l'inverse du but.
    /// </summary>
    [Theory]
    [InlineData("        _ => \"Hotkey_Nom_Autre\",")]
    [InlineData("        _ => \"Parcours_Pret_Titre\",")]
    public void La_garde_ne_confond_pas_une_cle_avec_un_libelle(string line)
        => Assert.Empty(HardcodedLiterals("clés.cs", line));

    // ─── Garde 5 : les causes du §3.4 rendent le texte d'avant ───────────────

    /// <summary>
    /// `ModelDownloader.Describe` est la fonction PURE qui nomme la cause d'un échec
    /// d'installation (§3.4). Elle passe désormais par le catalogue : ce test vérifie, à
    /// travers ELLE et non à travers `Loc`, que chaque cause rend le libellé d'avant —
    /// y compris le cas par défaut, que l'énumération ne porte pas.
    /// </summary>
    [Fact]
    public void Describe_rend_le_meme_texte_qu_avant_pour_chaque_cause()
    {
        var expectedByKey = Reference.ToDictionary(r => r.Key, r => r.French, StringComparer.Ordinal);
        var gaps = new List<string>();

        foreach (ModelInstallIssue cause in Enum.GetValues<ModelInstallIssue>())
        {
            // `Unknown` est le repli de l'énumération : il tombe sur la même branche par
            // défaut que les valeurs hors bornes, d'où la clé commune.
            var expected = expectedByKey[cause == ModelInstallIssue.Unknown
                ? "Modele_Cause_Inattendu"
                : "Modele_Cause_" + cause];
            var rendered = ModelDownloader.Describe(cause);
            if (!string.Equals(rendered, expected, StringComparison.Ordinal))
                gaps.Add($"{cause} : attendu « {expected} », rendu « {rendered} »");
        }

        // Le cas par défaut : une valeur hors énumération ne doit rien faire exploser.
        var unexpected = ModelDownloader.Describe((ModelInstallIssue)999);
        if (!string.Equals(unexpected, expectedByKey["Modele_Cause_Inattendu"], StringComparison.Ordinal))
            gaps.Add($"défaut : rendu « {unexpected} »");

        Assert.Empty(gaps);
    }

    /// <summary>
    /// §18.3 — un paramètre par défaut est une CONSTANTE de compilation : le libellé
    /// d'annulation n'y tient plus. La sentinelle vide le remplace, et c'est cette
    /// fonction pure qui la résout. `null` doit continuer de dire « annulation
    /// SILENCIEUSE » (§7.19.2), et tout autre texte de passer intact.
    /// </summary>
    [Fact]
    public void La_sentinelle_vide_rend_l_avis_d_annulation_du_catalogue()
    {
        Assert.Equal(Loc.T("Dictee_Annulee"), TranscriptionSession.CancellationNotice(""));
        Assert.Null(TranscriptionSession.CancellationNotice(null));
        Assert.Equal("Retouche annulée.", TranscriptionSession.CancellationNotice("Retouche annulée."));
    }
}
