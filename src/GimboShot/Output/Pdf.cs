using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GimboShot.Output;

/// <summary>
/// Schreibt eine Anleitung als PDF: Überschrift, dann je Schritt Nummer, Text und Bild. Die benutzten Schriftzeichen stecken in der Datei,
/// damit sie überall gleich aussieht und der Text sich suchen und kopieren lässt.
/// </summary>
public static class Pdf
{
    private const double W = 595, H = 842, Margin = 48, Foot = 40;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private sealed class Face(string id, GlyphTypeface type)
    {
        public string Id { get; } = id;
        public GlyphTypeface Type { get; } = type;
        public SortedDictionary<ushort, int> Used { get; } = [];
    }

    private sealed class Writer
    {
        private readonly Stream _out;
        private readonly List<long> _at = [];

        public Writer(Stream to)
        {
            _out = to;
            Raw("%PDF-1.7\n%\u00E2\u00E3\u00CF\u00D3\n");
        }

        public int Reserve()
        {
            _at.Add(0);
            return _at.Count;
        }

        public void Raw(string s) => _out.Write(Encoding.Latin1.GetBytes(s));

        public int Put(string body, byte[]? data = null, int id = 0)
        {
            if (id == 0) id = Reserve();
            _at[id - 1] = _out.Position;
            Raw($"{id} 0 obj\n");
            if (data == null) Raw(body + "\n");
            else
            {
                using var ms = new MemoryStream();
                using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(data);
                Raw($"<< {body} /Filter /FlateDecode /Length {ms.Length} >>\nstream\n");
                ms.Position = 0;
                ms.CopyTo(_out);
                Raw("\nendstream\n");
            }
            Raw("endobj\n");
            return id;
        }

        public void End(int root, int info)
        {
            var start = _out.Position;
            Raw($"xref\n0 {_at.Count + 1}\n0000000000 65535 f \n");
            foreach (var p in _at) Raw($"{p:D10} 00000 n \n");
            Raw($"trailer\n<< /Size {_at.Count + 1} /Root {root} 0 R /Info {info} 0 R >>\nstartxref\n{start}\n%%EOF\n");
        }
    }

    private static string N(double v) => v.ToString("0.###", Inv);

    private static GlyphTypeface? Font(string name, FontWeight weight) =>
        new Typeface(new(name), FontStyles.Normal, weight, FontStretches.Normal).TryGetGlyphTypeface(out var g) ? g : null;

    public static byte[] Guide(string title, IReadOnlyList<(string Text, BitmapSource Image)> steps)
    {
        using var ms = new MemoryStream();
        Guide(ms, title, steps);
        return ms.ToArray();
    }

