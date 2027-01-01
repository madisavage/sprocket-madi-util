using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Composite;
using MadiLib;
using Xunit;

namespace Tests
{
    /// <summary>The composite designer's layer plan, presets and plate shapes.</summary>
    public class CompositeDesigner
    {
        private static Layer Plate(string material, float mm) => new Layer { Kind = LayerKind.Plate, Material = material, Depth = mm };
        private static Layer Air(float mm) => new Layer { Kind = LayerKind.Air, Depth = mm };

        [Fact]
        public void ExampleStackMakesFourPlatesWithTheGap()
        {
            // 50 steel, 100 textolite, 25 steel, 50 air, 5 kevlar
            List<PlacedLayer> plan = Layers.Plan(new[] { Plate("steel", 50), Plate("textolite", 100), Plate("steel", 25), Air(50), Plate("kevlar", 5) });
            Assert.Equal(new[] { "steel", "textolite", "steel", "kevlar" }, plan.Select(p => p.Layer.Material));
            Assert.Equal(new[] { 0f, 50f, 150f, 225f }, plan.Select(p => p.Start));
        }

        [Fact]
        public void TouchingPlatesOfOneMaterialMerge()
        {
            var first = Plate("steel", 50);
            List<PlacedLayer> plan = Layers.Plan(new[] { first, Plate("steel", 30) });
            Assert.Single(plan);
            Assert.Equal(80f, plan[0].Layer.Depth);
            // The designer's own row is left as it was
            Assert.Equal(50f, first.Depth);
        }

        [Fact]
        public void AirKeepsPlatesApart()
        {
            Assert.Equal(2, Layers.Plan(new[] { Plate("steel", 50), Air(10), Plate("steel", 30) }).Count);
        }

        [Fact]
        public void ChevronsNeverMerge()
        {
            var chevron = new Layer { Kind = LayerKind.Chevron, Material = "steel", Depth = 100, PlateThickness = 10 };
            Assert.Equal(2, Layers.Plan(new[] { chevron, chevron.Clone() }).Count);
        }

        [Fact]
        public void TiltedPlatesMustFitTheirLayer()
        {
            Assert.NotNull(Layers.Problem(new Layer { Kind = LayerKind.Blinds, Depth = 10, PlateThickness = 10 }));
            Assert.NotNull(Layers.Problem(new Layer { Kind = LayerKind.Blinds, Depth = 100, PlateThickness = 5, Angle = 89 }));
            Assert.Null(Layers.Problem(new Layer { Kind = LayerKind.Blinds, Depth = 100, PlateThickness = 5, Angle = 60, Spacing = 40 }));
        }

        [Fact]
        public void BlindsLineOfSightMatchesVolume()
        {
            // 60°, 5 mm plates, 100 mm deep, 40 mm apart: plate volume per face area is t * slant / spacing
            var layer = new Layer { Kind = LayerKind.Blinds, Depth = 100, PlateThickness = 5, Angle = 60, Spacing = 40 };
            double slant = 95 / Math.Sin(Math.PI / 3);
            Assert.Equal(5 * slant / 40, Layers.BlindsLineOfSight(layer), 3);
        }

        [Fact]
        public void PresetsRoundTrip()
        {
            var presets = new Dictionary<string, List<Layer>>
            {
                ["Test"] = new List<Layer>
                {
                    Plate("steel", 50.5f),
                    Air(20),
                    new Layer { Kind = LayerKind.Blinds, Material = "kevlar", Depth = 100, PlateThickness = 5, Angle = 65, Spacing = 30 },
                },
            };
            var problems = new List<string>();
            Dictionary<string, List<Layer>> back = Layers.Load(Layers.Save(presets), _ => true, problems);
            Assert.Empty(problems);
            List<Layer> layers = back["Test"];
            Assert.Equal(3, layers.Count);
            Assert.Equal(50.5f, layers[0].Depth);
            Assert.Equal(LayerKind.Air, layers[1].Kind);
            Assert.Null(layers[1].Material);
            Assert.Equal(65f, layers[2].Angle);
            Assert.Equal(30f, layers[2].Spacing);
            Assert.Equal("kevlar", layers[2].Material);
        }

