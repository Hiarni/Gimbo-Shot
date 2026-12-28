using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboShot.Output;
using Microsoft.VisualBasic.FileIO;

namespace GimboShot.Services;

/// <summary>Eine Aufnahme im Verlauf. Text ist null, solange er nicht gelesen wurde.</summary>
public sealed class Entry
{
    public string Path { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime Time { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string? Text { get; set; }
    /// <summary>Kopie im Ordner des Programms, weil die Aufnahme nirgends gespeichert wurde.</summary>
    public bool Own { get; set; }

    /// <summary>Größe der Datei beim Aufnehmen. Liegt dort später eine andere, löscht das Aufräumen sie nicht.</summary>
    public long? Size { get; set; }
    /// <summary>Aus dem Papierkorb zurückgeholt: ab da zählt die Frist neu.</summary>
    public DateTime? Restored { get; set; }

    [JsonIgnore] public DateTime Since => Restored is { } r && r > Time ? r : Time;
    [JsonIgnore] public string Name => Own && Title.Length > 0 ? Title : System.IO.Path.GetFileName(Path);
}

/// <summary>Gelöscht, aber noch wiederherstellbar.</summary>
public sealed class Trashed
{
    public Entry Entry { get; set; } = new();
    public DateTime Deleted { get; set; }
    public string File { get; set; } = "";
}

/// <summary>
/// Verlauf und Papierkorb. Dateien im Ordner des Nutzers fasst der Verlauf nur an, wenn er dort etwas löscht oder das Aufräumen ausdrücklich eingeschaltet hat.
/// </summary>
public sealed class Library
{
    private sealed class Data
    {
        public List<Entry> Entries { get; set; } = [];
        public List<Trashed> Trash { get; set; } = [];
        public DateTime LastClean { get; set; }
        /// <summary>Seit wann die Uhr weit nach vorn gesprungen scheint.</summary>
        public DateTime? Jumped { get; set; }
    }

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly string? _dir;
    private Data _data = new();
    private bool _unread;
    private bool _reading;

    /// <param name="dir">null: nur im Speicher (Tests, Selbsttest, Bilder).</param>
    public Library(string? dir)
    {
        _dir = dir;
        if (dir != null) Load();
    }

    /// <summary>Neueste zuerst.</summary>
    public IReadOnlyList<Entry> Entries => _data.Entries;
    public IReadOnlyList<Trashed> Trash => _data.Trash;
    public event Action? Changed;
    /// <summary>Windows hat keine Texterkennung: die Suche findet nur Titel und Dateinamen.</summary>
    public bool NoReader { get; private set; }

    private string FileName => Path.Combine(_dir!, "verlauf.json");
    private string TrashDir => Path.Combine(_dir!, "Papierkorb");
    private string OwnDir => Path.Combine(_dir!, "Verlauf");
    public string FileOf(Trashed t) => Path.Combine(TrashDir, t.File);

    private void Load()
    {
        var lost = false; // keine brauchbare Liste
        for (var i = 0; ; i++)
            try
            {
                _data = JsonSerializer.Deserialize<Data>(File.ReadAllText(FileName)) ?? new();
                break;
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                lost = true;
                break;
            }
            catch (Exception e) when (i < 10 && e is (IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(100);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                App.Log(e);
                _unread = true; // die Datei ist gesund, nur nicht zu lesen: nie darüberschreiben
                return;
            }
            catch (JsonException e)
            {
                App.Log(e);
                try { File.Copy(FileName, FileName + ".kaputt", true); }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
                lost = true;
                break;
            }
        _data.Entries = [.. (_data.Entries ?? []).Where(e => e is { Path.Length: > 0 }).OrderByDescending(e => e.Time)];
        _data.Trash = [.. (_data.Trash ?? []).Where(t => t is { Entry: not null, File.Length: > 0 } && Path.GetFileName(t.File) == t.File)];
        try
        {
            // Ohne Liste sind die eigenen Kopien der einzige Stand dieser Aufnahmen: wieder aufnehmen, sonst räumte Clean sie als verwaist weg
            if (lost && Directory.Exists(OwnDir) && Directory.GetFiles(OwnDir, "*.png") is { Length: > 0 } copies)
            {
                _data.Entries.AddRange(copies.Select(f => new Entry { Path = f, Own = true, Title = L.T("Wiedergefundene Aufnahme", "Recovered capture"), Time = File.GetLastWriteTime(f), Restored = DateTime.Now }).OrderByDescending(e => e.Time));
                Save();
            }
            // Dateien im Papierkorb, von denen die Liste nichts weiß (Absturz, kaputte Liste), bleiben erreichbar
            if (!Directory.Exists(TrashDir)) return;
            var known = _data.Trash.Select(t => t.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(TrashDir).Where(f => !known.Contains(Path.GetFileName(f))))
                _data.Trash.Add(new() { File = Path.GetFileName(f), Deleted = DateTime.Now, Entry = new() { Path = Path.Combine(App.Settings.Folder, Path.GetFileName(f)), Time = File.GetLastWriteTime(f) } });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
        }
    }

    private void Save()
    {
        if (_dir != null && !_unread)
            try
            {
                Directory.CreateDirectory(_dir);
                var tmp = FileName + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(_data, Json));
                File.Move(tmp, FileName, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                App.Log(e);
            }
        Changed?.Invoke();
    }

    // ---- Aufnehmen

    public Entry Add(string path, string title, DateTime time, int width, int height, bool own = false)
    {
        _data.Entries.RemoveAll(e => Same(e.Path, path));
        var n = new Entry { Path = path, Title = title, Time = time, Width = width, Height = height, Own = own, Text = Video.Film.Is(path) ? "" : null, Size = own ? null : SizeOf(path) };
        var at = _data.Entries.FindIndex(e => e.Time <= time);
        _data.Entries.Insert(at < 0 ? _data.Entries.Count : at, n);
        Save();
        return n;
    }

    private static long? SizeOf(string path)
    {
        try
        {
            return new FileInfo(path) is { Exists: true } f ? f.Length : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool GetVolumeNameForVolumeMountPoint(string mount, System.Text.StringBuilder name, uint length);

    /// <summary>In den Eigenschaften des Papierkorbs lässt er sich je Laufwerk abschalten, auch dann löscht Windows sofort endgültig.</summary>
    private static bool BinOff(string root)
    {
        var name = new System.Text.StringBuilder(64);
        if (!GetVolumeNameForVolumeMountPoint(root, name, 64) || name.ToString() is not { } n || n.IndexOf('{') is var i && i < 0) return false;
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + n[i..].TrimEnd('\\'));
        return k?.GetValue("NukeOnDelete") is 1;
    }

    /// <summary>Netzlaufwerke und Sticks haben keinen Papierkorb von Windows: dort löschte Windows ohne Rückfrage endgültig.</summary>
    internal static bool HasWindowsBin(string path)
    {
        try
        {
            return Path.GetPathRoot(Path.GetFullPath(path)) is { Length: > 0 } root && !root.StartsWith(@"\\") && new DriveInfo(root).DriveType == DriveType.Fixed && !BinOff(root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Kopie einer Aufnahme anlegen, die vielleicht nie gespeichert wird; das Schreiben läuft nebenher.</summary>
    public void Keep(Shot shot)
    {
        if (_dir == null || !shot.Image.IsFrozen) return;
        var file = Path.Combine(OwnDir, Guid.NewGuid().ToString("N") + ".png");
        var image = shot.Image;
        var writing = Task.Run(() =>
        {
            try
            {
                ImageFiles.Write(image, file, 100);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                App.Log(e);
            }
        });
        shot.Kept = (Add(file, shot.Title, shot.Time, image.PixelWidth, image.PixelHeight, own: true), writing);
    }

    /// <summary>Doch noch gespeichert: der Eintrag zeigt auf die richtige Datei, die Kopie fällt weg.</summary>
    public async Task Release(Shot shot)
    {
        if (shot.Kept is not { } k) return;
        shot.Kept = null;
        await k.Writing;
        if (_data.Entries.Remove(k.Entry)) Save();
        TryDelete(k.Entry.Path);
    }

    // ---- Suchen

    /// <summary>Alle Wörter müssen vorkommen, in Titel, Dateiname, Datum oder im Text auf dem Bild; Groß und klein und Akzente sind egal.</summary>
    public static IEnumerable<Entry> Search(IEnumerable<Entry> list, string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return list.Where(e => words.All(w => Has(e.Title, w) || Has(Path.GetFileName(e.Own ? "" : e.Path), w) || Has(e.Time.ToString("d"), w) || Has(e.Text, w)));
    }

    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private static bool Has(string? text, string word) => text != null && CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, word, Loose) >= 0;

    /// <summary>Die Stelle im Bildtext, an der das erste Suchwort steht.</summary>
    public static string? Snippet(Entry e, string query)
    {
        if (e.Text is not { Length: > 0 } text) return null;
        foreach (var w in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, w, Loose);
            if (i < 0) continue;
            int from = Math.Max(0, i - 8), // auf der Karte ist nur Platz für gut 25 Zeichen
                 to = Math.Min(text.Length, i + w.Length + 50);
            return (from > 0 ? "… " : "") + text[from..to].ReplaceLineEndings(" ").Trim() + (to < text.Length ? " …" : "");
        }
        return null;
    }

    /// <summary>Text der noch ungelesenen Bilder nachholen, eines nach dem anderen im Hintergrund.</summary>
    public async Task ReadTexts()
    {
        if (_reading || !App.Settings.SearchText || _data.Entries.All(e => e.Text != null)) return;
        NoReader = !Reader.Available; // vielleicht inzwischen nachinstalliert
        if (NoReader) return;
        _reading = true;
        var changed = 0;
        try
        {
            while (App.Settings.SearchText && _data.Entries.FirstOrDefault(e => e.Text == null && File.Exists(e.Path)) is { } next)
            {
                var path = next.Path;
                string text;
                try
                {
                    text = await Task.Run(async () =>
                    {
                        var b = new FormatConvertedBitmap(ImageFiles.Read(path), PixelFormats.Bgr32, null, 0);
                        b.Freeze();
                        if ((long)b.PixelWidth * b.PixelHeight > 80_000_000) return "";
                        var lines = await Reader.Lines(b);
                        var all = string.Join('\n', lines.Select(l => string.Join(' ', l.Select(w => w.Text))));
                        return all.Length > 20000 ? all[..20000] : all;
                    });
                }
                catch (Exception e)
                {
                    App.Log(e);
                    text = ""; // kein lesbares Bild: nicht immer wieder versuchen
                }
                if (!App.Settings.SearchText) return; // inzwischen abgeschaltet
                next.Text = text;
                if (++changed % 10 == 0) Save();
            }
        }
        finally
        {
            _reading = false;
            if (changed > 0) Save();
        }
    }

    public void ForgetTexts()
    {
        foreach (var e in _data.Entries) e.Text = null;
        foreach (var t in _data.Trash) t.Entry.Text = null;
        Save();
    }

    // ---- Löschen

    /// <summary>Bilder löschen, je nach Einstellung in den eigenen Papierkorb, in den von Windows oder endgültig.</summary>
    /// <returns>Was nicht ging; das bleibt im Verlauf.</returns>
    public List<Entry> Delete(IEnumerable<Entry> list, string mode)
    {
        var failed = new List<Entry>();
        foreach (var e in list.ToArray())
            if (Dispose(e, mode)) _data.Entries.Remove(e);
            else failed.Add(e);
        Save();
        return failed;
    }

    private bool Dispose(Entry e, string mode)
    {
        try
        {
            if (!File.Exists(e.Path)) return true;
            if ((mode == "own" || mode == "windows" && !HasWindowsBin(e.Path)) && _dir != null)
            {
                Directory.CreateDirectory(TrashDir);
                var name = Guid.NewGuid().ToString("N") + Path.GetExtension(e.Path);
                File.Move(e.Path, Path.Combine(TrashDir, name));
                _data.Trash.Insert(0, new() { Entry = e, File = name, Deleted = DateTime.Now });
            }
            else if (mode == "windows") FileSystem.DeleteFile(e.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            else File.Delete(e.Path);
            return true;
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            App.Log(x);
            return false;
        }
    }

    /// <summary>Nur aus der Liste nehmen; gespeicherte Bilder bleiben, wo sie sind.</summary>
    public void Forget(IEnumerable<Entry> list)
    {
        foreach (var e in list.ToArray())
        {
            _data.Entries.Remove(e);
            if (e.Own) TryDelete(e.Path);
        }
        Save();
    }

    /// <summary>Zurück an den alten Platz; ist er belegt, mit „ (2)“ im Namen.</summary>
    public bool Restore(Trashed t)
    {
        try
        {
            var to = ImageFiles.Free(t.Entry.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Move(FileOf(t), to);
            t.Entry.Path = to;
            t.Entry.Restored = DateTime.Now;
            _data.Trash.Remove(t);
            _data.Entries.Add(t.Entry);
            _data.Entries.Sort((a, b) => b.Time.CompareTo(a.Time));
            Save();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
            return false;
        }
    }

    public void Purge(IEnumerable<Trashed> list)
    {
        foreach (var t in list.ToArray())
            if (_dir == null || TryDelete(FileOf(t))) _data.Trash.Remove(t);
        Save();
    }

    private static bool TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
            return false;
        }
    }

    /// <summary>Bilder, die das Aufräumen jetzt löschen würde: alt, und auch die Datei selbst seither nicht mehr geändert.</summary>
    public List<Entry> Expired(int days, DateTime now) =>
        days <= 0 ? [] : [.. _data.Entries.Where(e => !e.Own && e.Since < now.AddDays(-days) && File.Exists(e.Path) && File.GetLastWriteTime(e.Path) < now.AddDays(-days) && (e.Size == null || e.Size == SizeOf(e.Path)))];

    /// <summary>Fristen anwenden: Verlauf kürzen, auf Wunsch alte Bilder löschen, Papierkorb leeren.</summary>
    public void Clean(Settings s, DateTime now)
    {
        // Springt die Uhr weit nach vorn (leere Batterie, vertippt), wäre auf einmal alles abgelaufen: erst einen Tag abwarten. Nach langer Pause schadet das nicht
        var last = _data.LastClean;
        _data.LastClean = now;
        if (now < last) _data.Jumped = null;
        else if (last != default && now - last > TimeSpan.FromDays(60)) _data.Jumped ??= now;
        if (_data.Jumped is { } j && now - j < TimeSpan.FromDays(1))
        {
            Save();
            return;
        }
        _data.Jumped = null;
        var limit = now.AddDays(-s.HistoryDays);
        if (s is { DeleteOldFiles: true, KeepHistory: true })
            foreach (var e in Expired(s.HistoryDays, now))
                if (Dispose(e, s.TrashMode)) _data.Entries.Remove(e);
        // Was gerade nicht erreichbar oder gesperrt ist, soll das Aufräumen später noch finden
        bool Old(Entry e) => s.HistoryDays > 0 && e.Since < limit && (e.Own || !s.DeleteOldFiles);
        var gone = _data.Entries.OrderByDescending(e => e.Since).Where((e, i) => Old(e) || i >= s.HistoryMax).ToList();
        var trash = s.TrashDays > 0 ? _data.Trash.Where(t => t.Deleted < now.AddDays(-s.TrashDays)).ToList() : [];
        if (gone.Count > 0) Forget(gone);
        if (trash.Count > 0) Purge(trash);
        if (gone.Count + trash.Count == 0) Save();
        if (_dir == null || _unread) return;
        try
        {
            // Eigene Kopien, zu denen es keinen Eintrag mehr gibt
            if (!Directory.Exists(OwnDir)) return;
            var known = _data.Entries.Where(e => e.Own).Select(e => Path.GetFileName(e.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(OwnDir).Where(f => !known.Contains(Path.GetFileName(f)) && File.GetLastWriteTime(f) < now.AddHours(-1))) TryDelete(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
        }
    }
}
