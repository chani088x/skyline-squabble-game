using System;
using System.Linq;
using NUnit.Framework;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    public sealed class AiBrainTests : SimulationTestBase
    {
        const int Seed = 4242;

        AiBrain Brain => _brain ??= new AiBrain(Config.Ai, 1, Seed);
        AiBrain _brain;

        [SetUp]
        public void ClearBrain()
        {
            _brain = null;
        }

        [Test]
        public void Difficulty_LowerLevelsAreWeakerInEveryWay()
        {
            AiProfile easy = Config.AiFor(0);
            AiProfile normal = Config.AiFor(1);
            AiProfile hard = Config.AiFor(2);
            Assert.Greater(easy.AimErrorRadius, normal.AimErrorRadius);
            Assert.Greater(normal.AimErrorRadius, hard.AimErrorRadius);
            Assert.Greater(easy.ThrowDelaySeconds, normal.ThrowDelaySeconds);
            Assert.Greater(normal.ThrowDelaySeconds, hard.ThrowDelaySeconds);
            Assert.Greater(easy.ReactionSeconds, normal.ReactionSeconds);
            Assert.Greater(normal.ReactionSeconds, hard.ReactionSeconds);
            Assert.Less(easy.DodgeChance, normal.DodgeChance);
            Assert.Less(normal.DodgeChance, hard.DodgeChance);
            Assert.AreEqual(Config.Ai.AimErrorRadius, hard.AimErrorRadius);
        }

        /// <summary>Runs the world with the AI in slot 1 and collects whether a condition was ever met.</summary>
        bool RunUntil(Func<bool> condition, float maxSeconds, Func<MonsterInput> player = null)
        {
            int steps = Mathf.CeilToInt(maxSeconds / Step);
            for (int i = 0; i < steps; i++)
            {
                MonsterInput human = player?.Invoke() ?? default;
                MonsterInput ai = Brain.Decide(Sim, Step);
                Sim.Tick(Step, in human, in ai);
                bool met = condition();
                Sim.ClearEvents();
                if (met)
                {
                    return true;
                }

                if (Sim.Phase != MatchPhase.Fighting)
                {
                    return condition();
                }
            }

            return false;
        }

        [Test]
        public void Ai_PullsUpABuildingByItself()
        {
            Assert.IsTrue(RunUntil(() => Sim.Monsters[1].IsHolding, 12f), "AI should hold a building within seconds");
        }

        [Test]
        public void Ai_PrefersCloseBuildingsOverFarOnes()
        {
            Assert.IsTrue(RunUntil(() => Sim.Monsters[1].IsHolding, 12f));
            BuildingState held = Sim.Buildings[Sim.Monsters[1].HeldBuilding];
            Assert.Less((held.Position - Config.SpawnOf(1)).magnitude, 26f, "AI should not cross the map for a building");
        }

        [Test]
        public void Ai_HitsAStationaryTarget()
        {
            float start = Sim.Monsters[0].Health;
            Assert.IsTrue(RunUntil(() => Sim.Monsters[0].Health < start, 25f), "AI should damage a player who stands still");
        }

        [Test]
        public void Ai_LeadsAMovingTarget()
        {
            MonsterState me = Sim.Monsters[1];
            MonsterState foe = Sim.Monsters[0];
            Assert.IsTrue(RunUntil(() => me.IsHolding, 12f));

            foreach (BuildingState building in Sim.Buildings.Where(b => b.Phase == BuildingPhase.Standing))
            {
                building.Phase = BuildingPhase.Regrowing;
                building.RegrowTimer = 100f;
            }

            foe.Position = new Vector2(0f, -8f);
            me.Position = new Vector2(0f, 8f);
            foe.Velocity = Vector2.right * Config.MoveSpeed;
            Vector2 foePosition = foe.Position;
            MonsterInput decision = Brain.Decide(Sim, Step);
            Assert.AreEqual(AiBrain.Goal.Aim, Brain.CurrentGoal);
            Assert.Greater(decision.Aim.x - foePosition.x, 2f, "Aim must be ahead of a target running to the right");
        }

        [Test]
        public void Ai_WaitsBeforeThrowing()
        {
            MonsterState me = Sim.Monsters[1];
            MonsterState foe = Sim.Monsters[0];
            Assert.IsTrue(RunUntil(() => me.IsHolding, 12f));
            foe.Position = me.Position + new Vector2(6f, 0f);

            float elapsed = 0f;
            while (me.IsHolding && elapsed < 5f)
            {
                MonsterInput human = default;
                MonsterInput ai = Brain.Decide(Sim, Step);
                Sim.Tick(Step, in human, in ai);
                elapsed += Step;
            }

            Assert.GreaterOrEqual(elapsed, Config.Ai.ThrowDelaySeconds - Step, "The throw needs a readable wind-up");
        }

        [Test]
        public void Ai_MovesOutOfTheLandingZone()
        {
            AiProfile alert = Config.Ai;
            alert.DodgeChance = 1f;
            _brain = new AiBrain(alert, 1, Seed);
            MonsterState thrower = Sim.Monsters[0];
            MonsterState me = Sim.Monsters[1];
            GiveBuilding(thrower, BuildingSize.Large);

            // The central plaza: no building in reach, so the AI is free to run.
            thrower.Position = new Vector2(-14f, 0f);
            me.Position = Vector2.zero;
            TickOnce(new MonsterInput { Action = true, Aim = me.Position });
            Assert.AreEqual(1, Sim.Throws.Count);
            Vector2 landing = Sim.Throws[0].Target;

            float closest = float.MaxValue;
            for (int i = 0; i < 60 && Sim.Throws.Count > 0; i++)
            {
                MonsterInput human = default;
                MonsterInput ai = Brain.Decide(Sim, Step);
                Sim.Tick(Step, in human, in ai);
                closest = Mathf.Min(closest, Brain.CurrentGoal == AiBrain.Goal.Dodge ? (me.Position - landing).magnitude : float.MaxValue);
            }

            Assert.Greater((me.Position - landing).magnitude, 2f, "AI should have left the centre of the blast");
            Assert.Less(closest, float.MaxValue, "AI should have entered its dodge state");
        }

        [Test]
        public void Ai_KeepsActingForAWholeMatch()
        {
            int actions = 0;
            int stillTicks = 0;
            int maxStillTicks = 0;
            Vector2 last = Sim.Monsters[1].Position;
            RunUntil(() =>
            {
                actions += Sim.Events.Count(e => e.Kind == SimEventKind.ThrowStarted && e.Monster == 1);
                MonsterState me = Sim.Monsters[1];
                bool idle = (me.Position - last).sqrMagnitude < 0.000001f && me.Action == MonsterAction.Free && !me.IsHolding;
                stillTicks = idle ? stillTicks + 1 : 0;
                maxStillTicks = Mathf.Max(maxStillTicks, stillTicks);
                last = me.Position;
                return false;
            }, 30f, () => new MonsterInput { Move = Vector2.zero, Aim = Vector2.zero });

            Assert.GreaterOrEqual(actions, 3, "AI should throw repeatedly");
            Assert.Less(maxStillTicks * Step, 3f, "AI must never stay stuck doing nothing");
        }

        [Test]
        public void Ai_DefeatsAnIdlePlayerInsideTheTimeLimit()
        {
            Assert.IsTrue(RunUntil(() => Sim.Phase == MatchPhase.Finished, Config.MatchSeconds + 1f));
            Assert.AreEqual(1, Sim.Winner);
            Assert.AreEqual(0f, Sim.Monsters[0].Health, 0.001f);
        }

        [Test]
        public void Ai_ProfileChangesBehaviour()
        {
            AiProfile slow = Config.Ai;
            slow.ThrowDelaySeconds = 3f;
            _brain = new AiBrain(slow, 1, Seed);
            MonsterState me = Sim.Monsters[1];
            MonsterState foe = Sim.Monsters[0];
            Assert.IsTrue(RunUntil(() => me.IsHolding, 12f));
            foe.Position = me.Position + new Vector2(6f, 0f);
            float elapsed = 0f;
            while (me.IsHolding && elapsed < 5f)
            {
                MonsterInput human = default;
                MonsterInput ai = Brain.Decide(Sim, Step);
                Sim.Tick(Step, in human, in ai);
                elapsed += Step;
            }

            Assert.GreaterOrEqual(elapsed, 2.9f);
        }

        [Test]
        public void Ai_FoeInReach_SlapsWithTheSlapKey()
        {
            // Arrange: the player stands just inside slapping reach of the AI, which has nothing in hand.
            MonsterState ai = Sim.Monsters[1];
            MonsterState player = Sim.Monsters[0];
            bool slapKey = false;
            bool actionWithIt = false;

            // Act
            for (int i = 0; i < Mathf.CeilToInt(3f / Step) && !slapKey; i++)
            {
                player.Position = ai.Position + new Vector2(Config.SlapRange - 1.5f, 0f);
                MonsterInput decided = Brain.Decide(Sim, Step);
                slapKey |= decided.Slap;
                actionWithIt |= decided.Slap && decided.Action;
                Sim.Tick(Step, default, in decided);
            }

            // Assert (story 097)
            Assert.IsTrue(slapKey, "the AI slaps with the slap key");
            Assert.IsFalse(actionWithIt, "not with the action key");
            Assert.Less(player.Health, Config.MaxHealth, "and the slap lands");
        }

        [Test]
        public void Ai_PassiveStandsStill()
        {
            Brain.Passive = true;
            Vector2 start = Sim.Monsters[1].Position;
            RunUntil(() => false, 2f);
            Assert.AreEqual(start, Sim.Monsters[1].Position);
        }
    }
}
