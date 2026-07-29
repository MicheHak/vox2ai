// UI/NoteBubbleWindow.xaml.cs — bulle de note flottante (§7.9).
// Impératif absolu, identique au badge (§7.2) : ne jamais voler le focus.
// Ici la contrainte rend aussi service : cliquer une bulle ne change pas la
// fenêtre de premier plan, donc « Insérer » retrouve la cible sans rien mémoriser.
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Native;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

public partial class NoteBubbleWindow : Window
{
    /// <summary>
    /// Au-delà, le texte affiché est tronqué ; l'intégralité reste en info-bulle et dans
    /// le presse-papiers / l'injection (§7.9.3).
    ///
    /// Lot 21 — ce plafond valait **150** et coupait en plein milieu la première réponse
    /// rédigée par le §7.13.4 (223 caractères produits, « Je reste à … » à l'écran). Il
    /// était calibré pour une transcription dictée, où passé quelques lignes on relit son
    /// propre texte ; une réponse rédigée, elle, se lit AVANT d'être insérée — la tronquer
    /// oblige à l'insérer à l'aveugle pour la découvrir. Le débordement n'est plus traité
    /// par la troncature mais par la hauteur : la bulle grandit avec son texte, puis
    /// défile (`NoteScroll`, §7.9.3). Ce plafond n'est plus qu'un filet contre le cas
    /// pathologique — un texte que même le défilement rendrait ingérable.
    /// </summary>
    private const int DisplayMaxChars = 1500;

    /// <summary>Marge transparente qui entoure la surface de verre (ombre portée +
    /// marge de mise à l'échelle, §7.10.4). Le gestionnaire d'empilement doit la
    /// retirer de ses calculs, sinon les bulles paraissent séparées de 40 unités
    /// au lieu de 16 (§7.9.6). Doit rester égale au Margin de Root dans le XAML.</summary>
    internal const double ShadowInset = 28;

    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly TextInjector _injector;
    private readonly DictationBroker? _broker;
    private readonly AiRewriteService? _ai;
    private readonly ActionService? _actions;      // lot 19 : actions déléguées (§7.14)
    private readonly AiPowerController? _power;    // lot 22 : puissance à la molette (§7.16)
    private readonly DispatcherTimer _statusTimer;

    /// <summary>Reste de molette et horodatage du dernier événement (§7.16.4) : un pavé
    /// tactile envoie des deltas partiels, et un reste vieux de cinq minutes ne doit pas
    /// s'ajouter à une pichenette pour faire un cran.</summary>
    private int _wheelResidu;
    private int _wheelTimestamp;

    /// <summary>Un refus de molette se journalise UNE fois par épisode d'occupation, pas
    /// une fois par encoche — sinon le journal se remplit au rythme du poignet.</summary>
    private bool _powerRefusalLogged;

    /// <summary>Texte COURANT de la bulle — c'est lui qu'insèrent, copient et déposent
    /// les trois chemins de sortie. Muté par la retouche IA (§7.12), d'où l'abandon du
    /// readonly : trois endroits le lisaient directement, ils doivent tous voir la
    /// version affichée, jamais l'originale.</summary>
    private string _text;

    /// <summary>Texte dicté d'origine, conservé pour « Annuler la retouche ». Une seule
    /// étape de retour : retoucher une bulle déjà retouchée écrase la version
    /// intermédiaire — une pile d'annulation serait de la sur-ingénierie ici.</summary>
    private readonly string _originalText;

    private bool _closing;
    private bool _rewritten;

    /// <summary>§7.10.13 — prise en main : réduction pendant le déplacement, repousse et
    /// rééchantillonnage du fond au relâchement. Partagé avec le badge (§7.3).</summary>
    private readonly DragLift _lift;

    /// <summary>§7.13.4, lot 21 — libellé permanent d'une bulle dont le texte ARRIVE d'un
    /// service en ligne (retouche de sélection), au lieu d'y être passé après coup par le
    /// bouton IA. Volontairement DISTINCT de <see cref="_rewritten"/>, qui signifie « une
    /// retouche a eu lieu DANS cette bulle et elle est annulable » : ici il n'existe aucun
    /// texte antérieur à restaurer — <c>_originalText</c> EST le texte de l'IA, et un
    /// bouton « Annuler la retouche » y rendrait exactement le même texte. Donc bandeau
    /// permanent, pas de bouton.</summary>
    private readonly string? _aiOrigin;

    /// <summary>Le libellé d'étape au REPOS, seul point de vérité. Trois chemins le
    /// composaient chacun de leur côté et deux d'entre eux ignoraient
    /// <see cref="_aiOrigin"/> — la bulle serait retombée sur « TRANSCRIPTION PRÊTE »
    /// après une action abandonnée, effaçant le marqueur permanent du §7.12.1.</summary>
    private string RestingLabel
        => _rewritten ? "RETOUCHÉ PAR IA" : _aiOrigin ?? "TRANSCRIPTION PRÊTE";

    /// <summary>Pastille d'état assortie : un texte passé par le réseau ne s'annonce
    /// jamais en vert « succès local ».</summary>
    private string RestingColorKey
        => _rewritten || _aiOrigin is not null ? "Glass.State.Processing" : "Glass.State.Success";

    /// <summary>Annule la dictée d'instruction ET l'appel API en cours si la bulle est
    /// fermée entre-temps (§7.12.5, piège n°9).</summary>
    private CancellationTokenSource? _aiCts;

    /// <summary>§7.12.5, piège n°4 : une bulle occupée ne doit pas être sacrifiée par
    /// le plafond du gestionnaire — l'utilisateur attend un résultat dessus.</summary>
    public bool IsBusy { get; private set; }

    /// <summary>Levé quand la hauteur de la bulle a changé (retouche appliquée ou
    /// annulée) : le gestionnaire doit refluer la pile, sinon la bulle déborde vers
    /// le bas et chevauche ses voisines (§7.12.5, piège n°1).</summary>
    public event Action<NoteBubbleWindow>? LayoutChanged;

    /// <summary>§7.14.6 — l'étape en cours d'une opération longue, ou <c>null</c> quand
    /// elle se termine. Une action dure 10 à 40 s : le bandeau de la bulle ne suffit pas,
    /// l'utilisateur regarde ailleurs. Relayé jusqu'au badge par le gestionnaire.</summary>
    public event Action<string?>? ActivityChanged;

    /// <summary>Bandeau de la bulle ET canal d'activité du badge en un seul geste : les
    /// deux disaient déjà la même chose, et les tenir séparés les faisait diverger.
    /// Arrête toujours le compteur : une étape stable n'a pas de durée à afficher.</summary>
    private void SetStage(string label, string colorKey, string? badgeLabel)
    {
        StopStageClock();
        SetStatus(label, colorKey);
        ActivityChanged?.Invoke(badgeLabel);
    }

    // ─── Compteur d'attente (§7.14.6, Annexe D 100) ──────────────────────────

    private DispatcherTimer? _stageClock;
    private DateTime _stageStarted;
    private string _stageLabel = "";
    private string _stageBadge = "";

    /// <summary>
    /// Étape LONGUE : le libellé porte les secondes écoulées, dans la bulle et sur le
    /// badge. Mesuré au test terrain : un appel de préparation a duré 107 s, et
    /// l'utilisateur a conclu à une panne — il est parti chercher dans Linear un ticket
    /// qui n'avait jamais été demandé (Annexe D 100).
    ///
    /// Ni un libellé fixe ni les points animés du badge ne prouvent quoi que ce soit :
    /// ils tournent aussi bien quand le processus est mort. Un nombre qui avance est la
    /// seule preuve de vie qu'une interface puisse donner sans mentir.
    /// </summary>
    private void SetWorkingStage(string label, string colorKey, string badgeLabel)
    {
        SetStage(label, colorKey, badgeLabel);   // pose l'étape et arrête l'ancien compteur
        _stageLabel = label;
        _stageBadge = badgeLabel;
        _stageStarted = DateTime.UtcNow;

        _stageClock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _stageClock.Tick += (_, _) =>
        {
            if (_closing) { StopStageClock(); return; }
            int secondes = (int)(DateTime.UtcNow - _stageStarted).TotalSeconds;
            // Avant 3 s, le compteur ne ferait que clignoter sur une attente qu'on ne
            // voit pas passer.
            if (secondes < 3) return;
            StatusText.Text = $"{_stageLabel} {secondes} s";
            ActivityChanged?.Invoke($"{_stageBadge} {secondes} s");
        };
        _stageClock.Start();
    }

    private void StopStageClock()
    {
        _stageClock?.Stop();
        _stageClock = null;
    }

