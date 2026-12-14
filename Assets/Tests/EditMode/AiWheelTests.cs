using System.Linq;
using NUnit.Framework;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Stories 084, 087, 089: with a ticket the computer opponent goes for the Ferris wheel on its stand, walks
    /// beside it and presses its board key, as a player's F (story 089; it took two jumps in the finale before).
    /// Played in the real city with the game's own settings: the scenario sea-ai failed on 2026-12-02 when the
    /// last circle came round the wheel and the opponent went for it for half a minute without getting on.
    /// </summary>
    public sealed class AiWheelTests
    {
        const string ConfigPath = "Assets/Game/Data/GameConfig.asset";
        const float Step = 0.02f;

        GameConfig _config;
        GameSimulation _sim;

        [SetUp]
        public void UseTheCity()
        {
            _config = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath));
            _config.GroundItems = false;
            _sim = new GameSimulation(_config);
            Assert.IsTrue(_sim.BeginMatch());
            for (float t = 0f; t <= _config.CountdownSeconds + Step; t += Step)
            {
                _sim.Tick(Step, default, default);
            }

            Assert.AreEqual(MatchPhase.Fighting, _sim.Phase);
            Assert.AreEqual(WheelPhase.OnStand, _sim.Wheel.Phase, "the city's wheel stands in its park");
        }

        [TearDown]
        public void DropTheCopy()
        {
            Object.DestroyImmediate(_config);
        }

        [Test]
        public void Ai_WithATicketAndTheLastCircleOnTheWheel_GetsOn()
        {
            // Arrange: a round whose last circle is round the wheel, as in the scenario that failed; the clock moved
            // to the last stage, the opponent placed the way the scenario places it and holding a ticket (story 089:
            // the one way on), the player out in the sea.
            int last = _config.SeaStages.Length;
            int seed = 0;
            for (int s = 1; s <= 400; s++)
            {
                // A match lays its sea out again when it begins, so the plan is looked at after that.
                _sim = new GameSimulation(_config, s);
                Assert.IsTrue(_sim.BeginMatch());
                if ((_sim.SeaCircleCenter(last) - _sim.Wheel.Home).magnitude <= _config.SeaFinalOffset + 0.01f)
                {
                    seed = s;
                    break;
                }
            }

            Assert.Greater(seed, 0, "some round has its last circle round the wheel");
            for (float t = 0f; t <= _config.CountdownSeconds + Step; t += Step)
            {
                _sim.Tick(Step, default, default);
            }

            _sim.SetSecondsLeft(45.2f);
            MonsterState ai = _sim.Monsters[1];
            MonsterState player = _sim.Monsters[0];
            Vector2 final = _sim.SeaCircleCenter(last);
            Vector2 home = _sim.Wheel.Home;
            ai.Position = new Vector2(CityLayout.NearestRoad(final.x), final.y - 10f);
            ai.HasWheelTicket = true;
            player.Position = new Vector2(-140f, -140f);
            var brain = new AiBrain(_config.Ai, 1, 4242);
            float nearest = float.MaxValue;
            string goals = string.Empty;
            string lastGoal = string.Empty;

            // Act
            bool boarded = false;
            for (float t = 0f; t < 30f && !boarded; t += Step)
            {
                MonsterInput input = brain.Decide(_sim, Step);
                _sim.Tick(Step, default, in input);
                boarded = _sim.Events.Any(e => e.Kind == SimEventKind.WheelBoarded && e.Monster == 1);
                _sim.ClearEvents();
                nearest = Mathf.Min(nearest, (ai.Position - home).magnitude);
                player.Health = _config.MaxHealth;
                ai.Health = Mathf.Max(ai.Health, 50f);
                string goal = brain.CurrentGoal.ToString();
                if (goal != lastGoal)
                {
                    lastGoal = goal;
                    goals += " " + goal + "@" + t.ToString("F1") + "(" + ai.Position.x.ToString("F0") + "," + ai.Position.y.ToString("F0") + ")";
                }
            }

            // Assert
            Assert.IsTrue(boarded, "seed " + seed + ": nearest the stand " + nearest.ToString("F1")
                + " m, wheel " + _sim.Wheel.Phase + ", ticket " + ai.HasWheelTicket + ", goals" + goals);
            Assert.IsFalse(ai.HasWheelTicket, "the ride used it up");
        }

        [Test]
        public void Ai_WithATicket_GetsOnTheWheelAndUsesItUp()
        {
            // Arrange (stories 087, 089): the opponent on a road beside the park holding a ticket.
            MonsterState ai = _sim.Monsters[1];
            MonsterState player = _sim.Monsters[0];
            Vector2 home = _sim.Wheel.Home;
            ai.Position = new Vector2(CityLayout.NearestRoad(home.x - 20f), home.y);
            player.Position = new Vector2(-140f, -140f);
            ai.HasWheelTicket = true;
            var brain = new AiBrain(_config.Ai, 1, 4242);

            // Act
            bool boarded = false;
            for (float t = 0f; t < 12f && !boarded; t += Step)
            {
                MonsterInput input = brain.Decide(_sim, Step);
                _sim.Tick(Step, default, in input);
                boarded = _sim.Events.Any(e => e.Kind == SimEventKind.WheelBoarded && e.Monster == 1);
                _sim.ClearEvents();
                player.Health = _config.MaxHealth;
            }

            // Assert
            Assert.IsTrue(boarded, "it got on with its ticket; goal " + brain.CurrentGoal);
            Assert.IsFalse(ai.HasWheelTicket, "the ride used it up");
        }

        [Test]
        public void Ai_ATicketNearOnTheRoad_GoesAndPicksItUp()
        {
            // Arrange (story 087): a ticket a short way down the opponent's road, the player far off.
            MonsterState ai = _sim.Monsters[1];
            MonsterState player = _sim.Monsters[0];
            float road = CityLayout.NearestRoad(0f);
            ai.Position = new Vector2(road, 0f);
            player.Position = new Vector2(-140f, -140f);
            _sim.SpawnGroundItem(GroundItemKind.WheelTicket, new Vector2(road, 20f));
            var brain = new AiBrain(_config.Ai, 1, 4242);

            // Act
            for (float t = 0f; t < 8f && !ai.HasWheelTicket; t += Step)
            {
                MonsterInput input = brain.Decide(_sim, Step);
                _sim.Tick(Step, default, in input);
                _sim.ClearEvents();
                player.Health = _config.MaxHealth;
            }

            // Assert
            Assert.IsTrue(ai.HasWheelTicket, "it picked the ticket up; goal " + brain.CurrentGoal + ", at " + ai.Position);
        }

        [TestCase(-20f, 0f, false)]
        [TestCase(20f, 0f, false)]
        [TestCase(-20f, -20f, false)]
        [TestCase(-20f, 0f, true)]
        [TestCase(20f, 0f, true)]
        [TestCase(-20f, -20f, true)]
        public void Ai_WithATicket_GetsOnTheWheelNearIt(float x, float z, bool raging)
        {
            // Arrange: the opponent (slot 1) on a road beside the park holding a ticket (story 089), the player far off.
            MonsterState ai = _sim.Monsters[1];
            MonsterState player = _sim.Monsters[0];
            Vector2 home = _sim.Wheel.Home;
            ai.Position = new Vector2(CityLayout.NearestRoad(home.x + x), home.y + z);
            ai.HasWheelTicket = true;
            player.Position = new Vector2(-140f, -140f);
            if (raging)
            {
                // Raging (story 086) it runs 1.2 times as fast.
                ai.Health = _config.RageHealth;
                _sim.Tick(Step, default, default);
                Assert.IsTrue(ai.IsRaging);
            }

            _sim.ClearEvents();
            var brain = new AiBrain(_config.Ai, 1, 4242);
            float nearest = float.MaxValue;

            // Act
            bool boarded = false;
            for (float t = 0f; t < 12f && !boarded; t += Step)
            {
                MonsterInput input = brain.Decide(_sim, Step);
                _sim.Tick(Step, default, in input);
                boarded = _sim.Events.Any(e => e.Kind == SimEventKind.WheelBoarded && e.Monster == 1);
                _sim.ClearEvents();
                nearest = Mathf.Min(nearest, (ai.Position - home).magnitude);
                player.Health = _config.MaxHealth;
            }

            // Assert
            Assert.IsTrue(boarded, "it got on the wheel; nearest the stand " + nearest.ToString("F1") + " m, goal " + brain.CurrentGoal);
            Assert.IsFalse(ai.HasWheelTicket, "the ride used it up");
        }
    }
}
