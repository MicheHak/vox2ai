// Services/SpeechService.cs — la réponse d'une question lue à voix haute (§7.20, lot 30).
//
// Un POST de plus sur le transport du §7.18.4 (`/audio/speech` au lieu de
// `/chat/completions`), la même clé, le même compte : cette section n'ajoute AUCUN
// destinataire (§7.20.6). Elle ne lit QUE la réponse d'une question dictée (§7.13.7) —
// jamais une retouche, jamais une correction, jamais une dictée (§7.20.7).
//
// L'audio est joué EN DIFFUSION CONTINUE (§7.20.9) : la voix démarre sur les premiers
// octets reçus, pas à la fin de la synthèse.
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
    /// d'en-tête</b>, donc rien à mal lire. Il est aussi le seul format qu'on puisse jouer
    /// <b>au fil de l'eau</b> sans rien décoder (§7.20.9) — un choix fait contre un défaut,
    /// et qui se trouve être la condition de la fonctionnalité suivante.</para>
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

    /// <summary>
    /// §7.20.9 — ce qu'on met de côté avant de lancer la carte son. 300 ms : assez pour
    /// absorber un hoquet de liaison sans que la voix hoquette, assez peu pour ne pas
    /// reconstituer l'attente qu'on vient de supprimer.
    ///
    /// <para>Le compromis est réel et se règle ici, en un seul endroit : plus court, la voix
    /// démarre plus tôt mais un à-coup se traduit par un blanc au milieu d'un mot ; plus
    /// long, on rend au décalage ce qu'on venait de lui prendre.</para>
    /// </summary>
    internal static readonly TimeSpan PreRoll = TimeSpan.FromMilliseconds(300);

    /// <summary>§7.20.9 — capacité du tampon de lecture. La synthèse arrive plus vite que le
    /// temps réel : sans plafond, une réponse de quatre minutes tiendrait entièrement en
    /// mémoire. Dix secondes suffisent à absorber l'avance, et la boucle de réception
    /// s'étrangle d'elle-même au-delà.</summary>
    private static readonly TimeSpan BufferCapacity = TimeSpan.FromSeconds(10);

    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly CredentialStore _credentials;
    private readonly HttpMessageHandler? _handler;

    private readonly object _clientGate = new();
    private HttpClient? _client;

    private readonly object _playGate = new();
    private volatile bool _disposed;
    private WaveOutEvent? _sortie;

    /// <summary>§7.20.9 — de quoi interrompre la boucle de RÉCEPTION, pas seulement la carte
    /// son : en diffusion continue, arrêter la lecture sans arrêter le téléchargement
    /// laisserait une requête vivante alimenter un tampon que plus personne n'écoute.</summary>
    private CancellationTokenSource? _lectureCts;

    /// <summary>
    /// §7.20.5 — armé par <see cref="Suspend"/> dès l'entrée en <c>Listening</c>, désarmé au
    /// retour à <c>Idle</c>. Volatile parce qu'il est écrit depuis le fil d'interface et lu
    /// depuis la continuation d'un appel réseau.
    /// </summary>
    private volatile bool _suspendu;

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

    /// <summary>§7.20.4 — la requête complète, montée à partir du seul triplet (texte,
    /// adresse, clé). Extraite pour rester testable sans réseau ni carte son : c'est elle
    /// qui porte l'adresse, le <c>Bearer</c> et le corps, donc tout ce qu'un test doit
    /// pouvoir épingler.</summary>
    internal static HttpRequestMessage BuildRequest(string text, string adresse, string cle)
    {
        var requete = new HttpRequestMessage(HttpMethod.Post, adresse)
        {
            Content = new StringContent(BuildSpeechBody(text), Encoding.UTF8, "application/json"),
        };
        requete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cle.Trim());
        return requete;
    }

    /// <summary>§7.20.3 — la lecture est-elle armée MAINTENANT ? Le pendant impur de
    /// <see cref="ShouldSpeak"/> : lui seul touche le magasin de clés.</summary>
    public bool IsEnabled => ShouldSpeak(
        _settings.Current.Ai, _credentials.HasKey(OpenAiCompatProvider.ProviderId));

    // ─── L'appel (§7.20.4, §7.20.9) ──────────────────────────────────────────

    /// <summary>
    /// §7.20 — lit la réponse. Ne lève JAMAIS et ne rend rien : un échec se journalise et
    /// se tait (§7.20.4). Il appartient à l'appelant d'avoir posé la réponse en bulle
    /// AVANT d'appeler — la lecture est un épiphénomène de la remise, jamais une condition
    /// d'icelle (§7.20.7).
    /// </summary>
    public async Task SpeakAsync(string text, CancellationToken ct)
    {
        if (_disposed) return;   // extinction en cours : plus rien ne part, plus rien ne joue
        if (_suspendu) return;   // §7.20.5 : le micro est ouvert, on ne demande même pas
        if (string.IsNullOrWhiteSpace(text)) return;
        if (!IsEnabled) return;

        if (text.Length > MaxCharacters)
        {
            // §13 : une longueur, jamais le texte.
            _log.Info($"§7.20.4 : réponse de {text.Length} caractères — trop longue pour être " +
                      $"lue (plafond {MaxCharacters}), lecture ignorée.");
            return;
        }

        // §7.18.4.1 (audit Astra, AST-11) : le MÊME invariant que le transport de la
        // retouche, sur le même champ d'adresse — cet appel-ci emporte la clé API et le
        // TEXTE de la réponse. Le refus se prononce avant tout envoi ; le journal ne
        // répète pas l'adresse (§13).
        var baseUrl = _settings.Current.Ai.Compat.BaseUrl;
        if (!SettingsBounds.IsSafeCompatBaseUrl(baseUrl))
        {
            if (!string.IsNullOrWhiteSpace(baseUrl))
                _log.Warn("§7.20.4 : adresse du service refusée (§7.18.4.1) — lecture ignorée.");
            return;
        }
        var adresse = BuildSpeechEndpoint(baseUrl);
        if (adresse.Length == 0) return;

        var cle = _credentials.Load(OpenAiCompatProvider.ProviderId);
        if (string.IsNullOrWhiteSpace(cle)) return;   // ShouldSpeak l'a vu, la clé a pu partir depuis

        await StreamAsync(text, adresse, cle, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// §7.20.9 — l'appel ET la lecture, en DIFFUSION CONTINUE. La voix démarre dès que
    /// <see cref="PreRoll"/> d'audio est en tampon, et non à la fin de la synthèse : sur la
    /// mesure du 02/09/2026, l'attente passe d'environ 1,35 s à quelques centaines de
    /// millisecondes, parce que l'essentiel du délai était du temps de GÉNÉRATION chez le
    /// fournisseur — pas du transfert (Annexe D 179).
    ///
    /// <para><b>Deux délais distincts, et c'est le point à ne pas simplifier</b> : le délai
    /// configuré (§7.12) couvre l'établissement de la réponse — jusqu'aux EN-TÊTES — et
    /// surtout PAS la diffusion, qui dure aussi longtemps que la parole. Les confondre
    /// couperait toute réponse plus longue que le délai, en plein milieu d'une phrase.</para>
    ///
    /// <para>Rend le nombre d'octets reçus. Ne lève jamais : fail-open du §7.20.4.</para>
    /// </summary>
    internal async Task<long> StreamAsync(string text, string adresse, string cle,
        CancellationToken ct)
    {
        var propre = new CancellationTokenSource();
        lock (_playGate)
        {
            LibererSousVerrou();     // une lecture plus ancienne cède la place
            _lectureCts = propre;
        }

        long total = 0;
        bool demarree = false;
        try
        {
            using var enTetes = CancellationTokenSource.CreateLinkedTokenSource(ct, propre.Token);
            enTetes.CancelAfter(TimeSpan.FromSeconds(_settings.Current.Ai.TimeoutSeconds));
            using var diffusion = CancellationTokenSource.CreateLinkedTokenSource(ct, propre.Token);

            using var requete = BuildRequest(text, adresse, cle);
            _log.Info($"§7.20 : lecture de la réponse demandée ({text.Length} caractères).");

            using var http = await Client()
                .SendAsync(requete, HttpCompletionOption.ResponseHeadersRead, enTetes.Token)
                .ConfigureAwait(false);

            if (!http.IsSuccessStatusCode)
            {
                // §7.20.4 : fail-open. Le CODE suffit au diagnostic, le corps n'est pas lu
                // — même discipline qu'au §7.13.9, pour la même raison (§13).
                _log.Warn($"§7.20.4 : synthèse refusée (code {(int)http.StatusCode}) — silence.");
                return 0;
            }

            var tampon = new BufferedWaveProvider(PcmFormat)
            {
                BufferDuration = BufferCapacity,
                // Silence plutôt qu'arrêt quand le tampon se vide : un à-coup de liaison ne
                // doit pas terminer la lecture. La fin est décidée ici, pas par NAudio.
                ReadFully = true,
                DiscardOnBufferOverflow = false,
            };

            int seuil = (int)(PcmFormat.AverageBytesPerSecond * PreRoll.TotalSeconds);
            var morceau = new byte[8192];

            using var flux = await http.Content.ReadAsStreamAsync(diffusion.Token).ConfigureAwait(false);
            while (true)
            {
                int lu = await flux.ReadAsync(morceau, diffusion.Token).ConfigureAwait(false);
                if (lu == 0) break;
                total += lu;

                // Étranglement : la synthèse arrive plus vite que le temps réel, on ne
                // télécharge donc pas plus vite que la carte son ne consomme.
                while (tampon.BufferedBytes + lu > tampon.BufferLength - morceau.Length)
                    await Task.Delay(50, diffusion.Token).ConfigureAwait(false);

                tampon.AddSamples(morceau, 0, lu);

                if (!demarree && tampon.BufferedBytes >= seuil)
                {
                    demarree = Demarrer(tampon);
                    if (!demarree) return total;   // périphérique refusé, ou micro rouvert
                }
            }

            // Réponse plus courte que le pré-remplissage : on la joue quand même.
            if (!demarree && total > 0) demarree = Demarrer(tampon);
            if (!demarree) return total;

            _log.Info($"§7.20 : {total / 1024} Ko de synthèse reçus, lecture en cours.");

            // Fin RÉELLE : le tampon rend du silence quand il est vide (ReadFully), donc
            // NAudio ne s'arrêtera jamais de lui-même — c'est à nous de constater la fin.
            while (tampon.BufferedBytes > 0)
                await Task.Delay(100, diffusion.Token).ConfigureAwait(false);

            return total;
        }
        catch (OperationCanceledException)
        {
            // Échap, dictée qui démarre, délai dépassé : dans tous les cas, on se tait.
            _log.Info("§7.20.4 : lecture interrompue (annulation ou délai) — silence.");
            return total;
        }
        catch (Exception ex)
        {
            _log.Warn("§7.20.4 : lecture impossible — silence.", ex);
            return total;
        }
        finally
        {
            // Rend le périphérique et lève SpeakingChanged(false) si quelque chose jouait.
            // Appelé sur TOUTES les sorties, y compris la nominale : sans lui, la carte son
            // resterait ouverte à jouer du silence après la dernière syllabe.
            Stop();
            propre.Dispose();
        }
    }

    // ─── Le demi-duplex (§7.20.5) ────────────────────────────────────────────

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
    /// §7.20.9 — ouvre la carte son sur le tampon qu'alimente la boucle de réception. Le
    /// contrôle de <c>_suspendu</c> se fait ICI, sous le verrou, et pas seulement à
    /// l'entrée : entre la décision d'appeler et cette ligne, le micro a pu s'ouvrir
    /// (§7.20.5).
    /// </summary>
    private bool Demarrer(IWaveProvider source)
    {
        lock (_playGate)
        {
            if (_suspendu || _disposed)
            {
                _log.Info("§7.20.5 : dictée démarrée pendant la synthèse — lecture abandonnée.");
                return false;
            }
            try
            {
                var s = new WaveOutEvent();
                s.Init(source);
                s.Play();
                _sortie = s;
            }
            catch (Exception ex)
            {
                // §7.20.4 : périphérique absent ou occupé — on se tait.
                _log.Warn("§7.20.4 : ouverture de la sortie audio impossible — silence.", ex);
                return false;
            }
        }

        SpeakingChanged?.Invoke(true);
        return true;
    }

    /// <summary>§7.20.5 — coupe la lecture en cours, s'il y en a une, ET la réception qui
    /// l'alimente. Idempotent : appelable depuis Échap, une dictée qui démarre ou
    /// l'extinction, sans que l'appelant ait à savoir si quelque chose jouait.</summary>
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

    /// <summary>
    /// §7.20.9 — libère le périphérique ET annule la réception. Les champs sont détachés
    /// <b>avant</b> toute libération : <c>Stop()</c> de NAudio peut notifier, et un
    /// gestionnaire qui rappellerait ici ne doit rien trouver à libérer une seconde fois.
    /// Le cas est ainsi impossible par construction, plutôt que par pari sur les entrailles
    /// de la bibliothèque.
    /// </summary>
    private void LibererSousVerrou()
    {
        var cts = _lectureCts;
        _lectureCts = null;
        if (cts is not null)
        {
            // Ne jamais laisser une requête vivante alimenter un tampon que plus personne
            // n'écoute : c'est du réseau et de la mémoire pour rien.
            try { cts.Cancel(); } catch (ObjectDisposedException) { /* déjà terminée */ }
        }

        var sortie = _sortie;
        _sortie = null;
        if (sortie is not null)
        {
            // `Stop()` sur une sortie déjà arrêtée est sans effet, mais NAudio peut lever
            // si le périphérique a disparu sous nos pieds (débranchement d'un casque USB) :
            // la libération ne doit jamais faire échouer ce qui l'a demandée.
            try { sortie.Stop(); } catch (Exception ex) { _log.Warn("§7.20.5 : arrêt audio", ex); }
            sortie.Dispose();
        }
    }

    // ─── Le transport ────────────────────────────────────────────────────────

    /// <summary>Un client pour tout le service, même raison qu'au §7.18.4 : en construire
    /// un par appel épuise les ports éphémères. <c>Timeout</c> infini, chaque appel tenant
    /// SON délai par <see cref="CancellationTokenSource.CancelAfter(TimeSpan)"/> — et, en
    /// diffusion continue, ce délai ne couvre que les en-têtes (§7.20.9).</summary>
    private HttpClient Client()
    {
        lock (_clientGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_client is not null) return _client;
            // §7.18.4.1 : redirections refusées ici aussi — une réponse 3xx ne doit pas
            // rejouer la clé et le texte vers une autre origine.
            var client = _handler is null
                ? new HttpClient(OpenAiCompatProvider.CreateTransportHandler(), disposeHandler: true)
                : new HttpClient(_handler, disposeHandler: false);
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
