// Core/OnboardingMicro.cs — l'écran ② du parcours de premier lancement (§17.4, ②).
//
// L'écran ouvre la capture et montre l'onde en direct ; CE fichier tient tout ce qui se
// décide derrière, et rien d'autre : la fenêtre de mesures de RMS, le verdict qui arme
// « Continuer », et le passage à l'écran de panne « On ne vous entend pas » (§17.5
// point 1). Aucun chemin audio neuf — `AudioDeviceManager`, `AudioCapture` et `LevelMeter`
// sont ceux du test du micro des paramètres (§5.1.7).
//
// AUCUN OCTET AUDIO N'EST ÉCRIT SUR DISQUE (§13, non négociable) : cette classe ne voit
// même pas d'échantillons. Elle ne reçoit que le RMS déjà calculé sur le thread audio
// (§7.5) — un nombre, quinze fois par seconde. Il n'y a rien ici à écrire, et c'est
// exactement l'intention : ce qu'on ne détient pas ne peut pas fuir.
//
// L'ouverture des réglages de confidentialité de Windows entre par un DÉLÉGUÉ : la forme
// de la demande est construite par `MicCheck.ReglagesDeConfidentialite` (pure, testée), le
// lancement appartient à l'appelant. Un test n'a ainsi jamais à démarrer un processus.

using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>
/// L'écran ② « Micro » (§17.4, ②) : la fenêtre glissante de RMS, le verdict et l'écran de
/// panne. Sans fenêtre, sans réseau, sans disque.
/// </summary>
public sealed class OnboardingMicro
{
    /// <summary>La cadence de lecture du RMS, celle du §7.5 : 15 Hz, pas davantage.</summary>
    public const int MesuresParSeconde = 15;

    /// <summary>
    /// La fenêtre d'observation : trois secondes. Assez pour une phrase courte, assez court
    /// pour qu'un micro coupé se dise vite — et c'est SA complétude qui autorise l'écran de
    /// panne, jamais un délai qui courrait sans rien écouter (§17.5 point 1).
    /// </summary>
    public const int FenetreMesures = 3 * MesuresParSeconde;

    private readonly float[] _mesures = new float[FenetreMesures];
    private readonly Logger _log;
    private readonly SettingsService _reglages;
    private readonly Action _ouvrirLesReglages;

    private int _prochaine;
    private int _remplies;
    private MicVerdict _journalise = MicVerdict.Silencieux;

    /// <param name="reglages">Le service de réglages : c'est SON <c>Save()</c> qui rend le
    /// <c>PersistResult</c> du §9.7 quand le périphérique choisi est retenu (§17.10
    /// point 4) — jamais une écriture faite ici à la main.</param>
    /// <param name="log">Journal (§13) : le verdict et le nombre de mesures, jamais un
    /// échantillon audio — il n'y en a pas ici, et il n'y en aura jamais.</param>
    /// <param name="ouvrirLesReglages">L'ouverture de <c>ms-settings:privacy-microphone</c>
    /// (§17.5 point 1), c'est-à-dire un <c>Process.Start</c> en production. Injectée : la
    /// forme de la demande se prouve par <see cref="MicCheck.ReglagesDeConfidentialite"/>,
    /// son lancement ne se prouve pas dans une suite de tests.</param>
    public OnboardingMicro(SettingsService reglages, Logger log, Action ouvrirLesReglages)
    {
        _reglages = reglages;
        _log = log;
        _ouvrirLesReglages = ouvrirLesReglages;
        PeripheriqueRetenu = reglages.Current.Audio.DeviceId;
    }

    /// <summary>Les mesures retenues, dans l'ordre où elles ont été reçues tant que la
    /// fenêtre n'a pas bouclé — le verdict n'en regarde que la crête et le compte.</summary>
    public IReadOnlyList<float> Mesures => new ArraySegment<float>(_mesures, 0, _remplies);

    /// <summary>La fenêtre d'observation est pleine : on a réellement écouté (§17.5).</summary>
    public bool FenetreComplete => _remplies >= FenetreMesures;

