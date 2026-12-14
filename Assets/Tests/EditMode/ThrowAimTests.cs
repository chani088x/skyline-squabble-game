using NUnit.Framework;
using SkylineSquabble.Input;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 131: with a building or a tank in hand the aim passes the standing buildings to the ground behind
    /// them. It rests on an opponent's body only where the body is seen: one behind a building is passed with the
    /// building. What is thrown still stops at the first building in its way; that is the rules' (story 101).
    /// </summary>
    public sealed class ThrowAimTests
    {
        // Along the crosshair's line, in metres: a building's wall, a body before it and one behind it, the ground
        // behind them all, and a body further off than the ground.
        const float Wall = 10f;
        const float BodyBeforeTheWall = 8f;
        const float BodyBehindTheWall = 20f;
        const float Ground = 30f;
        const float BodyUnderTheGround = 40f;

        [Test]
        public void CrosshairOnABuilding_AimGoesOnToTheGround()
        {
            float rest = ThrowAim.RestDistance(ThrowAim.None, Wall, Ground);

            Assert.That(rest, Is.EqualTo(ThrowAim.None), "a standing building does not stop the aim of a held thing");
        }

        [Test]
        public void CrosshairOnABuildingWithNoGroundBehind_AimStillGoesOn()
        {
            float rest = ThrowAim.RestDistance(ThrowAim.None, Wall, ThrowAim.None);

            Assert.That(rest, Is.EqualTo(ThrowAim.None), "looking up at a wall, the aim is as far along the view as it goes");
        }

        [Test]
        public void BodyBehindABuilding_AimPassesItWithTheBuilding()
        {
            float rest = ThrowAim.RestDistance(BodyBehindTheWall, Wall, Ground);

            Assert.That(rest, Is.EqualTo(ThrowAim.None), "an opponent hidden behind a building is not found by the aim");
        }

        [Test]
        public void BodyBeforeABuilding_AimRestsOnTheBody()
        {
            float rest = ThrowAim.RestDistance(BodyBeforeTheWall, Wall, Ground);

            Assert.That(rest, Is.EqualTo(BodyBeforeTheWall));
        }

        [Test]
        public void BodyInTheOpen_AimRestsOnTheBody()
        {
            float rest = ThrowAim.RestDistance(BodyBehindTheWall, ThrowAim.None, Ground);

            Assert.That(rest, Is.EqualTo(BodyBehindTheWall));
        }

        [Test]
        public void GroundBeforeTheBody_AimIsTheGround()
        {
            float rest = ThrowAim.RestDistance(BodyUnderTheGround, ThrowAim.None, Ground);

            Assert.That(rest, Is.EqualTo(ThrowAim.None));
        }

        [Test]
        public void NothingOnTheLine_AimIsTheGround()
        {
            float rest = ThrowAim.RestDistance(ThrowAim.None, ThrowAim.None, Ground);

            Assert.That(rest, Is.EqualTo(ThrowAim.None));
        }
    }
}
