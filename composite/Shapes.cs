using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using MadiLib;

namespace Composite
{
    /// <summary>
    /// A built layer's plates, in mesh space (metres), before it becomes an
    /// add-on. VertexSource and FaceSource name the selected mesh's vertex or
    /// face each one was copied from, or -1 for new geometry, so a copied face
    /// keeps its thicken settings.
    /// </summary>
    internal sealed class Sheet
    {
        public readonly List<Vector3> Vertices = new();
        public readonly List<int> VertexSource = new();
        public readonly List<int[]> Faces = new();
        public readonly List<int> FaceSource = new();
        // Thickness of each face, in mm
        public readonly List<float> Thickness = new();

        public int AddVertex(Vector3 position, int source)
        {
            Vertices.Add(position);
            VertexSource.Add(source);
            return Vertices.Count - 1;
        }
    }

    /// <summary>
    /// The selected faces a stack is built behind, without game types.
    /// Directions are per metre of stack depth, pointing out of the faces
    /// (the side they face); <see cref="Sign"/> turns them inward.
    /// </summary>
    internal sealed class Selection
    {
        // Vertex index, its position, for every vertex of a selected face
        public Dictionary<int, Vector3> Positions = new();
        // Each selected face: its mesh index, vertex loop and normal
        public List<(int Index, int[] Vertices, Vector3 Normal)> Faces = new();
        // Vertex index, how it moves per metre of depth (shared by touching faces)
        public Dictionary<int, Vector3> VertexDirections = new();
        // Per selected face, how its own plates move per metre of depth
        public List<Vector3> FaceDirections = new();
        // -1 stacks behind the faces (inward), 1 in front
        public float Sign = -1f;
        // The fold line of chevron and blinds layers, in mesh space
        public Vector3 Fold = Vector3.UnitX;
    }

    /// <summary>Plate geometry for each kind of layer. Depths are in mm along the stack.</summary>
    internal static class Shapes
    {
        // Clipped pieces smaller than this (m²) are left out
        private const float MinArea = 1e-6f;

        /// <summary>
        /// The selected faces as a surface (in mesh space), and their centre on it: the normal on the faces' own
        /// side, heading along the fold line laid flat on them (or across it, if the fold line runs out of them).
        /// </summary>
        /// <exception cref="InvalidOperationException">There are no faces, or nothing can be laid on them.</exception>
        internal static (Surface Surface, SurfaceFrame Centre) TileFrame(Selection selection)
        {
            if (selection.Faces.Count == 0)
                throw new InvalidOperationException("Select the faces to tile first.");
            var index = new Dictionary<int, int>();
            var points = new List<Vector3>();
            foreach ((int v, Vector3 p) in selection.Positions)
            {
                index[v] = points.Count;
                points.Add(p);
            }
            var polygons = new List<int[]>();
            Vector3 middle = Vector3.Zero;
            Vector3 facing = Vector3.Zero;
            foreach ((int _, int[] vertices, Vector3 normal) in selection.Faces)
            {
                polygons.Add(vertices.Select(v => index[v]).ToArray());
                Vector3 centre = Vector3.Zero;
                foreach (int v in vertices)
                    centre += selection.Positions[v];
                middle += centre / vertices.Length;
                facing += normal;
            }
            middle /= selection.Faces.Count;
            Surface surface = Surface.FromPolygons(points, polygons);
            SurfaceFrame? on = surface.Anchor(middle, selection.Fold);
            if (on == null)
                on = surface.Anchor(middle, Vector3.Cross(selection.Fold, facing));
            if (on == null)
                throw new InvalidOperationException("Tiles can't be laid on these faces.");
            Vector3 n = on.Value.Normal;
            // The faces' own side, not whichever the surface found
            if (Vector3.Dot(n, facing) < 0f)
                n = -n;
            return (surface, new SurfaceFrame(on.Value.Point, n, on.Value.Forward));
        }

