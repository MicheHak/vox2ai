// Tests/ImageAttachmentSettingsTests.cs — §7.13.9 (plan 28, lot G) : les trois réglages de
// la pièce jointe image — défauts, bornes de `Sanitize`, et révocation de l'attestation.
// Fonctions PURES sur un objet de réglages : aucun réseau, aucun presse-papiers, aucune
// fenêtre. La discrimination se prouve en retirant la garde correspondante du code.
using System.Text.Json;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class ImageAttachmentSettingsTests
{
    /// <summary>CA1869 : un `JsonSerializerOptions` neuf à chaque appel est refusé par les
    /// analyseurs (le build reste à 0 avertissement). Mêmes options que
    /// <see cref="SettingsService"/> : c'est l'ORDRE du document qui est en jeu.</summary>
    private static readonly JsonSerializerOptions JsonCamel =
        new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    // ─── §7.13.9, décision §2.5-21 : désactivé par défaut ───────────────────────────

    [Fact]
    public void Les_trois_reglages_sont_faux_par_defaut()
    {
        var s = Settings.CreateDefault();

        // §13 : c'est la première option réseau qui fasse sortir des PIXELS — elle ne
        // s'arme que sur décision explicite, comme les trois autres (§1.1).
        Assert.False(s.Ai.AttachImages);
        Assert.False(s.Ai.ImagesConsentGiven);
        // §2.4-15 : hors préréglage OpenAI, la capacité n'existe que si l'utilisateur
        // l'atteste — jamais par défaut, faute de pouvoir vérifier le catalogue.
        Assert.False(s.Ai.Compat.ImagesAttested);
    }

    // ─── §7.13.9, §13 : les bornes de Sanitize ──────────────────────────────────────

    [Fact]
    public void Sanitize_desarme_la_piece_jointe_sans_consentement_image()
    {
        var s = Settings.CreateDefault();
        s.Ai.AttachImages = true;          // settings.json bricolé à la main
        s.Ai.ImagesConsentGiven = false;

        SettingsService.Sanitize(s);

        Assert.False(s.Ai.AttachImages);
        // Et le consentement n'est JAMAIS armé à la place de l'utilisateur : pas de
        // migration symétrique de celle du §7.12.1 — personne n'a pu opter en substance
        // pour une fonctionnalité qui n'existait pas.
        Assert.False(s.Ai.ImagesConsentGiven);
    }

    [Fact]
    public void Sanitize_preserve_la_piece_jointe_consentie()
    {
        var s = Settings.CreateDefault();
        s.Ai.AttachImages = true;
        s.Ai.ImagesConsentGiven = true;

        SettingsService.Sanitize(s);

        Assert.True(s.Ai.AttachImages);
    }

    [Fact]
    public void Sanitize_ne_deduit_rien_du_seul_consentement()
    {
        var s = Settings.CreateDefault();
        s.Ai.ImagesConsentGiven = true;    // consentement donné, réglage laissé décoché

        SettingsService.Sanitize(s);

        Assert.False(s.Ai.AttachImages);
    }

    // ─── §7.13.9, décision §2.4-16 : la révocation de l'attestation ─────────────────

    [Fact]
    public void Ecrire_un_autre_prereglage_revoque_l_attestation()
    {
        var c = new CompatProviderSettings { Preset = "mistral", ImagesAttested = true };

        c.Preset = "groq";

        Assert.False(c.ImagesAttested);
    }

    [Fact]
    public void Ecrire_un_autre_modele_revoque_l_attestation()
    {
        var c = new CompatProviderSettings { Model = "un-modele-multimodal", ImagesAttested = true };

        c.Model = "un-modele-textuel";

        Assert.False(c.ImagesAttested);
    }

    [Fact]
    public void Reecrire_la_meme_valeur_ne_revoque_rien()
    {
        // Sinon `Sanitize` — qui réécrit préréglage et modèle à chaque chargement —
        // périmerait l'attestation au premier démarrage suivant.
        var c = new CompatProviderSettings
        {
            Preset = "mistral",
            Model = "mistral-small-latest",
            ImagesAttested = true,
        };

        c.Preset = "mistral";
        c.Model = "mistral-small-latest";

        Assert.True(c.ImagesAttested);
    }

    [Fact]
    public void Sanitize_revoque_l_attestation_quand_il_corrige_le_prereglage()
    {
        var s = Settings.CreateDefault();
        s.Ai.Compat.Preset = "un-prereglage-qui-n-existe-pas";
        s.Ai.Compat.ImagesAttested = true;

        SettingsService.Sanitize(s);

        // Le préréglage inconnu retombe sur « Personnalisé » (§7.18.4.1) : c'est une
        // écriture, donc une révocation.
        Assert.Equal(SettingsBounds.CompatPresetCustom, s.Ai.Compat.Preset);
        Assert.False(s.Ai.Compat.ImagesAttested);
    }

    [Fact]
    public void Sanitize_preserve_une_attestation_coherente()
    {
        var s = Settings.CreateDefault();
        s.Ai.Compat.Preset = "mistral";
        s.Ai.Compat.Model = "mistral-small-latest";
        s.Ai.Compat.FastModel = "mistral-small-latest";
        s.Ai.Compat.ImagesAttested = true;

        SettingsService.Sanitize(s);

        Assert.True(s.Ai.Compat.ImagesAttested);
    }

    // ─── L'ordre de déclaration : l'attestation survit à l'aller-retour JSON ────────

    [Fact]
    public void L_attestation_survit_a_un_aller_retour_json()
    {
        // `ImagesAttested` est déclarée APRÈS `Preset` et `Model` : la sérialisation suit
        // l'ordre de déclaration, la lecture suit l'ordre du document — l'attestation est
        // donc posée après les deux écritures qui la révoquent. Ce test tombe si on
        // remonte le champ dans la classe.
        var before = new CompatProviderSettings
        {
            Preset = "groq",
            Model = "openai/gpt-oss-120b",
            ImagesAttested = true,
        };

        var after = JsonSerializer.Deserialize<CompatProviderSettings>(
            JsonSerializer.Serialize(before, JsonCamel), JsonCamel);

        Assert.NotNull(after);
        Assert.True(after.ImagesAttested);
        Assert.Equal("groq", after.Preset);
    }
}
