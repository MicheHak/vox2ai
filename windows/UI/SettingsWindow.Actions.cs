// UI/SettingsWindow.Actions.cs — onglet « Actions » des paramètres (§7.14, §9.9, lot 19) :
// sélection des connecteurs MCP vus par Claude Code et droits par outil. Découpe mécanique
// par région « ─── » extraite de SettingsWindow.xaml.cs (lot K, audit du 29/07/2026,
// §2-O4) — déplacement pur, aucun changement de comportement. SetWindowActivatable et les
// invariants WS_EX_NOACTIVATE/Focusable (§7.9.3) ne sont pas dans cette région.
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

public partial class SettingsWindow
{
    // ─── Actions (§7.14, §9.9, lot 19) ───────────────────────────────────────

    /// <summary>Serveurs vus par Claude Code au dernier rafraîchissement (§7.14.3).
    /// Ce registre n'est PAS le nôtre : il n'est ni persisté, ni modifiable ici.</summary>
    private IReadOnlyList<McpServerStatus> _agentServers = Array.Empty<McpServerStatus>();

    /// <summary>Nom du connecteur en cours d'édition, ou null. Un nom plutôt qu'un index :
    /// la liste vient d'un processus externe et peut changer d'ordre entre deux
    /// rafraîchissements.</summary>
    private string? _selectedServer;

    private bool _busyWithAgent;

    private McpServerStatus? SelectedStatus =>
        _selectedServer is null ? null
            : _agentServers.FirstOrDefault(s => s.Name == _selectedServer);

    /// <summary>Les droits enregistrés pour le connecteur sélectionné, créés à la
    /// demande — un connecteur qu'on n'a jamais touché n'encombre pas settings.json.</summary>
    private McpServerPermissions? SelectedPermissions(bool create = false)
    {
        if (_selectedServer is null) return null;
        var existing = _settings.Current.Actions.Find(_selectedServer);
        if (existing is not null || !create) return existing;
        var added = new McpServerPermissions { Name = _selectedServer };
        _settings.Current.Actions.Servers.Add(added);
        return added;
    }

    private void RefreshActionsUi()
    {
        var actions = _settings.Current.Actions;
        bool bubbles = _settings.Current.Bubble.Enabled;
        bool installed = _actions.Agent.IsInstalled;
        // §7.14.1, révision AST-02 : seule la LECTURE rend la fonctionnalité utile — un droit
        // d'écriture n'ouvre plus aucun parcours (§7.14.5).
        bool anyTool = ActionService.HasUsableTools(actions.Servers);

        var (agentText, agentTip) = AgentStatusLabel(_actions.Agent.Executable);
        AgentStatusText.Text = agentText;
        AgentStatusText.ToolTip = agentTip;

        // §0 du plan, défaut appliqué : la confirmation d'une action n'a AUCUNE autre
        // surface possible qu'une bulle — une fenêtre WS_EX_NOACTIVATE ne prend jamais
        // le focus clavier (§7.9.3). Sans bulles, pas d'actions.
        //
        // L'interrupteur est GRISÉ tant qu'il ne peut rien produire, plutôt que
        // cliquable-puis-refusé (Annexe D 81) : la raison vit dans SA légende, toujours
        // visible, et non dans un panneau qui pourrait être replié.
        bool usable = bubbles && installed && anyTool;
        ActionsEnabledBox.IsEnabled = usable;
        ActionsEnabledHint.Text = !bubbles
            ? Loc.T("Param_Actions_Etat_BullesRequises")
            : !installed
                ? Loc.T("Param_Actions_Etat_ClaudeRequis")
                : !anyTool
                    ? Loc.T("Param_Actions_Etat_AucunOutilAutorise")
                    : !actions.Enabled
                        ? Loc.T("Param_Actions_Etat_Desactive")
                        : Loc.T("Param_Actions_Etat_Actif");

        RefreshServerSelector();
        RefreshServerEditor();
    }

