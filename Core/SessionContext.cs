// Core/SessionContext.cs — §5.6.1, contrat 5 (audit Astra, AST-05).
//
// Jusqu'ici l'état d'une dictée vivait dans les CHAMPS de `TranscriptionSession`, que
// `TryStart` réarmait à chaque session : segments, drapeaux d'arrêt, chaîne de décodage,
// tampon audio. Un worker natif attardé — aperçu du §5.5.1 comme décodage final du
// §5.5.2 — relisait donc, au moment de publier, les champs de la session SUIVANTE :
// `Join(500)` et l'attente de 30 s sont des délais d'attente, pas des annulations
// (invariant §C1). Le contexte ci-dessous rend cet état PROPRIÉTAIRE d'une session : les
// workers le capturent au démarrage et n'écrivent plus jamais que dedans.

namespace VoxLocal.Core;

/// <summary>
/// Ce que les workers d'une session ont besoin de savoir du moteur, et rien de plus.
/// <see cref="SpeechEngine"/> l'implémente ; la coupure existe pour la même raison
/// qu'<see cref="IDictationSession"/> (§5.6.1) : la course d'un décodage attardé ne se
/// démontre qu'avec un décodeur PILOTÉ, et charger sherpa-onnx dans la suite de tests
/// est impossible. Aucune capacité neuve — ce sont les deux méthodes qu'appelaient déjà
/// la boucle des partiels et la file des segments.
/// </summary>
public interface ISpeechDecoder
{
    /// <summary>Décodage final d'un segment ou de l'audio complet (§5.6).</summary>
    string DecodeFinal(float[] samples);

    /// <summary>Aperçu d'un segment ouvert — affichage seulement (§5.5.1).</summary>
    string? DecodePartial(float[] samples);
}

/// <summary>
/// §5.6.1, contrat 5 — l'état propriétaire d'UNE session de dictée : son tampon audio,
/// ses segments, son drapeau d'arrêt et ses tâches. Créé par `TryStart`, capturé par les
/// workers au démarrage, jamais réarmé : une session finie garde le sien, la suivante en
/// reçoit un neuf. Un identifiant empêche une *publication* ; seul le contexte ferme la
/// *course mémoire* sur un tableau partagé.
/// </summary>
internal sealed class SessionContext
{
    private readonly object _segmentsGate = new();
    private readonly List<string> _segments = new();
    private int _stopRequested;
    private volatile bool _partialLoopStop;
    private volatile bool _retired;
    private volatile bool _cancelled;
    private volatile bool _partialRecovery;
    private volatile bool _released;
    private int _liveWorkers;
    private Action<SessionContext>? _onDrained;

    public SessionContext(long id, float[] audio)
    {
        Id = id;
        Audio = audio;
    }

    /// <summary>§5.6.1, contrat 1 — identifiant immuable de la session propriétaire.</summary>
    public long Id { get; }

    /// <summary>Tampon audio PROPRIÉTAIRE : ni réutilisé ni effacé tant qu'un worker de
    /// cette session peut encore le copier (§5.6.1, contrat 5).</summary>
    public float[] Audio { get; }

    /// <summary>§7.19.5 — indice global du premier échantillon présent en tête d'<see cref="Audio"/>.</summary>
    public long AudioBase { get; set; }

    /// <summary>Nombre d'échantillons vus depuis le début de la session (indice global).</summary>
    public long SessionSamples { get; set; }

    /// <summary>Chaîne FIFO des décodages de segments (§5.6) — propre à cette session,
    /// donc un segment attardé de H ne s'insère jamais devant ceux de N.</summary>
    public Task DecodeChain { get; set; } = Task.CompletedTask;

    /// <summary>Fil des aperçus (§5.5.1). Conservé ici : la référence d'un fil qu'on n'a
    /// pas pu joindre ne doit pas être écrasée par la session suivante (contrat 6).</summary>
    public Thread? PartialThread { get; set; }

    /// <summary>Une fin de session a été demandée pour CETTE session.</summary>
    public bool StopRequested => Volatile.Read(ref _stopRequested) != 0;

    /// <summary>Vrai pour le premier appelant seulement : une seule fin de session (§4.4).</summary>
    public bool TryRequestStop() => Interlocked.Exchange(ref _stopRequested, 1) == 0;

    /// <summary>§5.5.2 — la boucle des aperçus doit cesser (CPU rendu au décodage final).</summary>
    public bool PartialLoopStop
    {
        get => _partialLoopStop;
        set => _partialLoopStop = value;
    }

    /// <summary>Une session PLUS RÉCENTE a pris la main (ou l'objet est fermé) : ce
    /// contexte n'a plus le droit de parler à l'interface, même si un worker lui revient.</summary>
    public bool Retired => _retired;

