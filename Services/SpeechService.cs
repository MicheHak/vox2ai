// Services/SpeechService.cs — la réponse d'une question lue à voix haute (§7.20, lot 30).
//
// Un POST de plus sur le transport du §7.18.4 (`/audio/speech` au lieu de
// `/chat/completions`), la même clé, le même compte : cette section n'ajoute AUCUN
// destinataire (§7.20.6). Elle ne lit QUE la réponse d'une question dictée (§7.13.7) —
// jamais une retouche, jamais une correction, jamais une dictée (§7.20.7).
//
// Tout y est FAIL-OPEN et silencieux (§7.20.4) : la réponse est déjà dans la bulle, et
// l'échec de sa lecture ne doit jamais ressembler à l'échec de la question.
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using VoxLocal.Models;

namespace VoxLocal.Services;

/// <summary>
/// §7.20 — lit à voix haute la réponse d'une question dictée, quand et seulement quand
/// <see cref="ShouldSpeak"/> l'autorise.
/// </summary>
public sealed class SpeechService : IDisposable
{
    /// <summary>§7.20.4 — le modèle de synthèse, EN DUR, et c'est une exception assumée au
    /// §7.18.6. La règle y vise les catalogues de CONVERSATION, qui bougent et que
    /// l'utilisateur arbitre à la molette ; ici il n'y a rien à arbitrer. Vérifié sur la
    /// documentation du fournisseur le 02/09/2026. S'il disparaît, l'appel échoue et la
    /// voix se tait — le comportement voulu de toute façon.</summary>
    internal const string Model = "gpt-4o-mini-tts";

    /// <summary>§7.20.4 — la voix historique de l'endpoint. Aucun réglage : l'utilisateur a
    /// demandé une voix, pas un studio (§7.20.7, hors périmètre).</summary>
    internal const string Voice = "alloy";

    /// <summary>
    /// §7.20.4 — PCM <b>brut</b>, ni WAV ni MP3, et les deux refus sont argumentés.
    ///
    /// <para>Pas de MP3 : il dépend d'un ACM installé sur la machine.</para>
    ///
    /// <para>Pas de WAV, et c'est du VÉCU (Annexe D 178, journal du 02/09/2026 à 17:03:47) :
    /// l'endpoint écrit son audio <b>en flux</b>, donc son en-tête RIFF porte une taille de
    /// bloc <c>data</c> provisoire — la vraie n'est pas connue quand l'en-tête part.
    /// <c>WaveFileReader</c> en tire une longueur invalide et lève
    /// <c>ArgumentOutOfRangeException</c> ; le fail-open du §7.20.4 avalait l'exception, et
    /// la fonctionnalité était TOTALEMENT muette avec un journal parfaitement normal
    /// jusqu'à cette ligne.</para>
    ///
    /// <para>Le PCM brut supprime la classe entière de défauts : <b>il n'y a pas
    /// d'en-tête</b>, donc rien à mal lire. Le format n'est plus deviné, il est
    /// <see cref="PcmFormat"/> — porté ici, en dur, parce que c'est celui que le
    /// fournisseur documente pour ce format de sortie.</para>
    ///
    /// <para>Le prix reste le même qu'en WAV, et il est réel : ~48 Ko par seconde de
    /// parole, de l'ordre du méga-octet pour une réponse de trente secondes. C'est le
    /// premier levier si la latence gêne — mais le MP3 rendrait un ACM obligatoire.</para>
    /// </summary>
    internal const string ResponseFormat = "pcm";

    /// <summary>§7.20.4 — le format du PCM rendu par l'endpoint, vérifié sur la
    /// documentation du fournisseur le 02/09/2026 : 24 kHz, 16 bits signés, petit-boutiste,
    /// MONO. Rien ici ne se déduit des octets reçus — un format porté est un format qui ne
    /// peut pas être mal lu.</summary>
    internal static WaveFormat PcmFormat => new(24_000, 16, 1);

