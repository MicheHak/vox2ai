// Core/OnboardingIa.cs — l'écran ⑤ du parcours de premier lancement (§17.4, ⑤) :
// l'IA, facultative, et la SAISIE de la clé.
//
// C'est le seul écran du parcours qui engage la frontière réseau du produit, et c'est
// pour cela qu'il est le plus strict :
//
//   1. AUCUN APPEL RÉSEAU (§17.9, décision du 13/09/2026). Pas de bouton « Vérifier la
//      clé » : la promesse produit est que rien ne sort sans que l'utilisateur l'ait
//      voulu, et une installation n'est pas le moment de le lui demander ; une clé
//      invalide se signale déjà, en français, au premier usage réel (§7.12.4). Rien
//      dans ce fichier ne connaît `HttpClient` — la garde du §17.9 le vérifie sur le
//      code lui-même.
//   2. LA CLÉ VA DANS `CredentialStore.Save(providerId, cle)` — DPAPI, un fichier par
//      prestataire (§7.18.7) —, JAMAIS dans `settings.json` (§7.12.2) et jamais dans le
//      journal (§13). Le journal ne porte ici ni la clé ni un fragment de clé : même
//      masquée, elle vivrait des jours dans un fichier texte, alors que `Mask` est fait
//      pour un écran qu'on referme.
//   3. `ai.enabled` NE PASSE À VRAI QUE SI UNE CLÉ A ÉTÉ RÉELLEMENT SAISIE (§7.12.1,
//      non négociable). « Plus tard » — le choix par DÉFAUT — ne touche à rien : ni le
//      prestataire, ni l'interrupteur, ni le fichier de réglages.
//   4. RIEN NE S'ANNONCE RETENU SANS UN `PersistResult` RÉUSSI (§9.7). Une écriture
//      ratée remet l'état en mémoire tel qu'il était : sans cela, le processus
//      tournerait avec une IA active que le fichier ne porte pas (le patron d'AST-10).
//
// Comme les quatre écrans précédents, tout ce qui DÉCIDE est une fonction pure, éprouvée
// sans fenêtre et sans réseau (doctrine `BuildInvocation`, Annexe D 92-93).

using VoxLocal.Models;
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>Les trois choix de l'écran ⑤ (§17.4, ⑤). « Plus tard » est le DÉFAUT et n'est
/// pas un second rôle : il est offert au même titre que les deux autres.</summary>
public enum ChoixIa
{
    /// <summary>Aucune IA : tout reste hors ligne, et l'état d'origine est laissé
    /// intact — ni prestataire, ni interrupteur, ni fichier touché.</summary>
    PlusTard = 0,

    /// <summary>Claude, c'est-à-dire le prestataire <c>anthropic</c> (§7.18.2).</summary>
    Claude = 1,

    /// <summary>ChatGPT, c'est-à-dire <c>openai-compat</c> + préréglage <c>openai</c>
    /// (§7.18.4) — le COUPLE, jamais le seul prestataire (§7.18.11).</summary>
    ChatGpt = 2,
}

/// <summary>Ce qu'a produit une validation de l'écran ⑤. Cinq issues, sans défaut
/// optimiste : « rien n'a échoué » n'est jamais déduit, il est rendu (§7.14.9).</summary>
public enum IaVerdict
{
    /// <summary>« Plus tard » : rien n'a été écrit, rien n'a changé.</summary>
    PlusTard = 0,

    /// <summary>La clé est chiffrée sur le disque ET les réglages sont écrits.</summary>
    CleRetenue = 1,

    /// <summary>Un prestataire a été choisi, mais le champ était vide.</summary>
    CleVide = 2,

    /// <summary>Le chiffrement ou l'écriture du secret a échoué (§7.18.7) — les réglages
    /// n'ont alors PAS été touchés : une IA activée sans clé ne sait rien faire.</summary>
    EchecDuSecret = 3,

    /// <summary><c>settings.json</c> n'a pas pu être écrit (§9.7) : la clé est chiffrée,
    /// mais l'IA reste désactivée et l'écran le dit.</summary>
    EchecDEcriture = 4,
}