    /// <param name="to">Leer und am Anfang: die Datei merkt sich, wo jedes Stück steht.</param>
    public static void Guide(Stream to, string title, IReadOnlyList<(string Text, BitmapSource Image)> steps)
    {
        var w = new Writer(to);
        List<Face> Faces(string prefix, FontWeight weight) => [.. new[] { "Segoe UI", "Arial", "Segoe UI Symbol", "Microsoft YaHei UI", "Yu Gothic UI", "Malgun Gothic" }
            .Select(n => Font(n, weight)).OfType<GlyphTypeface>().DistinctBy(g => g.FontUri).Select((g, i) => new Face(prefix + i, g))];
        List<Face> plain = Faces("F", FontWeights.Normal), bold = Faces("B", FontWeights.SemiBold);
        if (plain.Count == 0 || bold.Count == 0) throw new InvalidOperationException(L.T("Keine passende Schrift gefunden.", "No suitable font found."));

        // Dazu das Zeichen, das wirklich dasteht: so findet und kopiert man, was man sieht
        (Face Face, ushort Glyph, int Char) Glyph(List<Face> faces, int c)
        {
            if (c == 0xA0) c = ' ';
            foreach (var f in faces)
                if (f.Type.CharacterToGlyphMap.TryGetValue(c, out var g)) return (f, g, c);
            return (faces[0], faces[0].Type.CharacterToGlyphMap.TryGetValue('?', out var q) ? q : (ushort)0, '?');
        }
        double Width(List<Face> faces, string s, double size) => s.EnumerateRunes().Sum(r => Glyph(faces, r.Value) is var (f, g, _) ? f.Type.AdvanceWidths[g] * size : 0);

        List<string> Wrap(List<Face> faces, string text, double size, double max)
        {
            var lines = new List<string>();
            foreach (var para in text.ReplaceLineEndings("\n").Replace('\t', ' ').Split('\n'))
            {
                var line = "";
                foreach (var word in para.Split(' '))
                {
                    var next = line.Length == 0 ? word : line + " " + word;
                    if (Width(faces, next, size) <= max)
                    {
                        line = next;
                        continue;
                    }
                    if (line.Length > 0) lines.Add(line);
                    line = "";
                    foreach (var r in word.EnumerateRunes()) // ein Wort, das allein zu lang ist (Adresse, Pfad)
                    {
                        if (line.Length > 0 && Width(faces, line + r, size) > max)
                        {
                            lines.Add(line);
                            line = "";
                        }
                        line += r;
                    }
                }
                lines.Add(line);
            }
            return lines;
        }

        var pages = new List<(StringBuilder Content, List<int> Images)>();
        StringBuilder page = null!;
        var y = 0.0;
        void NewPage()
        {
            pages.Add((page = new(), []));
            y = H - Margin;
        }
        void Write(List<Face> faces, string s, double x, double baseline, double size, string color)
        {
            page.Append($"BT {color} rg {N(x)} {N(baseline)} Td ");
            Face? now = null;
            var hex = new StringBuilder();
            void Flush()
            {
                if (hex.Length > 0) page.Append($"/{now!.Id} {N(size)} Tf <{hex}> Tj ");
                hex.Clear();
            }
            foreach (var r in s.EnumerateRunes())
            {
                if (Rune.IsControl(r)) continue;
                var (f, g, c) = Glyph(faces, r.Value);
                if (f != now) Flush();
                now = f;
                f.Used.TryAdd(g, c);
                hex.Append(g.ToString("X4"));
            }
            Flush();
            page.Append("ET\n");
        }

        NewPage();
        const string ink = "0.1 0.106 0.118", soft = "0.35 0.37 0.41";
        if (title.Trim().Length > 0)
        {
            foreach (var l in Wrap(bold, title.Trim(), 22, W - 2 * Margin))
            {
                Write(bold, l, Margin, y - 20, 22, ink);
                y -= 29;
            }
            y -= 14;
        }
        const double indent = 34, size = 12, step = 17;
        for (var i = 0; i < steps.Count; i++)
        {
            var (text, image) = steps[i];
            var lines = text.Trim().Length > 0 ? Wrap(plain, text.Trim(), size, W - 2 * Margin - indent) : [""];
            double k = Math.Min(0.75, Math.Min((W - 2 * Margin) / image.PixelWidth, 330.0 / image.PixelHeight)), iw = image.PixelWidth * k, ih = image.PixelHeight * k;
            // Text und Bild eines Schritts bleiben zusammen, solange beides auf eine Seite passt
            var need = Math.Max(24, lines.Count * step + 4) + 8 + ih;
            if (y - need < Margin + Foot && y < H - Margin) NewPage();
            Circle(page, Margin + 11, y - 11, 11);
            var num = (i + 1).ToString();
            var ns = num.Length > 2 ? 9.0 : 11;
            Write(bold, num, Margin + 11 - Width(bold, num, ns) / 2, y - 11 - ns * 0.36, ns, "1 1 1");
            var ty = y - 15;
            foreach (var l in lines)
            {
                if (ty < Margin + Foot)
                {
                    NewPage();
                    ty = y - 15;
                }
                Write(plain, l, Margin + indent, ty, size, ink);
                ty -= step;
            }
            y = Math.Min(y - 24, ty + step - 6) - 8;
            if (y - ih < Margin + Foot - 1) NewPage();
            var id = Picture(w, image);
            pages[^1].Images.Add(id);
            page.Append($"q {N(iw)} 0 0 {N(ih)} {N(Margin)} {N(y - ih)} cm /I{id} Do Q\n0.8 0.82 0.85 RG 0.6 w {N(Margin)} {N(y - ih)} {N(iw)} {N(ih)} re S\n");
            y -= ih + 26;
        }
        for (var i = 0; i < pages.Count; i++)
        {
            page = pages[i].Content;
            var t = $"{i + 1} / {pages.Count}";
            Write(plain, t, W - Margin - Width(plain, t, 9), Margin - 14, 9, soft);
        }

        var fonts = new StringBuilder();
        foreach (var f in plain.Concat(bold).Where(f => f.Used.Count > 0)) fonts.Append($"/{f.Id} {Embed(w, f)} 0 R ");
        var tree = w.Reserve();
        var kids = pages.Select(p =>
        {
            var c = w.Put("", Encoding.Latin1.GetBytes(p.Content.ToString()));
            return w.Put($"<< /Type /Page /Parent {tree} 0 R /MediaBox [0 0 {N(W)} {N(H)}] /Contents {c} 0 R /Resources << /Font << {fonts}>> /XObject << {string.Concat(p.Images.Select(i => $"/I{i} {i} 0 R "))}>> >> >>");
        }).ToList();
        w.Put($"<< /Type /Pages /Count {kids.Count} /Kids [{string.Join(' ', kids.Select(k => $"{k} 0 R"))}] >>", id: tree);
        var root = w.Put($"<< /Type /Catalog /Pages {tree} 0 R /Lang ({L.T("de", "en")}) /ViewerPreferences << /DisplayDocTitle true >> >>");
        var info = w.Put($"<< /Title <FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(title.Trim()))}> /Producer (Gimbo Shot) >>");
        w.End(root, info);
    }

