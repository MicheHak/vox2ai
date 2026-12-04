// UI/NoteBubbleManager.cs — empilement des bulles de notes (§7.9.6).
// Ancrage en bas à droite de la zone de travail, la plus récente en bas.
using System.Windows;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Services;

namespace VoxLocal.UI;

/// <summary>
/// Propriétaire des <see cref="NoteBubbleWindow"/>. À utiliser exclusivement
/// depuis le thread UI (crée et positionne des fenêtres WPF).
/// </summary>
public sealed class NoteBubbleManager
{
    // Mesures VISUELLES (bord du verre), pas mesures de fenêtre : chaque bulle porte
    // une marge transparente pour son ombre (NoteBubbleWindow.ShadowInset).
    // Règle 9.3 : espacement externe ≥ espacement interne — 16 de padding dans la
    // bulle, donc 16 entre les bulles.
    private const double ScreenMargin = 16;   // §7.9.6
    private const double BubbleGap = 16;

    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly TextInjector _injector;
    private readonly DictationBroker? _broker;      // lot 17 : dictée de l'instruction
    private readonly AiRewriteService? _ai;         // lot 17 : appel Claude
    private readonly ActionService? _actions;       // lot 19 : actions déléguées (§7.14)
    private readonly AiPowerController? _power;     // lot 22 : puissance à la molette (§7.16)
    private readonly FavoritesService? _favorites;  // §7.17 : épinglage dans la palette

    /// <summary>Ordre de création : l'index 0 est la plus ancienne.</summary>
    private readonly List<NoteBubbleWindow> _bubbles = new();

    /// <summary>§7.14.6 — relais de l'étape en cours d'une bulle vers le badge. Le
    /// gestionnaire ne connaît pas le badge (et n'a pas à le connaître) : il fait suivre,
    /// App câble.</summary>
    public event Action<string?>? ActivityChanged;

    public NoteBubbleManager(Logger log, SettingsService settings, TextInjector injector,
                             DictationBroker? broker = null, AiRewriteService? ai = null,
                             ActionService? actions = null, AiPowerController? power = null,
                             FavoritesService? favorites = null)
    {
        _log = log;
        _settings = settings;
        _injector = injector;
        _broker = broker;
        _ai = ai;
        _actions = actions;
        _power = power;
        _favorites = favorites;
    }

    /// <summary>
    /// Affiche une bulle portant le texte final. Retourne false si rien n'a pu
    /// être affiché — l'appelant retombe alors sur la notification (§7.9.1).
    ///
    /// <paramref name="aiBanner"/> (§7.13.4, lot 21) marque une bulle dont le texte
    /// ARRIVE d'un service en ligne, au lieu d'y être passé après coup par le bouton IA :
    /// c'est le cas de la retouche de sélection. Null pour une dictée ordinaire, qui
    /// n'a jamais quitté la machine.
    /// </summary>
    /// <param name="brand">§7.18.11 — la marque du prestataire qui a répondu, FIGÉE au
    /// moment de l'appel, ou <c>null</c> quand rien n'est sorti de la machine. Elle ne suit
    /// pas <paramref name="aiBanner"/> : une dictée simplement CORRIGÉE (§7.15) garde son
    /// bandeau « TRANSCRIPTION PRÊTE » et porte pourtant la marque, parce que son texte est
    /// bel et bien passé chez un tiers.</param>
    public bool Show(string text, double audioSeconds = 0, string? aiBanner = null,
                     ProviderBrand? brand = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;

        try
        {
            EnforceCap();

            var bubble = new NoteBubbleWindow(_log, _settings, _injector, _broker, _ai,
                                              _actions, text, audioSeconds, aiBanner, _power,
                                              _favorites, brand);
            // §7.12.5, piège n°1 : une retouche change la hauteur de la bulle. Sans ce
            // reflux, elle déborde vers le bas et chevauche ses voisines — exactement le
            // défaut qui avait imposé le toast superposé au §7.9.7.
            bubble.LayoutChanged += _ => Layout();
            bubble.ActivityChanged += label => ActivityChanged?.Invoke(label);
            bubble.Closed += (_, _) =>
            {
                // Fermer une bulle en pleine action doit libérer le badge : sans cela il
                // resterait sur « Exécution… » indéfiniment, sans rien derrière.
                ActivityChanged?.Invoke(null);
                _bubbles.Remove(bubble);
                Layout();   // reflux des bulles restantes (§7.9.6)
                // La plus récente survivante reprend l'aura entretenue.
                if (_bubbles.Count > 0) MakeNewest(_bubbles[^1]);
            };

            // Affichée à opacité 0 puis mesurée : SizeToContent="Height" ne donne
            // une ActualHeight utilisable qu'après une passe de layout.
            bubble.Show();
            bubble.UpdateLayout();

            // §7.11.3 : une seule aura entretenue à l'écran — celle de la nouvelle
            // venue. Les précédentes retombent à une lueur figée. Sans cette règle,
            // cinq bulles ouvertes feraient tourner cinq flous en continu.
            foreach (var older in _bubbles)
            {
                older.IsNewest = false;
                older.SetLiving(false);
            }
            _bubbles.Add(bubble);

            Layout();
            bubble.FadeIn();
            _log.Info($"Bulle de note affichée ({text.Length} caractères, {_bubbles.Count} à l'écran).");
            return true;
        }
        catch (Exception ex)
        {
            // §13 : une bulle qui échoue ne doit jamais casser la fin de session.
            _log.Error("Affichage d'une bulle de note impossible", ex);
            return false;
        }
    }