    /// <summary>La capture a pu s'ouvrir. Faux dès qu'un démarrage a échoué (§5.1).</summary>
    public bool CaptureOuverte { get; private set; } = true;

    /// <summary>« Continuer quand même » a été demandé (§17.5 point 1) : on n'enferme
    /// personne dont le micro ne répond pas — le reste du parcours se configure.</summary>
    public bool ContinuerQuandMemeDemande { get; private set; }

    /// <summary>
    /// §17.10 point 4 : le périphérique que le FICHIER porte (<c>audio.deviceId</c>) —
    /// <c>null</c> = le défaut de Windows, rôle <c>Console</c> (§5.1.4). Il ne bouge
    /// qu'après une écriture réussie (§9.7) : c'est la propriété qui interdit à l'écran
    /// d'annoncer un micro retenu qui ne l'a pas été, et surtout qui garantit que le micro
    /// validé ici est celui que <c>Resolve</c> (§5.1.3) ouvrira à l'écran ④.
    /// </summary>
    public string? PeripheriqueRetenu { get; private set; }

    /// <summary>Le résultat de la DERNIÈRE écriture tentée (§10.1 contrat 1) — ce que
    /// l'écran affiche quand elle a échoué.</summary>
    public PersistResult DerniereEcriture { get; private set; } = PersistResult.Ok;

    /// <summary>Le verdict courant (§17.4, ②), entièrement déduit de la fenêtre.</summary>
    public MicVerdict Verdict => MicCheck.Verdict(Mesures);

    /// <summary>
    /// « Continuer » est armé quand on a été ENTENDU — pas au bout d'un délai (§17.4, ②) —
    /// ou quand « Continuer quand même » a été demandé depuis l'écran de panne.
    /// </summary>
    public bool PeutContinuer => ContinuerQuandMemeDemande || Verdict == MicVerdict.Entendu;

    /// <summary>L'écran de panne « On ne vous entend pas » prend la place du contenu
    /// (§17.5 point 1) — sauf si l'on a déjà demandé à continuer quand même.</summary>
    public bool EcranDePanne
        => !ContinuerQuandMemeDemande && MicCheck.PanneAAfficher(CaptureOuverte, Verdict, FenetreComplete);

    /// <summary>
    /// Une mesure de RMS de plus (§7.5). Une valeur aberrante est ramenée à zéro plutôt que
    /// de faire jeter : un vumètre ne doit pas pouvoir interrompre le parcours.
    /// </summary>
    public void Mesurer(float rms)
    {
        _mesures[_prochaine] = float.IsNaN(rms) || rms < 0f ? 0f : rms;
        _prochaine = (_prochaine + 1) % FenetreMesures;
        if (_remplies < FenetreMesures) _remplies++;

        var verdict = Verdict;
        if (verdict == _journalise) return;

        // Le journal porte des niveaux et des comptes, jamais un échantillon (§13).
        _journalise = verdict;
        _log.Info("Parcours, écran ② : verdict du micro « " + verdict + " » sur "
                  + _remplies + " mesures (§17.4).");
    }

    /// <summary>
    /// La capture n'a pas pu s'ouvrir (périphérique absent, pilote en erreur) : l'écran de
    /// panne prend la place sans attendre la fenêtre — il n'y a rien à écouter (§17.5).
    /// Le détail va au journal, l'écran n'affiche qu'un libellé fixe (§13, audit 29/07 S3).
    /// </summary>
    public void OuvertureRatee(Exception? cause = null)
    {
        CaptureOuverte = false;
        Reinitialiser();

        if (cause is null) _log.Warn("Parcours, écran ② : aucun micro à ouvrir (§17.5).");
        else _log.Error("Parcours, écran ② : ouverture du micro impossible", cause);
    }

    /// <summary>
    /// La capture vient de s'ouvrir — au premier affichage de l'écran comme après un
    /// changement de périphérique. La fenêtre repart de zéro : les mesures du périphérique
    /// précédent ne disent rien de celui-ci.
    /// </summary>
    public void OuvertureReussie()
    {
        CaptureOuverte = true;
        Reinitialiser();
    }

