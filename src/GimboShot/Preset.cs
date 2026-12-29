using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Editor;

namespace GimboShot;

/// <summary>Eigene Vorlage: was aufgenommen wird, was damit geschieht und wohin es geht, alles auf einer Taste.</summary>
public sealed class Preset
{
    public string Name { get; set; } = "";
    public Mode Mode { get; set; } = Mode.Region;
    public string Key { get; set; } = "";
    /// <summary>Leer, shadow, torn, border, backdrop oder gray.</summary>
    public string Effect { get; set; } = "";
    public List<string> Targets { get; set; } = ["file"];
    /// <summary>null heißt: wie unter „Speichern“ eingestellt.</summary>
    public string? Folder { get; set; }
    public string? Format { get; set; }
    public int? Delay { get; set; }

    public static readonly Mode[] Modes = [Mode.Region, Mode.Last, Mode.PickWindow, Mode.Window, Mode.Element, Mode.Screen, Mode.Scroll];
    public static readonly string[] Effects = ["", "shadow", "torn", "border", "backdrop", "gray"];

    public static string NameOf(Mode m) => m switch
    {
        Mode.Last => L.T("Letzter Bereich", "Last region"),
        Mode.PickWindow => L.T("Fenster aussuchen", "Pick a window"),
        Mode.Window => L.T("Aktives Fenster", "Active window"),
        Mode.Element => L.T("Elemente", "Elements"),
        Mode.Screen => L.T("Ganzer Bildschirm", "Full screen"),
        Mode.Scroll => L.T("Scrollend", "Scrolling"),
        _ => L.T("Bereich", "Region"),
    };

    public static string NameOf(string effect) => effect switch
    {
        "shadow" => L.T("Schatten", "Drop shadow"),
        "torn" => L.T("Abgerissener Rand", "Torn edge"),
        "border" => L.T("Rahmen", "Border"),
        "backdrop" => L.T("Hintergrund mit Farbverlauf", "Gradient background"),
        "gray" => L.T("Graustufen", "Greyscale"),
        _ => L.T("Keiner", "None"),
    };

    public BitmapSource Finish(BitmapSource b) => Effect switch
    {
        "shadow" => Editor.Effects.Shadow(b),
        "torn" => Editor.Effects.Torn(b),
        "border" => Editor.Effects.Border(b, Colors.Black, 2),
        "backdrop" => Backdrop.Apply(b, App.Settings.BackLook, App.Settings.BackMargin, App.Settings.BackRadius),
        "gray" => Editor.Effects.Gray(b),
        _ => b,
    };

    /// <summary>Kurz, was die Vorlage tut: „Bereich → Schatten → Speichern“.</summary>
    public string Summary
    {
        get
        {
            var all = Output.Targets.All();
            var to = Targets.Select(id => all.Find(t => t.Id == id)?.Name.TrimEnd('…', ' ')).OfType<string>().ToList();
            return string.Join("  →  ", new[] { NameOf(Mode), Effect.Length > 0 ? NameOf(Effect) : null, to.Count > 0 ? string.Join(" + ", to) : L.T("Fragen", "Ask") }.OfType<string>());
        }
    }

    internal Preset Checked()
    {
        Name ??= "";
        Key ??= "";
        Targets = [.. (Targets ?? []).OfType<string>()];
        if (!Modes.Contains(Mode)) Mode = Mode.Region;
        if (!Effects.Contains(Effect)) Effect = "";
        if (Format != null && !Output.ImageFiles.Formats.Contains(Format)) Format = null;
        if (string.IsNullOrWhiteSpace(Folder)) Folder = null;
        if (Delay is { } d) Delay = Math.Clamp(d, 0, 30);
        return this;
    }
}
