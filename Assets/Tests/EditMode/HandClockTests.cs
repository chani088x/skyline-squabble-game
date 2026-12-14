using NUnit.Framework;
using SkylineSquabble.Presentation;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 117: the time ring of the weapon or tank in hand runs on every frame; the host's count, in tenths of a
    /// second, replaces it only when the two are further apart than that rounding.
    /// </summary>
    public sealed class HandClockTests
    {
        const float Frame = 1f / 60f;

        [Test]
        public void Take_FirstStateWithSomethingInHand_StartsAtTheHostsTime()
        {
            // Arrange
            var clock = new HandClock();

            // Act
            clock.Take(true, 2.3f);

            // Assert
            Assert.AreEqual(2.3f, clock.Seconds, 0.0001f);
            Assert.AreEqual(0, clock.Corrections);
        }

        [Test]
        public void Advance_SomethingInHand_RunsOnEveryFrame()
        {
            // Arrange
            var clock = new HandClock();
            clock.Take(true, 2f);

            // Act
            for (int frame = 0; frame < 6; frame++)
            {
                clock.Advance(Frame);
            }

            // Assert
            Assert.AreEqual(2.1f, clock.Seconds, 0.0001f);
        }

        [Test]
        public void Take_HostWithinItsRounding_IsLeftAlone()
        {
            // Arrange: four frames on from the host's 2.0.
            var clock = new HandClock();
            clock.Take(true, 2f);
            for (int frame = 0; frame < 4; frame++)
            {
                clock.Advance(Frame);
            }

            // Act: the host still says 2.0, then 2.1.
            clock.Take(true, 2f);
            float afterTheSame = clock.Seconds;
            clock.Take(true, 2.1f);

            // Assert
            Assert.AreEqual(2f + (4f * Frame), afterTheSame, 0.0001f);
            Assert.AreEqual(2f + (4f * Frame), clock.Seconds, 0.0001f);
            Assert.AreEqual(0, clock.Corrections);
        }

        [Test]
        public void Take_HostFurtherOffThanItsRounding_IsTaken()
        {
            // Arrange
            var clock = new HandClock();
            clock.Take(true, 7.3f);

            // Act: something new is in the hand: the host counts from nothing again.
            clock.Take(true, 0f);

            // Assert
            Assert.AreEqual(0f, clock.Seconds, 0.0001f);
            Assert.AreEqual(1, clock.Corrections);
        }

        [Test]
        public void Take_NothingInHand_IsZero_AndNoTimeRuns()
        {
            // Arrange
            var clock = new HandClock();
            clock.Take(true, 4f);

            // Act
            clock.Take(false, 0f);
            clock.Advance(Frame);

            // Assert
            Assert.AreEqual(0f, clock.Seconds, 0.0001f);
            Assert.AreEqual(0, clock.Corrections);
        }
    }
}
