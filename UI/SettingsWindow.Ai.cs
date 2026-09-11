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

    /// <summary>§9.8 — le panneau « Avancé » du prestataire compatible est ouvert par
    /// l'utilisateur. Replié par défaut : sur un préréglage à défauts vérifiés il n'y a
    /// RIEN à y faire — et c'est là qu'une clé s'est retrouvée collée (Annexe D 164).</summary>
    private bool _compatAdvancedOpen;

    /// <summary>§7.16.2 — la légende de l'échelle, propre au prestataire affiché : deux
    /// textes pour un même TextBlock, une seule source (même règle que la clé).</summary>
    private const string LegendeEchelleClaude =
        "Cinq crans, du plus rapide au plus soigné : Haiku 4.5 (corrections mécaniques uniquement, aucune réécriture) · "
        + "Sonnet 5 en effort faible, puis moyen — c'est le réglage par défaut et le meilleur compromis · Opus 5 en effort "
        + "moyen, puis élevé, le plus capable sur une reformulation ou une traduction, mais aussi le plus lent et le plus cher. "
        + "Une retouche de phrase coûte une fraction de centime aux crans bas ; monter la puissance monte la facture et l'attente.";

    private const string LegendeEchelleOpenAi =
        "Cinq crans, du plus rapide au plus soigné : GPT-5.6 Luna en effort faible (corrections mécaniques) puis moyen · "
        + "GPT-5.6 Terra en effort moyen — c'est le réglage par défaut · GPT-5.6 Sol en effort moyen, puis élevé, le plus "
        + "capable mais le plus cher (4 $ / 20 $ le million de jetons, contre 0,20 $ / 1,20 $ pour Luna). Noms et tarifs "
        + "vérifiés sur la documentation d'OpenAI le 28/08/2026 ; le modèle du panneau « Avancé » suit la molette.";

    // ─── Prestataire d'IA (§7.18, §9.8 — plan 27) ────────────────────────

    /// <summary>Le prestataire COURANT, borné : tout ce qui n'est pas admis est une
    /// installation Anthropic (§7.18.2). Sanitize a déjà fait ce travail au chargement —
    /// cette borne couvre le cas où la fenêtre s'ouvre sur des réglages construits en
    /// mémoire (tests), jamais passés par le fichier.</summary>
    private string AiProviderId
    {
        get
        {
            var id = _settings.Current.Ai.Provider;
            return Array.IndexOf(AiSettings.AvailableProviders, id) >= 0
                ? id!
                : SettingsBounds.DefaultProvider;
        }
    }

    /// <summary>Vrai sur le prestataire « compatible OpenAI » — le seul qui ait une base
    /// URL, un modèle saisi et une clé facultative.</summary>
    private bool IsCompatProvider => AiProviderId == OpenAiCompatProvider.ProviderId;

    /// <summary>§9.8 — la légende de la clé, propre au prestataire. Elle vit ici et non
    /// dans le XAML : deux textes pour un même TextBlock, une seule source.</summary>
    private const string LegendeCleAnthropic =
        "À créer sur console.anthropic.com. Les appels sont facturés sur VOTRE compte Anthropic, "
        + "pas sur VoxLocal. La clé est chiffrée sur ce poste, pour votre compte Windows uniquement : "
        + "elle ne sera pas lisible depuis une autre session ni après restauration sur une autre machine.";

    private const string LegendeCleCompat =
        "À créer chez le fournisseur choisi ci-dessus. Elle est FACULTATIVE pour un service "
        + "tournant sur cette machine (Ollama) : sans clé, aucun en-tête d'autorisation n'est "
        + "envoyé. Elle est chiffrée sur ce poste, pour votre compte Windows uniquement, dans un "
        + "fichier distinct de celle d'Anthropic — changer de prestataire n'efface ni ne dévoile "
        + "l'autre.";

    // ─── §7.18.8 : les libellés qui NOMMENT le destinataire ──────────────────
    //
    // Trois textes disent où part le texte de l'utilisateur : la légende de la carte
    // « retouche » et les deux dialogues de consentement (§7.12.4, §7.15.4). Ils nommaient
    // Anthropic en dur — sur un autre prestataire, ils annonçaient donc le mauvais
    // destinataire, ce qui vide un consentement de sa substance.
    //
    // Ce sont des fonctions PURES, testées, et pas des chaînes construites à la volée dans
    // le gestionnaire d'événement : un consentement est une promesse, et une promesse se
    // vérifie sans ouvrir de fenêtre (même doctrine que `BuildInvocation`, Annexe D 92-93).
    // Elles prennent l'IDENTIFIANT et non le nom, pour que l'appelant n'ait jamais à
    // résoudre le repli « tout ce qui n'est pas connu est Anthropic » lui-même (§7.18.2).

    /// <summary>§7.12 — la légende de la carte « retouche », qui dit ce qui sort et quand.</summary>
    internal static string LegendeRetouche(string? providerId) =>
        "La transcription reste 100 % hors ligne, comme toujours. Cette fonctionnalité est la "
        + "seule exception : quand vous demandez une retouche depuis une bulle de note, le texte "
        + "de la bulle et l'instruction que vous dictez sont envoyés à "
        + AiRewriteService.DisplayNameOf(providerId) + " pour être traités. Rien d'autre ne sort "
        + "jamais, et rien ne part tant que vous ne cliquez pas sur le bouton IA d'une bulle.";

    /// <summary>§7.12.4 — le consentement du tout premier envoi : ce qui sort, vers qui,
    /// et qu'il faut cliquer à chaque fois.</summary>
    internal static string TexteConsentementRetouche(string? providerId) =>
        "Activer la retouche IA ?\n\n"
        + "Une fois la retouche activée, quand vous cliquerez le bouton IA d'une bulle "
        + "(ou lancerez une retouche de la sélection), le texte concerné et l'instruction "
        + "que vous dictez seront envoyés à " + AiRewriteService.DisplayNameOf(providerId)
        + " pour être retouchés. Rien ne part automatiquement : il faut cliquer, à chaque fois.\n\n"
        + "La transcription elle-même reste entièrement sur cette machine : c'est le texte "
        + "déjà transcrit qui est relu. Les appels sont facturés sur votre clé API.";

    /// <summary>§7.15.4 — le consentement de l'envoi AUTOMATIQUE, distinct du précédent :
    /// il porte sur une promesse différente, il se demande donc à part.</summary>
    internal static string TexteConsentementCorrection(string? providerId) =>
        "Activer la correction automatique ?\n\n"
        + "Tant que ce réglage est activé, CHAQUE dictée sera envoyée à "
        + AiRewriteService.DisplayNameOf(providerId) + " pour être corrigée, sans autre "
        + "confirmation et sans que vous ayez rien à cliquer.\n\n"
        + "La transcription elle-même reste entièrement sur cette machine : c'est le texte "
        + "déjà transcrit qui est relu. Les appels sont facturés sur votre clé API.";

    /// <summary>
    /// §7.18.4, §9.8 — le prestataire commande l'onglet : le panneau « compatible »
    /// n'apparaît que pour lui, l'échelle de puissance disparaît pour lui (§2.1.5 du plan :
    /// elle est un catalogue de modèles Claude et un réglage d'effort propre à cette API,
    /// elle ne commanderait RIEN ailleurs), et la clé affichée est la SIENNE (§7.18.7).
    /// </summary>
    private void RefreshProviderUi()
    {
        bool compat = IsCompatProvider;

        CompatPanel.Visibility = compat ? Visibility.Visible : Visibility.Collapsed;
        // §7.16.2 (révision du 28/08/2026) : l'échelle suit le prestataire EN SERVICE —
        // Claude, ou le préréglage OpenAI du compatible. Masquée et non grisée ailleurs : un
        // contrôle grisé promet qu'il servira un jour, celui-ci ne commanderait rien.
        AiPowerSection.Visibility = AiPower.HasScaleFor(_settings.Current.Ai)
            ? Visibility.Visible : Visibility.Collapsed;

        AiRewriteTitle.Text = compat ? "Retouche d'une note par l'IA" : "Retouche d'une note par Claude";
        // §7.18.8 : la légende nomme le destinataire réel, pas celui d'origine.
        AiRewriteCaption.Text = LegendeRetouche(AiProviderId);
        AiKeyTitle.Text = compat ? "Clé API du prestataire" : "Clé API Anthropic";
        AiKeyCaption.Text = compat ? LegendeCleCompat : LegendeCleAnthropic;
        AiKeyPlaceholder.Text = compat ? "clé du fournisseur (facultative en local)" : "sk-ant-…";

        RefreshCompatUi();
        RefreshAiKeyUi();
        RefreshAutoCorrectUi();
        RefreshSelectionRewriteUi();
        RefreshAiPowerUi();   // §7.16.2 : l'échelle et sa légende changent avec le prestataire
        RefreshBrandUi();     // §7.18.11 : la marque suit le prestataire ET le préréglage
    }

    /// <summary>
    /// §7.18.11 — repose les marques de l'onglet : l'entrée du prestataire compatible dans
    /// sa liste, et le titre de la section « Puissance ». Appelée depuis
    /// <see cref="RefreshProviderUi"/>, donc aux trois moments où la marque bouge : au
    /// chargement, au changement de prestataire, au changement de préréglage.
    ///
    /// <para>L'entrée « Compatible OpenAI » est REMPLACÉE plutôt que la liste reconstruite :
    /// vider une liste déroulante déclenche <c>SelectionChanged</c>, et ce handler-là écrit
    /// dans les réglages. Sa marque dépend du préréglage courant — c'est tout l'intérêt :
    /// sous un préréglage Mistral, l'entrée montre « M », pas la fleur d'OpenAI.</para>
    ///
    /// <para>La liste des PRÉRÉGLAGES, elle, ne bouge jamais : chaque entrée porte sa propre
    /// marque, fixée à la construction.</para>
    /// </summary>
    private void RefreshBrandUi()
    {
        var ai = _settings.Current.Ai;

        for (int i = 0; i < AiProviderCombo.Items.Count; i++)
        {
            if (AiProviderCombo.Items[i] is not BrandChoice choix) continue;
            var marque = ProviderBrand.Of(choix.Id, ai.Compat.Preset);
            if (marque == choix.Brand) continue;

            // Remplacement en place, sélection préservée : réaffecter `Items[i]` remet
            // SelectedIndex à -1 quand c'est l'entrée sélectionnée qui change.
            var selection = AiProviderCombo.SelectedIndex;
            AiProviderCombo.Items[i] = choix with { Brand = marque };
            AiProviderCombo.SelectedIndex = selection;
        }

        AiPowerBrand.Brand = ProviderBrand.Of(ai.Provider, ai.Compat.Preset);
    }

    /// <summary>§7.18.4.1 — la base URL n'est saisissable QUE sous « Personnalisé » : hors
    /// de là c'est le préréglage qui fait foi et Sanitize réécrit l'URL depuis la table.
    /// La rendre éditable donnerait deux sources de vérité pour une même valeur, et un
    /// utilisateur qui modifie une adresse que le prochain chargement écrasera sous
    /// lui.</summary>
    private void RefreshCompatUi()
    {
        var compat = _settings.Current.Ai.Compat;
        CompatBaseUrlBox.IsReadOnly = SettingsBounds.CompatPresetBaseUrl(compat.Preset) is not null;

        // §9.8 (révision du 28/08/2026) : le panneau « Avancé » est REPLIÉ tant que le
        // préréglage a des défauts vérifiés (§7.18.6) — il n'y a rien à y faire, et c'est là
        // qu'une clé s'est retrouvée collée. Ouvert d'office, et non repliable, quand le
        // préréglage n'a pas de défaut : il faut bien saisir un modèle.
        bool sansDefaut = SettingsBounds.CompatPresetDefaultModels(compat.Preset).Model.Length == 0;
        bool ouvert = _compatAdvancedOpen || sansDefaut;
        CompatAdvancedPanel.Visibility = ouvert ? Visibility.Visible : Visibility.Collapsed;
        CompatAdvancedToggle.Content = ouvert ? "Avancé : modèles ▾" : "Avancé : modèles ▸";
        CompatAdvancedToggle.IsEnabled = !sansDefaut;
        // Les champs reflètent ce qui est RETENU — la molette a pu déplacer le modèle (§7.16.2).
        CompatModelBox.Text = compat.Model;
        CompatFastModelBox.Text = compat.FastModel;

        // La légende dit ce qui MANQUE, dans l'ordre où l'on s'en aperçoit : un prestataire
        // incomplet ne fait apparaître le bouton IA d'aucune bulle (§7.12.1), et sans cette
        // phrase l'utilisateur chercherait la panne ailleurs.
        CompatHint.Text = string.IsNullOrWhiteSpace(compat.BaseUrl)
            ? "Renseignez la base URL du service : c'est la racine de son API, elle finit en général par /v1."
            : string.IsNullOrWhiteSpace(compat.Model)
                ? "Renseignez un modèle dans « Avancé » : ce préréglage n'en propose pas par défaut, et sans lui le bouton IA n'apparaît dans aucune bulle."
                : _credentials.HasKey(OpenAiCompatProvider.ProviderId)
                    ? "Prestataire configuré. « Tester la clé » vérifie d'un coup la base URL, le modèle et la clé, avant le premier usage réel."
                    : OpenAiCompatProvider.IsLoopbackBase(compat.BaseUrl)
                        ? "Service local : aucune clé n'est nécessaire, et rien ne quitte cette machine."
                        : "Renseignez une clé API : elle n'est facultative que pour un service tournant sur cette machine.";

        // §7.20.2 : la voix ne s'affiche qu'au préréglage dont l'API de synthèse a été
        // VÉRIFIÉE (§7.18.6). Ici et non dans `RefreshAiUi` : c'est un réglage du
        // préréglage, et ce site est déjà relu à chaque changement de préréglage comme
        // de prestataire — un seul point d'appel, aucun oubli possible.
        SpeakAnswerPanel.Visibility = LectureVoixVisible(AiProviderId, compat.Preset)
            ? Visibility.Visible : Visibility.Collapsed;

        // Masquer la case ne remet PAS le réglage à faux (§7.20.3) : elle doit donc
        // refléter le fichier sans rappeler son gestionnaire, qui le réécrirait.
        bool avant = _initializing;
        _initializing = true;
        SpeakAnswerBox.IsChecked = compat.SpeakAnswer;
        _initializing = avant;
    }

    /// <summary>§7.18.2 — changer de prestataire change le DESTINATAIRE, pas les réglages
    /// de l'autre : chacun garde sa clé (§7.18.7) et ses champs. Aucun re-consentement
    /// n'est demandé (§2.1.9 du plan) — celui du §7.12 porte sur « du texte part sur le
    /// réseau », et le nom du destinataire est ici sous les yeux.</summary>
    private void OnAiProviderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (AiProviderCombo.SelectedItem is not BrandChoice { Id: var id }) return;
        if (string.Equals(id, _settings.Current.Ai.Provider, StringComparison.Ordinal)) return;

        _settings.Current.Ai.Provider = id;
        // Une saisie en cours appartenait à l'AUTRE prestataire : elle ne doit surtout pas
        // être enregistrée sous celui-ci.
        _aiKeyEditing = false;
        AiKeyStatus.Text = "";
        Save();
        _ai.InvalidateClient();
        _log.Info($"Prestataire d'IA : {id} (§7.18.2).");
        RefreshProviderUi();
    }

    private void OnCompatPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (CompatPresetCombo.SelectedItem is not BrandChoice { Id: var id }) return;

        var compat = _settings.Current.Ai.Compat;
        compat.Preset = id;
        // §7.18.4.1 : un préréglage remplit LA BASE URL SEULE — ni modèle, ni clé, ni
        // réglage caché. « Personnalisé » ne réécrit rien : l'adresse déjà saisie reste
        // celle de l'utilisateur.
        var url = SettingsBounds.CompatPresetBaseUrl(id);
        if (url is not null) compat.BaseUrl = url;
        CompatBaseUrlBox.Text = compat.BaseUrl;

        // Révision du 28/08/2026 (§7.18.4.1, §7.18.6) : le préréglage pré-remplit AUSSI les
        // deux modèles, vérifiés — les identifiants sont propres à chaque fournisseur, ceux
        // de l'ancien préréglage n'ont aucun sens sous le nouveau. Un préréglage sans défaut
        // laisse les champs tels quels : c'est à l'utilisateur de saisir, dans « Avancé ».
        var (modele, rapide) = SettingsBounds.CompatPresetDefaultModels(id);
        if (modele.Length > 0)
        {
            compat.Model = modele;
            compat.FastModel = rapide;
            compat.Effort = "medium";   // le cran 3 de l'échelle, s'il y en a une (§7.16.2)
        }

        Save();
        _ai.InvalidateClient();
        // Tout l'onglet suit : le panneau, l'échelle (visible ou non selon le préréglage),
        // la clé et les légendes.
        RefreshProviderUi();
    }

    /// <summary>§9.8 — replie ou déplie le panneau « Avancé » du prestataire compatible.</summary>
    private void OnCompatAdvancedToggle(object sender, RoutedEventArgs e)
    {
        _compatAdvancedOpen = !_compatAdvancedOpen;
        RefreshCompatUi();
    }

    /// <summary>Les trois champs texte du prestataire compatible s'enregistrent à la sortie
    /// du champ (ou sur Entrée). Rien n'est écrit si rien n'a changé : une simple
    /// tabulation ne doit ni réécrire le fichier ni afficher « enregistré ».</summary>
    private void OnCompatFieldCommitted(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        var compat = _settings.Current.Ai.Compat;
        // Hors « Personnalisé » le champ est en lecture seule et le préréglage fait foi.
        var url = CompatBaseUrlBox.IsReadOnly ? compat.BaseUrl : CompatBaseUrlBox.Text.Trim();
        var modele = SettingsBounds.ClampCompatModel(CompatModelBox.Text);
        var rapide = SettingsBounds.ClampCompatModel(CompatFastModelBox.Text);

        // §7.18.6 (Annexe D 164) : une clé n'est pas un modèle — refusée ICI, avant toute
        // écriture, sinon elle finirait en clair dans settings.json et au journal (vécu à
        // la recette du 28/08). Le champ reprend la valeur retenue, la légende renvoie au
        // bon champ.
        if (SettingsBounds.LooksLikeSecret(modele) || SettingsBounds.LooksLikeSecret(rapide))
        {
            CompatModelBox.Text = compat.Model;
            CompatFastModelBox.Text = compat.FastModel;
            CompatHint.Text = "Ceci ressemble à une clé API : elle se colle dans le champ « Clé API » plus bas, jamais ici. "
                            + "Un modèle est un nom court, par exemple gpt-5.6-terra.";
            return;
        }

        // §7.18.4.1 (audit Astra, AST-11) : deuxième des TROIS points de contrôle — le
        // refus VISIBLE, à la saisie. Une adresse HTTP distante emporterait la clé API et
        // le texte de l'utilisateur en clair ; le champ reprend l'adresse RETENUE et le
        // message ne répète ni la saisie, ni un secret (§13).
        if (!CompatBaseUrlBox.IsReadOnly && url.Length > 0 && !SettingsBounds.IsSafeCompatBaseUrl(url))
        {
            CompatBaseUrlBox.Text = compat.BaseUrl;
            CompatHint.Text = "Adresse refusée : une adresse en HTTPS est exigée. "
                            + "HTTP n'est admis que pour un service local (localhost, 127.0.0.1). "
                            + "Une adresse ne doit porter aucun identifiant.";
            return;
        }

        if (url == compat.BaseUrl && modele == compat.Model && rapide == compat.FastModel) return;

        compat.BaseUrl = url;
        compat.Model = modele;
        compat.FastModel = rapide;

        // Le champ montre ce qui est RETENU (trim, plafond de longueur), jamais autre chose
        // que ce qui vient d'être enregistré.
        CompatBaseUrlBox.Text = url;
        CompatModelBox.Text = modele;
        CompatFastModelBox.Text = rapide;

        Save();
        _ai.InvalidateClient();
        RefreshCompatUi();
        RefreshAutoCorrectUi();
        RefreshSelectionRewriteUi();
    }

    private void OnCompatFieldKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        OnCompatFieldCommitted(sender, e);
    }

    // ─── Clé API du prestataire courant (§7.18.7, §10.4) ───────────────────

    private void RefreshAiKeyUi()
    {
        var providerId = AiProviderId;
        bool hasKey = _credentials.HasKey(providerId);

        if (hasKey && !_aiKeyEditing)
        {
            var key = _credentials.Load(providerId);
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

        // §7.18.4.2 : sur le prestataire compatible la clé est FACULTATIVE — un Ollama
        // local se teste sans clé, et c'est précisément ce cas qu'il faut pouvoir vérifier.
        AiTestButton.IsEnabled = hasKey || _aiKeyEditing || (IsCompatProvider && _ai.IsAvailable);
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
                TexteConsentementRetouche(AiProviderId),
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

        if (enabled && !_ai.IsAvailable)
            AiKeyStatus.Text = IsCompatProvider
                ? "Complétez le prestataire ci-dessus (base URL, modèle, clé) pour que le bouton IA apparaisse dans les bulles."
                : "Renseignez une clé API pour que le bouton IA apparaisse dans les bulles.";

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
        // §7.16.2 : la paire du prestataire EN SERVICE — Claude, ou le préréglage OpenAI du
        // compatible. Le contrôleur et l'onglet lisent la même échelle.
        var niveau = AiPower.CurrentLevel(ai);
        var rung = AiPower.RungFor(ai, niveau);
        var (modele, effort) = AiPower.PairFor(ai);
        AiPowerMeter.Level = niveau;
        AiPowerValue.Text = $"{niveau}/{AiPower.MaxLevel}";
        AiPowerLabel.Text = $"{rung.ShortLabel} — {rung.Label}";
        AiPowerMeter.ToolTip = $"Puissance de l'IA : {niveau}/{AiPower.MaxLevel} — "
                             + $"{modele}, effort {effort ?? "aucun"}. "
                             + "Ctrl + Alt + molette pour changer.";
        AiPowerScaleCaption.Text = IsCompatProvider ? LegendeEchelleOpenAi : LegendeEchelleClaude;
        PowerWheelBox.IsChecked = ai.PowerWheelGlobal;
        // La molette a pu déplacer le modèle du compatible : le panneau « Avancé » le suit.
        if (IsCompatProvider) CompatModelBox.Text = ai.Compat.Model;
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

    /// <summary>L'écriture différée a échoué (§10.1 contrat 4) : la barre d'état porte la
    /// cause au lieu de l'accusé. Le cran, lui, reste appliqué — il l'est depuis le geste.</summary>
    private void OnPowerSaveFailed(PersistResult resultat)
        => Dispatcher.BeginInvoke(new Action(() => Announce(resultat)));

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
        var providerId = AiProviderId;

        // Premier clic sur « Modifier » : on vide le champ et on rend la main.
        if (_credentials.HasKey(providerId) && !_aiKeyEditing)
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

        if (!_credentials.Save(providerId, typed))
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
        // §7.18.7 : on n'efface QUE la clé du prestataire affiché — celle de l'autre
        // n'est ni touchée ni révélée.
        _credentials.Clear(AiProviderId);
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
        bool compat = IsCompatProvider;
        // §7.18.4.2 : « prêt » n'est plus « une clé existe » — chaque prestataire répond
        // pour lui-même. Chez anthropic, c'est bien « activé ET clé présente », comme avant.
        bool ready = _ai.IsAvailable;

        AutoCorrectBox.IsEnabled = ready;
        // Le catalogue de modèles Claude ne commande rien hors Anthropic : là-bas, c'est le
        // « modèle rapide » du panneau du prestataire qui sert (§7.15.3).
        AutoCorrectModelCombo.IsEnabled = ready && ai.AutoCorrect && !compat;

        AutoCorrectHint.Text = !ai.Enabled
            ? "Activez d'abord la retouche IA en haut de cet onglet : c'est le même service, la même clé et la même facture."
            : !ready
                ? compat
                    ? "Complétez d'abord le prestataire en haut de cet onglet : sans base URL ni modèle, aucune correction n'est possible."
                    : "Renseignez d'abord une clé API : sans elle, aucune correction n'est possible."
                : ai.AutoCorrect
                    ? $"Actif : chaque dictée part chez {AiRewriteService.DisplayNameOf(AiProviderId)} avant d'être insérée, y compris dans une bulle de note."
                      + (compat ? " Le modèle employé est le « modèle rapide » du prestataire, à défaut son modèle principal." : "")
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
                TexteConsentementCorrection(AiProviderId),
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
        var providerId = AiProviderId;
        bool compat = IsCompatProvider;

        var key = _aiKeyEditing && AiKeyBox.Text.Trim().Length > 0
            ? AiKeyBox.Text.Trim()
            : _credentials.Load(providerId);

        // §7.18.4.2 : sur le prestataire compatible, une clé vide est un cas LÉGITIME
        // (Ollama local) — le refus ne vaut que là où la clé est obligatoire.
        if (string.IsNullOrWhiteSpace(key) && !compat)
        {
            AiKeyStatus.Text = "Aucune clé à tester.";
            return;
        }

        AiTestButton.IsEnabled = false;
        AiKeyStatus.Text = "Test en cours…";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            // Le modèle testé est celui du prestataire SÉLECTIONNÉ : sur le compatible,
            // c'est le champ saisi, jamais un modèle Claude (§7.18.6).
            var modele = compat ? _settings.Current.Ai.Compat.Model : _settings.Current.Ai.Model;
            var result = await _ai.TestKeyAsync(key ?? "", modele, cts.Token);
            AiKeyStatus.Text = result.IsOk
                ? $"Prestataire joignable — {modele} a répondu."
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
        // §7.18.2 : le prestataire courant répond pour lui-même (une clé ne suffit pas
        // partout, et n'est pas partout nécessaire).
        bool aiReady = _ai.IsAvailable;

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

        // §7.13.9 : la pièce jointe image ne s'applique qu'à cette question — elle suit
        // donc le même rafraîchissement, et un seul (aucun site d'appel à oublier).
        RefreshImagesUi();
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


    // ─── Pièce jointe image de la question (§7.13.9, plan 28) ────────────────

    /// <summary>§7.13.9, décision §2.5-19 — le consentement IMAGE, DISTINCT de celui du
    /// §7.12.4 comme de celui du §7.15.4. Il le doit : le premier promet mot pour mot
    /// « Rien d'autre ne sort jamais », une phrase que des pixels contrediraient. Comme
    /// les deux autres, c'est une fonction PURE qui prend l'IDENTIFIANT du prestataire —
    /// un consentement est une promesse, et une promesse se vérifie sans ouvrir de
    /// fenêtre (§7.18.8).</summary>
    internal static string TexteConsentementImages(string? providerId) =>
        "Joindre une image de votre presse-papiers à vos questions ?\n\n"
        + "Jusqu'ici, seul du texte déjà transcrit quittait cette machine. Une fois ce réglage "
        + "activé, quand vous poserez une question sans rien avoir sélectionné, l'image présente "
        + "dans votre presse-papiers — une capture d'écran, une figure, une photo — sera envoyée "
        + "à " + AiRewriteService.DisplayNameOf(providerId) + " avec votre question : ce sont des "
        + "PIXELS qui partent, et plus seulement du texte.\n\n"
        + "Une image copiée depuis moins d'une minute est jointe d'office — un aperçu vous la "
        + "montre pendant que vous dictez, et une croix la retire ; plus ancienne, elle attend un "
        + "clic. VoxLocal ne l'écrit jamais sur le disque, ni dans son historique, ni dans son "
        + "journal. Vos dictées ordinaires et la correction automatique n'y touchent jamais. Les "
        + "appels sont facturés sur votre clé API.";

    /// <summary>§7.13.9 — la légende de la carte « image » : ce qui sort, quand, et où
    /// l'image se trouve DÉJÀ. La promesse s'arrête honnêtement à VoxLocal (décision
    /// §2.5-20 : l'historique `Win+V` de Windows la porte, VoxLocal ne l'y a pas mise et
    /// ne peut pas l'en retirer).</summary>
    internal static string LegendeImages(string? providerId) =>
        "Coché, l'image de votre presse-papiers part avec la question chez "
        + AiRewriteService.DisplayNameOf(providerId) + " — ce que vous avez sous les yeux, sans "
        + "avoir à le décrire. Copiée depuis moins d'une minute : jointe d'office, avec un aperçu "
        + "et une croix pour la retirer ; plus ancienne ou d'âge inconnu, l'aperçu reste grisé "
        + "tant que vous ne cliquez pas « Joindre ». L'image n'est écrite ni sur le disque, ni "
        + "dans l'historique de VoxLocal, ni dans le journal — mais elle est déjà dans "
        + "l'historique du presse-papiers de Windows (Win+V), où VoxLocal ne l'a pas mise et ne "
        + "peut pas l'en retirer.";

    /// <summary>
    /// §7.20.2 — la case « Lire la réponse à voix haute » n'apparaît QUE là où la capacité
    /// existe : sur le prestataire compatible, au seul préréglage dont l'API de synthèse a
    /// été vérifiée (OpenAI, le 02/09/2026, §7.18.6). Elle vit dans <c>CompatPanel</c>, déjà
    /// masqué hors compatible — mais la règle COMPLÈTE est écrite ici, prestataire compris :
    /// une visibilité qui s'appuierait sur l'imbrication d'un panneau se casserait en
    /// silence le jour où l'on déplace la case, et la ferait apparaître sur `anthropic`, qui
    /// ne sait pas parler.
    ///
    /// <para>Fonction PURE, comme <see cref="AttestationImagesVisible"/> : ce qui décide de
    /// ce que l'utilisateur VOIT se teste sans ouvrir la fenêtre.</para>
    /// </summary>
    internal static bool LectureVoixVisible(string? providerId, string? preset) =>
        string.Equals(providerId, OpenAiCompatProvider.ProviderId, StringComparison.Ordinal)
        && SettingsBounds.CompatPresetSupportsSpeech(preset);

    /// <summary>§7.18.6, décision §2.4-15 — la case d'attestation n'apparaît QUE là où la
    /// question se pose : sur le prestataire compatible, hors des préréglages dont la
    /// documentation a été vérifiée (le seul OpenAI, le 31/08/2026). Ailleurs la capacité
    /// est acquise et une case ne ferait qu'inviter à la contredire. Fonction PURE : la
    /// visibilité se teste sans ouvrir la fenêtre.</summary>
    internal static bool AttestationImagesVisible(string? providerId, string? preset) =>
        string.Equals(providerId, OpenAiCompatProvider.ProviderId, StringComparison.Ordinal)
        && !SettingsBounds.CompatPresetSupportsImages(preset);

    /// <summary>§7.13.9 — la carte « image » suit le réglage dont elle dépend (la question
    /// du §7.13.7) ET le prestataire (§7.18.6). Appelée depuis
    /// <see cref="RefreshSelectionRewriteUi"/>, qui est lui-même relu à chaque changement
    /// de prestataire : un seul site d'appel, aucun oubli possible.</summary>
    private void RefreshImagesUi()
    {
        var ai = _settings.Current.Ai;
        // Le réglage ne commande QUE la question : sans elle il ne s'applique à rien.
        // Grisé plutôt que masqué, comme la case dont il dépend (§7.13.7).
        bool question = _settings.Current.SelectionRewrite.Enabled
                        && _settings.Current.SelectionRewrite.AskWhenNoSelection;

        AttachImagesBox.IsEnabled = question;
        AttachImagesCaption.Text = LegendeImages(AiProviderId);
        AttachImagesHint.Text = !question
            ? "Cochez d'abord « Sans sélection, poser une question à l'IA » ci-dessus : c'est la seule chose à laquelle une image se joint."
            : ai.AttachImages
                ? "Une image présente dans le presse-papiers vous sera proposée à chaque question ; sans image, rien ne change et rien ne s'affiche."
                : "Décoché, vos questions restent strictement textuelles : aucun pixel ne quitte cette machine.";

        ImagesAttestPanel.Visibility = AttestationImagesVisible(AiProviderId, ai.Compat.Preset)
            ? Visibility.Visible : Visibility.Collapsed;

        // L'attestation est RÉVOQUÉE par le modèle à toute écriture du préréglage ou du
        // modèle (§7.13.9) : la case doit suivre cet effacement sans rappeler son
        // gestionnaire, qui la réécrirait aussitôt.
        bool avant = _initializing;
        _initializing = true;
        ImagesAttestBox.IsChecked = ai.Compat.ImagesAttested;
        _initializing = avant;
    }

    /// <summary>§7.13.9 — l'activation demande le consentement image, une seule fois et
    /// au moment de l'ACTIVATION. Même forme qu'au §7.15.4 : un refus n'est pas un
    /// changement d'état — ni sauvegarde, ni ligne de journal (Annexe D 82).</summary>
    private void OnAttachImagesChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool enabled = AttachImagesBox.IsChecked == true;

        if (enabled && !_settings.Current.Ai.ImagesConsentGiven)
        {
            bool accepte = MessageBox.Show(
                TexteConsentementImages(AiProviderId),
                "VoxLocal — image jointe aux questions",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

            if (!accepte)
            {
                _initializing = true;
                AttachImagesBox.IsChecked = false;
                _initializing = false;
                RefreshImagesUi();
                return;
            }
            _settings.Current.Ai.ImagesConsentGiven = true;
        }

        _settings.Current.Ai.AttachImages = enabled;
        Save();
        _log.Info($"Pièce jointe image des questions {(enabled ? "activée" : "désactivée")} (§7.13.9).");
        RefreshImagesUi();
    }

    /// <summary>§7.18.6 — hors préréglage vérifié, l'utilisateur seul peut dire si son
    /// modèle accepte une image : rien d'autre ne porte la capacité là-bas.</summary>
    /// <summary>
    /// §7.20.2 — la lecture à voix haute. <b>Aucun consentement séparé</b>, et c'est
    /// argumenté : le §7.15.4 en exige un parce qu'il ouvre un envoi que rien ne
    /// déclenchait ; ici le texte part chez le prestataire qui vient de l'écrire, avec la
    /// même clé et sur le même compte (§7.20.6). Le consentement du §7.12.1 couvre déjà
    /// ce destinataire — en redemander un pour le même flux vers le même tiers userait
    /// la valeur des trois autres.
    /// </summary>
    private void OnSpeakAnswerChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool lire = SpeakAnswerBox.IsChecked == true;
        _settings.Current.Ai.Compat.SpeakAnswer = lire;
        Save();
        _log.Info($"Lecture de la réponse à voix haute {(lire ? "activée" : "désactivée")} (§7.20.2).");
    }

    private void OnImagesAttestedChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool atteste = ImagesAttestBox.IsChecked == true;
        _settings.Current.Ai.Compat.ImagesAttested = atteste;
        Save();
        _log.Info($"Attestation « le modèle accepte les images » {(atteste ? "donnée" : "retirée")} (§7.18.6).");
        RefreshImagesUi();
    }
}
