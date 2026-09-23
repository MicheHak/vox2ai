// Tests/ActionJsonTests.cs — analyse tolérante du JSON d'une proposition (§7.14.7), lot F (F4).
//
// Pourquoi ces tests existent : `TryReadJson` (ActionService) est le scanner d'accolades
// manuel qui décide si la sortie du CLI Claude Code contient une proposition exploitable
// (§2-T1, garde 3 de `ProposeAsync` + découverte des outils d'écriture). Le JSON n'est
// produit que PAR CONSIGNE — jamais garanti par l'API comme au §7.12 (§7.14.7, piège 7) —
// donc l'analyse est TOLÉRANTE : on retire un éventuel bloc de code, on cherche le premier
// objet ÉQUILIBRÉ (accolades hors chaînes, guillemets échappés respectés), et rien
// d'exploitable ⇒ refus explicite, jamais une proposition devinée. La fonction était pure
// en substance mais `private`, donc zéro test. Elle passe `internal` (l'`InternalsVisibleTo`
// existe) et voici son filet.
//
// Aucun de ces tests n'atteint le réseau, le micro, ni le CLI Claude Code.
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class ActionJsonTests
{
    // ─── Bloc de code : le JSON arrive souvent enveloppé dans un ```json … ``` ───

    [Fact]
    public void Un_bloc_de_code_json_est_deballe_et_lu()
    {
        bool ok = ActionService.TryReadJson(
            "```json\n{\"tool\":\"x\"}\n```", out var root);

        Assert.True(ok);
        Assert.Equal("x", root.GetProperty("tool").GetString());
    }

    // ─── Accolades DANS une chaîne : ne comptent pas dans l'équilibrage ───

    [Fact]
    public void Une_accolade_dans_une_chaine_ne_ferme_pas_l_objet()
    {
        // Sans le suivi de `inString`, le `}` interne ramènerait la profondeur à 0 trop
        // tôt ; l'objet tronqué `{"note":"a }` serait alors rejeté par le parseur.
        bool ok = ActionService.TryReadJson("""{"note":"a } b"}""", out var root);

        Assert.True(ok);
        Assert.Equal("a } b", root.GetProperty("note").GetString());
    }

    // ─── Échappements : un guillemet échappé ne bascule pas l'état « dans une chaîne » ───

    [Fact]
    public void Un_guillemet_echappe_ne_termine_pas_la_chaine()
    {
        // Le `\"` protège le `}` qui suit : sans le suivi de `escaped`, la chaîne se
        // fermerait sur ce guillemet, le `}` interne fermerait l'objet, et le reste
        // tronqué serait refusé.
        bool ok = ActionService.TryReadJson("""{"note":"a \" } b"}""", out var root);

        Assert.True(ok);
        Assert.Equal("""a " } b""", root.GetProperty("note").GetString());
    }

    // ─── Non équilibré ⇒ refus : jamais une proposition devinée ───

    [Fact]
    public void Un_objet_non_equilibre_est_refuse()
    {
        // Accolade ouvrante sans fermante : le scanner épuise le texte sans revenir à 0.
        Assert.False(ActionService.TryReadJson("{\"tool\":\"x\"", out _));
    }

    [Fact]
    public void Sans_accolade_ouvrante_c_est_un_refus()
    {
        // Une réponse en prose, sans le moindre `{`, n'est pas une proposition devinable.
        Assert.False(ActionService.TryReadJson("ACTION EXÉCUTÉE.", out _));
    }
}
