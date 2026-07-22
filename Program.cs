// Program.cs — point d'entrée explicite (lot 14, §6 du plan). Deux modes :
//   • --mcp-stdio : pont JSON-RPC MCP sur stdin/stdout, SANS WPF (donc sans le
//     mutex d'instance unique et sans charger de moteur) ; c'est un simple relais
//     vers l'instance « tray » via le named pipe. Même logique de court-circuit
//     que le mode --transcribe existant.
//   • sinon : application WPF normale (icône de zone de notification, §11).
//
// StartupObject déclaré dans VoxLocal.csproj : sans lui, WPF génère son propre
// Main (App.g.cs) et c'est lui qui servirait de point d'entrée.
// OutputType reste WinExe : aucune console noire ne clignote au démarrage normal.
// Quand Claude Code lance « VoxLocal.exe --mcp-stdio », il redirige lui-même
// stdin/stdout, donc Console.OpenStandard* fonctionne.
using VoxLocal.Services;

namespace VoxLocal;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--mcp-stdio"))
            return McpStdioBridge.RunAsync().GetAwaiter().GetResult();   // pas de WPF

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
