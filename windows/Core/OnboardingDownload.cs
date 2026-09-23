// Core/OnboardingDownload.cs — l'écran d'attente CONDITIONNEL du parcours de premier
// lancement (§17.4, ⟳) et l'écran de panne réseau (§17.5 point 3).
//
// Le cœur du plan 31 : aujourd'hui l'attente EST l'installation ; désormais elle court
// derrière les écrans ② et ③, et cet écran n'existe QUE si la première dictée est
// atteinte avant la fin du téléchargement. Sur une connexion correcte, il ne se montre
// jamais — et c'est `OnboardingFlow.NextStep` qui le saute, sur l'état que cette classe
// rend (`ModelePret`).
//
// Quatre règles, et ce sont elles qui coûteraient cher si elles cédaient :
//
//   1. LA PROGRESSION EST CELLE DE L'INSTALLATION. Ce qui s'affiche vient des deux
//      `IProgress` de `DownloadAndInstallAsync` (§3.4) — jamais une barre décorative qui
//      avancerait toute seule pendant qu'il ne se passe rien.
//   2. LA CAUSE S'AFFICHE TELLE QUELLE. Le libellé est celui de `ModelDownloader.Describe`,
//      fonction pure du §3.4 — jamais un message deviné (révision AST-09a). Il est RELU
//      ici depuis la cause, et non repris du champ `Message` du résultat : ainsi un
//      appelant (ou un double de test) ne peut pas glisser à l'écran un texte que
//      `Describe` n'a pas écrit.
//   3. `AlreadyRunning` NE RELANCE JAMAIS. Le verrou `models\install.lock` (§3.4 point 7)
//      reste la SEULE autorité sur la concurrence : le parcours l'observe, il ne le
//      contourne pas. Une seconde tentative serait refusée par le verrou de toute façon —
//      la lancer ne ferait que mentir à l'utilisateur sur ce qui se passe.
//   4. RIEN N'EST DÉCIDÉ DANS LA VUE. L'installation entre par un DÉLÉGUÉ : la suite de
//      tests éprouve la décision sans réseau, sans disque et sans fenêtre (doctrine
//      `BuildInvocation`, Annexe D 92-93).

using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>Où en est la tentative d'installation du modèle, vue du parcours (§17.4, ⟳).</summary>
public enum TelechargementEtat
{
    /// <summary>Rien n'est parti : l'écran ① n'a pas encore été quitté (§17.4, ①).</summary>
    PasDemarre = 0,

    /// <summary>Une tentative court — c'est ce que l'écran d'attente montre.</summary>
    EnCours = 1,

    /// <summary>Le modèle est installé et activé (§3.4) : l'écran d'attente est sauté.</summary>
    Reussi = 2,

    /// <summary>La tentative s'est soldée par une cause (§3.4) : écran de panne (§17.5 point 3).</summary>
    Echoue = 3,
}

/// <summary>
/// L'installation du modèle, c'est-à-dire <see cref="ModelDownloader.DownloadAndInstallAsync"/>
/// en production (§3.4). Injectée : la suite de tests ne télécharge rien, n'écrit rien sur
/// le disque et ne touche jamais au verrou `install.lock`.
/// </summary>
public delegate Task<ModelInstallResult> InstallationDuModele(
    IProgress<string> phase,
    IProgress<double> pourcentage,
    CancellationToken jeton);

/// <summary>
/// L'écran d'attente conditionnel (§17.4, ⟳) et sa panne (§17.5 point 3). Sans fenêtre,
/// sans réseau : la classe ne fait qu'observer une installation et dire ce qu'elle voit.
/// </summary>
public sealed class OnboardingDownload : IDisposable
{
    private readonly Logger _log;
    private readonly InstallationDuModele _installer;
    private readonly bool _dejaInstalle;
    private CancellationTokenSource _annulation = new();
    private bool _jete;

    /// <param name="log">Journal (§13) : les phases, les pourcentages et les causes —
    /// jamais une URL, jamais un chemin d'utilisateur.</param>
    /// <param name="installer">L'installation elle-même (§3.4).</param>
    /// <param name="modeleDejaInstalle">Le modèle est déjà là et valide (§3.5) au moment
    /// où le parcours commence — l'écran d'attente n'a alors aucune raison d'exister, même
    /// si aucune tentative n'a jamais tourné.</param>
    public OnboardingDownload(Logger log, InstallationDuModele installer, bool modeleDejaInstalle = false)
    {
        _log = log;
        _installer = installer;
        _dejaInstalle = modeleDejaInstalle;
    }

    /// <summary>Où en est la tentative (§17.4, ⟳).</summary>
    public TelechargementEtat Etat { get; private set; } = TelechargementEtat.PasDemarre;

