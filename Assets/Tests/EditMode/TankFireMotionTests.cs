using NUnit.Framework;
using SkylineSquabble.Presentation;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 095 step 2: a firing tank's turret kicks back fast and slides home; its hull rocks up, settles past rest
    /// with a small bounce and comes to rest. Both are at rest before the shot and once their time is over.
    /// </summary>
    public sealed class TankFireMotionTests
    {
        const float Duration = 0.4f;
        const float Tolerance = 0.001f;

        [Test]
        public void Recoil_AtTheEndOfTheKick_IsFullyBack()
        {
            // Act
            float back = TankFireMotion.Recoil(Duration * TankFireMotion.KickShare, Duration);

            // Assert
            Assert.AreEqual(1f, back, Tolerance);
        }

        [Test]
        public void Recoil_KicksFasterThanItSlidesHome()
        {
            // Act: as far into the kick as into the slide home.
            float kicking = TankFireMotion.Recoil(Duration * TankFireMotion.KickShare * 0.5f, Duration);
            float sliding = TankFireMotion.Recoil(Duration * (TankFireMotion.KickShare + 0.5f * TankFireMotion.KickShare), Duration);

            // Assert
            Assert.AreEqual(0.5f, kicking, Tolerance, "halfway back halfway through the kick");
            Assert.Greater(sliding, 0.9f, "the same time later, still nearly fully back");
        }

        [Test]
        public void Recoil_BeforeAndAfter_IsAtRest()
        {
            // Assert
            Assert.AreEqual(0f, TankFireMotion.Recoil(0f, Duration));
            Assert.AreEqual(0f, TankFireMotion.Recoil(Duration, Duration));
            Assert.AreEqual(0f, TankFireMotion.Recoil(Duration + 1f, Duration));
        }

        [Test]
        public void Rock_RisesToItsHeightAQuarterOfTheWayIn()
        {
            // Act
            float early = TankFireMotion.Rock(Duration * 0.1f, Duration);
            float height = TankFireMotion.Rock(Duration * 0.273f, Duration);

            // Assert
            Assert.AreEqual(1f, height, 0.01f);
            Assert.Greater(height, early);
        }

        [Test]
        public void Rock_SettlesPastRestThenRests()
        {
            // Act
            float bounce = TankFireMotion.Rock(Duration * 0.85f, Duration);
            float after = TankFireMotion.Rock(Duration, Duration);

            // Assert
            Assert.Less(bounce, 0f, "a small bounce the other way");
            Assert.Greater(bounce, -0.5f, "smaller than the rock");
            Assert.AreEqual(0f, after);
        }
    }
}
