using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>Shared setup: a simulation already past its countdown.</summary>
    public abstract class SimulationTestBase
    {
        protected const float Step = 0.02f;

        protected GameConfig Config;
        protected GameSimulation Sim;

        [SetUp]
        public void CreateSimulation()
        {
            Config = ScriptableObject.CreateInstance<GameConfig>();
            UseCompactArena(Config);
            Sim = new GameSimulation(Config);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Assert.AreEqual(MatchPhase.Fighting, Sim.Phase);
            Sim.ClearEvents();
        }

        /// <summary>A small fixed arena, so rule tests do not depend on city tuning.</summary>
        protected static void UseCompactArena(GameConfig config)
        {
            config.UseCityLayout = false;
            config.MatchSeconds = 90f;

            // The Ferris wheel, the sea (story 084) and rage (stories 086, 089) are turned on where they are tested.
            config.FerrisWheel = false;
            config.SeaZone = false;
            config.Rage = false;
            config.MonsterRadius = 1.5f;
            config.ArenaHalfSize = 27f;
            config.SpawnPoint = new Vector2(-21f, -21f);
            config.MoveSpeed = 11f;
            config.Acceleration = 70f;
            config.DashSpeed = 32f;
            config.GrabReach = 2.4f;
            config.SlapRange = 3.8f;
            config.SlapFrontRange = 4.9f;
            config.SlapReachHeight = 4f;
            config.SlapKnockbackSpeed = 20f;
            config.BlastKnockbackSpeed = 24f;
            config.DirectHitRadius = 1.5f;
            config.DirectHitMaxHeight = 3.4f;
            config.CarryHeight = 5f;
            config.RegrowSeconds = 8f;
            SetSpec(config, BuildingSize.Small, 2f, 3.4f, 3.4f, 30f, 0.4f, 0.022f);
            SetSpec(config, BuildingSize.Medium, 2.6f, 6.2f, 4.4f, 26f, 0.45f, 0.024f);
            SetSpec(config, BuildingSize.Large, 2.9f, 11f, 5.8f, 22f, 0.5f, 0.028f);
        }

        static void SetSpec(GameConfig config, BuildingSize size, float halfSize, float height, float blast, float range, float flightBase, float flightPerMeter)
        {
            ref BuildingSpec spec = ref config.Specs[(int)size];
            spec.FootprintHalfSize = halfSize;
            spec.Height = height;
            spec.BlastRadius = blast;
            spec.MaxRange = range;
            spec.FlightBaseSeconds = flightBase;
            spec.FlightSecondsPerMeter = flightPerMeter;
        }

        [TearDown]
        public void DestroyConfig()
        {
            Object.DestroyImmediate(Config);
        }

        protected void RunSeconds(float seconds, MonsterInput first = default, MonsterInput second = default)
        {
            int steps = Mathf.CeilToInt(seconds / Step);
            for (int i = 0; i < steps; i++)
            {
                Sim.Tick(Step, in first, in second);
            }
        }

        protected void TickOnce(MonsterInput first = default, MonsterInput second = default)
        {
            Sim.Tick(Step, in first, in second);
        }

        /// <summary>Teleports a monster next to a building's edge.</summary>
        protected void PlaceBeside(MonsterState monster, BuildingState building)
        {
            float half = Config.SpecOf(building.Size).FootprintHalfSize;
            monster.Position = building.Position + new Vector2(half + Config.MonsterRadius + 0.2f, 0f);
        }

        /// <summary>Puts a monster in possession of a building of the wanted size.</summary>
        protected BuildingState GiveBuilding(MonsterState monster, BuildingSize size)
        {
            foreach (BuildingState building in Sim.Buildings)
            {
                if (building.Size == size && building.Phase == BuildingPhase.Standing)
                {
                    PlaceBeside(monster, building);
                    TickOnce(monster.Slot == 0 ? new MonsterInput { Action = true, Aim = building.Position, ActionHeld = true } : default,
                             monster.Slot == 1 ? new MonsterInput { Action = true, Aim = building.Position, ActionHeld = true } : default);

                    // Pulled up while the button is held (story 096).
                    var holding = new MonsterInput { Aim = building.Position, ActionHeld = true };
                    RunSeconds(Config.SpecOf(size).GrabSeconds + Step, monster.Slot == 0 ? holding : default, monster.Slot == 1 ? holding : default);
                    Assert.AreEqual(building.Index, monster.HeldBuilding);
                    Sim.ClearEvents();
                    return building;
                }
            }

            Assert.Fail("No standing building of size " + size);
            return null;
        }
    }
}