    /// <summary><paramref name="power"/> est en DERNIER, après <paramref name="aiBanner"/> :
    /// les tests de fumée construisent en positionnel, et un paramètre inséré au milieu les
    /// casserait sans que la compilation ne dise pourquoi.</summary>
    public NoteBubbleWindow(Logger log, SettingsService settings, TextInjector injector,
        DictationBroker? broker, AiRewriteService? ai, ActionService? actions,
        string text, double audioSeconds = 0, string? aiBanner = null,
        AiPowerController? power = null)
    {
        InitializeComponent();
        _log = log;
        _settings = settings;
        _injector = injector;
        _broker = broker;
        _ai = ai;
        _actions = actions;
        _power = power;
        _text = text;
        _originalText = text;
        _aiOrigin = string.IsNullOrWhiteSpace(aiBanner) ? null : aiBanner;

        // §7.10.13 — `IsAlive` : une bulle ferme sur une animation d'opacité (§7.9.3),
        // elle est donc encore VISIBLE pendant sa propre fermeture. Sans cette garde, un
        // relâchement concomitant la ferait réapparaître à opacité 1.
        _lift = new DragLift(this, Plane, PlaneScale, Root, Aura) { IsAlive = () => !_closing };

        SetText(text);
        RefreshAiButton();

        // §7.9.7 (v1.8) : au repos, la carte ne montre que ce qu'elle porte — texte et
        // provenance. Posé directement, sans passer par `ApplyActionsRevealed` : la
        // fenêtre n'est pas encore affichée, il n'y a ni pile à faire refluer ni fond à
        // rééchantillonner, et la mesure initiale doit déjà être celle de la carte repliée.
        _actionsRevealed = false;
        ActionsRow.Visibility = Visibility.Collapsed;

        // §7.9.6 — la pile suit CHAQUE image d'un changement de hauteur, y compris celles
        // d'une animation. Le reflux ne coûte qu'un `SetWindowPos` par bulle ; c'est le
        // rééchantillonnage du fond (~14 ms, §7.10.8) qui ne peut pas être par image, et
        // il reste événementiel. Sans ce relais, une carte qui grandit au survol
        // dépasserait le bas de la zone de travail le temps de l'animation, puis
        // sauterait à sa place à la dernière image.
        SizeChanged += (_, _) => LayoutChanged?.Invoke(this);

        // §7.12.1 : le marqueur « ce texte est sorti de la machine » doit être posé dès
        // l'ouverture. Le XAML annonce « TRANSCRIPTION PRÊTE » par défaut, ce qu'une
        // bulle née d'une retouche de sélection n'est précisément pas.
        if (_aiOrigin is not null) SetStatus(_aiOrigin, RestingColorKey);

        // §7.9.7 : durée de la dictée d'origine. Chiffres tabulaires impossibles sur
        // un TextBlock WPF sans police à variantes — le format à une décimale suffit
        // à garder une largeur stable.
        DurationText.Text = audioSeconds > 0 ? $"{audioSeconds:0.0} s" : "";

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2200) };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            HideToast();
        };
    }

    /// <summary>§7.9.6 : une bulle déplacée à la main sort de l'empilement
    /// automatique — le reflux ne doit jamais reprendre une position choisie
    /// par l'utilisateur.</summary>
    public bool IsDetached { get; private set; }

    /// <summary>§7.2 a) : le style étendu doit être posé avant tout affichage.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        long ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE,
            new IntPtr(ex | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW));
    }

    /// <summary>Matérialisation, une fois la position calculée par le gestionnaire.
    /// Règle 2.7 : c'est l'amplitude de réfraction et l'échelle qui portent
    /// l'apparition — l'opacité n'est là que parce qu'une fenêtre à couches ne peut
    /// pas exister à opacité nulle. Elle monte donc vite (130 ms).</summary>
    public void FadeIn()
    {
        // §7.10.8 : la bulle est déjà affichée mais à opacité 0 — donc invisible à
        // l'écran ET à la copie GDI. C'est le moment d'échantillonner le fond.
        Root.RefreshBackdrop();
        BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(130)));
        Root.Materialize(420);
        // §7.10.9 : la bulle arrive comme une goutte — le contour ondule puis se
        // stabilise. Ensuite, elle ne s'anime plus qu'au survol (coût maîtrisé).
        Root.Ripple(2.6, 1700);
        // §7.11 : et elle arrive avec son énergie — front franc, puis elle se pose sur
        // son intensité de croisière. Dans la maquette la carte respire en permanence
        // (`auraBreathe 7s infinite`) ; c'est ce qui la fait exister à l'écran.
        SetAura(GlassTheme.AuraNote.Energy, 260);
        Aura.Level = 0;
        AnimateScale(0.92, 1.0, 420);
    }

    // ─── Aura (§7.11) ────────────────────────────────────────────────────────

    /// <summary>§7.11.3 : intensité de croisière d'une bulle au repos. Volontairement
    /// sous l'énergie d'arrivée — la carte respire, elle ne réclame pas l'attention.</summary>
    private const double RestingAura = 0.44;

    /// <summary>
    /// §7.11.3 : contrairement au badge, une bulle est PERSISTANTE — son aura tourne
    /// donc indéfiniment. Le coût (~4 % d'un cœur par couche animée) impose une règle :
    /// seule la bulle la PLUS RÉCENTE respire. Les précédentes gardent le matériau et
    /// le halo, mais figés à faible intensité, et se réveillent au survol.
    /// C'est aussi juste visuellement : c'est celle qui vient d'arriver qu'on regarde.
    /// </summary>
    public void SetLiving(bool living)
    {
        if (_closing) return;
        SetAura(living ? RestingAura : 0.16, 520);
    }

    private void SetAura(double energy, double milliseconds)
    {
        UpdateRestMotion(energy);   // §7.11.3 (P1) : repos/survol/SetLiving passent par ici — arme ou dégèle le gel
        var p = GlassTheme.AuraNote;
        Aura.SetPalette(p.Colors);
        Aura.Speed = p.Speed;
        Aura.SetPulsing(false);   // §7.11.6 : au repos une bulle n'attend rien
        Aura.Glow(energy, milliseconds);
        Root.SetAura(p.Primary, p.Secondary, energy, p.Speed, milliseconds);
    }

    // ─── Repos des bulles (§7.11.3, P1, Annexe D 143) ────────────────────────

    /// <summary>Au-dessus de ce seuil d'énergie une bulle est ACTIVE — survol (0,78),
    /// retouche/action (0,85+), ou bulle la plus récente qui respire (0,44) — et ses
    /// deux horloges de rendu tournent. En dessous, une bulle NON-récente est posée à sa
    /// lueur figée (0,16) : ses horloges se gèlent après la transition. Le seuil sépare
    /// 0,16 de 0,44/0,78, jamais entre les deux repos.</summary>
    private const double MotionRestThreshold = 0.30;

    /// <summary>§7.11.3 (P1) — gel armé une fois la transition d'énergie retombée.</summary>
    private DispatcherTimer? _restTimer;

    /// <summary>§7.11.3 (P1) — le point de décision UNIQUE du repos : toute pose d'aura
    /// passe par ici. Une bulle non-récente redescendue à sa lueur de repos arme le gel ;
    /// toute énergie supérieure (et la bulle la plus récente, qui respire) le relâche. La
    /// garde « jamais la plus récente » vit donc en un seul endroit.</summary>
    private void UpdateRestMotion(double energy)
    {
        if (!IsNewest && energy < MotionRestThreshold) ArmMotionRest();
        else WakeMotion();
    }

    /// <summary>§7.11.3 (P1) — dégèle les deux horloges (verre + aura) et annule tout gel
    /// en attente. Appelé dès qu'une bulle redevient active : survol (avant le réveil à
    /// 0,78, qui existait déjà), retour au premier plan, début d'une retouche/action.</summary>
    private void WakeMotion()
    {
        _restTimer?.Stop();
        Root.SetMotionSuspended(false);
        Aura.SetMotionSuspended(false);
    }

    /// <summary>§7.11.3 (P1) — arme le gel des deux couches d'une bulle NON-récente. La
    /// transition d'énergie dure 520 ms : on laisse ~600 ms pour figer un halo POSÉ,
    /// jamais à mi-course. <c>SetMotionSuspended</c> conserve la phase (§7.10.13) — le halo
    /// reste visible, figé, jamais éteint. La bulle la plus récente (0,44) n'est JAMAIS
    /// gelée : « seule la plus récente respire » (§7.11.3).</summary>
    private void ArmMotionRest()
    {
        if (_closing || IsNewest) return;
        if (_restTimer is null)
        {
            _restTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _restTimer.Tick += (_, _) =>
            {
                _restTimer!.Stop();
                if (_closing || IsNewest) return;
                Root.SetMotionSuspended(true);
                Aura.SetMotionSuspended(true);
            };
        }
        _restTimer.Stop();
        _restTimer.Start();
    }

    /// <summary>Le survol réveille l'énergie : la bulle indique qu'elle répond,
    /// même quand elle n'est plus la plus récente.</summary>
    private void OnSurfaceEnter(object sender, MouseEventArgs e)
    {
        SetAura(0.78, 320);
        RefreshActions();
    }

    private void OnSurfaceLeave(object sender, MouseEventArgs e)
    {
        SetAura(IsNewest ? RestingAura : 0.16, 620);
        RefreshActions();
    }

    // ─── Actions révélées au survol (§7.9.7, v1.8) ───────────────────────────

    /// <summary>Retard à la RETOMBÉE seulement. Un passage de souris au-dessus d'une pile
    /// ne doit pas laisser cinq cartes grandir puis rétrécir dans son sillage ; la
    /// révélation, elle, est immédiate — c'est une réponse à un geste.</summary>
    private DispatcherTimer? _actionsTimer;

    /// <summary>Vrai quand la rangée d'actions occupe sa place dans la mise en page.</summary>
    private bool _actionsRevealed = true;

    /// <summary>Vrai le temps d'un déplacement : le repli en jeton (§7.10.13, point 5)
    /// l'emporte alors sur tout le reste, y compris sur les cas forcés ci-dessous.</summary>
    private bool _movingWindow;

    /// <summary>
    /// Ce qui force l'affichage, survol ou non. Quatre cas, tous des situations où cacher
    /// la rangée reviendrait à cacher ce que la bulle attend :
    ///
    /// • une **proposition d'action en attente** (§7.14.5) — « Exécuter maintenant » EST
    ///   le message, et une confirmation invisible n'est pas une confirmation ;
    /// • une **opération en cours** (§7.12.5) — « Fermer » doit rester atteignable pour
    ///   l'abandonner ;
    /// • une **édition** (§7.9.3) — l'utilisateur est dedans, ce n'est pas du repos ;
    /// • un **toast affiché** — il partage la rangée 3 (§7.9.7). Sans cette clause il en
    ///   deviendrait le seul occupant et redéfinirait la hauteur de la carte, ce que le
    ///   toast avait précisément été introduit pour ne plus faire.
    /// </summary>
    private bool ActionsForced
        => IsBusy || _editing || _pendingProposal is not null
           || Toast.Visibility == Visibility.Visible;

    /// <summary>Point de décision UNIQUE. À appeler à chaque bascule des états ci-dessus :
    /// une rangée cachée qui devait rester visible ne se voit pas en relisant le code,
    /// seulement en manquant un bouton à l'écran.</summary>
    private void RefreshActions()
    {
        if (_closing || _movingWindow) return;

        if (ActionsForced || Root.IsMouseOver)
        {
            _actionsTimer?.Stop();
            ApplyActionsRevealed(true);
            return;
        }

        if (!_actionsRevealed) return;

        if (_actionsTimer is null)
        {
            _actionsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            _actionsTimer.Tick += (_, _) =>
            {
                _actionsTimer!.Stop();
                // Rejugé à l'échéance et non à l'armement : l'état a pu changer entre
                // les deux (une retouche lancée juste après la sortie du curseur).
                if (_closing || _movingWindow) return;
                if (ActionsForced || Root.IsMouseOver) return;
                ApplyActionsRevealed(false);
            };
        }
        _actionsTimer.Stop();
        _actionsTimer.Start();
    }

    /// <summary>
    /// `Collapsed` et non `Hidden` : la carte doit vraiment **rétrécir**, sinon on
    /// remplace des boutons par une bande vide et l'écran n'est pas moins chargé.
    ///
    /// Le reflux qui en découle est sûr dans les deux configurations, et ce n'est pas un
    /// hasard : la pile ancre le bord BAS (§7.9.6) donc une bulle empilée grandit vers le
    /// haut, une bulle détachée garde son `Top` donc elle grandit vers le bas — dans les
    /// deux cas le nouveau rectangle CONTIENT l'ancien. Le curseur ne peut donc pas se
    /// retrouver dehors du fait de la révélation, et il n'y a pas d'oscillation
    /// révèle/cache. Inverser l'ancrage de la pile réintroduirait le défaut.
    /// </summary>
    private void ApplyActionsRevealed(bool revealed)
    {
        if (_actionsRevealed == revealed || _closing) return;
        _actionsRevealed = revealed;

        if (!GlassEnvironment.AllowMotion)
        {
            ActionsRow.BeginAnimation(HeightProperty, null);
            ActionsRow.Height = double.NaN;
            ActionsRow.Opacity = 1;
            ActionsRow.Visibility = revealed ? Visibility.Visible : Visibility.Collapsed;
            NotifyLayoutChanged();
            return;
        }

        // La rangée reste VISIBLE pendant toute l'animation, des deux côtés : c'est sa
        // hauteur qui porte le geste. `Collapsed` n'est reposé qu'à l'arrivée, sans quoi
        // il n'y aurait rien à animer.
        ActionsRow.Visibility = Visibility.Visible;
        double to = revealed ? NaturalActionsHeight() : 0;
        double from = ActionsRow.ActualHeight;

        // §7.9.7 (v1.8) — un redimensionnement par image reconstruit TOUT : la fenêtre à
        // couches, la pile optique du verre (`EnsureLayers` est indexé sur la taille) et
        // le flou de l'aura. C'est le poste de coût nº 1 du §7.5, et il est ici
        // incompressible : la carte change réellement de taille.
        //
        // Ce qui l'est, en revanche, c'est tout ce qui tourne À CÔTÉ — et le survol les
        // réveille tous les trois en même temps : ondulation à 24 Hz (`OnMouseEnter` monte
        // le wobble à 1,7), aura à 20 Hz avec son flou, et spéculaire à 30 Hz à chaque
        // mouvement de souris. Trois rendus complets par image, superposés au
        // redimensionnement, sans rien raconter pendant les 170 ms d'une ouverture.
        int generation = ++_actionsGeneration;
        Root.SetMotionSuspended(true);
        Aura.SetMotionSuspended(true);

        // Détente et NON ressort — la leçon du §7.5 : un ressort sur une taille dépasse la
        // cible, et comme `SizeToContent` fait suivre la fenêtre, chaque dépassement est un
        // redimensionnement de fenêtre pour rien. Course courte, aussi : chaque image se
        // paie, et 170 ms suffisent à ne plus lire un saut.
        var grow = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(revealed ? 170 : 150))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        grow.Completed += (_, _) =>
        {
            // Une transition plus récente a pris la main (survol nerveux) : c'est à elle
            // de rendre les horloges, pas à celle-ci, qui les rendrait en plein vol.
            if (generation != _actionsGeneration) return;
            Root.SetMotionSuspended(false);
            Aura.SetMotionSuspended(false);

            if (_closing || _actionsRevealed != revealed) return;

            if (revealed)
            {
                // La hauteur est RELÂCHÉE à l'arrivée. Laisser l'animation la tenir
                // épinglerait la rangée à la valeur mesurée aujourd'hui : « Annuler »
                // apparaissant après une retouche, ou le `WrapPanel` du §7.12.5 passant à
                // deux lignes, seraient rognés par une hauteur figée hier.
                ActionsRow.BeginAnimation(HeightProperty, null);
                ActionsRow.Height = double.NaN;
            }
            else
            {
                ActionsRow.Visibility = Visibility.Collapsed;
            }

            // Le fond n'est rééchantillonné qu'UNE fois, à l'arrivée. Par image, il
            // coûterait un `StretchBlt` + un `DwmFlush` — soit ~14 ms sur les 16 d'une
            // image (§7.10.8). Le reflux de la pile, lui, doit bien suivre chaque image :
            // il est porté par `SizeChanged`, et ne coûte qu'un `SetWindowPos`.
            ReseatBackdrop();
        };
        ActionsRow.BeginAnimation(HeightProperty, grow);

        // L'opacité se règle plus vite que la hauteur et démarre plus tard à la
        // révélation : les boutons se posent dans une place déjà faite, au lieu de
        // grandir avec elle.
        ActionsRow.BeginAnimation(OpacityProperty,
            new DoubleAnimation(revealed ? 1.0 : 0.0, TimeSpan.FromMilliseconds(revealed ? 150 : 120))
            {
                BeginTime = TimeSpan.FromMilliseconds(revealed ? 70 : 0),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
    }

    /// <summary>
    /// Hauteur que la rangée réclame une fois dépliée. Mesurée à chaque fois et non mise
    /// en cache : elle change avec les boutons offerts (« Annuler » après une retouche,
    /// « Exécuter »/« Renoncer » pendant une confirmation), et le `WrapPanel` du §7.12.5
    /// bascule sur deux lignes selon la largeur — une constante serait fausse la moitié
    /// du temps.
    ///
    /// Par `UpdateLayout` et non par `Measure` : mesurer un élément de l'arbre hors passe
    /// de layout laisse un état de mesure incohérent derrière soi (même raison qu'au §7.5).
    /// Les deux passes tiennent dans la même opération du répartiteur, donc aucune image
    /// n'est rendue entre elles — rien ne se voit sauter.
    /// </summary>
    private int _actionsGeneration;
    private double _naturalActions = -1;
    private int _naturalActionsKey = -1;

    /// <summary>Signature des boutons réellement offerts. La hauteur de la rangée n'en
    /// dépend que par eux : le `WrapPanel` du §7.12.5 bascule sur deux lignes selon leur
    /// nombre.</summary>
    private int ActionsKey()
    {
        int key = 0;
        foreach (var button in new[] { AiButton, ActButton, ConfirmButton, CancelActionButton,
                                       UndoButton, InsertButton, CopyButton })
            key = (key << 1) | (button.Visibility == Visibility.Visible ? 1 : 0);
        return key;
    }

    private double NaturalActionsHeight()
    {
        int key = ActionsKey();
        if (key == _naturalActionsKey && _naturalActions > 0) return _naturalActions;

        // Deux passes de layout — donc deux redimensionnements de fenêtre — pour une
        // mesure. Acceptable une fois par CONFIGURATION de boutons ; à chaque survol ce
        // serait le double du coût qu'on vient d'essayer de réduire, payé avant même que
        // l'animation démarre.
        double reprise = ActionsRow.ActualHeight;
        ActionsRow.BeginAnimation(HeightProperty, null);
        ActionsRow.Height = double.NaN;
        UpdateLayout();
        double naturelle = ActionsRow.ActualHeight;
        ActionsRow.Height = reprise;
        UpdateLayout();

        _naturalActionsKey = key;
        _naturalActions = naturelle;
        return naturelle;
    }

    /// <summary>Positionné par le gestionnaire : la dernière bulle créée respire.</summary>
    public bool IsNewest { get; set; } = true;

    /// <summary>Fermeture. Idempotente : plusieurs gestes peuvent la déclencher.</summary>
    public void Dismiss()
    {
        if (_closing) return;
        // Fermer pendant une édition VALIDE la saisie — le texte part au presse-papiers
        // ou dans l'historique, jamais aux oubliettes — et surtout rend le premier plan
        // à l'utilisateur : une bulle qui disparaît en gardant le focus laisse le clavier
        // dans le vide. Avant `_closing`, que `EndEdit` respecte.
        if (_editing) EndEdit(commit: true);
        _closing = true;
        _restTimer?.Stop();   // §7.11.3 (P1) : pas de réveil de gel sur une bulle qui s'efface
        // §7.12.5, piège n°9 : une retouche peut être en vol. L'abandonner ici évite
        // qu'elle tente d'écrire dans une fenêtre en train de disparaître.
        _aiCts?.Cancel();
        Aura.Glow(0, 190);
        Root.FadeAura(190);
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(190));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
        AnimateScale(null, 0.94, 190);
    }

    private void AnimateScale(double? from, double to, double milliseconds)
    {
        if (!GlassEnvironment.AllowMotion)
        {
            RootScale.ScaleX = RootScale.ScaleY = to;
            return;
        }

        var animation = from is double start
            ? new DoubleAnimation(start, to, TimeSpan.FromMilliseconds(milliseconds))
            : new DoubleAnimation(to, TimeSpan.FromMilliseconds(milliseconds));
        animation.EasingFunction = SpringEase.Morph(milliseconds / 1000.0);
        RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    // ─── Retouche IA (§7.12, lot 17) ─────────────────────────────────────────

    /// <summary>Point de passage UNIQUE pour changer le texte affiché. Trois chemins de
    /// sortie lisent <see cref="_text"/> (insertion, copie, glisser-déposer) et
    /// l'affichage est tronqué : sans ce point unique, les quatre divergeraient à la
    /// première retouche.</summary>
    private void SetText(string text)
    {
        _text = text;
        NoteText.Text = text.Length > DisplayMaxChars ? text[..DisplayMaxChars] + "…" : text;
        NoteText.ToolTip = text.Length > DisplayMaxChars ? text : null;
    }

    /// <summary>§7.12.1, §7.14.1 : les boutons n'existent que si la fonctionnalité
    /// correspondante est activée ET utilisable. Une fonctionnalité en ligne ne doit pas
    /// s'annoncer sur une installation qui n'a rien demandé.</summary>
    private void RefreshAiButton()
    {
        AiButton.Visibility = _ai?.IsAvailable == true && _broker is not null
            ? Visibility.Visible
            : Visibility.Collapsed;
        ActButton.Visibility = _actions?.IsAvailable == true && _broker is not null
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    /// <summary>
    /// §7.16.4 — <b>Ctrl + molette</b> règle la puissance de l'IA. Trois décisions dans
    /// l'ordre du code, et l'ordre EST la conception :
    ///
    /// 1. <b>Disponibilité d'abord</b>, avant toute consommation de l'événement : sans clé
    ///    ni consentement, le geste est muet ET laisse passer — la note défile comme avant
    ///    le lot 22, et rien n'annonce une fonctionnalité en ligne que l'installation n'a
    ///    pas demandée (§7.12.1).
    /// 2. <b>Arbitrage par MODIFICATEUR</b> (correction du 28/07, test terrain). La
    ///    première version arbitrait dans l'espace — le texte gardait la molette, le reste
    ///    de la carte réglait la puissance. Deux défauts à l'usage : la même molette faisait
    ///    deux choses selon le pixel survolé, et il fallait un indicateur PERMANENT dans le
    ///    bandeau pour que le geste soit devinable, ce qui encombrait une bulle dont le
    ///    contenu est un texte à lire. Le modificateur rend le geste explicite, uniforme
    ///    sur les deux fenêtres, et libère la molette nue pour le défilement partout.
    /// 3. <b>Refus JOURNALISÉ</b> quand la bulle travaille — même motif que
    ///    <see cref="BeginEdit"/> : un geste sans effet est indiscernable d'une panne.
    ///
    /// Ce chemin est le REPLI de <see cref="WheelHook"/> : quand le geste global est actif,
    /// le hook consomme l'événement et cette méthode n'est jamais atteinte. Elle sert
    /// l'utilisateur qui a coupé le hook — d'où la même combinaison des deux côtés, sans
    /// quoi couper le réglage changerait le geste sans le dire.
    /// </summary>
    private void OnSurfaceWheel(object sender, MouseWheelEventArgs e)
    {
        if (_power is null || !_power.IsAvailable) return;
        // §7.16.4 : Ctrl+Alt. Ctrl seul est le zoom dans à peu près tout, et le geste doit
        // être LE MÊME ici et dans le hook global.
        const ModifierKeys requis = ModifierKeys.Control | ModifierKeys.Alt;
        if ((Keyboard.Modifiers & requis) != requis) return;   // molette nue = défilement
        e.Handled = true;

        if (IsBusy || _closing || _editing || _pendingProposal is not null)
        {
            if (_closing) return;
            if (!_powerRefusalLogged)
            {
                _powerRefusalLogged = true;
                _log.Info("§7.16 : réglage de puissance refusé — la bulle est occupée.");
            }
            ShowStatus("Opération en cours — puissance inchangée.");
            return;
        }

        // Reprise : un nouveau geste jette le reste du précédent (§7.16.4).
        var reprise = unchecked(e.Timestamp - _wheelTimestamp) > 500;
        _wheelTimestamp = e.Timestamp;
        var (crans, residu) = WheelNotch.Accumulate(_wheelResidu, e.Delta, reprise);
        _wheelResidu = residu;
        if (crans == 0) return;

        // Tous les crans d'un coup : une rafale donne UNE incrustation et UNE écriture.
        if (!_power.TryStep(crans, "bulle", out var rung)) return;   // butée : rien à dire
        // §7.16.5 : la bulle DÉDIÉE, jamais le toast ni le bandeau de cette bulle-ci — le
        // texte qu'elle porte est ce qu'on est venu lire.
        PowerHudWindow.Display(rung);
    }

    private void SetAura(GlassTheme.AuraPalette p, double energy, double milliseconds)
    {
        UpdateRestMotion(energy);   // §7.11.3 (P1) : une retouche/action réveille, un retour au repos ré-arme
        Aura.SetPalette(p.Colors);
        Aura.Speed = p.Speed;
        Aura.SetPulsing(p.Waiting);   // §7.11.6 : retouche, préparation, exécution
        Aura.Glow(energy, milliseconds);
        Root.SetAura(p.Primary, p.Secondary, energy, p.Speed, milliseconds);
    }

    /// <summary>Bandeau de statut : pastille + étiquette. C'est le seul endroit qui dit
    /// à l'utilisateur qu'un texte a quitté sa machine (§7.12.1).</summary>
    private void SetStatus(string label, string colorKey)
    {
        StatusText.Text = label;
        if (TryFindResource(colorKey) is Brush brush) StatusDot.Fill = brush;

        // §7.9.7 (v1.8) — point d'accrochage unique de la révélation au survol. Occupation,
        // proposition en attente et entrée/sortie d'édition passent TOUTES par ici pour
        // écrire leur bandeau : y brancher `RefreshActions` évite quatre appels dispersés
        // dont le prochain état ajouté oublierait le sien.
        RefreshActions();
    }

    /// <summary>Pendant une opération, tout ce qui consommerait ou modifierait le texte
    /// est verrouillé. « Fermer » reste actif : l'utilisateur doit toujours pouvoir
    /// se débarrasser d'une bulle, y compris pour abandonner la retouche.</summary>
    private void SetBusy(bool busy)
    {
        IsBusy = busy;
        RefreshActions();   // §7.9.7 : une bulle occupée montre ses actions, survol ou non
        // §7.16.4 : une nouvelle occupation mérite une nouvelle ligne de journal si
        // l'utilisateur retente le geste — mais une seule.
        if (!busy) _powerRefusalLogged = false;
        AiButton.IsEnabled = !busy;
        ActButton.IsEnabled = !busy;
        ConfirmButton.IsEnabled = !busy;
        CancelActionButton.IsEnabled = !busy;
        UndoButton.IsEnabled = !busy;
        InsertButton.IsEnabled = !busy;
        CopyButton.IsEnabled = !busy;
        NoteText.IsHitTestVisible = !busy;   // neutralise le glisser-déposer
    }

    /// <summary>
    /// Parcours complet : dicter l'instruction, l'appliquer, remplacer le texte.
    /// La bulle ne prend jamais le focus (§7.9.3) — c'est précisément pourquoi
    /// l'instruction est DICTÉE et non saisie : aucun champ clavier n'est possible ici.
    /// </summary>
    private async void OnAiClick(object sender, RoutedEventArgs e)
    {
        if (IsBusy || _closing || _broker is null || _ai is null) return;

        var cts = new CancellationTokenSource();
        _aiCts = cts;
        SetBusy(true);

        try
        {
            // 1) Dictée de l'instruction. §7.11.3 : le badge ne s'affiche PLUS « comme
            //    pour une dictée normale » — il prend la roue des actions, comme la bulle
            //    ici. Le bandeau reste ce qui lève l'ambiguïté (ce texte ne sera pas
            //    inséré) ; la teinte ne fait que la doubler, du micro jusqu'au résultat.
            SetStatus("DITES LA MODIFICATION…", "Glass.State.Listening");
            SetAura(GlassTheme.AuraActionListening, 0.85, 260);

            var dictation = await _broker.DictateAsync(
                reason: "instruction de retouche IA",
                timeout: TimeSpan.FromSeconds(90),
                ct: cts.Token,
                initialSilenceMs: DictationBroker.InstructionInitialSilenceMs,
                addToHistory: false);   // une consigne n'est pas une transcription (§7.12.5)

            if (_closing || cts.IsCancellationRequested) return;

            switch (dictation.Kind)
            {
                case DictationOutcomeKind.Ok:
                    break;
                case DictationOutcomeKind.Busy:
                    RestoreAfterAi("Une autre dictée est en cours.");
                    return;
                case DictationOutcomeKind.Cancelled:
                    RestoreAfterAi(null);   // Échap : l'utilisateur sait ce qu'il a fait
                    return;
                case DictationOutcomeKind.TimedOut:
                    RestoreAfterAi("Aucune instruction entendue.");
                    return;
                default:
                    RestoreAfterAi(dictation.Error ?? "Dictée impossible.");
                    return;
            }

            var instruction = dictation.Text ?? "";
            if (string.IsNullOrWhiteSpace(instruction))
            {
                RestoreAfterAi("Aucune instruction entendue.");
                return;
            }

            // 2) Appel API. Le halo passe en cycle rapide : c'est le vocabulaire déjà
            //    établi pour « ça travaille » (§7.11.3), sur la roue des actions.
            SetStatus("RETOUCHE EN COURS…", "Glass.State.Processing");
            SetAura(GlassTheme.AuraAction, 0.9, 220);

            var result = await _ai.RewriteAsync(_text, instruction, cts.Token);
            if (_closing || cts.IsCancellationRequested) return;

            if (!result.IsOk)
            {
                RestoreAfterAi(result.Message ?? "Retouche impossible.");
                return;
            }

            // 3) Remplacement. La hauteur change → il FAUT refluer la pile.
            ApplyRewrite(result.Text!);
        }
        catch (Exception ex)
        {
            // §13 : un échec de retouche ne doit jamais faire disparaître la bulle —
            // le texte d'origine est encore la seule copie à l'écran.
            _log.Error("Retouche IA : échec inattendu", ex);
            if (!_closing) RestoreAfterAi("Retouche impossible.");
        }
        finally
        {
            if (ReferenceEquals(_aiCts, cts)) _aiCts = null;
            cts.Dispose();
            if (!_closing) SetBusy(false);
        }
    }

    private void ApplyRewrite(string rewritten)
    {
        SetText(rewritten);
        _rewritten = true;
        UndoButton.Visibility = Visibility.Visible;

        // Marqueur permanent : ce texte est passé par un service en ligne (§7.12.1).
        SetStatus("RETOUCHÉ PAR IA", "Glass.State.Processing");
        SetAura(GlassTheme.AuraSuccess, 0.95, 240);

        // La retombée doit être DIFFÉRÉE : enchaîner deux Glow() dans la même passe
        // remplace l'animation précédente au lieu de la suivre — l'impulsion de succès
        // ne serait jamais visible.
        var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
        settle.Tick += (_, _) =>
        {
            settle.Stop();
            if (!_closing) SetAura(GlassTheme.AuraNote, IsNewest ? RestingAura : 0.16, 900);
        };
        settle.Start();

        _log.Info($"Retouche IA appliquée ({rewritten.Length} caractères).");
        NotifyLayoutChanged();
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        if (IsBusy || _closing || !_rewritten) return;

        SetText(_originalText);
        _rewritten = false;
        UndoButton.Visibility = Visibility.Collapsed;
        // Annuler la retouche ne ramène PAS forcément à une transcription locale : sur une
        // bulle née d'une rédaction (§7.13.4), le texte d'origine vient déjà du réseau.
        SetStatus(RestingLabel, RestingColorKey);
        ShowStatus("Retouche annulée.");
        _log.Info("Retouche IA annulée — retour au texte dicté.");
        NotifyLayoutChanged();
    }

    // ─── Actions (§7.14.5, lot 19) ───────────────────────────────────────────

    /// <summary>Proposition en attente de confirmation, et session de l'appel 1 dont
    /// l'appel 2 reprendra le fil. Non nuls ensemble ou nuls ensemble.</summary>
    private ActionProposal? _pendingProposal;
    private string? _actionSessionId;

    /// <summary>Texte affiché avant qu'une proposition ne le remplace — « Renoncer » le
    /// rétablit. Distinct de <c>_originalText</c> : une bulle peut avoir été retouchée
    /// (§7.12) avant qu'on agisse dessus.</summary>
    private string? _textBeforeProposal;

    /// <summary>
    /// §7.14.5 — appel 1 : le modèle explore et PROPOSE. Il ne peut rien écrire, l'outil
    /// d'écriture n'étant pas dans son allowlist. Même dictée d'instruction qu'au §7.12,
    /// et pour la même raison : une bulle ne prend jamais le focus clavier (§7.9.3).
    /// </summary>
    private async void OnActClick(object sender, RoutedEventArgs e)
    {
        if (IsBusy || _closing || _broker is null || _actions is null) return;
        if (_pendingProposal is not null) return;   // une confirmation est déjà à l'écran

        var cts = new CancellationTokenSource();
        _aiCts = cts;
        SetBusy(true);

        try
        {
            SetStatus("DITES L'ACTION…", "Glass.State.Listening");
            SetAura(GlassTheme.AuraActionListening, 0.85, 260);

            var dictation = await _broker.DictateAsync(
                reason: "instruction d'action",
                timeout: TimeSpan.FromSeconds(90),
                ct: cts.Token,
                initialSilenceMs: DictationBroker.InstructionInitialSilenceMs,
                addToHistory: false);   // une consigne n'est pas une transcription

            if (_closing || cts.IsCancellationRequested) return;

            switch (dictation.Kind)
            {
                case DictationOutcomeKind.Ok:
                    break;
                case DictationOutcomeKind.Busy:
                    RestoreAfterAi("Une autre dictée est en cours.");
                    return;
                case DictationOutcomeKind.Cancelled:
                    RestoreAfterAi(null);
                    return;
                case DictationOutcomeKind.TimedOut:
                    RestoreAfterAi("Aucune instruction entendue.");
                    return;
                default:
                    RestoreAfterAi(dictation.Error ?? "Dictée impossible.");
                    return;
            }

            var instruction = dictation.Text ?? "";
            if (string.IsNullOrWhiteSpace(instruction))
            {
                RestoreAfterAi("Aucune instruction entendue.");
                return;
            }

            SetWorkingStage("PRÉPARATION…", "Glass.State.Processing", "Préparation de l'action…");
            SetAura(GlassTheme.AuraAction, 0.9, 220);

            // Session imposée par nous (§7.14.5) : la corrélation avec l'appel 2 reste
            // sûre même si l'appel 1 échoue tard.
            var sessionId = Guid.NewGuid().ToString();
            var proposal = await _actions.ProposeAsync(instruction, _text, sessionId, cts.Token);
            if (_closing || cts.IsCancellationRequested) return;

            if (!proposal.IsOk)
            {
                RestoreAfterAi(proposal.Message ?? "Action impossible.");
                return;
            }

            if (proposal.Proposal!.NeedsConfirmation)
                ShowProposal(proposal.Proposal, sessionId);
            else
                ApplyActionResult(proposal.Proposal.Summary, "RÉPONSE", proposal.Message);
        }
        catch (Exception ex)
        {
            _log.Error("Action : échec inattendu de la préparation", ex);
            if (!_closing) RestoreAfterAi("Action impossible.");
        }
        finally
        {
            if (ReferenceEquals(_aiCts, cts)) _aiCts = null;
            cts.Dispose();
            if (!_closing) SetBusy(false);
        }
    }

    /// <summary>§7.14.5, étape 3 — la confirmation. Le bandeau nomme l'OUTIL, pas
    /// seulement l'intention : c'est ce qui distingue « je vais créer un ticket » de
    /// « je vais appeler save_issue ».</summary>
    private void ShowProposal(ActionProposal proposal, string sessionId)
    {
        _pendingProposal = proposal;
        _actionSessionId = sessionId;
        _textBeforeProposal = _text;

        // §7.14.5 — ce qui est SOUMIS au clic. Le nom de l'outil ne suffit pas : chez
        // Linear `save_issue` est un *upsert*, donc « crée un ticket » et « réécris ce
        // ticket » sont le même outil (Annexe D 98). Ce sont les arguments qui disent
        // laquelle des deux opérations va réellement avoir lieu.
        //
        // La PREMIÈRE ligne dit qu'aucune décision n'est prise (Annexe D 100). Ce n'est
        // pas une redondance avec les boutons : l'utilisateur qui a lancé l'action il y a
        // deux minutes ne relit pas les boutons, il lit le texte — et il est parti
        // chercher dans Linear un ticket qui n'existait pas.
        var lines = new List<string> { "⏸ RIEN N'EST ENCORE FAIT — à confirmer :", proposal.Summary };
        if (proposal.Target is { Length: > 0 } target) lines.Add($"→ {target}");
        if (proposal.DescribeArguments() is { Length: > 0 } arguments)
            lines.Add($"\n{arguments}");
        SetText(string.Join('\n', lines));

        SetStage($"CONFIRMER · {ActionService.ShortName(proposal.Tool!)}", "Glass.State.Listening",
                 "En attente de confirmation");
        SetAura(GlassTheme.AuraActionListening, 0.9, 240);

        // Pendant la confirmation, « Insérer » et « Copier » disparaissent : ils
        // porteraient sur un texte de proposition, ce qui n'a aucun sens — et la règle
        // 7.3 n'autorise qu'un seul élément teinté, désormais « Exécuter ».
        ConfirmButton.Visibility = Visibility.Visible;
        CancelActionButton.Visibility = Visibility.Visible;
        InsertButton.Visibility = Visibility.Collapsed;
        CopyButton.Visibility = Visibility.Collapsed;
        AiButton.IsEnabled = false;
        ActButton.IsEnabled = false;

        _log.Info("Action : proposition en attente de confirmation.");   // §13 : jamais le contenu
        NotifyLayoutChanged();
    }

    /// <summary>§7.14.5, étape 4 — après le clic, et seulement après. L'allowlist de cet
    /// appel est celle de la lecture PLUS l'unique outil que l'utilisateur vient de lire.</summary>
    private async void OnConfirmActionClick(object sender, RoutedEventArgs e)
    {
        if (IsBusy || _closing || _actions is null) return;
        if (_pendingProposal is null || _actionSessionId is null) return;

        var proposal = _pendingProposal;
        var sessionId = _actionSessionId;
        var cts = new CancellationTokenSource();
        _aiCts = cts;
        SetBusy(true);

        try
        {
            SetWorkingStage("EXÉCUTION…", "Glass.State.Processing", "Exécution de l'action…");
            SetAura(GlassTheme.AuraAction, 0.95, 220);

            var result = await _actions.ExecuteAsync(proposal, sessionId, cts.Token);
            if (_closing || cts.IsCancellationRequested) return;

            // §7.14.9 — l'agent a répondu, mais l'opération n'a PAS eu lieu : l'outil a
            // rendu une erreur, ou n'a jamais été appelé. Ce cas affichait « ACTION
            // EXÉCUTÉE » sur un ticket qui n'existait pas (Annexe D 103). Le compte rendu
            // du modèle explique l'échec : il est utile, on le garde — mais sous un
            // bandeau qui dit la vérité, et sans proposer de refaire le même appel à
            // l'identique, qui échouerait pareil.
            if (result.Status == AgentStatus.ToolFailed)
            {
                EndProposal();
                ApplyActionResult(result.Text, "ACTION NON EXÉCUTÉE", result.Message,
                                  GlassTheme.AuraError);
                return;
            }

            if (!result.IsOk)
            {
                // L'échec ramène à la proposition, pas au texte d'origine : l'utilisateur
                // peut réessayer sans redicter.
                RestoreAfterAi(result.Message ?? "Exécution impossible.");
                return;
            }

            EndProposal();
            ApplyActionResult(result.Text, "ACTION EXÉCUTÉE", result.Message);
        }
        catch (Exception ex)
        {
            _log.Error("Action : échec inattendu de l'exécution", ex);
            if (!_closing) RestoreAfterAi("Exécution impossible.");
        }
        finally
        {
            if (ReferenceEquals(_aiCts, cts)) _aiCts = null;
            cts.Dispose();
            if (!_closing) SetBusy(false);
        }
    }

    private void OnCancelActionClick(object sender, RoutedEventArgs e)
    {
        if (IsBusy || _closing || _pendingProposal is null) return;

        var previous = _textBeforeProposal;
        EndProposal();
        if (previous is not null) SetText(previous);
        SetStage(RestingLabel, RestingColorKey, null);
        SetAura(GlassTheme.AuraNote, IsNewest ? RestingAura : 0.16, 520);
        ShowStatus("Action abandonnée — rien n'a été exécuté.");
        _log.Info("Action : proposition refusée par l'utilisateur.");
        NotifyLayoutChanged();
    }

    /// <summary>Sortie de l'état « confirmation » — les deux boutons repartent, les
    /// actions ordinaires reviennent. Appelé sur les DEUX issues.</summary>
    private void EndProposal()
    {
        _pendingProposal = null;
        _actionSessionId = null;
        _textBeforeProposal = null;
        ConfirmButton.Visibility = Visibility.Collapsed;
        CancelActionButton.Visibility = Visibility.Collapsed;
        InsertButton.Visibility = Visibility.Visible;
        CopyButton.Visibility = Visibility.Visible;
        AiButton.IsEnabled = true;
        ActButton.IsEnabled = true;
    }

    /// <summary>Compte rendu ou réponse : le texte de la bulle est remplacé, le bandeau
    /// dit ce qui s'est passé. Comme au §7.12, la hauteur change → il FAUT refluer.</summary>
    private void ApplyActionResult(string text, string label, string? notice,
                                   GlassTheme.AuraPalette? palette = null)
    {
        bool echec = palette is not null;
        if (text.Length > 0) SetText(text);
        SetStage(label, echec ? "Glass.State.Error" : "Glass.State.Processing", null);
        SetAura(palette ?? GlassTheme.AuraSuccess, 0.95, 240);

        // Retombée DIFFÉRÉE : deux Glow() enchaînés dans la même passe se remplacent
        // au lieu de se suivre (§7.12.5, piège n°5).
        var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
        settle.Tick += (_, _) =>
        {
            settle.Stop();
            if (!_closing) SetAura(GlassTheme.AuraNote, IsNewest ? RestingAura : 0.16, 900);
        };
        settle.Start();

        if (notice is not null) ShowStatus(notice);
        _log.Info($"Action : terminée ({text.Length} caractères rendus).");
        NotifyLayoutChanged();
    }

    /// <summary>Retour à l'état stable après un échec ou une annulation : le texte n'a
    /// pas bougé, donc la géométrie non plus — inutile de refluer la pile.</summary>
    private void RestoreAfterAi(string? message)
    {
        // Une proposition en attente garde son bandeau : l'échec porte sur l'exécution,
        // pas sur la proposition, et « Exécuter » doit rester offert.
        if (_pendingProposal is not null)
        {
            SetStage($"CONFIRMER · {ActionService.ShortName(_pendingProposal.Tool!)}",
                     "Glass.State.Listening", "En attente de confirmation");
            SetAura(GlassTheme.AuraNote, IsNewest ? RestingAura : 0.16, 520);
            if (message is not null) ShowStatus(message);
            return;
        }

        SetStage(RestingLabel, RestingColorKey, null);
        SetAura(GlassTheme.AuraNote, IsNewest ? RestingAura : 0.16, 520);
        if (message is not null) ShowStatus(message);
    }

    /// <summary>§7.12.5, pièges n°1 et n°2 : la hauteur a changé, donc (a) la pile doit
    /// refluer et (b) l'échantillon du fond sous le verre est périmé — sans le second,
    /// la bulle afficherait le décor d'avant le redimensionnement.</summary>
    private void NotifyLayoutChanged()
    {
        UpdateLayout();
        LayoutChanged?.Invoke(this);
        ReseatBackdrop();
    }

    // ─── Déplacement de la bulle (§7.9.4, poignée) ───────────────────────────

    /// <summary>Point d'appui, en coordonnées du plan — mémorisé au DOWN et non au
    /// franchissement du seuil : c'est le pixel que l'utilisateur a visé, donc le seul
    /// qui doive rester sous son curseur pendant la réduction (§7.10.13, point 2).</summary>
    private Point _movePlaneOrigin;
    private Point _moveOrigin;
    private bool _moveArmed;

    /// <summary>
    /// §7.9.4 (v1.8) — toute la carte déplace la bulle, sauf le texte et les boutons.
    ///
    /// L'appui n'engage donc plus rien : il ARME seulement. Sans ce seuil, un simple clic
    /// sur le verre détacherait la bulle de l'empilement (§7.9.6) et ferait clignoter le
    /// repli en jeton — deux effets qu'on ne demande pas en cliquant. Le seuil système est
    /// exactement l'arbitrage que le glisser-déposer du texte utilise déjà depuis le
    /// §7.9.4 d'origine ; il n'a pas fallu l'inventer, juste l'appliquer au second geste.
    /// </summary>
    private void OnSurfaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        Root.Illuminate(e.GetPosition(Root));   // règle 2.6
        _moveOrigin = e.GetPosition(this);
        _movePlaneOrigin = e.GetPosition(Plane);
        _moveArmed = true;
    }

    private void OnSurfaceMouseMove(object sender, MouseEventArgs e)
    {
        if (!_moveArmed) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _moveArmed = false;
            return;
        }

        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _moveOrigin.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(p.Y - _moveOrigin.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _moveArmed = false;
        BeginMove(_movePlaneOrigin);
    }

    private void BeginMove(Point grabInPlane)
    {
        IsDetached = true;

        // §7.10.13, point 5 : la bulle se réduit à sa poignée, son bandeau et son texte.
        // Avant `Grab`, pour que l'échelle s'applique à la géométrie déjà repliée.
        SetDragProxy(true);

        // §7.10.13 : la bulle se réduit DANS la main, autour du point saisi — c'est la
        // seule origine qui laisse ce pixel sous le curseur pendant la contraction.
        // À poser avant `DragMove()`, qui bloque le temps de la boucle modale de Windows.
        _lift.Grab(grabInPlane);
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // bouton relâché pendant l'appel
        }

        // Les actions reviennent AVANT le rééchantillonnage : celui-ci doit voir la
        // géométrie finale (§7.10.13, point 4), et le retour se joue de toute façon
        // pendant l'extinction de 60 ms, donc il ne se voit pas.
        SetDragProxy(false);
        // Repousse ET rééchantillonnage du fond, dans cet ordre (§7.10.13, point 4).
        _lift.Release();
        // §7.11.3 (P1) : DragLift.Release() relâche SetMotionSuspended pour TOUT le monde
        // (§7.10.13, point 3). Une bulle non-récente doit re-geler ses horloges après le
        // geste, sinon le déplacement les dégèlerait pour toujours.
        if (!IsNewest) ArmMotionRest();
    }

    /// <summary>
    /// §7.10.13, point 5 — replie la bulle en jeton de déplacement, ou la déplie.
    ///
    /// Le point délicat est le MOMENT, pas le repli : `SizeToContent="Height"` fait
    /// suivre la fenêtre, donc c'est un vrai redimensionnement. Joué pendant la boucle
    /// modale de `DragMove()`, il ferait dériver le contenu sous le curseur (le grief du
    /// point 1). Joué avant l'entrée dans la boucle, il n'a aucun effet sur elle : la
    /// hauteur change par le BAS — `Top` ne bouge pas — donc la poignée reste exactement
    /// sous la main. `UpdateLayout()` force la mesure ici et maintenant : sans lui, elle
    /// serait différée à la première image… c'est-à-dire dans la boucle.
    /// </summary>
    private void SetDragProxy(bool compact)
    {
        // Court-circuite volontairement `ApplyActionsRevealed` : pas de reflux de pile ni
        // de rééchantillonnage ici, ils seraient jetés par le geste qui suit. Mais
        // `_actionsRevealed` reste synchronisé, sinon la révélation au survol se croirait
        // déjà faite au retour du déplacement.
        _movingWindow = compact;
        _actionsRevealed = !compact;
        ActionsRow.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        UpdateLayout();
        if (!compact) RefreshActions();
    }

    /// <summary>Le décor a changé sous la bulle : on l'efface une image, on
    /// rééchantillonne, on la rematérialise (§7.10.8). Porté par <see cref="DragLift"/>
    /// depuis la v1.8 — le badge en avait une copie mot pour mot.</summary>
    private void ReseatBackdrop() => _lift.Reseat();

    // ─── Glisser-déposer du texte (§7.9.4) ───────────────────────────────────

    /// <summary>
    /// §7.9.3 / §7.9.4 (v1.8) — le texte ne retient plus que le DOUBLE-clic, qui ouvre
    /// l'édition. L'appui simple n'est pas marqué : il remonte jusqu'à `Root`, qui arme le
    /// déplacement. C'est ce qui rend la carte déplaçable **partout**, texte compris.
    ///
    /// Les deux gestes ne se disputent rien : le déplacement ne démarre qu'au seuil de
    /// glissement, et un double-clic ne franchit aucun seuil. Le premier clic arme donc
    /// un déplacement qui ne partira jamais — d'où le désarmement explicite, sans quoi un
    /// mouvement de souris juste après l'ouverture de l'édition ferait décoller la carte.
    /// </summary>
    private void OnTextMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount < 2) return;

        _moveArmed = false;
        e.Handled = true;
        BeginEdit(e.GetPosition(NoteText));
    }

    /// <summary>Le creux de survol (§7.9.3) : la seule chose qui annonce le double-clic.
    /// Fondu court — c'est un accompagnement du curseur, pas un événement.</summary>
    private void OnTextEnter(object sender, MouseEventArgs e) => FadeTextHover(1.0);

    private void OnTextLeave(object sender, MouseEventArgs e) => FadeTextHover(0.0);

    private void FadeTextHover(double to)
    {
        // Pendant l'édition l'éditeur porte déjà son propre fond : un second creux
        // par-dessus se lirait comme un champ dans un champ.
        if (_editing || _closing) to = 0;

        if (!GlassEnvironment.AllowMotion)
        {
            TextHover.BeginAnimation(OpacityProperty, null);
            TextHover.Opacity = to;
            return;
        }
        TextHover.BeginAnimation(OpacityProperty,
            new DoubleAnimation(to, TimeSpan.FromMilliseconds(to > 0 ? 130 : 200))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
    }

    // ─── Édition directe du texte (§7.9.3, lot 21) ───────────────────────────

    /// <summary>Vrai pendant l'édition — la fenêtre est alors ACTIVABLE, ce qu'elle n'est
    /// à aucun autre moment de sa vie.</summary>
    private bool _editing;

    /// <summary>
    /// Fenêtre à qui rendre le premier plan en sortant d'édition. Une bulle porte
    /// `WS_EX_NOACTIVATE` précisément pour ne jamais le voler (§7.9.3) : « Insérer »
    /// s'appuie sur le fait que la fenêtre de l'utilisateur est TOUJOURS au premier plan.
    /// L'édition est la seule exception, donc la seule à devoir réparer ce qu'elle casse.
    /// </summary>
    private IntPtr _editReturnTarget;

    /// <summary>Texte d'avant l'édition — Échap l'y ramène. Distinct de
    /// <c>_originalText</c> (avant retouche IA) et de <c>_textBeforeProposal</c>.</summary>
    private string? _textBeforeEdit;

    /// <summary>
    /// Entre en édition : mémorise la cible d'insertion, rend la fenêtre activable, lui
    /// donne le premier plan, puis pose le curseur à l'endroit cliqué.
    ///
    /// L'ordre compte. `GetForegroundWindow()` doit être lu AVANT toute activation — une
    /// fois la bulle au premier plan, la cible est irrécupérable. Et `SetForegroundWindow`
    /// n'aboutit que parce que l'utilisateur vient de cliquer sur NOTRE fenêtre : Windows
    /// l'accorde au processus qui a reçu la dernière entrée. C'est aussi pourquoi
    /// l'édition ne peut pas s'ouvrir autrement que par un clic.
    /// </summary>
    private void BeginEdit(Point clickPoint)
    {
        // Une bulle occupée porte un texte qui ne lui appartient pas encore : résumé de
        // proposition (§7.14.5), retouche en vol. L'éditer n'aurait aucun sens.
        if (_editing || IsBusy || _closing || _pendingProposal is not null)
        {
            // §13 — un REFUS doit se voir. Sans cette ligne, un clic sans effet est
            // indiscernable d'une édition qui n'a jamais démarré : c'est le défaut
            // d'Annexe D 88 (trois refus corrects lus comme « le raccourci est mort »).
            if (!_closing)
                _log.Info("§7.9.3 : édition refusée — la bulle est occupée.");
            return;
        }

        _editReturnTarget = Win32.GetForegroundWindow();
        _editing = true;
        _textBeforeEdit = _text;

        SetWindowActivatable(true);

        NoteEditor.Text = _text;
        NoteEditor.Visibility = Visibility.Visible;
        NoteText.Visibility = Visibility.Collapsed;

        Activate();
        Win32.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        NoteEditor.Focus();
        Keyboard.Focus(NoteEditor);

        // Curseur là où l'utilisateur a cliqué, pas en tête : il vise un mot précis.
        int index = NoteEditor.GetCharacterIndexFromPoint(clickPoint, true);
        NoteEditor.CaretIndex = index >= 0 ? index : NoteEditor.Text.Length;

        SetStatus("MODIFICATION — ÉCHAP POUR ANNULER", "Glass.State.Listening");

        // §13 : l'ENTRÉE en édition, pas seulement son résultat. C'est le seul moment où
        // une bulle prend le focus clavier — donc le seul suspect si un vol de focus est
        // rapporté. `IsActive` dit si la bascule a réellement abouti : `SetForegroundWindow`
        // peut échouer silencieusement quand un autre processus tient le premier plan.
        _log.Info($"§7.9.3 : édition ouverte ({_text.Length} caractères, " +
                  $"fenêtre active={IsActive}).");

        NotifyLayoutChanged();
    }

    /// <summary>
    /// Sort d'édition. <paramref name="commit"/> faux = Échap, le texte d'avant revient.
    /// Restaure `WS_EX_NOACTIVATE` et rend le premier plan à la fenêtre de l'utilisateur :
    /// sans quoi « Insérer » collerait dans la bulle elle-même.
    /// </summary>
    private void EndEdit(bool commit)
    {
        if (!_editing) return;
        _editing = false;

        string retenu = commit ? NoteEditor.Text : _textBeforeEdit ?? _text;
        _textBeforeEdit = null;

        NoteEditor.Visibility = Visibility.Collapsed;
        NoteText.Visibility = Visibility.Visible;
        SetWindowActivatable(false);

        // Un texte vidé par mégarde laisserait une bulle muette, avec « Insérer » actif
        // sur du vide. On garde alors la version précédente.
        int avant = _text.Length;
        if (!string.IsNullOrWhiteSpace(retenu) && retenu != _text)
        {
            SetText(retenu);
            _log.Info($"§7.9.3 : édition validée — {avant} → {retenu.Length} caractères.");
            ShowStatus("Modification enregistrée.");
        }
        else if (!commit)
        {
            _log.Info("§7.9.3 : édition annulée (Échap) — texte inchangé.");
            ShowStatus("Modification annulée.");
        }
        else
        {
            // Fermée sans changement : le cas le plus fréquent (clic pour lire, puis
            // clic ailleurs). Journalisé quand même — sans lui, on ne saurait pas que
            // l'édition s'est bien REFERMÉE, donc que le focus a été rendu.
            _log.Info("§7.9.3 : édition fermée — texte inchangé.");
        }

        SetStatus(RestingLabel, RestingColorKey);

        // Rendre le premier plan AVANT que l'utilisateur ne clique « Insérer » : ce
        // bouton lit `GetForegroundWindow()` et n'a aucune cible mémorisée (§7.9.3).
        //
        // Mais SEULEMENT si c'est nous qui l'avons — sinon l'utilisateur a cliqué dans
        // une troisième application, et lui reprendre le premier plan pour le rendre à
        // une fenêtre qu'il vient de quitter serait exactement le vol de focus que tout
        // le §7.9.3 s'emploie à éviter. La sortie d'édition répare ce qu'elle a cassé,
        // rien de plus.
        var self = new WindowInteropHelper(this).Handle;
        if (_editReturnTarget != IntPtr.Zero &&
            !Win32.IsShellWindow(_editReturnTarget) &&
            Win32.GetForegroundWindow() == self)
            Win32.SetForegroundWindow(_editReturnTarget);
        _editReturnTarget = IntPtr.Zero;

        NotifyLayoutChanged();
    }

    /// <summary>Bascule `WS_EX_NOACTIVATE` — le style qui interdit à la bulle de prendre
    /// le focus. Retiré le temps de l'édition, remis aussitôt après : c'est lui qui fait
    /// tenir tout le §7.9.3, et une bulle qui le perdrait durablement volerait le focus
    /// à chaque clic.</summary>
    private void SetWindowActivatable(bool activatable)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        long ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        ex = activatable ? ex & ~Win32.WS_EX_NOACTIVATE : ex | Win32.WS_EX_NOACTIVATE;
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(ex));
    }

    /// <summary>Échap annule, Ctrl+Entrée valide. Entrée seul insère un saut de ligne :
    /// une réponse rédigée est multi-ligne, en faire une validation rendrait le texte
    /// impossible à mettre en forme.</summary>
    private void OnEditorKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            EndEdit(commit: false);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            EndEdit(commit: true);
            e.Handled = true;
        }
    }

    /// <summary>Cliquer ailleurs valide — c'est le geste attendu, et surtout la seule
    /// sortie possible si l'utilisateur ne connaît aucun raccourci. Sans cela, une bulle
    /// resterait activable indéfiniment et continuerait de voler le focus.</summary>
    private void OnEditorLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        => EndEdit(commit: true);

    // §7.9.4 (v1.8) — le glisser-déposer OLE du texte (`DragDrop.DoDragDrop`) vivait ici.
    // Il occupait exactement les pixels que le déplacement de la carte réclame désormais,
    // et deux gestes ne peuvent pas se partager les mêmes pixels : il est retiré.
    //
    // Ce n'est pas une perte sèche. Le §7.9.4 notait déjà que le dépôt OLE **n'est pas
    // universel** (Windows Terminal, plusieurs applications Electron l'ignorent
    // silencieusement) et que « Insérer » existe précisément parce que `Ctrl+V`, lui,
    // fonctionne partout. Le geste retiré était le moins fiable des deux, et c'est celui
    // qui, manqué, fermait la bulle (Annexe D 120).

    // ─── Boutons (§7.9.5) ────────────────────────────────────────────────────

    private void OnInsertClick(object sender, RoutedEventArgs e)
    {
        // La bulle n'a jamais pris le focus : la fenêtre de premier plan est
        // toujours celle de l'utilisateur, curseur intact dans son champ (§7.9.3).
        var target = Win32.GetForegroundWindow();
        if (Win32.IsShellWindow(target))
        {
            _injector.CopyToClipboard(_text);
            ShowStatus("Aucune fenêtre cible — texte copié.");
            return;
        }

        // Inject() bloque l'appelant ~200-400 ms (thread STA + séquence §8.2).
        // Acceptable ici : c'est un clic explicite, pas un chemin automatique.
        var report = _injector.Inject(_text, target, _settings.Current.Behavior.PreserveClipboard);
        if (report.Outcome == InjectionOutcome.Injected)
        {
            if (_settings.Current.Bubble.CloseAfterUse) Dismiss();
            else ShowStatus("Texte inséré.");
            return;
        }
        ShowStatus(report.UserNotice ?? "Insertion impossible — texte copié.");
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        // Copier n'est pas consommer : la bulle reste ouverte (§7.9.5).
        ShowStatus(_injector.CopyToClipboard(_text)
            ? "Texte copié dans le presse-papiers."
            : "Presse-papiers inaccessible.");
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Dismiss();

    /// <summary>§7.9.7 : retour d'action en pastille superposée. Elle ne prend pas de
    /// place dans le flux, donc la bulle ne change pas de hauteur et la pile ne
    /// reflue pas à chaque clic.</summary>
    private void ShowStatus(string message)
    {
        ToastText.Text = message;
        Toast.Visibility = Visibility.Visible;
        Toast.BeginAnimation(OpacityProperty,
            new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)));
        // §7.9.7 : le toast partage la rangée 3. Rangée repliée, il en deviendrait le
        // seul occupant et redéfinirait la hauteur de la carte — exactement le défaut
        // que le toast avait été introduit pour supprimer.
        RefreshActions();
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void HideToast()
    {
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) =>
        {
            if (Toast.Opacity >= 0.05) return;
            Toast.Visibility = Visibility.Collapsed;
            RefreshActions();   // le toast ne force plus rien : la rangée peut retomber
        };
        Toast.BeginAnimation(OpacityProperty, fade);
    }

    protected override void OnClosed(EventArgs e)
    {
        // Close() peut arriver sans passer par Dismiss() (plafond du gestionnaire,
        // arrêt de l'application) : c'est le dernier filet pour couper une retouche.
        _closing = true;
        _aiCts?.Cancel();
        _statusTimer.Stop();
        base.OnClosed(e);
    }
}
