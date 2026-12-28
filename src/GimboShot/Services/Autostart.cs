using Microsoft.Win32;

namespace GimboShot.Services;

/// <summary>Mit Windows starten: Eintrag unter HKCU\…\Run (keine Administratorrechte nötig).</summary>
public static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Hier merkt sich Windows, was im Task-Manager unter „Autostart“ abgeschaltet wurde
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string Name = "Gimbo Shot";

    public static bool IsOn
    {
        get
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(Key);
                using var a = Registry.CurrentUser.OpenSubKey(Approved);
                return k?.GetValue(Name) is string s && s.Contains(Exe, StringComparison.OrdinalIgnoreCase) && !Blocked(a?.GetValue(Name));
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>Erstes Byte ungerade heißt abgeschaltet.</summary>
    internal static bool Blocked(object? value) => value is byte[] { Length: > 0 } b && (b[0] & 1) != 0;

    private static string Exe => Environment.ProcessPath ?? "";

    /// <summary>Eintrag setzen oder entfernen; <paramref name="minimized"/> startet nur im Infobereich.</summary>
    public static void Set(bool on, bool minimized)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            if (on && Exe.Length > 0)
            {
                k.SetValue(Name, $"\"{Exe}\"" + (minimized ? " --tray" : ""));
                using var a = Registry.CurrentUser.OpenSubKey(Approved, true);
                if (Blocked(a?.GetValue(Name))) a!.DeleteValue(Name, false);
            }
            else k.DeleteValue(Name, false);
        }
        catch
        {
            // ohne Autostart weiter
        }
    }
}
