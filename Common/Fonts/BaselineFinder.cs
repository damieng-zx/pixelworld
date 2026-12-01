using System;
using System.Linq;

namespace PixelWorld.Fonts;

/// <summary>Works out where a font's baseline is from where its letters stop.</summary>
public static class BaselineFinder
{
    // Characters that sit on the baseline: capitals without a tail (J and Q often dip below it), digits
    // and lowercase letters without descenders.
    private const String SitOnBaseline = "ABCDEFGHIKLMNOPRSTUVWXYZ0123456789acemnorsuvwxz";

    /// <summary>
    /// How many pixel rows sit above the baseline: the row most of the letters and digits stop at, plus
    /// one. When there's a tie the lower row wins. A font with none of those characters drawn gets one
    /// row below the baseline, the usual Spectrum layout.
    /// </summary>
    public static Int32 Find(Font font)
    {
        var bottoms = SitOnBaseline
            .Select(c => font.Glyphs.TryGetValue(c, out var glyph) ? BottomRow(glyph) : null)
            .OfType<Int32>()
            .ToList();

        if (bottoms.Count == 0) return font.Height - 1;

        return bottoms
            .GroupBy(row => row)
            .OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Key)
            .First().Key + 1;
    }

    private static Int32? BottomRow(Glyph glyph)
    {
        for (var row = glyph.Height - 1; row >= 0; row--)
            if (!glyph.IsRowBlank(row))
                return row;
        return null;
    }
}
