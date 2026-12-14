using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 099: a weapon or a tank in hand is gone fifteen seconds after it was taken, or when its swings or
    /// shells run out if that comes first; things on the ground do not run out; the time held goes to the clients
    /// and empties a ring on the HUD. A broken tank lies as a wreck ten seconds, then goes.
    /// </summary>
    public sealed class HandItemTimeTests : SimulationTestBase
    {
        static readonly Vector2 Open = Vector2.zero;
        static readonly Vector2 TankSpot = new Vector2(0f, 4f);

        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        /// <summary>The opponent far off, so nothing it does touches the player.</summary>
        void FoeFarAway()
        {
            Foe.Position = Me.Position + new Vector2(0f, Me.Position.y > 0f ? -25f : 25f);
        }

        void GiveWeapon(GroundItemKind kind)
        {
            Sim.SpawnGroundItem(kind, Me.Position);
            TickOnce();
            Assert.AreEqual((int)kind, Me.Weapon, "picked up");
            Sim.ClearEvents();
        }

        void GrabATank()
        {
            Me.Position = Open;
            Foe.Position = new Vector2(0f, -20f);
            Sim.SetTankCount(1);
            var state = new TankState { Position = new Vector3(TankSpot.x, 1f, TankSpot.y) };
            Sim.SetTank(0, in state);
            TickOnce(new MonsterInput { Action = true, Aim = TankSpot, ActionHeld = true });
            RunSeconds(Config.TankGrabSeconds + Step, new MonsterInput { Aim = TankSpot, ActionHeld = true });
            Assert.AreEqual(0, Me.HeldTank, "the tank is in hand");
            Sim.ClearEvents();
        }

        [Test]
        public void Config_HandItemSeconds_IsFifteen()
        {
            // Arrange
            GameConfig defaults = ScriptableObject.CreateInstance<GameConfig>();

            // Assert: the boundary value is the point.
            Assert.AreEqual(15f, defaults.HandItemSeconds);
            Object.DestroyImmediate(defaults);
        }

        [Test]
        public void Weapon_HeldJustUnderItsTime_StaysInHand()
        {
            // Arrange
            FoeFarAway();
            GiveWeapon(GroundItemKind.WaterGun);

            // Act
            RunSeconds(Config.HandItemSeconds - 0.5f);

            // Assert
            Assert.AreEqual((int)GroundItemKind.WaterGun, Me.Weapon);
            Assert.AreEqual(Config.WaterShots, Me.WeaponUses);
            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.WeaponBroken));
        }

        [Test]
        public void Weapon_HeldItsTime_IsGone()
        {
            // Arrange
            FoeFarAway();
            GiveWeapon(GroundItemKind.Hammer);

            // Act
            RunSeconds(Config.HandItemSeconds + 0.5f);

            // Assert
            Assert.AreEqual(MonsterState.NoItem, Me.Weapon);
            Assert.AreEqual(0f, Me.HandSeconds);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.WeaponBroken && e.Monster == 0 && e.Size == (byte)GroundItemKind.Hammer));
        }

        [Test]
        public void Weapon_ShotsRunOutFirst_IsGoneThen()
        {
            // Arrange
            FoeFarAway();
            GiveWeapon(GroundItemKind.WaterGun);
            Vector2 aim = Me.Position + new Vector2(8f, 0f);
            var shoot = new MonsterInput { Action = true, ActionHeld = true, Aim = aim };
            var rest = new MonsterInput { Aim = aim };

            // Act: every shot as soon as the gun can fire again.
            int steps = Mathf.CeilToInt(Config.WaterIntervalSeconds / Step) + 1;
            for (int shot = 0; shot < Config.WaterShots; shot++)
            {
                TickOnce(shoot);
                RunSeconds(steps * Step, rest);
            }

            // Assert
            Assert.Less(Config.WaterShots * steps * Step, Config.HandItemSeconds, "the shots run out well before the time");
            Assert.AreEqual(MonsterState.NoItem, Me.Weapon);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.WeaponBroken && e.Monster == 0));
        }

        [Test]
        public void Tank_HeldItsTime_BreaksInHand()
        {
            // Arrange
            GrabATank();

            // Act
            RunSeconds(Config.HandItemSeconds - 0.5f);
            bool heldBefore = Me.HeldTank == 0;
            RunSeconds(1f);

            // Assert
            Assert.IsTrue(heldBefore, "held until its time");
            Assert.AreEqual(MonsterState.NoTank, Me.HeldTank);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.TankBroken && e.Monster == 0 && e.Building == 0));
        }

        [Test]
        public void GroundItem_LongOnTheGround_StaysThere()
        {
            // Arrange: a hammer far from both monsters.
            FoeFarAway();
            Vector2 spot = Me.Position + new Vector2(Me.Position.x > 0f ? -12f : 12f, 0f);
            GroundItem item = Sim.SpawnGroundItem(GroundItemKind.Hammer, spot);

            // Act
            RunSeconds(Config.HandItemSeconds * 2f);

            // Assert
            Assert.IsTrue(Sim.GroundItems.Any(g => g.Id == item.Id), "things on the ground do not run out");
        }

        [Test]
        public void Snapshot_HandSeconds_GoesToTheClient()
        {
            // Arrange
            FoeFarAway();
            GiveWeapon(GroundItemKind.WaterGun);
            RunSeconds(7.3f);

            // Act
            MonsterSnapshot sent = MonsterSnapshot.From(Me);

            // Assert
            Assert.AreEqual(Me.HandSeconds, sent.HandSeconds, 0.051f);
            Assert.Greater(sent.HandSeconds, 7f);
        }

        [Test]
        public void HandTimeLeft_FromTakenToGone_EmptiesTheRing()
        {
            // Assert
            Assert.AreEqual(1f, GameUI.HandTimeLeft(0f, 15f), 0.0001f);
            Assert.AreEqual(0.5f, GameUI.HandTimeLeft(7.5f, 15f), 0.0001f);
            Assert.AreEqual(0f, GameUI.HandTimeLeft(15f, 15f), 0.0001f);
            Assert.AreEqual(0f, GameUI.HandTimeLeft(20f, 15f), 0.0001f);
        }

        [Test]
        public void WreckIsDone_TenSecondsAfterBreaking_IsTrue()
        {
            // Assert: its time to come back runs from 25 s down; the wreck goes when 10 of them have passed.
            Assert.IsFalse(DefenceTank.WreckIsDone(25f, 25f, 10f));
            Assert.IsFalse(DefenceTank.WreckIsDone(15.01f, 25f, 10f));
            Assert.IsTrue(DefenceTank.WreckIsDone(15f, 25f, 10f));
        }

        [Test]
        public void WreckIsDone_BackSoonerThanTheWreckTime_NeverBeforeItComesBack()
        {
            // Assert: with a shorter wait to come back, the tank comes back before the wreck would go.
            Assert.IsFalse(DefenceTank.WreckIsDone(0.01f, 4f, 10f));
        }
    }
}