        /// <summary>
        /// Every place a whole tile of <paramref name="width"/> by <paramref name="height"/> mm fits on
        /// <paramref name="surface"/>, <paramref name="gap"/> mm apart: rows up and down from
        /// <paramref name="centre"/> along the surface, then tiles either way along each row. A tile fits when a
        /// walk from its middle to each corner stays on the surface. Each frame is a tile's middle, heading along its width.
        /// The one at the centre comes first, if it fits. A tile that would overlap one already placed is left out.
        /// With <paramref name="up"/>, each row stays at one height and every tile's width runs level, whatever the centre's
        /// heading: on a tapered turret the straightest line dips away instead. Neighbours then lean apart, <paramref name="gap"/>
        /// at the narrowest. On faces lying nearly flat, level says nothing, and <paramref name="up"/> is ignored.
        /// </summary>
        internal static List<SurfaceFrame> Fill(Surface surface, SurfaceFrame centre, float width, float height, float gap, float step, Vector3? up = null)
        {
            // Within about 11 degrees of flat
            if (up != null && MathF.Abs(Vector3.Dot(up.Value, centre.Normal)) > 0.98f)
                up = null;
            if (up != null)
                centre = Level(centre, up.Value);
            float across = (width + gap) / 1000f;
            float upward = (height + gap) / 1000f;
            float halfWidth = width / 2000f;
            float halfHeight = height / 2000f;
            var fits = new List<SurfaceFrame>();
            var upFrame = new SurfaceFrame(centre.Point, centre.Normal, Vector3.Cross(centre.Normal, centre.Forward));
            foreach ((SurfaceFrame start, SurfaceFrame row) in Line(upFrame, upward, at => surface.Walk(at, upward, step)))
            {
                // The row's heading turns as the walk up the rows did
                Vector3 heading = Vector3.Transform(centre.Forward, SurfaceFrame.Turn(start, row));
                var first = new SurfaceFrame(row.Point, row.Normal, heading);
                Func<SurfaceFrame, SurfaceFrame?> next = at => surface.Walk(at, across, step);
                if (up != null)
                {
                    first = Level(first, up.Value);
                    next = at => LevelNext(surface, at, up.Value, halfWidth, halfHeight, gap / 1000f, step);
                }
                foreach ((SurfaceFrame _, SurfaceFrame tile) in Line(first, across, next))
                {
                    // Heading along the width, whichever way the walk went
                    Vector3 forward = tile.Forward;
                    if (Vector3.Dot(forward, heading) < 0f)
                        forward = -forward;
                    var along = new SurfaceFrame(tile.Point, tile.Normal, forward);
                    // Rows draw together on a dome, and a row round a whole turret meets itself
                    bool free = !fits.Any(other => Overlap(other, along, halfWidth, halfHeight));
                    if (free && Fits(surface, along, halfWidth, halfHeight, step))
                        fits.Add(along);
                    // A runaway grid on a huge selection
                    if (fits.Count >= MaxTiles)
                        return fits;
                }
            }
            return fits;
        }

        // The most tiles one fill makes
        private const int MaxTiles = 2000;

        // Places about 'spacing' apart from 'start', each found from the last with 'step', both ways, start first; each with the frame its walk began from
        private static List<(SurfaceFrame Start, SurfaceFrame At)> Line(SurfaceFrame start, float spacing, Func<SurfaceFrame, SurfaceFrame?> step)
        {
            var line = new List<(SurfaceFrame Start, SurfaceFrame At)> { (start, start) };
            foreach (float way in new[] { 1f, -1f })
            {
                var from = new SurfaceFrame(start.Point, start.Normal, start.Forward * way);
                SurfaceFrame at = from;
                for (int k = 0; k < MaxTiles; k++)
                {
                    SurfaceFrame? next = step(at);
                    if (next == null)
                        break;
                    at = next.Value;
                    // Back where it started: all the way round a turret
                    if (k >= 2 && Vector3.Distance(at.Point, start.Point) < 0.75f * spacing)
                        break;
                    line.Add((from, at));
                }
            }
            return line;
        }

        // The frame with its heading level (square to 'up'), whichever way along is nearer the heading it had
        private static SurfaceFrame Level(SurfaceFrame at, Vector3 up)
        {
            Vector3 level = Vector3.Cross(up, at.Normal);
            if (Vector3.Dot(level, at.Forward) < 0f)
                level = -level;
            return new SurfaceFrame(at.Point, at.Normal, level);
        }

