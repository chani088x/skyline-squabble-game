using System.Linq;
using NUnit.Framework;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    public sealed class CityTests
    {
        const float Step = 0.02f;

        GameConfig _config;

        CityLayout City => _config.City;

        [SetUp]
        public void CreateConfig()
        {
            _config = ScriptableObject.CreateInstance<GameConfig>();
        }

        [TearDown]
        public void DestroyConfig()
        {
            Object.DestroyImmediate(_config);
        }

        GameSimulation StartMatch()
        {
            var sim = new GameSimulation(_config);
            Assert.IsTrue(sim.BeginMatch());
            MonsterInput none = default;
            sim.Tick(_config.CountdownSeconds + Step, in none, in none);
            Assert.AreEqual(MatchPhase.Fighting, sim.Phase);
            return sim;
        }

        [Test]
        public void SameSeed_BuildsTheSameCity()
        {
            var first = new CityLayout(123);
            var second = new CityLayout(123);
            Assert.AreEqual(first.Buildings.Length, second.Buildings.Length);
            for (int i = 0; i < first.Buildings.Length; i++)
            {
                Assert.AreEqual(first.Buildings[i].Position, second.Buildings[i].Position);
                Assert.AreEqual(first.Buildings[i].Size, second.Buildings[i].Size);
                Assert.AreEqual(first.Buildings[i].Variant, second.Buildings[i].Variant);
            }

            Assert.AreEqual(first.Blockers.Length, second.Blockers.Length);
        }

        [Test]
        public void City_HasEveryDistrict()
        {
            var seen = new System.Collections.Generic.HashSet<DistrictKind>();
            for (int j = 0; j < CityLayout.BlocksPerSide; j++)
            {
                for (int i = 0; i < CityLayout.BlocksPerSide; i++)
                {
                    seen.Add(City.DistrictAt(i, j));
                }
            }

            Assert.AreEqual(6, seen.Count);
        }

        [Test]
        public void Buildings_AreManyAndStayOffTheRoads()
        {
            Assert.GreaterOrEqual(City.Buildings.Length, 250);
            Assert.Less(City.Buildings.Length, short.MaxValue);
            foreach (BuildingPlacement building in City.Buildings)
            {
                float half = _config.SpecOf(building.Size).FootprintHalfSize;
                Assert.Greater(Mathf.Abs(building.Position.x - CityLayout.NearestRoad(building.Position.x)), half + (CityLayout.RoadWidth * 0.5f) - 0.01f);
                Assert.Greater(Mathf.Abs(building.Position.y - CityLayout.NearestRoad(building.Position.y)), half + (CityLayout.RoadWidth * 0.5f) - 0.01f);
            }
        }

        [Test]
        public void Buildings_DoNotOverlapEachOther()
        {
            BuildingPlacement[] all = City.Buildings;
            for (int a = 0; a < all.Length; a++)
            {
                float halfA = _config.SpecOf(all[a].Size).FootprintHalfSize;
                for (int b = a + 1; b < all.Length; b++)
                {
                    float halfB = _config.SpecOf(all[b].Size).FootprintHalfSize;
                    Vector2 delta = all[a].Position - all[b].Position;
                    Assert.IsTrue(Mathf.Abs(delta.x) >= halfA + halfB || Mathf.Abs(delta.y) >= halfA + halfB, "Buildings " + a + " and " + b + " overlap");
                }
            }
        }

        [Test]
        public void SpawnPoints_AreRoadIntersectionsClearOfEverything()
        {
            Assert.GreaterOrEqual(City.SpawnPoints.Length, 16);
            foreach (Vector2 spawn in City.SpawnPoints)
            {
                Assert.AreEqual(CityLayout.NearestRoad(spawn.x), spawn.x, 0.01f);
                Assert.AreEqual(CityLayout.NearestRoad(spawn.y), spawn.y, 0.01f);
                foreach (BuildingPlacement building in City.Buildings)
                {
                    float half = _config.SpecOf(building.Size).FootprintHalfSize;
                    Assert.Greater(CollisionMath.DistanceToSquare(spawn, building.Position, half), _config.MonsterRadius, "Spawn " + spawn + " touches a building");
                }

                foreach (StaticBlocker blocker in City.Blockers)
                {
                    bool overlaps = Mathf.Abs(spawn.x - blocker.Center.x) < blocker.HalfSize.x + _config.MonsterRadius
                        && Mathf.Abs(spawn.y - blocker.Center.y) < blocker.HalfSize.y + _config.MonsterRadius;
                    Assert.IsFalse(overlaps, "Spawn " + spawn + " touches a blocker");
                }
            }
        }

        [Test]
        public void Spawns_DifferEachMatchAndKeepTheirDistance()
        {
            var seen = new System.Collections.Generic.HashSet<Vector2>();
            GameSimulation sim = new GameSimulation(_config, 99);
            for (int match = 0; match < 60; match++)
            {
                Assert.IsTrue(sim.BeginMatch());
                MonsterState first = sim.Monsters[0];
                MonsterState second = sim.Monsters[1];
                CollectionAssert.Contains(City.SpawnPoints, first.Position);
                CollectionAssert.Contains(City.SpawnPoints, second.Position);
                float separation = (first.Position - second.Position).magnitude;
                Assert.GreaterOrEqual(separation, _config.SpawnMinSeparation - 0.01f);
                Assert.LessOrEqual(separation, _config.SpawnMaxSeparation + 0.01f);
                Assert.Greater(Vector2.Dot(first.Facing, (second.Position - first.Position).normalized), 0.99f);
                seen.Add(first.Position);

                MonsterInput none = default;
                sim.Tick(_config.CountdownSeconds + Step, in none, in none);
                sim.Monsters[1].Health = 0f;
                sim.Tick(Step, in none, in none);
                sim.ClearEvents();
                Assert.AreEqual(MatchPhase.Finished, sim.Phase);
            }

            Assert.GreaterOrEqual(seen.Count, 15, "Rematches should start from many different places");
        }

        [Test]
        public void BiggerMonster_StillFitsTheRoads()
        {
            Assert.AreEqual(2f, _config.MonsterScale);
            Assert.AreEqual(3f, _config.MonsterRadius);
            Assert.Less(_config.MonsterRadius, CityLayout.RoadWidth * 0.5f);
            Assert.Greater(_config.SlapRange, _config.MonsterRadius * 2f);
        }

        [Test]
        public void Skyscrapers_BlockMonsters()
        {
            StaticBlocker tower = City.Blockers.First(b => b.Kind == BlockerKind.Skyscraper);
            GameSimulation sim = StartMatch();
            MonsterState monster = sim.Monsters[0];
            monster.Position = tower.Center + new Vector2(tower.HalfSize.x + 6f, 0f);
            var input = new MonsterInput { Move = Vector2.left, Aim = tower.Center };
            MonsterInput none = default;
            for (int i = 0; i < 100; i++)
            {
                sim.Tick(Step, in input, in none);
            }

            Assert.GreaterOrEqual(monster.Position.x - tower.Center.x, tower.HalfSize.x + _config.MonsterRadius - 0.01f);
        }

        [Test]
        public void Monster_CannotLeaveTheCity()
        {
            GameSimulation sim = StartMatch();
            MonsterState monster = sim.Monsters[0];
            monster.Position = new Vector2(190f, 190f);
            var input = new MonsterInput { Move = new Vector2(1f, 1f).normalized, Aim = Vector2.zero };
            MonsterInput none = default;
            for (int i = 0; i < 200; i++)
            {
                sim.Tick(Step, in input, in none);
            }

            float limit = _config.ArenaHalfSize - _config.MonsterRadius;
            Assert.LessOrEqual(monster.Position.x, limit + 0.001f);
            Assert.LessOrEqual(monster.Position.y, limit + 0.001f);
        }

        [Test]
        public void Grab_PrefersTheBuildingBeingLookedAt()
        {
            var layout = new[]
            {
                new BuildingPlacement(-5f, 0f, BuildingSize.Small),
                new BuildingPlacement(5f, 0f, BuildingSize.Small)
            };
            int chosen = GrabTargeting.Find(new Vector2(-0.5f, 0f), new Vector2(5f, 0f), 10f, _config.GrabAimSlack, layout, _config, _ => true);
            Assert.AreEqual(1, chosen, "The building under the crosshair should win over the slightly nearer one");
            Assert.AreEqual(-1, GrabTargeting.Find(new Vector2(40f, 40f), Vector2.zero, 4f, _config.GrabAimSlack, layout, _config, _ => true));
        }

        [Test]
        public void Router_ReachesAnyBuildingFromASpawn()
        {
            MonsterInput none = default;
            int count = City.Buildings.Length;
            for (int index = 0; index < count; index += 15)
            {
                // A fresh match each time: one 150-second match cannot cover every long walk.
                GameSimulation sim = StartMatch();
                MonsterState walker = sim.Monsters[0];
                BuildingState building = sim.Buildings[index];
                float reach = _config.MonsterRadius + _config.GrabReach;
                float half = _config.SpecOf(building.Size).FootprintHalfSize;
                bool arrived = false;
                for (int i = 0; i < 2500 && !arrived; i++)
                {
                    Vector2 waypoint = CityRouter.NextWaypoint(City, walker.Position, building.Position);
                    var input = new MonsterInput { Move = (waypoint - walker.Position).normalized, Aim = building.Position };
                    sim.Tick(Step, in input, in none);
                    sim.ClearEvents();
                    arrived = CollisionMath.DistanceToSquare(walker.Position, building.Position, half) <= reach;
                }

                Assert.IsTrue(arrived, "Could not reach building " + building.Index + " at " + building.Position + ", stopped at " + walker.Position);
            }
        }

        // 2026-12-02: beside the Ferris wheel, 13 m into its block, the AI went back and forth at 6-7 m from the
        // road: past 6 m the road was "too far" to head straight on, and off the road the router sent it back.
        [TestCase(106.5f, 80f, 113f, 80f)]
        [TestCase(133.5f, 80f, 127f, 80f)]
        [TestCase(-33.5f, 12f, -45f, 2f)]
        public void Router_InTheTargetsBlock_GoesStraightToIt(float fromX, float fromZ, float toX, float toZ)
        {
            // Arrange
            var from = new Vector2(fromX, fromZ);
            var to = new Vector2(toX, toZ);

            // Act
            Vector2 waypoint = CityRouter.NextWaypoint(City, from, to);

            // Assert
            Assert.AreEqual(to, waypoint);
        }

        [Test]
        public void Router_FromTheRoad_ReachesAPointDeepInABlock()
        {
            // Arrange: the wheel's boarding spot, 13 m off the road west of it.
            GameSimulation sim = StartMatch();
            MonsterState walker = sim.Monsters[0];
            MonsterInput none = default;
            Vector2 spot = CityLayout.FerrisWheelCenter + new Vector2(-(_config.WheelStandHalfWidth + _config.MonsterRadius + 0.5f), 0f);
            walker.Position = new Vector2(CityLayout.NearestRoad(spot.x), spot.y - 12f);
            bool arrived = false;

            // Act
            for (int i = 0; i < 600 && !arrived; i++)
            {
                Vector2 waypoint = CityRouter.NextWaypoint(City, walker.Position, spot);
                var input = new MonsterInput { Move = (waypoint - walker.Position).normalized, Aim = spot };
                sim.Tick(Step, in input, in none);
                sim.ClearEvents();
                arrived = (walker.Position - spot).magnitude <= 2f;
            }

            // Assert
            Assert.IsTrue(arrived, "stopped at " + walker.Position + ", the spot " + spot);
        }

        [Test]
        public void Ai_FindsAndDefeatsAnIdlePlayerAcrossTheCity()
        {
            GameSimulation sim = StartMatch();
            var brain = new AiBrain(_config.Ai, 1, 777);
            MonsterInput none = default;
            int throws = 0;
            int steps = Mathf.CeilToInt(_config.MatchSeconds / Step);
            for (int i = 0; i < steps && sim.Phase == MatchPhase.Fighting; i++)
            {
                MonsterInput ai = brain.Decide(sim, Step);
                sim.Tick(Step, in none, in ai);
                throws += sim.Events.Count(e => e.Kind == SimEventKind.ThrowStarted);
                sim.ClearEvents();
            }

            Assert.Greater(throws, 0, "AI should throw at least once");
            Assert.AreEqual(MatchPhase.Finished, sim.Phase);
            Assert.AreEqual(1, sim.Winner);
        }

        [Test]
        public void Ai_KeepsThrowingWhenThePlayerRunsAround()
        {
            GameSimulation sim = StartMatch();
            var brain = new AiBrain(_config.Ai, 1, 321);
            int throws = 0;
            float maxIdle = 0f;
            float idle = 0f;
            Vector2 last = sim.Monsters[1].Position;
            int steps = Mathf.CeilToInt(_config.MatchSeconds / Step);
            for (int i = 0; i < steps && sim.Phase == MatchPhase.Fighting; i++)
            {
                sim.Monsters[0].Health = _config.MaxHealth;
                float angle = i * Step * 0.6f;
                var human = new MonsterInput { Move = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), Aim = Vector2.zero };
                MonsterInput ai = brain.Decide(sim, Step);
                sim.Tick(Step, in human, in ai);
                throws += sim.Events.Count(e => e.Kind == SimEventKind.ThrowStarted && e.Monster == 1);
                sim.ClearEvents();

                MonsterState me = sim.Monsters[1];
                idle = (me.Position - last).sqrMagnitude < 0.000001f && me.Action == MonsterAction.Free && !me.IsHolding ? idle + Step : 0f;
                maxIdle = Mathf.Max(maxIdle, idle);
                last = me.Position;
            }

            Assert.GreaterOrEqual(throws, 6, "AI should keep attacking through the whole match");
            Assert.Less(maxIdle, 3f, "AI must not stand stuck");
        }
    }
}
