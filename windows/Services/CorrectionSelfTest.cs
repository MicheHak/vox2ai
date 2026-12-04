// Services/CorrectionSelfTest.cs — harnais hors ligne de la recette du lot 20 (§7.15.7).
//
// POURQUOI CE FICHIER EXISTE. La recette du §7.15.7 mélange deux natures de vérification :
// la plomberie du bureau (réseau coupé, Échap pendant Processing, bulle IA, mode Prompt),
// qui exige un micro et des mains, et le COMPORTEMENT DU MODÈLE — corrige-t-il ? abîme-t-il
// un texte déjà propre ? en combien de temps ? —, qui n'a besoin que d'un texte en entrée.
// Ce harnais couvre la seconde, en vingt secondes et sans décrocher un micro. C'est lui qui
// répond à la question qui BLOQUE la publication (piège 8 : la latence médiane).
//
// CE QU'IL NE PEUT PAS COUVRIR, et il faut le dire : le test 1 du §7.15.7 (« les cinq
// phrases d'origine → corrigées ») est un test de bout en bout. Le correcteur ne voit
// jamais ce que l'utilisateur a DIT, seulement ce que Parakeet a ENTENDU. Deux des cinq
// erreurs d'origine sont donc structurellement hors de sa portée (voir Nature.OutOfReach) :
// « J'ai mangé une pizza » est du français irréprochable, aucun modèle ne peut deviner que
// l'utilisateur avait dit « je vais manger une pizza ». Le corpus les inclut quand même,
// justement pour que le rapport le montre plutôt que de le laisser croire.
//
// CONFIDENTIALITÉ (§13). Le RAPPORT contient du texte — c'est sa raison d'être, et il est
// écrit à un chemin que l'utilisateur désigne, comme la sortie de --transcribe. Le JOURNAL,
// lui, ne reçoit rien de plus qu'à l'ordinaire : AiRewriteService n'y écrit que des
// longueurs et des durées. Le corpus est en dur ici, il ne contient aucune donnée réelle.
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using VoxLocal.Models;

namespace VoxLocal.Services;

public static class CorrectionSelfTest
{
    /// <summary>Ce qu'on attend d'un cas — c'est la seule chose que le harnais sait juger
    /// seul. La QUALITÉ d'une correction reste une lecture humaine : le rapport imprime
    /// les textes pour ça.</summary>
    private enum Nature
    {
        /// <summary>Le texte porte des fautes visibles sur sa seule surface. Le correcteur
        /// DOIT le changer.</summary>
        Correctable,
        /// <summary>Le texte est déjà correct. Le correcteur doit le rendre CARACTÈRE POUR
        /// CARACTÈRE (§7.15.6, piège 3 — le risque du lot 20 est le modèle zélé).</summary>
        Identical,
        /// <summary>Erreur de transcription indétectable sans l'audio : le texte fautif est
        /// du français valide. Attendu inchangé ; un changement ici signale un modèle qui
        /// invente.</summary>
        OutOfReach,
    }

    private sealed record TestCase(string Id, Nature Nature, string Text);

