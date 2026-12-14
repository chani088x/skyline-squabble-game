using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 086 (design/feature-plan-2026-12.md S11f), changed by story 089: rage, a comeback. A standing monster
    /// rages while its health is at or below the rage line (30), with no time limit and as often as it gets there:
    /// healed above the line, or knocked down, the rage ends; hurt to the line again, it starts again. Raging, its
    /// throws, slaps, weapons and tank shots hurt 1.4 times as much, it runs and dashes 1.35 times as fast (story 110;
    /// it was 1.2, and the dash as usual) and pulls things up 1.5 times as fast (a tower too, story 089). The state
    /// carries whether it rages.
    /// </summary>
    public sealed class RageTests : SimulationTestBase
    {
        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        [SetUp]
        public void UseRage()
        {
            Config.Rage = true;
            Config.RageHealth = 30f;
            Config.RageDamageFactor = 1.4f;
            Config.RageMoveFactor = 1.35f;
            Config.RageGrabSpeedFactor = 1.5f;
        }

        /// <summary>Brings Me down to the rage line and lets one step pass, so Me rages.</summary>
        void Enrage()
        {
            Me.Health = Config.RageHealth;
            TickOnce();
            Assert.IsTrue(Me.IsRaging, "Me rages");
            Sim.ClearEvents();
        }

        [Test]
        public void Rage_HealthFallsToItsLine_Starts()
        {
            // Arrange
            Me.Health = Config.RageHealth;

            // Act
            TickOnce();

            // Assert
            Assert.IsTrue(Me.IsRaging);
            SimEvent started = Sim.Events.Single(e => e.Kind == SimEventKind.RageStarted);
            Assert.AreEqual(0, started.Monster);
            Assert.AreEqual(Config.RageHealth, started.Value, 0.001f, "the event carries the monster's health (story 089)");
            Assert.IsFalse(Foe.IsRaging, "the other does not rage");
        }

        [Test]
        public void Rage_HealthJustAboveItsLine_DoesNotStart()
        {
            // Arrange
            Me.Health = Config.RageHealth + 0.5f;

            // Act
            TickOnce();

            // Assert
            Assert.IsFalse(Me.IsRaging);
            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.RageStarted));
        }

        [Test]
        public void Rage_HealthStaysLow_LastsWithoutATimeLimit()
        {
            // Arrange: story 086's rage ran out after 10 s; story 089's lasts as long as the health stays low.
            Enrage();

            // Act
            RunSeconds(15f);

            // Assert
            Assert.IsTrue(Me.IsRaging, "still raging well past the old 10 s");
            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.RageEnded));
        }

        [Test]
        public void Rage_HealedAboveItsLine_Ends()
        {
            // Arrange
            Enrage();

            // Act
            Me.Health = Config.RageHealth + 0.5f;
            TickOnce();

            // Assert
            Assert.IsFalse(Me.IsRaging);
            SimEvent ended = Sim.Events.Single(e => e.Kind == SimEventKind.RageEnded);
            Assert.AreEqual(0, ended.Monster);
            Assert.AreEqual(Config.RageHealth + 0.5f, ended.Value, 0.001f, "the event carries the monster's health (story 089)");
        }

        [Test]
        public void Rage_HurtBackToItsLine_StartsAgain()
        {
            // Arrange: rage came, then Me was healed just above the line, half a slap's worth; the foe beside Me.
            Enrage();
            Me.Health = Config.RageHealth + (Config.SlapDamage * 0.5f);
            TickOnce();
            Assert.IsFalse(Me.IsRaging, "calm once healed");
            Me.Position = Vector2.zero;
            Foe.Position = new Vector2(Config.SlapRange - 0.5f, 0f);
            Foe.SlapCooldown = 0f;
            Sim.ClearEvents();

            // Act: the foe's slap takes Me back below the line (story 089: no longer once a round).
            TickOnce(default, new MonsterInput { Slap = true, Aim = Me.Position });

            // Assert
            Assert.AreEqual(Config.RageHealth - (Config.SlapDamage * 0.5f), Me.Health, 0.001f, "the slap landed");
            Assert.IsTrue(Me.IsRaging);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.RageStarted && e.Monster == 0));
        }

        [Test]
        public void Rage_KnockedDown_Ends()
        {
            // Arrange
            Enrage();

            // Act
            Me.Health = 0f;
            TickOnce();

            // Assert
            Assert.IsFalse(Me.IsRaging);
            SimEvent ended = Sim.Events.Single(e => e.Kind == SimEventKind.RageEnded);
            Assert.AreEqual(0, ended.Monster);
        }

        [Test]
        public void Rage_NextRound_StartsCalmAndCanComeAgain()
        {
            // Arrange: rage came, then the round ended.
            Enrage();
            Foe.Health = 0f;
            TickOnce();
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            bool ragingAtStart = Me.IsRaging;

            // Act
            Me.Health = 20f;
            TickOnce();

            // Assert
            Assert.IsFalse(ragingAtStart, "every round starts calm");
            Assert.IsTrue(Me.IsRaging);
        }

        [Test]
        public void Rage_Off_NeverComes()
        {
            // Arrange
            Config.Rage = false;
            Me.Health = 10f;

            // Act
            TickOnce();

            // Assert
            Assert.IsFalse(Me.IsRaging);
        }

        [Test]
        public void Slap_WhileRaging_HurtsItsFactorMore()
        {
            // Arrange
            Enrage();
            Me.Position = Vector2.zero;
            Foe.Position = new Vector2(Config.SlapRange - 0.5f, 0f);
            Me.SlapCooldown = 0f;

            // Act
            TickOnce(new MonsterInput { Slap = true, Aim = Foe.Position });

            // Assert
            Assert.AreEqual(Config.MaxHealth - (Config.SlapDamage * Config.RageDamageFactor), Foe.Health, 0.001f);
        }

        [Test]
        public void Throw_WhileRaging_HurtsItsFactorMore()
        {
            // Arrange: Me holds a small building and rages; on the arena's open line, the foe stands where it will land.
            GiveBuilding(Me, BuildingSize.Small);
            Enrage();
            Me.Position = new Vector2(-20f, 0f);
            Foe.Position = new Vector2(-12f, 0f);
            Foe.Health = Config.MaxHealth;

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = Foe.Position });
            RunSeconds(Sim.Throws[0].Duration + Step);

            // Assert
            float expected = Config.SpecOf(BuildingSize.Small).Damage * Config.RageDamageFactor;
            Assert.AreEqual(Config.MaxHealth - expected, Foe.Health, 0.01f);
        }

        [Test]
        public void Run_WhileRaging_IsItsFactorFaster()
        {
            // Arrange: an open line, nothing in the way.
            Enrage();
            Me.Position = new Vector2(-20f, 0f);
            Me.Velocity = Vector2.zero;
            Foe.Position = new Vector2(20f, -24f);
            foreach (BuildingState building in Sim.Buildings.Where(b => b.Phase == BuildingPhase.Standing))
            {
                building.Phase = BuildingPhase.Regrowing;
                building.RegrowTimer = 100f;
            }

            // Act
            RunSeconds(1f, new MonsterInput { Move = Vector2.right, Aim = new Vector2(100f, 0f) });

            // Assert
            float expected = Config.MoveSpeed * Config.RageMoveFactor;
            Assert.That(Me.Position.x + 20f, Is.InRange(expected * 0.85f, expected * 1.02f));
            Assert.Greater(Me.Position.x + 20f, Config.MoveSpeed * 1.02f, "faster than without rage");
        }

        /// <summary>How far one dash carries Me along an open line, from a standstill.</summary>
        float DashDistance()
        {
            Me.Position = new Vector2(-20f, 0f);
            Me.Velocity = Vector2.zero;
            Me.Knockback = Vector2.zero;
            Me.DashCooldown = 0f;
            TickOnce(new MonsterInput { Dash = true, Move = Vector2.right, Aim = new Vector2(100f, 0f) });
            while (Me.IsDashing)
            {
                TickOnce(new MonsterInput { Aim = new Vector2(100f, 0f) });
            }

            return Me.Position.x + 20f;
        }

        void ClearTheWay()
        {
            Foe.Position = new Vector2(20f, -24f);
            foreach (BuildingState building in Sim.Buildings.Where(b => b.Phase == BuildingPhase.Standing))
            {
                building.Phase = BuildingPhase.Regrowing;
                building.RegrowTimer = 100f;
            }
        }

        [Test]
        public void Dash_WhileRaging_IsItsFactorFaster()
        {
            // Arrange: an open line, nothing in the way.
            ClearTheWay();
            float calm = DashDistance();
            Enrage();

            // Act
            float raging = DashDistance();

            // Assert
            Assert.Greater(calm, 0f);
            Assert.AreEqual(Config.RageMoveFactor, raging / calm, 0.01f, "a raging dash goes " + raging.ToString("F2") + " m against " + calm.ToString("F2"));
        }

        [Test]
        public void ShippedRage_RunAndDash_AreBoth1_35TimesAsFast()
        {
            // Arrange
            GameConfig shipped = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Game/Data/GameConfig.asset");
            Vector2 calmRun = Vector2.zero;
            Vector2 ragingRun = Vector2.zero;

            // Act: run until the speed settles, and one step of a dash.
            for (int i = 0; i < 600; i++)
            {
                calmRun = MovementRules.Accelerate(shipped, calmRun, Vector2.right, true, false, false, 1f, Step);
                ragingRun = MovementRules.Accelerate(shipped, ragingRun, Vector2.right, true, false, true, 1f, Step);
            }

            float calmDash = MovementRules.DashStep(shipped, Vector2.right, 1f, false, Step).magnitude;
            float ragingDash = MovementRules.DashStep(shipped, Vector2.right, 1f, true, Step).magnitude;

            // Assert
            Assert.AreEqual(1.35f, shipped.RageMoveFactor, 0.0001f);
            Assert.AreEqual(1.35f, ragingRun.magnitude / calmRun.magnitude, 0.001f, "running");
            Assert.AreEqual(1.35f, ragingDash / calmDash, 0.001f, "dashing");
        }

        [Test]
        public void Pull_WhileRaging_IsItsFactorFaster()
        {
            // Arrange
            Enrage();
            BuildingState building = Sim.Buildings.First(b => b.Size == BuildingSize.Medium && b.Phase == BuildingPhase.Standing);
            PlaceBeside(Me, building);
            float seconds = Config.SpecOf(BuildingSize.Medium).GrabSeconds / Config.RageGrabSpeedFactor;

            // Act
            var hold = new MonsterInput { ActionHeld = true, Aim = building.Position };
            TickOnce(new MonsterInput { Action = true, ActionHeld = true, Aim = building.Position });
            RunSeconds(seconds - (Step * 5f), hold);
            bool early = Me.HeldBuilding == building.Index;
            RunSeconds(Step * 6f, hold);

            // Assert
            Assert.IsFalse(early, "not before its shorter time");
            Assert.AreEqual(building.Index, Me.HeldBuilding);
        }

        [Test]
        public void State_WhileRaging_CarriesTheRage()
        {
            // Arrange
            Enrage();

            // Act
            Snapshot state = Snapshot.From(Sim, 1, 0, 0);

            // Assert: a yes or no, with no seconds any more (story 089).
            Assert.IsTrue(state.Monster(0).Raging);
            Assert.IsFalse(state.Monster(1).Raging);
        }

        [Test]
        public void State_RageEnded_CarriesNoRage()
        {
            // Arrange: rage came, then Me was healed above the line.
            Enrage();
            Me.Health = Config.RageHealth + 0.5f;
            TickOnce();

            // Act
            Snapshot state = Snapshot.From(Sim, 1, 0, 0);

            // Assert
            Assert.IsFalse(state.Monster(0).Raging);
        }

        [Test]
        public void Sanitize_RageEvents_AreKept()
        {
            // Arrange
            var started = new SimEvent { Kind = SimEventKind.RageStarted, Monster = 1, Other = -1, Value = Config.RageHealth };
            var ended = new SimEvent { Kind = SimEventKind.RageEnded, Monster = 1, Other = -1 };

            // Act / Assert
            Assert.IsTrue(NetProtocol.TrySanitize(ref started, Sim.Buildings.Length, 0, GameConfig.BuildingSizeCount));
            Assert.IsTrue(NetProtocol.TrySanitize(ref ended, Sim.Buildings.Length, 0, GameConfig.BuildingSizeCount));
        }
    }
}
