// UI/SettingsWindow.Ai.cs — onglet « IA » des paramètres (§9.8) : retouche IA + clé,
// puissance de l'IA (§7.16), correction automatique (§7.15) et retouche de la sélection
// (§7.13). Découpe mécanique par régions « ─── » extraite de SettingsWindow.xaml.cs
// (lot K, audit du 29/07/2026, §2-O4) — déplacement pur, aucun changement de comportement.
// Constructeur, LoadValues() et Save() restent dans le fichier principal ; le champ propre
// à ces régions (_aiKeyEditing) voyage avec elles.
using System.Globalization;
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
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

public partial class SettingsWindow
{
    // ─── Retouche IA (§9.8, lot 17) ──────────────────────────────────────────

    /// <summary>Vrai quand l'utilisateur est en train de saisir une nouvelle clé.
    /// Hors de ce mode, le champ montre un masque en lecture seule : on ne réaffiche
    /// jamais une clé enregistrée en clair (§10.4).</summary>
    private bool _aiKeyEditing;

    private void RefreshAiKeyUi()
    {
        bool hasKey = _credentials.HasKey();

        if (hasKey && !_aiKeyEditing)
        {
            var key = _credentials.Load();
            AiKeyBox.IsReadOnly = true;
            AiKeyBox.Text = key is null ? "" : CredentialStore.Mask(key);
            AiKeyActionButton.Content = "Modifier";
            AiClearKeyButton.IsEnabled = true;
            if (key is null)
            {
                // Fichier présent mais indéchiffrable : profil Windows différent, ou
                // credentials.dat restauré depuis une autre machine. Le dire, sinon
                // l'utilisateur voit « clé enregistrée » et des échecs inexpliqués.
                AiKeyStatus.Text = "La clé enregistrée n'est pas lisible sous cette session Windows — saisissez-la de nouveau.";
            }
        }
        else
        {
            AiKeyBox.IsReadOnly = false;
            if (!_aiKeyEditing) AiKeyBox.Text = "";
            AiKeyActionButton.Content = "Enregistrer";
            AiClearKeyButton.IsEnabled = hasKey;
        }

        AiTestButton.IsEnabled = hasKey || _aiKeyEditing;
    }

    private void OnAiEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool enabled = AiEnabledBox.IsChecked == true;

        // §7.12.1 (audit du 29/07/2026, S4) : cocher l'interrupteur ouvre un dialogue de
        // consentement, sur le modèle EXACT du §7.15.4. Sans lui, le réglage au clic était
        // MOINS protégé que la correction automatique — et `ai.consentGiven` restait un
        // champ mort. Le dialogue dit trois choses : ce qui sort (le texte de la bulle ou
        // la sélection + l'instruction dictée), quand (à chaque clic, jamais
        // automatiquement), et que c'est facturé sur la clé de l'utilisateur.
        if (enabled && !_settings.Current.Ai.ConsentGiven)
        {
            bool accepte = MessageBox.Show(
                "Activer la retouche IA ?\n\n" +
                "Une fois la retouche activée, quand vous cliquerez le bouton IA d'une bulle " +
                "(ou lancerez une retouche de la sélection), le texte concerné et " +
                "l'instruction que vous dictez seront envoyés à Anthropic pour être " +
                "retouchés. Rien ne part automatiquement : il faut cliquer, à chaque fois.\n\n" +
                "La transcription elle-même reste entièrement sur cette machine : c'est le " +
                "texte déjà transcrit qui est relu. Les appels sont facturés sur votre clé API.",
                "VoxLocal — retouche IA",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

            if (!accepte)
            {
                // Annexe D 82 : une bascule refusée n'est PAS un changement d'état —
                // ni sauvegarde, ni ligne de journal. Le drapeau évite que le retour à
                // « décoché » ne rappelle ce gestionnaire.
                _initializing = true;
                AiEnabledBox.IsChecked = false;
                _initializing = false;
                RefreshSelectionRewriteUi();
                RefreshAutoCorrectUi();
                return;
            }
            _settings.Current.Ai.ConsentGiven = true;
        }

        _settings.Current.Ai.Enabled = enabled;
        Save();
        _log.Info($"Retouche IA {(enabled ? "activée" : "désactivée")}.");

        if (enabled && !_credentials.HasKey())
            AiKeyStatus.Text = "Renseignez une clé API pour que le bouton IA apparaisse dans les bulles.";

        RefreshSelectionRewriteUi();   // §7.13 : la légende dépend de l'IA et de la clé
        RefreshAutoCorrectUi();        // §7.15 : idem — même service, même clé
    }

