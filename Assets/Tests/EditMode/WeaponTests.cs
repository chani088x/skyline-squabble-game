using System.Linq;
using NUnit.Framework;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 076: two toy weapons rise from the ground with the snacks. One is held in the hand instead of a
    /// building or a tank: the squeaky hammer swings farther than a slap, the water gun shoots through the
    /// crosshair. Each wears out. A hit does not knock a weapon from the hand; the drop button throws it away.
    /// </summary>
    public sealed class WeaponTests : SimulationTestBase
    {
        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        // A line across the compact arena with no building on it.
        static readonly Vector2 Open = Vector2.zero;

        static MonsterInput ActAt(Vector2 aim) => new MonsterInput { Action = true, Aim = aim };

        void GiveWeapon(GroundItemKind kind)
        {
            Me.Position = Open;
            Foe.Position = new Vector2(20f, 0f);
            Sim.SpawnGroundItem(kind, Open);
            TickOnce();
            Assert.AreEqual((int)kind, Me.Weapon, "picked up");
            Sim.ClearEvents();
        }

        [Test]
        public void Choice_DefaultWeights_AboutAThirdAreWeaponsOfBothKinds()
        {
            // Arrange
            int weapons = 0;
            int hammers = 0;
            const int Rolls = 1000;

            // Act
            for (int i = 0; i < Rolls; i++)
            {
                GroundItemKind kind = GroundItem.Choose(Config.SnackWeights, Config.WeaponWeights, (i + 0.5) / Rolls);
                if (GroundItem.IsWeapon(kind))
                {
                    weapons++;
                    hammers += kind == GroundItemKind.Hammer ? 1 : 0;
                }
            }

            // Assert: snacks 5 + 3.5 + 1.5 against weapons 2.5 + 2.5.
            Assert.AreEqual(Rolls / 3f, weapons, Rolls * 0.01f);
            Assert.AreEqual(weapons / 2f, hammers, Rolls * 0.01f);
        }

        [Test]
        public void Choice_WeaponWeightsZero_OnlySnacks()
        {
            var none = new[] { 0f, 0f };
            for (int i = 0; i < 100; i++)
            {
                Assert.IsTrue(GroundItem.IsSnack(GroundItem.Choose(Config.SnackWeights, none, i / 100.0)));
            }
        }

        [Test]
        public void Pickup_EmptyHand_TakesTheWeaponWithEveryUse()
        {
            // Arrange
            Me.Position = Open;
            Sim.SpawnGroundItem(GroundItemKind.WaterGun, Open);

            // Act
            TickOnce();

            // Assert
            Assert.AreEqual((int)GroundItemKind.WaterGun, Me.Weapon);
            Assert.AreEqual(Config.WaterShots, Me.WeaponUses);
            Assert.AreEqual(0, Sim.GroundItems.Count);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.ItemPicked && e.Size == (byte)GroundItemKind.WaterGun));
        }

        [Test]
        public void Pickup_BuildingInHand_LeavesTheWeaponOnTheGround()
        {
            // Arrange
            GiveBuilding(Me, BuildingSize.Small);
            Sim.SpawnGroundItem(GroundItemKind.Hammer, Me.Position);

            // Act
            TickOnce();

            // Assert
            Assert.AreEqual(MonsterState.NoItem, Me.Weapon);
            Assert.AreEqual(1, Sim.GroundItems.Count);
        }

        [Test]
        public void Pickup_WeaponInHand_LeavesTheOtherButTakesASnack()
        {
            // Arrange
            GiveWeapon(GroundItemKind.Hammer);
            Sim.SpawnGroundItem(GroundItemKind.WaterGun, Open);
            Sim.SpawnGroundItem(GroundItemKind.SnackSmall, Open + new Vector2(0.5f, 0f));

            // Act
            TickOnce();

            // Assert
            Assert.AreEqual((int)GroundItemKind.Hammer, Me.Weapon);
            Assert.AreEqual((int)GroundItemKind.SnackSmall, Me.Pouch);
            Assert.AreEqual(GroundItemKind.WaterGun, Sim.GroundItems.Single().Kind);
        }

        [Test]
        public void Hammer_FoeBeyondASlapButInReach_Hits14StunsAndPushes()
        {
            // Arrange
            GiveWeapon(GroundItemKind.Hammer);
            Foe.Position = Open + new Vector2(Config.HammerRange - 2f, 0f);
            Assert.Greater(Config.HammerRange - 2f, Config.SlapRange, "the fixture is out of a slap's reach");
            float before = Foe.Health;

            // Act
            TickOnce(ActAt(Foe.Position));

            // Assert
            Assert.AreEqual(before - Config.HammerDamage, Foe.Health, 0.001f);
            Assert.AreEqual(MonsterAction.Stunned, Foe.Action);
            Assert.Greater(Foe.Knockback.x, 0f, "pushed away from the swing");
            Assert.AreEqual(Config.HammerUses - 1, Me.WeaponUses);
            SimEvent swing = Sim.Events.Single(e => e.Kind == SimEventKind.WeaponSwung);
            Assert.AreEqual(1, swing.Other);
            Assert.AreEqual(Config.HammerDamage, swing.Value, 0.001f);
        }

        [Test]
        public void Hammer_FoeOutOfReach_MissesButTheSwingCounts()
        {
            // Arrange
            GiveWeapon(GroundItemKind.Hammer);
            Foe.Position = Open + new Vector2(Config.HammerRange + 3f, 0f);
            float before = Foe.Health;

            // Act
            TickOnce(ActAt(Foe.Position));

            // Assert
            Assert.AreEqual(before, Foe.Health);
            Assert.AreEqual(Config.HammerUses - 1, Me.WeaponUses);
            Assert.AreEqual(-1, Sim.Events.Single(e => e.Kind == SimEventKind.WeaponSwung).Other);
        }

        [Test]
        public void Hammer_PressedAgainTooSoon_DoesNotSwing()
        {
            // Arrange
            GiveWeapon(GroundItemKind.Hammer);
            Foe.Position = Open + new Vector2(30f, 0f);
            TickOnce(ActAt(Foe.Position));

            // Act
            TickOnce(ActAt(Foe.Position));

            // Assert
            Assert.AreEqual(Config.HammerUses - 1, Me.WeaponUses);
            RunSeconds(Config.HammerCooldownSeconds);
            TickOnce(ActAt(Foe.Position));
            Assert.AreEqual(Config.HammerUses - 2, Me.WeaponUses);
        }

        [Test]
        public void Hammer_LastSwing_BreaksIt()
        {
            // Arrange
            GiveWeapon(GroundItemKind.Hammer);
            Foe.Position = Open + new Vector2(30f, 0f);

            // Act
            for (int i = 0; i < Config.HammerUses; i++)
            {
                TickOnce(ActAt(Foe.Position));
                RunSeconds(Config.HammerCooldownSeconds + Step);
            }

            // Assert
            Assert.AreEqual(MonsterState.NoItem, Me.Weapon);
            Assert.AreEqual(0, Me.WeaponUses);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.WeaponBroken && e.Size == (byte)GroundItemKind.Hammer));
        }

        [Test]
        public void Hammer_InHandBesideABuilding_ActionSwingsInsteadOfPulling()
        {
            // Arrange
            GiveWeapon(GroundItemKind.Hammer);
            BuildingState building = Sim.Buildings.First(b => b.Phase == BuildingPhase.Standing);
            PlaceBeside(Me, building);

            // Act
            TickOnce(ActAt(building.Position));

            // Assert
            Assert.AreEqual(MonsterAction.Free, Me.Action);
            Assert.AreEqual(MonsterState.NoBuilding, Me.GrabTarget);
            Assert.AreEqual(Config.HammerUses - 1, Me.WeaponUses);
        }

        [Test]
        public void Water_ShotLandsOnTheFoe_HurtsAndPushesALittle()
        {
            // Arrange
            GiveWeapon(GroundItemKind.WaterGun);
            Foe.Position = Open + new Vector2(20f, 0f);
            float before = Foe.Health;

            // Act
            TickOnce(ActAt(Foe.Position));
            SimEvent fired = Sim.Events.Single(e => e.Kind == SimEventKind.WaterFired);
            RunSeconds(fired.Value + Step);

            // Assert
            Assert.AreEqual(before - Config.WaterDamage, Foe.Health, 0.001f);
            Assert.AreEqual(Config.WaterShots - 1, Me.WeaponUses);
            SimEvent landed = Sim.Events.Single(e => e.Kind == SimEventKind.WaterLanded);
            Assert.AreEqual(1, landed.Other);
            Assert.AreEqual(fired.ThrowId, landed.ThrowId);
        }

        [Test]
        public void Water_ShotLandsFarFromTheFoe_HurtsNobody()
        {
            // Arrange
            GiveWeapon(GroundItemKind.WaterGun);
            Foe.Position = Open + new Vector2(20f, 0f);
            float before = Foe.Health;

            // Act
            TickOnce(ActAt(Open + new Vector2(-15f, 0f)));
            RunSeconds(1f);

            // Assert
            Assert.AreEqual(before, Foe.Health);
            Assert.AreEqual(-1, Sim.Events.Single(e => e.Kind == SimEventKind.WaterLanded).Other);
        }

        [Test]
        public void Water_PressedWithinTheInterval_WaitsForIt()
        {
            // Arrange
            GiveWeapon(GroundItemKind.WaterGun);
            Vector2 aim = Open + new Vector2(-15f, 0f);
            TickOnce(ActAt(aim));

            // Act
            TickOnce(ActAt(aim));

            // Assert
            Assert.AreEqual(Config.WaterShots - 1, Me.WeaponUses);
            RunSeconds(Config.WaterIntervalSeconds);
            TickOnce(ActAt(aim));
            Assert.AreEqual(Config.WaterShots - 2, Me.WeaponUses);
        }

        [Test]
        public void Water_LastShot_BreaksIt()
        {
            // Arrange
            GiveWeapon(GroundItemKind.WaterGun);
            Me.WeaponUses = 1;

            // Act
            TickOnce(ActAt(Open + new Vector2(-15f, 0f)));

            // Assert
            Assert.AreEqual(MonsterState.NoItem, Me.Weapon);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.WaterFired), "the last shot still flies");
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.WeaponBroken && e.Size == (byte)GroundItemKind.WaterGun));
        }

        [Test]
        public void Hit_WhileHoldingAWeapon_KeepsIt()
        {
            // Arrange
            GiveWeapon(GroundItemKind.Hammer);
            Foe.Position = Open + new Vector2(Config.SlapRange - 0.5f, 0f);

            // Act: the foe slaps.
            TickOnce(default, new MonsterInput { Slap = true, Aim = Me.Position });

            // Assert
            Assert.AreEqual(MonsterAction.Stunned, Me.Action);
            Assert.AreEqual((int)GroundItemKind.Hammer, Me.Weapon);
        }

        [Test]
        public void Drop_WeaponInHand_ThrowsItAway()
        {
            // Arrange
            GiveWeapon(GroundItemKind.WaterGun);

            // Act
            TickOnce(new MonsterInput { CancelGrab = true, Aim = Foe.Position });

            // Assert
            Assert.AreEqual(MonsterState.NoItem, Me.Weapon);
            Assert.AreEqual(0, Sim.GroundItems.Count, "it is gone, not left on the ground");
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.WeaponBroken));
        }

        [Test]
        public void NewMatch_EmptiesTheHand()
        {
            // Arrange
            GiveWeapon(GroundItemKind.Hammer);
            Foe.Health = 0f;
            RunSeconds(Step * 2f);

            // Act
            bool began = Sim.BeginMatch();

            // Assert
            Assert.IsTrue(began);
            Assert.AreEqual(MonsterState.NoItem, Me.Weapon);
            Assert.AreEqual(0, Me.WeaponUses);
        }

        [Test]
        public void MonsterSnapshot_CarriesTheWeaponAndItsUses()
        {
            // Arrange
            GiveWeapon(GroundItemKind.WaterGun);
            TickOnce(ActAt(Open + new Vector2(-15f, 0f)));

            // Act
            MonsterSnapshot snapshot = MonsterSnapshot.From(Me);

            // Assert
            Assert.AreEqual((int)GroundItemKind.WaterGun, snapshot.Weapon);
            Assert.AreEqual(Config.WaterShots - 1, snapshot.WeaponUses);
        }

        [Test]
        public void Sanitize_SnackInHandOrWeaponInPouch_IsRefused()
        {
            // Arrange
            var snapshot = new Snapshot { Count = 2, Phase = (byte)MatchPhase.Fighting, Winner = MatchRules.Undecided };
            MonsterSnapshot monster = snapshot.Monster0;
            monster.Held = MonsterState.NoBuilding;
            monster.Grabbing = MonsterState.NoBuilding;
            MonsterSnapshot other = monster;
            snapshot.Monster1 = other;

            // Act & Assert
            monster.Weapon = (int)GroundItemKind.SnackMedium;
            snapshot.Monster0 = monster;
            Assert.IsFalse(NetProtocol.TrySanitize(ref snapshot, 10, 196f), "a snack in the hand");
            monster.Weapon = MonsterState.NoItem;
            monster.Pouch = (int)GroundItemKind.Hammer;
            snapshot.Monster0 = monster;
            Assert.IsFalse(NetProtocol.TrySanitize(ref snapshot, 10, 196f), "a weapon in the pouch");
            monster.Pouch = MonsterState.NoItem;
            monster.Weapon = (int)GroundItemKind.Hammer;
            snapshot.Monster0 = monster;
            Assert.IsTrue(NetProtocol.TrySanitize(ref snapshot, 10, 196f));
        }

        [Test]
        public void Sanitize_WeaponEvents_NeedAWeaponAndASaneFlight()
        {
            var swung = new SimEvent { Kind = SimEventKind.WeaponSwung, Other = -1, Size = (byte)GroundItemKind.Hammer };
            var broken = new SimEvent { Kind = SimEventKind.WeaponBroken, Other = -1, Size = (byte)GroundItemKind.WaterGun };
            var fired = new SimEvent { Kind = SimEventKind.WaterFired, Other = -1, Value = 0.3f };
            var landed = new SimEvent { Kind = SimEventKind.WaterLanded, Other = -1 };
            Assert.IsTrue(NetProtocol.TrySanitize(ref swung, 10, 0, 3));
            Assert.IsTrue(NetProtocol.TrySanitize(ref broken, 10, 0, 3));
            Assert.IsTrue(NetProtocol.TrySanitize(ref fired, 10, 0, 3));
            Assert.IsTrue(NetProtocol.TrySanitize(ref landed, 10, 0, 3));

            var snackBroken = new SimEvent { Kind = SimEventKind.WeaponBroken, Other = -1, Size = (byte)GroundItemKind.SnackSmall };
            var neverLands = new SimEvent { Kind = SimEventKind.WaterFired, Other = -1, Value = 0f };
            var snackEaten = new SimEvent { Kind = SimEventKind.SnackEaten, Other = -1, Size = (byte)GroundItemKind.Hammer };
            Assert.IsFalse(NetProtocol.TrySanitize(ref snackBroken, 10, 0, 3));
            Assert.IsFalse(NetProtocol.TrySanitize(ref neverLands, 10, 0, 3));
            Assert.IsFalse(NetProtocol.TrySanitize(ref snackEaten, 10, 0, 3));
        }

        [Test]
        public void Ai_EmptyHandAndAWeaponNear_GoesAndTakesIt()
        {
            // Arrange: the AI is slot 1, far from its foe, a hammer a short walk away on the open line.
            var brain = new AiBrain(Config.Ai, 1, 4242);
            Me.Position = new Vector2(-24f, 0f);
            Foe.Position = new Vector2(14f, 0f);
            Sim.SpawnGroundItem(GroundItemKind.Hammer, new Vector2(4f, 0f));

            // Act
            bool took = false;
            for (int i = 0; i < 200 && !took; i++)
            {
                MonsterInput ai = brain.Decide(Sim, Step);
                Sim.Tick(Step, default, in ai);
                took = Foe.Weapon == (int)GroundItemKind.Hammer;
            }

            // Assert
            Assert.IsTrue(took);
        }

        [Test]
        public void Ai_HammerInHandAndTheFoeNear_SwingsAndHits()
        {
            // Arrange
            var brain = new AiBrain(Config.Ai, 1, 4242);
            Foe.Position = new Vector2(14f, 0f);
            Sim.SpawnGroundItem(GroundItemKind.Hammer, Foe.Position);
            TickOnce();
            Assert.AreEqual((int)GroundItemKind.Hammer, Foe.Weapon);
            Me.Position = new Vector2(4f, 0f);
            float before = Me.Health;

            // Act
            bool hit = false;
            for (int i = 0; i < 150 && !hit; i++)
            {
                MonsterInput ai = brain.Decide(Sim, Step);
                Sim.Tick(Step, new MonsterInput { Aim = Foe.Position }, in ai);
                hit = Sim.Events.Any(e => e.Kind == SimEventKind.WeaponSwung && e.Other == 0);
                Sim.ClearEvents();
            }

            // Assert
            Assert.IsTrue(hit);
            Assert.Less(Me.Health, before);
        }

        [Test]
        public void Ai_WaterGunInHand_ShootsAtTheFoe()
        {
            // Arrange
            var brain = new AiBrain(Config.Ai, 1, 4242);
            Foe.Position = new Vector2(20f, 0f);
            Sim.SpawnGroundItem(GroundItemKind.WaterGun, Foe.Position);
            TickOnce();
            Me.Position = new Vector2(-10f, 0f);

            // Act
            int fired = 0;
            for (int i = 0; i < 150; i++)
            {
                MonsterInput ai = brain.Decide(Sim, Step);
                Sim.Tick(Step, new MonsterInput { Aim = Foe.Position }, in ai);
                fired += Sim.Events.Count(e => e.Kind == SimEventKind.WaterFired && e.Monster == 1);
                Sim.ClearEvents();
            }

            // Assert: three seconds at one shot per interval, give or take its aiming.
            Assert.GreaterOrEqual(fired, 3);
        }
    }
}