/// <summary>
/// Une carte de l'écran ⑤ (§17.4, ⑤). Elle porte le COUPLE prestataire + préréglage —
/// c'est lui, et jamais le seul prestataire, qui décide de la marque peinte par
/// <c>BrandBadge</c> (§7.18.11, Annexe D 167 : router sur <c>ai.provider</c> seul poserait
/// la fleur d'OpenAI sur un Mistral).
/// </summary>
/// <param name="Choix">Ce que la carte retient.</param>
/// <param name="Provider">L'identifiant de prestataire (§7.18.2), vide pour « Plus tard ».</param>
/// <param name="Preset">Le préréglage compatible (§7.18.4), vide hors de celui-ci.</param>
/// <param name="CleDuNom">La clé de catalogue du nom (§18.1) — jamais le texte.</param>
/// <param name="CleDeLaDescription">La clé de catalogue de la ligne de description.</param>
public readonly record struct CarteIa(
    ChoixIa Choix,
    string Provider,
    string Preset,
    string CleDuNom,
    string CleDeLaDescription);

/// <summary>
/// L'écran ⑤ « IA et saisie de la clé » (§17.4, ⑤). Sans fenêtre, sans réseau.
/// </summary>
public sealed class OnboardingIa
{
    /// <summary>Le préréglage de la carte « ChatGPT » (§7.18.4.1). Écrit ici plutôt
    /// qu'emprunté ailleurs, exactement comme <c>ProviderBrand</c> le fait pour la marque :
    /// une carte du parcours et une échelle de puissance n'ont aucune raison de bouger
    /// ensemble. La table de <see cref="SettingsBounds"/> reste la seule source de l'adresse
    /// et des modèles.</summary>
    private const string PrereglageOpenAi = "openai";

    private readonly Func<bool>? _activerLaRetouche;
    private readonly SettingsService _reglages;
    private readonly CredentialStore _cles;
    private readonly Logger _log;

    /// <param name="reglages">Le service de réglages : c'est SON <c>Save()</c> qui rend le
    /// <c>PersistResult</c> du §9.7 — jamais une écriture faite ici à la main.</param>
    /// <param name="cles">Le coffre DPAPI (§7.18.7) : un fichier par prestataire, et la
    /// clé ne va nulle part ailleurs.</param>
    /// <param name="log">Journal (§13) : un prestataire et une longueur — jamais la clé,
    /// même masquée.</param>
    /// <param name="activerLaRetouche">§17.10 point 8 : l'enregistrement du raccourci de
    /// retouche de sélection (§7.13), c'est-à-dire <c>HotkeyManager.TryRegister</c> en
    /// production. Rend <c>false</c> si Windows refuse la combinaison. Injecté : un test
    /// n'a jamais à confisquer un raccourci système-wide sur la machine de l'utilisateur.
    /// Absent (<c>null</c>), le geste n'est pas armé — et l'écran ⑥ ne l'enseignera donc
    /// pas, plutôt que de promettre un raccourci qui ne part pas.</param>
    public OnboardingIa(SettingsService reglages, CredentialStore cles, Logger log,
                        Func<bool>? activerLaRetouche = null)
    {
        _reglages = reglages;
        _cles = cles;
        _log = log;
        _activerLaRetouche = activerLaRetouche;
    }

    /// <summary>
    /// §17.10 point 8 : le geste « Retoucher » est-il RÉELLEMENT utilisable ? Vrai
    /// seulement quand une clé a été retenue, que <c>selectionRewrite.enabled</c> a été
    /// écrit, et que <c>RegisterHotKey</c> a accepté la combinaison (§6.2). L'écran ⑥ s'en
    /// sert pour décider d'afficher la ligne — un geste enseigné doit fonctionner, et un
    /// contrôle grisé que personne ne sait expliquer coûte plus cher qu'un geste qu'on
    /// découvrira le jour où il servira (§17.4, ⑥).
    /// </summary>
    public bool RetoucheActive { get; private set; }