        [Fact]
        public void MissingMaterialLoadsUnset()
        {
            var problems = new List<string>();
            Dictionary<string, List<Layer>> back = Layers.Load("{\"A\": [{\"kind\": \"plate\", \"material\": \"gone\", \"mm\": 10}, {\"kind\": \"weird\"}]}", id => id != "gone", problems);
            Assert.Single(back["A"]);
            Assert.Null(back["A"][0].Material);
            Assert.Equal(2, problems.Count);
        }

        [Fact]
        public void BrokenPresetTextGivesNone()
        {
            var problems = new List<string>();
            Assert.Empty(Layers.Load("{not json", _ => true, problems));
            Assert.Single(problems);
        }

        // A 1 m square in the XY plane facing +Z, stacking inward (toward -Z), fold along X
        private static Selection Square()
        {
            var selection = new Selection();
            selection.Positions[0] = new Vector3(-0.5f, -0.5f, 0f);
            selection.Positions[1] = new Vector3(0.5f, -0.5f, 0f);
            selection.Positions[2] = new Vector3(0.5f, 0.5f, 0f);
            selection.Positions[3] = new Vector3(-0.5f, 0.5f, 0f);
            selection.Faces.Add((7, new[] { 0, 1, 2, 3 }, Vector3.UnitZ));
            for (int v = 0; v < 4; v++)
                selection.VertexDirections[v] = Vector3.UnitZ;
            selection.FaceDirections.Add(Vector3.UnitZ);
            selection.Sign = -1f;
            selection.Fold = Vector3.UnitX;
            return selection;
        }

        [Fact]
        public void TileFrameIsTheFacesMiddleAlongTheFoldLine()
        {
            (Surface _, SurfaceFrame centre) = Shapes.TileFrame(Square());
            Assert.True(Vector3.Distance(centre.Point, Vector3.Zero) < 1e-5f);
            Assert.True(Vector3.Distance(centre.Normal, Vector3.UnitZ) < 1e-5f);
            Assert.True(Vector3.Distance(centre.Forward, Vector3.UnitX) < 1e-5f);
        }

        [Fact]
        public void FillPutsWholeTilesOnTheFaces()
        {
            (Surface surface, SurfaceFrame centre) = Shapes.TileFrame(Square());
            // 200 x 100 mm, 10 mm apart on a 1 m square: 3 across (0, ±0.21), 9 up (0, ±0.11 ... ±0.44)
            List<SurfaceFrame> tiles = Shapes.Fill(surface, centre, 200f, 100f, 10f, 0.005f);
            Assert.Equal(27, tiles.Count);
            Assert.True(Vector3.Distance(tiles[0].Point, Vector3.Zero) < 1e-4f);
            Assert.All(tiles, t => Assert.True(MathF.Abs(t.Point.X) <= 0.4f && MathF.Abs(t.Point.Y) <= 0.45f, $"tile at {t.Point}"));
        }

        [Fact]
        public void TileTooBigForTheFacesFitsNowhere()
        {
            (Surface surface, SurfaceFrame centre) = Shapes.TileFrame(Square());
            Assert.Empty(Shapes.Fill(surface, centre, 1200f, 100f, 10f, 0.005f));
        }

        // Rings of quads facing out, round the Y axis: an open arc or a whole turret, radius and height per row
        private static Selection Rings(int around, float arc, params (float Radius, float Y)[] rows)
        {
            var selection = new Selection { Sign = 1f, Fold = Vector3.UnitX };
            for (int j = 0; j < rows.Length; j++)
            {
                for (int i = 0; i <= around; i++)
                {
                    float angle = ((float)i / around - 0.5f) * arc;
                    selection.Positions[j * (around + 1) + i] = new Vector3(rows[j].Radius * MathF.Sin(angle), rows[j].Y, rows[j].Radius * MathF.Cos(angle));
                }
            }
            for (int j = 0; j + 1 < rows.Length; j++)
            {
                for (int i = 0; i < around; i++)
                {
                    int k = j * (around + 1) + i;
                    int[] loop = { k, k + 1, k + around + 2, k + around + 1 };
                    Vector3 normal = Vector3.Normalize(Vector3.Cross(selection.Positions[loop[1]] - selection.Positions[loop[0]], selection.Positions[loop[3]] - selection.Positions[loop[0]]));
                    selection.Faces.Add((selection.Faces.Count, loop, normal));
                    selection.FaceDirections.Add(normal);
                }
            }
            return selection;
        }

