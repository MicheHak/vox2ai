// Core/CtrlTap.cs — reconnaissance du DOUBLE-APPUI sur Ctrl (§7.17.1).
//
// POURQUOI CETTE FONCTION EXISTE. `RegisterHotKey` ne sait pas enregistrer un raccourci
// qui n'est QU'un modificateur : Windows n'émet de `WM_HOTKEY` que pour une combinaison
// modificateur + touche. Le geste demandé — « j'appuie sur Contrôle et la palette
// s'ouvre » — ne peut donc venir que d'un hook clavier bas niveau, et c'est ce hook qui
// doit décider, à la volée, si ce qu'il voit passer est un double-appui.
//
// Fonction PURE, séparée du hook : même règle que `WheelNotch` (§7.16.4) et que tout ce
// qui, dans ce dépôt, décide d'une action visible pour l'utilisateur. Le hook, lui, ne
// fait que lui passer des événements et poster un message.
//
// UN APPUI SIMPLE EST EXCLU D'EMBLÉE. Ctrl relâché seul arrive à longueur de journée —
// un Ctrl+C abandonné, un Ctrl tenu pour un clic, un raccourci commencé puis annulé.
// Une palette qui s'ouvrirait là-dessus serait insupportable au bout de dix minutes.
using VoxLocal.Native;

namespace VoxLocal.Core;

/// <summary>État du reconnaisseur entre deux événements. Immuable, porté par l'appelant :
/// c'est ce qui garde <see cref="CtrlTap.Feed"/> pure et testable sans clavier.</summary>
public readonly record struct CtrlTapState(long DownTicks, bool Tainted, long LastTapTicks);

public static class CtrlTap
{
    /// <summary>Délai maximal ENTRE les deux relâchements. 400 ms est le double-clic
    /// confortable de Windows ; au-delà, deux appuis délibérés mais espacés seraient pris
    /// pour un geste — et l'utilisateur ne saurait pas pourquoi la fenêtre s'ouvre.</summary>
    public const int WindowMs = 400;

    /// <summary>Au-delà, Ctrl a été TENU, pas tapoté : ce n'est plus le geste, c'est
    /// quelqu'un qui maintient un modificateur (sélection multiple à la souris, par
    /// exemple, que ce hook ne voit pas passer).</summary>
    public const int MaxHoldMs = 250;

    /// <summary>
    /// Consomme un événement clavier et rend le nouvel état, plus un verdict.
    /// </summary>
    /// <param name="state">L'état rendu par l'appel précédent.</param>
    /// <param name="virtualKey">Code virtuel de la touche — Ctrl gauche et droit sont
    /// équivalents (un hook bas niveau rapporte le côté, pas le <c>VK_CONTROL</c> générique).</param>
    /// <param name="isKeyUp">Vrai pour un relâchement.</param>
    /// <param name="ticks">Horodatage en millisecondes, fourni par l'appelant pour que
    /// cette fonction reste pure (<c>Environment.TickCount64</c> en production).</param>
    /// <returns>Le nouvel état, et <c>Triggered</c> vrai sur le second tapotement.</returns>
    public static (CtrlTapState State, bool Triggered) Feed(
        CtrlTapState state, int virtualKey, bool isKeyUp, long ticks)
    {
        bool isCtrl = virtualKey is Win32.VK_CONTROL or Win32.VK_LCONTROL or Win32.VK_RCONTROL;

        if (!isCtrl)
        {
            // Toute autre touche ENFONCÉE salit l'appui en cours et annule la séquence :
            // Ctrl+S puis Ctrl+S n'est pas un double-appui sur Ctrl. Sur AltGr (clavier
            // français), Windows synthétise Ctrl gauche + Alt droit — c'est l'Alt qui
            // salit, et c'est pour lui que cette règle vaut aussi pour les touches
            // système (WM_SYSKEYDOWN).
            if (isKeyUp) return (state, false);
            return (state with { Tainted = true, LastTapTicks = 0 }, false);
        }

        if (!isKeyUp)
        {
            // Répétition automatique : maintenir Ctrl envoie des WM_KEYDOWN en rafale.
            // Seul le PREMIER date l'appui, sinon un maintien passerait pour un tapotement.
            if (state.DownTicks != 0) return (state, false);
            return (new CtrlTapState(ticks, false, state.LastTapTicks), false);
        }

        // Relâchement de Ctrl : c'est ici que tout se décide.
        long down = state.DownTicks;
        if (down == 0 || state.Tainted || ticks - down > MaxHoldMs)
            return (default, false);   // appui invalide → la séquence repart de zéro

        if (state.LastTapTicks != 0 && ticks - state.LastTapTicks <= WindowMs)
            return (default, true);    // second tapotement dans la fenêtre

        // Premier tapotement : on le date et on attend le second.
        // LastTapTicks = 0 vaut « aucun tapotement en attente ». Le seul instant où
        // TickCount64 rend réellement 0 est la milliseconde de démarrage de Windows.
        return (new CtrlTapState(0, false, ticks == 0 ? 1 : ticks), false);
    }
}