    /// <summary>La cause du dernier échec (§3.4) — <c>None</c> tant qu'il n'y en a pas.</summary>
    public ModelInstallIssue Cause { get; private set; } = ModelInstallIssue.None;

    /// <summary>La progression RÉELLE rendue par l'installation : 0 à 100, ou −1 quand elle
    /// est indéterminée (§3.4). Jamais une valeur inventée par la vue.</summary>
    public double Pourcentage { get; private set; } = -1;

    /// <summary>La phase courante, telle que l'installation la rapporte (§3.4).</summary>
    public string Phase { get; private set; } = "";

    /// <summary>La tentative en cours — réservée aux tests et à l'arrêt : la vue ne
    /// l'attend jamais, sinon l'attente bloquerait le fil d'interface (§17.4, ①).</summary>
    internal Task? Tentative { get; private set; }

    /// <summary>La progression a bougé. Levé depuis le fil de l'installation : un abonné
    /// d'interface marshale (§ threading, `Dispatcher.BeginInvoke`).</summary>
    public event EventHandler? Avance;

    /// <summary>La tentative s'est terminée — réussie ou non. Même contrainte de fil que
    /// <see cref="Avance"/>.</summary>
    public event EventHandler? Fini;

    /// <summary>Le modèle est prêt : c'est CE drapeau qui fait sauter l'écran d'attente
    /// dans <see cref="OnboardingFlow.NextStep"/> (§17.3 point 1).</summary>
    public bool ModelePret => ModeleEstPret(Etat, _dejaInstalle);

    /// <summary>L'écran de panne prend la place du contenu d'attente (§17.5 point 3).</summary>
    public bool EcranDePanne => Etat == TelechargementEtat.Echoue;

    /// <summary>Le libellé de la cause, RELU depuis <see cref="ModelDownloader.Describe"/>
    /// (§3.4) : telle quelle, jamais devinée, jamais reprise d'ailleurs.</summary>
    public string Message => ModelDownloader.Describe(Cause);

    /// <summary>« Réessayer » est proposé (§17.5 point 3) — sauf sur
    /// <see cref="ModelInstallIssue.AlreadyRunning"/> (§17.4, ⟳).</summary>
    public bool PeutReessayer => RelanceAutorisee(Etat, Cause);

    // ------------------------------------------------------------------ fonctions pures

    /// <summary>
    /// Le modèle est-il prêt (§17.3 point 1) ? Fonction PURE : soit il était déjà installé
    /// quand le parcours a commencé, soit la tentative a réussi. Tout le reste — y compris
    /// une tentative qui court encore — vaut « pas prêt », et l'écran d'attente apparaît.
    /// </summary>
    public static bool ModeleEstPret(TelechargementEtat etat, bool dejaInstalle)
        => dejaInstalle || etat == TelechargementEtat.Reussi;

    /// <summary>
    /// Une relance est-elle autorisée (§17.4, ⟳) ? Fonction PURE. Deux refus, chacun
    /// suffisant : il n'y a rien à relancer tant qu'aucune tentative n'a échoué, et
    /// <see cref="ModelInstallIssue.AlreadyRunning"/> dit qu'une AUTRE installation tient
    /// déjà le verrou (§3.4 point 7) — le parcours l'observe, il ne lui passe pas devant.
    /// </summary>
    public static bool RelanceAutorisee(TelechargementEtat etat, ModelInstallIssue cause)
        => etat == TelechargementEtat.Echoue && cause != ModelInstallIssue.AlreadyRunning;

    /// <summary>
    /// La clé du titre de l'écran de panne (§17.5 point 3). Fonction PURE : « Connexion
    /// interrompue » ne se dit que lorsque la cause EST la connexion — annoncer une panne
    /// de réseau à qui a le disque plein, ce serait deviner, et l'envoyer chercher un
    /// coupable inexistant. Le détail, lui, reste celui de <see cref="Message"/>.
    /// </summary>
    public static string CleDuTitre(ModelInstallIssue cause)
        => cause is ModelInstallIssue.Network or ModelInstallIssue.TimedOut
            ? "Parcours_Reseau_Titre"
            : "Parcours_Attente_Panne_Titre";

    /// <summary>
    /// La clé du sous-titre de l'écran de panne (§17.5 point 3). Fonction PURE : la phrase
    /// de la maquette dit OÙ la tentative s'est arrêtée (« Arrêté à 68 % ») — encore
    /// faut-il que la progression ait été connue. Indéterminée (−1), la phrase se dit sans
    /// le chiffre plutôt qu'avec un « −1 % ».
    /// </summary>
    public static string CleDuSousTitre(double pourcentage)
        => pourcentage >= 0
            ? "Parcours_Attente_Panne_SousTitre_Format"
            : "Parcours_Attente_Panne_SousTitre";

    // ------------------------------------------------------------------ la tentative

