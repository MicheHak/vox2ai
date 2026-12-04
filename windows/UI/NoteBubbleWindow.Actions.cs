// UI/NoteBubbleWindow.Actions.cs — actions IA sur la bulle (§7.14.5, lot 19).
// Découpe mécanique par région « ─── » extraite de NoteBubbleWindow.xaml.cs
// (lot K, audit du 29/07/2026, §2-O4) — déplacement pur, aucun changement de comportement.
// Les champs propres aux actions (_pendingProposal, _actionSessionId) voyagent avec la région ;
// commentaires Annexe D 98/100/103 embarqués.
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
            SetStatus(Loc.T("Note_Etape_DitesAction"), "Glass.State.Listening");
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
                    RestoreAfterAi(Loc.T("Note_Statut_AutreDictee"));
                    return;
                case DictationOutcomeKind.Cancelled:
                    RestoreAfterAi(null);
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

            SetWorkingStage(Loc.T("Note_Etape_Preparation"), "Glass.State.Processing",
                            Loc.T("Note_Activite_Preparation"));
            SetAura(GlassTheme.AuraAction, 0.9, 220);

            // Session imposée par nous (§7.14.5) : la corrélation avec l'appel 2 reste
            // sûre même si l'appel 1 échoue tard.
            var sessionId = Guid.NewGuid().ToString();
            var proposal = await _actions.ProposeAsync(instruction, _text, sessionId, cts.Token);
            if (_closing || cts.IsCancellationRequested) return;

            if (!proposal.IsOk)
            {
                RestoreAfterAi(proposal.Message ?? Loc.T("Note_Statut_ActionImpossible"));
                return;
            }

            if (proposal.Proposal!.NeedsConfirmation)
                ShowProposal(proposal.Proposal, sessionId);
            else
                ApplyActionResult(proposal.Proposal.Summary, Loc.T("Note_Bandeau_Reponse"), proposal.Message);
        }
        catch (Exception ex)
        {
            _log.Error("Action : échec inattendu de la préparation", ex);
            if (!_closing) RestoreAfterAi(Loc.T("Note_Statut_ActionImpossible"));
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
        var lines = new List<string> { Loc.T("Note_Action_AConfirmer"), proposal.Summary };
        if (proposal.Target is { Length: > 0 } target) lines.Add($"→ {target}");
        if (proposal.DescribeArguments() is { Length: > 0 } arguments)
            lines.Add($"\n{arguments}");
        SetText(string.Join('\n', lines));

        SetStage(Loc.F("Note_Etape_Confirmer_Format", ActionService.ShortName(proposal.Tool!)),
                 "Glass.State.Listening", Loc.T("Note_Activite_Confirmation"));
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
            SetWorkingStage(Loc.T("Note_Etape_Execution"), "Glass.State.Processing",
                                Loc.T("Note_Activite_Execution"));
            SetAura(GlassTheme.AuraAction, 0.95, 220);

            var result = await _actions.ExecuteAsync(proposal, sessionId, cts.Token);
            if (_closing || cts.IsCancellationRequested) return;

            // §7.14.9 — l'agent a répondu, mais l'opération n'a PAS eu lieu : l'outil a
            // rendu une erreur, ou n'a jamais été appelé. Ce cas affichait « ACTION
            // EXÉCUTÉE » sur un ticket qui n'existait pas (Annexe D 103). Le compte rendu
            // du modèle explique l'échec : il est utile, on le garde — mais sous un
            // bandeau qui dit la vérité, et sans proposer de refaire le même appel à
            // l'identique, qui échouerait pareil.
            //
            // §7.14.9, révision AST-06 : troisième cas, l'issue INDÉTERMINÉE — l'outil a
            // bien été appelé, mais son résultat n'a jamais été lu. Ni « exécutée » ni
            // « non exécutée » : les deux seraient une affirmation sans signal. Même
            // traitement que l'échec (compte rendu gardé, proposition close), libellé
            // distinct — et surtout pas de reprise, l'effet a pu avoir lieu.
            if (result.Status is AgentStatus.ToolFailed or AgentStatus.ToolUnknown)
            {
                EndProposal();
                ApplyActionResult(result.Text,
                                  result.Status == AgentStatus.ToolFailed
                                      ? Loc.T("Note_Bandeau_NonExecutee")
                                      : Loc.T("Note_Bandeau_Indeterminee"),
                                  result.Message, GlassTheme.AuraError);
                return;
            }

            // §7.14.9, contrat 5 — `ClosesProposal`, jamais `IsOk` : c'est le CONTRAT qui
            // dit si l'issue est tranchée. Sur `IsOk` seul, un run que le CLI a terminé en
            // erreur APRÈS un appel d'outil réussi retombait ici et réoffrait « Exécuter »
            // sur un effet déjà produit chez le tiers (retouche d'examen, AST-06).
            if (!result.ClosesProposal)
            {
                // L'échec ramène à la proposition, pas au texte d'origine : l'utilisateur
                // peut réessayer sans redicter — rien n'a eu lieu.
                RestoreAfterAi(result.Message ?? Loc.T("Note_Statut_ExecutionImpossible"));
                return;
            }

            EndProposal();
            ApplyActionResult(result.Text, Loc.T("Note_Bandeau_Executee"), result.Message);
        }
        catch (Exception ex)
        {
            _log.Error("Action : échec inattendu de l'exécution", ex);
            if (!_closing) RestoreAfterAi(Loc.T("Note_Statut_ExecutionImpossible"));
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
        ShowStatus(Loc.T("Note_Statut_ActionAbandonnee"));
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
        bool failure = palette is not null;
        if (text.Length > 0) SetText(text);
        SetStage(label, failure ? "Glass.State.Error" : "Glass.State.Processing", null);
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
            SetStage(Loc.F("Note_Etape_Confirmer_Format", ActionService.ShortName(_pendingProposal.Tool!)),
                     "Glass.State.Listening", Loc.T("Note_Activite_Confirmation"));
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

}
