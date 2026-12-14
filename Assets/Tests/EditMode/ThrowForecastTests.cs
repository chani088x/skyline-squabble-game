using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 117: a client's own throw is out of the hand on the frame of the press and its recovery runs on this
    /// machine's clock; the host's states confirm it once the host has heard the press, or take it back.
    /// </summary>
    public sealed class ThrowForecastTests
    {
        const double Press = 10d;
        const float Recovery = 0.18f;
        const int Building = 3;
        const ushort PressInput = 5;
        const ushort BeforeThePress = 4;

        static MonsterSnapshot Host(MonsterAction action, int held)
        {
            return new MonsterSnapshot { Action = (byte)action, Held = (short)held, Grabbing = MonsterState.NoBuilding };
        }

        static ThrowForecast Thrown()
        {
            var thrown = new ThrowForecast();
            thrown.Begin(Press, Building, Recovery);
            thrown.MarkSent(PressInput);
            return thrown;
        }

        static ThrowForecast Confirmed()
        {
            ThrowForecast thrown = Thrown();
            MonsterSnapshot host = Host(MonsterAction.Recovering, MonsterState.NoBuilding);
            Assert.AreEqual(ThrowChange.None, thrown.Reconcile(in host, PressInput, Press + 0.13d));
            Assert.IsTrue(thrown.Confirmed);
            return thrown;
        }

        [Test]
        public void Begin_BuildingIsOutOfTheHand_AndTheMonsterRecoversOnThisClock()
        {
            // Arrange: the host's state is of before the press.
            ThrowForecast thrown = Thrown();
            MonsterSnapshot during = Host(MonsterAction.Free, Building);
            MonsterSnapshot after = Host(MonsterAction.Free, Building);

            // Act
            thrown.Apply(ref during, Press + 0.1d);
            thrown.Apply(ref after, Press + Recovery + 0.01d);

            // Assert
            Assert.AreEqual(MonsterState.NoBuilding, during.Held);
            Assert.AreEqual((byte)MonsterAction.Recovering, during.Action);
            Assert.AreEqual(MonsterState.NoBuilding, after.Held);
            Assert.AreEqual((byte)MonsterAction.Free, after.Action);
        }

        [Test]
        public void Apply_NothingThrown_LeavesTheHostsStateAsItIs()
        {
            // Arrange
            var thrown = new ThrowForecast();
            MonsterSnapshot mine = Host(MonsterAction.Free, Building);

            // Act
            thrown.Apply(ref mine, Press);

            // Assert
            Assert.AreEqual(Building, mine.Held);
            Assert.AreEqual((byte)MonsterAction.Free, mine.Action);
        }

        [Test]
        public void Reconcile_HostHasNotHeardThePress_AndStillHoldsIt_NothingChanges()
        {
            // Arrange
            ThrowForecast thrown = Thrown();
            MonsterSnapshot host = Host(MonsterAction.Free, Building);

            // Act
            ThrowChange change = thrown.Reconcile(in host, BeforeThePress, Press + 0.05d);

            // Assert
            Assert.AreEqual(ThrowChange.None, change);
            Assert.IsTrue(thrown.Active);
            Assert.IsFalse(thrown.Confirmed);
        }

        [Test]
        public void Reconcile_HostHasNotHeardThePress_AndIsStunned_RollsBack()
        {
            // Arrange: a hit landed on the host before the press reached it.
            ThrowForecast thrown = Thrown();
            MonsterSnapshot host = Host(MonsterAction.Stunned, MonsterState.NoBuilding);

            // Act
            ThrowChange change = thrown.Reconcile(in host, BeforeThePress, Press + 0.05d);

            // Assert
            Assert.AreEqual(ThrowChange.RolledBack, change);
            Assert.IsFalse(thrown.Active);
            Assert.AreEqual(1, thrown.RollBacks);
        }

        [Test]
        public void Reconcile_HostHeardAndThrew_IsConfirmed_AndEndsOnceItsRecoveryIsOverToo()
        {
            // Arrange
            ThrowForecast thrown = Confirmed();
            MonsterSnapshot recovering = Host(MonsterAction.Recovering, MonsterState.NoBuilding);
            MonsterSnapshot shown = recovering;
            MonsterSnapshot free = Host(MonsterAction.Free, MonsterState.NoBuilding);

            // Act: over here, while the host's states still show the recovery a round trip late.
            ThrowChange stillLate = thrown.Reconcile(in recovering, 6, Press + Recovery + 0.05d);
            thrown.Apply(ref shown, Press + Recovery + 0.05d);
            ThrowChange over = thrown.Reconcile(in free, 7, Press + Recovery + 0.15d);

            // Assert
            Assert.AreEqual(ThrowChange.None, stillLate);
            Assert.AreEqual((byte)MonsterAction.Free, shown.Action, "free here on this machine's clock");
            Assert.AreEqual(ThrowChange.Ended, over);
            Assert.IsFalse(thrown.Active);
            Assert.AreEqual(0, thrown.RollBacks);
        }

        [Test]
        public void Reconcile_HostFreeBeforeItIsOverHere_WaitsForThisClock()
        {
            // Arrange
            ThrowForecast thrown = Confirmed();
            MonsterSnapshot free = Host(MonsterAction.Free, MonsterState.NoBuilding);
            MonsterSnapshot shown = free;

            // Act: a state that shows the monster free before the recovery is over here.
            ThrowChange change = thrown.Reconcile(in free, 6, Press + 0.14d);
            thrown.Apply(ref shown, Press + 0.14d);

            // Assert
            Assert.AreEqual(ThrowChange.None, change);
            Assert.AreEqual((byte)MonsterAction.Recovering, shown.Action);
        }

        [Test]
        public void Reconcile_HostHeardAndStillHoldsIt_RollsBack()
        {
            // Arrange
            ThrowForecast thrown = Thrown();
            MonsterSnapshot host = Host(MonsterAction.Free, Building);

            // Act
            ThrowChange change = thrown.Reconcile(in host, PressInput, Press + 0.13d);

            // Assert
            Assert.AreEqual(ThrowChange.RolledBack, change);
            Assert.AreEqual(1, thrown.RollBacks);
        }

        [Test]
        public void Reconcile_HostHeardAndIsStunnedWithEmptyHands_RollsBack()
        {
            // Arrange: knocked from the hand in the step the press arrived in: no throw.
            ThrowForecast thrown = Thrown();
            MonsterSnapshot host = Host(MonsterAction.Stunned, MonsterState.NoBuilding);

            // Act
            ThrowChange change = thrown.Reconcile(in host, PressInput, Press + 0.13d);

            // Assert
            Assert.AreEqual(ThrowChange.RolledBack, change);
        }

        [Test]
        public void Reconcile_ConfirmedThenHit_EndsAtOnce_AndTheHostsActionStands()
        {
            // Arrange
            ThrowForecast thrown = Confirmed();
            MonsterSnapshot stunned = Host(MonsterAction.Stunned, MonsterState.NoBuilding);
            MonsterSnapshot shown = stunned;

            // Act
            thrown.Apply(ref shown, Press + 0.14d);
            ThrowChange change = thrown.Reconcile(in stunned, 6, Press + 0.14d);

            // Assert
            Assert.AreEqual((byte)MonsterAction.Stunned, shown.Action);
            Assert.AreEqual(ThrowChange.Ended, change);
        }

        [Test]
        public void Apply_Confirmed_WhatTheHostHasInHandStands()
        {
            // Arrange: thrown, and the host's state then shows another building in the hand.
            ThrowForecast thrown = Confirmed();
            MonsterSnapshot mine = Host(MonsterAction.Free, Building);

            // Act
            thrown.Apply(ref mine, Press + 0.3d);

            // Assert
            Assert.AreEqual(Building, mine.Held);
        }

        [Test]
        public void Advance_NoAnswerForASecond_RollsBack()
        {
            // Arrange
            ThrowForecast thrown = Thrown();

            // Act
            ThrowChange waiting = thrown.Advance(Press + ThrowForecast.UnansweredSeconds - 0.01d);
            ThrowChange givenUp = thrown.Advance(Press + ThrowForecast.UnansweredSeconds + 0.01d);

            // Assert
            Assert.AreEqual(ThrowChange.None, waiting);
            Assert.AreEqual(ThrowChange.RolledBack, givenUp);
            Assert.IsFalse(thrown.Active);
        }

        [Test]
        public void Advance_ConfirmedAndNeverSeenFree_EndsAfterTheWait()
        {
            // Arrange
            ThrowForecast thrown = Confirmed();

            // Act
            ThrowChange change = thrown.Advance(Press + Recovery + ThrowForecast.UnansweredSeconds + 0.01d);

            // Assert
            Assert.AreEqual(ThrowChange.Ended, change);
            Assert.AreEqual(0, thrown.RollBacks);
        }

        [Test]
        public void MarkSent_OnlyTheFirstInputAfterThePressIsThePress()
        {
            // Arrange
            ThrowForecast thrown = Thrown();
            MonsterSnapshot host = Host(MonsterAction.Recovering, MonsterState.NoBuilding);

            // Act
            thrown.MarkSent(6);
            thrown.Reconcile(in host, PressInput, Press + 0.13d);

            // Assert
            Assert.IsTrue(thrown.Confirmed);
        }
    }
}
