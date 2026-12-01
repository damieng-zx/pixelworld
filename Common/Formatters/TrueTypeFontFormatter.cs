using PixelWorld.Fonts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PixelWorld.Formatters;

/// <summary>
/// Writes a font as a TrueType .ttf with every pixel traced as a square outline.
/// </summary>
/// <remarks>
/// The metrics follow the ZX Origins fonts: 100 units per pixel on an 800 unit em, with the line
/// ascender at 700, no descender and a line gap of 100, so the line is the 8 pixel cell. The Windows
/// ascent and descent follow the ink so nothing is clipped. The Spectrum's £ and © go to their Unicode
/// code points rather than ` and DEL. The font has no hinting; at multiples of 8 pixels the outlines
/// already land on whole pixels.
/// </remarks>
public static class TrueTypeFontFormatter
{
    public const Int32 UnitsPerPixel = 100;
    private const Int32 UnitsPerEm = 800;
    private const Int16 Ascender = 700;
    private const Int16 Descender = 0;
    private const Int16 LineGap = 100;
    private const Int16 XHeight = 500;
    private const Int16 CapHeight = 700;

    private static readonly DateTime MacEpoch = new(1904, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private sealed class OutputGlyph(String name, Int32? code, Int32 advance, IReadOnlyList<(Int32 X, Int32 Y)[]> contours)
    {
        public String Name { get; } = name;
        public Int32? Code { get; } = code;
        public Int32 Advance { get; } = advance;
        public IReadOnlyList<(Int32 X, Int32 Y)[]> Contours { get; } = contours;
        public Boolean IsEmpty => Contours.Count == 0;
        public Int32 XMin => IsEmpty ? 0 : Contours.SelectMany(c => c).Min(p => p.X);
        public Int32 XMax => IsEmpty ? 0 : Contours.SelectMany(c => c).Max(p => p.X);
        public Int32 YMin => IsEmpty ? 0 : Contours.SelectMany(c => c).Min(p => p.Y);
        public Int32 YMax => IsEmpty ? 0 : Contours.SelectMany(c => c).Max(p => p.Y);
    }

    public static void Write(Font font, Stream output, TrueTypeFontInfo info)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(info.FamilyName);
        ValidateVendorId(info.VendorId);
        var baselineRow = info.BaselineRow ?? BaselineFinder.Find(font);
        if (baselineRow < 0 || baselineRow > font.Height)
            throw new ArgumentOutOfRangeException(nameof(info), $"Baseline row must be between 0 and {font.Height}.");

        var glyphs = BuildGlyphs(font, baselineRow);
        var style = new StyleDetails(info.StyleName);
        var drawn = glyphs.Where(g => !g.IsEmpty).ToList();
        var bounds = drawn.Count == 0
            ? (XMin: 0, YMin: 0, XMax: 0, YMax: 0)
            : (XMin: drawn.Min(g => g.XMin), YMin: drawn.Min(g => g.YMin), XMax: drawn.Max(g => g.XMax), YMax: drawn.Max(g => g.YMax));

        var (glyf, loca, longOffsets) = BuildGlyf(glyphs);

        var tables = new Dictionary<String, Byte[]>
        {
            ["head"] = BuildHead(info, style, bounds, longOffsets),
            ["hhea"] = BuildHhea(glyphs, drawn),
            ["maxp"] = BuildMaxp(glyphs),
            ["OS/2"] = BuildOs2(info, style, glyphs, bounds),
            ["hmtx"] = BuildHmtx(glyphs),
            ["cmap"] = BuildCmap(glyphs),
            ["loca"] = loca,
            ["glyf"] = glyf,
            ["name"] = BuildName(info, style),
            ["post"] = BuildPost(glyphs),
            ["gasp"] = BuildGasp(),
        };

        var bytes = Assemble(tables);
        output.Write(bytes, 0, bytes.Length);
    }

