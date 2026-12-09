using System;
using System.Collections.Generic;
using System.Numerics;
using MadiUtil;
using Xunit;

namespace Tests
{
    /// <summary>Where the Repeat window puts each copy.</summary>
    public class RepeatGridTests
    {
        [Fact]
        public void GridSkipsTheOriginals()
        {
            List<Vector3> offsets = RepeatGrid.Offsets(4, 0.12f, Vector3.UnitX, 3, 0.2f, Vector3.UnitY);
            Assert.Equal(11, offsets.Count);
            Assert.DoesNotContain(Vector3.Zero, offsets);
            // The far corner
            Assert.Contains(offsets, o => Vector3.Distance(o, new Vector3(0.36f, 0.4f, 0f)) < 1e-5f);
        }

        [Fact]
        public void OneByOneAddsNothing()
        {
            Assert.Empty(RepeatGrid.Offsets(1, 0.1f, Vector3.UnitX, 1, 0.1f, Vector3.UnitY));
        }

        [Fact]
        public void PartAxisFollowsItsRotation()
        {
            // Turned 90 degrees about up: the part's right points back along -Z
            Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
            Vector3 right = RepeatGrid.PartAxis(0, turn);
            Assert.True(Vector3.Distance(right, -Vector3.UnitZ) < 1e-5f);
        }
    }
}