    private static void MakeNewest(NoteBubbleWindow bubble)
    {
        bubble.IsNewest = true;
        bubble.SetLiving(true);
    }

    /// <summary>§9.4 (correction C-1) — repousse l'opacité du matériau sur toutes les bulles
    /// à l'écran quand le réglage change, au même moment que le badge.</summary>
    public void RefreshAppearance()
    {
        foreach (var bubble in _bubbles) bubble.RefreshAppearance();
    }

    public void CloseAll()
    {
        foreach (var bubble in _bubbles.ToArray())
        {
            try { bubble.Close(); } catch { /* best-effort à l'arrêt */ }
        }
        _bubbles.Clear();
    }

    /// <summary>§7.9.6 : plafond sur le nombre TOTAL de bulles, détachées comprises.
    /// Cède la plus ancienne non détachée, à défaut la plus ancienne tout court —
    /// son texte reste dans l'historique (§10.2).
    ///
    /// §7.12.5, piège n°4 : une bulle OCCUPÉE (dictée d'instruction ou appel API en
    /// cours) est protégée au même titre qu'une bulle détachée. Sans cela, démarrer
    /// une nouvelle dictée pendant une retouche fermait la bulle qu'on était en train
    /// de retoucher — l'utilisateur attend un résultat dessus.</summary>
    private void EnforceCap()
    {
        int max = SettingsBounds.ClampMaxVisible(_settings.Current.Bubble.MaxVisible);
        while (_bubbles.Count >= max)
        {
            var victim = _bubbles.FirstOrDefault(b => !b.IsDetached && !b.IsBusy)
                         ?? _bubbles.FirstOrDefault(b => !b.IsBusy);

            // §7.14.7, piège 11 : le repli `?? _bubbles[0]` fermait une bulle OCCUPÉE
            // dès que toutes l'étaient — défaut relevé à l'audit du lot 19. Le plafond
            // est cosmétique ; perdre une action en cours d'exécution ne l'est pas.
            if (victim is null)
            {
                _log.Info($"Plafond de {max} bulles atteint, mais toutes sont occupées — " +
                          "dépassement toléré le temps qu'elles se terminent.");
                return;
            }

            _log.Info($"Plafond de {max} bulles atteint — fermeture de la plus ancienne " +
                      "(texte conservé dans l'historique).");
            _bubbles.Remove(victim);   // retrait avant Close() : le handler Closed relayerait
            victim.Close();
        }
    }

    /// <summary>Empilement vertical en bas à droite, la plus récente en bas.
    /// Les bulles détachées (§7.9.4) sont ignorées et gardent leur position.</summary>
    private void Layout()
    {
        var area = SystemParameters.WorkArea;
        const double inset = NoteBubbleWindow.ShadowInset;
        double bottom = area.Bottom - ScreenMargin;   // bord VISUEL bas de la pile

        for (int i = _bubbles.Count - 1; i >= 0; i--)
        {
            var bubble = _bubbles[i];
            if (bubble.IsDetached) continue;

            double height = bubble.ActualHeight > 0 ? bubble.ActualHeight : bubble.Height;
            if (double.IsNaN(height) || height <= 0) height = 128;   // secours avant mesure

            double visualHeight = Math.Max(0, height - 2 * inset);
            double visualTop = bottom - visualHeight;
            bubble.Top = visualTop - inset;
            bubble.Left = area.Right - ScreenMargin + inset - bubble.Width;
            bottom = visualTop - BubbleGap;
        }
    }
}