    /// <summary>Appelé par `TryStart` sur le contexte sortant, et par `Dispose`.</summary>
    public void Retire() => _retired = true;

    /// <summary>Un aperçu de cette session est-il encore publiable ? Mêmes conditions
    /// qu'avant (§5.5.1) mais lues sur LE contexte du worker, plus sur des champs que la
    /// session suivante a réarmés — plus le retrait, qui couvre la session déjà remplacée.</summary>
    public bool CanPublishPartial => !_partialLoopStop && !StopRequested && !_retired;

    /// <summary>Le texte accumulé est publiable tant que cette session n'est pas
    /// remplacée : pendant `Processing`, les segments drainés à la clôture continuent
    /// d'alimenter le badge de LEUR session (§5.6).</summary>
    public bool CanPublishAccumulated => !_retired;

    /// <summary>Ajoute un segment décodé et rend le texte accumulé de CETTE session.</summary>
    public string AppendSegment(string text)
    {
        lock (_segmentsGate)
        {
            _segments.Add(text);
            return string.Join(" ", _segments);
        }
    }

    /// <summary>Texte accumulé de cette session — concaténation par espace (§5.6).</summary>
    public string Accumulated
    {
        get { lock (_segmentsGate) return string.Join(" ", _segments); }
    }

    /// <summary>Nombre de segments décodés, pour les métriques et les tests (§10.3).</summary>
    public int SegmentCount
    {
        get { lock (_segmentsGate) return _segments.Count; }
    }

    // ─── Cycle de vie des workers — §5.6.1, contrat 6 et dégradation (AST-05) ───

    /// <summary>§5.6 — cette session a-t-elle été ANNULÉE ? Porté par le contexte, pas par
    /// un champ de l'objet session : une finalisation de H qui s'exécute pendant que N
    /// démarre relirait sinon le drapeau que `TryStart` vient de remettre à faux, et
    /// livrerait le texte d'une dictée que l'utilisateur avait abandonnée.</summary>
    public bool Cancelled => _cancelled;

    /// <summary>Marque la session annulée (Échap, désarmement du mode continu, §7.19.2).</summary>
    public void MarkCancelled() => _cancelled = true;

    /// <summary>§5.6.1 — le texte livré par cette session est INCOMPLET : la file de
    /// décodage n'était pas drainée à l'expiration de l'attente de finalisation. Un texte
    /// récupéré dans ce cas se déclare partiel, jamais « la dictée complète ».</summary>
    public bool PartialRecovery => _partialRecovery;

    /// <summary>Appelé par la finalisation quand son attente expire sans que la file soit
    /// drainée (le worker natif, lui, continue : invariant §C1).</summary>
    public void MarkPartialRecovery() => _partialRecovery = true;

    /// <summary>§5.6.1 — « ressources de session libérées », signal DISTINCT de « résultat
    /// disponible » : vrai seulement quand plus aucun worker de cette session ne tourne.</summary>
    public bool Released => _released;

    /// <summary>Nombre de workers de cette session encore en vol (fil des aperçus, décodages
    /// de segments en file ou en cours). Contrat 6 : la référence vit jusqu'à leur FIN.</summary>
    public int LiveWorkers => Volatile.Read(ref _liveWorkers);

    /// <summary>Un worker de cette session peut-il encore s'exécuter ? C'est cette réponse,
    /// et elle seule, qui autorise une nouvelle dictée (décision 2 de l'audit Astra : le
    /// moteur refuse temporairement un nouveau travail jusqu'au retour du worker).</summary>
    public bool HasLiveWorkers => LiveWorkers > 0;

    /// <summary>Un worker démarre (ou est mis en file) : compté AVANT son départ, pour qu'il
    /// ne soit jamais « invisible » entre la mise en file et le premier instant d'exécution.</summary>
    public void EnterWorker() => Interlocked.Increment(ref _liveWorkers);

    /// <summary>Un worker est revenu. Le dernier à sortir réveille la finalisation en attente.</summary>
    public void LeaveWorker()
    {
        if (Interlocked.Decrement(ref _liveWorkers) == 0) Drain();
    }

    /// <summary>§5.6.1 — enregistre ce qu'il faut faire quand TOUS les workers sont revenus :
    /// c'est ce rappel, jamais un délai d'attente, qui libère la session. Exécuté tout de
    /// suite si plus rien ne tourne (cas nominal), sinon sur le fil du dernier worker.
    /// Au plus une fois : la course entre l'inscription et un départ est tranchée par
    /// l'échange atomique.</summary>
    public void OnWorkersDrained(Action<SessionContext> callback)
    {
        Interlocked.Exchange(ref _onDrained, callback);
        if (!HasLiveWorkers) Drain();
    }

    private void Drain()
    {
        var callback = Interlocked.Exchange(ref _onDrained, null);
        if (callback is null) return;
        _released = true;
        callback(this);
    }
}