    private static List<OutputGlyph> BuildGlyphs(Font font, Int32 baselineRow)
    {
        var cellAdvance = (font.Glyphs.TryGetValue(' ', out var space) ? space.Width : 8) * UnitsPerPixel;

        var glyphs = new List<OutputGlyph>
        {
            new(".notdef", null, cellAdvance, []),
            new("NULL", 0x0000, 0, []),
            new("nonmarkingreturn", 0x000D, cellAdvance, []),
        };

        // Control characters (the extra slots Spectrum.UK maps a long file to) have no place in a
        // TrueType font, and a blank glyph other than space is a character the font doesn't draw, so
        // leave it out and let the system fall back to another font.
        var drawable = font.Glyphs
            .Where(g => !Char.IsControl(g.Key) && (g.Key == ' ' || !g.Value.IsBlank()))
            .OrderBy(g => g.Key);

        foreach (var (c, glyph) in drawable)
        {
            var yShift = baselineRow - glyph.Height;
            var contours = GlyphTracer.Trace(glyph)
                .Select(contour => contour.Select(p => (p.X * UnitsPerPixel, (p.Y + yShift) * UnitsPerPixel)).ToArray())
                .ToList();
            glyphs.Add(new OutputGlyph(GlyphNames.For(c), c, glyph.Width * UnitsPerPixel, contours));
        }

        return glyphs;
    }

    private static (Byte[] Glyf, Byte[] Loca, Boolean LongOffsets) BuildGlyf(List<OutputGlyph> glyphs)
    {
        var glyf = new BigEndianWriter();
        var offsets = new List<Int32>();

        foreach (var glyph in glyphs)
        {
            offsets.Add(glyf.Length);
            if (glyph.IsEmpty) continue;

            glyf.I16(glyph.Contours.Count);
            glyf.I16(glyph.XMin);
            glyf.I16(glyph.YMin);
            glyf.I16(glyph.XMax);
            glyf.I16(glyph.YMax);

            var endPoint = -1;
            foreach (var contour in glyph.Contours)
            {
                endPoint += contour.Length;
                glyf.U16(endPoint);
            }

            glyf.U16(0); // No instructions

            var flags = new List<Byte>();
            var xs = new BigEndianWriter();
            var ys = new BigEndianWriter();
            var (lastX, lastY) = (0, 0);
            foreach (var (x, y) in glyph.Contours.SelectMany(c => c))
            {
                const Byte onCurve = 0x01;
                flags.Add((Byte)(onCurve | EncodeDelta(xs, x - lastX, 0x02, 0x10) | EncodeDelta(ys, y - lastY, 0x04, 0x20)));
                (lastX, lastY) = (x, y);
            }

            WriteFlags(glyf, flags);
            glyf.Bytes(xs.ToArray());
            glyf.Bytes(ys.ToArray());
            glyf.Pad(2);
        }

        offsets.Add(glyf.Length);

        var longOffsets = offsets[^1] / 2 > UInt16.MaxValue;
        var loca = new BigEndianWriter();
        foreach (var offset in offsets)
            if (longOffsets)
                loca.U32((UInt32)offset);
            else
                loca.U16(offset / 2);

        return (glyf.ToArray(), loca.ToArray(), longOffsets);
    }

    private static Byte EncodeDelta(BigEndianWriter writer, Int32 delta, Byte shortFlag, Byte sameOrPositiveFlag)
    {
        if (delta == 0) return sameOrPositiveFlag;

        if (Math.Abs(delta) <= Byte.MaxValue)
        {
            writer.U8((Byte)Math.Abs(delta));
            return (Byte)(shortFlag | (delta > 0 ? sameOrPositiveFlag : 0));
        }

        writer.I16(delta);
        return 0;
    }

    private static void WriteFlags(BigEndianWriter writer, List<Byte> flags)
    {
        const Byte repeat = 0x08;
        for (var i = 0; i < flags.Count;)
        {
            var run = 1;
            while (i + run < flags.Count && flags[i + run] == flags[i] && run < 256) run++;
            if (run > 1)
            {
                writer.U8((Byte)(flags[i] | repeat));
                writer.U8((Byte)(run - 1));
            }
            else
            {
                writer.U8(flags[i]);
            }

            i += run;
        }
    }

