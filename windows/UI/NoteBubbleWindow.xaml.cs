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
using VoxLocal.Resources;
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
    private readonly FavoritesService? _favorites; // §7.17 : épinglage dans la palette
    private readonly DispatcherTimer _statusTimer;

    /// <summary>Reste de molette et horodatage du dernier événement (§7.16.4) : un pavé
    /// tactile envoie des deltas partiels, et un reste vieux de cinq minutes ne doit pas
    /// s'ajouter à une pichenette pour faire un cran.</summary>
    private int _wheelRemainder;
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
        => _rewritten ? Loc.T("Note_Bandeau_Retouche") : _aiOrigin ?? Loc.T("Note_Bandeau_Pret");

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
            int seconds = (int)(DateTime.UtcNow - _stageStarted).TotalSeconds;
            // Avant 3 s, le compteur ne ferait que clignoter sur une attente qu'on ne
            // voit pas passer.
            if (seconds < 3) return;
            StatusText.Text = $"{_stageLabel} {seconds} s";
            ActivityChanged?.Invoke($"{_stageBadge} {seconds} s");
        };
        _stageClock.Start();
    }

    private void StopStageClock()
    {
        _stageClock?.Stop();
        _stageClock = null;
    }

    /// <summary><paramref name="power"/> puis <paramref name="favorites"/> sont en DERNIER,
    /// après <paramref name="aiBanner"/> : les tests de fumée construisent en positionnel,
    /// et un paramètre inséré au milieu les casserait sans que la compilation ne dise
    /// pourquoi. Tout nouveau paramètre s'ajoute donc à la FIN.</summary>
    public NoteBubbleWindow(Logger log, SettingsService settings, TextInjector injector,
        DictationBroker? broker, AiRewriteService? ai, ActionService? actions,
        string text, double audioSeconds = 0, string? aiBanner = null,
        AiPowerController? power = null, FavoritesService? favorites = null,
        ProviderBrand? brand = null)
    {
        InitializeComponent();
        _log = log;
        _settings = settings;
        _injector = injector;
        _broker = broker;
        _ai = ai;
        _actions = actions;
        _power = power;
        _favorites = favorites;
        _text = text;
        _originalText = text;
        _aiOrigin = string.IsNullOrWhiteSpace(aiBanner) ? null : aiBanner;

        // §7.10.13 — `IsAlive` : une bulle ferme sur une animation d'opacité (§7.9.3),
        // elle est donc encore VISIBLE pendant sa propre fermeture. Sans cette garde, un
        // relâchement concomitant la ferait réapparaître à opacité 1.
        _lift = new DragLift(this, Plane, PlaneScale, Root, Aura) { IsAlive = () => !_closing };

        SetText(text);
        RefreshAiButton();

        // §9.4 / §7.10.4 (correction C-1) : l'opacité du matériau est UNE seule valeur pour
        // toute l'interface — la bulle la reçoit comme le badge, au lieu de rester au 0,72
        // par défaut de la propriété.
        ApplyMaterialOpacity();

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

        // §7.18.11 : QUI a répondu. La marque est reçue toute faite, FIGÉE au moment de
        // l'appel — la relire ici la ferait changer sur une bulle déjà ouverte dès qu'on
        // change de prestataire dans les Paramètres. Indépendante du bandeau : une dictée
        // simplement CORRIGÉE (§7.15) garde « TRANSCRIPTION PRÊTE » et reçoit la marque.
        ShowBrand(brand);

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
        Win32.MakeNoActivateToolWindow(new WindowInteropHelper(this).Handle);
    }

    /// <summary>§9.4 / §7.10.4 (correction C-1) — même réglage et même clamp bas que
    /// <c>BadgeWindow.ApplyAppearanceSettings</c>.</summary>
    private void ApplyMaterialOpacity()
        => Root.MaterialOpacity = Math.Clamp(_settings.Current.Badge.Opacity, 0.60, 1.00);

    /// <summary>Repousse l'opacité quand le réglage change pendant que la bulle est à
    /// l'écran (§9.4), relayé par <see cref="NoteBubbleManager.RefreshAppearance"/>.</summary>
    public void RefreshAppearance() => ApplyMaterialOpacity();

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
        GlassScale.Animate(RootScale, 0.92, 1.0, 420);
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
        // §7.17.4 : l'épinglage ne dépend d'aucun service en ligne ni d'aucun réglage —
        // App passe toujours le stock, et couper le GESTE (§7.17.5) ne retire pas le
        // bouton : l'entrée « Favoris… » du menu ouvre toujours la palette. Le test de
        // nullité ne sert donc qu'aux constructions sans stock (tests de fumée).
        PinButton.Visibility = _favorites is not null ? Visibility.Visible : Visibility.Collapsed;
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
        const ModifierKeys required = ModifierKeys.Control | ModifierKeys.Alt;
        if ((Keyboard.Modifiers & required) != required) return;   // molette nue = défilement
        e.Handled = true;

        if (IsBusy || _closing || _editing || _pendingProposal is not null)
        {
            if (_closing) return;
            if (!_powerRefusalLogged)
            {
                _powerRefusalLogged = true;
                _log.Info("§7.16 : réglage de puissance refusé — la bulle est occupée.");
            }
            ShowStatus(Loc.T("Note_Statut_OperationEnCours"));
            return;
        }

        // Reprise : un nouveau geste jette le reste du précédent (§7.16.4).
        var resume = unchecked(e.Timestamp - _wheelTimestamp) > 500;
        _wheelTimestamp = e.Timestamp;
        var (notches, remainder) = WheelNotch.Accumulate(_wheelRemainder, e.Delta, resume);
        _wheelRemainder = remainder;
        if (notches == 0) return;

        // Tous les crans d'un coup : une rafale donne UNE incrustation et UNE écriture.
        if (!_power.TryStep(notches, "bulle", out var rung)) return;   // butée : rien à dire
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
    /// <summary>§7.18.11 — pose (ou retire) la marque du prestataire dans le bandeau, À LA
    /// PLACE de la pastille d'état.</summary>
    private void ShowBrand(ProviderBrand? brand)
    {
        BrandMark.Brand = brand;
        BrandMark.Visibility = brand is null ? Visibility.Collapsed : Visibility.Visible;
        // Recette du 01/09/2026 : les deux côte à côte faisaient doublon. La pastille ne
        // revient que sans marque — là, elle est le seul signe d'état (§7.12.4).
        StatusDot.Visibility = brand is null ? Visibility.Visible : Visibility.Collapsed;
    }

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
            SetStatus(Loc.T("Note_Etape_DitesModification"), "Glass.State.Listening");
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
                    RestoreAfterAi(Loc.T("Note_Statut_AutreDictee"));
                    return;
                case DictationOutcomeKind.Cancelled:
                    RestoreAfterAi(null);   // Échap : l'utilisateur sait ce qu'il a fait
                    return;
                case DictationOutcomeKind.TimedOut:
                    RestoreAfterAi(Loc.T("Note_Statut_AucuneInstruction"));
                    return;
                default:
                    RestoreAfterAi(dictation.Error ?? Loc.T("Note_Statut_DicteeImpossible"));
                    return;
            }

            var instruction = dictation.Text ?? "";
            if (string.IsNullOrWhiteSpace(instruction))
            {
                RestoreAfterAi(Loc.T("Note_Statut_AucuneInstruction"));
                return;
            }

            // 2) Appel API. Le halo passe en cycle rapide : c'est le vocabulaire déjà
            //    établi pour « ça travaille » (§7.11.3), sur la roue des actions.
            SetStatus(Loc.T("Note_Etape_RetoucheEnCours"), "Glass.State.Processing");
            SetAura(GlassTheme.AuraAction, 0.9, 220);

            var result = await _ai.RewriteAsync(_text, instruction, cts.Token);
            if (_closing || cts.IsCancellationRequested) return;

            if (!result.IsOk)
            {
                RestoreAfterAi(result.Message ?? Loc.T("Note_Statut_RetoucheImpossible"));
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
            if (!_closing) RestoreAfterAi(Loc.T("Note_Statut_RetoucheImpossible"));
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
        SetStatus(Loc.T("Note_Bandeau_Retouche"), "Glass.State.Processing");
        // §7.18.11 : l'appel vient d'avoir lieu, la marque est donc celle de MAINTENANT —
        // c'est bien le « figée à l'appel » de la règle, pas une relecture tardive.
        ShowBrand(ProviderBrand.Of(_settings.Current));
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
        ShowStatus(Loc.T("Note_Statut_RetoucheAnnulee"));
        _log.Info("Retouche IA annulée — retour au texte dicté.");
        NotifyLayoutChanged();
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

    // ─── Boutons (§7.9.5) ────────────────────────────────────────────────────

    private async void OnInsertClick(object sender, RoutedEventArgs e)
    {
        // La bulle n'a jamais pris le focus : la fenêtre de premier plan est
        // toujours celle de l'utilisateur, curseur intact dans son champ (§7.9.3).
        var target = Win32.GetForegroundWindow();
        if (Win32.IsShellWindow(target))
        {
            await _injector.CopyToClipboardAsync(_text);
            ShowStatus(Loc.T("Note_Statut_AucuneCible"));
            return;
        }

        // §8.7 contrat 1 : la séquence (~200-400 ms, thread STA + §8.2) n'immobilise plus
        // le fil UI — c'est lui qui héberge la molette (§7.16), le double-Ctrl (§7.17) et
        // Échap (§7.8), et Windows retire SILENCIEUSEMENT un hook qui dépasse son délai.
        // Contrat 5 : politique de la dictée (§8.6), la bulle n'a jamais pris le focus et
        // la cible est bien celle de l'utilisateur.
        var report = await _injector.InjectAsync(_text, target,
            _settings.Current.Behavior.PreserveClipboard, ForegroundPolicy.Reactivate);
        if (report.Outcome == InjectionOutcome.Injected)
        {
            if (_settings.Current.Bubble.CloseAfterUse) Dismiss();
            else ShowStatus(Loc.T("Note_Statut_TexteInsere"));
            return;
        }
        ShowStatus(report.UserNotice ?? Loc.T("Note_Statut_InsertionImpossible"));
    }

    private async void OnCopyClick(object sender, RoutedEventArgs e)
    {
        // Copier n'est pas consommer : la bulle reste ouverte (§7.9.5).
        ShowStatus(await _injector.CopyToClipboardAsync(_text)
            ? Loc.T("Note_Statut_TexteCopie")
            : Loc.T("Note_Statut_PressePapiersInaccessible"));
    }

    /// <summary>§7.17.4 : épingler le texte COURANT de la bulle — donc la version
    /// retouchée si une retouche a eu lieu (§7.12), qui est celle qu'on voit et celle
    /// qu'insèrent les autres boutons. La bulle reste ouverte : épingler n'est pas
    /// consommer, pas plus que copier.</summary>
    private void OnPinClick(object sender, RoutedEventArgs e)
    {
        if (_favorites is null) return;
        ShowStatus(_favorites.Pin(_text) switch
        {
            PinOutcome.Pinned => Loc.T("Note_Statut_Epingle"),
            // §10.1 contrat 4 : épinglé pour cette session seulement — le fichier n'a pas
            // pu s'écrire. On ne promet pas un retour qui n'aura pas lieu.
            PinOutcome.PinnedNotSaved =>
                Loc.F("Favoris_Toast_EpingleSession_Format", _favorites.LastSave.Label),
            PinOutcome.AlreadyPinned => Loc.T("Favoris_Toast_DejaEpingle"),
            PinOutcome.Full => Loc.F("Favoris_Toast_Pleins_Format", FavoritesService.MaxEntries),
            _ => Loc.T("Note_Statut_RienAEpingler"),
        });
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
        // PLAN-25 §3.7 : les trois minuteries de la bulle s'auto-arrêtent en ≤ 1,1 s
        // (garde `_closing` au tick, one-shot) — une fenêtre fermée survivait donc jusqu'à
        // une seconde dans la file du Dispatcher. Les couper ici ferme le sujet : après
        // OnClosed, plus aucune minuterie de cette bulle n'est armée.
        StopStageClock();
        _restTimer?.Stop();
        _actionsTimer?.Stop();
        base.OnClosed(e);
    }
}
