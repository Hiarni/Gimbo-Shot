using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GimboShot.Services;

namespace GimboShot;

/// <summary>Feld für ein Tastenkürzel: anklicken, Tasten drücken. Esc bricht ab, Entf leert es.</summary>
public sealed class KeyField : Button
{
    private readonly Action<string> _set;
    private string _value;
    private bool _listening;

    public KeyField(string value, string name, Action<string> set)
    {
        _value = value;
        _set = set;
        Style = Ui.Style("Btn");
        MinWidth = 170;
        Ui.Tip(this, name + ": " + L.T("anklicken und Tasten drücken, Entf leert es", "click and press keys, Del clears it"));
        Show();
        Click += (_, _) => Listen(true);
        LostKeyboardFocus += (_, _) => Listen(false);
        Unloaded += (_, _) => Listen(false);
        PreviewKeyDown += (_, e) => Take(e, down: true);
        PreviewKeyUp += (_, e) => Take(e, down: false);
    }

    /// <summary>Wartet gerade auf Tasten; Esc gehört dann dem Feld und schließt kein Fenster.</summary>
    internal bool Listening => _listening;

    private void Show()
    {
        Content = _listening ? L.T("Tasten drücken …", "Press keys …") : Hotkeys.Show(_value);
        SetResourceReference(BorderBrushProperty, _listening ? "Accent1" : "Line1");
        SetResourceReference(ForegroundProperty, App.Keys?.Taken.Contains(_value) == true && !_listening ? "Link1" : "Text1");
    }

    private void Listen(bool on)
    {
        if (_listening == on) return;
        _listening = on;
        // Solange das Feld zuhört, gehören die Tasten ihm und nicht der Aufnahme
        if (on) App.Keys?.Clear();
        App.Keys?.Listen(on ? mods => Got(mods, Key.Snapshot) : null);
        if (!on) App.BindKeys();
        Show();
    }

    private void Take(KeyEventArgs e, bool down)
    {
        if (!_listening) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        // „Druck“ meldet Windows nur beim Loslassen
        if (!down && key != Key.Snapshot) return;
        e.Handled = true;
        if (down && key == Key.Snapshot) return;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.Tab) return;
        Got(Keyboard.Modifiers, key);
    }

    private void Got(ModifierKeys mods, Key key)
    {
        if (!_listening) return;
        if (mods == ModifierKeys.None && key == Key.Escape)
        {
            Listen(false);
            return;
        }
        if (mods == ModifierKeys.None && key is Key.Delete or Key.Back) _value = "";
        else if (Hotkeys.Allowed(mods, key)) _value = Hotkeys.Format(mods, key);
        else
        {
            Content = L.T("Bitte mit Strg, Alt oder Win", "Please add Ctrl, Alt or Win");
            return;
        }
        _set(_value);
        Listen(false);
    }
}
