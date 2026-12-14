using NUnit.Framework;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// The client draws the host's world on the host's clock (phase 1 of the 2026-11-28 improvements:
    /// the "buffering" fix). States here arrive as a phone's power-saving Wi-Fi delivers them: held
    /// back, then let go in bunches.
    /// </summary>
    public sealed class SnapshotClockTests
    {
        const double SendInterval = 1d / 30d;
        const double Latency = 0.02;

        /// <summary>States sent evenly, held back so that they arrive four at a time.</summary>
        static SnapshotClock FedInBunches(int states, int bunch)
        {
            var clock = new SnapshotClock(SendInterval);
            for (int i = 0; i < states; i++)
            {
                double sent = i * SendInterval;
                int last = ((i / bunch) * bunch) + bunch - 1;
                double arrived = (last * SendInterval) + Latency;
                clock.Observe(sent, arrived);
            }

            return clock;
        }

        [Test]
        public void EvenArrivals_DrawTheLeastDelay()
        {
            SnapshotClock clock = FedInBunches(120, 1);

            Assert.AreEqual(0d, clock.Jitter, 0.001);
            Assert.AreEqual(SnapshotClock.MinimumDelay, clock.Delay, 0.001);
        }

        [Test]
        public void BunchedArrivals_DrawFarEnoughBehindToCoverTheGaps()
        {
            const int Bunch = 4;
            SnapshotClock clock = FedInBunches(240, Bunch);

            // A gap between bunches lasts four sends; the picture must stay behind it.
            double gap = Bunch * SendInterval;
            Assert.Greater(clock.Delay, gap * 0.75, "delay " + clock.Delay.ToString("F3"));
            Assert.LessOrEqual(clock.Delay, SnapshotClock.MaximumDelay);
        }

        [Test]
        public void BunchedArrivals_RenderTimeMovesSmoothlyWithTheLocalClock()
        {
            SnapshotClock clock = FedInBunches(240, 4);
            double before = clock.RenderTime(10d);
            double after = clock.RenderTime(10d + (1d / 60d));

            // The old way stamped states with their arrival: four of them at one instant.
            Assert.AreEqual(1d / 60d, after - before, 0.0001);
        }

        [Test]
        public void Offset_FollowsTheQuickestState()
        {
            var clock = new SnapshotClock(SendInterval);
            clock.Observe(1d, 101.10);
            clock.Observe(1.0333, 101.0533);

            Assert.AreEqual(1.0333 - 101.0533, clock.Offset, 0.0001);
        }

        [Test]
        public void Reset_ForgetsWhatWasLearned()
        {
            SnapshotClock clock = FedInBunches(60, 4);
            clock.Reset();

            Assert.IsFalse(clock.Started);
            Assert.AreEqual(0d, clock.Jitter);
        }

        [Test]
        public void Blend_BetweenTwoStates_IsTheShareOfTheWay()
        {
            Assert.AreEqual(0.5f, SnapshotClock.Blend(1d, 2d, 1.5d, 0d), 0.0001f);
        }

        [Test]
        public void Blend_PastTheNewer_StopsAtTheLimit()
        {
            float share = SnapshotClock.Blend(1d, 1.1d, 5d, 0.05d);

            Assert.AreEqual(1.5f, share, 0.0001f);
        }

        [Test]
        public void Extrapolate_CarriesThePositionOnTheWayItWasGoing()
        {
            var from = new MonsterSnapshot { Position = new Vector2(0f, 0f), Height = 2f };
            var to = new MonsterSnapshot { Position = new Vector2(1f, 0f), Height = 1f };

            MonsterSnapshot ahead = MonsterSnapshot.Extrapolate(in from, in to, 0.5f);

            Assert.AreEqual(1.5f, ahead.Position.x, 0.0001f);
            Assert.AreEqual(0.5f, ahead.Height, 0.0001f);
        }

        [Test]
        public void Extrapolate_NeverPutsAMonsterBelowTheGround()
        {
            var from = new MonsterSnapshot { Height = 1f };
            var to = new MonsterSnapshot { Height = 0.2f };

            MonsterSnapshot ahead = MonsterSnapshot.Extrapolate(in from, in to, 1f);

            Assert.AreEqual(0f, ahead.Height);
        }
    }
}