    /// <summary>
    /// §17.10 point 5 : la capture s'est arrêtée SANS qu'on le demande — micro débranché,
    /// pilote en erreur, session audio confisquée. Les mesures qu'elle a produites ne
    /// disent plus rien du présent : la fenêtre repart de zéro, le verdict retombe, et
    /// « On vous entend » disparaît. Sans cela, l'horloge de l'écran recopiait
    /// indéfiniment le dernier niveau mesuré.
    /// </summary>
    public void CaptureInterrompue()
    {
        if (!CaptureOuverte) return;

        CaptureOuverte = false;
        Reinitialiser();
        _log.Warn("Parcours, écran ② : la capture s'est arrêtée seule — mesures invalidées (§17.10).");
    }

    /// <summary>
    /// §17.10 point 4 : retient le périphérique choisi dans <c>audio.deviceId</c> /
    /// <c>audio.deviceName</c>, par le chemin qui rend un <c>PersistResult</c> (§9.7). Sans
    /// cette écriture, le micro validé à l'écran ② n'était pas celui que <c>Resolve</c>
    /// (§5.1.3) ouvrait à l'écran ④ : la démonstration se faisait sur un autre appareil que
    /// le test, et sur un profil neuf c'était toujours le défaut de Windows.
    ///
    /// <para>Sur échec, la valeur en mémoire est REMISE à la précédente : sans ce retour,
    /// le processus tournerait sur un périphérique que <c>settings.json</c> ne porte pas, et
    /// la prochaine écriture réussie — celle d'un tout autre réglage — le persisterait par
    /// surprise. Même patron qu'à l'écran ① (§17.4) et qu'à l'écran ③ (§17.5 point 2).</para>
    /// </summary>
    /// <param name="identifiant">L'ID WASAPI, ou <c>null</c> pour le défaut de Windows.</param>
    /// <param name="nom">Le nom convivial — second champ de la persistance résiliente du
    /// §5.1.3 : c'est lui qui retrouve un micro dont l'ID a changé.</param>
    public PersistResult Retenir(string? identifiant, string? nom)
    {
        var audio = _reglages.Current.Audio;
        var avant = (audio.DeviceId, audio.DeviceName);

        audio.DeviceId = identifiant;
        audio.DeviceName = nom;

        var ecriture = _reglages.Save();
        DerniereEcriture = ecriture;

        if (!ecriture.Succeeded)
        {
            (audio.DeviceId, audio.DeviceName) = avant;
            _log.Info("Parcours, écran ② : périphérique NON retenu — "
                      + PersistResult.Describe(ecriture.Issue) + " (§9.7).");
            return ecriture;
        }

        PeripheriqueRetenu = identifiant;
        _log.Info("Parcours, écran ② : périphérique retenu — "
                  + (identifiant is null ? "défaut de Windows" : "« " + nom + " »") + " (§5.1.3).");
        return ecriture;
    }

    /// <summary>« Continuer quand même » (§17.5 point 1) : arme le bouton et referme
    /// l'écran de panne. Le micro reste ce qu'il est — on ne prétend pas l'avoir réparé.</summary>
    public void ContinuerQuandMeme()
    {
        ContinuerQuandMemeDemande = true;
        _log.Info("Parcours, écran ② : « Continuer quand même » — micro non vérifié (§17.5).");
    }

    /// <summary>
    /// Ouvre les réglages de confidentialité du micro de Windows (§17.5 point 1) : le refus
    /// d'accès est la panne micro la plus fréquente ET la plus muette — Windows ne dit rien,
    /// le flux est simplement silencieux.
    /// </summary>
    public void OuvrirLesReglagesDeConfidentialite()
    {
        _log.Info("Parcours, écran ② : ouverture de " + MicCheck.UriConfidentialite + " (§17.5).");
        _ouvrirLesReglages();
    }

    /// <summary>Vide la fenêtre d'observation, sans toucher aux décisions déjà prises.</summary>
    public void Reinitialiser()
    {
        Array.Clear(_mesures);
        _prochaine = 0;
        _remplies = 0;
        _journalise = MicVerdict.Silencieux;
    }
}