        // Walks along the surface at one height; null where it ends or lies flat
        private static SurfaceFrame? LevelWalk(Surface surface, SurfaceFrame start, Vector3 up, float distance, float step)
        {
            SurfaceFrame at = start;
            float walked = 0f;
            while (walked < distance - 1e-6f)
            {
                float length = Math.Min(step, distance - walked);
                SurfaceFrame? next = surface.Walk(at, length, length);
                if (next == null)
                    return null;
                walked += length;
                SurfaceFrame level = Level(next.Value, up);
                if (level.Forward == Vector3.Zero)
                    return null;
                // Stepping over a fold drops a little; put back up the face, or a row sinks as it goes round
                Vector3 climb = Surface.Along(up, level.Normal);
                float dropped = Vector3.Dot(start.Point - level.Point, up);
                at = new SurfaceFrame(level.Point + climb * (dropped / Vector3.Dot(climb, up)), level.Normal, level.Forward);
            }
            return at;
        }

        // The next tile along a level row: a width and a gap on, then further until the leaning sides are the gap apart at the narrowest
        private static SurfaceFrame? LevelNext(Surface surface, SurfaceFrame from, Vector3 up, float halfWidth, float halfHeight, float gap, float step)
        {
            const float Nudge = 0.001f;
            float across = 2f * halfWidth + gap;
            SurfaceFrame? at = LevelWalk(surface, from, up, across, step);
            for (float extra = 0f; at != null && extra < across; extra += Nudge)
            {
                if (!Overlap(from, at.Value, halfWidth + gap / 2f, halfHeight))
                    break;
                at = LevelWalk(surface, at.Value, up, Nudge, Nudge);
            }
            return at;
        }

        // Whether two tiles overlap, seen along either one's normal: no direction of their sides has a gap between them.
        // Tilted tiles can pass over each other as flat plates and still meet once they have thickness, so height is left out
        private static bool Overlap(SurfaceFrame a, SurfaceFrame b, float halfWidth, float halfHeight)
        {
            // Touching tiles (a gap of 0) are rounding apart
            const float Rounding = 0.0005f;
            // Opposite sides of a turret
            if (Vector3.Dot(a.Normal, b.Normal) < 0f)
                return false;
            Vector3 upA = Vector3.Cross(a.Normal, a.Forward);
            Vector3 upB = Vector3.Cross(b.Normal, b.Forward);
            Vector3 between = b.Point - a.Point;
            foreach (Vector3 axis in new[] { a.Forward, upA, b.Forward, upB })
            {
                float reach = halfWidth * (MathF.Abs(Vector3.Dot(a.Forward, axis)) + MathF.Abs(Vector3.Dot(b.Forward, axis)));
                reach += halfHeight * (MathF.Abs(Vector3.Dot(upA, axis)) + MathF.Abs(Vector3.Dot(upB, axis)));
                if (MathF.Abs(Vector3.Dot(between, axis)) > reach - Rounding)
                    return false;
            }
            return true;
        }

        // Whether each corner of a tile, walked to from its middle, is on the surface
        private static bool Fits(Surface surface, SurfaceFrame middle, float halfWidth, float halfHeight, float step)
        {
            foreach (float side in new[] { 1f, -1f })
            {
                SurfaceFrame? edge = surface.Walk(new SurfaceFrame(middle.Point, middle.Normal, middle.Forward * side), halfWidth, step);
                if (edge == null)
                    return false;
                Vector3 along = edge.Value.Forward * side;
                Vector3 up = Vector3.Cross(edge.Value.Normal, along);
                foreach (float end in new[] { 1f, -1f })
                {
                    if (surface.Walk(new SurfaceFrame(edge.Value.Point, edge.Value.Normal, up * end), halfHeight, step) == null)
                        return false;
                }
            }
            return true;
        }

        /// <summary>
        /// How far a chevron of two tiles <paramref name="height"/> mm high and <paramref name="depth"/> mm deep reaches along
        /// the surface above and below its ridge, in mm. Each leans its angle (degrees) back from the surface.
        /// </summary>
        internal static (float Above, float Below) ChevronReach(float height, float depth, float upper, float lower)
        {
            return (Reach(height, depth, upper), Reach(height, depth, lower));
        }

        // A leaning tile's run along the surface, and what its thickness adds at the back edge
        private static float Reach(float height, float depth, float angle)
        {
            float lean = angle * MathF.PI / 180f;
            return height * MathF.Cos(lean) + depth * MathF.Sin(lean);
        }