    private void RefreshServerSelector()
    {
        ServerSelector.Children.Clear();
        bool any = _agentServers.Count > 0;
        ServerTrack.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        NoServerHint.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        NoServerHint.Text = _actions.Agent.IsInstalled
            ? Loc.T("Param_Actions_Connecteurs_Aucun")
            : Loc.T("Param_Actions_Connecteurs_ClaudeAbsent");

        foreach (var server in _agentServers)
        {
            string name = server.Name;
            string? hint = ServerHint(server);
            var segment = new RadioButton
            {
                Style = (Style)FindResource("Glass.Segment"),
                // §7.14.3 : l'état est rendu TEL QUEL, jamais masqué — un connecteur
                // inutilisable doit se voir. Abrégé ici (« Gmail · à authentifier ») et
                // développé dans la carte : six libellés complets ne tiennent pas, et
                // « claude.ai » répété quatre fois n'apprend rien.
                Content = SegmentLabel(server),
                ToolTip = hint is null ? name : $"{name} — {hint}",
                GroupName = "McpServers",
                IsChecked = name == _selectedServer,
            };
            segment.Checked += (_, _) =>
            {
                if (_selectedServer == name) return;
                _selectedServer = name;
                RefreshServerEditor();
            };
            ServerSelector.Children.Add(segment);
        }
    }

    /// <summary>§7.14.3, Annexe D 208 : le libellé d'une pastille. Le `Content` texte d'un
    /// `RadioButton` passe par une touche d'accès : WPF y efface le premier « _ »
    /// (« MCP_DOCKER » s'affichait et s'annonçait « MCPDOCKER »). Ils sont donc doublés,
    /// comme dans le menu de l'icône.</summary>
    internal static string SegmentLabel(McpServerStatus server)
        => (server.IsUsable ? ShortServerName(server.Name)
                            : $"{ShortServerName(server.Name)} · {ShortState(server)}").Replace("_", "__");

    /// <summary>« claude.ai Linear » → « Linear ». Le préfixe est le même pour tous les
    /// connecteurs de compte : répété quatre fois, il n'apprend rien et fait déborder la
    /// barre. Le nom complet reste en info-bulle et dans la carte.</summary>
    private static string ShortServerName(string name)
        => name.StartsWith("claude.ai ", StringComparison.OrdinalIgnoreCase)
            ? name["claude.ai ".Length..]
            : name;

    /// <summary>§18, Annexe D 206 : l'abrégé se choisit sur l'ÉTAT, plus sur un libellé
    /// français — sous une interface anglaise, aucun des trois ne correspondait.</summary>
    private static string ShortState(McpServerStatus server) => server.State switch
    {
        McpServerState.NeedsAuthentication => Loc.T("Param_Actions_EtatServeur_AAuthentifier"),
        McpServerState.PendingApproval => Loc.T("Param_Actions_EtatServeur_AApprouver"),
        McpServerState.Failed => Loc.T("Param_Actions_EtatServeur_HorsService"),
        _ => StateLabel(server).ToLowerInvariant(),
    };

    /// <summary>L'état en toutes lettres ; un état inconnu reste celui qu'écrit le CLI.</summary>
    private static string StateLabel(McpServerStatus server)
        => server.StateKey is { } key ? Loc.T(key) : server.RawState;

    private static string? ServerHint(McpServerStatus server)
        => server.HintKey is { } key ? Loc.F(key, server.Name) : null;

