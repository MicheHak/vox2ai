// UI/OnboardingWindow.xaml.cs — la COQUILLE du parcours de premier lancement (§17.1, §17.2).
//
// Ce fichier ne décide de rien : toute la navigation est dans `OnboardingFlow` (§17.3),
// une fonction pure testée sans fenêtre. Ici, seulement le gabarit — bandeau, titre, une
// ligne de sous-titre, l'emplacement du contenu, un bouton, les points de progression —
// et l'obéissance à ce que la fonction rend.
//
// Le contenu des écrans (langue, micro, touche, dictée, IA, gestes) est posé par les lots
// suivants dans `Contenu` : la coquille leur laisse cet emplacement et rien d'autre.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI.Controls;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

/// <summary>
/// La fenêtre unique du parcours de premier lancement (§17.1) : elle change de page, elle
/// ne se démultiplie pas. Fond sombre sans chrome — exception bornée au §7.10.1.
/// </summary>
public partial class OnboardingWindow : Window
{
    private readonly List<Rectangle> _points = new();
    private readonly DispatcherTimer _horlogeMicro;
    private OnboardingScreen _ecran;
    private TextBlock? _alerte;

    // ② Micro (§17.4, ②) : les éléments que la boucle de mesure met à jour, et l'état de
    // l'écran de panne — reconstruit seulement quand il BASCULE, jamais à chaque tick.
    private OndeDuMicro? _vumetre;
    private TextBlock? _verdictTexte;
    private string? _microChoisi;     // ID WASAPI ; null = défaut Windows, rôle Console (§5.1.4)
    private bool _panneMicro;

    // §17.10 point 5 : l'écran ② est abonné à la vie du micro — liste des appareils et
    // arrêt inattendu de la capture — tant qu'il est affiché, et pas une seconde de plus :
    // un événement levé depuis un thread COM ou audio arriverait sinon sur un écran qui
    // n'existe plus. La PROPRIÉTÉ de la capture, elle, vit dans `MicroDuParcours`
    // (§17.10 point 7) : `Fermer` ne referme que ce que `Ouvrir` a ouvert.
    private bool _abonneAuMicro;

    // §17.10 point 7 : la capture a-t-elle été ouverte PAR CET ÉCRAN ? La vue ne demande
    // la fermeture que dans ce cas. `MicroDuParcours` porte la même garde de son côté —
    // deux verrous sur la même porte, parce que le défaut qu'ils ferment (couper le flux
    // d'une session vivante, G07) est silencieux et ne se voit qu'au micro réel.
    private bool _captureDuTest;

    // §17.10 point 7 : une dictée d'essai a pu être ouverte depuis l'écran ④. On ne la
    // fait terminer QU'UNE FOIS — quitter l'écran puis fermer la fenêtre passerait sinon
    // deux fois par l'orchestrateur, ce qui est inoffensif mais brouille la lecture.
    private bool _dicteeAConclure;

    // L'alerte d'un périphérique NON retenu (§17.10 point 4, §9.7) : construite masquée,
    // elle ne s'efface jamais toute seule une fois montrée.
    private TextBlock? _alerteMicro;

    // ③ Touche (§17.4, ③) : « Changer la touche » troque les capuchons contre le champ
    // de capture, SUR le même écran — le conflit du §17.5 point 2, lui, est un écran.
    private bool _changerLaTouche;
    private TextBlock? _alerteTouche;

    // ⟳ Attente (§17.4, ⟳) : les éléments que la progression met à jour, et l'état de
    // l'écran de panne réseau (§17.5 point 3) — reconstruit quand il BASCULE, pas à
    // chaque octet reçu.
    private OnboardingDownload? _telechargement;
    private TextBlock? _pourcentageTexte;
    private TextBlock? _phaseTexte;
    private bool _panneReseau;

    // ④ Première dictée (§17.4, ④) : les deux éléments que le texte de la session met à
    // jour. Rien d'autre n'est sur ce chemin — ni injection, ni presse-papiers (§17.9
    // point 4) : l'écran AFFICHE le texte, il ne le fait pas voyager.
    private OnboardingTrial? _essai;
    private TextBlock? _essaiTexte;
    private TextBlock? _essaiIndication;
    private TextBlock? _essaiAlerte;
    private ScrollViewer? _essaiDefilement;

    // §17.10 point 12 : l'écran ④ distingue quatre états, et deux d'entre eux ne se
    // déduisent pas du texte reçu — le moteur est-il chargé (§5.8), une session est-elle
    // ouverte (§4.3). L'appelant les POUSSE ; la fenêtre ne va rien constater elle-même.
    private bool _moteurPret;
    private bool _sessionActive;

    // ⑤ l'IA (§17.4, ⑤) : la carte montrée comme retenue tant qu'on n'a pas validé —
    // « Plus tard » au départ, le choix qui n'engage rien. Ce qui S'ÉCRIT est décidé par
    // `OnboardingIa`, jamais ici.
    private ChoixIa _choixIa = ChoixIa.PlusTard;
    private PasswordBox? _iaCleBox;
    private TextBlock? _iaMessage;

    // ⑦ « C'est prêt » (§17.4, ⑦) : l'alerte d'une fin NON enregistrée. Ce qui s'écrit est
    // décidé par `OnboardingFin`, et rien ne s'annonce « c'est prêt » sans un
    // `PersistResult` réussi (§9.7) — le patron d'AST-10.
    private TextBlock? _finMessage;

