using System.IO.Compression;
using System.Text.Json;
using GimboShot.Output;

namespace GimboShot.Editor;

/// <summary>Projektdatei: ZIP mit dem Grundbild, den Elementen als JSON und eingefügten Bildern. Bleibt voll bearbeitbar.</summary>
public static class Project
{
    public const string Extension = ".gimboshot";

    public static void Save(Doc doc, string path)
    {
        var tmp = path + ".tmp";
        try
        {
            Write(doc, tmp);
            File.Move(tmp, path, true);
        }
        catch
        {
            try { File.Delete(tmp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    private static void Write(Doc doc, string tmp)
    {
        using (var zip = new ZipArchive(File.Create(tmp), ZipArchiveMode.Create))
        {
            void Add(string name, byte[] data)
            {
                using var s = zip.CreateEntry(name, name.EndsWith(".png") ? CompressionLevel.NoCompression : CompressionLevel.Optimal).Open();
                s.Write(data);
            }
            Add("bild.png", ImageFiles.Encode(doc.Image, "png", 100));
            Add("elemente.json", JsonSerializer.SerializeToUtf8Bytes(doc.Shapes));
            foreach (var id in doc.Shapes.Select(s => s.Picture).OfType<string>().Distinct())
                if (Doc.Pictures.TryGetValue(id, out var b)) Add($"bilder/{id}.png", ImageFiles.Encode(b, "png", 100));
        }
    }

    public static Doc Load(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        MemoryStream Get(string name)
        {
            var e = zip.GetEntry(name) ?? throw new InvalidDataException(L.T("Das ist keine Projektdatei von Gimbo Shot.", "This is not a Gimbo Shot project file."));
            if (e.Length > 1L << 30) throw new InvalidDataException(L.T("Die Projektdatei ist zu groß.", "The project file is too large."));
            var ms = new MemoryStream();
            using var s = e.Open();
            s.CopyTo(ms);
            ms.Position = 0;
            return ms;
        }
        var doc = new Doc(ImageFiles.Read(Get("bild.png")));
        var shapes = JsonSerializer.Deserialize<List<Shape?>>(Get("elemente.json")) ?? [];
        var pictures = new Dictionary<string, string>();
        foreach (var s in shapes)
        {
            if (s?.Picture is not { } id) continue;
            // Fehlt ein eingefügtes Bild, fällt nur dieses Element weg, nicht das ganze Projekt
            if (!pictures.TryGetValue(id, out var known) && zip.GetEntry($"bilder/{id}.png") != null) known = pictures[id] = Doc.AddPicture(ImageFiles.Read(Get($"bilder/{id}.png")));
            s.Picture = known;
        }
        doc.Load(Shape.Usable(shapes));
        return doc;
    }
}