    // ─── §7.16 : puissance de l'IA ──────────────────────────────────────────

    /// <summary>Reflète le cran courant. La PAIRE réelle est nommée dans l'info-bulle et
    /// non le libellé du cran : un settings.json bricolé peut porter une combinaison hors
    /// échelle (opus + effort faible), légitime et servie telle quelle, dont le pas-à-pas
    /// ne montre alors que le cran le plus PROCHE. Mentir sur ce point serait pire que
    /// d'afficher une approximation.</summary>
    private void RefreshAiPowerUi()
    {
        var ai = _settings.Current.Ai;
        var niveau = AiPower.LevelOf(ai.Model, ai.Effort);
        var rung = AiPower.Rung(niveau);
        AiPowerMeter.Level = niveau;
        AiPowerValue.Text = $"{niveau}/{AiPower.MaxLevel}";
        AiPowerLabel.Text = $"{rung.ShortLabel} — {rung.Label}";
        AiPowerMeter.ToolTip = $"Puissance de l'IA : {niveau}/{AiPower.MaxLevel} — "
                             + $"{ai.Model}, effort {AiPower.EffortFor(ai.Model, ai.Effort) ?? "aucun"}. "
                             + "Ctrl + Alt + molette pour changer.";
        PowerWheelBox.IsChecked = ai.PowerWheelGlobal;
    }

