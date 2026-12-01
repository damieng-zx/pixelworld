using System.Buffers.Binary;
using System.Text;
using PixelWorld.Fonts;
using PixelWorld.Formatters;
using PixelWorld.Machines;
using PixelWorld.Tools.Converters;

namespace PixelWorld.Tests;

public class TrueTypeFontFormatterTests
{
    private static Font LoadRomFont()
    {
        using var reader = new BinaryReader(new MemoryStream(Spectrum.RomFont.ToArray()));
        return ByteFontFormatter.Create(reader, "Sinclair", 0, Spectrum.UK);
    }

    private static Byte[] Write(Font font, TrueTypeFontInfo info)
    {
        using var stream = new MemoryStream();
        TrueTypeFontFormatter.Write(font, stream, info);
        return stream.ToArray();
    }

    private static Dictionary<String, ArraySegment<Byte>> ReadTables(Byte[] ttf)
    {
        var tables = new Dictionary<String, ArraySegment<Byte>>();
        var count = BinaryPrimitives.ReadUInt16BigEndian(ttf.AsSpan(4));
        for (var i = 0; i < count; i++)
        {
            var record = ttf.AsSpan(12 + i * 16);
            var tag = Encoding.ASCII.GetString(record[..4]);
            var offset = (Int32)BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            var length = (Int32)BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
            tables[tag] = new ArraySegment<Byte>(ttf, offset, length);
        }

        return tables;
    }