    /// <summary>
    /// §7.20.4 — au-delà, on ne lit RIEN. L'endpoint refuse les entrées trop longues, et
    /// une réponse coupée au milieu d'une phrase serait pire que le silence : le texte
    /// entier est déjà dans la bulle, où on le lit des yeux. Ne jamais tronquer, c'est la
    /// règle du §7.13.3, appliquée ici à la lecture.
    /// </summary>
    internal const int MaxCharacters = 4000;

    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly CredentialStore _credentials;
    private readonly HttpMessageHandler? _handler;

    private readonly object _clientGate = new();
    private HttpClient? _client;

    private readonly object _playGate = new();
    private volatile bool _disposed;
    private WaveOutEvent? _sortie;
    private WaveStream? _lecteur;
    private MemoryStream? _flux;

    public SpeechService(Logger log, SettingsService settings, CredentialStore credentials,
        HttpMessageHandler? handler = null)
    {
        _log = log;
        _settings = settings;
        _credentials = credentials;
        _handler = handler;
    }

    // ─── Les décisions : des fonctions PURES (§7.20.3) ───────────────────────

    /// <summary>
    /// §7.20.3 — faut-il lire la réponse à voix haute ? Cinq termes, tous nécessaires, et
    /// deux entrées seulement : les réglages et « une clé existe-t-elle ».
    ///
    /// <para>Le réglage n'est JAMAIS lu seul : masquer une case dans les Paramètres ne la
    /// remet pas à <c>false</c> dans le fichier, si bien qu'un utilisateur qui coche sous
    /// OpenAI puis bascule vers Mistral garderait un <c>true</c> que plus rien n'affiche.
    /// C'est la capacité — donc le COUPLE prestataire + préréglage — qui tranche
    /// (§7.20.1, Annexe D 177).</para>
    ///
    /// <para>Aucune exception « boucle locale » ici, contrairement à
    /// <see cref="OpenAiCompatProvider.IsUsable"/> : le préréglage OpenAI fixe la base URL
    /// à api.openai.com, où une requête sans clé n'est jamais un choix.</para>
    ///
    /// <para>Pure, et c'est la doctrine du §7.15 (Annexe D 92-93) : ce qui déclenche un
    /// envoi réseau se décide sans clé, sans magasin et sans réseau. Le second paramètre
    /// est un BOOLÉEN — jamais la clé elle-même.</para>
    /// </summary>
    internal static bool ShouldSpeak(AiSettings ai, bool hasKey)
        => ai.Enabled
           && string.Equals(ai.Provider, OpenAiCompatProvider.ProviderId, StringComparison.Ordinal)
           && SettingsBounds.CompatPresetSupportsSpeech(ai.Compat.Preset)
           && ai.Compat.SpeakAnswer
           && hasKey;

