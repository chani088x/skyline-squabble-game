using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 101 ("뽑힌 건물이 세워진 건물하고 충돌하지 않고 관통된다. 다른 공격들도 똑같다"): a thrown building, a
    /// water shot and a shell stop at the first standing building in their way and burst there; a slap or a hammer
    /// with a building in between misses. Each test builds its own arena of a few buildings on one line, so where
    /// the wall stands is exact.
    /// </summary>
    public sealed class BlockedByBuildingsTests : SimulationTestBase
    {
        /// <summary>The line the buildings of a test stand on (its mirror, at -Line, stays out of the way).</summary>
        const float Line = 12f;

        /// <summary>Where the thrower stands, on the line, west of the wall at x = 0.</summary>
        static readonly Vector2 ThrowFrom = new Vector2(-10f, Line);

        /// <summary>Behind the wall, on the line: where a throw or shot is aimed.</summary>
        static readonly Vector2 BehindTheWall = new Vector2(12f, Line);

        /// <summary>Somewhere no test hits.</summary>
        static readonly Vector2 OutOfTheWay = new Vector2(22f, 0f);

        /// <summary>The building in hand stands first in every arena; the one in the way second.</summary>
        const int Held = 0;
        const int Wall = 1;

        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        /// <summary>A new match on an arena of these buildings (and their mirror images), past its countdown.</summary>
        void Arena(BuildingSize wall, float wallX = 0f)
        {
            Config.HalfLayout = new[]
            {
                new BuildingPlacement(-22f, Line, BuildingSize.Small),
                new BuildingPlacement(wallX, Line, wall)
            };
            Sim = new GameSimulation(Config);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Sim.ClearEvents();
            Foe.Position = OutOfTheWay;
        }

        void HoldBuilding(MonsterState monster)
        {
            Sim.Buildings[Held].Phase = BuildingPhase.Held;
            monster.HeldBuilding = Held;
        }

        void HoldWeapon(MonsterState monster, GroundItemKind kind)
        {
            monster.Weapon = (int)kind;
            monster.WeaponUses = 3;
        }

        void HoldTank(MonsterState monster)
        {
            Sim.SetTankCount(1);
            var tank = new TankState { Position = new Vector3(OutOfTheWay.x, 1f, -OutOfTheWay.x) };
            Sim.SetTank(0, in tank);
            monster.HeldTank = 0;
            monster.TankShots = 3;
        }

        /// <summary>The first monster presses this once, then everyone stands; every event until then.</summary>
        List<SimEvent> Act(MonsterInput press, float seconds = 3f)
        {
            var events = new List<SimEvent>();
            Sim.Tick(Step, in press, default);
            events.AddRange(Sim.Events);
            Sim.ClearEvents();
            int steps = Mathf.CeilToInt(seconds / Step);
            for (int i = 0; i < steps; i++)
            {
                TickOnce();
                events.AddRange(Sim.Events);
                Sim.ClearEvents();
            }

            return events;
        }

        static MonsterInput ActAt(Vector2 aim) => new MonsterInput { Action = true, Aim = aim };

        static SimEvent Single(List<SimEvent> events, SimEventKind kind)
        {
            SimEvent[] found = events.Where(e => e.Kind == kind).ToArray();
            Assert.AreEqual(1, found.Length, "one " + kind);
            return found[0];
        }

        static bool Broke(List<SimEvent> events, int building)
        {
            return events.Any(e => e.Kind == SimEventKind.BuildingBroken && e.Building == building);
        }

        float NearFace(BuildingSize size, float padding)
        {
            return -(Config.SpecOf(size).FootprintHalfSize + padding);
        }

        // ---- thrown buildings

        [Test]
        public void Throw_IntoAWall_BurstsAtItAndBreaksIt()
        {
            // Arrange
            Arena(BuildingSize.Large);
            Me.Position = ThrowFrom;
            HoldBuilding(Me);

            // Act
            List<SimEvent> events = Act(ActAt(BehindTheWall));

            // Assert
            SimEvent landed = Single(events, SimEventKind.ThrowLanded);
            Assert.AreEqual(NearFace(BuildingSize.Large, Config.ThrowBlockPadding), landed.A.x, 0.05f, "it bursts at the near wall, not behind it");
            Assert.AreEqual(Line, landed.A.y, 0.05f);
            Assert.That(landed.Value2, Is.InRange(0.5f, Config.SpecOf(BuildingSize.Large).Height + Config.ThrowBlockPadding), "up the wall");
            Assert.IsTrue(Broke(events, Wall), "the wall it ran into breaks");
            Assert.AreEqual(BuildingPhase.Regrowing, Sim.Buildings[Wall].Phase);
        }

        [Test]
        public void Throw_AtAFoeBehindAWall_DoesNotReachIt()
        {
            // Arrange
            Arena(BuildingSize.Large);
            Me.Position = ThrowFrom;
            Foe.Position = BehindTheWall;
            HoldBuilding(Me);

            // Act
            Act(ActAt(BehindTheWall));

            // Assert
            Assert.AreEqual(Config.MaxHealth, Foe.Health, "the wall took the throw");
        }

        [Test]
        public void Throw_IntoATower_BurstsAtItAndTheTowerStands()
        {
            // Arrange: a tower's footprint is 14 m across; the thrower stands clear of it.
            Arena(BuildingSize.Huge);
            Me.Position = new Vector2(-14f, Line);
            HoldBuilding(Me);

            // Act
            List<SimEvent> events = Act(ActAt(new Vector2(14f, Line)));

            // Assert
            SimEvent landed = Single(events, SimEventKind.ThrowLanded);
            Assert.AreEqual(NearFace(BuildingSize.Huge, Config.ThrowBlockPadding), landed.A.x, 0.05f, "it bursts at the tower");
            Assert.IsFalse(Broke(events, Wall), "a tower stands through it");
            Assert.AreEqual(BuildingPhase.Standing, Sim.Buildings[Wall].Phase);
        }

        [Test]
        public void Throw_HighOverALowBuilding_PassesOverAndLandsWhereAimed()
        {
            // Arrange: the small building is 3.4 m high; the throw is over 10 m up as it passes.
            Arena(BuildingSize.Small);
            Me.Position = ThrowFrom;
            HoldBuilding(Me);

            // Act
            List<SimEvent> events = Act(ActAt(BehindTheWall));

            // Assert
            SimEvent landed = Single(events, SimEventKind.ThrowLanded);
            Assert.AreEqual(BehindTheWall.x, landed.A.x, 0.05f);
            Assert.AreEqual(BehindTheWall.y, landed.A.y, 0.05f);
            Assert.AreEqual(0f, landed.Value2, 0.001f, "on the ground");
            Assert.AreEqual(BuildingPhase.Standing, Sim.Buildings[Wall].Phase);
        }

        [Test]
        public void Throw_IntoAWall_FallsUnderTheOneGravityAndIsAnnouncedEndingThere()
        {
            // Arrange
            Arena(BuildingSize.Large);
            Me.Position = ThrowFrom;
            HoldBuilding(Me);

            // Act
            Sim.Tick(Step, ActAt(BehindTheWall), default);
            ThrowState flight = Sim.Throws[0];
            SimEvent started = Sim.Events.Single(e => e.Kind == SimEventKind.ThrowStarted);

            // Assert: cut short at the wall, it still falls as every throw does (story 100).
            float step = flight.Duration * 0.25f;
            float fall = -(flight.At(0.25f).y - (2f * flight.At(0.5f).y) + flight.At(0.75f).y) / (step * step);
            Assert.AreEqual(Wall, flight.Blocker);
            Assert.AreEqual(Config.ThrowGravity, fall, Config.ThrowGravity * 0.01f);
            Assert.AreEqual(NearFace(BuildingSize.Large, Config.ThrowBlockPadding), flight.Target.x, 0.05f);
            Assert.Greater(flight.EndHeight, 0.5f);
            Assert.AreEqual(flight.Target, started.B, "guests draw it ending at the wall");
            Assert.AreEqual(flight.EndHeight, started.Value4, 0.0001f);
            Assert.AreEqual(flight.Duration, started.Value, 0.0001f);
            Assert.AreEqual(flight.ArcHeight, started.Value3, 0.0001f);
        }

        // ---- water and shells

        [Test]
        public void Water_IntoAWall_SplashesThereHurtsWhoIsNearAndTheWallStands()
        {
            // Arrange: the foe stands by the wall's near side, just off the stream's way (story 112: a body on the way
            // takes the stream itself).
            Arena(BuildingSize.Large);
            Me.Position = ThrowFrom;
            Foe.Position = new Vector2(-4f, Line + 2.8f);
            HoldWeapon(Me, GroundItemKind.WaterGun);

            // Act
            List<SimEvent> events = Act(ActAt(BehindTheWall), 2f);

            // Assert
            SimEvent landed = Single(events, SimEventKind.WaterLanded);
            Assert.AreEqual(NearFace(BuildingSize.Large, Config.ShotBlockPadding), landed.A.x, 0.05f, "it splashes at the wall");
            Assert.Greater(landed.Value2, 0.5f, "up the wall");
            Assert.Less(Foe.Health, Config.MaxHealth, "the one at the foot of the wall is hit");
            Assert.AreEqual(BuildingPhase.Standing, Sim.Buildings[Wall].Phase, "water leaves a building standing");
        }

        [Test]
        public void Shell_IntoALargeBuilding_BurstsThereAndItStands()
        {
            // Arrange
            Arena(BuildingSize.Large);
            Me.Position = ThrowFrom;
            Foe.Position = new Vector2(-4.6f, Line);
            HoldTank(Me);

            // Act
            List<SimEvent> events = Act(ActAt(BehindTheWall), 2f);

            // Assert
            SimEvent landed = Single(events, SimEventKind.ShotLanded);
            Assert.AreEqual(NearFace(BuildingSize.Large, Config.ShotBlockPadding), landed.A.x, 0.05f, "it bursts at the wall");
            Assert.Less(Foe.Health, Config.MaxHealth, "the one at the foot of the wall is hit");
            Assert.IsFalse(Broke(events, Wall), "a large building stands");
        }

        [Test]
        public void Shell_OntoASmallBuilding_BreaksIt()
        {
            // Arrange: aimed just past a small building, the shell comes down on its roof.
            Arena(BuildingSize.Small);
            Me.Position = ThrowFrom;
            HoldTank(Me);

            // Act
            List<SimEvent> events = Act(ActAt(new Vector2(4f, Line)), 2f);

            // Assert
            SimEvent landed = Single(events, SimEventKind.ShotLanded);
            float half = Config.SpecOf(BuildingSize.Small).FootprintHalfSize + Config.ShotBlockPadding;
            Assert.That(landed.A.x, Is.InRange(-half, half), "on the roof");
            Assert.IsTrue(Broke(events, Wall), "a small building breaks");
        }

        [Test]
        public void DefenceShell_RunsIntoABuildingAndBreaksOnlyASmallOne()
        {
            // Arrange: a patrol tank's shell, on the host, as the defence force fires it.
            Arena(BuildingSize.Large);
            FlightPath open = FlightPath.Open(ThrowFrom, BehindTheWall, 3f, 0.15f, Config.TankShotArcHeight, 1f);

            // Act
            FlightPath path = Sim.StopAtBuildings(in open, Config.ShotBlockPadding);
            bool largeBroke = Sim.BreakByShell(Wall);
            bool smallBroke = Sim.BreakByShell(Held);

            // Assert
            Assert.AreEqual(Wall, path.Blocker);
            Assert.AreEqual(NearFace(BuildingSize.Large, Config.ShotBlockPadding), path.Target.x, 0.05f);
            Assert.IsFalse(largeBroke, "a large building stands");
            Assert.AreEqual(BuildingPhase.Standing, Sim.Buildings[Wall].Phase);
            Assert.IsTrue(smallBroke, "a small one breaks");
            Assert.AreEqual(BuildingPhase.Regrowing, Sim.Buildings[Held].Phase);
        }

        [Test]
        public void DefenceShell_IntoATower_LeavesItStanding()
        {
            Arena(BuildingSize.Huge);
            Assert.IsFalse(Sim.BreakByShell(Wall));
            Assert.AreEqual(BuildingPhase.Standing, Sim.Buildings[Wall].Phase);
        }

        // ---- slaps and the hammer

        /// <summary>Two monsters either side of a medium building, near enough to slap but for it.</summary>
        void FaceOffAcross()
        {
            Config.SlapRange = 9f;
            Arena(BuildingSize.Medium);
            Me.Position = new Vector2(-4.3f, Line);
            Foe.Position = new Vector2(4.3f, Line);
        }

        [Test]
        public void Slap_WithABuildingBetween_Misses()
        {
            // Arrange
            FaceOffAcross();

            // Act
            List<SimEvent> events = Act(new MonsterInput { Slap = true, Aim = Foe.Position }, 0.2f);

            // Assert
            Assert.IsFalse(events.Any(e => e.Kind == SimEventKind.Slapped), "no slap lands");
            Assert.IsTrue(events.Any(e => e.Kind == SimEventKind.SlapMissed), "it swings at the air");
            Assert.AreEqual(Config.MaxHealth, Foe.Health);
        }

        [Test]
        public void Slap_WithNothingBetween_Lands()
        {
            // Arrange: the same two, the building gone.
            FaceOffAcross();
            Sim.Buildings[Wall].Phase = BuildingPhase.Regrowing;
            Sim.Buildings[Wall].RegrowTimer = 100f;

            // Act
            List<SimEvent> events = Act(new MonsterInput { Slap = true, Aim = Foe.Position }, 0.2f);

            // Assert
            Assert.IsTrue(events.Any(e => e.Kind == SimEventKind.Slapped));
            Assert.Less(Foe.Health, Config.MaxHealth);
        }

        [Test]
        public void Hammer_WithABuildingBetween_Misses()
        {
            // Arrange
            FaceOffAcross();
            HoldWeapon(Me, GroundItemKind.Hammer);

            // Act
            List<SimEvent> events = Act(ActAt(Foe.Position), 0.2f);

            // Assert
            SimEvent swung = Single(events, SimEventKind.WeaponSwung);
            Assert.AreEqual(-1, swung.Other, "it hits nobody");
            Assert.AreEqual(Config.MaxHealth, Foe.Health);
        }

        // ---- the computer opponent

        [Test]
        public void Ai_WithAWallBetween_DoesNotThrowAtIt()
        {
            // Arrange: the computer opponent holds a building, its foe behind a large one in range.
            Arena(BuildingSize.Large);
            MonsterState ai = Sim.Monsters[1];
            MonsterState human = Sim.Monsters[0];
            ai.Position = ThrowFrom;
            human.Position = BehindTheWall;
            HoldBuilding(ai);
            var brain = new AiBrain(Config.Ai, 1, 4242);

            // Act
            bool threw = false;
            for (int i = 0; i < 40 && !threw; i++)
            {
                MonsterInput decision = brain.Decide(Sim, Step);
                threw = decision.Action;
            }

            // Assert
            Assert.IsFalse(threw, "it does not throw into the wall");
            Assert.AreNotEqual(AiBrain.Goal.Aim, brain.CurrentGoal);
        }

        [Test]
        public void Ai_WithTheWayClear_Aims()
        {
            // Arrange: the same, the wall gone.
            Arena(BuildingSize.Large);
            Sim.Buildings[Wall].Phase = BuildingPhase.Regrowing;
            Sim.Buildings[Wall].RegrowTimer = 100f;
            MonsterState ai = Sim.Monsters[1];
            Sim.Monsters[0].Position = BehindTheWall;
            ai.Position = ThrowFrom;
            HoldBuilding(ai);
            var brain = new AiBrain(Config.Ai, 1, 4242);

            // Act
            brain.Decide(Sim, Step);

            // Assert
            Assert.AreEqual(AiBrain.Goal.Aim, brain.CurrentGoal);
        }

        // ---- the path itself

        [Test]
        public void Contact_LowPathIntoTheSide_TouchesAtTheWall()
        {
            // A path sloping down from 5 m to the ground, into a 10 m box whose near face is at x = 8.
            FlightPath path = FlightPath.Open(Vector2.zero, new Vector2(20f, 0f), 5f, 0f, 0f, 1f);
            Assert.IsTrue(FlightBlocking.Contact(in path, new Vector2(10f, 0f), 2f, 10f, out float progress));
            Assert.AreEqual(0.4f, progress, 0.0001f);
        }

        [Test]
        public void Contact_HighPathOverTheEdge_ComesDownOnTheRoof()
        {
            // Over the near edge at 6.3 m, it comes down to the 3.9 m roof before the far edge.
            FlightPath path = FlightPath.Open(Vector2.zero, new Vector2(14f, 0f), 5f, 0f, 4f, 1f);
            Assert.IsTrue(FlightBlocking.Contact(in path, new Vector2(10f, 0f), 2.5f, 3.9f, out float progress));
            Assert.AreEqual(3.9f, path.At(progress).y, 0.001f, "on the roof");
            Assert.That(path.At(progress).x, Is.InRange(7.5f, 12.5f));
        }

        [Test]
        public void Contact_PathHighOverTheWholeBuilding_PassesIt()
        {
            FlightPath path = FlightPath.Open(Vector2.zero, new Vector2(30f, 0f), 20f, 0f, 10f, 1f);
            Assert.IsFalse(FlightBlocking.Contact(in path, new Vector2(10f, 0f), 2f, 6f, out float _));
        }

        [Test]
        public void Contact_PathStartingInsideTheFootprint_IsNotBlockedByIt()
        {
            FlightPath path = FlightPath.Open(new Vector2(9.5f, 0f), new Vector2(30f, 0f), 2f, 0f, 1f, 1f);
            Assert.IsFalse(FlightBlocking.Contact(in path, new Vector2(10f, 0f), 2f, 10f, out float _));
        }

        [Test]
        public void CutAt_EndsWhereItTouchedOnTheSameArc()
        {
            // Arrange
            FlightPath path = FlightPath.Open(Vector2.zero, new Vector2(40f, 10f), 11f, 0f, 9f, 1.2f);

            // Act
            FlightPath cut = FlightBlocking.CutAt(in path, 0.6f, 3);

            // Assert: the same points in the same seconds, so the same fall.
            Assert.AreEqual(3, cut.Blocker);
            Assert.AreEqual(path.Duration * 0.6f, cut.Duration, 0.0001f);
            for (float t = 0f; t <= cut.Duration; t += 0.1f)
            {
                Vector3 before = path.At(t / path.Duration);
                Vector3 after = cut.At(t / cut.Duration);
                Assert.AreEqual(before.x, after.x, 0.001f);
                Assert.AreEqual(before.y, after.y, 0.001f);
                Assert.AreEqual(before.z, after.z, 0.001f);
            }

            Assert.AreEqual(path.At(0.6f).y, cut.EndHeight, 0.001f);
        }

        [Test]
        public void Raycast_StopsAtAStandingBuildingsWall_AndPassesABrokenOne()
        {
            // Arrange
            Arena(BuildingSize.Large);
            var eye = new Vector3(-10f, 5f, Line);
            BuildingPlacement[] layout = Config.BuildLayout();

            // Act
            bool standing = FlightBlocking.Raycast(eye, Vector3.right, 100f, layout, Config, i => Sim.Buildings[i].Phase == BuildingPhase.Standing, out float distance);
            Sim.Buildings[Wall].Phase = BuildingPhase.Regrowing;
            bool broken = FlightBlocking.Raycast(eye, Vector3.right, 100f, layout, Config, i => Sim.Buildings[i].Phase == BuildingPhase.Standing, out float _);

            // Assert
            Assert.IsTrue(standing);
            Assert.AreEqual(10f - Config.SpecOf(BuildingSize.Large).FootprintHalfSize, distance, 0.001f);
            Assert.IsFalse(broken);
        }
    }
}