    /// <summary>
    /// Les trois cartes, dans l'ordre de la maquette `Ia.dc.html`. Une table, et non trois
    /// blocs de balisage : la marque, le prestataire et les textes d'une carte ne doivent
    /// pas pouvoir diverger d'un fichier à l'autre.
    /// </summary>
    public static IReadOnlyList<CarteIa> Cartes { get; } = new[]
    {
        new CarteIa(ChoixIa.Claude, AnthropicApiProvider.ProviderId, "",
            "Parcours_Ia_Claude_Nom", "Parcours_Ia_Claude_Description"),
        new CarteIa(ChoixIa.ChatGpt, OpenAiCompatProvider.ProviderId, PrereglageOpenAi,
            "Parcours_Ia_ChatGpt_Nom", "Parcours_Ia_ChatGpt_Description"),
        new CarteIa(ChoixIa.PlusTard, "", "",
            "Parcours_Ia_PlusTard_Nom", "Parcours_Ia_PlusTard_Description"),
    };

    /// <summary>Le choix affiché comme retenu. Il commence sur « Plus tard » : le défaut du
    /// §17.4 est celui qui n'engage rien, y compris quand l'écran est revisité.</summary>
    public ChoixIa ChoixRetenu { get; private set; } = ChoixIa.PlusTard;

    /// <summary>Une clé a-t-elle RÉELLEMENT été saisie et retenue (§7.12.1) — c'est ce seul
    /// drapeau qui fait apparaître « Retoucher » à l'écran ⑥ (§17.3, troisième saut).</summary>
    public bool IaConfiguree { get; private set; }

    /// <summary>Le verdict de la dernière validation — ce que l'écran DIT.</summary>
    public IaVerdict DernierVerdict { get; private set; } = IaVerdict.PlusTard;

    /// <summary>Le résultat de la dernière écriture de réglages tentée (§10.1 contrat 1).
    /// « Plus tard » n'en tente aucune : la valeur reste alors celle d'avant.</summary>
    public PersistResult DerniereEcriture { get; private set; } = PersistResult.Ok;

    /// <summary>Fonction PURE — la carte du choix donné, ou celle de « Plus tard » pour une
    /// valeur qu'aucune carte ne porte : l'écran n'en offre pas d'autre, et une valeur
    /// inventée ne doit pas pouvoir activer une IA.</summary>
    public static CarteIa CartePour(ChoixIa choix)
    {
        foreach (var carte in Cartes)
            if (carte.Choix == choix)
                return carte;
        return Cartes[^1];
    }

    /// <summary>Fonction PURE — ce choix réclame-t-il une clé ? Seul « Plus tard » n'en
    /// demande pas, et c'est ce qui décide de l'ouverture du champ de saisie.</summary>
    public static bool DemandeUneCle(ChoixIa choix) => choix != ChoixIa.PlusTard;

    /// <summary>
    /// Fonction PURE — la clé a-t-elle DÉJÀ été retenue pour ce choix ? Le bouton
    /// « Enregistrer » de l'écran ⑤ (§17.10) écrit tout de suite ; « Continuer » ne doit
    /// alors pas réécrire le secret et les réglages une seconde fois pour rien.
    /// </summary>
    public static bool DejaRetenue(IaVerdict dernier, ChoixIa produitPar, ChoixIa demande)
        => dernier == IaVerdict.CleRetenue && produitPar == demande;

    /// <summary>Fonction PURE — la clé de catalogue (§18.1) du message qui accompagne un
    /// verdict. Sentinelle vide pour « Plus tard » : il n'y a rien à dire quand rien n'a
    /// été tenté, et <c>Loc.T("")</c> rend une chaîne vide.</summary>
    public static string CleDuMessage(IaVerdict verdict) => verdict switch
    {
        IaVerdict.CleRetenue => "Parcours_Ia_Cle_Retenue",
        IaVerdict.CleVide => "Parcours_Ia_Cle_Vide",
        IaVerdict.EchecDuSecret => "Parcours_Ia_Cle_EchecSecret",
        IaVerdict.EchecDEcriture => "Parcours_Ia_Cle_EchecEcriture",
        _ => "",
    };

