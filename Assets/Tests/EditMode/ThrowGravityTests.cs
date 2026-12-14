using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 100 ("건물에 중력 적용해라"): every thrown building falls under the one gravity, whatever its size and
    /// however far it goes. It still lands where it was aimed, and is in the air about as long as before.
    /// </summary>
    public sealed class ThrowGravityTests : SimulationTestBase
    {
        /// <summary>A fresh match, for the next throw.</summary>
        void Restart()
        {
            Sim = new GameSimulation(Config);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Sim.ClearEvents();
        }

        /// <summary>From the first monster towards the middle of the arena, so no aim is cut short by its edge.</summary>
        Vector2 Inwards => Sim.Monsters[0].Position.sqrMagnitude > 0.01f ? -Sim.Monsters[0].Position.normalized : Vector2.right;

        /// <summary>Throws a building of this size this far from the first monster and returns its flight.</summary>
        ThrowState Throw(BuildingSize size, float distance)
        {
            MonsterState monster = Sim.Monsters[0];
            GiveBuilding(monster, size);
            Vector2 aim = monster.Position + (Inwards * distance);
            TickOnce(new MonsterInput { Action = true, Aim = aim });
            Assert.AreEqual(1, Sim.Throws.Count, size + " " + distance + " m: thrown");
            ThrowState flight = Sim.Throws[0];
            Restart();
            return flight;
        }

        /// <summary>How fast the flight falls: the second difference of its height a quarter of its time apart.</summary>
        static float Fall(ThrowState flight)
        {
            float Height(float progress)
            {
                return ThrowArc.Evaluate(flight.Origin, flight.Target, flight.OriginHeight, flight.ArcHeight, progress).y;
            }

            float step = flight.Duration * 0.25f;
            return -(Height(0.25f) - (2f * Height(0.5f)) + Height(0.75f)) / (step * step);
        }

        static readonly (BuildingSize Size, float Distance)[] Throws =
        {
            (BuildingSize.Small, 4f), (BuildingSize.Small, 15f), (BuildingSize.Small, 30f),
            (BuildingSize.Medium, 6f), (BuildingSize.Medium, 26f),
            (BuildingSize.Large, 5f), (BuildingSize.Large, 22f)
        };

        [Test]
        public void Throws_OfEverySizeAndDistance_FallAlike()
        {
            // Arrange, act: one throw of each size, short and long.
            float first = Fall(Throw(Throws[0].Size, Throws[0].Distance));

            // Assert
            foreach ((BuildingSize size, float distance) in Throws)
            {
                float fall = Fall(Throw(size, distance));
                Assert.AreEqual(first, fall, first * 0.01f, size + " thrown " + distance + " m falls as the others do");
            }
        }

        [Test]
        public void Throws_FallUnderTheConfiguredGravity()
        {
            foreach ((BuildingSize size, float distance) in Throws)
            {
                Assert.AreEqual(Config.ThrowGravity, Fall(Throw(size, distance)), Config.ThrowGravity * 0.01f, size + " thrown " + distance + " m");
            }
        }

        [Test]
        public void EveryClassInTheGame_FallsUnderTheOneGravity()
        {
            // The game's own classes, the tower included, from their default values.
            GameConfig game = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                var specs = new[] { game.Specs[0], game.Specs[1], game.Specs[2], game.HugeSpec };
                foreach (BuildingSpec spec in specs)
                {
                    foreach (float distance in new[] { 3f, spec.MaxRange * 0.5f, spec.MaxRange })
                    {
                        float seconds = spec.FlightSeconds(distance);
                        var flight = new ThrowState
                        {
                            Origin = Vector2.zero,
                            Target = Vector2.right * distance,
                            OriginHeight = game.CarryHeight,
                            ArcHeight = ThrowArc.HeightFor(game.ThrowGravity, seconds),
                            Duration = seconds
                        };
                        Assert.AreEqual(game.ThrowGravity, Fall(flight), game.ThrowGravity * 0.01f, "range " + spec.MaxRange + ", " + distance + " m");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(game);
            }
        }

        [Test]
        public void Throw_LandsWhereItWasAimed()
        {
            // Arrange: with nothing standing in its way (story 101: a building in the way would take it).
            MonsterState monster = Sim.Monsters[0];
            GiveBuilding(monster, BuildingSize.Medium);
            foreach (BuildingState building in Sim.Buildings)
            {
                if (building.Phase == BuildingPhase.Standing)
                {
                    building.Phase = BuildingPhase.Regrowing;
                    building.RegrowTimer = 100f;
                }
            }

            Vector2 aim = monster.Position + (Inwards * 15f) + (new Vector2(Inwards.y, -Inwards.x) * 4f);

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = aim });
            ThrowState flight = Sim.Throws[0];
            Vector3 end = ThrowArc.Evaluate(flight.Origin, flight.Target, flight.OriginHeight, flight.ArcHeight, 1f);

            // Assert
            Assert.AreEqual(aim.x, flight.Target.x, 0.001f);
            Assert.AreEqual(aim.y, flight.Target.y, 0.001f);
            Assert.AreEqual(aim.x, end.x, 0.001f);
            Assert.AreEqual(0f, end.y, 0.001f, "it comes down on the ground");
            Assert.AreEqual(aim.y, end.z, 0.001f);
        }

        [Test]
        public void SmallBuildingThrownSixtyMetres_ComesDownSoonerAsHighAsBefore()
        {
            // Before story 100 a small building thrown its full 60 m was in the air 1.41 s. The gravity went from 60
            // to 90 so buildings fall faster, and the flight times were cut by the square root of 60/90 with it.
            GameConfig game = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                BuildingSpec small = game.SpecOf(BuildingSize.Small);
                Assert.AreEqual(60f, small.MaxRange);
                Assert.AreEqual(90f, game.ThrowGravity);
                Assert.AreEqual(1.15f, small.FlightSeconds(60f), 0.02f);
                Assert.AreEqual(ThrowArc.HeightFor(60f, 1.41f), ThrowArc.HeightFor(game.ThrowGravity, small.FlightSeconds(60f)), 0.2f, "as high as under the gravity of 60");
                float apex = (game.CarryHeight * 0.5f) + ThrowArc.HeightFor(game.ThrowGravity, small.FlightSeconds(60f));
                Assert.That(apex, Is.InRange(15f, 25f), "it still goes up well over the street before it falls: " + apex + " m");
            }
            finally
            {
                Object.DestroyImmediate(game);
            }
        }

        [Test]
        public void ThrowStarted_CarriesTheArcThatFallsUnderTheGravity()
        {
            // The guests and the drawn building follow the arc the event carries.
            MonsterState monster = Sim.Monsters[0];
            GiveBuilding(monster, BuildingSize.Small);
            Sim.Tick(Step, new MonsterInput { Action = true, Aim = monster.Position + (Inwards * 20f) }, default);

            bool found = false;
            foreach (SimEvent simEvent in Sim.Events)
            {
                if (simEvent.Kind == SimEventKind.ThrowStarted)
                {
                    found = true;
                    Assert.AreEqual(ThrowArc.HeightFor(Config.ThrowGravity, simEvent.Value), simEvent.Value3, 0.001f);
                }
            }

            Assert.IsTrue(found, "the throw was announced");
        }
    }
}
