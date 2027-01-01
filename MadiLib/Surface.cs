using System;
using System.Collections.Generic;
using System.Numerics;

namespace MadiLib
{
    /// <summary>
    /// A place on a <see cref="Surface"/>: the point, the surface's normal
    /// there, and a direction along the surface (square to the normal).
    /// </summary>
    public readonly struct SurfaceFrame
    {
        /// <summary>The point on the surface.</summary>
        public readonly Vector3 Point;
        /// <summary>The surface's normal at <see cref="Point"/>, unit length.</summary>
        public readonly Vector3 Normal;
        /// <summary>A direction along the surface, unit length and square to <see cref="Normal"/>.</summary>
        public readonly Vector3 Forward;

        /// <summary>Makes a frame; <paramref name="forward"/> is laid flat on the surface.</summary>
        public SurfaceFrame(Vector3 point, Vector3 normal, Vector3 forward)
        {
            Point = point;
            Normal = normal;
            Forward = Surface.Along(forward, normal);
        }

        /// <summary>
        /// This frame's turn: the rotation taking X to <see cref="Forward"/>
        /// and Y to <see cref="Normal"/>.
        /// </summary>
        public Quaternion Rotation
        {
            get
            {
                Vector3 side = Vector3.Cross(Forward, Normal);
                // System.Numerics matrices map row vectors, so each row is where an axis goes
                var basis = new Matrix4x4(
                    Forward.X, Forward.Y, Forward.Z, 0f,
                    Normal.X, Normal.Y, Normal.Z, 0f,
                    side.X, side.Y, side.Z, 0f,
                    0f, 0f, 0f, 1f);
                return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(basis));
            }
        }

