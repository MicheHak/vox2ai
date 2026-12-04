// Tests/TextInjectionAsyncTests.cs — §8.7 (audit Astra, AST-07), lot [D1a].
//
// Quatre garanties, chacune prouvée sur le VRAI chemin d'injection (`TextInjector`) : seule
// la frontière plateforme est doublée. Le fil appelant ne s'arrête plus (contrat 1), les
// transactions presse-papiers ne s'entrelacent pas (contrat 3), la cible est revalidée dans
// le worker juste avant l'effet (contrat 4), les deux politiques de réactivation restent
// distinctes (contrat 5) et une attente abandonnée ne produit aucun collage tardif
// (contrat 6).
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Double de <see cref="IInjectionPlatform"/> : il ENREGISTRE, il ne fait rien.</summary>
internal sealed class FakeInjectionPlatform : IInjectionPlatform
{
    private readonly object _sync = new();

    public IntPtr Target { get; set; } = new(1);
    public IntPtr Foreground { get; set; } = new(1);
    public bool WindowExists { get; set; } = true;
    public ClipboardSnapshot? Before { get; set; } = new ClipboardSnapshot(false, false, "");
    public bool SetSucceeds { get; set; } = true;

    /// <summary>Journal ordonné des opérations, préfixé par le texte de la transaction.</summary>
    public List<string> Journal { get; } = new();

    public int Pastes { get; private set; }
    public int Reactivations { get; private set; }
    public string? Restored { get; private set; }
    public string? LastSet { get; private set; }

    /// <summary>Bloque la pose du texte jusqu'à libération — sert à observer l'appelant.</summary>
    public ManualResetEventSlim? BlockOnSet { get; set; }

    /// <summary>Joué pendant la temporisation de propagation (§8.2) : c'est là que le monde
    /// extérieur bouge — la cible change, l'utilisateur annule.</summary>
    public Action? DuringPause { get; set; }

    /// <summary>Vraie attente, pour élargir la fenêtre d'entrelacement du test de
    /// sérialisation.</summary>
    public int PauseMs { get; set; }

    private void Trace(string what)
    {
        lock (_sync) Journal.Add(what);
    }

    public bool IsWindow(IntPtr hwnd) => WindowExists;

    public IntPtr GetForegroundWindow() => Foreground;

    public void Reactivate(IntPtr hwnd)
    {
        Reactivations++;
        Foreground = hwnd;
    }

    public ClipboardSnapshot? ReadClipboard()
    {
        Trace("lire");
        return Before;
    }

    public bool SetTranscribedText(string text)
    {
        BlockOnSet?.Wait();
        Trace($"poser:{text}");
        LastSet = text;
        return SetSucceeds;
    }

    public bool RestoreUserText(string text)
    {
        Trace($"restaurer:{text}");
        Restored = text;
        return true;
    }

    public void Pause(int ms)
    {
        DuringPause?.Invoke();
        if (PauseMs > 0) Thread.Sleep(PauseMs);
    }

    public void SendPaste()
    {
        Pastes++;
        Trace("coller");
    }
}

public class TextInjectionAsyncTests
{
    private static TextInjector Injector(FakeInjectionPlatform platform)
        => new(TestLog.Create(), platform);

    /// <summary>§8.7 contrat 1 — l'appelant confie et repart. Avec l'ancien `thread.Join()`,
    /// l'appel n'aurait même pas rendu la main tant que le presse-papiers reste verrouillé :
    /// c'est le fil UI, et donc les hooks bas niveau, qui s'arrêtaient.</summary>
    [Fact]
    public async Task Le_fil_appelant_continue_pendant_la_sequence()
    {
        using var barrier = new ManualResetEventSlim(false);
        var platform = new FakeInjectionPlatform { BlockOnSet = barrier };
        var work = Injector(platform).InjectAsync("bonjour", platform.Target,
            preserveClipboard: true, ForegroundPolicy.Reactivate);

        // L'appelant vaque : la séquence est en cours, il n'est pas dedans.
        int turns = 0;
        for (int i = 0; i < 50 && !work.IsCompleted; i++)
        {
            turns++;
            await Task.Delay(1);
        }
        Assert.False(work.IsCompleted);
        Assert.True(turns > 0);

        barrier.Set();
        var report = await work;
        Assert.Equal(InjectionOutcome.Injected, report.Outcome);
    }

    /// <summary>§8.7 contrat 4 — la cible change PENDANT l'attente : le worker la relit
    /// immédiatement avant l'effet et ne colle pas dans la fenêtre d'à côté.</summary>
    [Fact]
    public async Task La_cible_qui_change_pendant_l_attente_n_est_jamais_collee()
    {
        var platform = new FakeInjectionPlatform();
        platform.DuringPause = () => platform.Foreground = new IntPtr(999);

        var report = await Injector(platform).InjectAsync("bonjour", platform.Target,
            preserveClipboard: true, ForegroundPolicy.Reactivate);

        Assert.Equal(InjectionOutcome.TargetLost, report.Outcome);
        Assert.Equal(0, platform.Pastes);
        // Le texte est dans le presse-papiers : le repli « texte copié » reste honnête.
        Assert.Equal("bonjour", platform.LastSet);
    }

