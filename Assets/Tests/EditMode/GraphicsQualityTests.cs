using NUnit.Framework;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// What the settings screen's quality levels do to the sun's shadow (story 116): low and medium draw it
    /// lighter, high stays what the pipeline and the scene were made with.
    /// </summary>
    public sealed class GraphicsQualityTests
    {
        const int Low = 0;
        const int Medium = 1;
        const int High = 2;
        const int DesktopCascades = 4;
        const int PhoneCascades = 1;

        [TestCase(Low, 1)]
        [TestCase(Medium, 2)]
        [TestCase(High, DesktopCascades)]
        public void ShadowCascades_OnTheDesktopPipeline_GrowWithTheLevel(int level, int expected)
        {
            // Act
            int cascades = GraphicsQuality.ShadowCascadesFor(level, DesktopCascades);

            // Assert
            Assert.AreEqual(expected, cascades);
        }

        [TestCase(Low)]
        [TestCase(Medium)]
        [TestCase(High)]
        public void ShadowCascades_OnThePhonePipeline_NeverExceedTheOneItWasMadeWith(int level)
        {
            // Act
            int cascades = GraphicsQuality.ShadowCascadesFor(level, PhoneCascades);

            // Assert
            Assert.AreEqual(PhoneCascades, cascades);
        }

        [Test]
        public void ShadowCascades_ForALevelOutsideTheRange_AreThoseOfTheNearestLevel()
        {
            // Act
            int below = GraphicsQuality.ShadowCascadesFor(Low - 1, DesktopCascades);
            int above = GraphicsQuality.ShadowCascadesFor(GraphicsQuality.LevelCount, DesktopCascades);

            // Assert
            Assert.AreEqual(GraphicsQuality.ShadowCascadesFor(Low, DesktopCascades), below);
            Assert.AreEqual(GraphicsQuality.ShadowCascadesFor(High, DesktopCascades), above);
        }

        [Test]
        public void SunShadows_AtLow_TurnASoftEdgeHard()
        {
            // Act
            LightShadows shadows = GraphicsQuality.SunShadowsFor(Low, LightShadows.Soft);

            // Assert
            Assert.AreEqual(LightShadows.Hard, shadows);
        }

        [TestCase(Medium)]
        [TestCase(High)]
        public void SunShadows_AboveLow_KeepTheSoftEdge(int level)
        {
            // Act
            LightShadows shadows = GraphicsQuality.SunShadowsFor(level, LightShadows.Soft);

            // Assert
            Assert.AreEqual(LightShadows.Soft, shadows);
        }

        [TestCase(Low)]
        [TestCase(High)]
        public void SunShadows_OfASunWithoutShadows_StayOff(int level)
        {
            // Act
            LightShadows shadows = GraphicsQuality.SunShadowsFor(level, LightShadows.None);

            // Assert
            Assert.AreEqual(LightShadows.None, shadows);
        }
    }
}
