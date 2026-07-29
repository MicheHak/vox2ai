// Journal des tests — hors du dossier de l'utilisateur (§10.3).
//
// Les tests construisaient un `Logger` par défaut, donc dans
// %LOCALAPPDATA%\VoxLocal\logs. Tant qu'un second écrivain mourait en silence
// (Annexe D 135), ça ne se voyait pas ; depuis le repli, chaque exécution de la suite
// y déposait un `voxlocal-{date}-pid{n}.log`. Le journal de l'utilisateur est un outil
// de diagnostic : il ne doit contenir que ce que l'application a réellement fait.
using System.IO;
using VoxLocal.Services;

namespace VoxLocal.Tests;

internal static class TestLog
{
    private static readonly string Dir =
        Path.Combine(Path.GetTempPath(), "voxlocal-tests-logs");

    /// <summary>Un journal jetable, pour les services qui en exigent un sans qu'il soit
    /// l'objet du test. La rotation à 7 jours du <see cref="Logger"/> nettoie ce dossier
    /// comme n'importe quel autre.</summary>
    public static Logger Create() => new(Dir);
}