    private static Int16 I16(ArraySegment<Byte> table, Int32 offset) => BinaryPrimitives.ReadInt16BigEndian(table.AsSpan(offset));
    private static UInt16 U16(ArraySegment<Byte> table, Int32 offset) => BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(offset));

    private static Int32 LookUpGlyph(ArraySegment<Byte> cmap, Int32 code)
    {
        var subtable = cmap.Slice((Int32)BinaryPrimitives.ReadUInt32BigEndian(cmap.AsSpan(8)));
        var segCount = U16(subtable, 6) / 2;
        for (var i = 0; i < segCount; i++)
        {
            var end = U16(subtable, 14 + i * 2);
            var start = U16(subtable, 16 + segCount * 2 + i * 2);
            var delta = U16(subtable, 16 + segCount * 4 + i * 2);
            if (code >= start && code <= end)
                return (code + delta) & 0xFFFF;
        }

        return 0;
    }

    private static Dictionary<Int32, String> ReadNames(ArraySegment<Byte> name)
    {
        var names = new Dictionary<Int32, String>();
        var count = U16(name, 2);
        var storage = U16(name, 4);
        for (var i = 0; i < count; i++)
        {
            var record = 6 + i * 12;
            var length = U16(name, record + 8);
            var offset = U16(name, record + 10);
            names[U16(name, record + 6)] = Encoding.BigEndianUnicode.GetString(name.AsSpan(storage + offset, length));
        }

        return names;
    }

    [Fact]
    public void Write_ProducesValidChecksums()
    {
        var ttf = Write(LoadRomFont(), new TrueTypeFontInfo { FamilyName = "Sinclair" });
        var tables = ReadTables(ttf);

        Assert.Equal(0xB1B0AFBA, TrueTypeFontFormatter.Checksum(ttf));
        Assert.Equal(["OS/2", "cmap", "gasp", "glyf", "head", "hhea", "hmtx", "loca", "maxp", "name", "post"], tables.Keys);

        var count = BinaryPrimitives.ReadUInt16BigEndian(ttf.AsSpan(4));
        for (var i = 0; i < count; i++)
        {
            var record = ttf.AsSpan(12 + i * 16);
            var tag = Encoding.ASCII.GetString(record[..4]);
            if (tag == "head") continue; // Its checksum is taken before the adjustment is filled in
            Assert.Equal(BinaryPrimitives.ReadUInt32BigEndian(record[4..]), TrueTypeFontFormatter.Checksum(tables[tag].ToArray()));
        }
    }

    [Fact]
    public void Write_MapsSpectrumSymbolsToUnicode()
    {
        var tables = ReadTables(Write(LoadRomFont(), new TrueTypeFontInfo { FamilyName = "Sinclair" }));
        var cmap = tables["cmap"];

        Assert.NotEqual(0, LookUpGlyph(cmap, 'A'));
        Assert.NotEqual(0, LookUpGlyph(cmap, '£'));
        Assert.NotEqual(0, LookUpGlyph(cmap, '©'));
        Assert.Equal(0, LookUpGlyph(cmap, '`'));
        Assert.Equal(0, LookUpGlyph(cmap, 0x7F));
        Assert.Equal(LookUpGlyph(cmap, 'A') + 1, LookUpGlyph(cmap, 'B'));
    }

    [Fact]
    public void Write_UsesZxOriginsMetrics()
    {
        var tables = ReadTables(Write(LoadRomFont(), new TrueTypeFontInfo { FamilyName = "Sinclair" }));
        var head = tables["head"];
        var hhea = tables["hhea"];
        var os2 = tables["OS/2"];

        Assert.Equal(800, U16(head, 18)); // Units per em
        Assert.Equal(-100, I16(head, 38)); // yMin: the © fills the cell, one row below the baseline
        Assert.Equal(700, I16(head, 42)); // yMax
        Assert.Equal((700, 0, 100), (I16(hhea, 4), I16(hhea, 6), I16(hhea, 8)));
        Assert.Equal((700, 0, 100), (I16(os2, 68), I16(os2, 70), I16(os2, 72)));
        Assert.Equal((700, 100), (U16(os2, 74), U16(os2, 76))); // Windows ascent and descent follow the ink
        Assert.Equal(800, I16(os2, 2)); // Average width
    }

    [Fact]
    public void Write_BaselineMovesOutlines()
    {
        var tables = ReadTables(Write(LoadRomFont(), new TrueTypeFontInfo { FamilyName = "Sinclair", BaselineRow = 6 }));

        Assert.Equal(-200, I16(tables["head"], 38));
        Assert.Equal(600, I16(tables["head"], 42));
        Assert.Equal((600, 200), (U16(tables["OS/2"], 74), U16(tables["OS/2"], 76)));
    }

    [Fact]
    public void Write_WithoutBaseline_DetectsIt()
    {
        // The ROM letters stand on row 6, so the cell runs from one row below the baseline.
        var detected = ReadTables(Write(LoadRomFont(), new TrueTypeFontInfo { FamilyName = "Sinclair" }));
        var explicitRow = ReadTables(Write(LoadRomFont(), new TrueTypeFontInfo { FamilyName = "Sinclair", BaselineRow = 7 }));

        Assert.Equal(explicitRow["glyf"].ToArray(), detected["glyf"].ToArray());
    }

    [Fact]
    public void Write_NamesFontWithCredits()
    {
        var info = new TrueTypeFontInfo
        {
            FamilyName = "Computer",
            Author = "Damien Guard",
            AuthorUrl = "https://damieng.com",
            Company = "Envy Technologies",
            CompanyUrl = "https://envytech.com",
            License = "SIL Open Font License 1.1",
            VendorId = "ENVY",
            Version = 1.2m,
            Year = 2019,
        };
        var tables = ReadTables(Write(LoadRomFont(), info));
        var names = ReadNames(tables["name"]);

        Assert.Equal("Copyright 2019 Damien Guard.", names[0]);
        Assert.Equal("Computer", names[1]);
        Assert.Equal("Regular", names[2]);
        Assert.Equal("DamienGuard: Computer Regular: 2019", names[3]);
        Assert.Equal("Computer Regular", names[4]);
        Assert.Equal("Version 1.200", names[5]);
        Assert.Equal("Computer-Regular", names[6]);
        Assert.Equal("Envy Technologies", names[8]);
        Assert.Equal("Damien Guard", names[9]);
        Assert.Equal("https://envytech.com", names[11]);
        Assert.Equal("https://damieng.com", names[12]);
        Assert.Equal("SIL Open Font License 1.1", names[13]);
        Assert.False(names.ContainsKey(16));
        Assert.Equal("ENVY", Encoding.ASCII.GetString(tables["OS/2"].AsSpan(58, 4)));
        Assert.Equal(0x40, U16(tables["OS/2"], 62)); // Regular
    }

    [Fact]
    public void Write_BoldStyle_SetsWeightAndFlags()
    {
        var tables = ReadTables(Write(LoadRomFont(), new TrueTypeFontInfo { FamilyName = "Computer", StyleName = "bold" }));
        var names = ReadNames(tables["name"]);

        Assert.Equal("Bold", names[2]);
        Assert.Equal(700, U16(tables["OS/2"], 4));
        Assert.Equal(0x20, U16(tables["OS/2"], 62));
        Assert.Equal(1, U16(tables["head"], 44));
    }

    [Fact]
    public void Write_OtherStyle_UsesTypographicNames()
    {
        var tables = ReadTables(Write(LoadRomFont(), new TrueTypeFontInfo { FamilyName = "Nicety", StyleName = "SemiBold" }));
        var names = ReadNames(tables["name"]);

        Assert.Equal("Nicety SemiBold", names[1]);
        Assert.Equal("Regular", names[2]);
        Assert.Equal("Nicety", names[16]);
        Assert.Equal("SemiBold", names[17]);
        Assert.Equal(600, U16(tables["OS/2"], 4));
    }

    [Fact]
    public void Write_RejectsLongVendorId()
    {
        Assert.Throws<ArgumentException>(() => Write(LoadRomFont(), new TrueTypeFontInfo { FamilyName = "Sinclair", VendorId = "TOOLONG" }));
    }

    [Theory]
    [InlineData("Computer", "Computer", "Regular")]
    [InlineData("Altered Chrome Bold", "Altered Chrome", "Bold")]
    [InlineData("Envious Italic", "Envious", "Italic")]
    [InlineData("Area51 Serif Bold Italic", "Area51 Serif", "Bold Italic")]
    [InlineData("Altered Chrome SemiBold", "Altered Chrome SemiBold", "Regular")]
    [InlineData("Bold", "Bold", "Regular")]
    public void SplitStyle_TakesStyleFromFileName(String name, String family, String style)
    {
        Assert.Equal((family, style), ConvertToTrueType.SplitStyle(name));
    }
}