    private static Byte[] BuildHead(TrueTypeFontInfo info, StyleDetails style, (Int32 XMin, Int32 YMin, Int32 XMax, Int32 YMax) bounds, Boolean longOffsets)
    {
        var created = (Int64)(info.Created.ToUniversalTime() - MacEpoch).TotalSeconds;

        var w = new BigEndianWriter();
        w.U16(1); // Major version
        w.U16(0); // Minor version
        w.I32((Int32)Math.Round(info.Version * 65536m)); // Font revision
        w.U32(0); // Checksum adjustment, filled in once the whole font is written
        w.U32(0x5F0F3CF5); // Magic number
        w.U16(0b1001); // Baseline at y=0, integer scaling
        w.U16(UnitsPerEm);
        w.I64(created);
        w.I64(created); // Modified
        w.I16(bounds.XMin);
        w.I16(bounds.YMin);
        w.I16(bounds.XMax);
        w.I16(bounds.YMax);
        w.U16(style.MacStyle);
        w.U16(8); // Smallest readable size in pixels: one pixel per font pixel
        w.I16(2); // Font direction hint (deprecated): left to right and neutrals
        w.I16(longOffsets ? 1 : 0);
        w.I16(0); // Glyph data format
        return w.ToArray();
    }

    private static Byte[] BuildHhea(List<OutputGlyph> glyphs, List<OutputGlyph> drawn)
    {
        var w = new BigEndianWriter();
        w.U16(1);
        w.U16(0);
        w.I16(Ascender);
        w.I16(Descender);
        w.I16(LineGap);
        w.U16(glyphs.Max(g => g.Advance));
        w.I16(drawn.Count == 0 ? 0 : drawn.Min(g => g.XMin));
        w.I16(drawn.Count == 0 ? 0 : drawn.Min(g => g.Advance - g.XMax));
        w.I16(drawn.Count == 0 ? 0 : drawn.Max(g => g.XMax));
        w.I16(1); // Caret slope rise: upright
        w.I16(0); // Caret slope run
        w.I16(0); // Caret offset
        for (var i = 0; i < 4; i++) w.I16(0); // Reserved
        w.I16(0); // Metric data format
        w.U16(glyphs.Count); // Number of horizontal metrics
        return w.ToArray();
    }

    private static Byte[] BuildMaxp(List<OutputGlyph> glyphs)
    {
        var w = new BigEndianWriter();
        w.U32(0x00010000);
        w.U16(glyphs.Count);
        w.U16(glyphs.Max(g => g.Contours.Sum(c => c.Length)));
        w.U16(glyphs.Max(g => g.Contours.Count));
        w.U16(0); // Max composite points
        w.U16(0); // Max composite contours
        w.U16(1); // Max zones: no twilight zone
        for (var i = 0; i < 8; i++) w.U16(0); // Twilight points, storage, function and instruction defs, stack, instructions, components
        return w.ToArray();
    }

