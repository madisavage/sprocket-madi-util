using System;
using System.Collections.Generic;
using System.Numerics;

namespace Composite
{
    /// <summary>
    /// The designer's cross-section picture of the stack, as palette indices,
    /// without game types. The threat is on the left: inward the face is the
    /// left edge and the stack runs right; outward the face is the right edge.
    /// Across the picture runs the direction square to the fold line.
    /// </summary>
    internal static class Preview
    {
        // Pixel values that aren't a material's colour
        internal const int Background = -1;
        internal const int Face = -2;

        // Free space around the stack, in pixels
        private const int Margin = 6;

        /// <summary>
        /// A <paramref name="width"/> by <paramref name="height"/> picture of
        /// <paramref name="plan"/>, rows from the top; each pixel is
        /// <paramref name="colour"/>'s index for the material there, or
        /// <see cref="Background"/> or <see cref="Face"/>. The stack fills the
        /// width at one scale for both directions, so the slice shown is as
        /// wide as that scale makes the height: chevrons are drawn for a face
        /// that wide, and real faces of another size give other angles.
        /// </summary>
        internal static int[] Render(IReadOnlyList<PlacedLayer> plan, float total, bool inward, int width, int height, Func<string?, int> colour)
        {
            var pixels = new int[width * height];
            Array.Fill(pixels, Background);
            if (!(total > 0f))
                return pixels;
            // mm per pixel; the face line takes one pixel column
            float scale = total / (width - 2 * Margin - 1);
            float half = (height - 2 * Margin) * scale / 2f;

            var shapes = new List<(Vector2[] Corners, int Colour)>();
            foreach (PlacedLayer placed in plan)
            {
                int c = colour(placed.Layer.Material);
                foreach (Vector2[] corners in Pieces(placed, inward, half))
                    shapes.Add((corners, c));
            }

            for (int row = 0; row < height; row++)
            {
                // Across the fold, in mm; the picture's middle is 0
                float y = (height / 2f - row - 0.5f) * scale;
                if (MathF.Abs(y) > half)
                    continue;
                for (int column = 0; column < width; column++)
                {
                    // Depth from the face, in mm
                    float depth = (column - Margin - 1 + 0.5f) * scale;
                    if (!inward)
                        depth = total - (column - Margin + 0.5f) * scale;
                    int faceColumn = Margin;
                    if (!inward)
                        faceColumn = width - Margin - 1;
                    int index = row * width + column;
                    if (column == faceColumn)
                    {
                        pixels[index] = Face;
                        continue;
                    }
                    var point = new Vector2(depth, y);
                    foreach ((Vector2[] corners, int c) in shapes)
                    {
                        if (Inside(corners, point))
                            pixels[index] = c;
                    }
                }
            }
            return pixels;
        }

        /// <summary>
        /// The pieces of <paramref name="placed"/> in the cross-section, as
        /// convex outlines of (depth from the face, across the fold) in mm,
        /// for a face reaching <paramref name="half"/> mm either side of its middle.
        /// </summary>
        internal static List<Vector2[]> Pieces(PlacedLayer placed, bool inward, float half)
        {
            var pieces = new List<Vector2[]>();
            Layer layer = placed.Layer;
            float start = placed.Start;
            float end = start + layer.Depth;
            if (layer.Kind == LayerKind.Plate)
            {
                pieces.Add(new[] { new Vector2(start, -half), new Vector2(end, -half), new Vector2(end, half), new Vector2(start, half) });
                return pieces;
            }
            if (Layers.Problem(layer) != null)
                return pieces;
            (float near, float far) = Layers.Span(layer, start, inward);
            // Each tilted plate's surface, and the way it thickens: away from the face inward, back toward it outward
            float t = layer.PlateThickness;
            if (!inward)
                t = -t;
            if (layer.Kind == LayerKind.Chevron)
            {
                // The ridge faces the threat
                float apex = near;
                float edge = far;
                if (!inward)
                {
                    apex = far;
                    edge = near;
                }
                pieces.Add(Strip(new Vector2(apex, 0f), new Vector2(edge, half), t));
                pieces.Add(Strip(new Vector2(apex, 0f), new Vector2(edge, -half), t));
                return pieces;
            }
            float run = (far - near) / MathF.Tan(layer.Angle * MathF.PI / 180f);
            for (float a = -half - run; a < half; a += layer.Spacing)
                pieces.Add(Strip(new Vector2(near, a), new Vector2(far, a + run), t));
            return pieces;
        }

        /// <summary>
        /// A plate from one surface point to another, |<paramref name="t"/>| mm
        /// thick along its own normal, as the game thickens a face: deeper for
        /// t above 0, back toward the face below.
        /// </summary>
        internal static Vector2[] Strip(Vector2 from, Vector2 to, float t)
        {
            Vector2 along = Vector2.Normalize(to - from);
            var normal = new Vector2(along.Y, -along.X);
            // Point the normal the way the plate thickens in depth
            if (normal.X * t < 0f)
                normal = -normal;
            Vector2 thick = normal * MathF.Abs(t);
            return new[] { from, to, to + thick, from + thick };
        }

        /// <summary>Whether <paramref name="p"/> is inside the convex outline <paramref name="corners"/>, either winding.</summary>
        internal static bool Inside(Vector2[] corners, Vector2 p)
        {
            bool left = false;
            bool right = false;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 a = corners[i];
                Vector2 b = corners[(i + 1) % corners.Length];
                float cross = (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
                if (cross > 0f)
                    left = true;
                if (cross < 0f)
                    right = true;
            }
            return !(left && right);
        }
    }
}