    private void RefreshServerEditor()
    {
        var status = SelectedStatus;
        if (status is null)
        {
            ServerEditor.Visibility = Visibility.Collapsed;
            return;
        }

        ServerEditor.Visibility = Visibility.Visible;
        ServerTitle.Text = status.Name;
        var hint = ServerHint(status);
        ServerStateText.Text = hint is null
            ? Loc.F("Param_Actions_Serveur_Etat", StateLabel(status))
            : Loc.F("Param_Actions_Serveur_EtatIndice", StateLabel(status), hint);

        var permissions = SelectedPermissions();
        int known = permissions?.KnownTools.Count ?? 0;

        // Un connecteur inutilisable n'a pas de bouton grisé : il a une CONSIGNE. Un
        // bouton mort au milieu d'une carte se lit comme une panne de l'application
        // (Annexe D 81), alors que la manœuvre est ailleurs, dans Claude Code.
        DiscoverToolsButton.Visibility = status.IsUsable ? Visibility.Visible : Visibility.Collapsed;
        DiscoverToolsButton.IsEnabled = status.IsUsable && !_busyWithAgent;
        DiscoverToolsButton.Content = known > 0 ? Loc.T("Param_Actions_Bouton_Redecouvrir") : Loc.T("Param_Actions_Bouton_Decouvrir");
        ClearToolsButton.IsEnabled = known > 0 && !_busyWithAgent;
        ClearToolsButton.Visibility = known > 0 ? Visibility.Visible : Visibility.Collapsed;

        RefreshToolList();
    }

