// Core/OnboardingFlow.cs — la navigation du parcours de premier lancement (§17.3).
//
// TOUT ce qui décide de l'écran suivant vit ici, et rien d'autre n'en décide : la
// fenêtre (`UI/OnboardingWindow.xaml`) ne fait qu'obéir. C'est la doctrine du dépôt
// (`BuildInvocation`, `ShouldAutoCorrect`, `StartupRoute`…) : ce qui oriente un
// parcours est une fonction PURE, testée sans fenêtre, sans micro et sans réseau.
//
// Trois sauts conditionnels, et trois seulement (§17.3) :
//   1. l'écran d'attente est SAUTÉ si le modèle est déjà prêt ;
//   2. l'écran de conflit est INSÉRÉ à la place de l'écran ③ si `TryRegister` a
//      échoué au démarrage (§6.2) ;
//   3. « Retoucher » est RETIRÉ de l'écran ⑥ si aucune IA n'a été configurée —
//      retiré, jamais grisé (§17.4, ⑥).
//
// Les écrans conditionnels portent des valeurs HORS des bornes 0..6 de
// `SettingsBounds.ClampOnboardingStep` : seuls les sept écrans nominaux du §17.1 sont
// des points de reprise (§17.7), les autres se déduisent de l'état de la machine —
// les persister ferait rouvrir une panne qui n'existe peut-être plus.

using VoxLocal.Models;

namespace VoxLocal.Core;

/// <summary>Les écrans du parcours de premier lancement (§17.1).</summary>
public enum OnboardingScreen
{
    /// <summary>① Bonjour et langue — le téléchargement du modèle part d'ici (§17.4).</summary>
    Bonjour = 0,

    /// <summary>② Micro — onde en direct, verdict de <c>MicCheck</c> (§17.4).</summary>
    Micro = 1,

    /// <summary>③ Touche — l'appui réel fait avancer (§17.4).</summary>
    Touche = 2,

    /// <summary>④ Première dictée — par écoute de la session, sans injection (§17.4).</summary>
    Dictee = 3,

    /// <summary>⑤ IA, facultative — saisie de la clé, aucun appel réseau (§17.4).</summary>
    Ia = 4,

    /// <summary>⑥ Gestes — deux raccourcis, pas quatre (§17.4).</summary>
    Gestes = 5,

    /// <summary>⑦ C'est prêt — `onboarding.completed`, sous `PersistResult` (§17.4).</summary>
    Pret = 6,

    /// <summary>⟳ Attente, CONDITIONNEL : seulement si le modèle n'est pas prêt quand la
    /// première dictée est atteinte (§17.4). Hors des bornes 0..6 : jamais persisté.</summary>
    Attente = 100,

    /// <summary>Écran de panne « Cette touche est déjà prise » (§17.5 point 2), inséré à
    /// la place de l'écran ③. Hors des bornes 0..6 : jamais persisté.</summary>
    ConflitTouche = 101,
}

/// <summary>Les deux gestes enseignés à l'écran ⑥ (§17.4, ⑥). Deux, pas quatre.</summary>
public enum OnboardingGesture
{
    /// <summary>Dicter — le raccourci principal (§6.1). Toujours présent.</summary>
    Dicter = 0,

    /// <summary>Retoucher — n'existe que si une IA a été configurée à l'écran ⑤.</summary>
    Retoucher = 1,
}

/// <summary>
/// L'état de la machine dont dépendent les sauts conditionnels du §17.3. Un
/// enregistrement en lecture seule : la fonction de navigation ne le mute jamais.
/// </summary>
/// <param name="ModelePret">Le modèle est installé et validé (§3.5) — l'écran d'attente
/// est alors sauté.</param>
/// <param name="RaccourciEnConflit"><c>TryRegister</c> a échoué au démarrage (§6.2) —
/// l'écran de conflit remplace alors l'écran ③.</param>
/// <param name="IaConfiguree">Une clé a réellement été saisie à l'écran ⑤ (§7.12.1) —
/// sans elle, « Retoucher » disparaît de l'écran ⑥.</param>
/// <param name="RetoucheActive">§17.10 point 8 : le raccourci de retouche (§7.13) a
/// réellement été enregistré sur cette machine. Défaut <c>false</c> : qui ne dit rien ne
/// promet rien — un geste enseigné doit fonctionner, et une construction qui n'en parle
/// pas ne peut pas l'affirmer.</param>
public readonly record struct OnboardingState(
    bool ModelePret,
    bool RaccourciEnConflit,
    bool IaConfiguree,
    bool RetoucheActive = false);