    /// <summary>§7.16.4 : le geste global s'installe et se retire à chaud — le hook vit
    /// dans App, mais c'est son PRÉDICAT qui décide, et il relit ce réglage à chaque
    /// événement. Rien à réinstaller, donc.</summary>
    private void OnPowerWheelChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var actif = PowerWheelBox.IsChecked == true;
        _settings.Current.Ai.PowerWheelGlobal = actif;
        Save();
        _log.Info($"§7.16 : geste global Ctrl+Alt+molette {(actif ? "activé" : "désactivé")}.");
    }

    /// <summary>La molette a bougé ailleurs (bulle, badge). On ne réécrit rien : le
    /// contrôleur a déjà tout fait, on ne fait que suivre. Le garde-fou `_initializing`
    /// n'a pas d'objet ici — mais les handlers de clic, eux, en dépendent.</summary>
    private void OnPowerLevelChanged(AiRung rung) => Dispatcher.BeginInvoke(RefreshAiPowerUi);

    /// <summary>L'écriture différée a eu lieu : accuser réception SANS rappeler Save().</summary>
    private void OnPowerSaved() => Dispatcher.BeginInvoke(new Action(AnnounceSaved));

    private void OnAiPowerStep(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        if (sender is not Button { Tag: string tag } || !int.TryParse(tag, out var delta)) return;
        StepAiPower(delta, "paramètres");
    }

    /// <summary>
    /// La molette sur le rail du pas-à-pas. Posée là et nulle part ailleurs : le
    /// ScrollViewer de l'onglet garde la molette partout autour, donc pas besoin du relais
    /// de butée d'<see cref="OnInnerScroll"/>.
    /// </summary>
    private void OnAiPowerWheel(object sender, MouseWheelEventArgs e)
    {
        if (_initializing) return;
        e.Handled = true;

        // Reprise après une pause : le reste du geste précédent est périmé (§7.16.4).
        var reprise = unchecked(e.Timestamp - _powerWheelTimestamp) > 500;
        _powerWheelTimestamp = e.Timestamp;
        var (crans, residu) = WheelNotch.Accumulate(_powerWheelResidu, e.Delta, reprise);
        _powerWheelResidu = residu;
        if (crans != 0) StepAiPower(crans, "paramètres");
    }

    /// <summary>Point de passage unique du pas-à-pas et de la molette. N'appelle PAS
    /// <c>Save()</c> : le contrôleur écrit après son anti-rebond et rend l'accusé par son
    /// événement <c>Saved</c> — deux écrivains pour un même geste feraient deux écritures
    /// du fichier entier.</summary>
    private void StepAiPower(int crans, string origine)
    {
        if (!_power.TryStep(crans, origine, out _)) return;   // butée : rien à dire
        RefreshAiPowerUi();
    }

    private void OnAiKeyKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || AiKeyBox.IsReadOnly) return;
        e.Handled = true;
        OnAiKeyActionClick(sender, e);
    }

    private void OnAiKeyActionClick(object sender, RoutedEventArgs e)
    {
        // Premier clic sur « Modifier » : on vide le champ et on rend la main.
        if (_credentials.HasKey() && !_aiKeyEditing)
        {
            _aiKeyEditing = true;
            AiKeyBox.Text = "";
            AiKeyStatus.Text = "";
            RefreshAiKeyUi();
            AiKeyBox.Focus();
            return;
        }

        var typed = AiKeyBox.Text.Trim();
        if (typed.Length == 0)
        {
            AiKeyStatus.Text = "Collez d'abord votre clé API.";
            return;
        }

        if (!_credentials.Save(typed))
        {
            AiKeyStatus.Text = "Impossible d'enregistrer la clé (voir le journal).";
            return;
        }

        _ai.InvalidateClient();
        _aiKeyEditing = false;
        RefreshAiKeyUi();
        RefreshSelectionRewriteUi();
        RefreshAutoCorrectUi();
        AiKeyStatus.Text = _settings.Current.Ai.Enabled
            ? "Clé enregistrée et chiffrée. Testez-la pour vérifier qu'elle fonctionne."
            : "Clé enregistrée. Activez la retouche IA ci-dessus pour vous en servir.";
    }

    private void OnAiClearKeyClick(object sender, RoutedEventArgs e)
    {
        _credentials.Clear();
        _ai.InvalidateClient();
        _aiKeyEditing = false;
        RefreshAiKeyUi();
        RefreshSelectionRewriteUi();
        RefreshAutoCorrectUi();
        AiKeyStatus.Text = "Clé effacée. La retouche IA est inutilisable tant qu'aucune clé n'est renseignée.";
    }

    // ─── Correction automatique des dictées (§7.15, lot 20) ──────────────────

    /// <summary>Annexe D 81, appliquée telle quelle : un interrupteur qui ne peut RIEN
    /// produire est grisé, et la raison est lisible dans sa propre légende — pas
    /// ailleurs, pas dans une zone repliée. Sans clé ni retouche IA activée, la
    /// correction n'a aucun moyen d'aboutir : la proposer serait un piège.</summary>
    private void RefreshAutoCorrectUi()
    {
        var ai = _settings.Current.Ai;
        bool ready = ai.Enabled && _credentials.HasKey();

        AutoCorrectBox.IsEnabled = ready;
        AutoCorrectModelCombo.IsEnabled = ready && ai.AutoCorrect;

        AutoCorrectHint.Text = !ai.Enabled
            ? "Activez d'abord la retouche IA en haut de cet onglet : c'est le même service, la même clé et la même facture."
            : !_credentials.HasKey()
                ? "Renseignez d'abord une clé API : sans elle, aucune correction n'est possible."
                : ai.AutoCorrect
                    ? "Actif : chaque dictée part chez Anthropic avant d'être insérée, y compris dans une bulle de note."
                    : "Décoché, rien ne change : vos dictées restent exactement telles que le moteur local les produit.";
    }

    private void OnAutoCorrectChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool enabled = AutoCorrectBox.IsChecked == true;

        // §7.15.4 : le consentement du §7.12 couvre un envoi déclenché par un CLIC.
        // Un envoi automatique et systématique est une promesse différente — elle se
        // demande à part, et au moment de l'ACTIVATION, jamais en pleine dictée.
        if (enabled && !_settings.Current.Ai.AutoCorrectConsentGiven)
        {
            bool accepte = MessageBox.Show(
                "Activer la correction automatique ?\n\n" +
                "Tant que ce réglage est activé, CHAQUE dictée sera envoyée à Anthropic " +
                "pour être corrigée, sans autre confirmation et sans que vous ayez rien " +
                "à cliquer.\n\n" +
                "La transcription elle-même reste entièrement sur cette machine : c'est " +
                "le texte déjà transcrit qui est relu. Les appels sont facturés sur votre " +
                "clé API.",
                "VoxLocal — correction automatique",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

            if (!accepte)
            {
                // Annexe D 82 : une bascule refusée n'est PAS un changement d'état —
                // ni sauvegarde, ni ligne de journal. Le drapeau évite que le retour à
                // « décoché » ne rappelle ce gestionnaire.
                _initializing = true;
                AutoCorrectBox.IsChecked = false;
                _initializing = false;
                RefreshAutoCorrectUi();
                return;
            }
            _settings.Current.Ai.AutoCorrectConsentGiven = true;
        }

        _settings.Current.Ai.AutoCorrect = enabled;
        Save();
        _log.Info($"Correction automatique des dictées {(enabled ? "activée" : "désactivée")}.");
        RefreshAutoCorrectUi();
    }

    private void OnAutoCorrectModelChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (AutoCorrectModelCombo.SelectedItem is not ComboBoxItem { Tag: string id }) return;

        _settings.Current.Ai.AutoCorrectModel = id;
        Save();
        _log.Info($"Modèle de correction automatique : {id}.");
    }

    private void OnAutoCorrectTimeoutStep(object sender, RoutedEventArgs e)
    {
        var ai = _settings.Current.Ai;
        ai.AutoCorrectTimeoutSeconds = Math.Clamp(ai.AutoCorrectTimeoutSeconds + StepOf(sender), 5, 30);
        AutoCorrectTimeoutText.Text = $"{ai.AutoCorrectTimeoutSeconds} s";
        Save();
        // Le délai du client SDK est le MAX des deux réglages (§7.15.5) : sans
        // invalidation, un client déjà construit garderait l'ancienne borne.
        _ai.InvalidateClient();
    }

    /// <summary>Le seul moyen de distinguer une clé fausse d'un problème réseau AVANT
    /// le premier usage réel (§9.8). Teste la clé SAISIE si l'utilisateur est en train
    /// d'en entrer une, sinon celle qui est enregistrée.</summary>
    private async void OnAiTestClick(object sender, RoutedEventArgs e)
    {
        var key = _aiKeyEditing && AiKeyBox.Text.Trim().Length > 0
            ? AiKeyBox.Text.Trim()
            : _credentials.Load();

        if (string.IsNullOrWhiteSpace(key))
        {
            AiKeyStatus.Text = "Aucune clé à tester.";
            return;
        }

        AiTestButton.IsEnabled = false;
        AiKeyStatus.Text = "Test en cours…";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var result = await _ai.TestKeyAsync(key, _settings.Current.Ai.Model, cts.Token);
            AiKeyStatus.Text = result.IsOk
                ? $"Clé valide — {_settings.Current.Ai.Model} a répondu."
                : result.Message ?? "Test échoué.";
        }
        finally
        {
            // La fenêtre peut avoir été fermée pendant l'appel : ne pas réactiver un
            // bouton détruit.
            if (IsLoaded) AiTestButton.IsEnabled = true;
        }
    }

    // ─── Retouche de la sélection (§7.13, §9.8, lot 18) ──────────────────────

    /// <summary>La fonctionnalité passe par le même service et la même clé que la
    /// retouche d'une bulle : la légende doit le dire, sinon un utilisateur qui coche
    /// l'interrupteur sans avoir activé l'IA presse un raccourci qui ne fait rien
    /// (§9.8).</summary>
    private void RefreshSelectionRewriteUi()
    {
        bool enabled = _settings.Current.SelectionRewrite.Enabled;
        bool aiReady = _settings.Current.Ai.Enabled && _credentials.HasKey();

        SelectionRewriteHint.Text = !enabled
            ? "Décoché, le raccourci n'est pas enregistré du tout : la combinaison reste libre pour vos autres applications."
            : aiReady
                ? "Sélectionnez du texte, pressez le raccourci, dictez la modification."
                : "Activez la retouche IA ci-dessus et enregistrez une clé API : sans elles, ce raccourci ne peut rien faire.";

        SelectionRecorder.IsEnabled = enabled;
        SelectionHotkeyStatus.Text = enabled
            ? $"Actif dans toutes les applications : {_settings.Current.SelectionRewrite.Hotkey.Display}"
            : "Raccourci inactif.";

        // §7.13.7 : le mode question n'existe que par ce raccourci — il suit donc son
        // interrupteur. Grisé plutôt que masqué : une case qui disparaît laisse croire
        // qu'on l'a rêvée.
        AskWhenNoSelectionBox.IsEnabled = enabled;
        AskWhenNoSelectionHint.Text = !enabled
            ? "Décoché, le même raccourci pressé sans rien avoir sélectionné affiche « Aucun texte sélectionné » et s'arrête là."
            : _settings.Current.SelectionRewrite.AskWhenNoSelection
                ? $"Sans sélection, {_settings.Current.SelectionRewrite.Hotkey.Display} ouvre le micro : dictez votre question."
                : "Décoché, le même raccourci pressé sans rien avoir sélectionné affiche « Aucun texte sélectionné » et s'arrête là.";
    }

    /// <summary>§7.13.7 — le seul réglage de cet onglet qui change ce que fait un
    /// raccourci EXISTANT plutôt que d'en ajouter un. D'où la journalisation : une
    /// bascule discrète qui met du réseau derrière un geste doit laisser une trace.</summary>
    private void OnAskWhenNoSelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool enabled = AskWhenNoSelectionBox.IsChecked == true;
        _settings.Current.SelectionRewrite.AskWhenNoSelection = enabled;
        Save();
        RefreshSelectionRewriteUi();
        _log.Info($"Question sans sélection {(enabled ? "activée" : "désactivée")} (§7.13.7).");
    }

    private void OnSelectionRewriteChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool enabled = SelectionRewriteBox.IsChecked == true;
        var hotkey = _settings.Current.SelectionRewrite.Hotkey;

        if (enabled)
        {
            // §6.7 : l'enregistrement est tenté MAINTENANT — découvrir le conflit au
            // premier appui, sans message, serait le pire des retours.
            if (!_hotkeys.TryRegister(HotkeyManager.SelectionRewriteId,
                    hotkey.Modifiers, hotkey.VirtualKey, out var error))
            {
                SelectionRewriteBox.IsChecked = false;   // relance ce handler avec enabled = false
                SelectionHotkeyStatus.Text = error;
                return;
            }
        }
        else
        {
            _hotkeys.Unregister(HotkeyManager.SelectionRewriteId);
        }

        _settings.Current.SelectionRewrite.Enabled = enabled;
        Save();
        RefreshSelectionRewriteUi();
        _log.Info($"Retouche de la sélection {(enabled ? "activée" : "désactivée")} (§7.13).");
    }

    private void OnSelectionHotkeyCaptured(uint modifiers, uint virtualKey, string display)
    {
        var hotkey = _settings.Current.SelectionRewrite.Hotkey;

        // Le raccourci n'est enregistré que si la fonctionnalité est active ; sinon on
        // se contente de retenir la combinaison (§6.7). Le conflit sera vu à l'activation.
        if (_settings.Current.SelectionRewrite.Enabled &&
            !_hotkeys.TryRegister(HotkeyManager.SelectionRewriteId, modifiers, virtualKey, out var error))
        {
            SelectionRecorder.Text = hotkey.Display;
            SelectionHotkeyStatus.Text = error;
            return;
        }

        hotkey.Modifiers = modifiers;
        hotkey.VirtualKey = virtualKey;
        hotkey.Display = display;
        Save();
        RefreshSelectionRewriteUi();
    }

    private void OnSelectionMaxStep(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !int.TryParse(tag, out int step)) return;

        var s = _settings.Current.SelectionRewrite;
        // Pas de 5 000 dans l'interface ; le fichier accepte 200..100 000 (§9.8).
        s.MaxCharacters = Math.Clamp(s.MaxCharacters + step, 5_000, 100_000);
        SelectionMaxText.Text = s.MaxCharacters.ToString("N0", CultureInfo.CurrentCulture);   // affichage : locale (§ CA1305)
        Save();
    }

}
