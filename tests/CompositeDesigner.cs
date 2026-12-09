using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Composite;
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