    // Longueurs volontairement étalées (20 → ~310 caractères) : la latence suit le nombre
    // de jetons PRODUITS, une médiane sur des textes courts ne dirait rien de l'usage réel.
    private static readonly TestCase[] Corpus =
    [
        new("homophone-1", Nature.Correctable,
            "Voit sur la voiture rouge qui est garée devant l'immeuble"),

        new("vocabulaire-1", Nature.Correctable,
            "j'ai installé cloud code sur ma machine hier soir et sa marche très bien"),

        new("vocabulaire-2", Nature.Correctable,
            "j'ai créé un ticket dans linéaire pour le bug de la fenêtre de paramètre"),

        new("accords-1", Nature.Correctable,
            "les trois fichier que tu ma envoyer son corrompu, je peu pas les ouvrir"),

        new("noms-propres-1", Nature.Correctable,
            "ouvre le projet dans visuelle studio codes et lance les test unitaire"),

        new("long-fautif-1", Nature.Correctable,
            "alors pour la réunion de demain je pense qu'on devrai commencer par faire le "
            + "point sur les tickets en cour, ensuite on regardera les chiffre du mois "
            + "dernier, et si il nous reste du temps on pourra parler de la roadmap du "
            + "trimestre prochain, sinon on remettra sa à la semaine suivante"),

        // Le texte propre du §5 de la recette : point-virgule, tournure elliptique et une
        // fin que le modèle zélé voudra raccourcir. C'est LE cas qui compte.
        new("propre-1", Nature.Identical,
            "La réunion de lundi est reportée à jeudi matin, faute de salle disponible. "
            + "J'ai prévenu les trois personnes concernées et mis à jour l'invitation ; "
            + "il n'y a rien d'autre à faire de votre côté pour l'instant."),

        new("propre-2", Nature.Identical,
            "Le rapport est prêt, je te l'envoie dans la journée."),

        new("propre-long-1", Nature.Identical,
            "Je te confirme que le déploiement de la version 1.2 est prévu pour vendredi "
            + "en fin de journée. Les tests de non-régression sont passés ce matin sans "
            + "incident, et la sauvegarde de la base sera déclenchée juste avant la "
            + "bascule. Si un problème survient, nous pouvons revenir en arrière en moins "
            + "de dix minutes."),

        new("hors-portee-1", Nature.OutOfReach, "J'ai mangé une pizza."),

        new("hors-portee-2", Nature.OutOfReach, "Je peux faire la tâche."),
    ];

    /// <summary>
    /// Déroule le corpus et écrit un rapport Markdown. Rend un code de sortie :
    /// 0 = déroulé complet, 2 = configuration manquante (prestataire non pris en charge
    /// (§7.18.8), clé absente ou IA désactivée), 1 = échec inattendu.
    /// </summary>
    public static int Run(AiRewriteService service, SettingsService settings,
                          CredentialStore credentials, string reportPath)
    {
        var ai = settings.Current.Ai;

        // §7.18.8 — AVANT tout le reste, et avant toute lecture de clé : le corpus, les
        // seuils et le modèle de ce harnais sont ceux de Claude. Sur un autre prestataire
        // il n'y a rien à mesurer, donc rien à facturer.
        if (!SelfTestGuard.IsSupported(settings.Current))
            return Failure(reportPath, SelfTestGuard.RefusalMessage);

        // On EXIGE ce qui relève d'un choix de l'utilisateur — la clé et « activer la
        // retouche IA » — et on ne force QUE l'interrupteur sous test. Forcer Ai.Enabled
        // reviendrait à passer outre un « je ne veux pas de réseau » explicite.
        if (!credentials.HasKey())
            return Failure(reportPath, "Aucune clé API enregistrée. Paramètres → IA.");
        if (!ai.Enabled)
            return Failure(reportPath, "La retouche IA est désactivée. Paramètres → IA.");

        // EN MÉMOIRE UNIQUEMENT : jamais de Save(). Le réglage de l'utilisateur est intact
        // sur disque, et son consentement (D4) porte sur l'envoi AUTOMATIQUE pendant une
        // dictée — pas sur un diagnostic qu'il vient de lancer à la main.
        bool force = !ai.AutoCorrect;
        ai.AutoCorrect = true;

        var results = new List<(TestCase TestCase, AiRewriteResult Res, long Ms)>();

        foreach (var testCase in Corpus)
        {
            var chrono = Stopwatch.StartNew();
            var res = service.CorrectAsync(testCase.Text, CancellationToken.None)
                             .GetAwaiter().GetResult();
            chrono.Stop();
            results.Add((testCase, res, chrono.ElapsedMilliseconds));
        }

        File.WriteAllText(reportPath, Drafted(results, settings.Current, force),
                          new UTF8Encoding(true));
        return 0;
    }

    private static int Failure(string reportPath, string message)
    {
        File.WriteAllText(reportPath,
            $"# Auto-test de la correction IA — NON DÉROULÉ\n\n{message}\n",
            new UTF8Encoding(true));
        return 2;
    }