    /// <summary>
    /// §7.20.4 — l'URL d'appel à partir de la base saisie, jumelle de
    /// <see cref="OpenAiCompatProvider.BuildEndpoint"/> et pour le même piège : la barre
    /// finale, que l'utilisateur colle une fois sur deux, fait répondre 404 en double
    /// slash. Une base vide rend une chaîne vide — un prestataire non configuré, pas une
    /// erreur : <see cref="ShouldSpeak"/> a déjà tranché ailleurs.
    /// </summary>
    internal static string BuildSpeechEndpoint(string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) return "";
        var normalisee = baseUrl.Trim().TrimEnd('/');
        return normalisee.Length == 0 ? "" : normalisee + "/audio/speech";
    }

    /// <summary>
    /// §7.20.4 — le corps de la requête, et rien de plus : le modèle, le texte, la voix, le
    /// format. Aucune vitesse, aucune consigne de ton — ce sont les hors-périmètre du
    /// §7.20.7, et un champ qu'aucun réglage ne commande n'a pas à figurer dans le corps.
    /// </summary>
    internal static string BuildSpeechBody(string text)
    {
        using var flux = new MemoryStream();
        using (var ecrivain = new Utf8JsonWriter(flux))
        {
            ecrivain.WriteStartObject();
            ecrivain.WriteString("model", Model);
            ecrivain.WriteString("input", text);
            ecrivain.WriteString("voice", Voice);
            ecrivain.WriteString("response_format", ResponseFormat);
            ecrivain.WriteEndObject();
        }
        return Encoding.UTF8.GetString(flux.ToArray());
    }

    /// <summary>§7.20.3 — la lecture est-elle armée MAINTENANT ? Le pendant impur de
    /// <see cref="ShouldSpeak"/> : lui seul touche le magasin de clés.</summary>
    public bool IsEnabled => ShouldSpeak(
        _settings.Current.Ai, _credentials.HasKey(OpenAiCompatProvider.ProviderId));

    // ─── L'appel (§7.20.4) ───────────────────────────────────────────────────

    /// <summary>
    /// §7.20 — lit la réponse. Ne lève JAMAIS et ne rend rien : un échec se journalise et
    /// se tait (§7.20.4). Il appartient à l'appelant d'avoir posé la réponse en bulle
    /// AVANT d'appeler — la lecture est un épiphénomène de la remise, jamais une condition
    /// d'icelle (§7.20.7).
    /// </summary>
    public async Task SpeakAsync(string text, CancellationToken ct)
    {
        if (_disposed) return;   // extinction en cours : plus rien ne part, plus rien ne joue
        if (string.IsNullOrWhiteSpace(text)) return;
        if (!IsEnabled) return;

        if (text.Length > MaxCharacters)
        {
            // §13 : une longueur, jamais le texte.
            _log.Info($"§7.20.4 : réponse de {text.Length} caractères — trop longue pour être " +
                      $"lue (plafond {MaxCharacters}), lecture ignorée.");
            return;
        }

        var adresse = BuildSpeechEndpoint(_settings.Current.Ai.Compat.BaseUrl);
        if (adresse.Length == 0) return;

        var cle = _credentials.Load(OpenAiCompatProvider.ProviderId);
        if (string.IsNullOrWhiteSpace(cle)) return;   // ShouldSpeak l'a vu, la clé a pu partir depuis

        var wav = await FetchAsync(text, adresse, cle, ct).ConfigureAwait(false);
        if (wav is null || wav.Length == 0) return;

        _log.Info($"§7.20 : lecture de {wav.Length / 1024} Ko de synthèse.");
        Jouer(wav);
    }

    /// <summary>
    /// §7.20.4 — l'aller-retour HTTP, et rien d'autre : ni décision, ni périphérique audio.
    /// Extraite de <see cref="SpeakAsync"/> pour être TESTABLE — un `HttpMessageHandler` à
    /// réponses préenregistrées suffit alors à prouver l'adresse, l'en-tête d'autorisation
    /// et le corps envoyés, ce qu'aucun test ne pourrait faire si l'appel se terminait par
    /// l'ouverture d'une carte son.
    ///
    /// <para>Rend <c>null</c> à la moindre difficulté : c'est le fail-open du §7.20.4, et
    /// l'appelant n'a ainsi qu'un seul cas à traiter.</para>
    /// </summary>
    internal async Task<byte[]?> FetchAsync(string text, string adresse, string cle,
        CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(_settings.Current.Ai.TimeoutSeconds));

            using var requete = new HttpRequestMessage(HttpMethod.Post, adresse)
            {
                Content = new StringContent(BuildSpeechBody(text), Encoding.UTF8, "application/json"),
            };
            requete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cle.Trim());

            _log.Info($"§7.20 : lecture de la réponse demandée ({text.Length} caractères).");
            using var http = await Client()
                .SendAsync(requete, HttpCompletionOption.ResponseContentRead, cts.Token)
                .ConfigureAwait(false);

            if (!http.IsSuccessStatusCode)
            {
                // §7.20.4 : fail-open. Le CODE suffit au diagnostic, le corps n'est pas lu
                // — même discipline qu'au §7.13.9, pour la même raison (§13).
                _log.Warn($"§7.20.4 : synthèse refusée (code {(int)http.StatusCode}) — silence.");
                return null;
            }

            var wav = await http.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
            if (wav.Length == 0) _log.Warn("§7.20.4 : synthèse vide — silence.");
            return wav;
        }
        catch (OperationCanceledException)
        {
            // Échap de l'appelant ou délai dépassé : dans les deux cas, on se tait.
            _log.Info("§7.20.4 : synthèse abandonnée (annulation ou délai) — silence.");
            return null;
        }
        catch (Exception ex)
        {
            _log.Warn("§7.20.4 : synthèse impossible — silence.", ex);
            return null;
        }
    }

    /// <summary>
    /// §7.20.5 — armé par <see cref="Suspend"/> dès l'entrée en <c>Listening</c>, désarmé au
    /// retour à <c>Idle</c>. Volatile parce qu'il est écrit depuis le fil d'interface et lu
    /// depuis la continuation d'un appel réseau.
    /// </summary>
    private volatile bool _suspendu;


    /// <summary>
    /// §7.20.5 — le micro s'ouvre : on coupe la lecture en cours et on interdit d'en
    /// démarrer une jusqu'à <see cref="Resume"/>. Non négociable : avec l'AGC ×15 (§5.3) et
    /// le VAD (§5.4), un haut-parleur qui récite pendant que le micro est ouvert fait
    /// transcrire à VoxLocal sa propre voix — et la session ne se termine plus, le silence
    /// de 2 s n'arrivant jamais.
    /// </summary>
    public void Suspend()
    {
        _suspendu = true;
        Stop();
    }

    /// <summary>§7.20.5 — retour à <c>Idle</c> : une lecture redevient possible.</summary>
    public void Resume() => _suspendu = false;

    /// <summary>
    /// §7.20.8 — la lecture commence (<c>true</c>) ou s'achève (<c>false</c>), quelle que
    /// soit la cause : fin naturelle, Échap, dictée, extinction. C'est ce qui permet à
    /// l'application de poser Échap et l'incrustation du badge PENDANT la lecture, et de
    /// les retirer aussitôt après — sans sonder, et sans que le service connaisse ni les
    /// hooks ni les fenêtres.
    ///
    /// <para>Levé <b>hors du verrou</b> de lecture, délibérément : un abonné qui
    /// rappellerait <see cref="Stop"/> depuis son gestionnaire ré-entrerait sinon dans la
    /// section critique au pire moment. L'abonné marshale de son côté (C6, Annexe D 149).</para>
    /// </summary>
    public event Action<bool>? SpeakingChanged;

    // ─── La lecture audio ────────────────────────────────────────────────────

    /// <summary>
    /// Un WAV en mémoire, joué par NAudio. Le flux n'atteint JAMAIS le disque (§7.20.6) :
    /// il vit le temps de la lecture, puis disparaît.
    /// </summary>
    private void Jouer(byte[] wav)
    {
        bool demarree = false;
        lock (_playGate)
        {
            // §7.20.5 — la garde se relit ICI, sous le verrou, et pas seulement avant
            // l'appel : entre le contrôle de l'appelant et cette ligne, `Suspend` a pu
            // passer sur le fil d'interface. Sans cette seconde lecture, le micro
            // s'ouvrirait et la voix démarrerait juste après — exactement le larsen que
            // toute la section existe pour empêcher. Le coût est une comparaison.
            if (_suspendu)
            {
                _log.Info("§7.20.5 : dictée démarrée pendant la synthèse — lecture abandonnée.");
                return;
            }

            LibererSousVerrou();

            var flux = new MemoryStream(wav, writable: false);
            WaveStream? lecteur = null;
            WaveOutEvent? sortie = null;
            try
            {
                // Aucun en-tête à analyser : les octets SONT les échantillons, et le format
                // vient de nous (§7.20.4, Annexe D 178).
                lecteur = new RawSourceWaveStream(flux, PcmFormat);
                var s = new WaveOutEvent();
                sortie = s;
                s.Init(lecteur);
                // Fin naturelle : on rend le périphérique. Le contrôle d'identité évite
                // qu'une lecture terminée ne libère celle qui lui a succédé.
                s.PlaybackStopped += (_, _) => LibererSi(s);
                s.Play();

                _flux = flux;
                _lecteur = lecteur;
                _sortie = s;
                demarree = true;
            }
            catch (Exception ex)
            {
                // §7.20.4 : périphérique absent, WAV illisible — on se tait.
                _log.Warn("§7.20.4 : lecture audio impossible — silence.", ex);
                sortie?.Dispose();
                lecteur?.Dispose();
                flux.Dispose();
            }
        }

        if (demarree) SpeakingChanged?.Invoke(true);
    }

    /// <summary>§7.20.5 — coupe la lecture en cours, s'il y en a une. Idempotent : appelable
    /// depuis Échap, une dictée qui démarre ou l'extinction, sans que l'appelant ait à
    /// savoir si quelque chose jouait.</summary>
    public void Stop()
    {
        bool arretee;
        lock (_playGate)
        {
            arretee = _sortie is not null;
            LibererSousVerrou();
        }

        if (arretee) SpeakingChanged?.Invoke(false);
    }

    private void LibererSi(WaveOutEvent sortie)
    {
        lock (_playGate)
        {
            // Une lecture plus récente a pris la main : ce n'est plus à celle-ci de libérer.
            if (!ReferenceEquals(_sortie, sortie)) return;
            LibererSousVerrou();
        }

        SpeakingChanged?.Invoke(false);
    }

    /// <summary>
    /// §7.20.8 — libère le périphérique et le flux. Les champs sont détachés <b>avant</b>
    /// toute libération, et ce n'est pas du style : <c>Stop()</c> peut notifier
    /// <c>PlaybackStopped</c>, qui rappelle <see cref="LibererSi"/> ; le verrou étant
    /// ré-entrant pour le même fil, seul le contrôle d'identité arrête la récursion — et il
    /// ne peut le faire que si <c>_sortie</c> est DÉJÀ détaché. Écrit ainsi, le cas est
    /// impossible par construction plutôt que par pari sur les entrailles de NAudio.
    /// </summary>
    private void LibererSousVerrou()
    {
        var sortie = _sortie;
        var lecteur = _lecteur;
        var flux = _flux;
        _sortie = null;
        _lecteur = null;
        _flux = null;

        if (sortie is not null)
        {
            // `Stop()` sur une sortie déjà arrêtée est sans effet, mais NAudio peut lever
            // si le périphérique a disparu sous nos pieds (débranchement d'un casque USB) :
            // la libération ne doit jamais faire échouer ce qui l'a demandée.
            try { sortie.Stop(); } catch (Exception ex) { _log.Warn("§7.20.5 : arrêt audio", ex); }
            sortie.Dispose();
        }
        lecteur?.Dispose();
        flux?.Dispose();
    }

    // ─── Le transport ────────────────────────────────────────────────────────

    /// <summary>Un client pour tout le service, même raison qu'au §7.18.4 : en construire
    /// un par appel épuise les ports éphémères. <c>Timeout</c> infini, chaque appel tenant
    /// SON délai par <see cref="CancellationTokenSource.CancelAfter(TimeSpan)"/>.</summary>
    private HttpClient Client()
    {
        lock (_clientGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_client is not null) return _client;
            var client = _handler is null ? new HttpClient() : new HttpClient(_handler, disposeHandler: false);
            client.Timeout = Timeout.InfiniteTimeSpan;
            _client = client;
            return client;
        }
    }

    public void Dispose()
    {
        // Posé AVANT l'arrêt : un `SpeakAsync` en vol pendant l'extinction ne doit ni
        // rouvrir un client HTTP (qui ne serait plus jamais libéré), ni rendre la parole
        // à un périphérique qu'on vient de fermer.
        _disposed = true;
        Stop();
        lock (_clientGate)
        {
            _client?.Dispose();
            _client = null;
        }
    }
}