    /// <summary>Fonction PURE — le message est-il un ÉCHEC ? L'écran s'en sert pour choisir
    /// entre l'alerte, qui reste affichée (§9.7), et l'indication discrète.</summary>
    public static bool EstUnEchec(IaVerdict verdict)
        => verdict is IaVerdict.CleVide or IaVerdict.EchecDuSecret or IaVerdict.EchecDEcriture;

    /// <summary>
    /// Fonction PURE — le verdict que l'écran ⑤ AFFICHE sous une carte donnée. Un message
    /// appartient à la carte qui l'a produit : dès qu'une AUTRE carte est affichée, l'écran
    /// revient au neutre (« Plus tard », dont la clé de message est la sentinelle vide).
    ///
    /// <para>La vue se redessine entièrement à chaque clic de carte : sans ce filtre, elle
    /// réapplique le dernier verdict quel que soit ce qui est affiché, et l'alerte « aucune
    /// clé saisie » constatée sur Claude se lit sous ChatGPT — ou « clé enregistrée » sous
    /// « Plus tard », qui n'a justement rien enregistré (§17.4, ⑤).</para>
    /// </summary>
    /// <param name="dernier">Le dernier verdict rendu par <see cref="Retenir"/>.</param>
    /// <param name="produitPar">La carte qui l'a produit — <see cref="ChoixRetenu"/>.</param>
    /// <param name="affichee">La carte que la vue est en train de peindre.</param>
    public static IaVerdict VerdictAAfficher(IaVerdict dernier, ChoixIa produitPar, ChoixIa affichee)
        => produitPar == affichee ? dernier : IaVerdict.PlusTard;

