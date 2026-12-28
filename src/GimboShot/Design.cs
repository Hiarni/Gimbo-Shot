using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace GimboShot;

/// <summary>Farbtafeln Hell, Warm und Dunkel; „auto“ folgt Windows. Grundlage der Steuerelemente ist das Fluent-Design von .NET.</summary>
public static class Design
{
    public static readonly string[] Modes = ["auto", "light", "warm", "dark"];

    //                                              hell       warm       dunkel
    private static readonly Dictionary<string, string[]> Colors = new()
    {
        ["Ground1"] = ["#ECEEF1", "#F5ECDF", "#202020"],
        ["Side1"] = ["#E2E5EA", "#EEE2D1", "#1A1A1A"],
        ["Card1"] = ["#FFFFFF", "#FFFCF6", "#2B2B2B"],
        ["Line1"] = ["#D3D7DD", "#E0CFB8", "#3B3B3B"],
        ["Text1"] = ["#1A1B1E", "#2C2219", "#FFFFFF"],
        ["Text2"] = ["#4A4E57", "#5A4A3A", "#B8B8BC"],
        ["Hover1"] = ["#E4E7EC", "#F0E4D2", "#363636"],
        ["Press1"] = ["#D8DCE2", "#E8D9C3", "#2F2F2F"],
        ["Field1"] = ["#F7F8FA", "#F9F1E5", "#333333"],
        ["Seg1"] = ["#DCE0E7", "#EADBC5", "#414145"],
        ["Accent1"] = ["#9A5430", "#955028", "#A85F38"],
        ["Link1"] = ["#8A4522", "#7F3F1E", "#EFAE82"],
    };

    // Schlüssel des Fluent-Designs, die Auswahllisten, Felder und Menüs benutzen
    private static readonly Dictionary<string, string> Fluent = new()
    {
        ["TextFillColorPrimaryBrush"] = "Text1",
        ["TextFillColorSecondaryBrush"] = "Text2",
        ["ControlFillColorDefaultBrush"] = "Field1",
        ["ControlFillColorSecondaryBrush"] = "Hover1",
        ["ControlFillColorTertiaryBrush"] = "Press1",
        ["ControlFillColorInputActiveBrush"] = "Card1",
        ["ControlElevationBorderBrush"] = "Line1",
        ["ControlStrokeColorDefaultBrush"] = "Line1",
        ["AccentFillColorDefaultBrush"] = "Accent1",
        ["AccentFillColorSecondaryBrush"] = "Accent1",
        ["AccentFillColorTertiaryBrush"] = "Accent1",
        ["SystemAccentColorSecondaryBrush"] = "Accent1",
        ["ComboBoxItemPillFillBrush"] = "Accent1",
        ["SliderTrackValueFill"] = "Accent1",
        ["SliderThumbBackground"] = "Accent1",
        ["TextControlFocusedBorderBrush"] = "Accent1",
        ["TextControlBorderBrushFocused"] = "Accent1",
        ["TextControlSelectionHighlightColor"] = "Accent1",
        ["CheckBoxCheckBackgroundFillChecked"] = "Accent1",
        ["CheckBoxCheckBackgroundFillCheckedPointerOver"] = "Accent1",
        ["CheckBoxCheckBackgroundFillCheckedPressed"] = "Accent1",
        ["CheckBoxCheckBackgroundStrokeChecked"] = "Accent1",
        ["CheckBoxCheckBackgroundStrokeCheckedPointerOver"] = "Accent1",
        ["CheckBoxCheckBackgroundStrokeCheckedPressed"] = "Accent1",
        ["SubtleFillColorSecondaryBrush"] = "Hover1",
        ["SubtleFillColorTertiaryBrush"] = "Press1",
    };

    public static bool IsDark { get; private set; }

    public static bool WindowsIsDark
    {
        get
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return k?.GetValue("AppsUseLightTheme") is 0;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return false;
            }
        }
    }

    public static void Watch() => SystemEvents.UserPreferenceChanged += (_, e) =>
    {
        if (e.Category == UserPreferenceCategory.General && App.Settings.Theme == "auto")
            Application.Current.Dispatcher.BeginInvoke(() => Apply("auto"));
    };

    public static void Apply(string mode)
    {
        var column = mode switch { "light" => 0, "warm" => 1, "dark" => 2, _ => WindowsIsDark ? 2 : 0 };
        IsDark = column == 2;
        var app = Application.Current;
        app.ThemeMode = IsDark ? ThemeMode.Dark : ThemeMode.Light;
        foreach (var (key, values) in Colors)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(values[column]));
            b.Freeze();
            app.Resources[key] = b;
        }
        app.Resources["CheckBoxCheckGlyphForeground"] = app.Resources["CheckBoxCheckGlyphForegroundPressed"] = Brushes.White; // wie die Schrift auf Kupfer
        foreach (var (key, from) in Fluent) app.Resources[key] = app.Resources[from];
        foreach (Window w in app.Windows) Frame(w);
    }

    /// <summary>Hintergrund und Titelleiste eines Fensters in den Farben des Designs, samt Schriftglättung.</summary>
    public static void Dress(Window w)
    {
        w.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "Ground1");
        w.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Text1");
        w.UseLayoutRounding = true;
        RenderOptions.SetClearTypeHint(w, ClearTypeHint.Enabled);
        w.SourceInitialized += (_, _) => Frame(w);
        w.Loaded += (_, _) => Frame(w);
    }

    private static void Frame(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        if (h == 0 || Application.Current.Resources["Ground1"] is not SolidColorBrush { Color: var c }) return;
        int dark = IsDark ? 1 : 0, color = c.R | c.G << 8 | c.B << 16;
        Capture.Native.DwmSetWindowAttribute(h, 20, ref dark, 4); // helle oder dunkle Fensterknöpfe
        Capture.Native.DwmSetWindowAttribute(h, 35, ref color, 4); // Titelleiste, ab Windows 11
    }
}
