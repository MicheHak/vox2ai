// Point unique « fenêtre outil non activable » (audit §2-O3, lot J2).
//
// Pourquoi ce test existe : trois `OnSourceInitialized` identiques (badge, bulle, HUD de
// puissance) posaient à la main WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW — l'invariant le plus
// non négociable du produit (§7.2), dupliqué en trois exemplaires. `Win32.MakeNoActivate‑
// ToolWindow(hwnd)` en fait une source unique greppable. Ce test vérifie qu'après l'appel
// les DEUX styles sont réellement posés sur une fenêtre réelle : une méthode au corps vide
// laisserait ces bits à zéro (le témoin le prouve — une fenêtre neuve n'en porte aucun).
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using VoxLocal.Native;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Collection « WPF » : ce test réalise le HWND d'une fenêtre réelle sur un thread
/// STA — sérialisé avec les autres tests d'interface, jamais joué en parallèle.</summary>
[Collection("WPF")]
public class NoActivateToolWindowTests
{
    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current is null)
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                action();
            }
            catch (Exception ex) { captured = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
    }

    /// <summary>§7.2, §2-O3 — après l'appel, la fenêtre porte WS_EX_NOACTIVATE (ne vole
    /// jamais le focus) ET WS_EX_TOOLWINDOW (hors Alt+Tab et barre des tâches). C'est le
    /// corps exact des trois `OnSourceInitialized` fusionnés.</summary>
    [Fact]
    public void PoseLesDeuxStylesSurUneFenetreReelle()
    {
        RunOnStaThread(() =>
        {
            var window = new Window();
            try
            {
                var hwnd = new WindowInteropHelper(window).EnsureHandle();
                Assert.NotEqual(IntPtr.Zero, hwnd);

                // Témoin : une fenêtre neuve ne porte NI l'un NI l'autre — ce qui rend
                // l'assertion « après » discriminante (un corps vide n'y changerait rien).
                long before = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
                Assert.Equal(0L, before & Win32.WS_EX_NOACTIVATE);
                Assert.Equal(0L, before & Win32.WS_EX_TOOLWINDOW);

                Win32.MakeNoActivateToolWindow(hwnd);

                long after = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
                Assert.Equal((long)Win32.WS_EX_NOACTIVATE, after & Win32.WS_EX_NOACTIVATE);
                Assert.Equal((long)Win32.WS_EX_TOOLWINDOW, after & Win32.WS_EX_TOOLWINDOW);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
