using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    public sealed class MatchFlowTests : SimulationTestBase
    {
        [Test]
        public void TransitionTable_AllowsOnlyTheListedMoves()
        {
            Assert.IsTrue(MatchRules.CanTransition(MatchPhase.Waiting, MatchPhase.Countdown));
            Assert.IsTrue(MatchRules.CanTransition(MatchPhase.Countdown, MatchPhase.Fighting));
            Assert.IsTrue(MatchRules.CanTransition(MatchPhase.Fighting, MatchPhase.Finished));
            Assert.IsTrue(MatchRules.CanTransition(MatchPhase.Finished, MatchPhase.Countdown));

            Assert.IsFalse(MatchRules.CanTransition(MatchPhase.Waiting, MatchPhase.Fighting));
            Assert.IsFalse(MatchRules.CanTransition(MatchPhase.Fighting, MatchPhase.Countdown));
            Assert.IsFalse(MatchRules.CanTransition(MatchPhase.Finished, MatchPhase.Fighting));
            Assert.IsFalse(MatchRules.CanTransition(MatchPhase.Countdown, MatchPhase.Finished));
        }

        [Test]
        public void IllegalTransition_IsRefused()
        {
            Assert.IsFalse(Sim.BeginMatch(), "Must not restart a match that is still being fought");
            Assert.AreEqual(MatchPhase.Fighting, Sim.Phase);
        }

        [Test]
        public void Monsters_StartWithConfiguredHealth()
        {
            Assert.AreEqual(Config.MaxHealth, Sim.Monsters[0].Health);
            Assert.AreEqual(Config.MaxHealth, Sim.Monsters[1].Health);
        }

        [Test]
        public void Countdown_FreezesMovementAndActions()
        {
            var sim = new GameSimulation(Config);
            sim.BeginMatch();
            Vector2 start = sim.Monsters[0].Position;
            var input = new MonsterInput { Move = Vector2.right, Action = true, Dash = true, Aim = Vector2.zero };
            MonsterInput none = default;
            sim.Tick(Config.CountdownSeconds * 0.5f, in input, in none);
            Assert.AreEqual(MatchPhase.Countdown, sim.Phase);
            Assert.AreEqual(start, sim.Monsters[0].Position);
            Assert.IsFalse(sim.Monsters[0].IsDashing);

            sim.Tick(Config.CountdownSeconds * 0.6f, in none, in none);
            Assert.AreEqual(MatchPhase.Fighting, sim.Phase);
            Assert.AreEqual(Config.MatchSeconds, sim.PhaseTimer, 0.001f);
        }

        [Test]
        public void Hit_ReducesHealth_StunsAndDropsBuilding()
        {
            MonsterState thrower = Sim.Monsters[0];
            MonsterState victim = Sim.Monsters[1];
            GiveBuilding(thrower, BuildingSize.Small);
            BuildingState carried = GiveBuilding(victim, BuildingSize.Small);
            thrower.Position = new Vector2(-10f, 0f);
            victim.Position = new Vector2(0f, 0f);

            TickOnce(new MonsterInput { Action = true, Aim = victim.Position });
            RunSeconds(Sim.Throws[0].Duration);

            Assert.Less(victim.Health, Config.MaxHealth);
            Assert.AreEqual(MonsterAction.Stunned, victim.Action);
            Assert.AreEqual(MonsterState.NoBuilding, victim.HeldBuilding);
            Assert.AreEqual(BuildingPhase.Regrowing, carried.Phase);
            Assert.Greater(victim.Knockback.sqrMagnitude + victim.Position.sqrMagnitude, 0.01f);

            Vector2 stunnedAt = victim.Position;
            RunSeconds(Config.HitStunSeconds * 0.4f, default, new MonsterInput { Move = Vector2.up, Aim = Vector2.zero });
            Assert.AreEqual(MonsterAction.Stunned, victim.Action);
            Assert.AreEqual(stunnedAt.y, victim.Position.y, 1f, "A stunned monster must not walk");
        }

        [TestCase(0f, 50f, 1)]
        [TestCase(50f, 0f, 0)]
        public void ZeroHealth_EndsMatchAtOnce(float health0, float health1, int expectedWinner)
        {
            Sim.Monsters[0].Health = health0;
            Sim.Monsters[1].Health = health1;
            TickOnce();
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);
            Assert.AreEqual(expectedWinner, Sim.Winner);
        }

        [TestCase(80f, 40f, 0)]
        [TestCase(40f, 80f, 1)]
        [TestCase(60f, 60f, MatchRules.Draw)]
        public void TimeUp_HealthDecides(float health0, float health1, int expectedWinner)
        {
            Sim.Monsters[0].Health = health0;
            Sim.Monsters[1].Health = health1;
            RunSeconds(Config.MatchSeconds + Step);
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);
            Assert.AreEqual(expectedWinner, Sim.Winner);
        }

        [Test]
        public void Rematch_ResetsTheWholeWorld()
        {
            MonsterState thrower = Sim.Monsters[0];
            GiveBuilding(thrower, BuildingSize.Small);
            TickOnce(new MonsterInput { Action = true, Aim = thrower.Position + Vector2.up * 6f });
            Assert.AreEqual(1, Sim.Throws.Count);
            Sim.Monsters[1].Health = 0f;
            TickOnce();
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);

            Assert.IsTrue(Sim.BeginMatch());
            Assert.AreEqual(MatchPhase.Countdown, Sim.Phase);
            Assert.AreEqual(Config.CountdownSeconds, Sim.PhaseTimer, 0.001f);
            Assert.AreEqual(MatchRules.Undecided, Sim.Winner);
            Assert.AreEqual(0, Sim.Throws.Count);
            foreach (MonsterState monster in Sim.Monsters)
            {
                Assert.AreEqual(Config.MaxHealth, monster.Health);
                Assert.AreEqual(Config.SpawnOf(monster.Slot), monster.Position);
                Assert.AreEqual(MonsterState.NoBuilding, monster.HeldBuilding);
                Assert.AreEqual(MonsterAction.Free, monster.Action);
            }

            Assert.IsTrue(Sim.Buildings.All(b => b.Phase == BuildingPhase.Standing));
        }

        [Test]
        public void ScheduledNextRound_BeginsTheCountdownWhenTheWaitRunsOut()
        {
            // Arrange
            Sim.Monsters[1].Health = 0f;
            TickOnce();
            float wait = Config.NextRoundDelaySeconds;

            // Act
            bool scheduled = Sim.ScheduleNextRound(wait);
            RunSeconds(wait * 0.5f);
            MatchPhase halfway = Sim.Phase;
            float leftHalfway = Sim.PhaseTimer;
            RunSeconds((wait * 0.5f) + Step);

            // Assert
            Assert.IsTrue(scheduled);
            Assert.AreEqual(MatchPhase.Finished, halfway, "The result stays up while the wait runs");
            Assert.AreEqual(wait * 0.5f, leftHalfway, Step * 2f);
            Assert.AreEqual(MatchPhase.Countdown, Sim.Phase);
            Assert.AreEqual(MatchRules.Undecided, Sim.Winner);
            Assert.AreEqual(Config.MaxHealth, Sim.Monsters[1].Health);
        }

        [Test]
        public void FinishedRound_WithNothingScheduled_WaitsForARematch()
        {
            // Arrange
            Sim.Monsters[1].Health = 0f;
            TickOnce();

            // Act
            RunSeconds(Config.NextRoundDelaySeconds * 3f);

            // Assert
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);
            Assert.IsFalse(Sim.NextRoundScheduled);
        }

        [Test]
        public void CancelledNextRound_LeavesTheResultUp()
        {
            // Arrange
            Sim.Monsters[1].Health = 0f;
            TickOnce();
            Sim.ScheduleNextRound(Config.NextRoundDelaySeconds);

            // Act
            Sim.CancelNextRound();
            RunSeconds(Config.NextRoundDelaySeconds * 2f);

            // Assert
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);
            Assert.IsFalse(Sim.NextRoundScheduled);
        }

        [Test]
        public void ScheduleNextRound_DuringAFight_IsRefused()
        {
            // Arrange
            float clock = Sim.PhaseTimer;

            // Act
            bool scheduled = Sim.ScheduleNextRound(Config.NextRoundDelaySeconds);

            // Assert
            Assert.IsFalse(scheduled);
            Assert.AreEqual(MatchPhase.Fighting, Sim.Phase);
            Assert.AreEqual(clock, Sim.PhaseTimer);
        }

        [Test]
        public void HeldNextRound_WhenTheWaitRunsOut_IsDue_AndTheResultStaysUp()
        {
            // Arrange
            Sim.HoldsNextRound = true;
            Sim.Monsters[1].Health = 0f;
            TickOnce();
            float wait = Config.NextRoundDelaySeconds;
            Sim.ScheduleNextRound(wait);

            // Act
            RunSeconds(wait * 0.5f);
            bool dueHalfway = Sim.NextRoundDue;
            RunSeconds(wait * 2f);

            // Assert
            Assert.IsFalse(dueHalfway, "Not due while the wait runs");
            Assert.IsTrue(Sim.NextRoundDue);
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase, "A held round does not begin by itself");
            Assert.IsTrue(Sim.NextRoundScheduled, "The result still says a next round is coming");
            Assert.AreEqual(0, Sim.Winner, "The round's winner is still up");
        }

        [Test]
        public void HeldNextRound_Begun_StartsTheCountdown_AndIsNoLongerDue()
        {
            // Arrange
            Sim.HoldsNextRound = true;
            Sim.Monsters[1].Health = 0f;
            TickOnce();
            Sim.ScheduleNextRound(Config.NextRoundDelaySeconds);
            RunSeconds(Config.NextRoundDelaySeconds + 1f);

            // Act
            bool begun = Sim.BeginMatch();

            // Assert
            Assert.IsTrue(begun);
            Assert.AreEqual(MatchPhase.Countdown, Sim.Phase);
            Assert.IsFalse(Sim.NextRoundDue);
            Assert.AreEqual(Config.CountdownSeconds, Sim.PhaseTimer, 0.001f);
            Assert.AreEqual(Config.MaxHealth, Sim.Monsters[1].Health);
        }

        [Test]
        public void HeldNextRound_CalledOff_IsNoLongerDue_AndWaitsForARematch()
        {
            // Arrange
            Sim.HoldsNextRound = true;
            Sim.Monsters[1].Health = 0f;
            TickOnce();
            Sim.ScheduleNextRound(Config.NextRoundDelaySeconds);
            RunSeconds(Config.NextRoundDelaySeconds + 1f);
            bool dueBefore = Sim.NextRoundDue;

            // Act
            Sim.CancelNextRound();
            RunSeconds(Config.NextRoundDelaySeconds);

            // Assert
            Assert.IsTrue(dueBefore);
            Assert.IsFalse(Sim.NextRoundDue);
            Assert.IsFalse(Sim.NextRoundScheduled);
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);
        }

        [Test]
        public void HeldNextRound_WithNoWait_IsDueAtOnce_AndDoesNotBegin()
        {
            // Arrange
            Sim.HoldsNextRound = true;
            Sim.Monsters[1].Health = 0f;
            TickOnce();

            // Act
            bool scheduled = Sim.ScheduleNextRound(0f);

            // Assert
            Assert.IsTrue(scheduled);
            Assert.IsTrue(Sim.NextRoundDue);
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);
        }

        [Test]
        public void ScheduleNextRound_WithNoWait_BeginsAtOnce()
        {
            // Arrange
            Sim.Monsters[1].Health = 0f;
            TickOnce();

            // Act
            bool scheduled = Sim.ScheduleNextRound(0f);

            // Assert
            Assert.IsTrue(scheduled);
            Assert.AreEqual(MatchPhase.Countdown, Sim.Phase);
        }

        [TestCase(0, 0, 2, true)]
        [TestCase(1, 0, 2, true)]
        [TestCase(1, 1, 2, true)]
        [TestCase(2, 0, 2, false)]
        [TestCase(1, 2, 2, false)]
        [TestCase(0, 0, 1, true)]
        [TestCase(1, 0, 1, false)]
        [TestCase(3, 1, 0, false)]
        public void SetContinues_OnlyWhileNoOneHasTakenTheSet(int wins0, int wins1, int roundsToWin, bool expected)
        {
            // Act
            bool continues = MatchRules.SetContinues(wins0, wins1, roundsToWin);

            // Assert
            Assert.AreEqual(expected, continues);
        }
    }
}
