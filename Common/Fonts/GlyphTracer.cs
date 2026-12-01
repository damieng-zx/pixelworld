using System;
using System.Collections.Generic;
using System.Linq;

namespace PixelWorld.Fonts;

/// <summary>
/// Traces the pixels of a glyph into square outlines, one corner per point.
/// </summary>
/// <remarks>
/// Points are on the pixel grid with y going up: x runs 0 to Width and y runs 0 (the bottom of the
/// glyph) to Height (its top). Outlines go clockwise with the ink on the right and holes go
/// anticlockwise, as TrueType expects. Pixels that touch only at a corner are joined into one outline
/// that passes through that corner twice, so a diagonal stroke stays a single shape. Each outline starts
/// at the left of its top edge (the right for a hole) and the outlines are ordered top to bottom then
/// left to right.
/// </remarks>
public static class GlyphTracer
{
    public static IReadOnlyList<(Int32 X, Int32 Y)[]> Trace(Glyph glyph)
    {
        var width = glyph.Width;
        var height = glyph.Height;

        Boolean Ink(Int32 x, Int32 row) => x >= 0 && x < width && row >= 0 && row < height && glyph.Data[x, row];

        // Every pixel edge between ink and no ink, directed so the ink is on its right.
        var outgoing = new Dictionary<(Int32 X, Int32 Y), List<(Int32 X, Int32 Y)>>();
        var edges = new List<((Int32 X, Int32 Y) From, (Int32 X, Int32 Y) To)>();

        for (var row = 0; row < height; row++)
        for (var x = 0; x < width; x++)
        {
            if (!Ink(x, row)) continue;
            var top = height - row;
            var bottom = top - 1;
            if (!Ink(x, row - 1)) AddEdge((x, top), (x + 1, top));
            if (!Ink(x + 1, row)) AddEdge((x + 1, top), (x + 1, bottom));
            if (!Ink(x, row + 1)) AddEdge((x + 1, bottom), (x, bottom));
            if (!Ink(x - 1, row)) AddEdge((x, bottom), (x, top));
        }

        var visited = new HashSet<((Int32 X, Int32 Y), (Int32 X, Int32 Y))>();
        var contours = new List<(Int32 X, Int32 Y)[]>();

        foreach (var start in edges)
        {
            if (visited.Contains(start)) continue;

            var points = new List<(Int32 X, Int32 Y)>();
            var edge = start;
            do
            {
                visited.Add(edge);
                points.Add(edge.From);
                edge = (edge.To, NextCorner(edge.From, edge.To));
            } while (edge != start);

            contours.Add(StartAtTop(RemoveStraightPoints(points)));
        }

        return contours.OrderByDescending(c => c[0].Y).ThenBy(c => c[0].X).ToList();

        void AddEdge((Int32 X, Int32 Y) from, (Int32 X, Int32 Y) to)
        {
            edges.Add((from, to));
            if (!outgoing.TryGetValue(from, out var ends))
                outgoing[from] = ends = [];
            ends.Add(to);
        }

        // Where two pixels meet only at a corner, two outlines pass through it and we have a choice of
        // edge to leave by. Turning left keeps going round the same pixel's diagonal neighbour, joining
        // pixels that touch at a corner into one outline.
        (Int32 X, Int32 Y) NextCorner((Int32 X, Int32 Y) from, (Int32 X, Int32 Y) at)
        {
            var ends = outgoing[at];
            if (ends.Count == 1) return ends[0];

            var (dx, dy) = (at.X - from.X, at.Y - from.Y);
            var left = (at.X - dy, at.Y + dx);
            return ends.Contains(left) ? left : ends[0];
        }
    }

    private static List<(Int32 X, Int32 Y)> RemoveStraightPoints(List<(Int32 X, Int32 Y)> points)
    {
        var corners = new List<(Int32 X, Int32 Y)>();
        for (var i = 0; i < points.Count; i++)
        {
            var previous = points[(i + points.Count - 1) % points.Count];
            var point = points[i];
            var next = points[(i + 1) % points.Count];
            var turns = Math.Sign(point.X - previous.X) != Math.Sign(next.X - point.X)
                        || Math.Sign(point.Y - previous.Y) != Math.Sign(next.Y - point.Y);
            if (turns) corners.Add(point);
        }

        return corners;
    }

    private static (Int32 X, Int32 Y)[] StartAtTop(List<(Int32 X, Int32 Y)> corners)
    {
        // Start on the leftmost edge along the top, at whichever end the outline leaves it by: the left
        // for an outer edge, which runs rightwards, and the right for a hole.
        var top = corners.Max(c => c.Y);
        var startIndex = Enumerable.Range(0, corners.Count)
            .Where(i => corners[i].Y == top && corners[(i + 1) % corners.Count].Y == top)
            .MinBy(i => Math.Min(corners[i].X, corners[(i + 1) % corners.Count].X));

        return corners.Skip(startIndex).Concat(corners.Take(startIndex)).ToArray();
    }
}