        /// <summary>The rotation that turns frame <paramref name="from"/> into frame <paramref name="to"/>.</summary>
        public static Quaternion Turn(SurfaceFrame from, SurfaceFrame to) =>
            Quaternion.Concatenate(Quaternion.Inverse(from.Rotation), to.Rotation);
    }

    /// <summary>
    /// A triangle mesh to walk across, for placing things that follow a
    /// curved hull: rows of armour tiles round a turret, a composite stack
    /// on a rounded plate. Pure math, no game types: build it from any
    /// mesh's points and triangles, in that mesh's own space.
    /// </summary>
    /// <example><code>
    /// var surface = new Surface(points, triangles);
    /// SurfaceFrame? start = surface.Anchor(tilePosition, Vector3.UnitX);
    /// // 120 mm along the surface, in 5 mm steps
    /// SurfaceFrame? next = surface.Walk(start.Value, 0.12f, 0.005f);
    /// </code></example>
    public sealed class Surface
    {
        private readonly Vector3[] a;
        private readonly Vector3[] b;
        private readonly Vector3[] c;
        private readonly Vector3[] normals;

        /// <summary>Makes a surface from triangles: every three entries of <paramref name="triangles"/> index <paramref name="points"/>.</summary>
        public Surface(IReadOnlyList<Vector3> points, IReadOnlyList<int> triangles)
        {
            var kept = new List<int>();
            for (int t = 0; t + 2 < triangles.Count; t += 3)
            {
                Vector3 normal = Vector3.Cross(points[triangles[t + 1]] - points[triangles[t]], points[triangles[t + 2]] - points[triangles[t]]);
                // Zero-area triangles have no normal to follow
                if (normal.LengthSquared() < 1e-14f)
                    continue;
                kept.Add(t);
            }
            a = new Vector3[kept.Count];
            b = new Vector3[kept.Count];
            c = new Vector3[kept.Count];
            normals = new Vector3[kept.Count];
            for (int i = 0; i < kept.Count; i++)
            {
                int t = kept[i];
                a[i] = points[triangles[t]];
                b[i] = points[triangles[t + 1]];
                c[i] = points[triangles[t + 2]];
                normals[i] = Vector3.Normalize(Vector3.Cross(b[i] - a[i], c[i] - a[i]));
            }
        }

        /// <summary>Makes a surface from polygons (each a list of indices into <paramref name="points"/>), split into fans of triangles.</summary>
        public static Surface FromPolygons(IReadOnlyList<Vector3> points, IEnumerable<int[]> polygons)
        {
            var triangles = new List<int>();
            foreach (int[] polygon in polygons)
            {
                for (int i = 1; i + 1 < polygon.Length; i++)
                {
                    triangles.Add(polygon[0]);
                    triangles.Add(polygon[i]);
                    triangles.Add(polygon[i + 1]);
                }
            }
            return new Surface(points, triangles);
        }

        /// <summary>Whether the surface has any triangles.</summary>
        public bool IsEmpty => a.Length == 0;

        /// <summary>
        /// The point of the surface nearest <paramref name="point"/>, with the
        /// normal turned toward <paramref name="point"/> (or, if it lies on the
        /// surface, as the triangle has it), and <paramref name="forward"/>
        /// laid flat on the surface there. Null for an empty surface, or when
        /// <paramref name="forward"/> runs along the normal.
        /// </summary>
        public SurfaceFrame? Anchor(Vector3 point, Vector3 forward)
        {
            if (!Nearest(point, out Vector3 at, out Vector3 normal))
                return null;
            Vector3 off = point - at;
            // A point above the surface: face it
            if (off.LengthSquared() > 1e-10f && Vector3.Dot(off, normal) < 0f)
                normal = -normal;
            if (Along(forward, normal) == Vector3.Zero)
                return null;
            return new SurfaceFrame(at, normal, forward);
        }

        /// <summary>
        /// Walks <paramref name="distance"/> along the surface from
        /// <paramref name="start"/>, heading its way, in steps of
        /// <paramref name="step"/>. Each step moves ahead, drops back onto the
        /// surface, and turns the heading as much as the surface turned under
        /// it, so the walk bends round curves and over folds without drifting sideways. Null where the surface ends (the walk
        /// stops making progress, or the nearest surface is far off the path).
        /// </summary>
        public SurfaceFrame? Walk(SurfaceFrame start, float distance, float step)
        {
            Vector3 point = start.Point;
            Vector3 normal = start.Normal;
            Vector3 forward = start.Forward;
            // Which way the walk's normals face, as a multiple of the mesh's own winding: consistent across a fold, where "nearest to the last normal" is a tie at 90 degrees
            if (!Nearest(point, out Vector3 _, out Vector3 wound))
                return null;
            float side = 1f;
            if (Vector3.Dot(wound, normal) < 0f)
                side = -1f;
            // How far past an edge still counts as on it: rounding only
            float slip = 0.01f * step;
            float walked = 0f;
            while (walked < distance - 1e-6f)
            {
                float h = Math.Min(step, distance - walked);
                // What's left is rounding: a step this small is lost in the snapping's own error
                if (h < 0.1f * step)
                    break;
                Vector3 target = point + forward * h;
                if (!Nearest(target, out Vector3 at, out Vector3 next))
                    return null;
                float length = Vector3.Distance(at, point);
                // Stuck at an edge: try over it, bending down the way an outside fold goes
                if (length < 0.25f * h || Beside(target, at, next) > slip)
                {
                    target = point + forward * h - normal * h;
                    if (!Nearest(target, out at, out next))
                        return null;
                    length = Vector3.Distance(at, point);
                }
                // Still stuck: an open edge, the surface ends here
                if (length < 0.25f * h)
                    return null;
                // Off the side of a slanted open edge: without this the walk slides along the edge
                if (Beside(target, at, next) > slip)
                    return null;
                next *= side;
                // The nearest surface is somewhere else entirely
                if (Vector3.Distance(at, target) > 2f * h)
                    return null;
                // Turn the heading as the surface turned: over a fold it tips onto the next face, on a flat face it stays put
                Vector3 heading = Along(Vector3.Transform(forward, FromTo(normal, next)), next);
                if (heading == Vector3.Zero)
                    return null;
                walked += length;
                point = at;
                normal = next;
                forward = heading;
            }
            return new SurfaceFrame(point, normal, forward);
        }

        /// <summary>
        /// <paramref name="direction"/> laid flat on a surface with normal
        /// <paramref name="normal"/>, unit length; zero if it runs along the normal.
        /// </summary>
        public static Vector3 Along(Vector3 direction, Vector3 normal)
        {
            Vector3 flat = direction - normal * Vector3.Dot(direction, normal);
            if (flat.LengthSquared() < 1e-10f)
                return Vector3.Zero;
            return Vector3.Normalize(flat);
        }

        // How far 'point' lies to the side of 'at', its nearest point on a triangle with this normal: 0 when straight above it, more past an edge
        private static float Beside(Vector3 point, Vector3 at, Vector3 normal)
        {
            Vector3 off = point - at;
            return (off - normal * Vector3.Dot(off, normal)).Length();
        }

        // The smallest rotation taking unit vector 'from' to unit vector 'to'; none if they're opposite
        private static Quaternion FromTo(Vector3 from, Vector3 to)
        {
            Vector3 axis = Vector3.Cross(from, to);
            float w = 1f + Vector3.Dot(from, to);
            if (w < 1e-6f)
                return Quaternion.Identity;
            return Quaternion.Normalize(new Quaternion(axis, w));
        }

        // Brute force over every triangle: meshes here are a few thousand triangles at most
        private bool Nearest(Vector3 point, out Vector3 at, out Vector3 normal)
        {
            at = Vector3.Zero;
            normal = Vector3.Zero;
            float best = float.MaxValue;
            for (int i = 0; i < a.Length; i++)
            {
                Vector3 candidate = OnTriangle(point, a[i], b[i], c[i], normals[i]);
                float distance = Vector3.DistanceSquared(point, candidate);
                if (distance < best)
                {
                    best = distance;
                    at = candidate;
                    normal = normals[i];
                }
            }
            return a.Length > 0;
        }

        // Closest point on a triangle (Ericson, Real-Time Collision Detection, 5.1.5)
        private static Vector3 OnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            Vector3 ab = b - a;
            Vector3 ac = c - a;
            Vector3 ap = p - a;
            float d1 = Vector3.Dot(ab, ap);
            float d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f)
                return a;

            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp);
            float d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3)
                return b;

            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f)
                return a + ab * (d1 / (d1 - d3));

            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp);
            float d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6)
                return c;

            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f)
                return a + ac * (d2 / (d2 - d6));

            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
                return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));

            // Over the inside: straight down onto the plane. Weighing the corners instead is millimetres off sideways on long thin triangles
            return p - normal * Vector3.Dot(ap, normal);
        }
    }
}