    private static Byte[] BuildOs2(TrueTypeFontInfo info, StyleDetails style, List<OutputGlyph> glyphs, (Int32 XMin, Int32 YMin, Int32 XMax, Int32 YMax) bounds)
    {
        var codes = glyphs.Where(g => g.Code.HasValue).Select(g => g.Code!.Value).ToList();
        var widths = glyphs.Where(g => g.Advance > 0).Select(g => g.Advance).ToList();

        var w = new BigEndianWriter();
        w.U16(4); // Version
        w.I16((Int32)Math.Round(widths.Average()));
        w.U16(style.Weight);
        w.U16(5); // Width class: medium (normal)
        w.U16(0); // Embedding: installable
        w.I16(560); // Subscript x size
        w.I16(520); // Subscript y size
        w.I16(0); // Subscript x offset
        w.I16(112); // Subscript y offset
        w.I16(560); // Superscript x size
        w.I16(520); // Superscript y size
        w.I16(0); // Superscript x offset
        w.I16(382); // Superscript y offset
        w.I16(40); // Strikeout size
        w.I16(200); // Strikeout position
        w.I16(0x080A); // Family class: sans serif, matrix
        w.Bytes(new Byte[10]); // PANOSE: any
        w.U32(codes.Any(c => c is >= 0x20 and <= 0x7E) ? 1u : 0u); // Unicode ranges: Basic Latin
        w.U32(0);
        w.U32(0);
        w.U32(0);
        w.Bytes(Encoding.ASCII.GetBytes(info.VendorId.PadRight(4)));
        w.U16(style.FsSelection);
        w.U16(Math.Min(codes.Min(), 0xFFFF));
        w.U16(Math.Min(codes.Max(), 0xFFFF));
        w.I16(Ascender);
        w.I16(Descender);
        w.I16(LineGap);
        w.U16(Math.Max(bounds.YMax, 0)); // Windows clips outside its ascent and descent, so follow the ink
        w.U16(Math.Max(-bounds.YMin, 0));
        w.U32(1); // Code pages: Latin 1
        w.U32(0);
        w.I16(XHeight);
        w.I16(CapHeight);
        w.U16(0); // Default character
        w.U16(0x20); // Break character
        w.U16(0); // Max context: no kerning or ligatures
        return w.ToArray();
    }

    private static Byte[] BuildHmtx(List<OutputGlyph> glyphs)
    {
        var w = new BigEndianWriter();
        foreach (var glyph in glyphs)
        {
            w.U16(glyph.Advance);
            w.I16(glyph.XMin);
        }

        return w.ToArray();
    }

    private static Byte[] BuildCmap(List<OutputGlyph> glyphs)
    {
        var mapped = glyphs
            .Select((g, id) => (Code: g.Code, Id: id))
            .Where(m => m.Code is >= 0 and < 0xFFFF)
            .Select(m => (Code: m.Code!.Value, m.Id))
            .OrderBy(m => m.Code)
            .ToList();

        // A segment for each run of codes that maps to a run of glyphs, plus the closing 0xFFFF one.
        var segments = new List<(Int32 Start, Int32 End, Int32 Delta)>();
        foreach (var (code, id) in mapped)
        {
            if (segments.Count > 0 && segments[^1].End == code - 1 && segments[^1].Delta == id - code)
                segments[^1] = segments[^1] with { End = code };
            else
                segments.Add((code, code, id - code));
        }

        segments.Add((0xFFFF, 0xFFFF, 1));

        var segCount = segments.Count;
        var searchRange = 2 * (1 << (Int32)Math.Floor(Math.Log2(segCount)));

        var subtable = new BigEndianWriter();
        subtable.U16(4); // Format
        subtable.U16(16 + segCount * 8); // Length
        subtable.U16(0); // Language
        subtable.U16(segCount * 2);
        subtable.U16(searchRange);
        subtable.U16((Int32)Math.Log2(searchRange / 2));
        subtable.U16(segCount * 2 - searchRange);
        foreach (var segment in segments) subtable.U16(segment.End);
        subtable.U16(0); // Reserved
        foreach (var segment in segments) subtable.U16(segment.Start);
        foreach (var segment in segments) subtable.U16(segment.Delta & 0xFFFF);
        foreach (var _ in segments) subtable.U16(0); // Range offsets: deltas only

        var w = new BigEndianWriter();
        w.U16(0); // Version
        w.U16(2); // Encoding records, both pointing at the one subtable
        w.U16(0); // Unicode
        w.U16(3); // BMP
        w.U32(20);
        w.U16(3); // Windows
        w.U16(1); // Unicode BMP
        w.U32(20);
        w.Bytes(subtable.ToArray());
        return w.ToArray();
    }

