// Core/OnboardingHotkey.cs — l'écran ③ du parcours de premier lancement (§17.4, ③) et
// l'écran de panne « Cette touche est déjà prise » (§17.5 point 2).
//
// Trois choses se décident ici, et rien ne se décide ailleurs :
//
//   1. CE QUE PORTENT LES CAPUCHONS. Le libellé vient de `HotkeySettings` — donc de
//      `CreateDefault()` au premier lancement, qui connaît déjà la disposition clavier
//      (§6.1) — et jamais d'un « Ctrl + ² » écrit dans la vue : sur une disposition non
//      française, le capuchon dirait faux, et personne ne s'en apercevrait ici.
//   2. QUEL APPUI FAIT AVANCER. Celui de la DICTÉE, et lui seul (§17.4, ③) : la retouche
//      de sélection et la dictée continue partagent la même touche à un modificateur près
//      (§7.13, §7.19.2), et un écran qui avancerait sur n'importe lequel mentirait sur ce
//      qu'il vient d'enseigner.
//   3. CE QUE DEVIENT UN REMPLAÇANT. `RegisterHotKey` d'abord (c'est lui qui sait si la
//      combinaison est libre, §6.2), l'écriture ensuite, par le chemin qui rend un
//      `PersistResult` (§9.7). Les deux peuvent refuser, et un refus ne s'annonce JAMAIS
//      comme une réussite : c'est le patron d'AST-10 (Annexe D 181), et le payer ici
//      coûterait un raccourci qui marche jusqu'au redémarrage puis disparaît sans un mot.
//
// Le message de conflit n'est pas rédigé ici : c'est celui que rend `HotkeyManager`
// (§17.5 point 2) — jamais un texte inventé, qui enverrait chercher un coupable inexistant.
// L'enregistrement entre par un DÉLÉGUÉ : un test ne doit pas avoir à confisquer une
// combinaison système-wide pour éprouver la décision (doctrine `BuildInvocation`).

using VoxLocal.Models;
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>
/// L'essai d'enregistrement d'une combinaison, c'est-à-dire
/// <see cref="HotkeyManager.TryRegister"/> en production (§6.2). Injecté : la suite de
/// tests n'enregistre jamais un raccourci global sur la machine de l'utilisateur.
/// </summary>
/// <param name="modificateurs">Les <c>MOD_*</c> du §6.5.</param>
/// <param name="toucheVirtuelle">Le code virtuel de la touche.</param>
/// <param name="erreur">Le message à afficher en cas de refus — celui de
/// <c>HotkeyManager</c>, jamais un texte inventé (§17.5 point 2).</param>
public delegate bool EssaiDEnregistrement(uint modificateurs, uint toucheVirtuelle, out string? erreur);

/// <summary>
/// Ce qu'une tentative de remplacement a réellement obtenu (§17.5 point 2). Deux verdicts
/// distincts, parce que deux pannes distinctes : la combinaison a-t-elle été acceptée par
/// Windows, et l'a-t-on écrite ? <see cref="Retenu"/> exige les deux — c'est la propriété
/// qui interdit d'annoncer « c'est bon » sur un demi-succès.
/// </summary>
/// <param name="Enregistre"><c>RegisterHotKey</c> a accepté la combinaison (§6.2).</param>
/// <param name="Ecriture">Le résultat de l'écriture (§9.7) ; <c>Ok</c> quand on n'a même
/// pas tenté d'écrire, faute d'enregistrement.</param>
/// <param name="Erreur">Le message rendu par <c>HotkeyManager</c> en cas de refus, tel
/// quel — <c>null</c> quand l'enregistrement a été accepté.</param>
public readonly record struct RemplacementDeTouche(
    bool Enregistre,
    PersistResult Ecriture,
    string? Erreur,
    bool SystemeCoherent = true)
{
    /// <summary>Le remplaçant est retenu quand Windows l'a accepté ET que le fichier le
    /// porte. Un seul des deux ne suffit pas (§9.7).</summary>
    public bool Retenu => Enregistre && Ecriture.Succeeded;
}

