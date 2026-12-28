using System.Runtime.CompilerServices;

namespace GimboShot.Tests;

internal static class Home
{
    /// <summary>Vor allem anderen: Fehlerprotokoll und Daten der Tests landen nie beim installierten Programm.</summary>
    [ModuleInitializer]
    internal static void Set() => Environment.SetEnvironmentVariable("GIMBO_SHOT_HOME", Path.Combine(Path.GetTempPath(), "gimboshot-tests"));
}