/// <summary>
/// Ce que le démarrage ouvre (§17.8) — deux chemins qui ne se fondent jamais, plus le cas
/// où il n'y a rien à ouvrir du tout.
/// </summary>
public enum StartupRouteKind
{
    /// <summary>Le moteur se charge, sans écran : le cas de tous les jours.</summary>
    Normal = 0,

    /// <summary>Premier lancement — <c>OnboardingWindow</c>, un accueil (§17.4).</summary>
    Parcours = 1,

    /// <summary>Modèle absent alors que le parcours est terminé — <c>ModelDownloadWindow</c>,
    /// une réparation (§3.4, §11), inchangée.</summary>
    Telechargement = 2,
}

/// <summary>
/// La navigation du parcours (§17.3) : des fonctions PURES, sans état, sans fenêtre.
/// </summary>
public static class OnboardingFlow
{
    /// <summary>Le nombre de points de progression affichés (§17.2) : six, pour les six
    /// écrans qui précèdent le dernier — « C'est prêt » n'est pas une étape à parcourir.</summary>
    public const int NombreDePoints = 6;

    /// <summary>
    /// L'écran suivant quand on valide l'écran courant (§17.3). Porte les deux sauts
    /// conditionnels de navigation ; le troisième (« Retoucher ») est un contenu d'écran
    /// et vit dans <see cref="Gestes"/>.
    /// </summary>
    public static OnboardingScreen NextStep(OnboardingScreen courant, OnboardingState etat) => courant switch
    {
        // ① → ② : rien de conditionnel, le téléchargement part en arrière-plan (§17.4).
        OnboardingScreen.Bonjour => OnboardingScreen.Micro,

        // ② → ③, ou l'écran de conflit À SA PLACE si la touche était déjà prise (§17.5).
        OnboardingScreen.Micro => ApresLeMicro(etat),

        // ③ (ou le conflit résolu) → ④, en passant par l'attente SI le modèle n'est pas
        // prêt. Sur une connexion correcte, l'attente ne se montre jamais (§17.3 point 1).
        OnboardingScreen.Touche or OnboardingScreen.ConflitTouche => ApresLaTouche(etat),

        // ⟳ → ④ quand le modèle est là, ⑤ sinon (§17.10 point 11) : « Continuer » sur
        // l'attente ou sur la panne réseau SAUTE l'essai, qui ne pourrait rien démontrer.
        // C'est le pendant exact du premier saut du §17.3 — l'attente est sautée quand le
        // modèle est prêt, l'essai est sauté quand il ne l'est pas.
        OnboardingScreen.Attente => ApresLAttente(etat),

        OnboardingScreen.Dictee => OnboardingScreen.Ia,
        OnboardingScreen.Ia => OnboardingScreen.Gestes,
        OnboardingScreen.Gestes => OnboardingScreen.Pret,

        // ⑦ est terminal : la fenêtre se ferme, elle ne navigue pas plus loin.
        OnboardingScreen.Pret => OnboardingScreen.Pret,

        // Une valeur inconnue ramène au premier écran, jamais une exception : le contrat
        // du §17.3 vaut aussi pour une valeur qu'un fichier de réglages aurait inventée.
        _ => OnboardingScreen.Bonjour,
    };

    /// <summary>
    /// « Passer » (§17.6) : saute droit au dernier écran, depuis n'importe quel autre.
    /// Il ne fait PAS d'autre chose — le téléchargement du modèle continue derrière, sans
    /// lui l'application ne transcrirait rien. Sur le dernier écran, « Passer » n'existe
    /// pas (<see cref="PasserDisponible"/>) et la fonction n'y bouge rien.
    /// </summary>
    public static OnboardingScreen Passer(OnboardingScreen courant)
        => PasserDisponible(courant) ? OnboardingScreen.Pret : courant;