        // Middles of neighbouring tiles are never nearer than a tile's height (less a little for the curve)
        private static void AssertApart(List<SurfaceFrame> tiles, float least)
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                for (int j = 0; j < i; j++)
                    Assert.True(Vector3.Distance(tiles[i].Point, tiles[j].Point) > least, $"tiles {j} and {i} are on each other");
            }
        }

        [Fact]
        public void TilesDontSlideAlongASlantedEdge()
        {
            // 2 m wide at the bottom, 1 m at the top
            Selection plate = Square();
            plate.Positions[0] = new Vector3(-1f, -0.5f, 0f);
            plate.Positions[1] = new Vector3(1f, -0.5f, 0f);
            (Surface surface, SurfaceFrame centre) = Shapes.TileFrame(plate);
            List<SurfaceFrame> tiles = Shapes.Fill(surface, centre, 250f, 130f, 10f, 0.005f);
            Assert.NotEmpty(tiles);
            AssertApart(tiles, 0.139f);
            Assert.All(tiles, t =>
            {
                float top = t.Point.Y + 0.065f;
                float edge = 1f - 0.5f * (top + 0.5f);
                Assert.True(MathF.Abs(t.Point.X) + 0.125f <= edge + 0.002f, $"tile over the edge at {t.Point}");
            });
        }

        [Fact]
        public void TilesGoOnceRoundAWholeTurret()
        {
            (Surface surface, SurfaceFrame centre) = Shapes.TileFrame(Rings(32, MathF.PI, (1f, 0f), (1f, 0.4f)));
            int half = Shapes.Fill(surface, centre, 250f, 130f, 10f, 0.005f).Count;
            Selection turret = Rings(32, 2f * MathF.PI, (1f, 0f), (1f, 0.4f));
            Surface whole = Surface.FromPolygons(turret.Positions.OrderBy(p => p.Key).Select(p => p.Value).ToList(), turret.Faces.Select(f => f.Vertices));
            List<SurfaceFrame> tiles = Shapes.Fill(whole, centre, 250f, 130f, 10f, 0.005f);
            Assert.InRange(tiles.Count, 2 * half - 4, 2 * half + 4);
            AssertApart(tiles, 0.135f);
        }

        [Fact]
        public void LevelRowsStayAtOneHeightOnATaperedTurret()
        {
            (Surface surface, SurfaceFrame centre) = Shapes.TileFrame(Rings(24, MathF.PI, (1.2f, 0f), (0.8f, 0.6f)));
            List<SurfaceFrame> dipping = Shapes.Fill(surface, centre, 250f, 130f, 10f, 0.005f);
            Assert.Contains(dipping, t => MathF.Abs(t.Forward.Y) > 0.2f);
            List<SurfaceFrame> level = Shapes.Fill(surface, centre, 250f, 130f, 10f, 0.005f, Vector3.UnitY);
            Assert.All(level, t => Assert.Equal(0f, t.Forward.Y, 4));
            // The centre tile's row: every tile in it at the same height, and a good number of them
            Assert.True(level.Count(t => MathF.Abs(t.Point.Y - level[0].Point.Y) < 0.001f) >= 9);
            AssertApart(level, 0.139f);
        }

        [Fact]
        public void LevelRowsChangeNothingOnAFlatPlate()
        {
            (Surface surface, SurfaceFrame centre) = Shapes.TileFrame(Square());
            List<SurfaceFrame> level = Shapes.Fill(surface, centre, 200f, 100f, 10f, 0.005f, Vector3.UnitY);
            Assert.Equal(27, level.Count);
            // Lying flat, level says nothing: the same as without
            Assert.Equal(27, Shapes.Fill(surface, centre, 200f, 100f, 10f, 0.005f, Vector3.UnitZ).Count);
        }

        [Fact]
        public void ChevronTilesMeetAtARidgeAndRestOnThePlate()
        {
            (Surface _, SurfaceFrame centre) = Shapes.TileFrame(Square());
            // 100 mm high, 20 mm deep, 60 degrees up and 30 down
            List<SurfaceFrame> pair = Shapes.Chevrons(new List<SurfaceFrame> { centre }, 100f, 20f, 60f, 30f);
            Assert.Equal(2, pair.Count);
            Vector3 upperRun = Vector3.Cross(pair[0].Normal, pair[0].Forward) * 0.05f;
            Vector3 lowerRun = Vector3.Cross(pair[1].Normal, pair[1].Forward) * 0.05f;
            // The upper tile's bottom edge is the lower one's top edge: the ridge
            Vector3 ridge = pair[0].Point - upperRun;
            Assert.True(Vector3.Distance(ridge, pair[1].Point + lowerRun) < 1e-5f);
            Assert.Equal(0.1f * MathF.Sin(MathF.PI / 3f), ridge.Z, 5);
            // The steeper tile's back edge is on the plate, the other's above it
            Assert.Equal(0f, (pair[0].Point + upperRun).Z, 5);
            Assert.True((pair[1].Point - lowerRun).Z > 0f);
            // One faces up and out, the other down and out
            Assert.True(pair[0].Normal.Y > 0.5f && pair[0].Normal.Z > 0f);
            Assert.True(pair[1].Normal.Y < -0.4f && pair[1].Normal.Z > 0f);
            // Centred on its place, thickness and all
            float top = (pair[0].Point + upperRun + pair[0].Normal * 0.02f).Y;
            float bottom = (pair[1].Point - lowerRun + pair[1].Normal * 0.02f).Y;
            Assert.Equal(0f, top + bottom, 5);
        }

        [Fact]
        public void TilesOnADomeStayApart()
        {
            var rows = new List<(float Radius, float Y)>();
            for (int j = 0; j <= 10; j++)
            {
                float up = (j / 10f - 0.5f) * 1.6f;
                rows.Add((MathF.Cos(up), MathF.Sin(up)));
            }
            (Surface surface, SurfaceFrame centre) = Shapes.TileFrame(Rings(20, 2.4f, rows.ToArray()));
            List<SurfaceFrame> tiles = Shapes.Fill(surface, centre, 250f, 130f, 10f, 0.005f);
            Assert.True(tiles.Count > 30);
            AssertApart(tiles, 0.12f);
        }

        [Fact]
        public void TileOnCurvedFacesKeepsItsFullDepth()
        {
            // Half a round turret: the faces' average direction is only 0.64 long
            Selection curved = Rings(16, MathF.PI, (1f, 0f), (1f, 0.4f));
            (Surface _, SurfaceFrame centre) = Shapes.TileFrame(curved);
            Selection tile = Shapes.TileAt(curved, centre, 200f, 100f, 1000);
            Sheet sheet = Shapes.Copy(tile, 100f, 20f);
            Assert.All(sheet.Vertices, p => Assert.Equal(0.1f, Vector3.Dot(p - centre.Point, centre.Normal), 4));
        }

        [Fact]
        public void TileLayersStaySquareWhenStackingAlongAnAxis()
        {
            // A 60 degree slope stacked along Y: the plate's own stack slides up the slope, a tile's doesn't
            Selection slope = Square();
            var normal = new Vector3(0f, 0.5f, MathF.Sqrt(0.75f));
            for (int v = 0; v < 4; v++)
            {
                Vector3 flat = slope.Positions[v];
                slope.Positions[v] = new Vector3(flat.X, flat.Y * normal.Z, -flat.Y * normal.Y);
            }
            slope.Faces[0] = (7, new[] { 0, 1, 2, 3 }, normal);
            slope.FaceDirections[0] = Vector3.UnitY * 2f;
            (Surface _, SurfaceFrame centre) = Shapes.TileFrame(slope);
            Selection tile = Shapes.TileAt(slope, centre, 200f, 100f, 1000);
            Sheet near = Shapes.Copy(tile, 2f, 4f);
            Sheet far = Shapes.Copy(tile, 21f, 4f);
            for (int v = 0; v < 4; v++)
            {
                Vector3 between = far.Vertices[v] - near.Vertices[v];
                Assert.Equal(0.019f, between.Length(), 5);
                Assert.Equal(0.019f, MathF.Abs(Vector3.Dot(between, normal)), 5);
            }
        }

        [Fact]
        public void TileAtIsARectangleStackingAsTheSelection()
        {
            (Surface _, SurfaceFrame centre) = Shapes.TileFrame(Square());
            Selection tile = Shapes.TileAt(Square(), centre, 200f, 100f, 1000);
            // No source face, so its plates thicken along their normal; new corner numbers
            Assert.Equal(-1, tile.Faces[0].Index);
            Assert.Equal(new[] { 1000, 1001, 1002, 1003 }, tile.Faces[0].Vertices);
            Assert.True(Vector3.Distance(tile.Positions[1000], new Vector3(-0.1f, -0.05f, 0f)) < 1e-5f);
            Assert.True(Vector3.Distance(tile.Positions[1002], new Vector3(0.1f, 0.05f, 0f)) < 1e-5f);
            Sheet sheet = Shapes.Copy(tile, 100f, 20f);
            Assert.All(sheet.Vertices, p => Assert.Equal(-0.1f, p.Z, 5));
        }

        [Fact]
        public void CopyMovesTheFaceInward()
        {
            Sheet sheet = Shapes.Copy(Square(), 100f, 20f);
            Assert.Single(sheet.Faces);
            Assert.Equal(7, sheet.FaceSource[0]);
            Assert.All(sheet.Vertices, p => Assert.Equal(-0.1f, p.Z, 5));
            Assert.Equal(20f, sheet.Thickness[0]);
        }

        [Fact]
        public void CopyTooDeepForACurveThrows()
        {
            // The sides lean together as on a tight cylinder: 1 m apart, crossing about 0.7 m in
            Selection selection = Square();
            selection.VertexDirections[0] = Vector3.Normalize(new Vector3(-1f, 0f, 1f));
            selection.VertexDirections[1] = Vector3.Normalize(new Vector3(1f, 0f, 1f));
            selection.VertexDirections[2] = Vector3.Normalize(new Vector3(1f, 0f, 1f));
            selection.VertexDirections[3] = Vector3.Normalize(new Vector3(-1f, 0f, 1f));
            Assert.Single(Shapes.Copy(selection, 100f, 20f).Faces);
            Assert.Throws<InvalidOperationException>(() => Shapes.Copy(selection, 1200f, 20f));
        }

        [Fact]
        public void ChevronRidgeIsNearAndEdgesFar()
        {
            Sheet sheet = Shapes.Chevron(Square(), 0f, 90f, 10f);
            Assert.Equal(2, sheet.Faces.Count);
            foreach (Vector3 p in sheet.Vertices)
            {
                // The ridge runs along X through the middle (y = 0) at the face; the sides reach 90 mm deep
                if (MathF.Abs(p.Y) < 1e-4f)
                    Assert.Equal(0f, p.Z, 4);
                else
                    Assert.Equal(-0.09f, p.Z, 4);
            }
        }

        [Fact]
        public void BlindsCoverTheFaceAtTheirAngle()
        {
            // 45°: each strip runs as far along the face as it goes deep
            Sheet sheet = Shapes.Blinds(Square(), 0f, 100f, 5f, 45f, 100f);
            Assert.True(sheet.Faces.Count >= 10);
            foreach (int[] loop in sheet.Faces)
            {
                List<Vector3> points = loop.Select(i => sheet.Vertices[i]).ToList();
                // Every point stays inside the square and the layer
                Assert.All(points, p => Assert.InRange(p.X, -0.5001f, 0.5001f));
                Assert.All(points, p => Assert.InRange(p.Y, -0.5001f, 0.5001f));
                Assert.All(points, p => Assert.InRange(p.Z, -0.1001f, 0.0001f));
                // Depth changes one for one with position across the fold
                Vector3 lowest = points.OrderBy(p => p.Y).First();
                Vector3 highest = points.OrderBy(p => p.Y).Last();
                if (highest.Y - lowest.Y > 1e-3f)
                    Assert.Equal(highest.Y - lowest.Y, MathF.Abs(highest.Z - lowest.Z), 3);
            }
        }

        [Theory]
        [InlineData(3, 1)]
        [InlineData(4, 1)]
        [InlineData(5, 2)]
        [InlineData(6, 2)]
        [InlineData(7, 3)]
        public void SplitMakesOnlyTrianglesAndQuads(int corners, int expected)
        {
            int[] loop = Enumerable.Range(10, corners).ToArray();
            List<int[]> faces = Shapes.Split(loop);
            Assert.Equal(expected, faces.Count);
            Assert.All(faces, f => Assert.InRange(f.Length, 3, 4));
            // Every corner is used, and the pieces' corners add up to the loop's plus the shared fan edges
            Assert.Equal(loop, faces.SelectMany(f => f).Distinct().OrderBy(v => v));
            Assert.Equal(corners + 2 * (expected - 1), faces.Sum(f => f.Length));
        }

        [Fact]
        public void BlindsAtAnAngleMakeNoFaceOverFourCorners()
        {
            // A fold at an angle to the square's edges cuts strips into five-cornered pieces
            Selection selection = Square();
            selection.Fold = Vector3.Normalize(new Vector3(1f, 0.3f, 0f));
            Sheet sheet = Shapes.Blinds(selection, 0f, 100f, 25f, 45f, 93f);
            Assert.NotEmpty(sheet.Faces);
            Assert.All(sheet.Faces, f => Assert.InRange(f.Length, 3, 4));
        }

        [Fact]
        public void FoldOutOfTheFaceThrows()
        {
            Selection selection = Square();
            selection.Fold = Vector3.UnitZ;
            Assert.Throws<InvalidOperationException>(() => Shapes.Blinds(selection, 0f, 100f, 5f, 45f, 40f));
        }

        [Fact]
        public void ClipKeepsTheInsideHalf()
        {
            var square = new List<Vector3> { new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0) };
            List<Vector3> half = Shapes.Clip(square, p => 0.5f - p.X);
            Assert.Equal(4, half.Count);
            Assert.Equal(0.5f, Shapes.Area(half), 5);
        }

        [Fact]
        public void PreviewDrawsPlatesAndGapsInOrder()
        {
            // 50 a, 50 air, 100 b across 400 px: the face at the left, then a, a gap, then b
            List<Layer> layers = new List<Layer> { Plate("a", 50), Air(50), Plate("b", 100) };
            int[] pixels = Preview.Render(Layers.Plan(layers), 200f, true, 400, 100, m => m == "a" ? 0 : 1);
            int middle = 50 * 400;
            Assert.Equal(Preview.Face, pixels[middle + 6]);
            Assert.Equal(0, pixels[middle + 50]);
            Assert.Equal(Preview.Background, pixels[middle + 150]);
            Assert.Equal(1, pixels[middle + 300]);
        }

        [Fact]
        public void OutwardPreviewPutsTheFaceOnTheRight()
        {
            List<Layer> layers = new List<Layer> { Plate("a", 50), Air(150) };
            int[] pixels = Preview.Render(Layers.Plan(layers), 200f, false, 400, 100, _ => 0);
            int middle = 50 * 400;
            Assert.Equal(Preview.Face, pixels[middle + 393]);
            Assert.Equal(0, pixels[middle + 380]);
            Assert.Equal(Preview.Background, pixels[middle + 50]);
        }

        [Fact]
        public void ChevronRidgeSitsOnTheThreatSide()
        {
            var chevron = new Layer { Kind = LayerKind.Chevron, Material = "a", Depth = 100, PlateThickness = 10 };
            List<Vector2> inward = Preview.Pieces(new PlacedLayer(chevron, 0f), true, 50f)[0].ToList();
            List<Vector2> outward = Preview.Pieces(new PlacedLayer(chevron, 0f), false, 50f)[0].ToList();
            // The ridge point (across = 0) is nearest the face inward, furthest outward
            Assert.Equal(0f, inward.Where(p => p.Y == 0f).Min(p => p.X));
            Assert.Equal(100f, outward.Where(p => p.Y == 0f).Max(p => p.X));
        }

        [Fact]
        public void PreviewStripIsThickSquareToItself()
        {
            // A plate tilted 60° from the face, 40 mm thick: its outline is 40 mm thick along its normal, not in depth
            float run = 100f / MathF.Tan(MathF.PI / 3f);
            Vector2[] strip = Preview.Strip(new Vector2(0f, 0f), new Vector2(100f, run), 40f);
            Vector2 along = Vector2.Normalize(strip[1] - strip[0]);
            Vector2 offset = strip[3] - strip[0];
            Assert.Equal(40f, offset.Length(), 3);
            Assert.Equal(0f, Vector2.Dot(along, offset), 3);
            // Inward it thickens deeper
            Assert.True(offset.X > 0f);
        }

        [Fact]
        public void BlindsGapIsSquareToThePlates()
        {
            // 40 mm apart along the face at 60°: surfaces 34.6 mm apart, so 40 mm plates overlap by 5.4 mm
            var layer = new Layer { Kind = LayerKind.Blinds, Depth = 500, PlateThickness = 40, Angle = 60, Spacing = 40 };
            Assert.Equal(40f * MathF.Sin(MathF.PI / 3f) - 40f, Layers.BlindsGap(layer), 3);
        }
    }
}
