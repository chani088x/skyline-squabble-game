using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 098: water shots and a held tank's shells hurt less and reach less far, and they no longer stop a pull
    /// nor knock a building or a tank out of the hands. Story 098 also had a thrown building hit its thrower after a
    /// moment; that was taken out on 2026-12-05 (story 100's low arcs hit a near opponent first), so a thrower is
    /// never hurt by its own building.
    /// </summary>
    public sealed class RangedAndOwnThrowTests : SimulationTestBase
    {
        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        BuildingState LargeBuilding => Sim.Buildings.First(b => b.Size == BuildingSize.Large && b.Phase == BuildingPhase.Standing);

        /// <summary>A spot 20 m from the player, towards the middle of the arena.</summary>
        Vector2 FarFromMe => Me.Position + new Vector2(0f, Me.Position.y > 0f ? -20f : 20f);

        /// <summary>The opponent pulls a large building up, slowly, while holding the button.</summary>
        BuildingState FoePullsABuildingUp(out MonsterInput holding)
        {
            BuildingState building = LargeBuilding;
            PlaceBeside(Foe, building);
            TickOnce(default, new MonsterInput { Action = true, ActionHeld = true, Aim = building.Position });
            Assert.AreEqual(building.Index, Foe.GrabTarget, "the pull began");
            Foe.GrabDuration = 30f;
            Foe.ActionTimer = 30f;
            holding = new MonsterInput { ActionHeld = true, Aim = building.Position };
            Sim.ClearEvents();
            return building;
        }

        /// <summary>Gives the player a water gun where it stands.</summary>
        void GiveWaterGun()
        {
            Sim.SpawnGroundItem(GroundItemKind.WaterGun, Me.Position);
            TickOnce();
            Assert.AreEqual((int)GroundItemKind.WaterGun, Me.Weapon, "picked up");
            Sim.ClearEvents();
        }

        /// <summary>Shoots water at the opponent and runs until it lands, the opponent doing <paramref name="foe"/>.</summary>
        void ShootWaterAtTheFoe(MonsterInput foe)
        {
            TickOnce(new MonsterInput { Action = true, Aim = Foe.Position }, foe);
            for (int i = 0; i < 200 && !Sim.Events.Any(e => e.Kind == SimEventKind.WaterLanded); i++)
            {
                TickOnce(default, foe);
            }

            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.WaterLanded), "the shot landed");
        }

        [Test]
        public void Config_RangedValues_AreTheLowerOnes()
        {
            // Arrange
            GameConfig defaults = ScriptableObject.CreateInstance<GameConfig>();

            // Assert: the boundary values are the point (story 098: 6, 50 m, 3, 70 m before).
            Assert.AreEqual(4f, defaults.WaterDamage);
            Assert.AreEqual(35f, defaults.WaterRange);
            Assert.AreEqual(1f, defaults.TankShotDamage);
            Assert.AreEqual(50f, defaults.TankShotRange);
            Object.DestroyImmediate(defaults);
        }

        [Test]
        public void Water_HitWhilePulling_ThePullGoesOnAndItHurts()
        {
            // Arrange: the gun first, as the opponent's pull needs its button held on every step.
            PlaceBeside(Foe, LargeBuilding);
            Me.Position = Foe.Position + new Vector2(10f, 0f);
            GiveWaterGun();
            BuildingState building = FoePullsABuildingUp(out MonsterInput holding);
            float before = Foe.Health;

            // Act
            ShootWaterAtTheFoe(holding);

            // Assert
            Assert.AreEqual(before - Config.WaterDamage, Foe.Health, 0.001f, "it hurts");
            Assert.AreEqual(MonsterAction.Grabbing, Foe.Action, "the pull goes on");
            Assert.AreEqual(building.Index, Foe.GrabTarget);
            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.GrabCancelled));
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.MonsterHit && e.Monster == 1 && e.Size == (byte)HitKind.Water));
        }

        [Test]
        public void Water_HitWhileHoldingABuilding_KeepsItAndIsPushed()
        {
            // Arrange
            BuildingState carried = GiveBuilding(Foe, BuildingSize.Small);

            // From where no building stands between: one in the way would take the shot (story 101).
            Me.Position = Foe.Position + new Vector2(3f, -9f);
            GiveWaterGun();
            float before = Foe.Health;

            // Act
            ShootWaterAtTheFoe(default);

            // Assert
            Assert.AreEqual(carried.Index, Foe.HeldBuilding, "the building stays in hand");
            Assert.Less(Foe.Health, before);
            Assert.Greater(Foe.Knockback.sqrMagnitude, 0f, "and it is pushed");
        }

        [Test]
        public void Slap_HitWhilePulling_StillStopsThePull()
        {
            // Arrange
            FoePullsABuildingUp(out MonsterInput holding);
            Me.Position = Foe.Position + new Vector2(0f, Config.SlapRange - 0.5f);

            // Act
            TickOnce(new MonsterInput { Slap = true, Aim = Foe.Position }, holding);

            // Assert
            Assert.AreEqual(MonsterState.NoBuilding, Foe.GrabTarget);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.GrabCancelled && e.Monster == 1));
        }

        [Test]
        public void OwnBuilding_LandingBesideTheThrower_NeverHurtsIt()
        {
            // Arrange: a medium building thrown 3 m away, its blast reaching back over the thrower long after it left
            // the hands.
            GiveBuilding(Me, BuildingSize.Medium);
            Assume.That(3f, Is.LessThan(Config.SpecOf(BuildingSize.Medium).BlastRadius));
            Foe.Position = FarFromMe;
            float before = Me.Health;

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = Me.Position + new Vector2(3f, 0f) });
            RunSeconds(2f);

            // Assert
            SimEvent landed = Sim.Events.Single(e => e.Kind == SimEventKind.ThrowLanded);
            Assert.AreEqual(before, Me.Health, 0.001f, "its own building does not hurt the thrower");
            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.MonsterHit && e.Monster == 0));
            Assert.AreEqual(-1, landed.Other, "nobody was hit");
        }
    }
}
