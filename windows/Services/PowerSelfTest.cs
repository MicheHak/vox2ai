// Services/PowerSelfTest.cs — mesure des cinq crans de puissance (§7.16.10, lot 22)
//
// POURQUOI CE FICHIER EXISTE. Le §7.16 promet une échelle où l'on ARBITRE : plus haut =
// plus soigné, plus bas = plus rapide et moins cher. Cette promesse ne se vérifie ni à la
// compilation ni à l'œil — il faut cinq appels réels et une horloge. Le harnais du lot 20
// a prouvé l'utilité du procédé de la pire des façons : dès son premier passage, il a
// montré que la correction automatique n'avait JAMAIS fonctionné (Annexe D 113), là où
// aucun test unitaire ne pouvait le voir et où le fail-open rendait la panne muette.
//
// DEUX QUESTIONS À TRANCHER AVANT PUBLICATION, et elles n'ont pas de réponse théorique :
//   1. le cran 1 (Haiku, ni effort ni thinking) rend-il une CORRECTION ou une
//      COMPRESSION ? Le test terrain du 26/07 (§7.12.4) a mesuré une compression sur une
//      configuration DÉJÀ supérieure (Sonnet + effort faible). Si le cran 1 échoue de la
//      même façon, son libellé doit le dire — ou le cran doit disparaître ;
//   2. le cran 5 (Opus, effort élevé) se cogne-t-il au délai (plancher 90 s, §7.16.8) ou
//      au plafond de jetons (16384, qui couvre raisonnement ET réponse) ?
//
// COÛT. Ce harnais fait DES APPELS RÉELS, facturés sur la clé de l'utilisateur : deux
// textes × cinq crans, dont deux au tarif Opus avec raisonnement. Il ne se déclenche que
// sur demande explicite en ligne de commande, jamais depuis l'interface.
//
// CONFIDENTIALITÉ (§13). Le RAPPORT contient du texte — c'est sa raison d'être, et il est
// écrit au chemin que l'utilisateur désigne, comme la sortie de --transcribe. Le JOURNAL
// ne reçoit rien de plus qu'à l'ordinaire. Le corpus est en dur ici : aucune donnée réelle.
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace VoxLocal.Services;

public static class PowerSelfTest
{
    /// <summary>Un cas = un texte plus l'instruction qu'on lui applique. Les deux sont
    /// choisis pour SÉPARER les deux natures de retouche du §7.12.4 — celle qui demande du
    /// jugement et celle qui n'en demande pas. C'est la seule façon de voir si les crans
    /// hauts servent à quelque chose.</summary>
    private sealed record TestCase(string Id, string Nature, string Instruction, string Text);

    private static readonly TestCase[] Corpus =
    [
        // Mécanique : aucun jugement requis. Le cran 1 devrait s'en tirer aussi bien que
        // le cran 5 — si ce n'est pas le cas, le bas de l'échelle ne vaut rien.
        new("mecanique", "correction mécanique",
            "corrige les fautes d'orthographe et de grammaire, sans rien reformuler",
            "les trois fichier que tu ma envoyer son corrompu, je peu pas les ouvrir, "
            + "est ce que tu pourrai me les renvoyer stp"),

        // Jugement : c'est LA demande sur laquelle le lot 17 a mesuré une compression à
        // effort faible. Si le cran 1 rend un texte PLUS COURT que l'original, il rejoue
        // ce défaut et son libellé doit l'annoncer.
        new("jugement", "réécriture qui demande du jugement",
            "améliore ce message tel un senior prompt engineer",
            "salut, je voulais savoir si tu pouvais regarder le truc dont on a parlé, "
            + "c'est un peu urgent, merci"),
    ];

    /// <summary>
    /// Déroule le corpus aux cinq crans et écrit un rapport Markdown. Rend un code de
    /// sortie : 0 = déroulé complet, 2 = configuration manquante (prestataire non pris en
    /// charge (§7.18.8), clé absente ou IA désactivée), 1 = échec inattendu.
    /// </summary>
    public static int Run(AiRewriteService service, SettingsService settings,
                          CredentialStore credentials, string reportPath)
    {
        var ai = settings.Current.Ai;

        // §7.18.8 — AVANT tout le reste : les cinq crans sont des modèles Claude et des
        // réglages d'effort Claude (§2.1.5). Sur un autre prestataire l'échelle n'existe
        // pas, on s'arrête sans appeler personne.
        if (!SelfTestGuard.IsSupported(settings.Current))
            return Failure(reportPath, SelfTestGuard.RefusalMessage);

        if (!credentials.HasKey())
            return Failure(reportPath, "Aucune clé API enregistrée. Paramètres → IA.");
        if (!ai.Enabled)
            return Failure(reportPath, "La retouche IA est désactivée. Paramètres → IA.");

        // Le cran de l'utilisateur, à restaurer : on le déplace EN MÉMOIRE UNIQUEMENT,
        // jamais de Save(). Un diagnostic ne doit pas laisser de trace dans les réglages.
        var (originalModel, originalEffort) = (ai.Model, ai.Effort);
        var results = new List<(int Notch, TestCase TestCase, AiRewriteResult Res, long Ms)>();

        try
        {
            for (var notch = AiPower.MinLevel; notch <= AiPower.MaxLevel; notch++)
            {
                AiPower.Apply(ai, notch);
                // Le plancher de délai est figé à la construction du client (§7.16.8) :
                // sans cette invalidation, les crans hauts tourneraient sur le délai du
                // cran 1 et le harnais mesurerait des `TimedOut` imaginaires.
                service.InvalidateClient();

                foreach (var testCase in Corpus)
                {
                    var chrono = Stopwatch.StartNew();
                    var res = service.RewriteAsync(testCase.Text, testCase.Instruction, CancellationToken.None)
                                     .GetAwaiter().GetResult();
                    chrono.Stop();
                    results.Add((notch, testCase, res, chrono.ElapsedMilliseconds));
                }
            }
        }
        finally
        {
            ai.Model = originalModel;
            ai.Effort = originalEffort;
            service.InvalidateClient();
        }

        File.WriteAllText(reportPath, Drafted(results), new UTF8Encoding(true));
        return 0;
    }