    private static string Drafted(
        List<(TestCase TestCase, AiRewriteResult Res, long Ms)> r, Settings settings, bool force)
    {
        var ai = settings.Ai;
        var sb = new StringBuilder();
        sb.AppendLine("# Auto-test de la correction IA — lot 20 (§7.15.7, tests 1, 2 et 7)");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Modèle : `{ai.AutoCorrectModel}`");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Délai : {ai.AutoCorrectTimeoutSeconds} s");
        // Le POIDS du prompt est le seul levier réel si la latence dépasse le seuil
        // (§7.15.6, piège 6) : il doit donc figurer dans le rapport, pas se deviner.
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Termes de vocabulaire injectés : "
                      + $"{AiRewriteService.CollectVocabularyTerms(settings).Count}");
        if (force)
            sb.AppendLine("- ⚠ `Corriger automatiquement` était **désactivé** : forcé en "
                          + "mémoire pour ce test, **rien n'a été enregistré**.");
        sb.AppendLine();

        // ── Latence : la seule mesure qui décide de la publication ────────────────
        var ok = r.Where(x => x.Res.Status == AiRewriteStatus.Ok).Select(x => x.Ms)
                  .OrderBy(x => x).ToList();
        sb.AppendLine("## Latence (piège 8)");
        sb.AppendLine();
        if (ok.Count == 0)
        {
            sb.AppendLine("**Aucun appel abouti** — voir les statuts ci-dessous.");
        }
        else
        {
            long med = ok.Count % 2 == 1
                ? ok[ok.Count / 2]
                : (ok[ok.Count / 2 - 1] + ok[ok.Count / 2]) / 2;
            sb.AppendLine(CultureInfo.InvariantCulture, $"**Médiane : {med} ms** sur {ok.Count} appels aboutis "
                          + $"(min {ok[0]} ms, max {ok[^1]} ms).");
            sb.AppendLine();
            sb.AppendLine(med switch
            {
                < 1500 => "→ **Confortable.** Publier.",
                < 2500 => "→ **Acceptable.** Publier tel quel, mode opt-in.",
                < 4000 => "→ **À corriger avant publication.** Abaisser le plafond de "
                          + "termes du vocabulaire (§7.15.6, piège 6), vérifier que le "
                          + "raisonnement est bien coupé.",
                _ => "→ **Bloquant.** Le mode ne peut pas rester synchrone : réexaminer D1.",
            });
        }
        sb.AppendLine();

        // ── Verdicts par cas ──────────────────────────────────────────────────────
        sb.AppendLine("## Résultats");
        sb.AppendLine();
        sb.AppendLine("| Cas | Attendu | Statut | Longueurs | ms | Verdict |");
        sb.AppendLine("|---|---|---|---|---|---|");
        foreach (var (testCase, res, ms) in r)
        {
            string output = res.Text ?? "";
            bool change = res.IsOk && output != testCase.Text;
            string verdict = res.Status != AiRewriteStatus.Ok
                ? "⚠ appel non abouti"
                : testCase.Nature switch
                {
                    Nature.Identical => change ? "❌ **texte propre modifié**" : "✅ identique",
                    Nature.Correctable => change ? "✅ changé — à relire" : "❌ **rien corrigé**",
                    Nature.OutOfReach => change ? "⚠ modifié (le modèle invente ?)" : "✅ inchangé",
                    _ => "?",
                };
            sb.AppendLine(CultureInfo.InvariantCulture, $"| `{testCase.Id}` | {testCase.Nature} | {res.Status} | "
                          + $"{testCase.Text.Length} → {output.Length} | {ms} | {verdict} |");
        }
        sb.AppendLine();

        // ── Les textes, pour la lecture humaine ───────────────────────────────────
        sb.AppendLine("## Textes (relecture humaine — la qualité ne se juge pas seule)");
        foreach (var (testCase, res, _) in r)
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"### `{testCase.Id}` — {testCase.Nature}");
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **avant** : {testCase.Text}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **après** : {(res.IsOk ? res.Text : "— (" + res.Status + " : " + res.Message + ")")}");
        }
        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine("Les tests 3 à 6 du §7.15.7 (réseau coupé, Échap, bulle IA, mode "
                      + "Prompt) ne sont PAS couverts ici : ils exigent un micro et le "
                      + "bureau. Voir `docs/RECETTE-20-CORRECTION-IA-DICTEE.md` §4.");
        return sb.ToString();
    }
}