    /// <summary>
    /// Construit la fenêtre et se place à l'étape de reprise (§17.7) : tuer l'application
    /// au troisième écran ne renvoie pas au premier. La valeur vient de
    /// <c>onboarding.step</c> ; <see cref="OnboardingFlow.Reprendre"/> la borne.
    /// </summary>
    public OnboardingWindow(int etapeDeReprise)
    {
        InitializeComponent();

        // §7.5 : le RMS ne se lit pas plus de 15 fois par seconde, ici comme au test du
        // micro des paramètres (§5.1.7). L'horloge est créée AVANT le premier `Afficher` :
        // c'est lui qui l'arme quand l'écran de reprise est déjà l'écran ②.
        _horlogeMicro = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / OnboardingMicro.MesuresParSeconde),
        };
        _horlogeMicro.Tick += OnMesureDuMicro;

        ConstruireLesPoints();
        AnimerLAura();
        Afficher(OnboardingFlow.Reprendre(etapeDeReprise));
    }

    /// <summary>L'écran affiché — lecture seule pour l'extérieur : on navigue par
    /// <see cref="OnboardingFlow"/>, jamais en écrivant l'écran courant.</summary>
    internal OnboardingScreen EcranCourant => _ecran;

    /// <summary>
    /// L'état de la machine dont dépendent les sauts conditionnels du §17.3 (modèle prêt,
    /// raccourci en conflit, IA configurée). Les lots suivants le tiennent à jour ; la
    /// coquille ne fait que le passer à <see cref="OnboardingFlow.NextStep"/>.
    /// </summary>
    internal OnboardingState Etat { get; set; }

    /// <summary>
    /// Le libellé du raccourci de dictée, tel que la disposition clavier le rend (§6.1) —
    /// jamais un « Ctrl + ² » codé en dur dans la vue : sur une disposition non française,
    /// le capuchon dirait faux (§17.4, ③).
    /// </summary>
    internal string LibelleRaccourciDicter { get; set; } = HotkeySettings.CreateDefault().Display;

    /// <summary>Le libellé du raccourci de retouche de sélection (§7.13), pour la ligne
    /// « Retoucher » de l'écran ⑥ — même règle que ci-dessus : il vient des réglages, et
    /// la ligne DISPARAÎT quand aucune IA n'a été configurée (§17.4, ⑥).</summary>
    internal string LibelleRaccourciRetoucher { get; set; }
        = HotkeySettings.CreateSelectionDefault().Display;

    /// <summary>§17.10 point 16 : la dictée continue (§7.19.2) est-elle DÉJÀ armée ? La
    /// ligne de mention de l'écran ⑥ ne décrit que ce qui est.</summary>
    internal bool DicteeContinueActive { get; set; }

    /// <summary>§17.10 point 16 : la palette de favoris (§7.17.1) est-elle DÉJÀ active ?
    /// Elle l'est PAR DÉFAUT — d'où le constat A04, un texte qui invitait à l'activer
    /// alors que son hook était posé.</summary>
    internal bool PaletteDeFavorisActive { get; set; }

    /// <summary>Appelé à chaque changement d'écran, avec l'étape à persister (§17.7).
    /// La coquille n'écrit rien elle-même : l'écriture passe par le chemin du §9.7.</summary>
    internal Action<OnboardingScreen>? SurChangementDEcran { get; set; }

    /// <summary>
    /// §17.10 point 1 : la bascule de la session d'ESSAI, à l'écran ④. Ce n'est PAS
    /// <c>ToggleDictation</c> : la session est démarrée sans fenêtre cible, sans
    /// <c>FocusProbe</c> (§7.9) et sans repli presse-papiers — rien ne sort du processus
    /// (§17.9 point 4). Rend le message à afficher quand la session n'a pas pu démarrer
    /// (aucun micro, état incompatible), <c>null</c> quand tout s'est bien passé.
    /// </summary>
    internal Func<string?>? BasculerLEssai { get; set; }

    /// <summary>
    /// §17.10 point 7 : termine une session d'essai encore vivante quand on quitte
    /// l'écran ④ — par son ORCHESTRATEUR, jamais en coupant la capture sous elle. Appelé
    /// aussi à la fermeture de la fenêtre.
    /// </summary>
    internal Action? TerminerLEssaiEnCours { get; set; }

    /// <summary>
    /// L'écran ① (§17.4, ①) : la langue retenue et le départ du téléchargement du modèle.
    /// Toute la décision est là-bas, la fenêtre ne fait que la dire — et elle tolère son
    /// absence : la coquille se construit et s'affiche même quand l'appelant ne l'a pas
    /// encore câblée (§17.1).
    /// </summary>
    internal OnboardingWelcome? Accueil { get; set; }

    /// <summary>
    /// L'écran ② (§17.4, ②) : le verdict du micro et l'écran de panne. Comme pour l'écran ①,
    /// la coquille tolère son absence — sans lui, le bouton reste simplement disponible et
    /// aucune capture n'est ouverte.
    /// </summary>
    internal OnboardingMicro? Micro { get; set; }

    /// <summary>
    /// L'écran ③ (§17.4, ③) et son écran de conflit (§17.5 point 2). Comme les
    /// précédents, la coquille tolère son absence : sans lui, les capuchons se lisent
    /// encore, mais aucun appui ne fait avancer et aucun remplaçant ne se retient.
    /// </summary>
    internal OnboardingHotkey? Touche { get; set; }

    /// <summary>
    /// L'écran d'attente CONDITIONNEL (§17.4, ⟳) et sa panne réseau (§17.5 point 3). La
    /// fenêtre s'abonne à sa progression et à sa fin — et s'en désabonne : un événement levé
    /// depuis le fil de l'installation arriverait sinon sur une fenêtre fermée.
    /// </summary>
    internal OnboardingDownload? Telechargement
    {
        get => _telechargement;
        set
        {
            if (_telechargement is not null)
            {
                _telechargement.Avance -= OnTelechargementAvance;
                _telechargement.Fini -= OnTelechargementFini;
            }

            _telechargement = value;

            if (value is not null)
            {
                value.Avance += OnTelechargementAvance;
                value.Fini += OnTelechargementFini;
            }
        }
    }

    /// <summary>
    /// L'écran ④ (§17.4, ④) : la première dictée, par ÉCOUTE de la session. La fenêtre
    /// s'abonne à son texte — et s'en désabonne : un événement levé depuis le fil de la
    /// session arriverait sinon sur une fenêtre fermée. Poser la valeur alors que l'écran ④
    /// est déjà affiché (reprise à l'étape, §17.7) met aussitôt l'écoute en route.
    /// </summary>
    internal OnboardingTrial? Essai
    {
        get => _essai;
        set
        {
            if (_essai is not null)
            {
                _essai.TexteChange -= OnEssaiTexteChange;
                _essai.Quitter();
            }

            _essai = value;

            if (value is null) return;

            value.TexteChange += OnEssaiTexteChange;
            if (_ecran != OnboardingScreen.Dictee) return;

            value.Ecouter();
            AppliquerLEtatDeLEssai();
        }
    }

    /// <summary>
    /// L'écran ⑤ (§17.4, ⑤) : le choix d'IA et la saisie de la clé. Comme les précédents,
    /// la coquille tolère son absence — sans lui, les cartes se lisent, mais aucune clé
    /// n'est retenue et rien n'est écrit.
    /// </summary>
    internal OnboardingIa? Ia { get; set; }

    /// <summary>
    /// L'écran ⑦ (§17.4, ⑦) : l'écriture de <c>onboarding.completed</c>, sous
    /// <c>PersistResult</c> (§9.7). Son absence — coquille non câblée — n'écrit rien et ne
    /// prétend rien : la fenêtre rend simplement la main.
    /// </summary>
    internal OnboardingFin? Fin { get; set; }

    /// <summary>
    /// Le micro de l'écran ② (§17.4, ②) : l'exacte surface dont l'écran a besoin —
    /// énumérer, ouvrir, fermer, lire un niveau, et être prévenu quand la liste change ou
    /// que la capture s'arrête (§17.10 points 5 et 7). En production
    /// <see cref="MicroDuParcours"/>, qui n'est que de la transmission vers
    /// `AudioDeviceManager` et `AudioCapture` — aucun chemin audio neuf, aucun octet audio
    /// sur disque (§13).
    /// </summary>
    internal IMicroDuParcours? Micros { get; set; }

    // --------------------------------------------------------------------- le gabarit

    /// <summary>Pose un écran dans le gabarit commun (§17.2) : seuls les textes, le
    /// contenu, la disponibilité de « Passer » et le point allumé changent.</summary>
    internal void Afficher(OnboardingScreen ecran)
    {
        _ecran = ecran;

        var (titre, sousTitre, bouton) = OnboardingFlow.Libelles(ecran);
        TitreTexte.Text = Composer(titre);
        SousTitreTexte.Text = Composer(sousTitre);
        BoutonPrincipal.Content = Loc.T(bouton);

        // Relu à CHAQUE écran, et pas seulement posé par `{loc:T}` à la construction :
        // l'écran ① change la langue en cours de route, et c'est le seul moment où elle
        // change sans redémarrage (§18.3). Le bandeau, lui, porte un nom propre.
        PasserBouton.Content = Loc.T("Parcours_Passer");

        // Le titre NATIF de la fenêtre est posé par `{loc:T}` à la construction, donc
        // avant le choix de l'écran ① : il se relit ici (§18.3, constat A02).
        Title = Loc.T("Parcours_Titre");

        // Le contenu du gabarit (§17.2) — l'emplacement que chaque écran remplit.
        Contenu.Content = ecran switch
        {
            OnboardingScreen.Bonjour => ConstruireLeChoixDeLangue(),
            OnboardingScreen.Micro => ConstruireLEcranDuMicro(),
            OnboardingScreen.Touche => ConstruireLEcranDeLaTouche(),
            OnboardingScreen.ConflitTouche => ConstruireLEcranDeConflit(),
            OnboardingScreen.Attente => ConstruireLEcranDAttente(),
            OnboardingScreen.Dictee => ConstruireLEcranDeLEssai(),
            OnboardingScreen.Ia => ConstruireLEcranDeLIa(),
            OnboardingScreen.Gestes => ConstruireLEcranDesGestes(),
            OnboardingScreen.Pret => ConstruireLEcranDeLaFin(),
            _ => null,
        };

        // ⑦ : le titre, le sous-titre et le bouton suivent l'état RÉEL (§17.10 point 9).
        // « C'est prêt » ne s'affiche qu'après un `PersistResult` réussi ; avant, l'écran
        // dit ce qu'il reste à faire ; après un échec, il dit l'échec — titre compris.
        if (ecran == OnboardingScreen.Pret) AppliquerLEnteteDeLaFin(Fin?.Verdict ?? FinVerdict.EnAttente);

        // Le bouton se réarme à chaque écran : seul l'écran ② le désarme, et seulement
        // tant qu'on n'a pas été entendu (§17.4, ②).
        BoutonPrincipal.IsEnabled = true;

        if (ecran == OnboardingScreen.Micro) EcouterLeMicro();
        else ArreterDEcouter();

        // ④ : l'écoute de la session est posée à l'ENTRÉE de l'écran et retirée dès qu'on
        // en sort (§17.4, ④) — y compris par « Passer », qui saute droit au dernier écran.
        if (ecran == OnboardingScreen.Dictee)
        {
            Essai?.Ecouter();
            _dicteeAConclure = true;
        }
        else
        {
            Essai?.Quitter();
        }

        // ⟳ : le titre, le sous-titre et le contenu dépendent de l'état de l'installation —
        // la panne (§17.5 point 3) prend la place du contenu d'attente, jamais l'inverse.
        if (ecran == OnboardingScreen.Attente) AppliquerLEtatDuTelechargement(reconstruire: true);

        // §17.4 ⑤ : la frontière de confidentialité n'appartient qu'à l'écran de l'IA.
        FrontiereTexte.Visibility = ecran == OnboardingScreen.Ia
            ? Visibility.Visible
            : Visibility.Collapsed;

        // §17.6 : « Passer » sur tous les écrans SAUF le dernier. Retiré, pas grisé.
        PasserBouton.Visibility = OnboardingFlow.PasserDisponible(ecran)
            ? Visibility.Visible
            : Visibility.Collapsed;

        AllumerLePoint(OnboardingFlow.PointActif(ecran));
        SurChangementDEcran?.Invoke(ecran);
    }

    /// <summary>Résout une clé du catalogue (§18.1) en comblant, le cas échéant, le trou
    /// du libellé de raccourci — les seules clés à trou du gabarit (§17.4).</summary>
    private string Composer(string cle)
        => cle.EndsWith("_Format", StringComparison.Ordinal)
            ? Loc.F(cle, LibelleRaccourciDicter)
            : Loc.T(cle);

    private void OnSuivantClick(object sender, RoutedEventArgs e) => Avancer();

    /// <summary>Valide l'écran courant (§17.3) — par le bouton du gabarit comme par
    /// l'appui réel sur le raccourci à l'écran ③ (§17.4, ③).</summary>
    private void Avancer()
    {
        // ⑦ est terminal : le bouton n'y navigue plus, il rend la main (§17.4, ⑦). La
        // fermeture de la fenêtre appartient à l'appelant, qui pose alors l'application
        // dans la zone de notification (§11).
        if (_ecran == OnboardingScreen.Pret)
        {
            // §17.4 ⑦ : `onboarding.completed` s'écrit ICI, et la fenêtre ne se ferme que
            // si l'écriture a réussi (§9.7). Une fin ratée laisse l'écran en place, le dit
            // et propose de réessayer — se fermer sur un échec, c'est promettre « c'est
            // prêt » à un parcours qui se rejouera au prochain démarrage (patron AST-10).
            if (!TerminerLeParcours()) return;

            Close();
            return;
        }

        // ⑤ : la validation de l'écran de l'IA peut REFUSER de laisser partir (§17.4, ⑤) —
        // une clé demandée et absente, un secret non écrit, des réglages non enregistrés
        // (§9.7). L'écran le dit alors et reste ; « Passer » (§17.6) n'est pas concerné.
        if (_ecran == OnboardingScreen.Ia && !ValiderLIa()) return;

        Quitter(_ecran);
        Afficher(OnboardingFlow.NextStep(_ecran, Etat));
    }

    /// <summary>
    /// « Passer » (§17.6, §17.10 point 10) : il TERMINE le parcours — il écrit
    /// `onboarding.completed` par le chemin du §9.7 et referme la fenêtre. Il ne dépose
    /// pas l'utilisateur sur l'écran ⑦ en lui demandant un clic de plus, et il n'annule
    /// pas le téléchargement du modèle, sans lequel l'application ne transcrirait rien.
    ///
    /// <para>Une écriture refusée ne se tait pas : l'écran ⑦ prend la place, dit l'échec
    /// et propose de réessayer — se fermer sur un refus promettrait un parcours terminé
    /// qui se rejouerait au prochain démarrage (patron AST-10).</para>
    /// </summary>
    private void OnPasserClick(object sender, RoutedEventArgs e)
    {
        Quitter(_ecran);

        if (!TerminerLeParcours())
        {
            Afficher(OnboardingFlow.Passer(_ecran));
            return;
        }

        Close();
    }

    /// <summary>
    /// Ce que la SORTIE d'un écran déclenche. Pour l'écran ① : le départ du téléchargement
    /// du modèle (§17.4, ①), par « Continuer » comme par « Passer » — « Passer » n'annule
    /// pas le téléchargement, sans lequel l'application ne transcrirait rien (§17.6).
    /// <see cref="OnboardingWelcome.Quitter"/> porte le « exactement une fois ».
    /// </summary>
    private void Quitter(OnboardingScreen ecran)
    {
        if (ecran == OnboardingScreen.Bonjour) Accueil?.Quitter();

        // §17.10 point 7 : une session d'essai encore vivante se termine par son
        // ORCHESTRATEUR avant qu'on quitte l'écran ④. La couper en arrêtant la capture
        // laisserait la session à `Listening` pour toujours : ses délais sont évalués sur
        // les échantillons, et il n'en arriverait plus un seul (§5.6.1).
        if (ecran == OnboardingScreen.Dictee) TerminerLaDicteeUneSeuleFois();

        // Revenir à l'écran ③ ne doit pas rouvrir le champ de capture : « Changer la
        // touche » est une demande, pas un état de l'écran.
        if (ecran is OnboardingScreen.Touche or OnboardingScreen.ConflitTouche)
            _changerLaTouche = false;
    }

    // ------------------------------------------------------------------ ② le micro

    /// <summary>
    /// Ouvre la capture et arme la boucle de mesure (§17.4, ②). Rien de neuf côté audio :
    /// `AudioDeviceManager`, `AudioCapture` et `LevelMeter` sont ceux du test du micro des
    /// paramètres (§5.1.7) — et aucun octet audio ne touche le disque (§13).
    /// </summary>
    private void EcouterLeMicro()
    {
        if (Micro is null) return;

        // §17.10 point 4 : l'écran repart du périphérique que le FICHIER porte — une
        // reprise à l'écran ② retrouve le micro déjà retenu, pas le défaut de Windows.
        _microChoisi ??= Micro.PeripheriqueRetenu;

        // §17.10 point 5 : la liste des appareils et la vie de la capture sont des
        // ÉVÉNEMENTS. Sans eux, brancher un micro ne rafraîchissait rien et un
        // débranchement laissait le dernier niveau mesuré à l'écran, avec son verdict.
        if (Micros is not null && !_abonneAuMicro)
        {
            Micros.ListeChangee += OnListeDesMicrosChangee;
            Micros.Arretee += OnCaptureInterrompue;
            _abonneAuMicro = true;
        }

        OuvrirLaCapture(_microChoisi);
        _horlogeMicro.Start();
        AppliquerLEtatDuMicro(reconstruire: true);
    }

    /// <summary>§17.10 point 5 : un micro branché ou débranché. L'événement arrive d'un
    /// thread COM : on marshale, comme tout abonné d'interface du dépôt.</summary>
    private void OnListeDesMicrosChangee(object? sender, EventArgs e)
        => Dispatcher.BeginInvoke(new Action(RafraichirLesMicros));

    /// <summary>§17.10 point 5 : la capture s'est arrêtée seule. L'événement arrive du
    /// thread audio : on marshale.</summary>
    private void OnCaptureInterrompue(object? sender, EventArgs e)
        => Dispatcher.BeginInvoke(new Action(TraiterLaCaptureInterrompue));

    /// <summary>
    /// La liste des périphériques a changé (§17.10 point 5). Deux effets, et pas un de
    /// plus : le sélecteur se réénumère, et si plus rien ne tourne — le premier micro
    /// vient d'être branché, ou celui qu'on écoutait a disparu — on retente l'ouverture.
    /// </summary>
    private void RafraichirLesMicros()
    {
        if (_ecran != OnboardingScreen.Micro || Micro is null) return;

        if (Micros is not { EnCours: true })
        {
            // Le périphérique choisi peut avoir disparu : on repart du défaut de Windows
            // plutôt que de réclamer un identifiant que plus personne ne porte (§5.1.4).
            if (_microChoisi is not null && !Micros!.Lister().Any(m => m.Id == _microChoisi))
                _microChoisi = null;

            OuvrirLaCapture(_microChoisi);
        }

        AppliquerLEtatDuMicro(reconstruire: true);
    }

    /// <summary>§17.10 point 5 : la capture s'est arrêtée sans qu'on le demande. Les
    /// mesures sont invalidées par <see cref="OnboardingMicro.CaptureInterrompue"/> — le
    /// verdict retombe, et « On vous entend » disparaît.</summary>
    private void TraiterLaCaptureInterrompue()
    {
        if (_ecran != OnboardingScreen.Micro || Micro is null) return;

        Micro.CaptureInterrompue();

        // La capture s'est arrêtée d'elle-même : il n'y a plus rien à fermer, et la
        // prochaine sortie d'écran ne doit pas le demander (§17.10 point 7).
        _captureDuTest = false;
        if (_vumetre is not null) _vumetre.Level = 0;
        AppliquerLEtatDuMicro(reconstruire: true);
    }

    /// <summary>
    /// Referme ce que l'écran ② avait ouvert : l'horloge, puis la capture — et SEULEMENT
    /// celle-là (§17.10 point 7). Le drapeau <c>_captureDuTest</c> est le contrat : une
    /// capture ouverte par une session de dictée (écran ④, ou une dictée lancée depuis
    /// l'écran ⑤) ne nous appartient pas, et l'arrêter détacherait son événement d'arrêt
    /// — la session resterait vivante sans jamais recevoir de quoi se terminer (§5.6.1).
    /// </summary>
    private void ArreterDEcouter()
    {
        _horlogeMicro.Stop();
        if (_vumetre is not null) _vumetre.Level = 0;

        if (Micros is not null && _abonneAuMicro)
        {
            Micros.ListeChangee -= OnListeDesMicrosChangee;
            Micros.Arretee -= OnCaptureInterrompue;
            _abonneAuMicro = false;
        }

        // §17.10 point 7 : on ne DEMANDE la fermeture que si l'on a ouvert. Le port refuse
        // de toute façon de couper une capture qui n'est pas la sienne — mais la vue n'a
        // aucune raison de le lui demander sur les six écrans qui n'ouvrent rien : une
        // dictée en cours garde son flux, et la couper détacherait son événement d'arrêt,
        // laissant la session vivante sans jamais recevoir de quoi se terminer (§5.6.1).
        if (!_captureDuTest) return;

        _captureDuTest = false;
        Micros?.Fermer();
    }

    /// <summary>
    /// Ouvre la capture sur le périphérique choisi, ou sur le défaut de Windows quand aucun
    /// ne l'est (rôle <c>Console</c>, §5.1.4). Un échec n'est pas une exception qui remonte :
    /// c'est l'écran de panne du §17.5 point 1, et le détail va au journal (§13).
    /// </summary>
    private void OuvrirLaCapture(string? identifiant)
    {
        if (Micro is null || Micros is null) return;

        if (Micros.Ouvrir(identifiant))
        {
            _captureDuTest = true;
            Micro.OuvertureReussie();
        }
        else
        {
            Micro.OuvertureRatee();
        }
    }

    /// <summary>Une mesure de RMS, quinze fois par seconde (§7.5) — un nombre, jamais un
    /// échantillon : il n'y a rien à écrire, et c'est l'intention (§13).</summary>
    private void OnMesureDuMicro(object? sender, EventArgs e)
    {
        if (Micro is null || Micros is null) return;

        // §17.10 point 5 : une mesure lue alors que la capture ne tourne plus ne dit rien
        // du présent. C'est ici que se fermait le défaut G05 — l'horloge recopiait le
        // dernier niveau d'un micro débranché, et le verdict « Entendu » restait affiché.
        if (!Micros.EnCours)
        {
            TraiterLaCaptureInterrompue();
            return;
        }

        var rms = Micros.Niveau;
        Micro.Mesurer(rms);

        // Même échelle qu'au test du micro des paramètres (§5.1.7) : le vumètre montre,
        // il ne décide pas — la décision est celle de `MicCheck.Verdict`.
        if (_vumetre is not null) _vumetre.Level = Math.Min(1.0, rms * 3.0);

        AppliquerLEtatDuMicro(reconstruire: false);
    }

    /// <summary>
    /// Répercute le verdict à l'écran (§17.4, ②) : le bouton s'arme quand on a été entendu,
    /// et l'écran de panne prend la place du contenu quand il n'y a rien à entendre (§17.5
    /// point 1). Le contenu n'est reconstruit que lorsque la panne BASCULE — reconstruire à
    /// chaque tick coûterait un arbre visuel quinze fois par seconde.
    /// </summary>
    private void AppliquerLEtatDuMicro(bool reconstruire)
    {
        if (_ecran != OnboardingScreen.Micro || Micro is null) return;

        BoutonPrincipal.IsEnabled = Micro.PeutContinuer;

        var panne = Micro.EcranDePanne;
        if (reconstruire || panne != _panneMicro)
        {
            _panneMicro = panne;

            // §17.10 point 6 : « On ne vous entend pas » serait faux devant un micro qu'on
            // entend trop faiblement. Les deux clés viennent des fonctions pures.
            TitreTexte.Text = Loc.T(panne
                ? MicCheck.CleDuTitreDePanne(Micro.CaptureOuverte, Micro.Verdict)
                : "Parcours_Micro_Titre");
            SousTitreTexte.Text = Loc.T(panne
                ? MicCheck.CleDuSousTitreDePanne(Micro.CaptureOuverte, Micro.Verdict)
                : "Parcours_Micro_SousTitre");
            Contenu.Content = panne ? ConstruireLaPanneMicro() : ConstruireLEcranDuMicro();
        }

        // Le verdict s'affiche sur les DEUX contenus depuis le §17.10 point 6 : l'écran de
        // panne garde l'onde, donc il garde la ligne qui dit ce qu'on en entend.
        if (_verdictTexte is not null)
            _verdictTexte.Text = Loc.T(CleDuVerdict(Micro.Verdict));
    }

    /// <summary>
    /// L'onde de l'écran ② (§17.4, ②, maquette `Micro.dc.html`) : 440 × 96, et non un rail
    /// de 420 × 10. On demande à quelqu'un de parler pour la première fois dans un micro
    /// qu'il ne sait pas encore branché — la seule chose qui convainc à ce moment-là est de
    /// VOIR sa voix bouger (constat A05). Elle ne s'anime pas toute seule : sa hauteur vient
    /// du RMS réel.
    /// </summary>
    private static OndeDuMicro ConstruireLOnde() => new()
    {
        Width = 440,
        Height = 96,
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    /// <summary>La clé du catalogue (§18.1) qui dit un verdict — jamais un texte en dur.</summary>
    private static string CleDuVerdict(MicVerdict verdict) => verdict switch
    {
        MicVerdict.Entendu => "Parcours_Micro_Verdict_Entendu",
        MicVerdict.TropFaible => "Parcours_Micro_Verdict_TropFaible",
        _ => "Parcours_Micro_Verdict_Silencieux",
    };

    /// <summary>Le contenu nominal de l'écran ② : l'onde en direct, ce qu'on en comprend,
    /// et le seul réglage visible de l'écran (maquette `Micro.dc.html`).</summary>
    private StackPanel ConstruireLEcranDuMicro()
    {
        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        _vumetre = ConstruireLOnde();
        panneau.Children.Add(_vumetre);

        _verdictTexte = new TextBlock
        {
            Style = (Style)FindResource("Parcours.Indication"),
            Text = Loc.T(CleDuVerdict(Micro?.Verdict ?? MicVerdict.Silencieux)),
        };
        panneau.Children.Add(_verdictTexte);
        panneau.Children.Add(ConstruireLeSelecteurDeMicro());
        panneau.Children.Add(ConstruireLAlerteDuMicro());
        return panneau;
    }

    /// <summary>L'alerte d'écriture ratée de l'écran ② (§17.10 point 4, §9.7) : construite
    /// masquée, elle ne s'efface jamais toute seule une fois montrée.</summary>
    private TextBlock ConstruireLAlerteDuMicro()
    {
        _alerteMicro = new TextBlock
        {
            Style = (Style)FindResource("Parcours.Alerte"),
            Visibility = Visibility.Collapsed,
        };
        return _alerteMicro;
    }

    /// <summary>
    /// L'écran de panne « On ne vous entend pas » (§17.5 point 1) : il dit la vérité et il
    /// donne la sortie — un autre micro, les réglages de Windows, ou passer outre.
    /// </summary>
    private StackPanel ConstruireLaPanneMicro()
    {
        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        // §17.10 point 6 : l'onde RESTE. Un micro trop faible se répare en parlant plus
        // fort ou en changeant d'appareil — retirer le seul retour qui dit si ça marche
        // condamnerait l'utilisateur à essayer à l'aveugle, et le bouton se réarmerait
        // sans que rien ne l'ait annoncé.
        _vumetre = ConstruireLOnde();
        panneau.Children.Add(_vumetre);

        _verdictTexte = new TextBlock
        {
            Style = (Style)FindResource("Parcours.Indication"),
            Text = Loc.T(CleDuVerdict(Micro?.Verdict ?? MicVerdict.Silencieux)),
        };
        panneau.Children.Add(_verdictTexte);

        if (Micro is { CaptureOuverte: false })
        {
            panneau.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Parcours.Alerte"),
                Text = Loc.T("Parcours_Micro_Echec"),
            });
        }

        panneau.Children.Add(ConstruireLeSelecteurDeMicro());
        panneau.Children.Add(ConstruireLAlerteDuMicro());

        var confidentialite = new Button
        {
            Style = (Style)FindResource("Parcours.Secondaire"),
            Content = Loc.T("Parcours_Micro_Confidentialite"),
        };
        confidentialite.Click += OnConfidentialiteClick;
        panneau.Children.Add(confidentialite);

        var quandMeme = new Button
        {
            Style = (Style)FindResource("Parcours.Lien"),
            Content = Loc.T("Parcours_Micro_ContinuerSansTester"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 16, 0, 0),
        };
        quandMeme.Click += OnContinuerSansTesterClick;
        panneau.Children.Add(quandMeme);
        return panneau;
    }

    /// <summary>Le sélecteur de périphérique (§17.5 point 1), alimenté par l'énumération du
    /// §5.1.2 — jamais par une liste écrite dans la vue.</summary>
    private FrameworkElement ConstruireLeSelecteurDeMicro()
    {
        var peripheriques = Micros?.Lister() ?? Array.Empty<AudioDeviceInfo>();

        if (peripheriques.Count == 0)
        {
            return new TextBlock
            {
                Style = (Style)FindResource("Parcours.Indication"),
                Text = Loc.T("Parcours_Micro_AucunMicro"),
            };
        }

        var liste = new ComboBox
        {
            Width = 300,
            Margin = new Thickness(0, 18, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            ToolTip = Loc.T("Parcours_Micro_Peripherique"),
        };

        foreach (var peripherique in peripheriques)
        {
            var ligne = new ComboBoxItem { Content = peripherique.FriendlyName, Tag = peripherique };
            liste.Items.Add(ligne);

            var retenu = _microChoisi is null ? peripherique.IsDefault : peripherique.Id == _microChoisi;
            if (retenu) liste.SelectedItem = ligne;
        }

        // Abonné APRÈS la sélection initiale : poser le périphérique courant n'est pas un
        // changement de périphérique, et ne doit pas rouvrir la capture.
        liste.SelectionChanged += OnMicroChoisi;
        return liste;
    }

    /// <summary>
    /// Un périphérique choisi (§17.10 point 4). Il est RETENU dans <c>audio.deviceId</c>
    /// par le chemin du §9.7 — sans quoi le micro validé ici ne serait pas celui que
    /// <c>Resolve</c> (§5.1.3) ouvre à l'écran ④, et la démonstration se ferait sur un
    /// autre appareil que le test. Une écriture ratée se DIT et ne s'annonce pas retenue :
    /// la capture s'ouvre quand même sur le choix, mais l'écran prévient qu'il ne survivra
    /// pas au redémarrage.
    /// </summary>
    private void OnMicroChoisi(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox liste) return;
        if ((liste.SelectedItem as ComboBoxItem)?.Tag is not AudioDeviceInfo peripherique) return;
        if (string.Equals(peripherique.Id, _microChoisi, StringComparison.Ordinal)) return;

        _microChoisi = peripherique.Id;
        var ecriture = Micro?.Retenir(peripherique.Id, peripherique.FriendlyName) ?? PersistResult.Ok;

        if (_captureDuTest)
        {
            _captureDuTest = false;
            Micros?.Fermer();
        }
        OuvrirLaCapture(_microChoisi);

        // La fenêtre de mesures est repartie de zéro (`OuvertureReussie`) : la vue suit —
        // et c'est cette reconstruction qui repose l'alerte, d'où son affectation après.
        AppliquerLEtatDuMicro(reconstruire: true);

        if (_alerteMicro is null) return;
        _alerteMicro.Text = Loc.T("Parcours_Micro_NonRetenu");
        _alerteMicro.Visibility = ecriture.Succeeded ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnConfidentialiteClick(object sender, RoutedEventArgs e)
        => Micro?.OuvrirLesReglagesDeConfidentialite();

    /// <summary>« Continuer quand même » (§17.5 point 1) : on n'enferme personne dont le
    /// micro ne répond pas — le reste du parcours se configure.</summary>
    private void OnContinuerSansTesterClick(object sender, RoutedEventArgs e)
    {
        Micro?.ContinuerQuandMeme();
        OnSuivantClick(sender, e);
    }

    /// <summary>La capture ne survit pas à la fenêtre : fermer le parcours referme le
    /// micro, même au beau milieu de l'écran ② (§5.1.7). Le téléchargement, lui, n'est pas
    /// arrêté ici — seul son ABONNEMENT est retiré : ce qu'il advient d'une installation en
    /// cours quand le parcours se termine appartient à l'appelant (§17.8), pas au gabarit.</summary>
    protected override void OnClosed(EventArgs e)
    {
        // §17.10 point 7 : une dictée d'essai encore vivante se termine par son
        // orchestrateur, AVANT qu'on referme quoi que ce soit — fermer la fenêtre pendant
        // une phrase ne doit pas laisser une session suspendue derrière elle.
        if (_ecran == OnboardingScreen.Dictee) TerminerLaDicteeUneSeuleFois();

        ArreterDEcouter();
        Telechargement = null;

        // ④ : l'abonnement au texte de la session ne survit pas non plus à la fenêtre — une
        // dictée faite après la fin du parcours n'a aucun écran à repeindre (§17.4, ④).
        Essai = null;
        base.OnClosed(e);
    }

    // ------------------------------------------------------------- ⟳ l'écran d'attente

    /// <summary>La progression a bougé (§17.4, ⟳). L'événement arrive du fil de
    /// l'installation : on marshale, comme tout abonné d'interface du dépôt.</summary>
    private void OnTelechargementAvance(object? sender, EventArgs e)
        => Dispatcher.BeginInvoke(new Action(() => AppliquerLEtatDuTelechargement(reconstruire: false)));

    private void OnTelechargementFini(object? sender, EventArgs e)
        => Dispatcher.BeginInvoke(new Action(TraiterLaFinDuTelechargement));

    /// <summary>
    /// La fin d'une tentative (§17.4, ⟳). Deux effets : le modèle prêt fait SAUTER l'écran
    /// d'attente pour la suite du parcours (§17.3 point 1) — l'état des sauts conditionnels
    /// suit la machine, il ne la devine pas —, et l'écran d'attente affiché est quitté à la
    /// complétion. Un échec, lui, ne quitte rien : il montre sa cause (§17.5 point 3).
    /// </summary>
    private void TraiterLaFinDuTelechargement()
    {
        if (_telechargement is null) return;

        // Monotone : un modèle installé ne se désinstalle pas au milieu du parcours, et
        // l'appelant a pu poser l'état avant même la première tentative (§17.8).
        if (_telechargement.ModelePret) Etat = Etat with { ModelePret = true };

        if (_ecran != OnboardingScreen.Attente) return;

        if (_telechargement.Etat == TelechargementEtat.Reussi) Avancer();
        else AppliquerLEtatDuTelechargement(reconstruire: true);
    }

    /// <summary>
    /// Répercute l'état de l'installation à l'écran (§17.4, ⟳) : la progression réelle tant
    /// qu'elle court, la cause TELLE QUELLE quand elle a échoué (§17.5 point 3). Le contenu
    /// n'est reconstruit que lorsque la panne bascule — un arbre visuel neuf à chaque
    /// rapport de progression coûterait cher pour rien.
    /// </summary>
    private void AppliquerLEtatDuTelechargement(bool reconstruire)
    {
        if (_ecran != OnboardingScreen.Attente || _telechargement is null) return;

        var panne = _telechargement.EcranDePanne;
        if (reconstruire || panne != _panneReseau)
        {
            _panneReseau = panne;

            // Le titre ne DEVINE pas la cause (§17.5 point 3) : « Connexion interrompue »
            // ne se dit que si la connexion est bien en cause — la fonction pure tranche.
            TitreTexte.Text = Loc.T(panne
                ? OnboardingDownload.CleDuTitre(_telechargement.Cause)
                : "Parcours_Attente_Titre");
            SousTitreTexte.Text = panne ? SousTitreDePanne() : Loc.T("Parcours_Attente_SousTitre");
            Contenu.Content = panne ? ConstruireLaPanneReseau() : ConstruireLEcranDAttente();
        }

        if (panne) return;

        // §17.4, ⟳ : la progression affichée est celle que `DownloadAndInstallAsync` rend —
        // jamais une barre décorative qui avancerait pendant qu'il ne se passe rien. Une
        // progression indéterminée (−1) ne s'affiche pas plutôt que de s'afficher fausse.
        if (_pourcentageTexte is not null)
        {
            var pourcentage = _telechargement.Pourcentage;
            _pourcentageTexte.Visibility = pourcentage >= 0 ? Visibility.Visible : Visibility.Collapsed;
            if (pourcentage >= 0)
                _pourcentageTexte.Text = Loc.F("Parcours_Attente_Pourcent_Format", (int)pourcentage);
        }

        if (_phaseTexte is not null) _phaseTexte.Text = _telechargement.Phase;
    }

    /// <summary>Le sous-titre de la panne (§17.5 point 3) : il dit OÙ la tentative s'est
    /// arrêtée quand on le sait, et se tait sur le chiffre quand on ne le sait pas.</summary>
    private string SousTitreDePanne()
    {
        var pourcentage = _telechargement?.Pourcentage ?? -1;
        var cle = OnboardingDownload.CleDuSousTitre(pourcentage);
        return cle.EndsWith("_Format", StringComparison.Ordinal)
            ? Loc.F(cle, (int)pourcentage)
            : Loc.T(cle);
    }

    /// <summary>Le contenu nominal de l'écran ⟳ : le pourcentage et la phase, rien d'autre
    /// (maquette `Modele.dc.html`). Une attente qui dit où elle en est.</summary>
    private StackPanel ConstruireLEcranDAttente()
    {
        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        _pourcentageTexte = new TextBlock
        {
            Style = (Style)FindResource("Parcours.Pourcentage"),
            Visibility = Visibility.Collapsed,
        };
        panneau.Children.Add(_pourcentageTexte);

        _phaseTexte = new TextBlock
        {
            Style = (Style)FindResource("Parcours.Indication"),
            Text = _telechargement?.Phase ?? "",
        };
        panneau.Children.Add(_phaseTexte);
        return panneau;
    }

    /// <summary>
    /// L'écran de panne « La connexion s'est interrompue » (§17.5 point 3) : la cause telle
    /// que `Describe` l'écrit (§3.4), et les deux sorties. « Continuer » est le bouton du
    /// gabarit, qui reste armé — le reste du parcours se configure, seule la première dictée
    /// attend. « Réessayer » relance, sous le même verrou — sauf sur `AlreadyRunning`, où il
    /// n'y a rien à relancer : une autre installation tient déjà le verrou (§3.4 point 7).
    /// </summary>
    private StackPanel ConstruireLaPanneReseau()
    {
        // Les éléments de la vue nominale n'existent plus : ne pas les mettre à jour.
        _pourcentageTexte = null;
        _phaseTexte = null;

        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        panneau.Children.Add(new TextBlock
        {
            Style = (Style)FindResource("Parcours.Alerte"),
            Text = _telechargement?.Message ?? "",
        });

        if (_telechargement?.PeutReessayer == true)
        {
            var reessayer = new Button
            {
                Style = (Style)FindResource("Parcours.Secondaire"),
                Content = Loc.T("Parcours_Attente_Reessayer"),
            };
            reessayer.Click += OnReessayerClick;
            panneau.Children.Add(reessayer);
        }

        return panneau;
    }

    private void OnReessayerClick(object sender, RoutedEventArgs e)
    {
        if (_telechargement?.Reessayer() == true) AppliquerLEtatDuTelechargement(reconstruire: true);
    }

    // --------------------------------------------------------- ④ la première dictée

    /// <summary>
    /// Le contenu de l'écran ④ (§17.4, ④, maquette `Essai.dc.html`) : le texte que la
    /// session vient de produire, et une ligne qui dit où l'on en est. L'écran l'affiche
    /// LUI-MÊME — `TextInjector` (§8), le presse-papiers et `FocusProbe` (§7.9) ne sont pas
    /// sur ce chemin (§17.9 point 4). « Continuer », lui, est le bouton du gabarit et reste
    /// armé : un micro capricieux ne retient personne à l'avant-dernier écran.
    /// </summary>
    private StackPanel ConstruireLEcranDeLEssai()
    {
        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        _essaiTexte = new TextBlock
        {
            Style = (Style)FindResource("Parcours.Dictee"),
            Text = _essai?.Texte ?? "",
        };

        // §17.10 point 15 : la zone de transcription est BORNÉE et DÉFILE. Une dictée de
        // 623 caractères — un volume banal dans les 55 s permises — poussait « Continuer »
        // à y ≈ 764 dans une fenêtre haute de 720 : le bouton et les instructions
        // disparaissaient, et « Passer » restait la seule issue visible (constat G10).
        _essaiDefilement = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 230,
            Width = LargeurDeLaDictee,
            Content = _essaiTexte,
        };
        panneau.Children.Add(_essaiDefilement);

        _essaiIndication = new TextBlock { Style = (Style)FindResource("Parcours.Indication") };
        panneau.Children.Add(_essaiIndication);

        // §17.10 point 1 : la session d'essai peut refuser de démarrer (aucun micro, état
        // incompatible). Le refus se dit ICI, sur l'écran, et pas en notification par-dessus
        // le parcours — construite masquée, elle ne s'efface pas toute seule (§9.7).
        _essaiAlerte = new TextBlock
        {
            Style = (Style)FindResource("Parcours.Alerte"),
            MaxWidth = LargeurDeCarte,
            Visibility = Visibility.Collapsed,
        };
        panneau.Children.Add(_essaiAlerte);

        AppliquerLEtatDeLEssai();
        return panneau;
    }

    /// <summary>
    /// §17.10 point 1 : l'appui de dictée reçu à l'écran ④ ouvre — ou ferme — la session
    /// d'ESSAI. Toute la différence avec une dictée ordinaire est dans les arguments que
    /// l'appelant passe à <c>TryStart</c> : pas de fenêtre cible, pas de sonde de focus,
    /// pas de repli presse-papiers (§17.9 point 4).
    /// </summary>
    /// <summary>§17.10 point 7 : fait terminer une dictée d'essai par son orchestrateur,
    /// une seule fois.</summary>
    private void TerminerLaDicteeUneSeuleFois()
    {
        if (!_dicteeAConclure) return;

        _dicteeAConclure = false;
        TerminerLEssaiEnCours?.Invoke();
    }

    private void BasculerLaDicteeDEssai()
    {
        var refus = BasculerLEssai?.Invoke();
        if (_essaiAlerte is null) return;

        _essaiAlerte.Text = refus ?? "";
        _essaiAlerte.Visibility = refus is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>§17.10 point 12 : le moteur est chargé, ou ne l'est pas (§5.8). L'appelant
    /// le pousse depuis la machine à états ; l'écran ④ ne va rien constater lui-même.</summary>
    internal void SignalerLeMoteur(bool pret)
    {
        if (_moteurPret == pret) return;
        _moteurPret = pret;
        AppliquerLEtatDeLEssai();
    }

    /// <summary>§17.10 point 12 : une session de dictée est ouverte, ou ne l'est pas
    /// (§4.3). C'est CE drapeau, et pas l'absence de texte reçu, qui autorise l'écran ④ à
    /// afficher « Écoute en cours… ».</summary>
    internal void SignalerLaSession(bool active)
    {
        if (_sessionActive == active) return;
        _sessionActive = active;
        AppliquerLEtatDeLEssai();
    }

    /// <summary>Le texte de la session a changé (§17.4, ④). L'événement arrive du fil de la
    /// session : on marshale, comme tout abonné d'interface du dépôt.</summary>
    private void OnEssaiTexteChange(object? sender, EventArgs e)
        => Dispatcher.BeginInvoke(new Action(AppliquerLEtatDeLEssai));

    /// <summary>Répercute le texte reçu et l'indication qui va avec — la clé vient de la
    /// fonction pure <see cref="OnboardingTrial.CleDeLIndication"/>, jamais d'un test
    /// écrit ici sur le verdict.</summary>
    private void AppliquerLEtatDeLEssai()
    {
        if (_ecran != OnboardingScreen.Dictee) return;

        var texte = _essai?.Texte ?? "";
        if (_essaiTexte is not null) _essaiTexte.Text = texte;

        // Le texte arrive au fil des segments (§5.5) : on suit la fin, comme un curseur.
        _essaiDefilement?.ScrollToBottom();

        // §17.10 point 12 : quatre états, pas deux. « Écoute en cours… » ne s'affiche que
        // pendant une écoute réelle — la clé vient de la fonction pure, jamais d'un test
        // écrit ici sur la seule présence du texte.
        if (_essaiIndication is not null)
        {
            _essaiIndication.Text = Loc.T(OnboardingTrial.CleDeLIndication(
                OnboardingTrial.Etape(_moteurPret, _sessionActive, texte)));
        }
    }

    // ------------------------------------------------------------------- ⑤ l'IA

    /// <summary>La largeur des cartes de l'écran ⑤, telle que la maquette `Ia.dc.html` la
    /// pose : le champ de clé s'aligne dessus.</summary>
    private const double LargeurDeCarte = 430;

    /// <summary>La largeur de la zone de transcription de l'écran ④ (maquette
    /// `Essai.dc.html`) : le texte respire, mais il ne déborde jamais du gabarit.</summary>
    private const double LargeurDeLaDictee = 560;

    /// <summary>
    /// Le contenu de l'écran ⑤ (§17.4, ⑤, maquette `Ia.dc.html`) : les trois cartes, le
    /// champ de clé de celle qui en demande une, le message du dernier verdict, et la
    /// frontière de confidentialité au mot près.
    ///
    /// <para>La marque est peinte par <see cref="BrandBadge"/> d'après
    /// <see cref="ProviderBrand.Of(string?, string?)"/>, sur le COUPLE prestataire +
    /// préréglage (§7.18.11, Annexe D 167). Les pictogrammes de la maquette sont des
    /// placeholders : ils ne sont pas recopiés.</para>
    ///
    /// <para>Aucun bouton « Vérifier la clé », bien que la maquette en montre un : le
    /// parcours n'appelle pas le réseau (§17.9), et la décision du 13/09/2026 prime sur
    /// le dessin.</para>
    /// </summary>
    private StackPanel ConstruireLEcranDeLIa()
    {
        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        foreach (var carte in OnboardingIa.Cartes)
        {
            var ligne = new Button
            {
                Style = (Style)FindResource("Parcours.Langue"),
                Width = LargeurDeCarte,
                Height = 58,
                Content = ContenuDeLaCarte(carte),
                Tag = carte.Choix,
            };
            Marquer(ligne, carte.Choix == _choixIa);
            ligne.Click += OnCarteIaClick;
            panneau.Children.Add(ligne);

            // Le champ n'appartient qu'à la carte retenue : « la ligne s'ouvre sur le seul
            // champ dont elle a besoin » (maquette `Ia.dc.html`).
            if (carte.Choix == _choixIa && OnboardingIa.DemandeUneCle(carte.Choix))
                panneau.Children.Add(ConstruireLeChampDeCle());
        }

        _iaMessage = new TextBlock();

        // Le message appartient à la carte qui l'a produit : la vue se redessine à CHAQUE
        // clic de carte, et `VerdictAAfficher` (pure) la remet au neutre dès qu'une autre
        // carte est peinte — une alerte d'échec ne déteint pas sur la voisine (§17.4, ⑤).
        AppliquerLEtatDeLIa(Ia is null ? IaVerdict.PlusTard
            : OnboardingIa.VerdictAAfficher(Ia.DernierVerdict, Ia.ChoixRetenu, _choixIa));
        panneau.Children.Add(_iaMessage);

        // La frontière réseau du produit, en une phrase, vit AU BAS de la page — comme
        // dans `Ia.dc.html`, et non glissée dans le contenu au-dessus du bouton (constat
        // A05). Elle est posée par le gabarit (`FrontiereTexte`), montrée sur ce seul
        // écran : c'est la phrase qui engage tout le produit, et sa place en dit autant
        // que ses mots. La formulation, elle, est la seule autorisée à cet endroit (§17.4, ⑤).
        return panneau;
    }

    /// <summary>Le contenu d'une carte : la marque, le nom, la ligne de description. Les
    /// deux textes viennent du catalogue (§18.1) par les clés que porte la carte.</summary>
    private static StackPanel ContenuDeLaCarte(CarteIa carte)
    {
        var rangee = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        rangee.Children.Add(Pastille(carte));

        var textes = new StackPanel
        {
            Margin = new Thickness(13, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        textes.Children.Add(new TextBlock
        {
            Text = Loc.T(carte.CleDuNom),
            FontSize = 14.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xF7, 0xF9, 0xFC)),
        });
        textes.Children.Add(new TextBlock
        {
            Text = Loc.T(carte.CleDeLaDescription),
            FontSize = 12,
            Margin = new Thickness(0, 1, 0, 0),
            Foreground = new SolidColorBrush(Color.FromArgb(0x6B, 0xF7, 0xF9, 0xFC)),
        });
        rangee.Children.Add(textes);
        return rangee;
    }

    /// <summary>
    /// La marque de la carte. « Plus tard » n'en a AUCUNE et reçoit un simple trait : lui
    /// demander une marque ferait peindre celle du repli — Claude (§7.18.11) — sur la
    /// carte qui, justement, ne choisit personne.
    /// </summary>
    private static FrameworkElement Pastille(CarteIa carte)
    {
        var encre = new SolidColorBrush(Color.FromArgb(0xD6, 0xF7, 0xF9, 0xFC));

        if (carte.Provider.Length == 0)
            return new Rectangle
            {
                Width = 13,
                Height = 1.6,
                Fill = new SolidColorBrush(Color.FromArgb(0x9E, 0xF7, 0xF9, 0xFC)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(1.5, 0, 1.5, 0),
            };

        return new BrandBadge
        {
            Brand = ProviderBrand.Of(carte.Provider, carte.Preset),
            Ink = encre,
            Size = 16,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// <summary>
    /// Le champ de clé (§17.10) : un LIBELLÉ, une saisie MASQUÉE, et un bouton
    /// « Enregistrer » raccordé. Les trois manquaient — le champ était un `TextBox` nu,
    /// sans un mot pour dire ce qu'on attendait, la clé s'affichait en clair, et la clé
    /// de catalogue `Parcours_Ia_Cle_Enregistrer` n'était référencée nulle part.
    ///
    /// <para>Pas de bouton « Vérifier la clé » pour autant : le parcours n'appelle pas le
    /// réseau (§17.9 point 1). « Enregistrer » écrit le secret sur CETTE machine, et
    /// n'annonce que ce que l'écriture a rendu (§9.7).</para>
    ///
    /// <para>`PasswordBox` et non `TextBox` : une clé API se colle devant quelqu'un, se
    /// photographie en partage d'écran et se retrouve dans une capture — le rapport en
    /// joignait justement une. La fenêtre du parcours est activable, elle : le focus
    /// clavier y est possible, contrairement aux bulles du §7.9.3.</para>
    /// </summary>
    private StackPanel ConstruireLeChampDeCle()
    {
        var bloc = new StackPanel { Width = LargeurDeCarte, HorizontalAlignment = HorizontalAlignment.Center };

        bloc.Children.Add(new TextBlock
        {
            Style = (Style)FindResource("Parcours.Libelle"),
            Text = Loc.T("Parcours_Ia_Cle_Libelle"),
        });

        _iaCleBox = new PasswordBox { Style = (Style)FindResource("Parcours.Secret") };

        // L'invite vit SOUS le champ plutôt qu'à l'intérieur : un `PasswordBox` n'a pas de
        // texte d'amorce, et en simuler un obligerait à afficher puis effacer du contenu
        // dans un contrôle dont c'est justement le rôle de ne rien montrer.
        var rangee = new Grid { Margin = new Thickness(0, 0, 0, 0) };
        rangee.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rangee.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Grid.SetColumn(_iaCleBox, 0);
        rangee.Children.Add(_iaCleBox);

        var enregistrer = new Button
        {
            Style = (Style)FindResource("Parcours.Secondaire"),
            Content = Loc.T("Parcours_Ia_Cle_Enregistrer"),
            Margin = new Thickness(10, 6, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        enregistrer.Click += OnEnregistrerLaCleClick;
        Grid.SetColumn(enregistrer, 1);
        rangee.Children.Add(enregistrer);
        bloc.Children.Add(rangee);

        bloc.Children.Add(new TextBlock
        {
            Style = (Style)FindResource("Parcours.Libelle"),
            Text = Loc.T("Parcours_Ia_Cle_Invite"),
            Margin = new Thickness(2, 6, 0, 0),
        });

        return bloc;
    }

    /// <summary>
    /// « Enregistrer » (§17.10) : la clé part tout de suite dans `CredentialStore`, et
    /// l'écran dit ce que l'écriture a RENDU — jamais « enregistré » sans un
    /// <c>PersistResult</c> réussi (§9.7). Aucun appel réseau : ce bouton ne vérifie pas
    /// la clé, il la retient (§17.9 point 1).
    /// </summary>
    private void OnEnregistrerLaCleClick(object sender, RoutedEventArgs e) => ValiderLIa();

    private void OnCarteIaClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button ligne || ligne.Tag is not ChoixIa choix) return;
        if (choix == _choixIa) return;

        _choixIa = choix;
        Contenu.Content = ConstruireLEcranDeLIa();
        if (OnboardingIa.DemandeUneCle(choix)) _iaCleBox?.Focus();
    }

    /// <summary>§17.10 point 8 : ce que l'écran ⑤ a réellement obtenu, répercuté sur les
    /// sauts conditionnels du §17.3 — « Retoucher » n'apparaîtra à l'écran ⑥ que si son
    /// raccourci a été enregistré.</summary>
    private void ReporterLEtatDeLIa()
    {
        if (Ia is null) return;
        Etat = Etat with { IaConfiguree = Ia.IaConfiguree, RetoucheActive = Ia.RetoucheActive };
    }

    /// <summary>
    /// Valide l'écran ⑤ : tout ce qui S'ÉCRIT est décidé par <see cref="OnboardingIa"/>.
    /// Rend faux quand l'écran doit RESTER — clé demandée et absente, secret non écrit,
    /// réglages non enregistrés (§9.7) : rien ne s'annonce retenu sans l'avoir été.
    /// </summary>
    private bool ValiderLIa()
    {
        if (Ia is null) return true;   // coquille non câblée : l'écran n'engage rien

        // §17.10 : « Enregistrer » écrit tout de suite ; « Continuer » ne réécrit pas le
        // secret et les réglages une seconde fois pour rien.
        if (OnboardingIa.DejaRetenue(Ia.DernierVerdict, Ia.ChoixRetenu, _choixIa))
        {
            ReporterLEtatDeLIa();
            return true;
        }

        var verdict = Ia.Retenir(_choixIa, _iaCleBox?.Password);
        AppliquerLEtatDeLIa(verdict);

        // Le troisième saut du §17.3 : « Retoucher » n'apparaît à l'écran ⑥ que si une clé
        // a RÉELLEMENT été retenue (§7.12.1) ET que son raccourci part (§17.10 point 8) —
        // jamais parce qu'une carte a été cliquée.
        ReporterLEtatDeLIa();
        return !OnboardingIa.EstUnEchec(verdict);
    }

    /// <summary>Dit le verdict. La clé du message vient de la fonction pure
    /// <see cref="OnboardingIa.CleDuMessage"/>, jamais d'un test écrit ici ; un échec prend
    /// l'alerte, qui ne s'efface pas toute seule (§9.7).</summary>
    private void AppliquerLEtatDeLIa(IaVerdict verdict)
    {
        if (_iaMessage is null) return;

        _iaMessage.Style = (Style)FindResource(
            OnboardingIa.EstUnEchec(verdict) ? "Parcours.Alerte" : "Parcours.Indication");
        _iaMessage.Text = Loc.T(OnboardingIa.CleDuMessage(verdict));
    }

    // ------------------------------------------------ ⑥ les gestes, ⑦ « c'est prêt »

    /// <summary>La largeur d'une ligne de l'écran ⑥ et de la mention qui la suit : la même
    /// que les cartes de l'écran ⑤, pour que le gabarit ne bouge pas d'un écran à l'autre
    /// (§17.2).</summary>
    private const double LargeurDeLigne = LargeurDeCarte;

    /// <summary>
    /// L'écran ⑥ (§17.4, ⑥) : DEUX gestes au plus, et la ligne qui nomme la dictée
    /// continue (§7.19) et la palette de favoris (§7.17) avec l'endroit où les activer.
    /// La liste vient de <see cref="OnboardingGestes.Lignes"/> — c'est elle, et pas la vue,
    /// qui RETIRE « Retoucher » quand aucune IA n'a été configurée (§17.3, troisième saut) :
    /// retiré, jamais grisé.
    /// </summary>
    private StackPanel ConstruireLEcranDesGestes()
    {
        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        var lignes = OnboardingGestes.Lignes(Etat, LibelleRaccourciDicter, LibelleRaccourciRetoucher);
        foreach (var ligne in lignes)
            panneau.Children.Add(ConstruireLaLigneDeGeste(ligne));

        // §17.10 point 16 : « Deux raccourcis à retenir » au-dessus d'UNE seule ligne est
        // le constat A04 — le texte venait de la maquette, où les deux gestes étaient
        // toujours là. Le sous-titre suit donc le CONTENU rendu.
        SousTitreTexte.Text = Loc.T(OnboardingGestes.CleDuSousTitre(lignes.Count));

        panneau.Children.Add(new TextBlock
        {
            Style = (Style)FindResource("Parcours.Indication"),
            Text = Loc.T(OnboardingGestes.CleDeLaMention(DicteeContinueActive, PaletteDeFavorisActive)),
            MaxWidth = LargeurDeLigne,
            Margin = new Thickness(0, 24, 0, 0),
        });

        return panneau;
    }

    /// <summary>Une ligne de geste : ses capuchons, son nom, sa description. Les deux textes
    /// viennent du catalogue (§18.1) par les clés que porte la ligne.</summary>
    private StackPanel ConstruireLaLigneDeGeste(LigneDeGeste ligne)
    {
        var rangee = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = LargeurDeLigne,
            Margin = new Thickness(0, 0, 0, 18),
        };
        rangee.Children.Add(ConstruireLesPetitsCapuchons(ligne.Capuchons));

        var textes = new StackPanel
        {
            Margin = new Thickness(18, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        textes.Children.Add(new TextBlock
        {
            Text = Loc.T(ligne.CleDuNom),
            FontSize = 14.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xF7, 0xF9, 0xFC)),
        });
        textes.Children.Add(new TextBlock
        {
            Text = Loc.T(ligne.CleDeLaDescription),
            FontSize = 12,
            Margin = new Thickness(0, 1, 0, 0),
            Foreground = new SolidColorBrush(Color.FromArgb(0x6B, 0xF7, 0xF9, 0xFC)),
        });
        rangee.Children.Add(textes);
        return rangee;
    }

    /// <summary>Les capuchons d'une ligne de l'écran ⑥ : les mêmes que ceux de l'écran ③,
    /// en petit — leur contenu vient de <c>HotkeySettings</c> (§6.1) et jamais d'un
    /// « Ctrl + ² » écrit ici, qui dirait faux sur une disposition non française.</summary>
    private StackPanel ConstruireLesPetitsCapuchons(IReadOnlyList<string> capuchons)
    {
        var rangee = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };

        for (var i = 0; i < capuchons.Count; i++)
        {
            // Le « + » n'est pas un libellé : c'est le même signe dans toutes les langues,
            // il ne passe donc pas par le catalogue (§18.5).
            if (i > 0)
            {
                rangee.Children.Add(new TextBlock
                {
                    Text = "+",
                    FontSize = 12,
                    Margin = new Thickness(3, 0, 3, 0),
                    Foreground = new SolidColorBrush(Color.FromArgb(0x66, 0xF7, 0xF9, 0xFC)),
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }

            rangee.Children.Add(new ContentControl
            {
                Style = (Style)FindResource("Parcours.PetitCapuchon"),
                Content = capuchons[i],
            });
        }

        return rangee;
    }

    /// <summary>
    /// L'écran ⑦ (§17.4, ⑦) : rien à choisir, un bouton — et l'emplacement d'une alerte
    /// qui ne sert que si la fin n'a PAS pu s'écrire (§9.7). Sur le chemin nominal, cet
    /// écran n'a pas de message : il a un bouton.
    /// </summary>
    private StackPanel ConstruireLEcranDeLaFin()
    {
        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        // §17.4 ⑦, maquette `Fin.dc.html` : la capsule CLAIRE — le badge, qui ne change pas
        // d'identité même sur ce fond sombre (§7.10.11). Elle n'apparaît que si le moteur a
        // de quoi écouter : annoncer « prêt à écouter » sans modèle serait exactement le
        // mensonge d'écran que le §17.10 point 9 ferme.
        if (Etat.ModelePret) panneau.Children.Add(ConstruireLaCapsuleDeFin());

        _finMessage = new TextBlock
        {
            Style = (Style)FindResource("Parcours.Alerte"),
            MaxWidth = LargeurDeLigne,
            Margin = new Thickness(0, 0, 0, 0),
        };
        panneau.Children.Add(_finMessage);

        AppliquerLEtatDeLaFin(Fin?.Verdict ?? FinVerdict.EnAttente);
        return panneau;
    }

    /// <summary>
    /// La capsule « Prêt à écouter » de l'écran ⑦ (maquette `Fin.dc.html`) : elle reprend
    /// l'identité CLAIRE du badge (§7.10.11), qui ne change pas parce que le parcours est
    /// sombre. Un point, un mot — c'est l'application qui se présente sous la forme qu'on
    /// va lui voir tous les jours.
    /// </summary>
    private static SquircleBorder ConstruireLaCapsuleDeFin()
    {
        var rangee = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        rangee.Children.Add(new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = new SolidColorBrush(Color.FromRgb(0x3F, 0xC1, 0x76)),
            VerticalAlignment = VerticalAlignment.Center,
        });
        rangee.Children.Add(new TextBlock
        {
            Text = Loc.T("Parcours_Pret_Capsule"),
            Margin = new Thickness(11, 0, 0, 0),
            FontSize = 13.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x15, 0x17, 0x1C)),
            VerticalAlignment = VerticalAlignment.Center,
        });

        return new SquircleBorder
        {
            CornerRadius = 22,
            Background = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFA)),
            Padding = new Thickness(18, 11, 18, 11),
            Margin = new Thickness(0, 0, 0, 26),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = rangee,
        };
    }

    /// <summary>
    /// Termine le parcours (§17.4, ⑦). Rend faux quand la fenêtre doit RESTER : une
    /// écriture ratée ne s'annonce jamais « c'est prêt » (§9.7) — l'écran le dit, le bouton
    /// propose de réessayer, et `onboarding.completed` reste faux.
    /// </summary>
    private bool TerminerLeParcours()
    {
        if (Fin is null) return true;   // coquille non câblée : rien n'est écrit, rien n'est promis

        var verdict = Fin.Terminer();
        AppliquerLEtatDeLaFin(verdict);
        AppliquerLEnteteDeLaFin(verdict);
        return !OnboardingFin.EstUnEchec(verdict);
    }

    /// <summary>
    /// §17.10 point 9 : le titre, la ligne de sous-titre et le bouton de l'écran ⑦, tous
    /// tirés des fonctions pures. Appelé à l'affichage de l'écran ET après chaque
    /// tentative — c'est la seconde qui manquait, et c'est elle qui laissait « C'est
    /// prêt » en titre au-dessus d'un message d'échec.
    /// </summary>
    private void AppliquerLEnteteDeLaFin(FinVerdict verdict)
    {
        var (titre, sousTitre) = OnboardingFin.Entete(verdict, Etat.ModelePret);
        TitreTexte.Text = Loc.T(titre);
        SousTitreTexte.Text = Composer(sousTitre);
        BoutonPrincipal.Content = Loc.T(OnboardingFin.CleDuBouton(verdict));
    }

    /// <summary>Dit le verdict de l'écran ⑦. La clé du message vient de la fonction pure
    /// <see cref="OnboardingFin.CleDuMessage"/> ; l'alerte, une fois montrée, ne s'efface
    /// pas toute seule (§9.7).</summary>
    private void AppliquerLEtatDeLaFin(FinVerdict verdict)
    {
        if (_finMessage is null) return;

        _finMessage.Text = Loc.T(OnboardingFin.CleDuMessage(verdict));
        _finMessage.Visibility = OnboardingFin.EstUnEchec(verdict)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    // ------------------------------------------------------- ① le choix de la langue

    /// <summary>
    /// Les langues de l'écran ① (§17.4, ①) : la liste vient de
    /// <see cref="OnboardingWelcome.LanguesOffertes"/>, jamais d'un balisage qu'il faudrait
    /// rouvrir pour en ajouter une (§18.1). Le nom d'une langue s'écrit dans sa propre
    /// langue : ces deux clés-là ne se traduisent pas.
    /// </summary>
    private StackPanel ConstruireLeChoixDeLangue()
    {
        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var retenue = Accueil?.LangueRetenue ?? Loc.Culture.TwoLetterISOLanguageName;

        foreach (var langue in OnboardingWelcome.LanguesOffertes)
        {
            var ligne = new Button
            {
                Style = (Style)FindResource("Parcours.Langue"),
                Content = Loc.T("Parcours_Langue_" + langue),
                Tag = langue,
            };
            Marquer(ligne, string.Equals(langue, retenue, StringComparison.OrdinalIgnoreCase));
            ligne.Click += OnLangueClick;
            panneau.Children.Add(ligne);
        }

        // L'alerte d'écriture ratée : construite masquée, elle ne s'efface jamais toute
        // seule une fois montrée (§9.7, `PersistAnnouncement.FadesAway`).
        _alerte = new TextBlock
        {
            Style = (Style)FindResource("Parcours.Alerte"),
            Visibility = Visibility.Collapsed,
        };
        panneau.Children.Add(_alerte);
        return panneau;
    }

    private void OnLangueClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button ligne || ligne.Tag is not string langue) return;

        // Rien ne bascule tant que l'écriture n'a pas réussi : c'est le contrat de
        // `Choisir` (§9.7), l'écran ne fait que le DIRE. Une écriture ratée n'annonce
        // jamais la langue comme retenue.
        var ecriture = Accueil?.Choisir(langue) ?? PersistResult.Ok;

        if (ecriture.Succeeded)
        {
            // Tout l'écran est rerendu dans la langue retenue — c'est le seul moment où
            // la langue change sans redémarrage (§18.3).
            Afficher(_ecran);
            return;
        }

        if (_alerte is null) return;
        _alerte.Text = Loc.T("Parcours_Bonjour_NonRetenue");
        _alerte.Visibility = Visibility.Visible;
    }

    /// <summary>L'état « retenue » d'une ligne de langue (maquette `Main.dc.html`) : posé sur
    /// l'instance, que le gabarit relaie par `TemplateBinding`.</summary>
    private static void Marquer(Button ligne, bool retenue)
    {
        ligne.Background = new SolidColorBrush(retenue
            ? Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)
            : Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF));
        ligne.BorderBrush = new SolidColorBrush(retenue
            ? Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)
            : Colors.Transparent);
        ligne.Foreground = new SolidColorBrush(retenue
            ? Color.FromArgb(0xFF, 0xF7, 0xF9, 0xFC)
            : Color.FromArgb(0x99, 0xF7, 0xF9, 0xFC));
        ligne.FontWeight = retenue ? FontWeights.SemiBold : FontWeights.Normal;
    }

    // Sans chrome, il n'y a pas de barre de titre à saisir : le fond en tient lieu.
    private void OnFondPresse(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    // ------------------------------------------------------------------ ③ la touche

    /// <summary>
    /// Signale un appui reçu sur un raccourci global (§6.2) pendant le parcours. Seul l'appui
    /// de DICTÉE, et seulement à l'écran ③, fait avancer (§17.4, ③) : la décision est celle
    /// d'<see cref="OnboardingHotkey"/>, la fenêtre ne fait qu'obéir.
    /// </summary>
    internal void SignalerAppui(int identifiant)
    {
        // §17.10 point 1 : à l'écran ④, l'appui de dictée ouvre la session d'ESSAI. C'est
        // le SEUL écran du parcours où le raccourci déclenche une dictée, et elle ne part
        // jamais par le chemin ordinaire — sans quoi le texte irait s'injecter dans
        // l'application d'à côté ou écraser le presse-papiers (§17.9 point 4).
        if (_ecran == OnboardingScreen.Dictee)
        {
            if (OnboardingHotkey.EstLAppuiAttendu(identifiant)) BasculerLaDicteeDEssai();
            return;
        }

        // Pendant la capture d'un remplaçant, l'appui appartient au champ : le faire
        // avancer quitterait l'écran au moment même où l'on choisit la touche.
        if (_ecran != OnboardingScreen.Touche || _changerLaTouche) return;
        if (Touche?.Appuyer(identifiant) != true) return;

        Avancer();
    }

    /// <summary>
    /// Le contenu nominal de l'écran ③ (maquette <c>Touche.dc.html</c>) : les capuchons, et
    /// la sortie vers le champ de capture. « Continuer » reste disponible à côté de l'appui —
    /// on n'enferme personne dont la touche est captée par une autre application (§17.4, ③).
    /// </summary>
    private StackPanel ConstruireLEcranDeLaTouche()
    {
        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        panneau.Children.Add(ConstruireLesCapuchons());

        if (_changerLaTouche)
        {
            panneau.Children.Add(ConstruireLeChampDeCapture());
            panneau.Children.Add(ConstruireLAlerteDeTouche());
            return panneau;
        }

        var changer = new Button
        {
            Style = (Style)FindResource("Parcours.Secondaire"),
            Content = Loc.T("Parcours_Touche_Changer"),
        };
        changer.Click += OnChangerLaToucheClick;
        panneau.Children.Add(changer);
        return panneau;
    }

    /// <summary>
    /// L'écran de panne « Cette touche est déjà prise » (§17.5 point 2) : les capuchons de la
    /// combinaison confisquée, le message rendu par <c>HotkeyManager</c> — jamais un texte
    /// inventé —, et le champ de capture du remplaçant.
    /// </summary>
    private StackPanel ConstruireLEcranDeConflit()
    {
        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        panneau.Children.Add(ConstruireLesCapuchons());

        // Le message est celui du gestionnaire de raccourcis (§6.2). Quand il n'en rend
        // aucun, l'écran se tait : il n'en fabrique pas un.
        var cause = Touche?.MessageDErreur;
        if (!string.IsNullOrWhiteSpace(cause))
        {
            panneau.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Parcours.Alerte"),
                Text = cause,
            });
        }

        panneau.Children.Add(ConstruireLeChampDeCapture());
        panneau.Children.Add(new TextBlock
        {
            Style = (Style)FindResource("Parcours.Indication"),
            Text = Loc.T("Parcours_Conflit_Indication"),
        });
        panneau.Children.Add(ConstruireLAlerteDeTouche());
        return panneau;
    }

    /// <summary>
    /// La rangée de capuchons (§17.4, ③) : leur contenu vient de
    /// <see cref="OnboardingHotkey.Capuchons"/>, donc de <c>HotkeySettings</c> et de la
    /// disposition clavier (§6.1) — jamais d'un « Ctrl + ² » écrit ici, qui dirait faux sur
    /// une disposition non française.
    /// </summary>
    private StackPanel ConstruireLesCapuchons()
    {
        var rangee = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        var capuchons = OnboardingHotkey.Capuchons(Touche?.Libelle ?? LibelleRaccourciDicter);
        for (var i = 0; i < capuchons.Count; i++)
        {
            // Le « + » n'est pas un libellé : c'est le même signe dans toutes les langues,
            // il ne passe donc pas par le catalogue (§18.5).
            if (i > 0)
            {
                rangee.Children.Add(new TextBlock
                {
                    Text = "+",
                    FontSize = 22,
                    Foreground = new SolidColorBrush(Color.FromArgb(0x66, 0xF7, 0xF9, 0xFC)),
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }

            rangee.Children.Add(new ContentControl
            {
                Style = (Style)FindResource("Parcours.Capuchon"),
                Content = capuchons[i],

                // La maquette distingue deux gabarits : large pour un modificateur nommé,
                // étroit pour la touche elle-même. La décision est la fonction pure.
                MinWidth = OnboardingHotkey.LargeurDuCapuchon(capuchons[i]),
            });
        }

        return rangee;
    }

    /// <summary>Le champ de capture d'un remplaçant : <c>UI/Controls/HotkeyRecorder.cs</c>
    /// (§6.5), jamais une saisie libre — et c'est l'appelant qui TESTE l'enregistrement avant
    /// de persister (§17.5 point 2).</summary>
    private HotkeyRecorder ConstruireLeChampDeCapture()
    {
        var champ = new HotkeyRecorder
        {
            Style = (Style)FindResource("Parcours.Capture"),
            Text = Touche?.Libelle ?? LibelleRaccourciDicter,
        };
        champ.HotkeyCaptured += OnRaccourciCapture;
        champ.Loaded += (_, _) => champ.Focus();
        return champ;
    }

    /// <summary>L'alerte d'écriture ratée de l'écran ③ (§9.7) : construite masquée, elle ne
    /// s'efface jamais toute seule une fois montrée.</summary>
    private TextBlock ConstruireLAlerteDeTouche()
    {
        _alerteTouche = new TextBlock
        {
            Style = (Style)FindResource("Parcours.Alerte"),
            Visibility = Visibility.Collapsed,
        };
        return _alerteTouche;
    }

    private void OnChangerLaToucheClick(object sender, RoutedEventArgs e)
    {
        _changerLaTouche = true;
        Contenu.Content = ConstruireLEcranDeLaTouche();
    }

    /// <summary>
    /// Un remplaçant capté (§17.5 point 2) : <c>RegisterHotKey</c> d'abord, l'écriture
    /// ensuite — et un refus, de l'un comme de l'autre, ne s'annonce JAMAIS comme une
    /// réussite (§9.7). Toute la décision est dans <see cref="OnboardingHotkey.Remplacer"/>.
    /// </summary>
    /// <remarks><c>internal</c> et non <c>private</c> : c'est le gestionnaire RÉEL du
    /// champ de capture, et la suite de tests l'appelle tel quel — éprouver le
    /// raccordement par une frappe synthétique demanderait de piloter le clavier de la
    /// machine (§17.10). Rien d'autre ne l'appelle que `HotkeyRecorder.HotkeyCaptured`.</remarks>
    internal void OnRaccourciCapture(uint modificateurs, uint toucheVirtuelle, string libelle)
    {
        if (Touche is null) return;

        var resultat = Touche.Remplacer(modificateurs, toucheVirtuelle, libelle);

        if (resultat.Retenu)
        {
            LibelleRaccourciDicter = Touche.Libelle;

            // Le conflit est clos : le parcours reprend son chemin nominal (§17.3).
            Etat = Etat with { RaccourciEnConflit = false };
            _changerLaTouche = false;
            Afficher(OnboardingScreen.Touche);
            return;
        }

        if (_alerteTouche is null) return;

        // Trois refus, trois phrases (§17.10 point 12) :
        //   • refusé par Windows      → le message du gestionnaire, tel quel (§17.5 point 2) ;
        //   • écrit refusé, système rétabli → la combinaison d'avant est de nouveau active ;
        //   • écrit refusé, système NON rétabli → la nouvelle marche jusqu'au redémarrage,
        //     et le dire est la seule façon de ne pas mentir sur ce qui va se passer.
        // Le libellé affiché doit rester celui que le FICHIER porte : sans cela, le champ
        // de capture montrait la combinaison tentée pendant que les capuchons, les gestes
        // et les réglages décrivaient l'ancienne (constat G12).
        Contenu.Content = _ecran == OnboardingScreen.ConflitTouche
            ? ConstruireLEcranDeConflit()
            : ConstruireLEcranDeLaTouche();
        if (_alerteTouche is null) return;

        _alerteTouche.Text = !resultat.Enregistre && !string.IsNullOrWhiteSpace(resultat.Erreur)
            ? resultat.Erreur
            : Loc.T(resultat.SystemeCoherent ? "Parcours_Touche_NonRetenu" : "Parcours_Touche_Temporaire");
        _alerteTouche.Visibility = Visibility.Visible;
    }

    // ---------------------------------------------------------- points de progression

    private void ConstruireLesPoints()
    {
        for (var i = 0; i < OnboardingFlow.NombreDePoints; i++)
        {
            var point = new Rectangle
            {
                Height = 4,
                Width = 4,
                RadiusX = 2,
                RadiusY = 2,
                Margin = new Thickness(3.5, 0, 3.5, 0),
                Fill = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            };
            _points.Add(point);
            Points.Children.Add(point);
        }
    }

    /// <summary>Allume un point, ou masque la rangée quand l'écran n'en porte pas
    /// (<c>-1</c> : le dernier écran, §17.2).</summary>
    private void AllumerLePoint(int actif)
    {
        Points.Visibility = actif < 0 ? Visibility.Collapsed : Visibility.Visible;

        for (var i = 0; i < _points.Count; i++)
        {
            var allume = i == actif;
            _points[i].Width = allume ? 18 : 4;
            _points[i].Fill = new SolidColorBrush(allume
                ? Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)
                : Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));
        }
    }

    // ------------------------------------------------------------------- le dégradé

    /// <summary>
    /// Les quatre masses d'aura respirent aux mêmes places sur tous les écrans (§17.2).
    /// Des horloges qui ne s'arrêtent jamais sont une dette connue (Annexe D 116, §7.11.3) :
    /// ici elles sont bornées par la vie de la fenêtre, qui se ferme au bout du parcours et
    /// ne se rouvre pas.
    /// </summary>
    private void AnimerLAura()
    {
        Respirer(Aura1Decalage, Aura1Echelle, 110, 64, 1.00, 1.16, 21);
        Respirer(Aura2Decalage, Aura2Echelle, 70, -56, 1.00, 1.18, 26);
        Respirer(Aura3Decalage, Aura3Echelle, -88, 50, 1.12, 0.94, 24);
        Respirer(Aura4Decalage, Aura4Echelle, -68, -40, 1.06, 0.90, 19);
    }

    private static void Respirer(
        TranslateTransform decalage, ScaleTransform echelle,
        double dx, double dy, double de, double vers, double secondes)
    {
        var duree = new Duration(TimeSpan.FromSeconds(secondes));
        var douceur = new SineEase { EasingMode = EasingMode.EaseInOut };

        Animer(decalage, TranslateTransform.XProperty, 0, dx, duree, douceur);
        Animer(decalage, TranslateTransform.YProperty, 0, dy, duree, douceur);
        Animer(echelle, ScaleTransform.ScaleXProperty, de, vers, duree, douceur);
        Animer(echelle, ScaleTransform.ScaleYProperty, de, vers, duree, douceur);
    }

    private static void Animer(
        Transform cible, DependencyProperty propriete,
        double de, double vers, Duration duree, IEasingFunction douceur)
        => cible.BeginAnimation(propriete, new DoubleAnimation(de, vers, duree)
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = douceur,
        });
}