    private static int Failure(string reportPath, string message)
    {
        File.WriteAllText(reportPath,
            $"# Auto-test de la puissance IA — NON DÉROULÉ\n\n{message}\n",
            new UTF8Encoding(true));
        return 2;
    }

    private static string Drafted(List<(int Notch, TestCase TestCase, AiRewriteResult Res, long Ms)> r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Auto-test de la puissance IA — lot 22 (§7.16.10)");
        sb.AppendLine();
        sb.AppendLine("Réglages restaurés en fin de test ; **rien n'a été enregistré**.");
        sb.AppendLine();

        // ── La table qui décide ───────────────────────────────────────────────
        sb.AppendLine("## Latence et coût par cran");
        sb.AppendLine();
        sb.AppendLine("| Cran | Modèle | Effort | Cas | Statut | Durée | Jetons e/s | Car. |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|");
        foreach (var (notch, testCase, res, ms) in r)
        {
            var rung = AiPower.Rung(notch);
            var chars = res.Text?.Length.ToString(CultureInfo.InvariantCulture) ?? "—";
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {notch} | `{rung.Model}` | {rung.Effort ?? "*omis*"} | {testCase.Id} | "
                          + $"{res.Status} | {ms} ms | — | {chars} |");
        }
        sb.AppendLine();

        // ── Le cran 1 rend-il une correction ou une compression ? ─────────────
        sb.AppendLine("## Le cran 1 comprime-t-il ? (§7.12.4)");
        sb.AppendLine();
        sb.AppendLine("Le lot 17 a mesuré qu'à effort faible, « améliore ce message » "
                      + "produisait une version **plus courte et plus floue**. Le cran 1 est "
                      + "en dessous de cette configuration. Un ratio inférieur à 1 sur le cas "
                      + "« jugement » confirme le défaut ; son libellé doit alors l'annoncer.");
        sb.AppendLine();
        sb.AppendLine("| Cran | Cas | Longueur d'origine | Longueur rendue | Ratio |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var (notch, testCase, res, _) in r.Where(x => x.Res.Status == AiRewriteStatus.Ok))
        {
            var ratio = testCase.Text.Length == 0 ? 0 : (double)res.Text!.Length / testCase.Text.Length;
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {notch} | {testCase.Id} | {testCase.Text.Length} | {res.Text!.Length} | {ratio:0.00} |");
        }
        sb.AppendLine();

        // ── Les textes, pour la lecture humaine ───────────────────────────────
        sb.AppendLine("## Les textes rendus");
        sb.AppendLine();
        foreach (var testCase in Corpus)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"### {testCase.Id} — {testCase.Nature}");
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"*Instruction :* « {testCase.Instruction} »");
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"*Origine ({testCase.Text.Length} car.) :* {testCase.Text}");
            sb.AppendLine();
            foreach (var (notch, _, res, ms) in r.Where(x => x.TestCase.Id == testCase.Id).OrderBy(x => x.Notch))
            {
                var rung = AiPower.Rung(notch);
                sb.AppendLine($"- **Cran {notch} ({rung.ShortLabel}, {ms} ms)** — "
                              + (res.Status == AiRewriteStatus.Ok
                                  ? res.Text
                                  : $"*{res.Status}* : {res.Message}"));
            }
            sb.AppendLine();
        }

        // ── Ce que le harnais ne peut pas juger ───────────────────────────────
        sb.AppendLine("## Ce qui reste à lire à la main");
        sb.AppendLine();
        sb.AppendLine("Le harnais mesure la latence, la longueur et les statuts. La QUALITÉ "
                      + "d'une retouche est une lecture humaine : les textes ci-dessus sont là "
                      + "pour ça. Deux vérifications de bureau restent hors de sa portée — la "
                      + "molette elle-même (bulle et badge) et la synchronisation avec la "
                      + "fenêtre de paramètres ouverte.");
        return sb.ToString();
    }
}
