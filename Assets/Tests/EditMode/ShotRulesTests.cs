using System;
using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 117: the flight a client shows at the press is the one the rules start from the same stand and aim. Both
    /// come from <see cref="ShotRules"/>; these hold the rules to it, in the open and with a building in the way.
    /// </summary>
    public sealed class ShotRulesTests : SimulationTestBase
    {
        const float Line = 5f;
        const int Held = 0;
        const int Wall = 1;

        static readonly Vector2 Stand = new Vector2(-10f, Line);
        static readonly Vector2 BehindTheWall = new Vector2(12f, Line);
        static readonly Vector2 InTheOpen = new Vector2(-10f, -8f);
        static readonly Vector2 OutOfTheWay = new Vector2(22f, 0f);

        MonsterState Me => Sim.Monsters[0];

        Func<int, bool> Standing => index => Sim.Buildings[index].Phase == BuildingPhase.Standing;

        /// <summary>A new match with a small building to hold and a large one on the line at x = 0, past its countdown.</summary>
        void Arena()
        {
            Config.HalfLayout = new[]
            {
                new BuildingPlacement(-22f, Line, BuildingSize.Small),
                new BuildingPlacement(0f, Line, BuildingSize.Large)
            };
            Sim = new GameSimulation(Config);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Sim.ClearEvents();
            Sim.Monsters[1].Position = OutOfTheWay;
            Me.Position = Stand;
        }

        SimEvent Press(Vector2 aim, float aimHeight, SimEventKind kind)
        {
            TickOnce(new MonsterInput { Action = true, Aim = aim, AimHeight = aimHeight });
            return Sim.Events.Single(e => e.Kind == kind);
        }

        static void AssertSame(in FlightPath planned, in SimEvent started)
        {
            Assert.AreEqual(planned.Origin.x, started.A.x, 0.0001f);
            Assert.AreEqual(planned.Origin.y, started.A.y, 0.0001f);
            Assert.AreEqual(planned.Target.x, started.B.x, 0.0001f);
            Assert.AreEqual(planned.Target.y, started.B.y, 0.0001f);
            Assert.AreEqual(planned.Duration, started.Value, 0.0001f);
            Assert.AreEqual(planned.OriginHeight, started.Value2, 0.0001f);
            Assert.AreEqual(planned.ArcHeight, started.Value3, 0.0001f);
            Assert.AreEqual(planned.EndHeight, started.Value4, 0.0001f);
        }

        [Test]
        public void PlanThrow_InTheOpen_IsTheFlightTheRulesStart()
        {
            // Arrange
            Arena();
            Sim.Buildings[Held].Phase = BuildingPhase.Held;
            Me.HeldBuilding = Held;
            FlightPath planned = ShotRules.PlanThrow(Config, Config.BuildLayout(), Standing, Me.Position, Me.Height, BuildingSize.Small, InTheOpen);

            // Act
            SimEvent started = Press(InTheOpen, 0f, SimEventKind.ThrowStarted);

            // Assert
            Assert.IsFalse(planned.Blocked);
            Assert.AreEqual(InTheOpen.y, planned.Target.y, 0.0001f, "it comes down where it was aimed");
            AssertSame(in planned, in started);
        }

        [Test]
        public void PlanThrow_ABuildingInTheWay_StopsAtItAsTheRulesDo()
        {
            // Arrange
            Arena();
            Sim.Buildings[Held].Phase = BuildingPhase.Held;
            Me.HeldBuilding = Held;
            FlightPath planned = ShotRules.PlanThrow(Config, Config.BuildLayout(), Standing, Me.Position, Me.Height, BuildingSize.Small, BehindTheWall);

            // Act
            SimEvent started = Press(BehindTheWall, 0f, SimEventKind.ThrowStarted);

            // Assert
            Assert.AreEqual(Wall, planned.Blocker);
            Assert.Less(planned.Target.x, 0f, "short of the wall's middle");
            AssertSame(in planned, in started);
        }

        [Test]
        public void PlanThrow_AimedPastItsRange_ComesDownAtItsRange()
        {
            // Arrange
            Arena();
            var far = new Vector2(Stand.x, Stand.y - 100f);

            // Act
            FlightPath planned = ShotRules.PlanThrow(Config, Config.BuildLayout(), Standing, Stand, 0f, BuildingSize.Small, far);

            // Assert: no farther than the size's range, and inside the arena.
            Assert.LessOrEqual((planned.Target - Stand).magnitude, Config.SpecOf(BuildingSize.Small).MaxRange + 0.001f);
            Assert.GreaterOrEqual(planned.Target.y, -Config.ArenaHalfSize - 0.001f);
            Assert.AreEqual(Config.CarryHeight, planned.OriginHeight, 0.0001f);
        }

        [Test]
        public void PlanWater_AtTheGroundInTheOpen_IsTheStreamTheRulesFire()
        {
            // Arrange
            Arena();
            Me.Weapon = (int)GroundItemKind.WaterGun;
            Me.WeaponUses = 3;
            FlightPath planned = ShotRules.PlanWater(Config, Config.BuildLayout(), Standing, Me.Position, Me.Height, Me.Facing, InTheOpen, 0f);

            // Act
            SimEvent fired = Press(InTheOpen, 0f, SimEventKind.WaterFired);

            // Assert
            Assert.IsFalse(planned.Blocked);
            AssertSame(in planned, in fired);
        }

        [Test]
        public void PlanWater_ABuildingInTheWay_StopsAtItAsTheRulesDo()
        {
            // Arrange
            Arena();
            Me.Weapon = (int)GroundItemKind.WaterGun;
            Me.WeaponUses = 3;
            float level = Config.WaterShot.MuzzleHeight;
            FlightPath planned = ShotRules.PlanWater(Config, Config.BuildLayout(), Standing, Me.Position, Me.Height, Me.Facing, BehindTheWall, level);

            // Act
            SimEvent fired = Press(BehindTheWall, level, SimEventKind.WaterFired);

            // Assert
            Assert.AreEqual(Wall, planned.Blocker);
            Assert.Greater(planned.EndHeight, 0.5f, "up the wall, not on the ground");
            AssertSame(in planned, in fired);
        }

        [Test]
        public void PlanWater_AimedUpIntoTheAir_EndsAtItsRangeAsTheRulesHaveIt()
        {
            // Arrange
            Arena();
            Me.Weapon = (int)GroundItemKind.WaterGun;
            Me.WeaponUses = 3;
            const float High = 40f;
            FlightPath planned = ShotRules.PlanWater(Config, Config.BuildLayout(), Standing, Me.Position, Me.Height, Me.Facing, InTheOpen, High);

            // Act
            SimEvent fired = Press(InTheOpen, High, SimEventKind.WaterFired);

            // Assert
            var from = new Vector3(planned.Origin.x, planned.OriginHeight, planned.Origin.y);
            Assert.AreEqual(Config.WaterShot.Range, (planned.End - from).magnitude, 0.01f, "as far as its range");
            Assert.Greater(planned.EndHeight, planned.OriginHeight, "and it ends in the air");
            AssertSame(in planned, in fired);
        }

        [Test]
        public void ArenaExit_FromInsideTowardAnEdge_IsTheWayToThatEdge()
        {
            // Arrange
            Arena();
            var from = new Vector3(Config.ArenaHalfSize - 4f, 2f, 0f);

            // Act
            float east = ShotRules.ArenaExit(Config, from, Vector3.right);
            float west = ShotRules.ArenaExit(Config, from, Vector3.left);
            float up = ShotRules.ArenaExit(Config, from, Vector3.up);
            float north = ShotRules.ArenaExit(Config, from, Vector3.forward);
            float south = ShotRules.ArenaExit(Config, from, Vector3.back);

            // Assert
            Assert.AreEqual(4f, east, 0.0001f);
            Assert.AreEqual((2f * Config.ArenaHalfSize) - 4f, west, 0.0001f);
            Assert.AreEqual(Config.ArenaHalfSize, north, 0.0001f);
            Assert.AreEqual(Config.ArenaHalfSize, south, 0.0001f);
            Assert.AreEqual(float.MaxValue, up, "straight up never leaves it");
        }

        [Test]
        public void PlanWater_OutToSeaFromNearTheEdge_EndsAtTheArenasEdge_AsTheRulesHaveIt()
        {
            // Arrange: four metres inside the east edge, aiming level out to sea.
            const float Inside = 4f;
            Arena();
            Me.Weapon = (int)GroundItemKind.WaterGun;
            Me.WeaponUses = 3;
            Me.Position = new Vector2(Config.ArenaHalfSize - Inside, -8f);
            float level = Config.WaterShot.MuzzleHeight;
            Vector2 outToSea = Me.Position + new Vector2(60f, 0f);
            FlightPath planned = ShotRules.PlanWater(Config, Config.BuildLayout(), Standing, Me.Position, Me.Height, Me.Facing, outToSea, level);

            // Act
            SimEvent fired = Press(outToSea, level, SimEventKind.WaterFired);

            // Assert
            Assert.Greater(Config.WaterShot.Range, Inside, "its range would carry it past the edge");
            Assert.AreEqual(Config.ArenaHalfSize, planned.Target.x, 0.001f);
            Assert.IsFalse(planned.Blocked);
            AssertSame(in planned, in fired);
        }
    }
}
