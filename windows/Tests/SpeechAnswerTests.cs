// Tests/SpeechAnswerTests.cs — §7.20 (lot 30) : la réponse lue à voix haute.
//
// Ce que ce fichier protège, dans l'ordre d'importance :
//   1. `ShouldSpeak` ne s'ouvre JAMAIS sur un préréglage non vérifié, même avec une clé
//      enregistrée — les cinq préréglages partagent un seul fichier de clé (§7.18.7), et
//      une règle fondée sur « une clé existe » enverrait une clé Mistral à api.openai.com
//      (Annexe D 177). C'est le test de sécurité de la section.
//   2. La capacité est fausse sur le prestataire de référence : Anthropic ne publie pas
//      d'API de synthèse, donc la voix est absente de la configuration PAR DÉFAUT du parc.
//   3. L'adresse et le corps de la requête, littéraux.
//
// Tout est en fonctions pures ou sur des objets de réglages : rien n'atteint le réseau,
// le micro ni un périphérique audio.
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using VoxLocal.Models;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

public class SpeechAnswerTests
{
    /// <summary>Des réglages ARMÉS : les cinq termes de `ShouldSpeak` réunis, sauf ce que
    /// chaque test vient retirer. Sans ce point de départ, un test « faux » passerait pour
    /// la mauvaise raison — un réglage incomplet — et ne prouverait rien de la règle.</summary>
    private static AiSettings Armed()
    {
        var s = Settings.CreateDefault();
        s.Ai.Enabled = true;
        s.Ai.Provider = OpenAiCompatProvider.ProviderId;
        s.Ai.Compat.Preset = "openai";
        s.Ai.Compat.SpeakAnswer = true;
        return s.Ai;
    }

    // ─── 1. Le défaut (§7.20.2) ─────────────────────────────────────────────

    [Fact]
    public void La_lecture_est_decochee_par_defaut()
    {
        var s = Settings.CreateDefault();

        // Deux raisons cumulées : le geste ENVOIE sur le réseau, et il fait du bruit dans
        // une pièce. Un défaut vrai armerait les deux sans que personne ne l'ait demandé.
        Assert.False(s.Ai.Compat.SpeakAnswer);
        Assert.False(SpeechService.ShouldSpeak(s.Ai, hasKey: true));
    }

    // ─── 2. La capacité par préréglage (§7.20.1, §7.18.6) ───────────────────

    [Theory]
    [InlineData("openai", true)]
    [InlineData("mistral", false)]
    [InlineData("groq", false)]
    [InlineData("openrouter", false)]
    [InlineData("ollama", false)]
    [InlineData("custom", false)]
    [InlineData("OpenAI", false)]   // la casse n'est pas une variante : Ordinal, comme partout
    [InlineData("", false)]
    [InlineData(null, false)]
    public void CompatPresetSupportsSpeech_est_vrai_sur_le_seul_prereglage_verifie(
        string? preset, bool expected)
        => Assert.Equal(expected, SettingsBounds.CompatPresetSupportsSpeech(preset));

    // ─── 3. `ShouldSpeak` — les cinq termes (§7.20.3) ───────────────────────

    [Fact]
    public void ShouldSpeak_est_vrai_quand_les_cinq_termes_sont_reunis()
        => Assert.True(SpeechService.ShouldSpeak(Armed(), hasKey: true));

    /// <summary>
    /// LE test de la section (Annexe D 177). Un utilisateur Mistral a bel et bien une clé
    /// dans `credentials-openai-compat.dat` — le MÊME fichier que celui d'OpenAI (§7.18.7).
    /// Une règle écrite « s'il y a une clé, la voix s'active » serait donc vraie ici, et
    /// enverrait **une clé Mistral** dans un en-tête `Authorization` vers api.openai.com.
    /// La discrimination se prouve en retirant le terme `CompatPresetSupportsSpeech` du
    /// code : ce test-ci tombe, aucun autre.
    /// </summary>
    [Theory]
    [InlineData("mistral")]
    [InlineData("groq")]
    [InlineData("openrouter")]
    [InlineData("ollama")]
    [InlineData("custom")]
    public void ShouldSpeak_est_faux_hors_openai_MEME_avec_une_cle(string preset)
    {
        var ai = Armed();
        ai.Compat.Preset = preset;

        Assert.False(SpeechService.ShouldSpeak(ai, hasKey: true));
    }

