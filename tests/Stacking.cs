using System;
using System.Numerics;
using Composite;
using Xunit;

namespace Tests
{
    /// <summary>Composite's per-vertex stacking direction must never come out NaN.</summary>
    public class Stacking
    {
        [Fact]
        public void OppositeNormalsThrow()
        {
            Assert.Throws<InvalidOperationException>(() => FreeformEditGuiPatch.Direction(new[] { Vector3.UnitY, -Vector3.UnitY }, null));
        }

        [Fact]
        public void NanNormalIsSkipped()
        {
            var nan = new Vector3(float.NaN, 0f, 0f);
            Assert.Equal(Vector3.UnitY, FreeformEditGuiPatch.Direction(new[] { Vector3.UnitY, nan, Vector3.Zero }, null));
        }

        [Fact]
        public void FlatFaceGivesItsNormal()
        {
            Assert.Equal(Vector3.UnitZ, FreeformEditGuiPatch.Direction(new[] { Vector3.UnitZ, Vector3.UnitZ }, null));
        }

        private static Vector3 Tilted(float degrees, Vector3 toward)
        {
            float angle = degrees * MathF.PI / 180f;
            return Vector3.UnitZ * MathF.Cos(angle) + toward * MathF.Sin(angle);
        }

        // Every face's plate is 1 m from it at the shared corner
        private static void AssertAllAtDepth(params Vector3[] normals)
        {
            Vector3 direction = FreeformEditGuiPatch.Direction(normals, null);
            Assert.All(normals, n => Assert.Equal(1f, Vector3.Dot(direction, n), 2));
        }

        [Fact]
        public void SplitSideDoesntPullTheCorner()
        {
            // Two triangles of one side and one of the other
            AssertAllAtDepth(Vector3.UnitX, Vector3.UnitX, Vector3.UnitY);
        }

        [Fact]
        public void ThreeSidesMeetAtOneDepth()
        {
            // Glacis, side and roof, the side split in two
            AssertAllAtDepth(Tilted(60f, Vector3.UnitY), Vector3.UnitX, Vector3.UnitX, Vector3.UnitY);
        }

        [Fact]
        public void ShallowFoldStaysNearTheNormal()
        {
            Vector3[] normals = { Vector3.UnitZ, Tilted(2f, Vector3.UnitX), Tilted(2f, Vector3.UnitY), Tilted(1f, -Vector3.UnitX) };
            AssertAllAtDepth(normals);
            Assert.InRange(FreeformEditGuiPatch.Direction(normals, null).Length(), 0.99f, 1.01f);
        }

        [Fact]
        public void KnifeEdgeCornerIsCapped()
        {
            Vector3 direction = FreeformEditGuiPatch.Direction(new[] { Tilted(85f, Vector3.UnitX), Tilted(85f, -Vector3.UnitX) }, null);
            Assert.True(direction.Length() <= 4.001f);
        }

        [Fact]
        public void AxisPointsTowardFaces()
        {
            Assert.Equal(-Vector3.UnitX * 2f, FreeformEditGuiPatch.Direction(new[] { -Vector3.UnitX }, Vector3.UnitX, 0.5f));
        }
    }
}