    /// <summary>§8.7 contrat 6 — annulation avant le collage : zéro `SendInput` tardif.</summary>
    [Fact]
    public async Task L_annulation_pendant_l_attente_ne_colle_rien()
    {
        using var cts = new CancellationTokenSource();
        var platform = new FakeInjectionPlatform();
        platform.DuringPause = cts.Cancel;

        var report = await Injector(platform).InjectAsync("bonjour", platform.Target,
            preserveClipboard: true, ForegroundPolicy.Reactivate, cts.Token);

        Assert.Equal(InjectionOutcome.Canceled, report.Outcome);
        Assert.Equal(0, platform.Pastes);
    }

    /// <summary>§8.7 contrat 3 — deux remises simultanées : une transaction à la fois. Sans
    /// le verrou, les deux séquences s'entrelacent et l'une restaure le contenu de
    /// l'autre.</summary>
    [Fact]
    public async Task Deux_remises_simultanees_ne_s_entrelacent_pas()
    {
        var platform = new FakeInjectionPlatform
        {
            Before = new ClipboardSnapshot(true, false, "avant"),
            PauseMs = 15,
        };
        var injector = Injector(platform);

        var one = injector.InjectAsync("alpha", platform.Target, true, ForegroundPolicy.Reactivate);
        var two = injector.InjectAsync("beta", platform.Target, true, ForegroundPolicy.Reactivate);
        await Task.WhenAll(one, two);

        Assert.Equal(InjectionOutcome.Injected, one.Result.Outcome);
        Assert.Equal(InjectionOutcome.Injected, two.Result.Outcome);

        // Chaque transaction va de son « lire » à son « restaurer » sans qu'un texte
        // étranger n'apparaisse au milieu.
        var journal = platform.Journal;
        Assert.Equal(8, journal.Count);
        var first = journal[1]["poser:".Length..];
        var second = first == "alpha" ? "beta" : "alpha";
        Assert.Equal(
            new[] { "lire", $"poser:{first}", "coller", "restaurer:avant",
                    "lire", $"poser:{second}", "coller", "restaurer:avant" },
            journal);
    }

    /// <summary>§8.7 contrat 5 — la retouche de sélection ne réactive JAMAIS (§7.13.6).</summary>
    [Fact]
    public async Task La_retouche_ne_reactive_jamais_sa_cible()
    {
        var platform = new FakeInjectionPlatform { Foreground = new IntPtr(42) };

        var report = await Injector(platform).InjectAsync("bonjour", platform.Target,
            preserveClipboard: true, ForegroundPolicy.RequireForeground);

        Assert.Equal(InjectionOutcome.TargetLost, report.Outcome);
        Assert.Equal(0, platform.Reactivations);
        Assert.Equal(0, platform.Pastes);
        Assert.Equal("bonjour", platform.LastSet);
    }

    /// <summary>§8.7 contrat 5, l'autre moitié — la dictée ordinaire, elle, ramène sa cible
    /// au premier plan (§8.6). Fondre les deux politiques casserait l'un des deux cas.</summary>
    [Fact]
    public async Task La_dictee_ordinaire_reactive_sa_cible()
    {
        var platform = new FakeInjectionPlatform { Foreground = new IntPtr(42) };

        var report = await Injector(platform).InjectAsync("bonjour", platform.Target,
            preserveClipboard: true, ForegroundPolicy.Reactivate);

        Assert.Equal(InjectionOutcome.Injected, report.Outcome);
        Assert.Equal(1, platform.Reactivations);
        Assert.Equal(1, platform.Pastes);
    }

    /// <summary>§8.4 inchangé : seul un contenu TEXTUEL est restauré, et le non-textuel
    /// écrasé est annoncé — l'injection a lieu quand même.</summary>
    [Fact]
    public async Task Le_contenu_non_textuel_est_ecrase_mais_annonce()
    {
        var platform = new FakeInjectionPlatform { Before = new ClipboardSnapshot(false, true, "") };

        var report = await Injector(platform).InjectAsync("bonjour", platform.Target,
            preserveClipboard: true, ForegroundPolicy.Reactivate);

        Assert.Equal(InjectionOutcome.Injected, report.Outcome);
        Assert.Null(platform.Restored);
        Assert.Contains("non textuel", report.UserNotice);
    }

    /// <summary>§8.7 contrat 2 — il ne reste AUCUN point d'entrée synchrone. Un pont
    /// « transitoire » (<c>GetAwaiter().GetResult()</c>) laisserait le défaut entier : c'est
    /// lui qui bloquerait le fil UI le jour où le presse-papiers est verrouillé. La classe ne
    /// doit donc plus offrir la méthode qui permettrait d'en réintroduire un sans le voir.</summary>
    [Fact]
    public void L_injecteur_n_offre_plus_aucun_point_d_entree_bloquant()
    {
        var synchronous = typeof(TextInjector)
            .GetMethods(System.Reflection.BindingFlags.Public
                        | System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => !typeof(Task).IsAssignableFrom(m.ReturnType))
            .Select(m => m.Name)
            .ToArray();

        Assert.Empty(synchronous);
    }

    /// <summary>§8.7 contrat 6 — une copie déjà abandonnée n'écrit pas le presse-papiers.</summary>
    [Fact]
    public async Task Une_copie_annulee_n_ecrit_rien()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var platform = new FakeInjectionPlatform();

        Assert.False(await Injector(platform).CopyToClipboardAsync("bonjour", cts.Token));
        Assert.Null(platform.LastSet);
    }
}