        /// <summary>
        /// Every place in <paramref name="places"/> turned into two tiles meeting at a ridge that points away from the
        /// surface, as on Soviet turret cheeks: one leaning back up from it by <paramref name="upper"/> degrees, one back
        /// down by <paramref name="lower"/>. The steeper one's back edge rests on the surface, and the pair is centred on
        /// its place. The upper and lower tile of a place come one after the other.
        /// </summary>
        internal static List<SurfaceFrame> Chevrons(List<SurfaceFrame> places, float height, float depth, float upper, float lower)
        {
            (float above, float below) = ChevronReach(height, depth, upper, lower);
            float steepest = MathF.Max(upper, lower) * MathF.PI / 180f;
            float ridgeHeight = height / 1000f * MathF.Sin(steepest);
            var tiles = new List<SurfaceFrame>();
            foreach (SurfaceFrame place in places)
            {
                Vector3 up = Vector3.Cross(place.Normal, place.Forward);
                Vector3 ridge = place.Point + place.Normal * ridgeHeight + up * ((below - above) / 2000f);
                tiles.Add(Leaning(place, ridge, up, height, upper));
                tiles.Add(Leaning(place, ridge, -up, height, lower));
            }
            return tiles;
        }

        // A tile running from 'ridge' back toward the surface, 'away' along it
        private static SurfaceFrame Leaning(SurfaceFrame place, Vector3 ridge, Vector3 away, float height, float angle)
        {
            float lean = angle * MathF.PI / 180f;
            Vector3 back = away * MathF.Cos(lean) - place.Normal * MathF.Sin(lean);
            Vector3 facing = place.Normal * MathF.Cos(lean) + away * MathF.Sin(lean);
            return new SurfaceFrame(ridge + back * (height / 2000f), facing, place.Forward);
        }

        /// <summary>
        /// One tile of <paramref name="width"/> by <paramref name="height"/> mm at <paramref name="at"/>, as a selection
        /// of its own: a flat rectangle, its width along the frame's heading. It stacks to <paramref name="selection"/>'s
        /// side, always square to the surface whatever the stacking axis (along an axis, a slope would slide each layer
        /// up or down past the last), and numbers its corners from <paramref name="firstVertex"/>.
        /// </summary>
        /// <exception cref="InvalidOperationException">The size isn't positive.</exception>
        internal static Selection TileAt(Selection selection, SurfaceFrame at, float width, float height, int firstVertex)
        {
            if (width <= 0f || height <= 0f)
                throw new InvalidOperationException("The tile needs a width and height above 0.");
            Vector3 across = at.Forward;
            Vector3 up = Vector3.Cross(at.Normal, across);
            Vector3 w = across * (width / 2000f);
            Vector3 h = up * (height / 2000f);

            var tile = new Selection { Sign = selection.Sign, Fold = selection.Fold };
            // Counter-clockwise seen from the normal, as the faces are wound
            Vector3[] corners = { at.Point - w - h, at.Point + w - h, at.Point + w + h, at.Point - w + h };
            int[] loop = new int[4];
            for (int c = 0; c < 4; c++)
            {
                loop[c] = firstVertex + c;
                tile.Positions[loop[c]] = corners[c];
                tile.VertexDirections[loop[c]] = at.Normal;
            }
            // No source face: a hull face's thicken modes could slant the plates
            tile.Faces.Add((-1, loop, at.Normal));
            tile.FaceDirections.Add(at.Normal);
            return tile;
        }

        /// <summary>
        /// A copy of the selected faces moved <paramref name="offset"/> mm,
        /// <paramref name="thickness"/> mm thick. Touching faces share their
        /// copied vertices, so the plate is one piece.
        /// </summary>
        /// <exception cref="InvalidOperationException">A copied face folds over or shrinks to nothing, as on tightly curved faces moved too deep.</exception>
        internal static Sheet Copy(Selection selection, float offset, float thickness)
        {
            var sheet = new Sheet();
            var made = new Dictionary<int, int>();
            foreach ((int index, int[] vertices, Vector3 _) in selection.Faces)
            {
                int[] loop = new int[vertices.Length];
                var original = new List<Vector3>();
                var copied = new List<Vector3>();
                for (int i = 0; i < vertices.Length; i++)
                {
                    int v = vertices[i];
                    if (!made.TryGetValue(v, out int copy))
                    {
                        Vector3 p = selection.Positions[v] + selection.VertexDirections[v] * selection.Sign * offset / 1000f;
                        copy = sheet.AddVertex(p, v);
                        made[v] = copy;
                    }
                    loop[i] = copy;
                    original.Add(selection.Positions[v]);
                    copied.Add(sheet.Vertices[copy]);
                }
                // The game can't build a face turned over or squashed flat, and breaks the whole vehicle's mesh
                Vector3 doubled = DoubledAreaNormal(copied);
                if (doubled.Length() / 2f < MinArea || Vector3.Dot(doubled, DoubledAreaNormal(original)) <= 0f)
                    throw new InvalidOperationException("The stack is too deep for these curved faces: a plate would fold over. Nothing was added; use a thinner stack or flatter faces.");
                sheet.Faces.Add(loop);
                sheet.FaceSource.Add(index);
                sheet.Thickness.Add(thickness);
            }
            return sheet;
        }

