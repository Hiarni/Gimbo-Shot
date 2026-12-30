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

    /// <summary>Mit Stern: das Aufräumen lässt sie stehen.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Favorite { get; set; }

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
        /// <summary>Eigene Kopien, die weg sollen, sich aber noch nicht löschen ließen.</summary>
        public List<string> Doomed { get; set; } = [];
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

        for (var i = 0; ; i++)
            try
            {
                _data = JsonSerializer.Deserialize<Data>(File.ReadAllText(FileName)) ?? new();
                break;
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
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
                break;
            }
        _data.Entries = [.. (_data.Entries ?? []).Where(e => e is { Path.Length: > 0 }).OrderByDescending(e => e.Time)];
        _data.Trash = [.. (_data.Trash ?? []).Where(t => t is { Entry: not null, File.Length: > 0 } && Path.GetFileName(t.File) == t.File)];
        _data.Doomed ??= [];
        try
        {
            // Eigene Kopien ohne Eintrag (Liste kaputt, weg oder in der letzten Sitzung nicht zu schreiben) sind der einzige Stand dieser Aufnahmen: wieder aufnehmen
            var listed = OwnNames();
            if (Directory.Exists(OwnDir) && Directory.GetFiles(OwnDir, "*.png").Where(f => !listed.Contains(Path.GetFileName(f)) && !_data.Doomed.Contains(Path.GetFileName(f))).ToArray() is { Length: > 0 } copies)
            {
                _data.Entries.AddRange(copies.Select(f => new Entry { Path = f, Own = true, Title = L.T("Wiedergefundene Aufnahme", "Recovered capture"), Time = File.GetLastWriteTime(f), Restored = DateTime.Now }).OrderByDescending(e => e.Time));
                _data.Entries.Sort((a, b) => b.Time.CompareTo(a.Time));
                Save();
            }
            // Dateien im Papierkorb, von denen die Liste nichts weiß (Absturz, kaputte Liste), bleiben erreichbar
            if (!Directory.Exists(TrashDir)) return;
            var known = _data.Trash.Select(t => t.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(TrashDir, "*" + Part)) TryDelete(f); // beim Beenden unterbrochen, das Original ist noch da
            foreach (var f in Directory.GetFiles(TrashDir).Where(f => !known.Contains(Path.GetFileName(f))))
                _data.Trash.Add(new() { File = Path.GetFileName(f), Deleted = DateTime.Now, Entry = new() { Path = Path.Combine(App.Settings.Folder, Path.GetFileName(f)), Time = File.GetLastWriteTime(f), Text = Unread(f) } });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
        }
    }

    private HashSet<string> OwnNames() => _data.Entries.Where(e => e.Own).Select(e => Path.GetFileName(e.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Videos haben keinen Text zum Lesen.</summary>
    private static string? Unread(string path) => Video.Film.Is(path) ? "" : null;

    // ---- Arbeit nebenher

    private readonly HashSet<Task> _running = [];

    private T Track<T>(T work) where T : Task
    {
        if (work.IsCompleted) return work;
        lock (_running) _running.Add(work);
        work.ContinueWith(_ =>
        {
            lock (_running) _running.Remove(work);
        }, TaskScheduler.Default);
        return work;
    }

    /// <summary>Vor dem Beenden: Kopien fertig schreiben und fertig verschieben.</summary>
    /// <param name="stop">Nichts Neues mehr anfangen und höchstens 15 Sekunden warten; sonst, bis alles erledigt ist.</param>
    public async Task Settled(bool stop)
    {
        _stopping = stop;
        try
        {
            var end = Task.Delay(stop ? TimeSpan.FromSeconds(15) : Timeout.InfiniteTimeSpan);
            while (!end.IsCompleted)
            {
                Task[] open;
                lock (_running) open = [.. _running];
                if (open.Length == 0) return;
                await Task.WhenAny(Task.WhenAll(open), end);
                await Task.Yield();
            }
            App.Log("Beenden: nicht alles wurde rechtzeitig fertig");
        }
        finally
        {
            _stopping = false;
        }
    }

    private bool _stopping;

    /// <summary>Auf anderen Laufwerken heißt Verschieben Kopieren, und ein Netzlaufwerk antwortet vielleicht gar nicht: nicht im Faden der Oberfläche.</summary>
    private Task<T> Aside<T>(IEnumerable<string> paths, Func<T> work) =>
        paths.Any(Away) ? Task.Run(work) : Task.FromResult(work());

    private bool Away(string path) => _dir != null && (Far || path == FarOnly || !Same(Path.GetPathRoot(path) ?? "", Path.GetPathRoot(_dir) ?? ""));

    /// <summary>Für Tests: alles gilt als anderes Laufwerk.</summary>
    internal bool Far { get; set; }
    internal string? FarOnly { get; set; }

    private void Save()
    {
        Write();
        Changed?.Invoke();
    }

    private void Write()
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
    }

    // ---- Aufnehmen

    public Entry Add(string path, string title, DateTime time, int width, int height, bool own = false, bool favorite = false)
    {
        favorite |= _data.Entries.Any(e => e.Favorite && Same(e.Path, path)); // dieselbe Datei, neu gespeichert
        _data.Entries.RemoveAll(e => Same(e.Path, path));
        var n = new Entry { Favorite = favorite, Path = path, Title = title, Time = time, Width = width, Height = height, Own = own, Text = Unread(path), Size = own ? null : SizeOf(path) };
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

    /// <summary>Für Tests: Papierkorb-Einstellung statt der des PCs.</summary>
    internal static (bool Off, int? Megabytes)? Bin { get; set; }

    /// <summary>In den Eigenschaften des Papierkorbs lässt er sich je Laufwerk abschalten, auch dann löscht Windows sofort endgültig.</summary>
    private static bool BinOff(string root, long size)
    {
        if (Bin is { } b) return b.Off || !BinHolds(size, b.Megabytes, new DriveInfo(root).TotalSize);
        var name = new System.Text.StringBuilder(64);
        if (!GetVolumeNameForVolumeMountPoint(root, name, 64) || name.ToString() is not { } n || n.IndexOf('{') is var i && i < 0) return !BinHolds(size, null, new DriveInfo(root).TotalSize);
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + n[i..].TrimEnd('\\'));
        return k?.GetValue("NukeOnDelete") is 1 || !BinHolds(size, k?.GetValue("MaxCapacity") as int?, new DriveInfo(root).TotalSize);
    }

    /// <summary>Was größer ist als der ganze Papierkorb, löscht Windows sofort. Ohne Angabe sind es um die fünf Prozent des Laufwerks.</summary>
    internal static bool BinHolds(long size, int? megabytes, long drive) => size < (megabytes is { } m ? m * 1048576L : drive / 25);

    private static bool NoBinByPolicy()
    {
        foreach (var hive in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            using var k = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer");
            if (k?.GetValue("NoRecycleFiles") is 1) return true;
        }
        return false;
    }

    /// <summary>Netzlaufwerke und Sticks haben keinen Papierkorb von Windows: dort löschte Windows ohne Rückfrage endgültig.</summary>
    internal static bool HasWindowsBin(string path)
    {
        try
        {
            return Path.GetPathRoot(Path.GetFullPath(path)) is { Length: > 0 } root && !root.StartsWith(@"\\") && new DriveInfo(root).DriveType == DriveType.Fixed && !NoBinByPolicy() && !BinOff(root, SizeOf(path) ?? 0);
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
        var writing = Track(Task.Run(() =>
        {
            try
            {
                ImageFiles.Write(image, file, 100);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                App.Log(e);
            }
        }));
        var entry = Add(file, shot.Title, shot.Time, image.PixelWidth, image.PixelHeight, own: true);
        shot.Kept = (entry, writing);
        Track(Check());

        // Schon wieder gelöscht, bevor die Kopie fertig war: sonst käme sie beim nächsten Start als wiedergefunden zurück
        async Task Check()
        {
            await writing;
            if (_data.Entries.Contains(entry)) return;
            var before = _data.Doomed.Count;
            DropOwn(file);
            if (_data.Doomed.Count > before) Save();
        }
    }

    /// <summary>Doch noch gespeichert: der Eintrag zeigt auf die richtige Datei, die Kopie fällt weg.</summary>
    public async Task Release(Shot shot)
    {
        if (shot.Kept is not { } k) return;
        shot.Kept = null;
        await k.Writing;
        var listed = _data.Entries.Remove(k.Entry);
        DropOwn(k.Entry.Path);
        if (listed) Save();
    }

    private void DropOwn(string path)
    {
        if (!TryDelete(path)) _data.Doomed.Add(Path.GetFileName(path)); // sonst käme sie beim nächsten Start als wiedergefunden zurück
    }

    /// <summary>Stern setzen oder wegnehmen.</summary>
    public void Star(IEnumerable<Entry> list, bool on)
    {
        foreach (var e in list) e.Favorite = on;
        Save();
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
        var seen = new HashSet<Entry>(); // gesperrt oder gerade nicht erreichbar: erst beim nächsten Mal wieder
        try
        {
            while (App.Settings.SearchText && _data.Entries.FirstOrDefault(e => e.Text == null && !seen.Contains(e)) is { } next)
            {
                seen.Add(next);
                var path = next.Path;
                string? text;
                try
                {
                    text = Unread(path) ?? await Task.Run(async () =>
                    {
                        if (!File.Exists(path)) return null;
                        var b = new FormatConvertedBitmap(ImageFiles.Read(path), PixelFormats.Bgr32, null, 0);
                        b.Freeze();
                        if ((long)b.PixelWidth * b.PixelHeight > 80_000_000) return "";
                        var lines = await Reader.Lines(b);
                        var all = string.Join('\n', lines.Select(l => string.Join(' ', l.Select(w => w.Text))));
                        return all.Length > 20000 ? all[..20000] : all;
                    });
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    App.Log(e);
                    text = null;
                }
                catch (Exception e)
                {
                    App.Log(e);
                    text = ""; // kein lesbares Bild: nicht immer wieder versuchen
                }
                if (!App.Settings.SearchText) return; // inzwischen abgeschaltet
                if (text == null) continue;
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
        foreach (var e in _data.Entries) e.Text = Unread(e.Path);
        foreach (var t in _data.Trash) t.Entry.Text = Unread(t.Entry.Path);
        Save();
    }

    // ---- Löschen

    /// <summary>Bilder löschen, je nach Einstellung in den eigenen Papierkorb, in den von Windows oder endgültig.</summary>
    /// <returns>Was nicht ging; das bleibt im Verlauf.</returns>
    public Task<List<Entry>> Delete(IEnumerable<Entry> list, string mode) => Track(DeleteAll([.. list], mode));

    private readonly HashSet<Entry> _leaving = [];

    /// <param name="still">Gilt der Auftrag noch? Bei vielen Dateien auf einem Netzlaufwerk dauert er Minuten.</param>
    private async Task<List<Entry>> DeleteAll(List<Entry> list, string mode, Func<bool>? still = null)
    {
        list = [.. list.Where(_leaving.Add)]; // schon unterwegs: nicht zweimal
        var failed = new List<Entry>();
        var unwritten = false;
        try
        {
            foreach (var e in list)
            {
                if (_stopping || still?.Invoke() == false) break; // der Rest bleibt, wie er war
                if (!_data.Entries.Contains(e)) continue; // inzwischen aus dem Verlauf genommen: die Datei soll bleiben
                if (still != null && e.Favorite) continue; // beim Aufräumen inzwischen mit Stern versehen
                // Einzeln und gleich eingetragen: wird das Programm mittendrin beendet, kennt die Liste schon alles Verschobene
                var away = Away(e.Path);
                if (away && unwritten) Write();
                var (ok, file) = await Aside([e.Path], () => (Dispose(e, mode, out var f), f));
                if (file != null) _data.Trash.Insert(0, new() { Entry = e, File = file, Deleted = DateTime.Now });
                if (ok) _data.Entries.Remove(e);
                else failed.Add(e);
                if (away) Write(); // ohne Changed: der Verlauf lüde sonst nach jeder Datei alle Vorschaubilder neu
                unwritten = !away;
            }
        }
        finally
        {
            _leaving.ExceptWith(list);
        }
        Save();
        return failed;
    }

    /// <param name="trashed">Name im eigenen Papierkorb.</param>
    private bool Dispose(Entry e, string mode, out string? trashed)
    {
        trashed = null;
        try
        {
            if (!There(e.Path)) return true;
            if ((mode == "own" || mode == "windows" && !HasWindowsBin(e.Path)) && _dir != null)
            {
                Directory.CreateDirectory(TrashDir);
                var name = Guid.NewGuid().ToString("N") + Path.GetExtension(e.Path);
                Carry(e.Path, Path.Combine(TrashDir, name));
                trashed = name;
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

    private const string Part = ".teil";

    /// <summary>Verschieben, auch auf ein anderes Laufwerk; wird es dabei unterbrochen, sieht eine halbe Datei nie wie eine ganze aus.</summary>
    internal static void Carry(string from, string to, bool? far = null)
    {
        if (!(far ?? !Same(Path.GetPathRoot(from) ?? "", Path.GetPathRoot(to) ?? "")))
        {
            File.Move(from, to);
            return;
        }
        try
        {
            File.Copy(from, to + Part, true);
            File.Move(to + Part, to);
        }
        catch
        {
            TryDelete(to + Part);
            throw;
        }
        if (TryDelete(from)) return;
        TryDelete(to); // das Original ließ sich nicht wegnehmen: dann bleibt es dabei
        throw new IOException(from);
    }

    /// <summary>„Nicht zu finden“ heißt nur dann gelöscht, wenn das Laufwerk da ist; sonst eine Ausnahme.</summary>
    private static bool There(string path)
    {
        try
        {
            _ = File.GetAttributes(path);
            return true;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            if (!Directory.Exists(Path.GetPathRoot(path))) throw;
            return false;
        }
    }

    /// <summary>Nur aus der Liste nehmen; gespeicherte Bilder bleiben, wo sie sind.</summary>
    public void Forget(IEnumerable<Entry> list)
    {
        foreach (var e in list.ToArray())
        {
            _data.Entries.Remove(e);
            if (e.Own) DropOwn(e.Path);
        }
        Save();
    }

    /// <summary>Zurück an den alten Platz; ist er belegt, mit „ (2)“ im Namen.</summary>
    public Task<bool> Restore(Trashed t) => Track(Back(t));

    private async Task<bool> Back(Trashed t)
    {
        if (_stopping || !_data.Trash.Contains(t) || !_leaving.Add(t.Entry)) return true; // schon unterwegs oder schon zurück
        try
        {
            var to = await Aside([t.Entry.Path], () =>
            {
                var free = ImageFiles.Free(t.Entry.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(free)!);
                Carry(FileOf(t), free);
                return free;
            });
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
        finally
        {
            _leaving.Remove(t.Entry);
        }
    }

    /// <returns>Was sich nicht löschen ließ; das bleibt im Papierkorb.</returns>
    public List<Trashed> Purge(IEnumerable<Trashed> list)
    {
        var failed = new List<Trashed>();
        foreach (var t in list.Where(t => !_leaving.Contains(t.Entry)).ToArray())
            if (_dir == null || TryDelete(FileOf(t))) _data.Trash.Remove(t);
            else failed.Add(t);
        Save();
        return failed;
    }

    private static bool TryDelete(string file)
    {
        try
        {
            if (new FileInfo(file) is { Exists: true, IsReadOnly: true } f) f.IsReadOnly = false;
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
    public Task<List<Entry>> Expired(int days, DateTime now)
    {
        if (days <= 0) return Task.FromResult<List<Entry>>([]);
        var old = _data.Entries.Where(e => !e.Own && !e.Favorite && e.Since < now.AddDays(-days)).ToList();
        return Aside(old.Select(e => e.Path), () => old.Where(e => File.Exists(e.Path) && File.GetLastWriteTime(e.Path) < now.AddDays(-days) && (e.Size == null || e.Size == SizeOf(e.Path))).ToList());
    }

    /// <summary>Fristen anwenden: Verlauf kürzen, auf Wunsch alte Bilder löschen, Papierkorb leeren.</summary>
    public Task Clean(Settings s, DateTime now) => Track(Tidy(s, now));

    private async Task Tidy(Settings s, DateTime now)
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
        {
            var (days, mode, all) = (s.HistoryDays, s.TrashMode, App.Settings);
            var old = await Expired(days, now);

            // Inzwischen abgeschaltet oder eine andere Frist: dafür galt das Ja nicht
            if (old.Count > 0) await DeleteAll(old, mode, () => s is { DeleteOldFiles: true, KeepHistory: true } && s.HistoryDays == days && s.TrashMode == mode && App.Settings == all); // „Zurücksetzen“ tauscht sie ganz aus
            if (App.Settings != all) // die alten Fristen gelten nicht mehr
            {
                Save();
                return;
            }
            limit = now.AddDays(-s.HistoryDays);
        }
        // Was gerade nicht erreichbar oder gesperrt ist, soll das Aufräumen später noch finden
        bool Old(Entry e) => s.HistoryDays > 0 && e.Since < limit && (e.Own || !s.DeleteOldFiles);
        var gone = _data.Entries.Where(e => !e.Favorite).OrderByDescending(e => e.Since).Where((e, i) => Old(e) || i >= s.HistoryMax).ToList();
        var trash = s.TrashDays > 0 ? _data.Trash.Where(t => t.Deleted < now.AddDays(-s.TrashDays)).ToList() : [];
        if (gone.Count > 0) Forget(gone);
        if (trash.Count > 0) Purge(trash);
        if (gone.Count + trash.Count == 0) Save();
        if (_dir == null || _unread) return;
        try
        {
            if (!Directory.Exists(OwnDir)) return;
            var known = OwnNames();
            var before = _data.Doomed.Count;
            _data.Doomed.RemoveAll(f => TryDelete(Path.Combine(OwnDir, Path.GetFileName(f))));
            if (_data.Doomed.Count < before) Save();
            // Bilder ohne Eintrag nimmt der nächste Start wieder auf, hier fallen nur angefangene Dateien weg
            foreach (var f in Directory.GetFiles(OwnDir).Where(f => !known.Contains(Path.GetFileName(f)) && !f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && File.GetLastWriteTime(f) < now.AddHours(-1))) TryDelete(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Log(e);
        }
    }
}
