using NUnit.Framework;
using SkylineSquabble.Presentation;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Defect D1 of the 2026-11-30 quality review (fixed in story 060): a street lamp's light dropped a tenth of
    /// its brightness in a frame when the lit distance shrank at once. Its dimming toward the edge now follows
    /// at a capped rate, so a bright light only ever fades.
    /// </summary>
    public sealed class StreetLampTests
    {
        const float Frame = 1f / 60f;

        [Test]
        public void FollowEdge_LitLightAndEdgeDropsAtOnce_FadesNoMoreThanItsRateInAFrame()
        {
            // Arrange: a lit light whose place falls from full to a quarter of the edge's brightness at once.
            const float Shown = 1f;
            const float Target = 0.25f;

            // Act
            float next = EnvironmentDirector.FollowEdge(Shown, Target, false, Frame);

            // Assert: 1.5 a second, so a fortieth in a frame.
            Assert.AreEqual(1f - (1.5f * Frame), next, 0.0001f);
        }

        [Test]
        public void FollowEdge_LitLight_ReachesTheTargetInTheEnd()
        {
            // Arrange
            float shown = 1f;

            // Act: a second of frames.
            for (int frame = 0; frame < 60; frame++)
            {
                shown = EnvironmentDirector.FollowEdge(shown, 0.25f, false, Frame);
            }

            // Assert
            Assert.AreEqual(0.25f, shown, 0.0001f);
        }

        [Test]
        public void FollowEdge_DarkLight_TakesTheTargetAtOnce()
        {
            // Arrange: a light moved to another lamp while dark, its old edge left behind.
            const float Shown = 0f;
            const float Target = 0.8f;

            // Act
            float next = EnvironmentDirector.FollowEdge(Shown, Target, true, Frame);

            // Assert
            Assert.AreEqual(Target, next);
        }
    }
}