    private static Byte[] BuildName(TrueTypeFontInfo info, StyleDetails style)
    {
        var family = info.FamilyName.Trim();
        var fullName = $"{family} {style.Name}";
        var owner = info.Author ?? info.Company;
        var version = info.Version.ToString("0.000", CultureInfo.InvariantCulture);

        var names = new SortedDictionary<Int32, String?>
        {
            [0] = info.Copyright ?? (owner is null ? null : $"Copyright {info.Year} {owner}."),
            [1] = style.IsRibbi ? family : fullName,
            [2] = style.IsRibbi ? style.Name : style.IsItalic ? "Italic" : "Regular",
            [3] = $"{(owner ?? info.VendorId).Replace(" ", "")}: {fullName}: {info.Year}",
            [4] = fullName,
            [5] = $"Version {version}",
            [6] = PostScriptName(family, style.Name),
            [7] = info.Trademark,
            [8] = info.Company,
            [9] = info.Author,
            [10] = info.Description,
            [11] = info.CompanyUrl,
            [12] = info.AuthorUrl,
            [13] = info.License,
            [14] = info.LicenseUrl,
            [16] = style.IsRibbi ? null : family,
            [17] = style.IsRibbi ? null : style.Name,
        };

        var records = names.Where(n => !String.IsNullOrEmpty(n.Value)).ToList();
        var storage = new BigEndianWriter();
        var w = new BigEndianWriter();
        w.U16(0); // Format
        w.U16(records.Count);
        w.U16(6 + records.Count * 12);
        foreach (var (id, value) in records)
        {
            var text = Encoding.BigEndianUnicode.GetBytes(value!);
            w.U16(3); // Windows
            w.U16(1); // Unicode BMP
            w.U16(0x0409); // English (United States)
            w.U16(id);
            w.U16(text.Length);
            w.U16(storage.Length);
            storage.Bytes(text);
        }

        w.Bytes(storage.ToArray());
        return w.ToArray();
    }

    private static String PostScriptName(String family, String style)
    {
        static String Clean(String s) => new(s.Where(c => c is > ' ' and <= '~' && !"[](){}<>/%".Contains(c)).ToArray());
        var name = $"{Clean(family)}-{Clean(style)}";
        return name.Length > 63 ? name[..63] : name;
    }

    private static Byte[] BuildPost(List<OutputGlyph> glyphs)
    {
        var w = new BigEndianWriter();
        w.U32(0x00020000); // Version 2: glyph names
        w.U32(0); // Italic angle
        w.I16(-50); // Underline position
        w.I16(100); // Underline thickness
        w.U32(1); // Fixed pitch
        for (var i = 0; i < 4; i++) w.U32(0); // Memory usage hints
        w.U16(glyphs.Count);

        var extraNames = new List<String>();
        foreach (var glyph in glyphs)
        {
            var index = Array.IndexOf(StandardMacGlyphNames, glyph.Name);
            if (index < 0)
            {
                index = StandardMacGlyphNames.Length + extraNames.Count;
                extraNames.Add(glyph.Name);
            }

            w.U16(index);
        }

        foreach (var name in extraNames)
        {
            var bytes = Encoding.ASCII.GetBytes(name);
            w.U8((Byte)bytes.Length);
            w.Bytes(bytes);
        }

        return w.ToArray();
    }

    private static Byte[] BuildGasp()
    {
        var w = new BigEndianWriter();
        w.U16(1); // Version
        w.U16(3); // Ranges
        w.U16(8); // Up to 8 pixels: smoothed, as a pixel font scaled down can't be crisp
        w.U16(0x0002);
        w.U16(16); // Up to 16 pixels: grid-fitted without smoothing, keeping the pixels sharp
        w.U16(0x0001);
        w.U16(0xFFFF); // Above that: both
        w.U16(0x0003);
        return w.ToArray();
    }