    /// <summary>
    /// Le départ du téléchargement, à la sortie de l'écran ① (§17.4, ①) : exactement une
    /// fois. Rend la main tout de suite — le travail court derrière les écrans ② et ③.
    /// Rend <c>false</c> quand il n'y avait rien à lancer (déjà parti, ou modèle déjà là).
    /// </summary>
    public bool Demarrer()
    {
        if (_dejaInstalle)
        {
            _log.Info("Parcours, ⟳ : modèle déjà installé — aucune tentative (§3.5).");
            return false;
        }

        if (Etat != TelechargementEtat.PasDemarre) return false;

        Lancer("départ");
        return true;
    }

    /// <summary>
    /// « Réessayer » (§17.5 point 3) : relance la tentative, sous le MÊME verrou. Rend
    /// <c>false</c> quand la relance n'est pas autorisée — en particulier sur
    /// <see cref="ModelInstallIssue.AlreadyRunning"/>, où une seconde tentative n'aurait
    /// aucun effet sinon d'aller se cogner au verrou d'une autre installation.
    /// </summary>
    public bool Reessayer()
    {
        if (!PeutReessayer)
        {
            _log.Info("Parcours, ⟳ : relance refusée — état " + Etat + ", cause " + Cause + " (§17.4).");
            return false;
        }

        Cause = ModelInstallIssue.None;
        Pourcentage = -1;
        Phase = "";
        Lancer("relance");
        return true;
    }

    /// <summary>
    /// Annule la tentative en cours — c'est ce que fait la fermeture de la fenêtre, comme
    /// aujourd'hui (§3.4). L'annulation se classe en <c>Canceled</c> par l'installation
    /// elle-même : rien n'est interprété ici.
    /// </summary>
    public void Annuler()
    {
        if (Etat != TelechargementEtat.EnCours) return;
        _log.Info("Parcours, ⟳ : tentative annulée.");
        try { _annulation.Cancel(); } catch (ObjectDisposedException) { /* déjà jetée */ }
    }

    /// <summary>Libère le jeton d'annulation ; annule d'abord ce qui court encore.</summary>
    public void Dispose()
    {
        if (_jete) return;
        _jete = true;
        Annuler();
        _annulation.Dispose();
        GC.SuppressFinalize(this);
    }

    private void Lancer(string raison)
    {
        // Un jeton neuf par tentative : celui de la précédente peut avoir été annulé, et
        // un jeton déjà annulé ferait échouer la relance avant même le premier octet.
        if (Etat != TelechargementEtat.PasDemarre)
        {
            _annulation.Dispose();
            _annulation = new CancellationTokenSource();
        }

        Etat = TelechargementEtat.EnCours;
        _log.Info("Parcours, ⟳ : installation du modèle — " + raison + " (§3.4).");
        Tentative = ExecuterAsync(_annulation.Token);
    }

    private async Task ExecuterAsync(CancellationToken jeton)
    {
        var phase = new Rapporteur<string>(texte =>
        {
            Phase = texte;
            Avance?.Invoke(this, EventArgs.Empty);
        });

        var pourcentage = new Rapporteur<double>(valeur =>
        {
            Pourcentage = valeur;
            Avance?.Invoke(this, EventArgs.Empty);
        });

        ModelInstallResult resultat;
        try
        {
            resultat = await _installer(phase, pourcentage, jeton).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // `DownloadAndInstallAsync` ne lève pas (§3.4) — mais le contrat de la classe
            // ne repose pas là-dessus : une exception se CLASSE par la fonction pure du
            // §3.4, elle ne remonte pas jusqu'à faire tomber un `Task` non observé.
            var cause = ModelDownloader.Classify(ex, jeton.IsCancellationRequested);
            _log.Error("Parcours, ⟳ : installation interrompue — " + cause, ex);
            resultat = new ModelInstallResult(cause, ModelDownloader.Describe(cause));
        }

        Cause = resultat.Issue;
        Etat = resultat.Succeeded ? TelechargementEtat.Reussi : TelechargementEtat.Echoue;
        if (resultat.Succeeded) Pourcentage = 100;

        _log.Info("Parcours, ⟳ : installation terminée — " + Cause + " (§17.4).");
        Fini?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Un <see cref="IProgress{T}"/> SYNCHRONE. <c>Progress&lt;T&gt;</c> reposte sur le
    /// contexte de synchronisation capturé à sa construction : ici, celui du fil qui a
    /// quitté l'écran ①. La progression arriverait donc en différé, et un test n'aurait
    /// aucun moment où l'observer sûrement. La vue, elle, marshale explicitement.
    /// </summary>
    private sealed class Rapporteur<T> : IProgress<T>
    {
        private readonly Action<T> _quoiFaire;

        public Rapporteur(Action<T> quoiFaire) => _quoiFaire = quoiFaire;

        public void Report(T value) => _quoiFaire(value);
    }
}