    [Fact]
    public void ShouldSpeak_est_faux_sur_le_prestataire_de_reference()
    {
        var ai = Armed();
        ai.Provider = AnthropicApiProvider.ProviderId;

        // Le défaut du parc (§7.18.2). Anthropic ne publie aucune API de synthèse : la
        // fonctionnalité est invisible sur la configuration par défaut, et c'est écrit.
        Assert.False(SpeechService.ShouldSpeak(ai, hasKey: true));
    }

    [Fact]
    public void ShouldSpeak_est_faux_sans_cle()
    {
        // Aucune exception « boucle locale » ici, contrairement à `IsUsable` (§7.18.4.2) :
        // le préréglage OpenAI fixe la base URL à api.openai.com.
        Assert.False(SpeechService.ShouldSpeak(Armed(), hasKey: false));
    }

    [Fact]
    public void ShouldSpeak_est_faux_si_la_case_est_decochee()
    {
        var ai = Armed();
        ai.Compat.SpeakAnswer = false;

        Assert.False(SpeechService.ShouldSpeak(ai, hasKey: true));
    }

    [Fact]
    public void ShouldSpeak_est_faux_si_l_IA_est_desactivee()
    {
        var ai = Armed();
        ai.Enabled = false;

        // L'interrupteur maître du §7.12.1 commande TOUT ce qui parle au réseau, la voix
        // comprise : sans lui, cocher la case dans un settings.json bricolé ne suffit pas.
        Assert.False(SpeechService.ShouldSpeak(ai, hasKey: true));
    }

    /// <summary>
    /// §7.20.3 — le cas que la fonction pure existe pour couvrir : la case est cochée dans
    /// `settings.json`, l'utilisateur bascule vers un autre préréglage, et l'onglet ne
    /// montre plus rien qui puisse la décocher. Masquer un contrôle ne remet pas un réglage
    /// à faux : c'est la CAPACITÉ qui doit trancher à l'appel, pas l'affichage.
    /// </summary>
    [Fact]
    public void Un_reglage_reste_a_vrai_dans_le_fichier_mais_ne_parle_plus()
    {
        var s = Settings.CreateDefault();
        s.Ai.Enabled = true;
        s.Ai.Provider = OpenAiCompatProvider.ProviderId;
        s.Ai.Compat.Preset = "openai";
        s.Ai.Compat.SpeakAnswer = true;
        Assert.True(SpeechService.ShouldSpeak(s.Ai, hasKey: true));

        s.Ai.Compat.Preset = "mistral";        // l'utilisateur change de fournisseur

        Assert.True(s.Ai.Compat.SpeakAnswer);  // le fichier n'a pas bougé…
        Assert.False(SpeechService.ShouldSpeak(s.Ai, hasKey: true));   // …et pourtant, silence
    }

    // ─── 4. L'adresse (§7.20.4) ─────────────────────────────────────────────

