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
    /// <summary>Au-delà, le texte affiché est tronqué ; l'intégralité reste en
    /// info-bulle et dans le presse-papiers / l'injection (§7.9.3).</summary>
    private const int DisplayMaxChars = 150;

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
    private readonly DispatcherTimer _statusTimer;

    /// <summary>Texte COURANT de la bulle — c'est lui qu'insèrent, copient et déposent
    /// les trois chemins de sortie. Muté par la retouche IA (§7.12), d'où l'abandon du
    /// readonly : trois endroits le lisaient directement, ils doivent tous voir la
    /// version affichée, jamais l'originale.</summary>
    private string _text;

    /// <summary>Texte dicté d'origine, conservé pour « Annuler la retouche ». Une seule
    /// étape de retour : retoucher une bulle déjà retouchée écrase la version
    /// intermédiaire — une pile d'annulation serait de la sur-ingénierie ici.</summary>
    private readonly string _originalText;

    private Point _dragOrigin;
    private bool _dragArmed;
    private bool _closing;
    private bool _rewritten;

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

    public NoteBubbleWindow(Logger log, SettingsService settings, TextInjector injector,
        DictationBroker? broker, AiRewriteService? ai, ActionService? actions,
        string text, double audioSeconds = 0)
    {
        InitializeComponent();
        _log = log;
        _settings = settings;
        _injector = injector;
        _broker = broker;
        _ai = ai;
        _actions = actions;
        _text = text;
        _originalText = text;

        SetText(text);
        RefreshAiButton();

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
        var p = GlassTheme.AuraNote;
        Aura.SetPalette(p.Colors);
        Aura.Speed = p.Speed;
        Aura.Glow(energy, milliseconds);
        Root.SetAura(p.Primary, p.Secondary, energy, p.Speed, milliseconds);
    }

    /// <summary>Le survol réveille l'énergie : la bulle indique qu'elle répond,
    /// même quand elle n'est plus la plus récente.</summary>
    private void OnSurfaceEnter(object sender, MouseEventArgs e) => SetAura(0.78, 320);

    private void OnSurfaceLeave(object sender, MouseEventArgs e)
        => SetAura(IsNewest ? RestingAura : 0.16, 620);

    /// <summary>Positionné par le gestionnaire : la dernière bulle créée respire.</summary>
    public bool IsNewest { get; set; } = true;

    /// <summary>Fermeture. Idempotente : plusieurs gestes peuvent la déclencher.</summary>
    public void Dismiss()
    {
        if (_closing) return;
        _closing = true;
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

    private void SetAura(GlassTheme.AuraPalette p, double energy, double milliseconds)
    {
        Aura.SetPalette(p.Colors);
        Aura.Speed = p.Speed;
        Aura.Glow(energy, milliseconds);
        Root.SetAura(p.Primary, p.Secondary, energy, p.Speed, milliseconds);
    }

    /// <summary>Bandeau de statut : pastille + étiquette. C'est le seul endroit qui dit
    /// à l'utilisateur qu'un texte a quitté sa machine (§7.12.1).</summary>
    private void SetStatus(string label, string colorKey)
    {
        StatusText.Text = label;
        if (TryFindResource(colorKey) is Brush brush) StatusDot.Fill = brush;
    }

    /// <summary>Pendant une opération, tout ce qui consommerait ou modifierait le texte
    /// est verrouillé. « Fermer » reste actif : l'utilisateur doit toujours pouvoir
    /// se débarrasser d'une bulle, y compris pour abandonner la retouche.</summary>
    private void SetBusy(bool busy)
    {
        IsBusy = busy;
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
            // 1) Dictée de l'instruction. Le badge s'affiche comme pour une dictée
            //    normale ; le bandeau lève l'ambiguïté (ce texte ne sera pas inséré).
            SetStatus("DITES LA MODIFICATION…", "Glass.State.Listening");
            SetAura(GlassTheme.AuraListening, 0.85, 260);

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
            //    établi pour « ça travaille » (§7.11.3).
            SetStatus("RETOUCHE EN COURS…", "Glass.State.Processing");
            SetAura(GlassTheme.AuraThinking, 0.9, 220);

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
        SetStatus("TRANSCRIPTION PRÊTE", "Glass.State.Success");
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
            SetAura(GlassTheme.AuraListening, 0.85, 260);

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
            SetAura(GlassTheme.AuraThinking, 0.9, 220);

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
        SetAura(GlassTheme.AuraListening, 0.9, 240);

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
            SetAura(GlassTheme.AuraThinking, 0.95, 220);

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
        SetStage(_rewritten ? "RETOUCHÉ PAR IA" : "TRANSCRIPTION PRÊTE",
                 _rewritten ? "Glass.State.Processing" : "Glass.State.Success", null);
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

        SetStage(_rewritten ? "RETOUCHÉ PAR IA" : "TRANSCRIPTION PRÊTE",
                 _rewritten ? "Glass.State.Processing" : "Glass.State.Success", null);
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

    private void OnGripMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        Root.Illuminate(e.GetPosition(Root));   // règle 2.6
        IsDetached = true;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // bouton relâché pendant l'appel
        }
        ReseatBackdrop();
    }

    /// <summary>Le décor a changé sous la bulle : on l'efface une image, on
    /// rééchantillonne, on la rematérialise (§7.10.8).</summary>
    private void ReseatBackdrop()
    {
        if (_closing || !GlassEnvironment.AllowMaterial || !IsVisible) return;

        BeginAnimation(OpacityProperty, null);
        Opacity = 0;

        var settle = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(60) };
        settle.Tick += (_, _) =>
        {
            settle.Stop();
            if (_closing) return;
            Root.RefreshBackdrop();
            BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)));
            Root.Materialize(320);
        };
        settle.Start();
    }

    // ─── Glisser-déposer du texte (§7.9.4) ───────────────────────────────────

    private void OnTextMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        _dragOrigin = e.GetPosition(this);
        _dragArmed = true;
    }

    private void OnTextMouseUp(object sender, MouseButtonEventArgs e) => _dragArmed = false;

    private void OnTextMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragArmed) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _dragArmed = false;
            return;
        }

        // Seuil système : un simple clic ne doit pas démarrer un glisser (§7.9.4).
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _dragOrigin.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(p.Y - _dragOrigin.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        _dragArmed = false;

        // UnicodeText ET Text : les applications anciennes ne demandent que Text.
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, _text);
        data.SetData(DataFormats.Text, _text);

        DragDropEffects effect;
        try
        {
            effect = DragDrop.DoDragDrop(NoteText, data, DragDropEffects.Copy);
        }
        catch (Exception ex)
        {
            _log.Warn($"Glisser-déposer impossible : {ex.Message}");
            return;
        }

        if (effect == DragDropEffects.Copy)
        {
            _log.Info($"Bulle déposée par glisser-déposer ({_text.Length} caractères).");
            if (_settings.Current.Bubble.CloseAfterUse) Dismiss();
        }
        else
        {
            // §7.9.4 : le dépôt de texte n'est pas universel — la bulle reste,
            // « Insérer » est le chemin qui fonctionne partout.
            ShowStatus("Dépôt refusé par l'application — essayez « Insérer ».");
        }
    }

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
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void HideToast()
    {
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) =>
        {
            if (Toast.Opacity < 0.05) Toast.Visibility = Visibility.Collapsed;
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