    private static Byte[] Assemble(Dictionary<String, Byte[]> tables)
    {
        // Tables are laid out in the order the OpenType spec recommends, but listed in tag order.
        String[] layout = ["head", "hhea", "maxp", "OS/2", "hmtx", "cmap", "loca", "glyf", "name", "post", "gasp"];
        var directory = tables.Keys.OrderBy(t => t, StringComparer.Ordinal).ToList();

        var offsets = new Dictionary<String, Int32>();
        var offset = 12 + 16 * tables.Count;
        foreach (var tag in layout)
        {
            offsets[tag] = offset;
            offset += (tables[tag].Length + 3) & ~3;
        }

        var entrySelector = (Int32)Math.Floor(Math.Log2(tables.Count));
        var searchRange = 16 * (1 << entrySelector);

        var w = new BigEndianWriter();
        w.U32(0x00010000); // TrueType outlines
        w.U16(tables.Count);
        w.U16(searchRange);
        w.U16(entrySelector);
        w.U16(tables.Count * 16 - searchRange);
        foreach (var tag in directory)
        {
            w.Bytes(Encoding.ASCII.GetBytes(tag));
            w.U32(Checksum(tables[tag]));
            w.U32((UInt32)offsets[tag]);
            w.U32((UInt32)tables[tag].Length);
        }

        foreach (var tag in layout)
        {
            w.Bytes(tables[tag]);
            w.Pad(4);
        }

        var font = w.ToArray();
        var adjustment = 0xB1B0AFBA - Checksum(font);
        var headOffset = offsets["head"] + 8;
        font[headOffset] = (Byte)(adjustment >> 24);
        font[headOffset + 1] = (Byte)(adjustment >> 16);
        font[headOffset + 2] = (Byte)(adjustment >> 8);
        font[headOffset + 3] = (Byte)adjustment;
        return font;
    }

    public static UInt32 Checksum(Byte[] data)
    {
        var sum = 0u;
        for (var i = 0; i < data.Length; i += 4)
        {
            var word = 0u;
            for (var j = 0; j < 4; j++)
                word = (word << 8) | (i + j < data.Length ? data[i + j] : 0u);
            sum += word;
        }

        return sum;
    }

    private static void ValidateVendorId(String vendorId)
    {
        if (vendorId.Length is < 1 or > 4 || vendorId.Any(c => c is < ' ' or > '~'))
            throw new ArgumentException($"Vendor ID '{vendorId}' must be 1 to 4 printable ASCII characters.", nameof(vendorId));
    }

    private sealed class StyleDetails
    {
        public String Name { get; }
        public Boolean IsItalic { get; }
        public Boolean IsBold { get; }
        public Boolean IsRibbi { get; }
        public Int32 Weight { get; }

        public StyleDetails(String styleName)
        {
            Name = String.IsNullOrWhiteSpace(styleName) ? "Regular" : styleName.Trim();
            var compact = Name.Replace(" ", "").Replace("-", "").ToLowerInvariant();

            IsItalic = compact.Contains("italic") || compact.Contains("oblique");
            IsBold = compact is "bold" or "bolditalic";
            IsRibbi = compact is "regular" or "bold" or "italic" or "bolditalic";
            if (IsRibbi)
                Name = compact switch { "bold" => "Bold", "italic" => "Italic", "bolditalic" => "Bold Italic", _ => "Regular" };

            Weight = compact.Replace("italic", "").Replace("oblique", "") switch
            {
                "thin" or "hairline" => 100,
                "extralight" or "ultralight" => 200,
                "light" => 300,
                "medium" => 500,
                "semibold" or "demibold" => 600,
                "bold" => 700,
                "extrabold" or "ultrabold" => 800,
                "black" or "heavy" => 900,
                _ => 400,
            };
        }

        public Int32 FsSelection => (IsItalic ? 0x01 : 0) | (IsBold ? 0x20 : 0) | (!IsItalic && !IsBold ? 0x40 : 0);

        public Int32 MacStyle => (IsBold ? 0x01 : 0) | (IsItalic ? 0x02 : 0);
    }

    private sealed class BigEndianWriter
    {
        private readonly MemoryStream stream = new();

        public Int32 Length => (Int32)stream.Length;

        public void U8(Byte value) => stream.WriteByte(value);

        public void U16(Int32 value)
        {
            stream.WriteByte((Byte)(value >> 8));
            stream.WriteByte((Byte)value);
        }