    /// <summary>« Passer » est présent sur tous les écrans SAUF le dernier (§17.6).</summary>
    public static bool PasserDisponible(OnboardingScreen ecran) => ecran != OnboardingScreen.Pret;

    /// <summary>
    /// La reprise à l'étape (§17.7) : l'écran où le parcours avait été interrompu. La
    /// valeur vient de <c>onboarding.step</c>, déjà bornée par <c>Sanitize</c> (§10.1) —
    /// on la borne malgré tout ici, parce qu'une fonction pure ne suppose jamais que son
    /// appelant a fait le travail.
    /// </summary>
    public static OnboardingScreen Reprendre(int etape)
        => (OnboardingScreen)SettingsBounds.ClampOnboardingStep(etape);

    /// <summary>
    /// La reprise à l'étape, RÉÉVALUÉE d'après l'état de la machine (§17.10 point 13).
    /// Fonction PURE.
    ///
    /// <para>Les écrans conditionnels ne sont jamais persistés (§17.7) : ils se déduisent.
    /// Une reprise qui se contentait de l'étape mémorisée ouvrait donc l'écran ③ alors que
    /// le raccourci était toujours confisqué, et l'écran ④ alors que le modèle n'était pas
    /// là — c'est-à-dire exactement les deux écrans que <see cref="NextStep"/> aurait
    /// remplacés si l'on y était arrivé par le parcours normal. La reprise applique donc
    /// les mêmes substitutions, et pas d'autres.</para>
    /// </summary>
    public static OnboardingScreen Reprendre(int etape, OnboardingState etat)
    {
        var ecran = Reprendre(etape);

        return ecran switch
        {
            OnboardingScreen.Touche when etat.RaccourciEnConflit => OnboardingScreen.ConflitTouche,
            OnboardingScreen.Dictee when !etat.ModelePret => OnboardingScreen.Attente,
            _ => ecran,
        };
    }

    /// <summary>
    /// §17.10 point 13 : le départ du téléchargement est-il à RATTRAPER ? Fonction PURE.
    ///
    /// <para>L'écran ① est le seul à lancer l'installation (§17.4, ①). Reprendre à
    /// l'écran ② ou plus loin ne le revisite jamais : sans ce rattrapage, l'écran d'attente
    /// montrait « pas démarré » indéfiniment, les boutons de relance exigeant un échec
    /// préalable. Le scénario est celui du rapport — reprise à l'étape 2 sans modèle,
    /// « Continuer » ⇒ attente, 0 tentative, pour toujours.</para>
    /// </summary>
    /// <param name="ecranDeReprise">L'écran où le parcours reprend.</param>
    /// <param name="modelePret">Le modèle est déjà installé et valide (§3.5).</param>
    /// <param name="dejaDemarre">Une tentative a déjà été lancée dans CETTE exécution.</param>
    public static bool DepartARattraper(OnboardingScreen ecranDeReprise, bool modelePret, bool dejaDemarre)
        => ecranDeReprise != OnboardingScreen.Bonjour && !modelePret && !dejaDemarre;

    /// <summary>
    /// L'étape à écrire dans <c>onboarding.step</c> pour l'écran donné (§17.7). Les écrans
    /// conditionnels n'en sont pas : ils rendent l'étape nominale dont ils tiennent la
    /// place — l'attente rend ④ (la dictée est bien ce qui suit), le conflit rend ③.
    /// </summary>
    public static int EtapeAPersister(OnboardingScreen ecran) => ecran switch
    {
        OnboardingScreen.Attente => (int)OnboardingScreen.Dictee,
        OnboardingScreen.ConflitTouche => (int)OnboardingScreen.Touche,
        _ => SettingsBounds.ClampOnboardingStep((int)ecran),
    };

    /// <summary>Un écran conditionnel ou de panne — jamais un point de reprise (§17.7).</summary>
    public static bool EstConditionnel(OnboardingScreen ecran)
        => ecran is OnboardingScreen.Attente or OnboardingScreen.ConflitTouche;

