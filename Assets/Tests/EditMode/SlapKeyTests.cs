using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 097: the slap has its own key. It slaps the opponent in reach, swings at the air with nobody there, and
    /// does nothing with something in hand or while its cooldown runs; the action key never slaps.
    /// </summary>
    public sealed class SlapKeyTests : SimulationTestBase
    {
        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        static MonsterInput SlapAt(Vector2 aim)
        {
            return new MonsterInput { Slap = true, Aim = aim };
        }

        void FoeInReach()
        {
            Me.Position = Vector2.zero;
            Foe.Position = new Vector2(Config.SlapRange - 0.5f, 0f);
        }

        [Test]
        public void SlapKey_FoeInReach_SlapsIt()
        {
            // Arrange
            FoeInReach();

            // Act
            TickOnce(SlapAt(Foe.Position));

            // Assert
            Assert.AreEqual(Config.MaxHealth - Config.SlapDamage, Foe.Health, 0.001f);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.Slapped && e.Monster == 0));
        }

        [Test]
        public void ActionKey_FoeInReach_DoesNotSlap()
        {
            // Arrange
            FoeInReach();

            // Act
            TickOnce(new MonsterInput { Action = true, ActionHeld = true, Aim = Foe.Position });

            // Assert
            Assert.AreEqual(Config.MaxHealth, Foe.Health, 0.001f);
            Assert.AreEqual(0, Sim.Events.Count(e => e.Kind == SimEventKind.Slapped));
        }

        [Test]
        public void SlapKey_NobodyInReach_SwingsAtTheAirAndStartsTheCooldown()
        {
            // Arrange
            Me.Position = Vector2.zero;
            Foe.Position = new Vector2(Config.SlapRange + 5f, 0f);

            // Act
            TickOnce(SlapAt(Foe.Position));

            // Assert
            Assert.AreEqual(Config.MaxHealth, Foe.Health, 0.001f);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.SlapMissed && e.Monster == 0));
            Assert.Greater(Me.SlapCooldown, 0f);
        }

        [Test]
        public void SlapKey_WhileTheCooldownRuns_DoesNothing()
        {
            // Arrange: a swing at the air, then the foe steps into reach at once.
            Me.Position = Vector2.zero;
            Foe.Position = new Vector2(Config.SlapRange + 5f, 0f);
            TickOnce(SlapAt(Foe.Position));
            FoeInReach();
            Sim.ClearEvents();

            // Act
            TickOnce(SlapAt(Foe.Position));

            // Assert
            Assert.AreEqual(Config.MaxHealth, Foe.Health, 0.001f);
            Assert.AreEqual(0, Sim.Events.Count(e => e.Kind == SimEventKind.Slapped || e.Kind == SimEventKind.SlapMissed));
        }

        [Test]
        public void SlapKey_WithABuildingInHand_DoesNothing()
        {
            // Arrange
            BuildingState carried = GiveBuilding(Me, BuildingSize.Small);
            FoeInReach();
            Sim.ClearEvents();

            // Act
            TickOnce(SlapAt(Foe.Position));

            // Assert
            Assert.AreEqual(Config.MaxHealth, Foe.Health, 0.001f);
            Assert.AreEqual(carried.Index, Me.HeldBuilding);
            Assert.AreEqual(0, Sim.Events.Count(e => e.Kind == SimEventKind.Slapped || e.Kind == SimEventKind.SlapMissed));
        }

        [Test]
        public void SlapKey_WhilePullingABuilding_DoesNothing()
        {
            // Arrange
            BuildingState building = Sim.Buildings.First(b => b.Size == BuildingSize.Large);
            PlaceBeside(Me, building);
            TickOnce(new MonsterInput { Action = true, ActionHeld = true, Aim = building.Position });
            Foe.Position = Me.Position + new Vector2(0f, -(Config.SlapRange - 0.5f));
            Sim.ClearEvents();

            // Act
            TickOnce(new MonsterInput { Slap = true, ActionHeld = true, Aim = Foe.Position });

            // Assert
            Assert.AreEqual(Config.MaxHealth, Foe.Health, 0.001f);
            Assert.AreEqual(building.Index, Me.GrabTarget, "the pull goes on");
        }
    }
}