    private void RefreshToolList()
    {
        ToolList.Children.Clear();
        var permissions = SelectedPermissions();
        var status = SelectedStatus;

        if (permissions is null || permissions.KnownTools.Count == 0)
        {
            ToolList.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Glass.Caption"),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 620,
                HorizontalAlignment = HorizontalAlignment.Left,
                Text = status?.IsUsable == true
                    ? Loc.T("Param_Actions_Outils_AucunConnu")
                    : Loc.T("Param_Actions_Outils_Inutilisable"),
            });
            return;
        }

        foreach (var tool in permissions.KnownTools)
            ToolList.Children.Add(BuildToolRow(permissions, tool));
    }

    private Grid BuildToolRow(McpServerPermissions server, McpKnownTool tool)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        labels.Children.Add(new TextBlock
        {
            Text = ActionService.ShortName(tool.Name),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        if (tool.Description.Length > 0)
        {
            labels.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Glass.Caption"),
                Text = tool.Description,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0),
            });
        }
        Grid.SetColumn(labels, 0);
        row.Children.Add(labels);

        var track = new Glass.SquircleBorder { Style = (Style)FindResource("Glass.SegmentTrack") };
        var segments = new StackPanel { Orientation = Orientation.Horizontal };
        string group = "McpTool_" + tool.Name;
        foreach (var (label, mode) in new[] { (Loc.T("Param_Actions_Mode_Aucun"), 0), (Loc.T("Param_Actions_Mode_Lecture"), 1), (Loc.T("Param_Actions_Mode_Ecriture"), 2) })
        {
            bool selected = mode switch
            {
                1 => server.ReadTools.Contains(tool.Name),
                2 => server.WriteTools.Contains(tool.Name),
                _ => !server.ReadTools.Contains(tool.Name) && !server.WriteTools.Contains(tool.Name),
            };
            var segment = new RadioButton
            {
                Style = (Style)FindResource("Glass.Segment"),
                Content = label,
                GroupName = group,
                IsChecked = selected,
                // §7.14.5, RÉVISION AST-02 : l'écriture est INDISPONIBLE. Le cran reste
                // visible — un droit déjà accordé doit pouvoir être RETIRÉ, et le masquer
                // ferait croire qu'il n'a jamais existé —, mais on ne peut plus l'accorder.
                IsEnabled = mode != 2 || selected,
                ToolTip = mode == 2
                    ? Loc.T("Param_Actions_Mode_EcritureIndispo")
                    : null,
            };
            // §9.7, correction n° 72 : un contrôle sans nom UIA est invisible pour
            // l'accessibilité — ici le libellé seul (« Lecture ») ne dirait pas de
            // quel outil il s'agit. Le format vit au catalogue : « : » espacé est une
            // typographie française (§18, Annexe D 206).
            System.Windows.Automation.AutomationProperties.SetName(
                segment, Loc.F("A11y_Settings_ToolMode_Format", ActionService.ShortName(tool.Name), label));
            int captured = mode;
            segment.Checked += (_, _) => SetToolMode(server, tool.Name, captured);
            segments.Children.Add(segment);
        }
        track.Child = segments;
        Grid.SetColumn(track, 1);
        row.Children.Add(track);
        return row;
    }

    private void SetToolMode(McpServerPermissions server, string toolName, int mode)
    {
        if (_initializing) return;

        bool wasRead = server.ReadTools.Contains(toolName);
        bool wasWrite = server.WriteTools.Contains(toolName);
        int current = wasWrite ? 2 : wasRead ? 1 : 0;
        // Annexe D 82 : un changement d'état qui n'en est pas un ne sauvegarde pas.
        if (current == mode) return;

        server.ReadTools.Remove(toolName);
        server.WriteTools.Remove(toolName);
        if (mode == 1) server.ReadTools.Add(toolName);
        else if (mode == 2) server.WriteTools.Add(toolName);

        // Autoriser un outil peut rendre la fonctionnalité activable (ou la retirer) :
        // la légende de l'interrupteur doit suivre.
        Save();
        RefreshActionsUi();
    }

    private void OnActionsEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool enabled = ActionsEnabledBox.IsChecked == true;
        if (_settings.Current.Actions.Enabled == enabled) return;

        _settings.Current.Actions.Enabled = enabled;
        _log.Info(enabled ? "Actions activées." : "Actions désactivées.");
        Save();
        RefreshActionsUi();
    }

    /// <summary>§7.14.3 — restitue `claude mcp list`. Aucun modèle n'est appelé : c'est
    /// une sous-commande locale, et elle est donc gratuite.</summary>
    private async void OnRefreshServersClick(object sender, RoutedEventArgs e)
        => await RefreshServersAsync(announce: true);

    private async Task RefreshServersAsync(bool announce)
    {
        if (_busyWithAgent) return;
        _actions.Agent.Rescan();

        if (!_actions.Agent.IsInstalled)
        {
            _agentServers = Array.Empty<McpServerStatus>();
            _selectedServer = null;
            if (announce) ActionsStatus.Text = Loc.T("Param_Actions_Statut_ClaudeIntrouvable");
            RefreshActionsUi();
            return;
        }

        _busyWithAgent = true;
        RefreshServerEditor();
        RefreshServersButton.IsEnabled = false;
        bool failed = false;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            // Les connecteurs UTILISABLES d'abord (tri stable : l'ordre de Claude Code
            // est conservé à l'intérieur de chaque groupe). Sans cela, la sélection par
            // défaut et le regard tombent sur un serveur à authentifier, et l'onglet
            // paraît mort alors que trois connecteurs marchent — constaté au test.
            _agentServers = (await _actions.Agent.ListServersAsync(cts.Token))
                .OrderByDescending(s => s.IsUsable)
                .ToList();
        }
        catch (Exception ex)
        {
            _log.Error("Actions : échec de la liste des connecteurs", ex);
            _agentServers = Array.Empty<McpServerStatus>();
            failed = true;
        }
        finally
        {
            _busyWithAgent = false;
            RefreshServersButton.IsEnabled = true;
        }

        // Un connecteur retiré dans Claude Code ne doit pas rester sélectionné.
        if (_selectedServer is not null && _agentServers.All(s => s.Name != _selectedServer))
            _selectedServer = null;
        _selectedServer ??= _agentServers.FirstOrDefault(s => s.IsUsable)?.Name
                            ?? (_agentServers.Count > 0 ? _agentServers[0] : null)?.Name;   // CA1826 : indexeur, pas FirstOrDefault()

        if (announce)
            ActionsStatus.Text = ServersStatusMessage(
                failed, _agentServers.Count, _agentServers.Count(s => s.IsUsable));
        RefreshActionsUi();
    }

    /// <summary>§9.9 (constat C-4) — le chemin résolu vit dans l'info-bulle ; la version
    /// n'est pas collectée (elle coûterait un processus à chaque ouverture).</summary>
    internal static (string Text, string? ToolTip) AgentStatusLabel(string? executable)
        => executable is null
            ? (Loc.T("Param_Actions_ClaudeIntrouvable"), null)
            : (Loc.T("Param_Actions_ClaudeDetecte"), Loc.F("Param_Actions_ClaudeChemin", executable));

    /// <summary>§9.9 (constat C-7b) — une panne de `claude mcp list` ne se lit pas comme
    /// une liste vide.</summary>
    internal static string ServersStatusMessage(bool failed, int count, int usable)
        => failed ? Loc.T("Param_Actions_Statut_InterrogationImpossible")
            : count == 0 ? Loc.T("Param_Actions_Statut_AucunConnecteurConfigure")
            : Loc.F("Param_Actions_Statut_Connecteurs", count, usable);

    /// <summary>
    /// §7.14.3 — les outils d'un connecteur ne sont énumérables ni par `claude mcp list`
    /// ni par l'événement `init` : ils sont chargés à la demande. Cet appel les fait
    /// énumérer par le modèle, avec pour seul outil autorisé le chargeur de schémas —
    /// donc sans effet de bord possible.
    /// </summary>
    private async void OnDiscoverToolsClick(object sender, RoutedEventArgs e)
    {
        var status = SelectedStatus;
        if (status is null || _busyWithAgent) return;

        _busyWithAgent = true;
        DiscoverToolsButton.IsEnabled = false;
        ClearToolsButton.IsEnabled = false;
        ActionsStatus.Text = Loc.F("Param_Actions_Statut_Decouverte", status.Name);
        try
        {
            using var cts = new CancellationTokenSource(
                TimeSpan.FromSeconds(_settings.Current.Actions.TimeoutSeconds + 20));
            var (result, tools, message) = await _actions.DiscoverToolsAsync(status.Name, cts.Token);

            if (result != AgentStatus.Ok)
            {
                ActionsStatus.Text = message ?? Loc.T("Param_Actions_Statut_DecouverteImpossible");
                return;
            }

            var permissions = SelectedPermissions(create: true)!;
            // Les droits déjà accordés survivent à une redécouverte ; ceux qui portent
            // sur un outil disparu sont retirés, sinon ils autoriseraient un nom que le
            // service n'expose plus.
            var names = tools.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
            permissions.KnownTools = tools;
            permissions.ReadTools.RemoveAll(t => !names.Contains(t));
            permissions.WriteTools.RemoveAll(t => !names.Contains(t));

            ActionsStatus.Text = tools.Count == 0
                ? Loc.F("Param_Actions_Statut_AucunOutilVisible", status.Name)
                : Loc.F("Param_Actions_Statut_OutilsTrouves", tools.Count);
            Save();
        }
        catch (Exception ex)
        {
            _log.Error("Actions : échec de la découverte des outils", ex);
            ActionsStatus.Text = Loc.T("Param_Actions_Statut_DecouverteImpossibleJournal");
        }
        finally
        {
            _busyWithAgent = false;
            RefreshActionsUi();
        }
    }

    private void OnClearToolsClick(object sender, RoutedEventArgs e)
    {
        var permissions = SelectedPermissions();
        if (permissions is null) return;

        _settings.Current.Actions.Servers.Remove(permissions);
        // Retirer le dernier outil autorisé peut rendre la fonctionnalité inopérante :
        // Sanitize ne le fait pas à notre place tant que la fenêtre est ouverte.
        if (!ActionService.HasUsableTools(_settings.Current.Actions.Servers))
            _settings.Current.Actions.Enabled = false;
        ActionsStatus.Text = Loc.F("Param_Actions_Statut_DroitsRetires", permissions.Name);
        Save();
        ActionsEnabledBox.IsChecked = _settings.Current.Actions.Enabled;
        RefreshActionsUi();
    }

}
