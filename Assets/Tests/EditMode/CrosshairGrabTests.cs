using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 096: a building or tank is pulled up only when the crosshair is on it (a little off it with a finger or
    /// a stick), only while the button is held, and not when someone else has begun to pull it up.
    /// </summary>
    public sealed class CrosshairGrabTests : SimulationTestBase
    {
        const float OffTheWall = 1f;

        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        BuildingState Medium => Sim.Buildings.First(b => b.Size == BuildingSize.Medium);

        /// <summary>A point on the ground this far out from the building's wall on the monster's side.</summary>
        Vector2 BesideTheWall(BuildingState building, float off)
        {
            float half = Config.SpecOf(building.Size).FootprintHalfSize;
            return building.Position + new Vector2(half + off, 0f);
        }

        static MonsterInput Press(Vector2 aim, bool leeway = false)
        {
            return new MonsterInput { Action = true, ActionHeld = true, Aim = aim, AimLeeway = leeway };
        }

        static MonsterInput Hold(Vector2 aim)
        {
            return new MonsterInput { ActionHeld = true, Aim = aim };
        }

        [Test]
        public void Press_CrosshairOnTheGroundBesideABuilding_PullsNothingUp()
        {
            // Arrange
            BuildingState building = Medium;
            PlaceBeside(Me, building);
            Foe.Position = new Vector2(20f, 20f);

            // Act
            TickOnce(Press(BesideTheWall(building, OffTheWall)));

            // Assert
            Assert.AreEqual(MonsterAction.Free, Me.Action);
            Assert.AreEqual(MonsterState.NoBuilding, Me.GrabTarget);
        }

        [Test]
        public void Press_WithAFingerOrAStick_PullsUpTheBuildingJustBeside()
        {
            // Arrange
            BuildingState building = Medium;
            PlaceBeside(Me, building);
            Foe.Position = new Vector2(20f, 20f);

            // Act
            TickOnce(Press(BesideTheWall(building, OffTheWall), true));

            // Assert
            Assert.AreEqual(MonsterAction.Grabbing, Me.Action);
            Assert.AreEqual(building.Index, Me.GrabTarget);
        }

        [Test]
        public void Holding_ThroughThePull_TakesTheBuilding()
        {
            // Arrange
            BuildingState building = Medium;
            PlaceBeside(Me, building);

            // Act
            TickOnce(Press(building.Position));
            RunSeconds(Config.SpecOf(building.Size).GrabSeconds + Step, Hold(building.Position));

            // Assert
            Assert.AreEqual(building.Index, Me.HeldBuilding);
        }

        [Test]
        public void LettingGo_HalfwayThroughThePull_StopsIt()
        {
            // Arrange
            BuildingState building = Medium;
            PlaceBeside(Me, building);
            TickOnce(Press(building.Position));
            RunSeconds(Config.SpecOf(building.Size).GrabSeconds * 0.5f, Hold(building.Position));
            Sim.ClearEvents();

            // Act
            TickOnce(new MonsterInput { Aim = building.Position });
            RunSeconds(Config.SpecOf(building.Size).GrabSeconds);

            // Assert
            Assert.AreEqual(MonsterAction.Free, Me.Action);
            Assert.AreEqual(MonsterState.NoBuilding, Me.HeldBuilding);
            Assert.AreEqual(BuildingPhase.Standing, building.Phase);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.GrabCancelled && e.Monster == 0));
        }

        [Test]
        public void Press_OnABuildingAnotherIsPulling_PullsNothingUp()
        {
            // Arrange: the opponent has begun to pull the building up from the other side.
            BuildingState building = Medium;
            float half = Config.SpecOf(building.Size).FootprintHalfSize;
            Foe.Position = building.Position - new Vector2(half + Config.MonsterRadius + 0.2f, 0f);
            PlaceBeside(Me, building);
            TickOnce(default, Press(building.Position));
            Assert.AreEqual(building.Index, Foe.GrabTarget, "the opponent is pulling it");

            // Act
            TickOnce(Press(building.Position), Hold(building.Position));

            // Assert
            Assert.AreEqual(MonsterState.NoBuilding, Me.GrabTarget);
            Assert.AreEqual(MonsterAction.Free, Me.Action);
        }

        [Test]
        public void Press_CrosshairBesideATank_PullsNothingUp()
        {
            // Arrange
            Me.Position = Vector2.zero;
            Foe.Position = new Vector2(0f, -20f);
            var tank = new Vector2(0f, 4f);
            Sim.SetTankCount(1);
            var state = new TankState { Position = new Vector3(tank.x, 1f, tank.y) };
            Sim.SetTank(0, in state);

            // Act: aim a metre past the tank's side.
            TickOnce(Press(tank + new Vector2(Config.TankHalfLength + OffTheWall, 0f)));

            // Assert
            Assert.AreEqual(MonsterState.NoTank, Me.GrabTank);
        }

        [Test]
        public void LettingGo_HalfwayThroughATanksPull_StopsIt()
        {
            // Arrange
            Me.Position = Vector2.zero;
            Foe.Position = new Vector2(0f, -20f);
            var tank = new Vector2(0f, 4f);
            Sim.SetTankCount(1);
            var state = new TankState { Position = new Vector3(tank.x, 1f, tank.y) };
            Sim.SetTank(0, in state);
            TickOnce(Press(tank));
            Assert.AreEqual(0, Me.GrabTank, "pulling the tank");

            // Act
            TickOnce(new MonsterInput { Aim = tank });
            RunSeconds(Config.TankGrabSeconds);

            // Assert
            Assert.AreEqual(MonsterState.NoTank, Me.GrabTank);
            Assert.AreEqual(MonsterState.NoTank, Me.HeldTank);
        }
    }
}