    /// <summary>
    /// Le point de progression allumé (0 à <see cref="NombreDePoints"/> − 1), ou −1 quand
    /// les points ne s'affichent pas — c'est-à-dire sur le dernier écran (§17.2).
    /// </summary>
    public static int PointActif(OnboardingScreen ecran)
        => ecran == OnboardingScreen.Pret ? -1 : Math.Clamp(EtapeAPersister(ecran), 0, NombreDePoints - 1);

    /// <summary>
    /// Les gestes enseignés à l'écran ⑥ (§17.4, ⑥) — le troisième saut conditionnel du
    /// §17.3 : sans IA configurée, « Retoucher » DISPARAÎT de la liste. Jamais un contrôle
    /// grisé que personne ne sait expliquer.
    ///
    /// <para>Révision du 14/09/2026 (§17.10 point 8) : une IA configurée ne suffit pas, il
    /// faut aussi que le RACCOURCI de la retouche ait été enregistré. Le constat G08 : une
    /// clé saisie armait `ai.enabled` et faisait apparaître la ligne « Retoucher », mais
    /// `selectionRewrite.enabled` restait faux et son raccourci n'avait jamais été
    /// enregistré — l'écran enseignait un geste qui ne produisait rien.</para>
    /// </summary>
    public static IReadOnlyList<OnboardingGesture> Gestes(OnboardingState etat)
        => etat.IaConfiguree && etat.RetoucheActive
            ? new[] { OnboardingGesture.Dicter, OnboardingGesture.Retoucher }
            : new[] { OnboardingGesture.Dicter };

    /// <summary>
    /// Le gabarit d'un écran (§17.2) : les CLÉS du catalogue (§18.1) de son titre, de sa
    /// ligne de sous-titre et de son bouton — jamais du texte. La fenêtre ne fait que les
    /// résoudre : le gabarit ne bouge pas d'un écran à l'autre, seul son contenu change.
    ///
    /// <para>Deux clés portent un trou <c>{0}</c> (suffixe <c>_Format</c>) : le libellé du
    /// raccourci de dictée, qui vient de <c>HotkeySettings</c> et jamais d'un « Ctrl + ² »
    /// codé en dur — sur une disposition non française, le capuchon dirait faux (§17.4).</para>
    /// </summary>
    public static (string Titre, string SousTitre, string Bouton) Libelles(OnboardingScreen ecran) => ecran switch
    {
        OnboardingScreen.Bonjour => ("Parcours_Bonjour_Titre", "Parcours_Bonjour_SousTitre", "Parcours_Continuer"),
        OnboardingScreen.Micro => ("Parcours_Micro_Titre", "Parcours_Micro_SousTitre", "Parcours_Continuer"),
        OnboardingScreen.Touche => ("Parcours_Touche_Titre", "Parcours_Touche_SousTitre", "Parcours_Continuer"),
        OnboardingScreen.Attente => ("Parcours_Attente_Titre", "Parcours_Attente_SousTitre", "Parcours_Continuer"),
        OnboardingScreen.ConflitTouche => ("Parcours_Conflit_Titre", "Parcours_Conflit_SousTitre", "Parcours_Continuer"),
        OnboardingScreen.Dictee => ("Parcours_Dictee_Titre_Format", "Parcours_Dictee_SousTitre", "Parcours_Continuer"),
        OnboardingScreen.Ia => ("Parcours_Ia_Titre", "Parcours_Ia_SousTitre", "Parcours_Continuer"),
        OnboardingScreen.Gestes => ("Parcours_Gestes_Titre", "Parcours_Gestes_SousTitre", "Parcours_Continuer"),
        // ⑦ : le seul écran dont le bouton n'est pas « Continuer » — on ne continue plus,
        // on commence (maquette `Fin.dc.html`).
        OnboardingScreen.Pret => ("Parcours_Pret_Titre", "Parcours_Pret_SousTitre_Format", "Parcours_Commencer"),
        _ => Libelles(OnboardingScreen.Bonjour),
    };

