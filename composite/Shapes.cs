using System;
using System.Collections.Generic;
using System.Numerics;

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
