using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Games of three and four (2026-11-28 improvements, phase 4): every monster against every other;
    /// a beaten monster is out of the round, and the last one standing wins.
    /// </summary>
    public sealed class FreeForAllTests : SimulationTestBase
    {
        GameSimulation _four;
        MonsterInput[] _inputs;

        [SetUp]
        public void CreateFour()
        {
            _four = new GameSimulation(Config, 7, 4);
            _inputs = new MonsterInput[4];
            Assert.IsTrue(_four.BeginMatch());
            RunFour(Config.CountdownSeconds + Step);
            Assert.AreEqual(MatchPhase.Fighting, _four.Phase);
            _four.ClearEvents();
        }

        void RunFour(float seconds)
        {
            int steps = Mathf.CeilToInt(seconds / Step);
            for (int i = 0; i < steps; i++)
            {
                _four.Tick(Step, _inputs);
                for (int slot = 0; slot < _inputs.Length; slot++)
                {
                    _inputs[slot].Action = false;
                }
            }
        }

        void Place(int slot, float x, float y)
        {
            _four.Monsters[slot].Position = new Vector2(x, y);
            _four.Monsters[slot].Velocity = Vector2.zero;
        }

        [Test]
        public void Four_EveryMonsterStartsApartFromTheOthers()
        {
            Assert.AreEqual(4, _four.PlayerCount);
            for (int a = 0; a < 4; a++)
            {
                for (int b = a + 1; b < 4; b++)
                {
                    Assert.Greater((_four.Monsters[a].Position - _four.Monsters[b].Position).magnitude, Config.MonsterRadius * 4f, a + " and " + b);
                }
            }
        }

        [Test]
        public void Four_OneBeaten_TheOthersFightOnAndItStaysStill()
        {
            // Arrange: down, and settled where it fell.
            _four.Monsters[1].Health = 0f;
            RunFour(Step);
            Vector2 lying = _four.Monsters[1].Position;
            _inputs[1].Move = Vector2.up;

            // Act
            RunFour(0.5f);

            // Assert
            Assert.AreEqual(MatchPhase.Fighting, _four.Phase);
            Assert.AreEqual(lying, _four.Monsters[1].Position, "a beaten monster takes no more input");
        }

        [Test]
        public void Four_LastOneStanding_Wins()
        {
            // Arrange
            _four.Monsters[0].Health = 0f;
            _four.Monsters[1].Health = 0f;
            _four.Monsters[3].Health = 0f;

            // Act
            RunFour(Step);

            // Assert
            Assert.AreEqual(MatchPhase.Finished, _four.Phase);
            Assert.AreEqual(2, _four.Winner);
        }

        [Test]
        public void Four_TimeUp_TheMostHealthAmongTheStandingWins()
        {
            // Arrange
            _four.Monsters[0].Health = 40f;
            _four.Monsters[1].Health = 0f;
            _four.Monsters[2].Health = 70f;
            _four.Monsters[3].Health = 69f;

            // Act
            RunFour(Config.MatchSeconds + 1f);

            // Assert
            Assert.AreEqual(MatchPhase.Finished, _four.Phase);
            Assert.AreEqual(2, _four.Winner);
        }

        [Test]
        public void Four_ThrownBuilding_HurtsEveryOtherInTheBlastButNotTheThrower()
        {
            // Arrange: monster 0 holds a small building; 1 and 2 stand where it lands, 3 far off.
            int held = System.Array.FindIndex(Config.BuildLayout(), placement => placement.Size == BuildingSize.Small);
            _four.Buildings[held].Phase = BuildingPhase.Held;
            _four.Monsters[0].HeldBuilding = held;
            Place(0, 0f, 0f);
            Place(1, 0f, -6f);
            Place(2, 2f, -6f);
            Place(3, -20f, 20f);
            _inputs[0].Action = true;
            _inputs[0].Aim = new Vector2(0f, -6f);

            // Act
            RunFour(2f);

            // Assert
            Assert.Less(_four.Monsters[1].Health, Config.MaxHealth, "the one it came down on is hurt");
            Assert.Less(_four.Monsters[2].Health, Config.MaxHealth, "the one beside it is hurt by the blast");
            Assert.AreEqual(Config.MaxHealth, _four.Monsters[0].Health, "the thrower is not");
            Assert.AreEqual(Config.MaxHealth, _four.Monsters[3].Health, "one far away is not");
        }

        [Test]
        public void Four_Slap_GoesToTheMonsterAimedAt()
        {
            // Arrange: two within reach, one each side; the aim is at the one on the right.
            Place(0, 0f, 0f);
            Place(1, -3.2f, 0f);
            Place(2, 3.2f, 0f);
            Place(3, -20f, 20f);
            _inputs[0].Slap = true;
            _inputs[0].Aim = new Vector2(3.2f, 0f);

            // Act
            RunFour(Step);

            // Assert
            Assert.Less(_four.Monsters[2].Health, Config.MaxHealth);
            Assert.AreEqual(Config.MaxHealth, _four.Monsters[1].Health);
        }

        [Test]
        public void NearestFoe_SkipsTheBeaten()
        {
            Place(0, 0f, 0f);
            Place(1, 4f, 0f);
            Place(2, 10f, 0f);
            _four.Monsters[1].Health = 0f;

            Assert.AreEqual(2, _four.NearestFoe(0, Vector2.zero));
        }

        [Test]
        public void SetWinner_FourPlayers_TheFirstToTheRoundsAheadOfEveryone()
        {
            Assert.AreEqual(2, MatchRules.SetWinner(new[] { 1, 0, 2, 1 }, 4, 2));
            Assert.AreEqual(MatchRules.Undecided, MatchRules.SetWinner(new[] { 2, 0, 2, 1 }, 4, 2), "a tie at the top decides nothing");
            Assert.AreEqual(MatchRules.Undecided, MatchRules.SetWinner(new[] { 1, 0, 1, 1 }, 4, 2));
        }

        [Test]
        public void TryResolve_NobodyStanding_IsADraw()
        {
            Assert.IsTrue(MatchRules.TryResolve(new[] { 0f, 0f, 0f }, 3, false, out int winner));
            Assert.AreEqual(MatchRules.Draw, winner);
        }

        [Test]
        public void TryResolve_TimeUpWithATieForTheMost_IsADraw()
        {
            Assert.IsTrue(MatchRules.TryResolve(new[] { 50f, 80f, 80f }, 3, true, out int winner));
            Assert.AreEqual(MatchRules.Draw, winner);
        }
    }
}
