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
    private static readonly CultureInfo Neutre = CultureInfo.InvariantCulture;

    /// <summary>Les neuf fichiers que le lot [L3c] migre, chemins relatifs à la racine.</summary>
    private static readonly string[] Fichiers =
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
    };

    // Table témoin — clé du catalogue, puis le français d'AVANT la migration.
    private static readonly (string Cle, string Francais)[] Reference =
    {
        ("Actions_DecouverteIllisible",
            @"Réponse inattendue — impossible de lister les outils."),
        ("Actions_Divergence_Format",
            @"Attention : l'agent n'a pas envoyé ce que vous aviez confirmé pour : {0}."),
        ("Actions_EcritureIndisponible_Format",
            @"« {0} » modifierait des données chez un service tiers, et c'est désormais indisponible : VoxLocal ne peut pas garantir que l'opération exécutée serait exactement celle que vous auriez confirmée. La lecture reste entière."),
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
            @"Cette combinaison est déjà utilisée par VoxLocal pour {0}."),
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
    };

    private static string Normaliser(string valeur)
        => valeur.Replace("\r\n", "\n", StringComparison.Ordinal);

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

    private static HashSet<string> CleesPoseesDansLeCode()
    {
        var sources = ToutesLesSources();
        var trouvees = new HashSet<string>(StringComparer.Ordinal);

        foreach (Match m in Regex.Matches(sources, @"Loc\.[TF]\(""([A-Za-z0-9_]+)"""))
            trouvees.Add(m.Groups[1].Value);

        // Révision du 14/09/2026 : une clé n'est pas toujours écrite DANS l'appel. Une
        // fonction pure peut la rendre (`CleDuNom`, §18.2) — c'est même la forme que la
        // doctrine du dépôt préfère. Sans ce second balayage, la table aurait déclaré
        // orphelines quatre clés bel et bien posées, et la seule façon de la satisfaire
        // aurait été d'écrire la phrase en dur.
        foreach (Match m in Regex.Matches(sources, @"=>\s*""([A-Za-z0-9_]+)""\s*,"))
            if (EstUneCleDeCatalogue(m.Groups[1].Value))
                trouvees.Add(m.Groups[1].Value);

        return trouvees;
    }

    [Fact]
    public void Chaque_clef_de_la_table_est_reellement_posee_dans_le_code()
    {
        var posees = CleesPoseesDansLeCode();
        var orphelines = Reference.Select(r => r.Cle).Where(c => !posees.Contains(c)).ToList();
        Assert.Empty(orphelines);
    }

    [Fact]
    public void Le_code_ne_reference_aucune_clef_absente_de_la_table()
    {
        var connues = new HashSet<string>(Reference.Select(r => r.Cle), StringComparer.Ordinal);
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
                if (!Regex.IsMatch(ligne, @"\b_?[Ll]og[!?]?\.(Info|Warn|Error|Debug)\(")) continue;
                if (ligne.Contains("Loc.T(", StringComparison.Ordinal) ||
                    ligne.Contains("Loc.F(", StringComparison.Ordinal))
                    fautifs.Add($"{fichier}:{i + 1}");
            }
        }

        Assert.Empty(fautifs);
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
    private static readonly string[] AppelsDInterface =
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
    };

    /// <summary>
    /// Ce qui reste légitimement en dur, NOMMÉ et non inféré (§18.5). Aucun de ces trois
    /// n'est de l'interface : la chaîne vide n'a rien à traduire, « omis » et « OK » sont
    /// des fragments de JOURNAL interpolés (`effort ?? "omis"`), gelés en français par le
    /// §18.2. Un motif qui devinerait « ça ressemble à du technique » laisserait passer
    /// le prochain libellé oublié.
    /// </summary>
    private static readonly string[] ListeBlanche = { "", "omis", "OK", "…" };

    /// <summary>
    /// Une valeur qui est une CLÉ de catalogue, et non une phrase : `Mot_Mot`, sans espace
    /// ni accent. Une fonction pure qui rend des clés (`CleDuNom`, `CleDuMessage`…) tombe
    /// sous les mêmes motifs d'appel qu'un libellé en dur — sans cette distinction, la
    /// garde accuserait exactement le code qui fait ce qu'elle demande. Contre-testée.
    /// </summary>
    private static bool EstUneCleDeCatalogue(string valeur)
        => Regex.IsMatch(valeur, @"^[A-Z][A-Za-z0-9]*(_[A-Za-z0-9]+)+$");

    private static List<string> LitterauxEnDur(string fichier, string source)
    {
        // Les commentaires sont blanchis LIGNE À LIGNE avant le balayage — un `Message:`
        // cité dans une explication n'est pas du code —, mais les lignes sont conservées
        // pour que le numéro rapporté reste celui du fichier.
        var texte = string.Join('\n', source.Split('\n')
            .Select(l => l.TrimStart().StartsWith("//", StringComparison.Ordinal) ? "" : l));

        var fautifs = new List<string>();
        foreach (var appel in AppelsDInterface)
        {
            foreach (Match m in Regex.Matches(texte, appel + @"([^""]*)"""))
            {
                var valeur = m.Groups[1].Value;
                if (ListeBlanche.Contains(valeur, StringComparer.Ordinal)) continue;
                if (EstUneCleDeCatalogue(valeur)) continue;
                var ligne = texte.Take(m.Index).Count(c => c == '\n') + 1;
                fautifs.Add($"{fichier}:{ligne} → « {valeur} »");
            }
        }

        return fautifs;
    }

    [Fact]
    public void Aucun_litteral_en_dur_dans_les_appels_d_interface()
    {
        var fautifs = Fichiers.SelectMany(f => LitterauxEnDur(f, Source(f))).ToList();
        Assert.Empty(fautifs);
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
    public void La_garde_attrape_un_litteral_reintroduit(string ligneContrefaite)
        => Assert.NotEmpty(LitterauxEnDur("contrefaçon.cs", ligneContrefaite));

    /// <summary>
    /// Le pendant du contre-test : une fonction pure qui rend des CLÉS ne doit pas être
    /// accusée. Sans cette distinction, la garde rougirait sur le code qui fait exactement
    /// ce qu'elle demande — et la seule façon de la faire taire serait d'écrire la phrase
    /// en dur, c'est-à-dire l'inverse du but.
    /// </summary>
    [Theory]
    [InlineData("        _ => \"Hotkey_Nom_Autre\",")]
    [InlineData("        _ => \"Parcours_Pret_Titre\",")]
    public void La_garde_ne_confond_pas_une_cle_avec_un_libelle(string ligne)
        => Assert.Empty(LitterauxEnDur("clés.cs", ligne));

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
        var attendus = Reference.ToDictionary(r => r.Cle, r => r.Francais, StringComparer.Ordinal);
        var ecarts = new List<string>();

        foreach (ModelInstallIssue cause in Enum.GetValues<ModelInstallIssue>())
        {
            // `Unknown` est le repli de l'énumération : il tombe sur la même branche par
            // défaut que les valeurs hors bornes, d'où la clé commune.
            var attendu = attendus[cause == ModelInstallIssue.Unknown
                ? "Modele_Cause_Inattendu"
                : "Modele_Cause_" + cause];
            var rendu = ModelDownloader.Describe(cause);
            if (!string.Equals(rendu, attendu, StringComparison.Ordinal))
                ecarts.Add($"{cause} : attendu « {attendu} », rendu « {rendu} »");
        }

        // Le cas par défaut : une valeur hors énumération ne doit rien faire exploser.
        var inattendu = ModelDownloader.Describe((ModelInstallIssue)999);
        if (!string.Equals(inattendu, attendus["Modele_Cause_Inattendu"], StringComparison.Ordinal))
            ecarts.Add($"défaut : rendu « {inattendu} »");

        Assert.Empty(ecarts);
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
        Assert.Equal(Loc.T("Dictee_Annulee"), TranscriptionSession.AvisAnnulation(""));
        Assert.Null(TranscriptionSession.AvisAnnulation(null));
        Assert.Equal("Retouche annulée.", TranscriptionSession.AvisAnnulation("Retouche annulée."));
    }
}
