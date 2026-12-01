using PixelWorld.Fonts;

namespace PixelWorld.Tests;

public class GlyphTracerTests
{
    private static Glyph Parse(params String[] rows)
    {
        var data = new Boolean[rows[0].Length, rows.Length];
        for (var y = 0; y < rows.Length; y++)
        for (var x = 0; x < rows[y].Length; x++)
            data[x, y] = rows[y][x] == '#';
        return new Glyph(rows[0].Length, rows.Length, data);
    }

    [Fact]
    public void Trace_BlankGlyph_HasNoOutlines()
    {
        var glyph = Parse("........", "........", "........", "........", "........", "........", "........", "........");

        Assert.Empty(GlyphTracer.Trace(glyph));
    }

    [Fact]
    public void Trace_SinglePixel_IsClockwiseSquareFromTopLeft()
    {
        var glyph = Parse("..", ".#");

        var contour = Assert.Single(GlyphTracer.Trace(glyph));
        Assert.Equal([(1, 1), (2, 1), (2, 0), (1, 0)], contour);
    }

    [Fact]
    public void Trace_LetterWithHole_MatchesZxOriginsComputerA()
    {
        var glyph = Parse(
            "..#####.",
            "..#...#.",
            "..#...#.",
            ".######.",
            ".##...#.",
            ".##...#.",
            ".##...#.",
            "........");

        var contours = GlyphTracer.Trace(glyph);

        Assert.Equal(2, contours.Count);
        Assert.Equal([(2, 8), (7, 8), (7, 1), (6, 1), (6, 4), (3, 4), (3, 1), (1, 1), (1, 5), (2, 5)], contours[0]);
        Assert.Equal([(6, 7), (3, 7), (3, 5), (6, 5)], contours[1]); // Anticlockwise from the top right
    }

    [Fact]
    public void Trace_PixelsTouchingAtCorners_AreOneOutline()
    {
        var glyph = Parse(
            "###...#.",
            "###..#..",
            "###.#...",
            "...#....",
            "..#.###.",
            ".#..###.",
            "#...###.",
            "........");

        var contour = Assert.Single(GlyphTracer.Trace(glyph));

        // The outline passes through each corner where two pixels touch diagonally twice.
        Assert.Equal(36, contour.Length);
        Assert.Equal((0, 8), contour[0]);
        Assert.Equal(2, contour.Count(p => p == (4, 4)));
    }

    [Fact]
    public void Trace_HoleWithTwoTopEdges_StartsOnTheLeftmost()
    {
        var glyph = Parse(
            "###.###.",
            "#.#.#.#.",
            "#.###.#.",
            "#.....#.",
            "#.###.#.",
            "#.#.#.#.",
            "###.###.",
            "........");

        var contours = GlyphTracer.Trace(glyph);

        Assert.Equal(2, contours.Count);
        Assert.Equal((0, 8), contours[0][0]);
        Assert.Equal((2, 7), contours[1][0]);
        Assert.Equal((1, 7), contours[1][1]);
    }

    [Fact]
    public void Trace_SeparateShapes_AreOrderedTopToBottomThenLeftToRight()
    {
        var glyph = Parse(
            "#.#",
            "...",
            ".#.");

        var starts = GlyphTracer.Trace(glyph).Select(c => c[0]).ToList();

        Assert.Equal([(0, 3), (2, 3), (1, 1)], starts);
    }
}
