using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Input;
using GimboShot.Capture;

namespace GimboShot.Services;

/// <summary>
/// Nimmt die Druck-Taste, bevor Windows sie verteilt. Windows 11 öffnet mit „Druck“ allein das Snipping Tool, auch wenn ein Programm sie
/// angemeldet hat, und meldet beim Anmelden trotzdem Erfolg. Alle anderen Tasten gehen unbesehen weiter.
/// </summary>
internal sealed class PrintKey : IDisposable
{
    private const int Snapshot = 0x2C;

    private delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

    [StructLayout(LayoutKind.Sequential)]
    private struct Message { public IntPtr Window; public uint Id; public IntPtr W, L; public uint Time; public Native.POINT At; }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern int GetMessage(out Message m, IntPtr window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint id, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr SetTimer(IntPtr window, IntPtr id, uint every, IntPtr proc);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    private readonly Func<ModifierKeys, bool> _take;
    private readonly HookProc _proc; // muss leben, solange Windows ihn aufruft
    private uint _thread;
    private IntPtr _hook;
    private bool _held;
    private long _last;

    /// <param name="take">Läuft auf einem eigenen Thread und muss sofort zurückkehren. Wahr: die Taste gehört uns.</param>
    public PrintKey(Func<ModifierKeys, bool> take)
    {
        _take = take;
        _proc = Hook;
        var error = 0;
        using var ready = new ManualResetEventSlim();
        // Eigener Thread: hängt die Oberfläche kurz, stockt das Tippen in anderen Programmen nicht
        new Thread(() =>
        {
            _thread = GetCurrentThreadId();
            _hook = SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, _proc, 0, 0);
            if (_hook == 0) error = Marshal.GetLastWin32Error();
            else SetTimer(0, 0, 60_000, 0);
            var works = _hook != 0;
            ready.Set();
            if (!works) return;
            while (GetMessage(out var m, 0, 0, 0) > 0)
            {
                if (m.Id != 0x113 /* WM_TIMER */) continue;
                // Antwortet der PC einmal zu langsam, wirft Windows den Beobachter ohne Meldung hinaus: regelmäßig neu anmelden
                var fresh = SetWindowsHookEx(13, _proc, 0, 0);
                if (fresh == 0) continue;
                UnhookWindowsHookEx(_hook);
                _hook = fresh;
            }
            UnhookWindowsHookEx(_hook);
        }) { IsBackground = true, Name = "Druck-Taste", Priority = ThreadPriority.AboveNormal }.Start();
        ready.Wait();
        if (error != 0) throw new Win32Exception(error);
    }

    private IntPtr Hook(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && Marshal.ReadInt32(l) == Snapshot)
            try
            {
                if (Seen(down: w is 0x100 or 0x104 /* gedrückt, mit Alt */, Held(), Environment.TickCount64)) return 1;
            }
            catch (Exception e)
            {
                App.Log(e); // nie eine Ausnahme bis zu Windows durchlassen
            }
        return CallNextHookEx(_hook, code, w, l);
    }

    /// <summary>Wahr: Windows und andere Programme bekommen nichts davon mit.</summary>
    internal bool Seen(bool down, ModifierKeys mods, long now)
    {
        if (!down)
        {
            var mine = _held;
            _held = false;
            return mine;
        }
        // Festgehalten wiederholt sich die Taste schneller als jede Sekunde; eine längere Pause heißt, das Loslassen kam nie an
        var again = _held && now - _last < 1500;
        _last = now;
        return _held = again || _take(mods);
    }

    private static ModifierKeys Held()
    {
        static bool Down(int key) => (Native.GetAsyncKeyState(key) & 0x8000) != 0;
        return (Down(0x11) ? ModifierKeys.Control : 0) | (Down(0x10) ? ModifierKeys.Shift : 0) | (Down(0x12) ? ModifierKeys.Alt : 0) | (Down(0x5B) || Down(0x5C) ? ModifierKeys.Windows : 0);
    }

    public void Dispose() => PostThreadMessage(_thread, 0x12 /* WM_QUIT */, 0, 0);
}