    /// <summary>
    /// Le branchement au démarrage (§17.8) : lequel des deux chemins prend la main, ou
    /// aucun. Fonction PURE — elle ne regarde ni le disque ni l'horloge : la présence du
    /// modèle (§3.5) lui est DONNÉE, déjà constatée par l'appelant.
    ///
    /// <para>Les deux chemins ne se fondent pas : le parcours est un accueil, l'écran de
    /// téléchargement est une réparation, courte et sans cérémonie. Une installation déjà
    /// faite ne revoit donc <b>jamais</b> les sept écrans, même modèle disparu — c'est le
    /// seul rôle de <c>completed</c> ici, et <c>step</c> n'y intervient pas : il dit où
    /// reprendre, pas s'il faut reprendre (§17.7).</para>
    /// </summary>
    /// <param name="onboarding">Le nœud <c>onboarding</c> des réglages (§10.1). Un nœud
    /// absent ou nul a déjà été réparé en <c>Completed = true</c> par sa fabrique — un
    /// fichier antérieur au parcours appartient à une installation existante.</param>
    /// <param name="modelePresent">Le modèle est installé et valide (§3.5).</param>
    public static StartupRouteKind StartupRoute(OnboardingSettings onboarding, bool modelePresent)
    {
        ArgumentNullException.ThrowIfNull(onboarding);

        // §17.8 premier point : le premier lancement, et lui seul, ouvre le parcours — qui
        // pilote lui-même le téléchargement (§17.4, ①). L'état du modèle ne change rien
        // ici : un modèle déjà présent fait seulement SAUTER l'écran d'attente (§17.3).
        if (!onboarding.Completed) return StartupRouteKind.Parcours;

        // §17.8 deuxième point : parcours terminé mais modèle absent (dossier supprimé,
        // installation corrompue) ⇒ le chemin actuel, `ModelDownloadWindow`, inchangé.
        if (!modelePresent) return StartupRouteKind.Telechargement;

        return StartupRouteKind.Normal;
    }

    /// <summary>
    /// §17.10 point 2 : la vérification des mises à jour (§12.5) est-elle autorisée ?
    /// Fonction PURE. Le réglage <c>behavior.checkForUpdates</c> vaut VRAI sur une
    /// installation neuve, et le moteur se charge PENDANT le parcours : sans cette
    /// seconde condition, une installation Velopack neuve contacte le service de mise à
    /// jour au beau milieu d'un accueil qui annonce que tout reste hors ligne (§17.9
    /// point 1). Un 404 de dépôt privé est une requête réseau <b>partie</b>, pas une
    /// requête absente — le no-op des builds de développement masque simplement le départ.
    ///
    /// <para>Le premier lancement ne vérifie donc rien du tout : le parcours ne se termine
    /// qu'après le chargement du moteur, seul moment où la vérification part. C'est
    /// assumé — le démarrage suivant la fera, et une installation qui vient d'être posée
    /// est par construction la plus récente que l'utilisateur ait pu obtenir.</para>
    /// </summary>
    public static bool VerificationDeMajAutorisee(bool reglageActif, OnboardingSettings? onboarding)
        => reglageActif && onboarding is { Completed: true };

    // ------------------------------------------------------------------ sauts internes

    private static OnboardingScreen ApresLeMicro(OnboardingState etat)
        => etat.RaccourciEnConflit ? OnboardingScreen.ConflitTouche : OnboardingScreen.Touche;

    private static OnboardingScreen ApresLaTouche(OnboardingState etat)
        => etat.ModelePret ? OnboardingScreen.Dictee : OnboardingScreen.Attente;

    /// <summary>
    /// §17.10 point 11 : quitter l'attente — ou sa panne réseau — sans modèle saute
    /// l'écran ④. Un écran de première dictée sans moteur n'a rien à démontrer : il
    /// afficherait une invitation à appuyer sur un raccourci qui ne peut rien ouvrir.
    /// </summary>
    private static OnboardingScreen ApresLAttente(OnboardingState etat)
        => etat.ModelePret ? OnboardingScreen.Dictee : OnboardingScreen.Ia;
}
