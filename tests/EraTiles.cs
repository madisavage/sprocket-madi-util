using System;
using Rounds;
using Xunit;

namespace Tests
{
    /// <summary>What an ERA tile does to jets and rods, from its design.</summary>
    public class EraTiles
    {
        // kg/m² of a plate this many mm thick, square to the tile
        private static float Steel(float mm) => mm / 1000f * 7850f;
        private static float Explosive(float mm) => mm / 1000f * 1600f;
        private static float Degrees(float d) => d * MathF.PI / 180f;

        // Kontakt-1: thin steel either side of the explosive
        private static EraTile Kontakt1(float angle) => new EraTile(1, Steel(3f), 3f, Steel(3f), Explosive(10f), Degrees(angle));
        // Kontakt-5: the same explosive behind a thick front plate
        private static EraTile Kontakt5(float angle) => new EraTile(1, Steel(15f), 15f, Steel(3f), Explosive(10f), Degrees(angle));

        [Fact]
        public void Kontakt1AtSixtyDegreesTakesAboutHalfAJet()
        {
            float cut = EraModel.JetCut(Kontakt1(60f));
            Assert.InRange(cut, 0.45f, 0.65f);
        }

        [Fact]
        public void TheDesignersTileTakesAboutTwoThirdsOfAJetAndLittleOfARod()
        {
            // Add ERA tile's layers: 4 mm steel, 15 mm explosive, 4 mm steel
            var tile = new EraTile(1, Steel(4f), 4f, Steel(4f), Explosive(15f), Degrees(60f));
            Assert.InRange(EraModel.JetCut(tile), 0.6f, 0.75f);
            Assert.True(0.3f * EraModel.RodCut(tile, 1650f) < 0.07f);
        }

        [Fact]
        public void HeadOnTileBarelyTouchesAJet()
        {
            Assert.True(EraModel.JetCut(Kontakt1(0f)) < 0.02f);
        }

        [Fact]
        public void MoreExplosiveTakesMore()
        {
            EraTile light = Kontakt1(60f);
            EraTile heavy = light with { Charge = Explosive(20f) };
            Assert.True(EraModel.JetCut(heavy) > EraModel.JetCut(light));
        }

        [Fact]
        public void NoExplosiveDoesNothing()
        {
            EraTile empty = Kontakt1(60f) with { Charge = 0f };
            Assert.Equal(0f, EraModel.JetCut(empty));
            Assert.Equal(0f, EraModel.RodCut(empty, 1650f));
        }

        [Fact]
        public void HeavyTileBitesARodAndLightOneBarely()
        {
            // The long rod's ERA share setting, default
            const float share = 0.3f;
            Assert.InRange(share * EraModel.RodCut(Kontakt5(60f), 1650f), 0.12f, 0.25f);
            Assert.True(share * EraModel.RodCut(Kontakt1(60f), 1650f) < 0.05f);
        }

        [Fact]
        public void FasterRodLosesLess()
        {
            Assert.True(EraModel.RodCut(Kontakt5(60f), 1800f) < EraModel.RodCut(Kontakt5(60f), 1500f));
        }

        [Fact]
        public void MissingBackPlateTakesLess()
        {
            // A flyer pressed on the hull counts as no back plate
            EraTile onHull = Kontakt1(60f) with { Back = 0f };
            Assert.True(EraModel.JetCut(onHull) < EraModel.JetCut(Kontakt1(60f)));
            Assert.True(EraModel.JetCut(onHull) > 0.2f);
        }

        [Theory]
        [InlineData(5, 6)]
        [InlineData(6, 5)]
        public void BackPlateIsFoundWhicheverTouchingFaceComesFirst(int first, int second)
        {
            // The explosive (5) and back plate (6) share a face; the hull (1) is further back
            var crossings = new (float, int)[] { (0.001f, first), (0.001f, second), (0.009f, 6), (0.05f, 1), (0.1f, 1) };
            (int Part, float Along)? behind = EraModel.PlateBehind(crossings, 5, 0.004f);
            Assert.NotNull(behind);
            Assert.Equal(6, behind.Value.Part);
            Assert.Equal(0.008f, behind.Value.Along, 5);
        }

        [Fact]
        public void PlateOutOfReachIsNoBackPlate()
        {
            var crossings = new (float, int)[] { (0.001f, 5), (0.05f, 1), (0.1f, 1) };
            Assert.Null(EraModel.PlateBehind(crossings, 5, 0.004f));
        }

        [Fact]
        public void GrazingShotStaysFinite()
        {
            float cut = EraModel.JetCut(Kontakt1(89.9f));
            Assert.True(float.IsFinite(cut));
            Assert.InRange(cut, 0f, 1f);
        }
    }
}