    [Theory]
    [InlineData("https://api.openai.com/v1", "https://api.openai.com/v1/audio/speech")]
    [InlineData("https://api.openai.com/v1/", "https://api.openai.com/v1/audio/speech")]
    [InlineData("  https://api.openai.com/v1//  ", "https://api.openai.com/v1/audio/speech")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void BuildSpeechEndpoint_normalise_la_barre_finale(string baseUrl, string expected)
        => Assert.Equal(expected, SpeechService.BuildSpeechEndpoint(baseUrl));

    /// <summary>La jumelle du §7.18.4 vise `/chat/completions`, celle-ci `/audio/speech` :
    /// deux endpoints distincts sur la MÊME base, ce qu'un copier-coller inversé casserait
    /// sans qu'aucun autre test ne s'en aperçoive.</summary>
    [Fact]
    public void Les_deux_endpoints_partagent_la_base_et_divergent_au_dernier_segment()
    {
        const string Base = "https://api.openai.com/v1";

        Assert.Equal(Base + "/chat/completions", OpenAiCompatProvider.BuildEndpoint(Base));
        Assert.Equal(Base + "/audio/speech", SpeechService.BuildSpeechEndpoint(Base));
    }

    // ─── 5. Le corps (§7.20.4) ──────────────────────────────────────────────

    [Fact]
    public void BuildSpeechBody_est_litteral()
    {
        // Égalité LITTÉRALE, comme au §7.18.4 : le corps est un contrat avec un service
        // tiers, et un champ ajouté « pour voir » doit faire tomber un test.
        Assert.Equal(
            "{\"model\":\"gpt-4o-mini-tts\",\"input\":\"Bonjour\",\"voice\":\"alloy\"," +
            "\"response_format\":\"pcm\"}",
            SpeechService.BuildSpeechBody("Bonjour"));
    }

    [Fact]
    public void BuildSpeechBody_encode_un_texte_hostile_sans_le_deformer()
    {
        // Une réponse d'IA porte des accents, des guillemets et des sauts de ligne. Le
        // texte est une DONNÉE : il doit ressortir identique du JSON, jamais s'y échapper.
        const string Text = "Il a dit : « c'est \"vrai\" »\nlà, à 100 %.\\fin";

        using var doc = JsonDocument.Parse(SpeechService.BuildSpeechBody(Text));
        Assert.Equal(Text, doc.RootElement.GetProperty("input").GetString());
        Assert.Equal(SpeechService.Model, doc.RootElement.GetProperty("model").GetString());
        Assert.Equal(SpeechService.Voice, doc.RootElement.GetProperty("voice").GetString());
        Assert.Equal(SpeechService.ResponseFormat,
            doc.RootElement.GetProperty("response_format").GetString());
    }

    // ─── 6. La capacité déclarée par les prestataires (§7.18.1) ─────────────

    [Fact]
    public void Les_prestataires_declarent_la_voix_selon_le_prereglage()
    {
        var folder = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var log = TestLog.Create();
            var settings = new SettingsService(log, folder);
            settings.Current.Ai.Enabled = true;
            var keys = new CredentialStore(log, folder);

            var anthropic = new AnthropicApiProvider(log, settings, keys);
            var compat = new OpenAiCompatProvider(log, settings, keys);

            // Un fait, pas une prudence : Anthropic ne publie aucune API de synthèse.
            Assert.False(anthropic.Capabilities.SupportsSpeech);

            // Le compatible recalcule à chaque lecture — le préréglage change dans les
            // Paramètres sans qu'on reconstruise le prestataire (§7.18.4).
            settings.Current.Ai.Compat.Preset = "openai";
            Assert.True(compat.Capabilities.SupportsSpeech);

            settings.Current.Ai.Compat.Preset = "mistral";
            Assert.False(compat.Capabilities.SupportsSpeech);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch { /* best-effort */ }
        }
    }

    // ─── 6 bis. Le transport (§7.20.4) ──────────────────────────────────────

    /// <summary>Un transport à réponses préenregistrées, qui RETIENT ce qui est parti :
    /// le message de requête est libéré dès le retour de l'appel. Même pièce qu'au
    /// §7.18.4 (`OpenAiCompatProviderTests`), et pour la même raison — aucun octet ne
    /// quitte la machine, et il n'existe aucun service à interroger ici.</summary>
    private sealed class FakeTransport : HttpMessageHandler
    {
        private readonly HttpStatusCode _code;
        private readonly byte[] _responseBody;

        public FakeTransport(HttpStatusCode code, byte[]? responseBody = null)
        {
            _code = code;
            _responseBody = responseBody ?? Array.Empty<byte>();
        }

