using GimboShot.Services;
using Microsoft.Win32;

namespace GimboShot.Tests;

/// <summary>Version unter „Installierte Apps“ nach einem Update aus dem Programm; mit eigenem Schlüssel, nie mit dem echten.</summary>
public sealed class InstallTests : IDisposable
{
    private readonly string _key = @"Software\GimboShotTest-" + Guid.NewGuid().ToString("N");

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_key, false);

    private void Entry(string dir)
    {
        using var k = Registry.CurrentUser.CreateSubKey(_key);
        k.SetValue("DisplayVersion", "1.1.0");
        k.SetValue("InstallLocation", dir);
    }

    private object? Value(string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(_key);
        return k?.GetValue(name);
    }

    [Fact]
    public void VersionZiehtNach()
    {
        Entry(@"C:\Programme\Gimbo Shot\"); // Inno schreibt den Ordner mit Strich am Ende
        Assert.True(InstallInfo.Refresh(@"c:\programme\gimbo shot\Gimbo Shot.exe", "1.2.0", _key));
        Assert.Equal("1.2.0", Value("DisplayVersion"));
        Assert.Equal(2, Value("MinorVersion"));
        Assert.False(InstallInfo.Refresh(@"C:\Programme\Gimbo Shot\Gimbo Shot.exe", "1.2.0", _key)); // beim nächsten Start nichts mehr
    }

    [Fact]
    public void PortableKopieLaesstDenEintrag()
    {
        Entry(@"C:\Programme\Gimbo Shot\");
        Assert.False(InstallInfo.Refresh(@"D:\Stick\Gimbo Shot.exe", "1.2.0", _key));
        Assert.Equal("1.1.0", Value("DisplayVersion"));
    }

    [Fact]
    public void OhneSetupEntstehtKeinEintrag()
    {
        Assert.False(InstallInfo.Refresh(@"C:\x\Gimbo Shot.exe", "1.2.0", _key));
        Assert.Null(Registry.CurrentUser.OpenSubKey(_key));
    }

    [Fact]
    public void AppIdStehtSoImSetup()
    {
        var iss = File.ReadAllText(Path.Combine(Repo(), "installer", "GimboShot.iss"));
        var id = InstallInfo.Key.Split('\\')[^1].Replace("_is1", "");
        Assert.Contains("AppId={" + id, iss);
    }

    private static string Repo()
    {
        var d = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(d, "README.md"))) d = Path.GetDirectoryName(d)!;
        return d;
    }
}