/// <summary>
/// L'écran ③ « Touche » (§17.4, ③) et son écran de conflit (§17.5 point 2). Sans fenêtre,
/// sans réseau, sans micro.
/// </summary>
public sealed class OnboardingHotkey
{
    private readonly SettingsService _reglages;
    private readonly Logger _log;
    private readonly EssaiDEnregistrement _enregistrer;

    /// <param name="reglages">Le service de réglages : c'est SON <c>Save()</c> qui rend le
    /// <c>PersistResult</c> du §9.7 — jamais une écriture faite ici à la main.</param>
    /// <param name="log">Journal (§13) : les codes du raccourci, comme le fait déjà
    /// <c>HotkeyManager</c> — jamais un texte d'utilisateur.</param>
    /// <param name="enregistrer"><c>HotkeyManager.TryRegister</c> en production (§6.2).</param>
    /// <param name="erreurAuDemarrage">Le message rendu par <c>HotkeyManager</c> quand
    /// l'enregistrement du raccourci de dictée a échoué au démarrage — c'est LUI que
    /// l'écran de conflit affiche, jamais un texte inventé (§17.5 point 2).</param>
    public OnboardingHotkey(
        SettingsService reglages,
        Logger log,
        EssaiDEnregistrement enregistrer,
        string? erreurAuDemarrage = null)
    {
        _reglages = reglages;
        _log = log;
        _enregistrer = enregistrer;
        MessageDErreur = erreurAuDemarrage;
    }

    /// <summary>
    /// Le libellé du raccourci de dictée, tel que la disposition clavier le rend (§6.1) :
    /// celui des réglages, qui vaut <c>HotkeySettings.CreateDefault()</c> au premier
    /// lancement (§10.1). Jamais une constante de la vue.
    /// </summary>
    public string Libelle => _reglages.Current.Hotkey.Display;

    /// <summary>Le message de conflit à afficher (§17.5 point 2) — celui de
    /// <c>HotkeyManager</c>, ou <c>null</c> quand il n'y a rien à dire.</summary>
    public string? MessageDErreur { get; private set; }

    /// <summary>L'appui attendu a eu lieu (§17.4, ③) : la touche est prouvée sur CETTE
    /// machine, pas seulement affichée.</summary>
    public bool Appuye { get; private set; }

    /// <summary>Un remplaçant a été enregistré ET écrit (§17.5 point 2) : le conflit est
    /// clos, le parcours peut reprendre son chemin nominal.</summary>
    public bool Resolu { get; private set; }

    /// <summary>
    /// Les capuchons d'un libellé de raccourci (§17.4, ③) — « Ctrl + ² » donne deux
    /// capuchons, « Ctrl + Alt + D » en donne trois. Fonction PURE : c'est elle qui prouve
    /// qu'une disposition non française n'affiche pas la touche d'une disposition française.
    ///
    /// <para>Un libellé vide ou sans rien de lisible rend une liste VIDE : la vue montre
    /// alors ce qu'elle a (rien), elle n'invente pas un « Ctrl + ² » de secours.</para>
    /// </summary>
    public static IReadOnlyList<string> Capuchons(string? libelle)
    {
        if (string.IsNullOrWhiteSpace(libelle)) return Array.Empty<string>();

        var capuchons = new List<string>(3);
        foreach (var morceau in libelle.Split('+'))
        {
            var net = morceau.Trim();
            if (net.Length > 0) capuchons.Add(net);
        }

        return capuchons;
    }

    /// <summary>
    /// La largeur d'un capuchon de l'écran ③ (maquette `Touche.dc.html`). Fonction PURE :
    /// la maquette distingue deux gabarits — 136 px pour un modificateur nommé (« Ctrl »,
    /// « Alt »), 88 px pour la touche elle-même, souvent un seul caractère. Une largeur
    /// unique de 116 px les rendait tous pareils, et le constat A05 l'a relevé.
    /// </summary>
    public static double LargeurDuCapuchon(string? capuchon)
        => (capuchon?.Trim().Length ?? 0) > 1 ? 136 : 88;

    /// <summary>
    /// L'appui qui fait avancer l'écran ③ : celui de la DICTÉE, et lui seul (§17.4, ③).
    /// Fonction PURE. La retouche de sélection (§7.13) et la dictée continue (§7.19.2)
    /// passent par le même message <c>WM_HOTKEY</c> avec un autre identifiant ; les
    /// confondre ferait avancer l'écran sur un geste qu'il n'a pas enseigné.
    /// </summary>
    public static bool EstLAppuiAttendu(int identifiant) => identifiant == HotkeyManager.DictationId;