        public void I16(Int32 value) => U16(value);

        public void U32(UInt32 value)
        {
            U16((Int32)(value >> 16));
            U16((Int32)(value & 0xFFFF));
        }

        public void I32(Int32 value) => U32((UInt32)value);

        public void I64(Int64 value)
        {
            U32((UInt32)(value >> 32));
            U32((UInt32)value);
        }

        public void Bytes(Byte[] bytes) => stream.Write(bytes, 0, bytes.Length);

        public void Pad(Int32 alignment)
        {
            while (stream.Length % alignment != 0) stream.WriteByte(0);
        }

        public Byte[] ToArray() => stream.ToArray();
    }

    // The 258 glyph names a version 2 post table can refer to by index rather than spelling out.
    private static readonly String[] StandardMacGlyphNames =
    [
        ".notdef", ".null", "nonmarkingreturn", "space", "exclam", "quotedbl", "numbersign", "dollar", "percent",
        "ampersand", "quotesingle", "parenleft", "parenright", "asterisk", "plus", "comma", "hyphen", "period",
        "slash", "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "colon",
        "semicolon", "less", "equal", "greater", "question", "at", "A", "B", "C", "D", "E", "F", "G", "H", "I", "J",
        "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z", "bracketleft", "backslash",
        "bracketright", "asciicircum", "underscore", "grave", "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k",
        "l", "m", "n", "o", "p", "q", "r", "s", "t", "u", "v", "w", "x", "y", "z", "braceleft", "bar", "braceright",
        "asciitilde", "Adieresis", "Aring", "Ccedilla", "Eacute", "Ntilde", "Odieresis", "Udieresis", "aacute",
        "agrave", "acircumflex", "adieresis", "atilde", "aring", "ccedilla", "eacute", "egrave", "ecircumflex",
        "edieresis", "iacute", "igrave", "icircumflex", "idieresis", "ntilde", "oacute", "ograve", "ocircumflex",
        "odieresis", "otilde", "uacute", "ugrave", "ucircumflex", "udieresis", "dagger", "degree", "cent",
        "sterling", "section", "bullet", "paragraph", "germandbls", "registered", "copyright", "trademark", "acute",
        "dieresis", "notequal", "AE", "Oslash", "infinity", "plusminus", "lessequal", "greaterequal", "yen", "mu",
        "partialdiff", "summation", "product", "pi", "integral", "ordfeminine", "ordmasculine", "Omega", "ae",
        "oslash", "questiondown", "exclamdown", "logicalnot", "radical", "florin", "approxequal", "Delta",
        "guillemotleft", "guillemotright", "ellipsis", "nonbreakingspace", "Agrave", "Atilde", "Otilde", "OE", "oe",
        "endash", "emdash", "quotedblleft", "quotedblright", "quoteleft", "quoteright", "divide", "lozenge",
        "ydieresis", "Ydieresis", "fraction", "currency", "guilsinglleft", "guilsinglright", "fi", "fl",
        "daggerdbl", "periodcentered", "quotesinglbase", "quotedblbase", "perthousand", "Acircumflex",
        "Ecircumflex", "Aacute", "Edieresis", "Egrave", "Iacute", "Icircumflex", "Idieresis", "Igrave", "Oacute",
        "Ocircumflex", "apple", "Ograve", "Uacute", "Ucircumflex", "Ugrave", "dotlessi", "circumflex", "tilde",
        "macron", "breve", "dotaccent", "ring", "cedilla", "hungarumlaut", "ogonek", "caron", "Lslash", "lslash",
        "Scaron", "scaron", "Zcaron", "zcaron", "brokenbar", "Eth", "eth", "Yacute", "yacute", "Thorn", "thorn",
        "minus", "multiply", "onesuperior", "twosuperior", "threesuperior", "onehalf", "onequarter",
        "threequarters", "franc", "Gbreve", "gbreve", "Idotaccent", "Scedilla", "scedilla", "Cacute", "cacute",
        "Ccaron", "ccaron", "dcroat",
    ];
}
