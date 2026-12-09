using System;
using System.Collections.Generic;
using System.Numerics;
using MadiLib;
using MadiUtil;
using Xunit;

namespace Tests
{
    /// <summary>Walking across a mesh, and the Repeat window's grid that follows it.</summary>
    public class SurfaceWalk
    {
        private const float Step = 0.005f;

        // An open cylinder round Y, radius 1, from y = -1 to 1, as quads
        private static Surface Cylinder(int segments = 360)
        {
            var points = new List<Vector3>();
            var faces = new List<int[]>();
            for (int k = 0; k < segments; k++)
            {
                float angle = 2f * MathF.PI * k / segments;
                points.Add(new Vector3(MathF.Cos(angle), -1f, MathF.Sin(angle)));
                points.Add(new Vector3(MathF.Cos(angle), 1f, MathF.Sin(angle)));
            }
            for (int k = 0; k < segments; k++)
            {
                int next = (k + 1) % segments;
                faces.Add(new[] { 2 * k, 2 * k + 1, 2 * next + 1, 2 * next });
            }
            return Surface.FromPolygons(points, faces);
        }

        // A flat square in the XZ plane, side 'size', centred on the origin
        private static Surface Plate(float size)
        {
            float h = size / 2f;
            var points = new List<Vector3> { new(-h, 0f, -h), new(h, 0f, -h), new(h, 0f, h), new(-h, 0f, h) };
            return Surface.FromPolygons(points, new[] { new[] { 0, 1, 2, 3 } });
        }

        // A box's side (x = 1) and roof (y = 1), meeting at a right-angled edge
        private static Surface Corner()
        {
            var points = new List<Vector3>
            {
                new(1f, -1f, -1f), new(1f, 1f, -1f), new(1f, 1f, 1f), new(1f, -1f, 1f),
                new(-1f, 1f, -1f), new(-1f, 1f, 1f),
            };
            return Surface.FromPolygons(points, new[] { new[] { 0, 1, 2, 3 }, new[] { 1, 4, 5, 2 } });
        }

        [Fact]
        public void WalkRoundACylinderKeepsToItAndMeasuresAlongIt()
        {
            Surface cylinder = Cylinder();
            SurfaceFrame start = cylinder.Anchor(new Vector3(1.1f, 0f, 0f), Vector3.UnitZ)!.Value;
            // Normal faces the anchor, outward
            // Within a facet's turn of X: the anchor sits on an edge between two of the 360 faces
            Assert.True(Vector3.Distance(start.Normal, Vector3.UnitX) < 0.01f, $"normal {start.Normal}");
            // A quarter turn round: arc length π/2
            SurfaceFrame end = cylinder.Walk(start, MathF.PI / 2f, Step)!.Value;
            Assert.True(Vector3.Distance(end.Point, new Vector3(0f, 0f, 1f)) < 0.01f, $"ended at {end.Point}");
            Assert.True(Vector3.Distance(end.Normal, Vector3.UnitZ) < 0.02f, $"normal {end.Normal}");
        }

        [Fact]
        public void WalkStopsWhereThePlateEnds()
        {
            Surface plate = Plate(0.3f);
            SurfaceFrame start = plate.Anchor(new Vector3(0f, 0.01f, 0f), Vector3.UnitX)!.Value;
            Assert.NotNull(plate.Walk(start, 0.1f, Step));
            Assert.Null(plate.Walk(start, 0.3f, Step));
        }

        [Fact]
        public void WalkTurnsOverAFold()
        {
            Surface corner = Corner();
            // Up the side, 0.5 below the edge, then 0.5 over the roof
            SurfaceFrame start = corner.Anchor(new Vector3(1.1f, 0.5f, 0f), Vector3.UnitY)!.Value;
            SurfaceFrame end = corner.Walk(start, 1f, Step)!.Value;
            Assert.True(Vector3.Distance(end.Point, new Vector3(0.5f, 1f, 0f)) < 0.02f, $"ended at {end.Point}");
            Assert.True(Vector3.Distance(end.Normal, Vector3.UnitY) < 1e-3f, $"normal {end.Normal}");
        }

        [Fact]
        public void FlatPlateGridMatchesTheFlatGrid()
        {
            Surface plate = Plate(2f);
            List<(Quaternion Turn, Vector3 Shift)> placed = RepeatGrid.OnSurface(plate, new Vector3(0f, 0.05f, 0f),
                3, 0.1f, Vector3.UnitX, 2, 0.2f, Vector3.UnitZ, Step, out int missed);
            List<Vector3> flat = RepeatGrid.Offsets(3, 0.1f, Vector3.UnitX, 2, 0.2f, Vector3.UnitZ);
            Assert.Equal(0, missed);
            Assert.Equal(flat.Count, placed.Count);
            for (int k = 0; k < flat.Count; k++)
            {
                Assert.True(Vector3.Distance(placed[k].Shift, flat[k]) < 1e-3f, $"copy {k}: {placed[k].Shift} not {flat[k]}");
                Assert.True(MathF.Abs(Quaternion.Dot(placed[k].Turn, Quaternion.Identity)) > 0.9999f);
            }
        }

        [Fact]
        public void RowRoundACylinderKeepsHeightAndTurnsEachCopy()
        {
            Surface cylinder = Cylinder();
            // A tile 0.05 proud of the wall at angle 0, facing out along X
            var tile = new Vector3(1.05f, 0f, 0f);
            List<(Quaternion Turn, Vector3 Shift)> placed = RepeatGrid.OnSurface(cylinder, tile,
                4, MathF.PI / 2f, Vector3.UnitZ, 1, 0.1f, Vector3.UnitY, Step, out int missed);
            Assert.Equal(0, missed);
            Assert.Equal(3, placed.Count);
            // The second tile, a quarter turn round
            Vector3 moved = Vector3.Transform(tile, placed[0].Turn) + placed[0].Shift;
            Assert.True(Vector3.Distance(moved, new Vector3(0f, 0f, 1.05f)) < 0.02f, $"at {moved}");
            Vector3 facing = Vector3.Transform(Vector3.UnitX, placed[0].Turn);
            Assert.True(Vector3.Distance(facing, Vector3.UnitZ) < 0.02f, $"facing {facing}");
        }

        [Fact]
        public void RowsUpACylinderStayStraight()
        {
            Surface cylinder = Cylinder();
            var tile = new Vector3(1.05f, -0.5f, 0f);
            List<(Quaternion Turn, Vector3 Shift)> placed = RepeatGrid.OnSurface(cylinder, tile,
                1, 0.1f, Vector3.UnitZ, 3, 0.25f, Vector3.UnitY, Step, out int missed);
            Assert.Equal(0, missed);
            Assert.Equal(2, placed.Count);
            Vector3 top = Vector3.Transform(tile, placed[1].Turn) + placed[1].Shift;
            Assert.True(Vector3.Distance(top, new Vector3(1.05f, 0f, 0f)) < 0.01f, $"at {top}");
        }

        [Fact]
        public void CopiesPastTheEdgeAreCountedAsMissed()
        {
            Surface plate = Plate(0.3f);
            RepeatGrid.OnSurface(plate, new Vector3(0f, 0.01f, 0f), 5, 0.1f, Vector3.UnitX, 1, 0.1f, Vector3.UnitZ, Step, out int missed);
            // From the middle, 0.1 and 0.2 fit within 0.15 only once
            Assert.Equal(3, missed);
        }
    }
}