        /// <summary>
        /// Per face, two plates meeting at a ridge along the fold line through
        /// the face's middle. The ridge is <paramref name="apex"/> mm deep and
        /// the plates run out to <paramref name="edge"/> mm at the face's sides;
        /// their angle follows from the face's size.
        /// </summary>
        internal static Sheet Chevron(Selection selection, float apex, float edge, float thickness)
        {
            var sheet = new Sheet();
            for (int f = 0; f < selection.Faces.Count; f++)
            {
                (Vector3 centre, Vector3 across, List<Vector3> outline) = Frame(selection, f);
                float high = 0f;
                float low = 0f;
                foreach (Vector3 p in outline)
                {
                    float v = Vector3.Dot(p - centre, across);
                    high = MathF.Max(high, v);
                    low = MathF.Min(low, v);
                }
                // One plate on each side of the ridge
                if (high > 1e-4f)
                {
                    List<Vector3> half = Clip(outline, p => Vector3.Dot(p - centre, across));
                    AddPiece(sheet, selection, f, half, p => apex + Vector3.Dot(p - centre, across) / high * (edge - apex), thickness);
                }
                if (low < -1e-4f)
                {
                    List<Vector3> half = Clip(outline, p => -Vector3.Dot(p - centre, across));
                    AddPiece(sheet, selection, f, half, p => apex + Vector3.Dot(p - centre, across) / low * (edge - apex), thickness);
                }
            }
            return sheet;
        }

        /// <summary>
        /// Per face, a row of strips tilted <paramref name="angle"/>° from the
        /// face about the fold line, <paramref name="spacing"/> mm apart along
        /// the face, each running from <paramref name="near"/> to
        /// <paramref name="far"/> mm deep, clipped to the face's outline.
        /// </summary>
        internal static Sheet Blinds(Selection selection, float near, float far, float thickness, float angle, float spacing)
        {
            var sheet = new Sheet();
            // How far along the face one strip runs while it crosses the layer, in metres
            float run = MathF.Abs(far - near) / 1000f / MathF.Tan(angle * MathF.PI / 180f);
            float step = spacing / 1000f;
            for (int f = 0; f < selection.Faces.Count; f++)
            {
                (Vector3 centre, Vector3 across, List<Vector3> outline) = Frame(selection, f);
                float low = float.MaxValue;
                float high = float.MinValue;
                foreach (Vector3 p in outline)
                {
                    float v = Vector3.Dot(p - centre, across);
                    low = MathF.Min(low, v);
                    high = MathF.Max(high, v);
                }
                // Strips start one run before the face so its edge is covered too
                for (float start = low - run; start < high; start += step)
                {
                    float a = start;
                    List<Vector3> strip = Clip(outline, p => Vector3.Dot(p - centre, across) - a);
                    strip = Clip(strip, p => a + run - Vector3.Dot(p - centre, across));
                    AddPiece(sheet, selection, f, strip, p => near + (Vector3.Dot(p - centre, across) - a) / run * (far - near), thickness);
                }
            }
            return sheet;
        }

