using PixelWorld.Fonts;
using PixelWorld.Formatters;
using PixelWorld.Machines;

namespace PixelWorld.Tests;

public class BaselineFinderTests
{
    private static Font LoadRomFont()
    {
        using var reader = new BinaryReader(new MemoryStream(Spectrum.RomFont.ToArray()));
        return ByteFontFormatter.Create(reader, "Sinclair", 0, Spectrum.UK);
    }

    private static Font Shift(Font source, Int32 rows)
    {
        var font = new Font(source.Name, source.Height);
        foreach (var (c, glyph) in source.Glyphs)
        {
            var data = new Boolean[glyph.Width, glyph.Height];
            for (var y = 0; y < glyph.Height; y++)
            for (var x = 0; x < glyph.Width; x++)
            {
                var from = y - rows;
                data[x, y] = from >= 0 && from < glyph.Height && glyph.Data[x, from];
            }

            font.Glyphs[c] = new Glyph(glyph.Width, glyph.Height, data);
        }

        return font;
    }

    [Fact]
    public void Find_RomFont_HasOneRowBelowBaseline()
    {
        // The ROM letters stop at row 6, leaving the last row for descenders.
        Assert.Equal(7, BaselineFinder.Find(LoadRomFont()));
    }

    [Fact]
    public void Find_LettersFillingTheCell_HaveNoRowsBelowBaseline()
    {
        Assert.Equal(8, BaselineFinder.Find(Shift(LoadRomFont(), 1)));
    }

    [Fact]
    public void Find_LettersHigherInTheCell_LeaveMoreRowsBelow()
    {
        Assert.Equal(6, BaselineFinder.Find(Shift(LoadRomFont(), -1)));
    }

    [Fact]
    public void Find_IgnoresDescenders()
    {
        // g j p q y and J Q are left out, so their tails don't pull the baseline down.
        var font = LoadRomFont();
        Assert.True(font.Glyphs['g'].GetRowByte(7) != 0);
        Assert.Equal(7, BaselineFinder.Find(font));
    }

    [Fact]
    public void Find_FontWithoutLetters_DefaultsToOneRowBelow()
    {
        var font = new Font("Symbols");
        font.Glyphs['!'] = LoadRomFont().Glyphs['!'];

        Assert.Equal(7, BaselineFinder.Find(font));
    }
}
