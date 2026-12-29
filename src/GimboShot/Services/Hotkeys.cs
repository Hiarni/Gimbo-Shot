using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Interop;
using GimboShot.Capture;
using Microsoft.Win32;

namespace GimboShot.Services;

/// <summary>Tastenkürzel wie „Shift+PrintScreen“, gelten in allen Programmen.</summary>
public sealed class Hotkeys : IDisposable
{
    private readonly HwndSource _window = new(new HwndSourceParameters("Gimbo Shot Tasten") { ParentWindow = new IntPtr(-3) /* nur Nachrichten */ });
    private readonly Dictionary<int, Action> _actions = [];
    private PrintKey? _watch;
    // Der Beobachter liest beide auf seinem eigenen Thread
    private volatile Action? _print;
    private volatile Action<ModifierKeys>? _listen;

    /// <summary>Kürzel, die Windows nicht hergab (ein anderes Programm hat sie).</summary>
    public HashSet<string> Taken { get; } = [];
    /// <summary>In den eigenen Einstellungen zweimal vergeben: es gilt die erste Aktion.</summary>
    public HashSet<string> Twice { get; } = [];

    public Hotkeys() => _window.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
    {
        if (msg == 0x0312 && _actions.TryGetValue((int)w, out var run))
        {
            handled = true;
            run();
        }
        return 0;
    });

    public static bool TryParse(string? text, out ModifierKeys mods, out Key key)
    {
        mods = ModifierKeys.None;
        key = Key.None;
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            switch (part)
            {
                case "Ctrl": mods |= ModifierKeys.Control; break;
                case "Shift": mods |= ModifierKeys.Shift; break;
                case "Alt": mods |= ModifierKeys.Alt; break;
                case "Win": mods |= ModifierKeys.Windows; break;
                case var _ when key == Key.None && Enum.TryParse(part, out Key k) && k != Key.None: key = k; break;
                default: return false;
            }
        return key != Key.None;
    }

    public static string Format(ModifierKeys mods, Key key) =>
        ((mods & ModifierKeys.Control) != 0 ? "Ctrl+" : "") + ((mods & ModifierKeys.Shift) != 0 ? "Shift+" : "")
        + ((mods & ModifierKeys.Alt) != 0 ? "Alt+" : "") + ((mods & ModifierKeys.Windows) != 0 ? "Win+" : "") + (key == Key.Snapshot ? "PrintScreen" : key.ToString());

    /// <summary>So, wie es auf der Tastatur steht.</summary>
    public static string Show(string text)
    {
        if (!TryParse(text, out var mods, out var key)) return L.T("keine", "none");
        var name = key switch
        {
            Key.Snapshot => L.T("Druck", "Print"),
            >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
            Key.Insert => L.T("Einfg", "Ins"),
            Key.Pause => "Pause",
            Key.Next => L.T("Bild ab", "Page down"),
            Key.Prior => L.T("Bild auf", "Page up"),
            _ => key.ToString(),
        };
        return ((mods & ModifierKeys.Control) != 0 ? L.T("Strg + ", "Ctrl + ") : "") + ((mods & ModifierKeys.Shift) != 0 ? L.T("Umschalt + ", "Shift + ") : "")
            + ((mods & ModifierKeys.Alt) != 0 ? "Alt + " : "") + ((mods & ModifierKeys.Windows) != 0 ? "Win + " : "") + name;
    }

    /// <summary>Buchstaben und Ziffern allein würden das Tippen überall blockieren.</summary>
    public static bool Allowed(ModifierKeys mods, Key key) =>
        (mods & ~ModifierKeys.Shift) != 0 || key is Key.Snapshot or Key.Pause or Key.Scroll or (>= Key.F1 and <= Key.F24);

    internal static bool Usable(string keys, out ModifierKeys mods, out Key key) => TryParse(keys, out mods, out key) && Allowed(mods, key);

    public void Set(IEnumerable<(string Keys, Action Run)> list)
    {
        Clear();
        var id = 0;
        var mine = new HashSet<(ModifierKeys, Key)>();
        foreach (var (keys, run) in list)
        {
            if (!Usable(keys, out var mods, out var key)) continue; // die Datei kann von Hand geändert sein
            if (!mine.Add((mods, key)))
            {
                Twice.Add(keys);
                continue;
            }
            // ModifierKeys hat dieselben Werte wie MOD_ALT/CONTROL/SHIFT/WIN; 0x4000: gedrückt halten löst nicht mehrfach aus
            var ok = Native.RegisterHotKey(_window.Handle, ++id, (uint)mods | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(key));
            if (ok) _actions[id] = run; // auch bei „Druck“: ist ein Programm mit Adminrechten vorn, sieht der Beobachter nichts
            if (key == Key.Snapshot && mods == ModifierKeys.None && (ok || SnippingTool && Rival() == null))
            {
                ok = Watch() || ok && !SnippingTool;
                if (_watch != null) _print = run;
            }
            if (!ok) Taken.Add(keys);
        }
        if (_print != null || _listen != null) return;
        _watch?.Dispose();
        _watch = null;
    }

    /// <summary>„Druck“ geht an das Feld in den Einstellungen statt an eine Aktion oder an Windows; null beendet das.</summary>
    public void Listen(Action<ModifierKeys>? got)
    {
        _listen = got;
        if (got != null) Watch();
    }

    private bool Watch()
    {
        try
        {
            _watch ??= new PrintKey(Take);
            return true;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            App.Log(e);
            return false;
        }
    }

    private bool Take(ModifierKeys mods)
    {
        if (_listen is { } got) _window.Dispatcher.BeginInvoke(() => got(mods));
        else if (mods == ModifierKeys.None && _print is { } run) _window.Dispatcher.BeginInvoke(run);
        else return false;
        return true;
    }

    public void Clear()
    {
        foreach (var id in _actions.Keys) Native.UnregisterHotKey(_window.Handle, id);
        _actions.Clear();
        _print = null;
        Taken.Clear();
        Twice.Clear();
    }

    /// <summary>Welches laufende Programm die Druck-Taste vermutlich hat, für den Hinweis in den Einstellungen.</summary>
    public static string? Rival()
    {
        foreach (var name in new[] { "Greenshot", "ShareX", "Lightshot", "PicPick", "Snagit32" })
        {
            var p = Process.GetProcessesByName(name);
            foreach (var x in p) x.Dispose();
            if (p.Length > 0) return name;
        }
        return null;
    }

    /// <summary>Windows 11 öffnet mit „Druck“ sonst das Snipping Tool.</summary>
    public static bool SnippingTool
    {
        get
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard");
                return k?.GetValue("PrintScreenKeyForSnippingEnabled") is int i ? i != 0 : Environment.OSVersion.Version.Build >= 22621;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return false;
            }
        }
    }

    public void Dispose()
    {
        Clear();
        _watch?.Dispose();
        _window.Dispose();
    }
}