    /// <summary>
    /// Un appui reçu pendant l'écran ③. Rend <c>true</c> quand c'est celui qu'on attendait —
    /// l'appelant fait alors avancer le parcours. Tout autre identifiant ne bouge rien.
    /// </summary>
    public bool Appuyer(int identifiant)
    {
        if (!EstLAppuiAttendu(identifiant)) return false;

        if (!Appuye)
        {
            Appuye = true;
            _log.Info("Parcours, écran ③ : appui réel sur le raccourci de dictée (§17.4).");
        }

        return true;
    }

    /// <summary>
    /// Retient un raccourci de remplacement (§17.5 point 2) : Windows d'abord, le fichier
    /// ensuite. L'ordre n'est pas indifférent — écrire une combinaison que
    /// <c>RegisterHotKey</c> refuse poserait dans <c>settings.json</c> un raccourci qui ne
    /// marchera jamais.
    ///
    /// <para>Sur échec d'écriture, la valeur en mémoire est REMISE à la précédente : sans
    /// cela, la prochaine écriture réussie (celle d'un tout autre réglage) persisterait par
    /// surprise un raccourci que l'écran vient d'annoncer comme NON retenu.</para>
    /// </summary>
    public RemplacementDeTouche Remplacer(uint modificateurs, uint toucheVirtuelle, string? libelle)
    {
        if (!_enregistrer(modificateurs, toucheVirtuelle, out var erreur))
        {
            // §17.5 point 2 : le message est celui de `HotkeyManager`. S'il n'en rend
            // aucun, on garde le précédent plutôt que d'en fabriquer un.
            if (!string.IsNullOrWhiteSpace(erreur)) MessageDErreur = erreur;
            _log.Warn($"Parcours, écran ③ : remplaçant refusé (modificateurs=0x{modificateurs:X}, "
                      + $"vk=0x{toucheVirtuelle:X}) — §6.2.");
            return new RemplacementDeTouche(false, PersistResult.Ok, MessageDErreur);
        }

        var precedent = _reglages.Current.Hotkey;
        _reglages.Current.Hotkey = new HotkeySettings
        {
            Modifiers = modificateurs,
            VirtualKey = toucheVirtuelle,
            Display = string.IsNullOrWhiteSpace(libelle) ? precedent.Display : libelle.Trim(),
        };

        var ecriture = _reglages.Save();
        if (!ecriture.Succeeded)
        {
            _reglages.Current.Hotkey = precedent;

            // §17.10 point 12 (révision du 14/09/2026) : l'état SYSTÈME revient lui aussi.
            // Sans ce retour, Windows gardait la combinaison refusée par le disque tandis
            // que les réglages, les capuchons et l'écran ⑥ décrivaient l'ancienne : deux
            // vérités contradictoires, et un raccourci qui disparaît au redémarrage sans
            // un mot. Réenregistrer la précédente peut ÉCHOUER — c'est le cas où elle
            // était justement confisquée, celui qui a mené ici : on le dit alors, au lieu
            // de prétendre que rien n'a bougé.
            var coherent = _enregistrer(precedent.Modifiers, precedent.VirtualKey, out _);
            if (!coherent)
            {
                _log.Warn("Parcours, écran ③ : raccourci NON écrit ET combinaison précédente "
                          + "non réenregistrable — le système garde la nouvelle jusqu'au "
                          + "redémarrage (§17.10).");
            }

            _log.Info("Parcours, écran ③ : raccourci de remplacement NON retenu — "
                      + PersistResult.Describe(ecriture.Issue) + " (§9.7).");
            return new RemplacementDeTouche(true, ecriture, null, coherent);
        }

        Resolu = true;
        MessageDErreur = null;
        _log.Info($"Parcours, écran ③ : raccourci de remplacement retenu "
                  + $"(modificateurs=0x{modificateurs:X}, vk=0x{toucheVirtuelle:X}) — §9.7.");
        return new RemplacementDeTouche(true, ecriture, null);
    }
}
