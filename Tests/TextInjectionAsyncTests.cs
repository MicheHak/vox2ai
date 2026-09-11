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
        using var barriere = new ManualResetEventSlim(false);
        var plateforme = new FakeInjectionPlatform { BlockOnSet = barriere };
        var travail = Injector(plateforme).InjectAsync("bonjour", plateforme.Target,
            preserveClipboard: true, ForegroundPolicy.Reactivate);

        // L'appelant vaque : la séquence est en cours, il n'est pas dedans.
        int tours = 0;
        for (int i = 0; i < 50 && !travail.IsCompleted; i++)
        {
            tours++;
            await Task.Delay(1);
        }
        Assert.False(travail.IsCompleted);
        Assert.True(tours > 0);

        barriere.Set();
        var rapport = await travail;
        Assert.Equal(InjectionOutcome.Injected, rapport.Outcome);
    }

    /// <summary>§8.7 contrat 4 — la cible change PENDANT l'attente : le worker la relit
    /// immédiatement avant l'effet et ne colle pas dans la fenêtre d'à côté.</summary>
    [Fact]
    public async Task La_cible_qui_change_pendant_l_attente_n_est_jamais_collee()
    {
        var plateforme = new FakeInjectionPlatform();
        plateforme.DuringPause = () => plateforme.Foreground = new IntPtr(999);

        var rapport = await Injector(plateforme).InjectAsync("bonjour", plateforme.Target,
            preserveClipboard: true, ForegroundPolicy.Reactivate);

        Assert.Equal(InjectionOutcome.TargetLost, rapport.Outcome);
        Assert.Equal(0, plateforme.Pastes);
        // Le texte est dans le presse-papiers : le repli « texte copié » reste honnête.
        Assert.Equal("bonjour", plateforme.LastSet);
    }

    /// <summary>§8.7 contrat 6 — annulation avant le collage : zéro `SendInput` tardif.</summary>
    [Fact]
    public async Task L_annulation_pendant_l_attente_ne_colle_rien()
    {
        using var cts = new CancellationTokenSource();
        var plateforme = new FakeInjectionPlatform();
        plateforme.DuringPause = cts.Cancel;

        var rapport = await Injector(plateforme).InjectAsync("bonjour", plateforme.Target,
            preserveClipboard: true, ForegroundPolicy.Reactivate, cts.Token);

        Assert.Equal(InjectionOutcome.Canceled, rapport.Outcome);
        Assert.Equal(0, plateforme.Pastes);
    }

    /// <summary>§8.7 contrat 3 — deux remises simultanées : une transaction à la fois. Sans
    /// le verrou, les deux séquences s'entrelacent et l'une restaure le contenu de
    /// l'autre.</summary>
    [Fact]
    public async Task Deux_remises_simultanees_ne_s_entrelacent_pas()
    {
        var plateforme = new FakeInjectionPlatform
        {
            Before = new ClipboardSnapshot(true, false, "avant"),
            PauseMs = 15,
        };
        var injecteur = Injector(plateforme);

        var un = injecteur.InjectAsync("alpha", plateforme.Target, true, ForegroundPolicy.Reactivate);
        var deux = injecteur.InjectAsync("beta", plateforme.Target, true, ForegroundPolicy.Reactivate);
        await Task.WhenAll(un, deux);

        Assert.Equal(InjectionOutcome.Injected, un.Result.Outcome);
        Assert.Equal(InjectionOutcome.Injected, deux.Result.Outcome);

        // Chaque transaction va de son « lire » à son « restaurer » sans qu'un texte
        // étranger n'apparaisse au milieu.
        var journal = plateforme.Journal;
        Assert.Equal(8, journal.Count);
        var premier = journal[1]["poser:".Length..];
        var second = premier == "alpha" ? "beta" : "alpha";
        Assert.Equal(
            new[] { "lire", $"poser:{premier}", "coller", "restaurer:avant",
                    "lire", $"poser:{second}", "coller", "restaurer:avant" },
            journal);
    }

    /// <summary>§8.7 contrat 5 — la retouche de sélection ne réactive JAMAIS (§7.13.6).</summary>
    [Fact]
    public async Task La_retouche_ne_reactive_jamais_sa_cible()
    {
        var plateforme = new FakeInjectionPlatform { Foreground = new IntPtr(42) };

        var rapport = await Injector(plateforme).InjectAsync("bonjour", plateforme.Target,
            preserveClipboard: true, ForegroundPolicy.RequireForeground);

        Assert.Equal(InjectionOutcome.TargetLost, rapport.Outcome);
        Assert.Equal(0, plateforme.Reactivations);
        Assert.Equal(0, plateforme.Pastes);
        Assert.Equal("bonjour", plateforme.LastSet);
    }

    /// <summary>§8.7 contrat 5, l'autre moitié — la dictée ordinaire, elle, ramène sa cible
    /// au premier plan (§8.6). Fondre les deux politiques casserait l'un des deux cas.</summary>
    [Fact]
    public async Task La_dictee_ordinaire_reactive_sa_cible()
    {
        var plateforme = new FakeInjectionPlatform { Foreground = new IntPtr(42) };

        var rapport = await Injector(plateforme).InjectAsync("bonjour", plateforme.Target,
            preserveClipboard: true, ForegroundPolicy.Reactivate);

        Assert.Equal(InjectionOutcome.Injected, rapport.Outcome);
        Assert.Equal(1, plateforme.Reactivations);
        Assert.Equal(1, plateforme.Pastes);
    }

    /// <summary>§8.4 inchangé : seul un contenu TEXTUEL est restauré, et le non-textuel
    /// écrasé est annoncé — l'injection a lieu quand même.</summary>
    [Fact]
    public async Task Le_contenu_non_textuel_est_ecrase_mais_annonce()
    {
        var plateforme = new FakeInjectionPlatform { Before = new ClipboardSnapshot(false, true, "") };

        var rapport = await Injector(plateforme).InjectAsync("bonjour", plateforme.Target,
            preserveClipboard: true, ForegroundPolicy.Reactivate);

        Assert.Equal(InjectionOutcome.Injected, rapport.Outcome);
        Assert.Null(plateforme.Restored);
        Assert.Contains("non textuel", rapport.UserNotice);
    }

    /// <summary>§8.7 contrat 2 — il ne reste AUCUN point d'entrée synchrone. Un pont
    /// « transitoire » (<c>GetAwaiter().GetResult()</c>) laisserait le défaut entier : c'est
    /// lui qui bloquerait le fil UI le jour où le presse-papiers est verrouillé. La classe ne
    /// doit donc plus offrir la méthode qui permettrait d'en réintroduire un sans le voir.</summary>
    [Fact]
    public void L_injecteur_n_offre_plus_aucun_point_d_entree_bloquant()
    {
        var synchrones = typeof(TextInjector)
            .GetMethods(System.Reflection.BindingFlags.Public
                        | System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => !typeof(Task).IsAssignableFrom(m.ReturnType))
            .Select(m => m.Name)
            .ToArray();

        Assert.Empty(synchrones);
    }

    /// <summary>§8.7 contrat 6 — une copie déjà abandonnée n'écrit pas le presse-papiers.</summary>
    [Fact]
    public async Task Une_copie_annulee_n_ecrit_rien()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var plateforme = new FakeInjectionPlatform();

        Assert.False(await Injector(plateforme).CopyToClipboardAsync("bonjour", cts.Token));
        Assert.Null(plateforme.LastSet);
    }
}
