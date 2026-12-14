using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 095 (the hit-feel feedback "타격감이 없음"): a blow's hit event says what hit (a slap, a hammer, a water
    /// shot), so every screen shows it the same; a light blow turns the eyes into an X, a heavy one or a knockout
    /// into a swirl; the camera shakes harder the harder the blow.
    /// </summary>
    public sealed class HitFeelTests : SimulationTestBase
    {
        const float Lightest = 0.5f;
        const float Heaviest = 0.92f;
        const float FullDamage = 35f;
        const float Knockout = 1f;

        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        static MonsterInput ActAt(Vector2 aim) => new MonsterInput { Action = true, Aim = aim };

        void GiveWeapon(GroundItemKind kind)
        {
            Me.Position = Vector2.zero;
            Sim.SpawnGroundItem(kind, Vector2.zero);
            TickOnce();
            Assert.AreEqual((int)kind, Me.Weapon, "the fixture's weapon is in hand");
            Sim.ClearEvents();
        }

        SimEvent TheHit()
        {
            return Sim.Events.Single(e => e.Kind == SimEventKind.MonsterHit);
        }

        [Test]
        public void Slap_LandsOnTheFoe_TheHitSaysASlap()
        {
            // Arrange
            Me.Position = Vector2.zero;
            Foe.Position = new Vector2(Config.SlapRange - 0.5f, 0f);
            Me.SlapCooldown = 0f;

            // Act
            TickOnce(new MonsterInput { Slap = true, Aim = Foe.Position });

            // Assert
            SimEvent hit = TheHit();
            Assert.AreEqual(1, hit.Monster);
            Assert.AreEqual((byte)HitKind.Slap, hit.Size);
        }

        [Test]
        public void Hammer_LandsOnTheFoe_TheHitSaysAHammer()
        {
            // Arrange
            GiveWeapon(GroundItemKind.Hammer);
            Foe.Position = new Vector2(Config.HammerRange - 2f, 0f);

            // Act
            TickOnce(ActAt(Foe.Position));

            // Assert
            Assert.AreEqual((byte)HitKind.Hammer, TheHit().Size);
        }

        [Test]
        public void Water_ShotLandsOnTheFoe_TheHitSaysWater()
        {
            // Arrange
            GiveWeapon(GroundItemKind.WaterGun);
            Foe.Position = new Vector2(20f, 0f);

            // Act
            TickOnce(ActAt(Foe.Position));
            SimEvent fired = Sim.Events.Single(e => e.Kind == SimEventKind.WaterFired);
            RunSeconds(fired.Value + Step);

            // Assert
            Assert.AreEqual((byte)HitKind.Water, TheHit().Size);
        }

        [Test]
        public void FaceFor_LightBlows_ShowTheCross()
        {
            // Arrange
            HitKind[] light = { HitKind.Slap, HitKind.Water, HitKind.Shell, HitKind.Other };

            // Act
            HitFace[] faces = light.Select(kind => HitFeel.FaceFor(kind, false)).ToArray();

            // Assert
            CollectionAssert.AreEqual(new[] { HitFace.Cross, HitFace.Cross, HitFace.Cross, HitFace.Cross }, faces);
        }

        [Test]
        public void FaceFor_HeavyBlows_ShowTheSwirl()
        {
            // Arrange
            HitKind[] heavy = { HitKind.Hammer, HitKind.Building, HitKind.Wheel };

            // Act
            HitFace[] faces = heavy.Select(kind => HitFeel.FaceFor(kind, false)).ToArray();

            // Assert
            CollectionAssert.AreEqual(new[] { HitFace.Swirl, HitFace.Swirl, HitFace.Swirl }, faces);
        }

        [Test]
        public void FaceFor_TheBlowThatEndsTheRound_ShowsTheSwirl()
        {
            // Act
            HitFace face = HitFeel.FaceFor(HitKind.Slap, true);

            // Assert
            Assert.AreEqual(HitFace.Swirl, face);
        }

        [Test]
        public void Shake_HarderBlows_ShakeHarder()
        {
            // Arrange: a slap (7), a hammer (14), a large building (36).
            float[] damages = { 7f, 14f, 36f };

            // Act
            float[] shakes = damages.Select(damage => HitFeel.Shake(damage, false, Lightest, Heaviest, FullDamage, Knockout)).ToArray();

            // Assert
            Assert.Greater(shakes[0], Lightest, "a slap shakes more than the lightest graze");
            Assert.Greater(shakes[1], shakes[0]);
            Assert.Greater(shakes[2], shakes[1]);
            Assert.AreEqual(Heaviest, shakes[2], 0.001f, "full damage or more shakes the most a blow can");
        }

        [Test]
        public void Shake_TheBlowThatEndsTheRound_IsTheHardest()
        {
            // Act
            float knockout = HitFeel.Shake(7f, true, Lightest, Heaviest, FullDamage, Knockout);
            float heaviest = HitFeel.Shake(100f, false, Lightest, Heaviest, FullDamage, Knockout);

            // Assert
            Assert.AreEqual(Knockout, knockout, 0.001f);
            Assert.Greater(knockout, heaviest);
        }
    }
}
