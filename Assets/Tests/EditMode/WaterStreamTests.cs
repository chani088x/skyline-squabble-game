using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 112 (feedback 2026-12-06, item 5): the water gun's stream flies straight from the gun along the
    /// crosshair, toward the aim point at its height. It splashes on the first monster's body, standing building or
    /// ground it meets; past its range it is spent in the air. Buildings in the way still take it (story 101), and
    /// the computer opponent still hits with it.
    /// </summary>
    public sealed class WaterStreamTests : SimulationTestBase
    {
        /// <summary>The line the tests shoot along, east from <see cref="From"/>.</summary>
        const float Line = 12f;

        static readonly Vector2 From = new Vector2(-22f, Line);

        /// <summary>Somewhere no stream goes.</summary>
        static readonly Vector2 OutOfTheWay = new Vector2(0f, -20f);

        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        /// <summary>A new match of <paramref name="players"/> past its countdown, with these buildings (and their mirror images).</summary>
        void Arena(int players, params BuildingPlacement[] buildings)
        {
            var layout = new List<BuildingPlacement> { new BuildingPlacement(-22f, 22f, BuildingSize.Small) };
            layout.AddRange(buildings);
            Config.HalfLayout = layout.ToArray();
            Sim = new GameSimulation(Config, 12345, players);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Sim.ClearEvents();
            Me.Position = From;
            for (int slot = 1; slot < players; slot++)
            {
                Sim.Monsters[slot].Position = OutOfTheWay + new Vector2(slot * 6f, 0f);
            }

            Me.Weapon = (int)GroundItemKind.WaterGun;
            Me.WeaponUses = 3;
        }

        Vector3 Muzzle => new Vector3(Me.Position.x, Me.Height + Config.WaterMuzzleHeight, Me.Position.y);

        static MonsterInput SquirtAt(Vector3 point) => new MonsterInput { Action = true, Aim = new Vector2(point.x, point.z), AimHeight = point.y };

        /// <summary>The first monster presses this once, then everyone stands; every event until then.</summary>
        List<SimEvent> Squirt(MonsterInput press, float seconds = 1.5f)
        {
            var events = new List<SimEvent>();
            Sim.Tick(Step, in press, default);
            events.AddRange(Sim.Events);
            Sim.ClearEvents();
            for (int i = 0; i < Mathf.CeilToInt(seconds / Step); i++)
            {
                TickOnce();
                events.AddRange(Sim.Events);
                Sim.ClearEvents();
            }

            return events;
        }

        static SimEvent Single(List<SimEvent> events, SimEventKind kind)
        {
            SimEvent[] found = events.Where(e => e.Kind == kind).ToArray();
            Assert.AreEqual(1, found.Length, "one " + kind);
            return found[0];
        }

        [Test]
        public void Stream_AimedIntoTheAir_GoesStraightAlongTheCrosshairToItsRange()
        {
            // Arrange: the crosshair on a point in the air 20 m ahead, 4 m over the gun.
            Arena(2);
            Vector3 aim = new Vector3(From.x + 20f, Muzzle.y + 4f, Line);
            Vector3 end = Muzzle + ((aim - Muzzle).normalized * Config.WaterRange);

            // Act
            List<SimEvent> events = Squirt(SquirtAt(aim));

            // Assert: it heads on past the point, straight, to its range.
            SimEvent fired = Single(events, SimEventKind.WaterFired);
            Assert.AreEqual(0f, fired.Value3, 0.0001f, "no arc");
            Assert.AreEqual(end.x, fired.B.x, 0.05f);
            Assert.AreEqual(end.z, fired.B.y, 0.05f);
            Assert.AreEqual(end.y, fired.Value4, 0.05f, "as high as the line is there");
        }

        [Test]
        public void Stream_PastItsRange_IsSpentInTheAirAndHurtsNobody()
        {
            // Arrange: aimed level along the line; the foe stands on it, past the range.
            Arena(2);
            Foe.Position = new Vector2(From.x + Config.WaterRange + 4f, Line);
            Vector3 aim = new Vector3(From.x + 60f, Muzzle.y, Line);

            // Act
            List<SimEvent> events = Squirt(SquirtAt(aim));

            // Assert
            SimEvent landed = Single(events, SimEventKind.WaterLanded);
            Assert.AreEqual(-1, landed.Other);
            Assert.AreEqual(Config.MaxHealth, Foe.Health, "the foe past the range is not hurt");
            Assert.AreEqual(From.x + Config.WaterRange, landed.A.x, 0.05f, "it ends at its range");
            Assert.AreEqual(Muzzle.y, landed.Value2, 0.05f, "in the air, as high as it flew");
            Assert.AreEqual(1f, landed.Value3, "spent in the air");
        }

        [Test]
        public void Stream_TwoMonstersInLine_SplashesOnTheFirst()
        {
            // Arrange: the foe 12 m ahead, a third monster 22 m ahead behind it; the crosshair on the third.
            Arena(3);
            MonsterState third = Sim.Monsters[2];
            var foeAt = new Vector2(From.x + 12f, Line);
            Foe.Position = foeAt;
            third.Position = new Vector2(From.x + 22f, Line);
            Vector3 aim = new Vector3(third.Position.x, 4f, Line);

            // Act
            List<SimEvent> events = Squirt(SquirtAt(aim));

            // Assert
            SimEvent landed = Single(events, SimEventKind.WaterLanded);
            Assert.AreEqual(1, landed.Other, "the first in line takes it");
            Assert.AreEqual(Config.MaxHealth - Config.WaterDamage, Foe.Health, 0.001f);
            Assert.AreEqual(Config.MaxHealth, third.Health, "the one behind is not hurt");
            Assert.AreEqual(foeAt.x - (Config.MonsterRadius + Config.WaterStreamRadius), landed.A.x, 0.3f, "on the near side of its body, where it stood");
            Assert.AreEqual(0f, landed.Value3, "it splashed on something");
        }

        [Test]
        public void Stream_ABuildingInTheWay_TakesItAndTheFoeBehindIsNotHurt()
        {
            // Arrange: a large building on the line at x = 0; the foe behind it, the crosshair on the foe.
            Arena(2, new BuildingPlacement(0f, Line, BuildingSize.Large));
            Foe.Position = new Vector2(6f, Line);
            Vector3 aim = new Vector3(Foe.Position.x, 4f, Line);

            // Act
            List<SimEvent> events = Squirt(SquirtAt(aim));

            // Assert
            SimEvent landed = Single(events, SimEventKind.WaterLanded);
            float nearFace = -(Config.SpecOf(BuildingSize.Large).FootprintHalfSize + Config.ShotBlockPadding);
            Assert.AreEqual(nearFace, landed.A.x, 0.05f, "it splashes on the wall");
            Assert.Greater(landed.Value2, 0.5f, "up the wall");
            Assert.AreEqual(Config.MaxHealth, Foe.Health, "the foe behind is not hurt");
        }

        [Test]
        public void Stream_AimedAtTheGround_SplashesThere()
        {
            // Arrange: the crosshair on the ground 15 m ahead, nobody near.
            Arena(2);
            Vector3 aim = new Vector3(From.x + 15f, 0f, Line);

            // Act
            List<SimEvent> events = Squirt(SquirtAt(aim));

            // Assert
            SimEvent landed = Single(events, SimEventKind.WaterLanded);
            Assert.AreEqual(aim.x, landed.A.x, 0.05f);
            Assert.AreEqual(0f, landed.Value2, 0.05f, "on the ground");
            Assert.AreEqual(0f, landed.Value3, "not spent in the air");
        }

        [Test]
        public void Stream_AMonsterWalksIntoItsWay_SplashesOnIt()
        {
            // Arrange: aimed at the ground 25 m ahead; the foe steps onto the line 15 m ahead as it flies.
            Arena(2);
            Vector3 aim = new Vector3(From.x + 25f, 0f, Line);
            Sim.Tick(Step, SquirtAt(aim), default);
            Sim.ClearEvents();

            // Act
            Foe.Position = new Vector2(From.x + 15f, Line);
            var events = new List<SimEvent>();
            for (int i = 0; i < Mathf.CeilToInt(1f / Step); i++)
            {
                TickOnce();
                events.AddRange(Sim.Events);
                Sim.ClearEvents();
            }

            // Assert
            Assert.AreEqual(1, Single(events, SimEventKind.WaterLanded).Other);
            Assert.Less(Foe.Health, Config.MaxHealth);
        }

        [Test]
        public void Ai_WithTheWaterGun_HitsTheFoe()
        {
            // Arrange: the AI holds the gun, the player stands 18 m away in the open.
            Arena(2);
            var brain = new AiBrain(Config.Ai, 1, 7);
            Foe.Weapon = (int)GroundItemKind.WaterGun;
            Foe.WeaponUses = 3;
            Foe.Position = new Vector2(0f, -Line);
            int hits = 0;

            // Act
            for (int i = 0; i < Mathf.CeilToInt(3f / Step) && hits == 0; i++)
            {
                Me.Position = Foe.Position + new Vector2(-18f, 0f);
                MonsterInput decided = brain.Decide(Sim, Step);
                Sim.Tick(Step, default, in decided);
                hits += Sim.Events.Count(e => e.Kind == SimEventKind.WaterLanded && e.Other == 0);
                Sim.ClearEvents();
            }

            // Assert
            Assert.Greater(hits, 0, "the AI's stream lands on the player");
            Assert.Less(Me.Health, Config.MaxHealth);
        }
    }
}