    /// <summary>
    /// Retient le choix de l'écran ⑤ (§17.4, ⑤). L'ORDRE est le contrat : le secret
    /// d'abord (s'il échoue, les réglages ne bougent pas — une IA activée sans clé ne sait
    /// rien faire), les réglages ensuite, et l'annonce en dernier, d'après le
    /// <c>PersistResult</c> (§9.7).
    /// </summary>
    /// <param name="choix">La carte retenue.</param>
    /// <param name="cle">Ce qui a été collé dans le champ — jamais journalisé.</param>
    public IaVerdict Retenir(ChoixIa choix, string? cle)
    {
        var carte = CartePour(choix);

        // « Plus tard » (§17.4, ⑤) : l'état d'origine reste INTACT. Pas d'écriture, donc
        // pas de `PersistResult` — annoncer « enregistré » pour un non-événement serait
        // la même faute qu'annoncer une écriture ratée comme réussie.
        if (!DemandeUneCle(carte.Choix))
        {
            ChoixRetenu = ChoixIa.PlusTard;
            _log.Info("Parcours, écran ⑤ : « plus tard » — aucune IA configurée, rien écrit (§17.4).");
            return DernierVerdict = IaVerdict.PlusTard;
        }

        var saisie = (cle ?? "").Trim();
        if (saisie.Length == 0)
        {
            ChoixRetenu = carte.Choix;
            _log.Info($"Parcours, écran ⑤ : aucune clé saisie pour {carte.Provider} — rien écrit (§17.4).");
            return DernierVerdict = IaVerdict.CleVide;
        }

        // §7.18.7 : la clé part chiffrée, dans le fichier DU prestataire choisi. Le journal
        // porte le prestataire et la LONGUEUR, jamais un caractère de la clé (§13).
        if (!_cles.Save(carte.Provider, saisie))
        {
            ChoixRetenu = carte.Choix;
            _log.Warn($"Parcours, écran ⑤ : clé de {carte.Provider} NON enregistrée "
                      + $"({saisie.Length} caractères) — réglages laissés intacts (§7.18.7).");
            return DernierVerdict = IaVerdict.EchecDuSecret;
        }

        var ai = _reglages.Current.Ai;
        var retouche = _reglages.Current.SelectionRewrite;
        var avant = (ai.Enabled, ai.Provider, ai.Compat.Preset, ai.Compat.BaseUrl,
                     ai.Compat.Model, ai.Compat.FastModel, ai.Compat.Effort, retouche.Enabled);

        ai.Provider = carte.Provider;
        if (carte.Preset.Length > 0) AppliquerLePrereglage(ai.Compat, carte.Preset);

        // Le seul endroit du parcours qui arme `ai.enabled`, et seulement ici : une clé
        // vient d'être chiffrée sur cette machine (§7.12.1).
        ai.Enabled = true;

        // §17.10 point 8 : la retouche de sélection s'arme DANS LA MÊME écriture. L'écran ⑥
        // enseigne « Retoucher » dès qu'une IA est configurée (§17.4, ⑥) ; sans cette ligne,
        // le geste enseigné ne partait pas — `selectionRewrite.enabled` restait faux et son
        // raccourci n'avait jamais été enregistré. Ce n'est pas un consentement inventé
        // (§17.9 point 5) : ce qui arme, c'est la saisie d'une clé, exactement comme pour
        // `ai.enabled`. Même transaction, donc même retour arrière en cas d'échec.
        retouche.Enabled = true;

        var ecriture = _reglages.Save();
        DerniereEcriture = ecriture;

        if (!ecriture.Succeeded)
        {
            // §9.7 : la mémoire revient à l'état que le fichier porte. Sans ce retour, la
            // prochaine écriture réussie — celle d'un tout autre réglage — persisterait par
            // surprise une IA que l'utilisateur croit désactivée.
            (ai.Enabled, ai.Provider, ai.Compat.Preset, ai.Compat.BaseUrl,
             ai.Compat.Model, ai.Compat.FastModel, ai.Compat.Effort, retouche.Enabled) = avant;

            ChoixRetenu = carte.Choix;
            _log.Warn("Parcours, écran ⑤ : réglages NON enregistrés — "
                      + PersistResult.Describe(ecriture.Issue) + " ; IA laissée désactivée (§9.7).");
            return DernierVerdict = IaVerdict.EchecDEcriture;
        }

        ChoixRetenu = carte.Choix;
        IaConfiguree = true;

        // §17.10 point 8 : le raccourci du geste enseigné part MAINTENANT. S'il est refusé
        // par Windows, la ligne « Retoucher » sera retirée de l'écran ⑥ (§17.3, troisième
        // saut) : retirée, jamais promise puis muette.
        RetoucheActive = _activerLaRetouche?.Invoke() ?? false;
        if (!RetoucheActive)
        {
            _log.Warn("Parcours, écran ⑤ : le raccourci de retouche n'a pas été enregistré — "
                      + "le geste ne sera pas enseigné à l'écran ⑥ (§17.10).");
        }

        _log.Info($"Parcours, écran ⑤ : IA configurée — prestataire {carte.Provider}, "
                  + $"clé de {saisie.Length} caractères chiffrée (§7.18.7).");
        return DernierVerdict = IaVerdict.CleRetenue;
    }

    /// <summary>
    /// Applique un préréglage compatible (§7.18.4.1) : la base URL et les deux modèles
    /// VÉRIFIÉS de la table, exactement comme le fait l'onglet IA au changement de
    /// préréglage. Aucun identifiant n'est écrit ici (§7.18.6) — ils viennent tous de
    /// <see cref="SettingsBounds"/>, où ils ont été vérifiés une fois, à une date consignée.
    /// </summary>
    private static void AppliquerLePrereglage(CompatProviderSettings compat, string preset)
    {
        compat.Preset = preset;

        var url = SettingsBounds.CompatPresetBaseUrl(preset);
        if (url is not null) compat.BaseUrl = url;

        var (modele, rapide) = SettingsBounds.CompatPresetDefaultModels(preset);
        if (modele.Length == 0) return;

        compat.Model = modele;
        compat.FastModel = rapide;
        compat.Effort = "medium";   // le cran 3 de l'échelle, s'il y en a une (§7.16.2)
    }
}
