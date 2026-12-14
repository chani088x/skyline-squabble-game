using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>The round statistics and the set score (story 027).</summary>
    public sealed class MatchStatsTests : SimulationTestBase
    {
        const int RoundsToWin = 2;

        MatchStats Count()
        {
            var stats = new MatchStats();
            foreach (SimEvent simEvent in Sim.Events)
            {
                stats.Handle(in simEvent);
            }

            return stats;
        }

        [Test]
        public void Throw_ThatHurtsTheEnemy_CountsAsThrownAndLanded_WithItsDamage()
        {
            // Arrange
            MonsterState thrower = Sim.Monsters[0];
            MonsterState enemy = Sim.Monsters[1];
            GiveBuilding(thrower, BuildingSize.Medium);
            thrower.Position = new Vector2(-10f, 0f);
            enemy.Position = new Vector2(6f, 0f);

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = enemy.Position });
            RunSeconds(Sim.Throws[0].Duration + (Step * 2f));
            MatchStats stats = Count();

            // Assert
            float dealt = Config.MaxHealth - enemy.Health;
            Assert.Greater(dealt, 0f, "the throw must have hurt the enemy for this test to mean anything");
            Assert.AreEqual(1, stats.Of(0).Throws);
            Assert.AreEqual(1, stats.Of(0).ThrowHits);
            Assert.AreEqual(dealt, stats.Of(0).Damage, 0.001f);
            Assert.AreEqual(dealt, stats.Of(0).BiggestHit, 0.001f);
            Assert.AreEqual(0, stats.Of(1).Throws);
            Assert.AreEqual(0f, stats.Of(1).Damage);
        }

        [Test]
        public void Throw_ThatMisses_CountsAsThrownOnly()
        {
            // Arrange
            MonsterState thrower = Sim.Monsters[0];
            MonsterState enemy = Sim.Monsters[1];
            GiveBuilding(thrower, BuildingSize.Small);
            thrower.Position = new Vector2(-10f, 0f);
            enemy.Position = new Vector2(-10f, 20f);

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = new Vector2(8f, 0f) });
            RunSeconds(Sim.Throws[0].Duration + (Step * 2f));
            MatchStats stats = Count();

            // Assert
            Assert.AreEqual(Config.MaxHealth, enemy.Health, "the throw must have missed for this test to mean anything");
            Assert.AreEqual(1, stats.Of(0).Throws);
            Assert.AreEqual(0, stats.Of(0).ThrowHits);
            Assert.AreEqual(0f, stats.Of(0).Damage);
        }

        [Test]
        public void Slap_CountsForTheOneWhoSlapped()
        {
            // Arrange
            MonsterState attacker = Sim.Monsters[1];
            MonsterState enemy = Sim.Monsters[0];
            attacker.Position = Vector2.zero;
            enemy.Position = new Vector2(Config.SlapRange - 0.5f, 0f);

            // Act
            TickOnce(default, new MonsterInput { Slap = true, Aim = enemy.Position });
            MatchStats stats = Count();

            // Assert
            Assert.AreEqual(1, stats.Of(1).Slaps);
            Assert.AreEqual(Config.SlapDamage, stats.Of(1).Damage, 0.001f);
            Assert.AreEqual(0, stats.Of(0).Slaps);
        }

        [Test]
        public void HazardDamage_IsNobodysDamage()
        {
            // Arrange: a defence force shell hurts without an attacker.
            var stats = new MatchStats();
            Sim.ApplyHazardHit(0, 5f, Vector2.zero);

            // Act
            foreach (SimEvent simEvent in Sim.Events)
            {
                stats.Handle(in simEvent);
            }

            // Assert
            Assert.Less(Sim.Monsters[0].Health, Config.MaxHealth, "the shell must have hurt for this test to mean anything");
            Assert.AreEqual(0f, stats.Of(0).Damage);
            Assert.AreEqual(0f, stats.Of(1).Damage);
        }

        [Test]
        public void NewRoundCountdown_ClearsTheNumbers()
        {
            // Arrange
            var stats = new MatchStats();
            stats.Handle(new SimEvent { Kind = SimEventKind.ThrowStarted, Monster = 0 });
            stats.Handle(new SimEvent { Kind = SimEventKind.MonsterHit, Monster = 1, Other = 0, Value = 12f });

            // Act: the end of the round keeps them, the next countdown clears them.
            stats.Handle(new SimEvent { Kind = SimEventKind.PhaseChanged, Value = (float)MatchPhase.Finished });
            int keptThrows = stats.Of(0).Throws;
            stats.Handle(new SimEvent { Kind = SimEventKind.PhaseChanged, Value = (float)MatchPhase.Countdown });

            // Assert
            Assert.AreEqual(1, keptThrows);
            Assert.AreEqual(0, stats.Of(0).Throws);
            Assert.AreEqual(0f, stats.Of(0).Damage);
        }

        [Test]
        public void Events_ForSlotsThatDoNotExist_AreIgnored()
        {
            // Arrange
            var stats = new MatchStats();

            // Act
            stats.Handle(new SimEvent { Kind = SimEventKind.ThrowStarted, Monster = -1 });
            stats.Handle(new SimEvent { Kind = SimEventKind.MonsterHit, Monster = 0, Other = -1, Value = 9f });
            stats.Handle(new SimEvent { Kind = SimEventKind.Slapped, Monster = 5 });

            // Assert
            Assert.AreEqual(0, stats.Of(0).Throws + stats.Of(1).Throws + stats.Of(0).Slaps + stats.Of(1).Slaps);
            Assert.AreEqual(0f, stats.Of(0).Damage + stats.Of(1).Damage);
            Assert.AreEqual(0, stats.Of(7).Throws);
        }

        [Test]
        public void Set_IsUndecided_UntilSomeoneHasWonEnoughRounds()
        {
            Assert.AreEqual(MatchRules.Undecided, MatchRules.SetWinner(0, 0, RoundsToWin));
            Assert.AreEqual(MatchRules.Undecided, MatchRules.SetWinner(1, 0, RoundsToWin));
            Assert.AreEqual(MatchRules.Undecided, MatchRules.SetWinner(1, 1, RoundsToWin));
        }

        [Test]
        public void Set_GoesToTheFirstToWinEnoughRounds()
        {
            Assert.AreEqual(0, MatchRules.SetWinner(2, 0, RoundsToWin));
            Assert.AreEqual(0, MatchRules.SetWinner(2, 1, RoundsToWin));
            Assert.AreEqual(1, MatchRules.SetWinner(1, 2, RoundsToWin));
            Assert.AreEqual(1, MatchRules.SetWinner(0, 3, 3));
        }

        [Test]
        public void Set_WithNoRoundsNeeded_IsNeverDecided()
        {
            Assert.AreEqual(MatchRules.Undecided, MatchRules.SetWinner(4, 1, 0));
        }

        [Test]
        public void Config_ShipsWithBestOfThree()
        {
            Assert.AreEqual(RoundsToWin, ScriptableObject.CreateInstance<GameConfig>().RoundsToWinSet);
        }
    }
}