        public Uri? Address { get; private set; }
        public string? Method { get; private set; }
        public string? Authorization { get; private set; }
        public string? Body { get; private set; }
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Address = request.RequestUri;
            Method = request.Method.Method;
            Authorization = request.Headers.Authorization?.ToString();
            Body = request.Content is null
                ? null
                : request.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
            return Task.FromResult(new HttpResponseMessage(_code)
            {
                Content = new ByteArrayContent(_responseBody),
            });
        }
    }

    /// <summary>Un service monté sur un faux transport, dans un dossier jetable : réglages
    /// ARMÉS (les cinq termes de `ShouldSpeak` sauf la clé), magasin vide.</summary>
    private static (SpeechService Voice, string Folder, CredentialStore Keys)
        ServiceWithStore(HttpMessageHandler transport)
    {
        var folder = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var log = TestLog.Create();
        var settings = new SettingsService(log, folder);
        settings.Current.Ai.Enabled = true;
        settings.Current.Ai.Provider = OpenAiCompatProvider.ProviderId;
        settings.Current.Ai.Compat.Preset = "openai";
        settings.Current.Ai.Compat.BaseUrl = "https://api.openai.com/v1";
        settings.Current.Ai.Compat.SpeakAnswer = true;
        var keys = new CredentialStore(log, folder);
        return (new SpeechService(log, settings, keys, transport), folder, keys);
    }

    private static (SpeechService Voice, string Folder) Service(HttpMessageHandler transport)
    {
        var (voice, folder, _) = ServiceWithStore(transport);
        return (voice, folder);
    }

    private static void Cleanup(string folder)
    {
        try { Directory.Delete(folder, recursive: true); } catch { /* best-effort */ }
    }

    /// <summary>
    /// Ce que VoxLocal envoie RÉELLEMENT : l'adresse, le verbe, l'en-tête d'autorisation et
    /// le corps. Sans ce test, une adresse mal composée ou un `Bearer` oublié ne se serait
    /// vu qu'à la recette, sur une fonctionnalité dont l'échec est SILENCIEUX par
    /// construction (§7.20.4) — donc jamais.
    /// </summary>
    [Fact]
    public async Task La_requete_porte_l_adresse_le_bearer_et_le_corps_attendus()
    {
        // Corps VIDE : sans octets, la lecture ne démarre pas et aucune carte son n'est
        // ouverte — ce test porte sur ce qui PART, pas sur ce qui se joue.
        var transport = new FakeTransport(HttpStatusCode.OK);
        var (voice, folder) = Service(transport);
        try
        {
            var bytes = await voice.StreamAsync(
                "Bonjour", "https://api.openai.com/v1/audio/speech", "sk-EXEMPLE-de-test",
                CancellationToken.None);

            Assert.Equal(0, bytes);
            Assert.Equal(1, transport.Calls);
            Assert.Equal("POST", transport.Method);
            Assert.Equal("https://api.openai.com/v1/audio/speech", transport.Address?.ToString());
            Assert.Equal("Bearer sk-EXEMPLE-de-test", transport.Authorization);
            Assert.Equal(SpeechService.BuildSpeechBody("Bonjour"), transport.Body);
        }
        finally { voice.Dispose(); Cleanup(folder); }
    }

    /// <summary>§7.20.4 — fail-open : un refus rend <c>null</c>, jamais une exception. Le
    /// corps n'est pas lu, le code suffit (§13). C'est ce qui garantit qu'un problème de
    /// synthèse ne ressemblera jamais à un échec de la question.</summary>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Un_refus_rend_zero_sans_lever(HttpStatusCode code)
    {
        var (voice, folder) = Service(new FakeTransport(code));
        try
        {
            Assert.Equal(0, await voice.StreamAsync(
                "Bonjour", "https://api.openai.com/v1/audio/speech", "sk-x",
                CancellationToken.None));
        }
        finally { voice.Dispose(); Cleanup(folder); }
    }

    /// <summary>Échap pendant la synthèse : annulation, pas exception — et surtout aucune
    /// lecture. Le jeton déjà annulé est le cas le plus dur (rien n'a commencé).</summary>
    [Fact]
    public async Task Une_annulation_rend_zero_sans_lever()
    {
        var (voice, folder) = Service(new FakeTransport(HttpStatusCode.OK, new byte[] { 9 }));
        try
        {
            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();

            Assert.Equal(0, await voice.StreamAsync(
                "Bonjour", "https://api.openai.com/v1/audio/speech", "sk-x", cts.Token));
        }
        finally { voice.Dispose(); Cleanup(folder); }
    }

    /// <summary>
    /// §7.20.4 — le plafond de longueur et les gardes d'entrée AVANT tout octet réseau :
    /// une réponse trop longue, un texte vide ou une configuration non armée ne doivent
    /// même pas ouvrir la connexion. `SpeakAsync` est l'entrée réelle, et ce test prouve
    /// qu'elle ne touche pas le transport — ni, par conséquent, la carte son.
    /// </summary>
    [Fact]
    public async Task SpeakAsync_n_appelle_rien_quand_une_garde_refuse()
    {
        var transport = new FakeTransport(HttpStatusCode.OK, new byte[] { 1 });
        var (voice, folder) = Service(transport);
        try
        {
            // 1. Texte vide.
            await voice.SpeakAsync("   ", CancellationToken.None);
            // 2. Réponse au-delà du plafond (§7.20.4) — jamais tronquée, jamais lue.
            await voice.SpeakAsync(new string('a', SpeechService.MaxCharacters + 1), CancellationToken.None);
            // 3. Armé mais SANS CLÉ : `ShouldSpeak` est faux, rien ne part.
            await voice.SpeakAsync("Bonjour", CancellationToken.None);

            Assert.Equal(0, transport.Calls);
        }
        finally { voice.Dispose(); Cleanup(folder); }
    }

    // ─── 6 ter. Le bétonnage (§7.20.8) ──────────────────────────────────────

    /// <summary>
    /// Le parcours COMPLET de l'entrée réelle : réglages armés + clé enregistrée ⇒
    /// `SpeakAsync` compose l'adresse depuis la base URL, charge la clé du magasin et
    /// envoie le corps attendu. C'est le seul test qui traverse `IsEnabled`, le magasin
    /// DPAPI, `BuildSpeechEndpoint` et `FetchAsync` d'un bout à l'autre.
    ///
    /// <para>Aucune carte son n'est touchée, et ce n'est pas un hasard : les octets rendus
    /// ne sont pas un WAV, donc `WaveFileReader` refuse AVANT que `WaveOutEvent` ne soit
    /// construit, et le fail-open du §7.20.4 avale le refus. Le test prouve donc aussi que
    /// des octets illisibles ne font rien échouer.</para>
    /// </summary>
    [Fact]
    public async Task SpeakAsync_arme_compose_l_adresse_et_envoie_la_cle_du_magasin()
    {
        var transport = new FakeTransport(HttpStatusCode.OK);   // corps vide : aucune carte son
        var (voice, folder, keys) = ServiceWithStore(transport);
        try
        {
            Assert.True(keys.Save(OpenAiCompatProvider.ProviderId, "sk-EXEMPLE-de-test"));

            await voice.SpeakAsync("Bonjour", CancellationToken.None);

            Assert.Equal(1, transport.Calls);
            Assert.Equal("https://api.openai.com/v1/audio/speech", transport.Address?.ToString());
            Assert.Equal("Bearer sk-EXEMPLE-de-test", transport.Authorization);
            Assert.Equal(SpeechService.BuildSpeechBody("Bonjour"), transport.Body);
        }
        finally { voice.Dispose(); Cleanup(folder); }
    }

    /// <summary>
    /// §7.18.4.1 (audit Astra, constat AST-11) — la voix parle au MÊME service, par la
    /// même base URL, et son appel emporte la clé API ET le texte de la réponse. Le même
    /// invariant vaut donc ici : HTTPS, sauf boucle locale. Sans lui, corriger le seul
    /// transport de la retouche laisserait une porte ouverte juste à côté.
    ///
    /// <para>Le parcours est complet — réglages armés, clé enregistrée — et c'est ce qui
    /// rend le test discriminant : sans le contrôle, cet appel PART.</para>
    /// </summary>
    [Theory]
    [InlineData("http://api.exemple.tld/v1")]
    [InlineData("https://secret@api.exemple.tld/v1")]
    [InlineData("http://192.168.1.10/v1")]
    public async Task SpeakAsync_ne_part_pas_vers_une_adresse_dangereuse(string url)
    {
        var transport = new FakeTransport(HttpStatusCode.OK);
        var folder = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var log = TestLog.Create();
        var settings = new SettingsService(log, folder);
        settings.Current.Ai.Enabled = true;
        settings.Current.Ai.Provider = OpenAiCompatProvider.ProviderId;
        settings.Current.Ai.Compat.Preset = "openai";
        settings.Current.Ai.Compat.SpeakAnswer = true;
        // L'adresse dangereuse est posée EN MÉMOIRE, sans passer par Sanitize : c'est le
        // cas que seul un contrôle au transport rattrape.
        settings.Current.Ai.Compat.BaseUrl = url;
        var keys = new CredentialStore(log, folder);
        var voice = new SpeechService(log, settings, keys, transport);
        try
        {
            Assert.True(keys.Save(OpenAiCompatProvider.ProviderId, "sk-EXEMPLE-de-test"));

            await voice.SpeakAsync("Bonjour", CancellationToken.None);

            Assert.Equal(0, transport.Calls);
            Assert.Null(transport.Authorization);
        }
        finally { voice.Dispose(); Cleanup(folder); }
    }

    /// <summary>§7.20.8 — après <c>Dispose</c>, plus rien ne part. Sans cette garde, un appel
    /// en vol pendant l'extinction rouvrirait un client HTTP que plus personne ne libérerait,
    /// et rendrait la parole à un périphérique qu'on vient de fermer.</summary>
    [Fact]
    public async Task Apres_Dispose_plus_rien_ne_part()
    {
        var transport = new FakeTransport(HttpStatusCode.OK);
        var (voice, folder, keys) = ServiceWithStore(transport);
        try
        {
            keys.Save(OpenAiCompatProvider.ProviderId, "sk-EXEMPLE-de-test");
            voice.Dispose();

            await voice.SpeakAsync("Bonjour", CancellationToken.None);

            Assert.Equal(0, transport.Calls);
        }
        finally { Cleanup(folder); }
    }

    /// <summary>§7.20.8 — `Stop` est idempotent ET SILENCIEUX quand rien ne joue : l'abonné
    /// pose un hook clavier global et une incrustation de badge sur cet événement. Un
    /// `false` parasite à chaque Échap retirerait un hook que la dictée venait de poser.
    /// Échap arrive en premier dans le gestionnaire de l'application : ce test épingle que
    /// cet ordre est sans conséquence.</summary>
    [Fact]
    public void Stop_ne_leve_aucun_evenement_quand_rien_ne_joue()
    {
        var (voice, folder) = Service(new FakeTransport(HttpStatusCode.OK));
        try
        {
            int events = 0;
            voice.SpeakingChanged += _ => events++;

            voice.Stop();
            voice.Suspend();   // Suspend passe par Stop
            voice.Resume();
            voice.Stop();

            Assert.Equal(0, events);
        }
        finally { voice.Dispose(); Cleanup(folder); }
    }

    // ─── 6 quater. Le décodage audio (§7.20.4, Annexe D 178) ────────────────

    /// <summary>
    /// Le défaut VÉCU du 02/09/2026 (journal 17:03:47 et 19:07:34) : l'appel réussissait,
    /// 117 Ko de synthèse arrivaient, et la lecture levait `ArgumentOutOfRangeException` —
    /// avalée par le fail-open du §7.20.4. La fonctionnalité était TOTALEMENT muette avec
    /// un journal d'apparence normale.
    ///
    /// <para>Cause : l'endpoint écrit son audio EN FLUX, donc l'en-tête RIFF d'un `wav`
    /// porte une taille de bloc `data` provisoire. Ce test épingle le format demandé — le
    /// jour où quelqu'un le repassera à `wav` « parce que c'est plus standard », il
    /// tombera.</para>
    /// </summary>
    [Fact]
    public void Le_format_demande_est_du_PCM_BRUT_sans_en_tete()
    {
        Assert.Equal("pcm", SpeechService.ResponseFormat);
        Assert.Contains("\"response_format\":\"pcm\"",
            SpeechService.BuildSpeechBody("Bonjour"), StringComparison.Ordinal);
    }

    /// <summary>§7.20.4 — le format est PORTÉ, jamais déduit des octets reçus : 24 kHz,
    /// 16 bits, mono, vérifié sur la documentation du fournisseur le 02/09/2026. Un format
    /// porté est un format qui ne peut pas être mal lu.</summary>
    [Fact]
    public void Le_format_PCM_est_celui_documente_par_le_fournisseur()
    {
        var f = SpeechService.PcmFormat;

        Assert.Equal(24_000, f.SampleRate);
        Assert.Equal(16, f.BitsPerSample);
        Assert.Equal(1, f.Channels);
        Assert.Equal(48_000, f.AverageBytesPerSecond);   // ~48 Ko par seconde de parole
    }

    /// <summary>
    /// La raison de fond du correctif : sans en-tête, il n'y a RIEN à mal lire. Le décodeur
    /// accepte n'importe quels octets — y compris un compte impair, une longueur nulle ou
    /// des octets qui ne sont pas de l'audio — sans jamais lever. C'est ce qui fait
    /// disparaître la classe entière de défauts, pas seulement celui d'hier.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]        // compte IMPAIR : un demi-échantillon 16 bits
    [InlineData(2)]
    [InlineData(48_000)]
    public void Le_decodage_PCM_ne_leve_jamais_quels_que_soient_les_octets(int size)
    {
        var bytes = new byte[size];
        for (int i = 0; i < size; i++) bytes[i] = (byte)(i % 251);

        using var feed = new MemoryStream(bytes, writable: false);
        using var reader = new RawSourceWaveStream(feed, SpeechService.PcmFormat);

        Assert.Equal(size, reader.Length);
        Assert.Equal(24_000, reader.WaveFormat.SampleRate);

        // Et il se lit jusqu'au bout, ce qui est la seule chose que la carte son demande.
        var buffer = new byte[4096];
        int total = 0, read;
        while ((read = reader.Read(buffer, 0, buffer.Length)) > 0) total += read;
        Assert.Equal(size, total);
    }

    // ─── 6 quinquies. La diffusion continue (§7.20.9) ───────────────────────

    /// <summary>
    /// §7.20.9 — la requête est montée par une fonction PURE : adresse, verbe, `Bearer` et
    /// corps se vérifient sans réseau, sans magasin de clés et sans carte son. C'est le
    /// contrat avec un service tiers, et un champ ajouté « pour voir » doit faire tomber
    /// un test.
    /// </summary>
    [Fact]
    public async Task BuildRequest_porte_l_adresse_le_verbe_le_bearer_et_le_corps()
    {
        using var r = SpeechService.BuildRequest(
            "Bonjour", "https://api.openai.com/v1/audio/speech", "  sk-EXEMPLE  ");

        Assert.Equal(HttpMethod.Post, r.Method);
        Assert.Equal("https://api.openai.com/v1/audio/speech", r.RequestUri?.ToString());
        // La clé est ROGNÉE : un espace collé avec la clé ferait un 401 indéchiffrable.
        Assert.Equal("Bearer sk-EXEMPLE", r.Headers.Authorization?.ToString());
        Assert.Equal(SpeechService.BuildSpeechBody("Bonjour"),
            await r.Content!.ReadAsStringAsync());
    }

    /// <summary>
    /// §7.20.9 — le pré-remplissage est le seul réglage de la diffusion continue, et il
    /// arbitre entre deux défauts opposés : trop court, un à-coup de liaison fait un blanc
    /// au milieu d'un mot ; trop long, on rend au décalage ce qu'on venait de lui prendre.
    /// La valeur est épinglée ici pour qu'un changement soit un ACTE, pas un glissement.
    /// </summary>
    [Fact]
    public void Le_pre_remplissage_vaut_300_ms_soit_14400_octets()
    {
        Assert.Equal(300, SpeechService.PreRoll.TotalMilliseconds);

        // Le seuil réellement employé se déduit du format porté — les deux ne peuvent
        // pas diverger.
        var threshold = SpeechService.PcmFormat.AverageBytesPerSecond
                    * SpeechService.PreRoll.TotalSeconds;
        Assert.Equal(14_400, threshold);
    }

    /// <summary>
    /// §7.20.5 — micro ouvert : on ne demande MÊME PAS la synthèse. La garde est en tête
    /// de `SpeakAsync`, avant tout octet réseau — inutile de payer une synthèse qu'on
    /// s'interdit de jouer, et surtout : rien ne doit pouvoir sortir du haut-parleur
    /// pendant qu'on dicte.
    /// </summary>
    [Fact]
    public async Task Micro_ouvert_la_synthese_n_est_meme_pas_demandee()
    {
        var transport = new FakeTransport(HttpStatusCode.OK);
        var (voice, folder, keys) = ServiceWithStore(transport);
        try
        {
            keys.Save(OpenAiCompatProvider.ProviderId, "sk-EXEMPLE-de-test");
            voice.Suspend();                     // une dictée commence

            await voice.SpeakAsync("Bonjour", CancellationToken.None);
            Assert.Equal(0, transport.Calls);

            voice.Resume();                      // retour à Idle
            await voice.SpeakAsync("Bonjour", CancellationToken.None);
            Assert.Equal(1, transport.Calls);
        }
        finally { voice.Dispose(); Cleanup(folder); }
    }

    // ─── 7. Ce que l'utilisateur VOIT (§7.20.2) ─────────────────────────────

    /// <summary>
    /// La demande, mot pour mot : « si le support speech fonctionne que sur OpenAI, le
    /// paramètre pour activer doit uniquement être disponible dans l'onglet OpenAI ».
    /// La règle porte le PRESTATAIRE en plus du préréglage, bien que la case vive déjà
    /// dans un panneau masqué hors compatible : sans ce terme, déplacer la case la ferait
    /// apparaître sur `anthropic`, qui ne sait pas parler.
    /// </summary>
    [Theory]
    [InlineData("openai-compat", "openai", true)]
    [InlineData("openai-compat", "mistral", false)]
    [InlineData("openai-compat", "groq", false)]
    [InlineData("openai-compat", "openrouter", false)]
    [InlineData("openai-compat", "ollama", false)]
    [InlineData("openai-compat", "custom", false)]
    [InlineData("anthropic", "openai", false)]   // le préréglage ne s'applique pas : pas de voix
    [InlineData("anthropic", null, false)]
    [InlineData(null, "openai", false)]
    public void La_case_n_apparait_qu_au_prereglage_openai(
        string? provider, string? preset, bool expected)
        => Assert.Equal(expected, SettingsWindow.VoicePlaybackVisible(provider, preset));

    /// <summary>
    /// §7.20.1 — `SupportsSpeech` et `SupportsImages` sont aujourd'hui la même condition
    /// littérale, et SÉPARÉES délibérément. Ce test épingle la seule différence qui compte :
    /// hors préréglage vérifié, une ATTESTATION de l'utilisateur porte les images, et elle
    /// ne doit jamais porter la voix — un endpoint existe ou n'existe pas, il n'y a rien à
    /// attester. Les fusionner ferait entrer un préréglage muet par la porte des images.
    /// </summary>
    [Fact]
    public void L_attestation_image_n_ouvre_jamais_la_voix()
    {
        var s = Settings.CreateDefault();
        s.Ai.Enabled = true;
        s.Ai.Provider = OpenAiCompatProvider.ProviderId;
        s.Ai.Compat.Preset = "mistral";
        s.Ai.Compat.SpeakAnswer = true;
        s.Ai.Compat.ImagesAttested = true;   // l'utilisateur atteste pour les IMAGES

        Assert.True(OpenAiCompatProvider.SupportsImagesFor(s.Ai.Compat));
        Assert.False(SpeechService.ShouldSpeak(s.Ai, hasKey: true));
    }
}
