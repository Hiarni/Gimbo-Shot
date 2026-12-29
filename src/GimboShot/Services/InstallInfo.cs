using Microsoft.Win32;

namespace GimboShot.Services;

/// <summary>Eintrag des Setups unter „Installierte Apps“. Das eigene Update tauscht nur die EXE, die Version dort muss Gimbo Shot selbst nachtragen (wie Gimbo Converter).</summary>
internal static class InstallInfo
{
    /// <summary>AppId aus installer\GimboShot.iss; Inno Setup hängt „_is1“ an.</summary>
    internal const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{B7F2F802-D71F-40CD-AC55-5D2B8859C2E8}_is1";

    /// <returns>Ob etwas zu ändern war. Eine portable Kopie an anderem Ort lässt den Eintrag in Ruhe.</returns>
    public static bool Refresh(string exe, string version, string key = Key)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(key, writable: true);
            if (version.Length == 0 || k?.GetValue("InstallLocation") is not string dir || !Same(dir, Path.GetDirectoryName(exe)) || k.GetValue("DisplayVersion") as string == version) return false;
            k.SetValue("DisplayVersion", version);
            if (Version.TryParse(version, out var v))
            {
                k.SetValue("MajorVersion", v.Major, RegistryValueKind.DWord);
                k.SetValue("MinorVersion", v.Minor, RegistryValueKind.DWord);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            App.Log(e); // nur die Anzeige bleibt alt
            return false;
        }
    }

    private static bool Same(string a, string? b) =>
        a.Length > 0 && b is { Length: > 0 } && Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)).Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
}
