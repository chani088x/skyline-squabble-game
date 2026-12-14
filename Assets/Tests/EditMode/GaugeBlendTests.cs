using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 117: the gauge of another monster's pull is drawn between the host's states, not as each state arrives.
    /// A pull the older state did not show fills from empty; one late state is carried on at the rate it was going.
    /// </summary>
    public sealed class GaugeBlendTests
    {
        const int Building = 3;
        const int OtherBuilding = 5;
        const float Half = 0.5f;

        static MonsterSnapshot Free()
        {
            return new MonsterSnapshot { Action = (byte)MonsterAction.Free, Grabbing = MonsterState.NoBuilding, Held = MonsterState.NoBuilding };
        }

        static MonsterSnapshot Pulling(int building, float gauge)
        {
            MonsterSnapshot state = Free();
            state.Action = (byte)MonsterAction.Grabbing;
            state.Grabbing = (short)building;
            state.GrabProgress = gauge;
            return state;
        }

        static MonsterSnapshot PullingTank(int tank, float gauge)
        {
            MonsterSnapshot state = Free();
            state.Action = (byte)MonsterAction.Grabbing;
            state.GrabTank = tank;
            state.GrabProgress = gauge;
            return state;
        }

        static MonsterSnapshot Eating(float gauge)
        {
            MonsterSnapshot state = Free();
            state.Action = (byte)MonsterAction.Eating;
            state.GrabProgress = gauge;
            return state;
        }

        [Test]
        public void Lerp_SamePullInBothStates_GaugeIsBetweenTheTwo()
        {
            // Arrange
            MonsterSnapshot from = Pulling(Building, 0.2f);
            MonsterSnapshot to = Pulling(Building, 0.4f);

            // Act
            float quarter = MonsterSnapshot.Lerp(in from, in to, 0.25f).GrabProgress;
            float half = MonsterSnapshot.Lerp(in from, in to, Half).GrabProgress;

            // Assert
            Assert.AreEqual(0.25f, quarter, 0.0001f);
            Assert.AreEqual(0.3f, half, 0.0001f);
        }

        [Test]
        public void Lerp_PullBegunBetweenTheStates_GaugeFillsFromEmpty()
        {
            // Arrange
            MonsterSnapshot from = Free();
            from.GrabProgress = 0.9f;
            MonsterSnapshot to = Pulling(Building, 0.3f);

            // Act
            float gauge = MonsterSnapshot.Lerp(in from, in to, Half).GrabProgress;

            // Assert
            Assert.AreEqual(0.15f, gauge, 0.0001f);
        }

        [Test]
        public void Lerp_AnotherBuildingInTheNewerState_GaugeFillsFromEmpty()
        {
            // Arrange
            MonsterSnapshot from = Pulling(Building, 0.1f);
            MonsterSnapshot to = Pulling(OtherBuilding, 0.3f);

            // Act
            float gauge = MonsterSnapshot.Lerp(in from, in to, Half).GrabProgress;

            // Assert
            Assert.AreEqual(0.15f, gauge, 0.0001f);
        }

        [Test]
        public void Lerp_GaugeLowerInTheNewerState_IsAPullBegunAgain_AndFillsFromEmpty()
        {
            // Arrange
            MonsterSnapshot from = Pulling(Building, 0.8f);
            MonsterSnapshot to = Pulling(Building, 0.1f);

            // Act
            float gauge = MonsterSnapshot.Lerp(in from, in to, Half).GrabProgress;

            // Assert
            Assert.AreEqual(0.05f, gauge, 0.0001f);
        }

        [Test]
        public void Lerp_NoPullInTheNewerState_GaugeIsTheNewerOne()
        {
            // Arrange
            MonsterSnapshot from = Pulling(Building, 0.9f);
            MonsterSnapshot to = Free();

            // Act
            float gauge = MonsterSnapshot.Lerp(in from, in to, Half).GrabProgress;

            // Assert
            Assert.AreEqual(0f, gauge, 0.0001f);
        }

        [Test]
        public void Lerp_TankPulledAndSnackEaten_GaugesAreBetweenTheTwoStates()
        {
            // Arrange
            MonsterSnapshot tankFrom = PullingTank(1, 0.2f);
            MonsterSnapshot tankTo = PullingTank(1, 0.6f);
            MonsterSnapshot otherTank = PullingTank(2, 0.6f);
            MonsterSnapshot eatFrom = Eating(0.5f);
            MonsterSnapshot eatTo = Eating(0.7f);

            // Act
            float tank = MonsterSnapshot.Lerp(in tankFrom, in tankTo, Half).GrabProgress;
            float another = MonsterSnapshot.Lerp(in tankFrom, in otherTank, Half).GrabProgress;
            float eating = MonsterSnapshot.Lerp(in eatFrom, in eatTo, Half).GrabProgress;
            float eatingAfterAPull = MonsterSnapshot.Lerp(in tankFrom, in eatTo, Half).GrabProgress;

            // Assert
            Assert.AreEqual(0.4f, tank, 0.0001f);
            Assert.AreEqual(0.3f, another, 0.0001f, "another tank is another pull");
            Assert.AreEqual(0.6f, eating, 0.0001f);
            Assert.AreEqual(0.35f, eatingAfterAPull, 0.0001f, "eating after a pull is another gauge");
        }

        [Test]
        public void Extrapolate_SamePull_GaugeGoesOnAtTheRateItHad_AndStopsAtFull()
        {
            // Arrange
            MonsterSnapshot from = Pulling(Building, 0.6f);
            MonsterSnapshot to = Pulling(Building, 0.8f);

            // Act
            float halfAStepOn = MonsterSnapshot.Extrapolate(in from, in to, Half).GrabProgress;
            float farOn = MonsterSnapshot.Extrapolate(in from, in to, 3f).GrabProgress;

            // Assert
            Assert.AreEqual(0.9f, halfAStepOn, 0.0001f);
            Assert.AreEqual(1f, farOn, 0.0001f);
        }

        [Test]
        public void Extrapolate_PullBegunInTheNewerState_GaugeWaitsWhereItIs()
        {
            // Arrange
            MonsterSnapshot from = Free();
            MonsterSnapshot to = Pulling(Building, 0.1f);
            MonsterSnapshot ended = Free();

            // Act
            float begun = MonsterSnapshot.Extrapolate(in from, in to, Half).GrabProgress;
            float over = MonsterSnapshot.Extrapolate(in to, in ended, Half).GrabProgress;

            // Assert
            Assert.AreEqual(0.1f, begun, 0.0001f);
            Assert.AreEqual(0f, over, 0.0001f);
        }

        [Test]
        public void Lerp_AnotherActionInTheNewerState_GaugeFillsFromEmpty()
        {
            // Arrange: a snack eaten straight after a pull, the newer state still naming the building.
            MonsterSnapshot from = Pulling(Building, 0.2f);
            MonsterSnapshot to = Eating(0.4f);
            to.Grabbing = (short)Building;

            // Act
            float half = MonsterSnapshot.Lerp(in from, in to, Half).GrabProgress;

            // Assert
            Assert.AreEqual(0.2f, half, 0.0001f);
        }
    }
}
