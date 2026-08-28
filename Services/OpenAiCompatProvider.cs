// Services/OpenAiCompatProvider.cs — le prestataire « compatible OpenAI » (§7.18.4, plan 27).
//
// Un SEUL transport (`POST {base}/chat/completions`, HttpClient nu, aucune dépendance
// NuGet nouvelle) couvre OpenAI, Mistral, Groq, OpenRouter — et Ollama en local. Ce qui
// change d'un fournisseur à l'autre est une base URL et un identifiant de modèle SAISI :
// aucun identifiant tiers n'est écrit en dur ici (§7.18.6).
//
// Ce fichier ne porte, à ce stade, que des fonctions PURES — la forme de la requête et
// la lecture tolérante de la réponse. C'est la doctrine du dépôt : ce qui décide de la
// forme d'un envoi réseau se teste sans réseau (Annexe D 92/93), l'appel HTTP lui-même
// n'est jamais la preuve de quoi que ce soit. Les prompts et les schémas restent sur la
// façade AiRewriteService, partagés par tous les prestataires (§7.18.2).
using System.IO;
using System.Text;
using System.Text.Json;

namespace VoxLocal.Services;

/// <summary>
/// §7.18.4 — le transport générique « compatible OpenAI ». Ce tour ne livre que les
/// fonctions pures de mise en forme ; le transport et l'implémentation d'<see
/// cref="IAiProvider"/> suivent.
/// </summary>
public sealed class OpenAiCompatProvider
{
    /// <summary>L'identifiant de <c>ai.provider</c> et celui du fichier de clé
    /// (§7.18.7) — un seul, quel que soit le fournisseur derrière la base URL.</summary>
    public const string ProviderId = "openai-compat";

    /// <summary>
    /// §7.18.4 — l'URL d'appel à partir de la base saisie. La barre finale est le piège
    /// classique de ce genre de champ : l'utilisateur colle indifféremment
    /// <c>https://…/v1</c> ou <c>https://…/v1/</c>, et un double slash fait répondre 404
    /// à certains fournisseurs. Elle est donc normalisée ici, une fois, plutôt qu'espérée
    /// dans le champ.
    ///
    /// Une base vide rend une chaîne vide : elle n'est pas une erreur à ce niveau, c'est
    /// un prestataire non configuré — la disponibilité (§7.18.4.2) le tranche ailleurs.
    /// </summary>
    internal static string BuildEndpoint(string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) return "";
        var normalisee = baseUrl.Trim().TrimEnd('/');
        return normalisee.Length == 0 ? "" : normalisee + "/chat/completions";
    }

    /// <summary>
    /// §7.18.4 — le corps de la requête, et rien de plus. Trois absences sont
    /// DÉLIBÉRÉES, chacune tranchée au §2.1.3 du plan 27 :
    ///
    /// - pas de <c>response_format</c> : son support est inégal et certains fournisseurs
    ///   répondent 400 ; la consigne JSON passe par le prompt système
    ///   (<see cref="WithJsonInstruction"/>) ;
    /// - <c>max_tokens</c> et jamais <c>max_completion_tokens</c> : c'est le nom le plus
    ///   largement accepté par les implémentations compatibles ;
    /// - pas de <c>temperature</c> : un défaut de fournisseur bien réglé vaut mieux
    ///   qu'une valeur choisie à l'aveugle pour cinq API différentes.
    /// </summary>
    internal static string BuildChatBody(string model, string system, string user, int maxTokens)
    {
        using var flux = new MemoryStream();
        using (var ecrivain = new Utf8JsonWriter(flux))
        {
            ecrivain.WriteStartObject();
            ecrivain.WriteString("model", model);

            ecrivain.WriteStartArray("messages");
            ecrivain.WriteStartObject();
            ecrivain.WriteString("role", "system");
            ecrivain.WriteString("content", system);
            ecrivain.WriteEndObject();
            ecrivain.WriteStartObject();
            ecrivain.WriteString("role", "user");
            ecrivain.WriteString("content", user);
            ecrivain.WriteEndObject();
            ecrivain.WriteEndArray();

            ecrivain.WriteNumber("max_tokens", maxTokens);
            ecrivain.WriteEndObject();
        }
        return Encoding.UTF8.GetString(flux.ToArray());
    }

    /// <summary>
    /// §7.18.4.3 — la sortie structurée du pauvre : faute de schéma imposable, la
    /// consigne JSON est ajoutée au prompt système, en dernier, là où elle est le plus
    /// difficile à noyer. Le schéma partagé de la façade est repris tel quel : un seul
    /// schéma par usage, quel que soit le prestataire (§7.18.2).
    ///
    /// Ce n'est qu'une CONSIGNE, jamais une garantie — d'où
    /// <see cref="ExtractJsonObject"/> à la lecture, puis les gardes existantes
    /// (<see cref="AiRewriteService.TryReadOutput"/>,
    /// <see cref="AiRewriteService.IsPlausibleCorrection"/>) comme dernier filet.
    /// </summary>
    internal static string WithJsonInstruction(string systemPrompt, string schemaJson)
    {
        var consigne = """
            FORMAT DE LA RÉPONSE — impératif : réponds UNIQUEMENT par un objet JSON
            conforme à ce schéma, sans texte autour, sans préambule, sans commentaire et
            sans bloc de code.
            """;
        return systemPrompt.TrimEnd() + "\n\n" + consigne + "\n\n" + schemaJson.Trim();
    }

    /// <summary>
    /// §7.18.4.3 — extrait le premier objet <c>{…}</c> ÉQUILIBRÉ d'une réponse en texte
    /// libre. C'est le motif éprouvé d'<see cref="ActionService.TryReadJson"/>, repris
    /// ici parce que le mode de panne est le même : un modèle sans sortie structurée
    /// garantie encadre volontiers son JSON d'un « Voici… » ou d'un bloc de code.
    ///
    /// Ce qui n'est pas récupérable est rendu FAUX, jamais deviné : l'appelant a un
    /// chemin d'échec propre (§7.18.5), inventer une retouche serait pire que ne rien
    /// rendre.
    /// </summary>
    internal static bool ExtractJsonObject(string raw, out string json)
    {
        json = "";
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var texte = raw.Trim();
        int cloture = texte.IndexOf("```", StringComparison.Ordinal);
        if (cloture >= 0)
        {
            int debut = texte.IndexOf('\n', cloture);
            int fin = texte.LastIndexOf("```", StringComparison.Ordinal);
            if (debut > 0 && fin > debut) texte = texte[(debut + 1)..fin].Trim();
        }

        int ouvrante = texte.IndexOf('{');
        if (ouvrante < 0) return false;

        int profondeur = 0;
        bool dansChaine = false, echappe = false;
        for (int i = ouvrante; i < texte.Length; i++)
        {
            char c = texte[i];
            if (echappe) { echappe = false; continue; }
            if (c == '\\' && dansChaine) { echappe = true; continue; }
            if (c == '"') { dansChaine = !dansChaine; continue; }
            if (dansChaine) continue;
            if (c == '{') profondeur++;
            else if (c == '}' && --profondeur == 0)
            {
                var candidat = texte[ouvrante..(i + 1)];
                try
                {
                    using var doc = JsonDocument.Parse(candidat);
                }
                catch (JsonException) { return false; }
                json = candidat;
                return true;
            }
        }
        return false;
    }
}