        /// <summary>
        /// Face <paramref name="f"/>'s middle, the direction across its fold
        /// line (in the face, square to the fold) and its outline.
        /// </summary>
        /// <exception cref="InvalidOperationException">The fold line runs square to the face.</exception>
        private static (Vector3 Centre, Vector3 Across, List<Vector3> Outline) Frame(Selection selection, int f)
        {
            (int _, int[] vertices, Vector3 normal) = selection.Faces[f];
            var outline = new List<Vector3>();
            Vector3 centre = Vector3.Zero;
            foreach (int v in vertices)
            {
                outline.Add(selection.Positions[v]);
                centre += selection.Positions[v];
            }
            centre /= vertices.Length;
            // The fold line laid into the face
            Vector3 fold = selection.Fold - Vector3.Dot(selection.Fold, normal) * normal;
            if (fold.LengthSquared() < 0.01f)
                throw new InvalidOperationException("The fold line points straight out of a selected face; pick another fold line.");
            Vector3 across = Vector3.Normalize(Vector3.Cross(normal, Vector3.Normalize(fold)));
            return (centre, across, outline);
        }

        /// <summary>
        /// Adds <paramref name="outline"/> (points on face <paramref name="f"/>)
        /// as a plate, each point moved to the depth <paramref name="depth"/> gives it.
        /// Pieces too small to matter are skipped. The game builds only triangles
        /// and quads, so a larger piece is split into a quad and triangles that share its corners.
        /// </summary>
        private static void AddPiece(Sheet sheet, Selection selection, int f, List<Vector3> outline, Func<Vector3, float> depth, float thickness)
        {
            if (outline.Count < 3)
                return;
            if (Area(outline) < MinArea)
                return;
            Vector3 direction = selection.FaceDirections[f] * selection.Sign;
            int[] corners = new int[outline.Count];
            for (int i = 0; i < outline.Count; i++)
                corners[i] = sheet.AddVertex(outline[i] + direction * depth(outline[i]) / 1000f, -1);
            foreach (int[] loop in Split(corners))
            {
                sheet.Faces.Add(loop);
                sheet.FaceSource.Add(-1);
                sheet.Thickness.Add(thickness);
            }
        }

        /// <summary>
        /// A convex loop as faces of at most four corners, fanned from its
        /// first corner: quads while two or more corners are left, then a triangle.
        /// A face of five or more corners loses one in the game's build and breaks the vehicle's mesh.
        /// </summary>
        internal static List<int[]> Split(int[] loop)
        {
            var faces = new List<int[]>();
            int i = 1;
            while (i + 2 < loop.Length)
            {
                faces.Add(new[] { loop[0], loop[i], loop[i + 1], loop[i + 2] });
                i += 2;
            }
            if (i + 1 < loop.Length)
                faces.Add(new[] { loop[0], loop[i], loop[i + 1] });
            return faces;
        }

        /// <summary>
        /// The part of <paramref name="polygon"/> where <paramref name="inside"/>
        /// is zero or more, in the same winding (Sutherland–Hodgman). Exact for
        /// convex faces, which the game's faces are in practice.
        /// </summary>
        internal static List<Vector3> Clip(List<Vector3> polygon, Func<Vector3, float> inside)
        {
            var result = new List<Vector3>();
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector3 a = polygon[i];
                Vector3 b = polygon[(i + 1) % polygon.Count];
                float da = inside(a);
                float db = inside(b);
                if (da >= 0f)
                    Add(result, a);
                // The edge crosses the line
                bool crosses = (da >= 0f && db < 0f) || (da < 0f && db >= 0f);
                if (crosses)
                    Add(result, a + (b - a) * (da / (da - db)));
            }
            // The last point may repeat the first
            if (result.Count > 1 && Vector3.DistanceSquared(result[0], result[result.Count - 1]) < 1e-12f)
                result.RemoveAt(result.Count - 1);
            return result;
        }

        // Skips a point on top of the one before, which a cut through a corner makes
        private static void Add(List<Vector3> points, Vector3 p)
        {
            if (points.Count > 0 && Vector3.DistanceSquared(points[points.Count - 1], p) < 1e-12f)
                return;
            points.Add(p);
        }

        /// <summary>Area of a flat polygon, in m².</summary>
        internal static float Area(List<Vector3> polygon)
        {
            return DoubledAreaNormal(polygon).Length() / 2f;
        }

        // Points along the polygon's normal (by its winding), twice its area long
        private static Vector3 DoubledAreaNormal(List<Vector3> polygon)
        {
            Vector3 sum = Vector3.Zero;
            for (int i = 0; i < polygon.Count; i++)
                sum += Vector3.Cross(polygon[i], polygon[(i + 1) % polygon.Count]);
            return sum;
        }
    }
}