    private static void Circle(StringBuilder p, double x, double y, double r)
    {
        var c = r * 0.5523;
        p.Append($"0.604 0.329 0.188 rg {N(x + r)} {N(y)} m {N(x + r)} {N(y + c)} {N(x + c)} {N(y + r)} {N(x)} {N(y + r)} c {N(x - c)} {N(y + r)} {N(x - r)} {N(y + c)} {N(x - r)} {N(y)} c "
            + $"{N(x - r)} {N(y - c)} {N(x - c)} {N(y - r)} {N(x)} {N(y - r)} c {N(x + c)} {N(y - r)} {N(x + r)} {N(y - c)} {N(x + r)} {N(y)} c f\n");
    }

    private static int Picture(Writer w, BitmapSource image)
    {
        var b = new FormatConvertedBitmap(ImageFiles.Opaque(image), PixelFormats.Rgb24, null, 0);
        int pw = b.PixelWidth, ph = b.PixelHeight, row = pw * 3;
        var px = new byte[row * ph];
        b.CopyPixels(px, row, 0);
        // Jede Zeile als Unterschied zur vorigen (PNG-Filter „Up“): Bildschirmfotos werden so viel kleiner
        var packed = new byte[(row + 1) * ph];
        for (var y = 0; y < ph; y++)
        {
            packed[y * (row + 1)] = 2;
            for (var x = 0; x < row; x++) packed[y * (row + 1) + 1 + x] = (byte)(px[y * row + x] - (y > 0 ? px[(y - 1) * row + x] : 0));
        }
        return w.Put($"/Type /XObject /Subtype /Image /Width {pw} /Height {ph} /ColorSpace /DeviceRGB /BitsPerComponent 8 /DecodeParms << /Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns {pw} >>", packed);
    }

    private static int Embed(Writer w, Face f)
    {
        var t = f.Type;
        byte[] data;
        try
        {
            data = t.ComputeSubset([.. f.Used.Keys.Append((ushort)0).Distinct()]);
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or InvalidOperationException)
        {
            using var s = t.GetFontStream();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            data = ms.ToArray();
        }
        var name = "GIMBOS+" + new string([.. (t.Win32FamilyNames.Values.FirstOrDefault() ?? "Font").Where(char.IsAsciiLetterOrDigit)]) + f.Id;
        var file = w.Put($"/Length1 {data.Length}", data);
        int E(double v) => (int)Math.Round(v * 1000);
        var desc = w.Put($"<< /Type /FontDescriptor /FontName /{name} /Flags 32 /FontBBox [-600 -400 2000 1200] /ItalicAngle 0 /Ascent {E(t.Baseline)} /Descent {-E(t.Height - t.Baseline)} /CapHeight {E(t.CapsHeight)} /StemV 80 /FontFile2 {file} 0 R >>");
        var widths = string.Concat(f.Used.Keys.Select(g => $"{g} [{E(t.AdvanceWidths[g])}] "));
        var cid = w.Put($"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{name} /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor {desc} 0 R /W [{widths}] /CIDToGIDMap /Identity >>");
        var map = new StringBuilder("/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CMapName /Gimbo def /CMapType 2 def 1 begincodespacerange <0000> <FFFF> endcodespacerange\n");
        foreach (var part in f.Used.Chunk(100))
            map.Append($"{part.Length} beginbfchar\n").Append(string.Concat(part.Select(u => $"<{u.Key:X4}> <{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(new Rune(u.Value).ToString()))}>\n"))).Append("endbfchar\n");
        map.Append("endcmap CMapName currentdict /CMap defineresource pop end end");
        var uni = w.Put("", Encoding.Latin1.GetBytes(map.ToString()));
        return w.Put($"<< /Type /Font /Subtype /Type0 /BaseFont /{name} /Encoding /Identity-H /DescendantFonts [{cid} 0 R] /ToUnicode {uni} 0 R >>");
    }
}
