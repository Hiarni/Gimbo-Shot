using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;

namespace GimboShot.Services;

/// <summary>Symbol im Infobereich: links die Karte, rechts das Menü, Mittelklick nimmt sofort einen Bereich auf.</summary>
public sealed class Tray : IDisposable
{
    private readonly Forms.NotifyIcon _icon;

    public Tray()
    {
        var stream = Application.GetResourceStream(new Uri("pack://application:,,,/GimboShot;component/Assets/GimboShot.ico"))?.Stream;
        var icon = stream != null ? new Icon(stream, Forms.SystemInformation.SmallIconSize) : SystemIcons.Application;
        _icon = new Forms.NotifyIcon { Icon = icon, Text = "Gimbo Shot", Visible = true };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) TrayPane.Toggle<Flyout>();
            else if (e.Button == Forms.MouseButtons.Right) TrayPane.Toggle<TrayMenu>();
            else if (e.Button == Forms.MouseButtons.Middle) Shooter.Take(Mode.Region);
        };
    }

    public string Tip { set => _icon.Text = value.Length > 127 ? value[..127] : value; }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
