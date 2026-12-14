using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 109 ("따귀를 에임 상관없이 몬스터 앞에 있으면 무조건 맞게 해"): a slap lands on a monster in front of the
    /// slapper, within <see cref="GameConfig.SlapFrontHalfAngle"/> of where it faces, up to
    /// <see cref="GameConfig.SlapFrontRange"/> away wherever the aim point is; up to
    /// <see cref="GameConfig.SlapReachHeight"/> above or below; a building in between still takes it (story 101); the
    /// one in front is slapped before others. Story 121 ("NPC가 뒤에 있는 나를 때림. 고개를 안 돌렸음"): and only there. A
    /// monster to the side or behind is missed however near it stands, and the computer opponent slaps one it has
    /// turned to. The reach and the body size are the shipped ones; the slapper stands at the middle of an open arena
    /// and aims east.
    /// </summary>
    public sealed class SlapFrontReachTests : SimulationTestBase
    {
        const string ConfigPath = "Assets/Game/Data/GameConfig.asset";

        /// <summary>Where the slapper aims: east of it, so it faces east.</summary>
        static readonly Vector2 AimEast = new Vector2(20f, 0f);

        /// <summary>The line a walled arena's building stands on, away from the open middle.</summary>
        const float Line = 12f;

        /// <summary>A little inside a reach, so a distance worked out with sines and cosines is within it.</summary>
        const float Inside = 0.1f;

        GameConfig _shipped;

        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        /// <summary>A new match on the compact arena with the shipped slap reach and body size, past its countdown.</summary>
        void Begin(int players = 2, params BuildingPlacement[] buildings)
        {
            _shipped = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            Config.MonsterRadius = _shipped.MonsterRadius;
            Config.SlapRange = _shipped.SlapRange;
            Config.SlapFrontRange = _shipped.SlapFrontRange;
            Config.SlapFrontHalfAngle = _shipped.SlapFrontHalfAngle;
            Config.SlapReachHeight = _shipped.SlapReachHeight;

            // One small building far in a corner (and its mirror), unless the test brings its own.
            Config.HalfLayout = buildings.Length > 0 ? buildings : new[] { new BuildingPlacement(-22f, 22f, BuildingSize.Small) };
            Sim = new GameSimulation(Config, 12345, players);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Sim.ClearEvents();
        }

        static Vector2 At(float distance, float degreesOffEast)
        {
            float angle = degreesOffEast * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
        }

        /// <summary>Puts the foe this far from the slapper, this many degrees off its aim and this high, and slaps once.</summary>
        void SlapWithTheFoeAt(float distance, float degreesOffAim, float foeHeight = 0f)
        {
            Me.Position = Vector2.zero;
            Foe.Position = At(distance, degreesOffAim);
            Foe.Height = foeHeight;
            TickOnce(new MonsterInput { Slap = true, Aim = AimEast });
        }

        bool Slapped(int slot)
        {
            return Sim.Events.Any(e => e.Kind == SimEventKind.Slapped && e.Monster == 0 && e.Other == slot);
        }

        bool SwungAtTheAir => Sim.Events.Any(e => e.Kind == SimEventKind.SlapMissed && e.Monster == 0);

        [Test]
        public void Slap_FoeInFrontAtTheFrontReach_LandsThoughTheAimIsOffIt()
        {
            // Arrange
            Begin();

            // Act: 11 m away, 40 degrees off the aim.
            SlapWithTheFoeAt(_shipped.SlapFrontRange - Inside, 40f);

            // Assert
            Assert.IsTrue(Slapped(1), "a foe in front is slapped as far as the front reach, the aim off it");
            Assert.Less(Foe.Health, Config.MaxHealth);
        }

        [Test]
        public void Slap_FoeBesideBeyondTheSideReach_Misses()
        {
            // Arrange
            Begin();

            // Act: 9 m away, outside the front (90 degrees off the aim).
            SlapWithTheFoeAt(9f, 90f);

            // Assert
            Assert.IsFalse(Slapped(1), "beside, 9 m is beyond the reach");
            Assert.IsTrue(SwungAtTheAir, "it swings at the air");
            Assert.AreEqual(Config.MaxHealth, Foe.Health);
        }

        [Test]
        public void Slap_FoeBehind8mAway_Misses()
        {
            // Arrange
            Begin();

            // Act: 8 m straight behind, where a slap reached until story 121.
            SlapWithTheFoeAt(8f, 180f);

            // Assert
            Assert.IsFalse(Slapped(1), "a slap does not reach behind");
            Assert.IsTrue(SwungAtTheAir, "it swings at the air");
            Assert.AreEqual(Config.MaxHealth, Foe.Health);
        }

        [Test]
        public void Slap_FoeBesideBodyToBody_Misses()
        {
            // Arrange
            Begin();

            // Act: as near as two bodies get, straight to the side.
            SlapWithTheFoeAt((_shipped.MonsterRadius * 2f) + Inside, 90f);

            // Assert
            Assert.IsFalse(Slapped(1), "a slap does not reach to the side, however near");
            Assert.IsTrue(SwungAtTheAir);
            Assert.AreEqual(Config.MaxHealth, Foe.Health);
        }

        [Test]
        public void Slap_FoeJustInsideTheFrontAngle_Lands()
        {
            // Arrange
            Begin();

            // Act
            SlapWithTheFoeAt(8f, _shipped.SlapFrontHalfAngle - 1f);

            // Assert
            Assert.IsTrue(Slapped(1), "one degree inside the front is in front");
        }

        [Test]
        public void Slap_FoeJustOutsideTheFrontAngle_Misses()
        {
            // Arrange
            Begin();

            // Act
            SlapWithTheFoeAt(8f, _shipped.SlapFrontHalfAngle + 1f);

            // Assert
            Assert.IsFalse(Slapped(1), "one degree outside the front is not in front, 8 m away though it is");
            Assert.IsTrue(SwungAtTheAir);
        }

        [Test]
        public void Slap_Foe7mHigher_Lands()
        {
            // Arrange
            Begin();

            // Act
            SlapWithTheFoeAt(6f, 0f, 7f);

            // Assert
            Assert.IsTrue(Slapped(1), "7 m above is within the height a slap reaches");
        }

        [Test]
        public void Slap_FoeHigherThanTheReach_Misses()
        {
            // Arrange
            Begin();

            // Act
            SlapWithTheFoeAt(6f, 0f, _shipped.SlapReachHeight + 1f);

            // Assert
            Assert.IsFalse(Slapped(1), "higher than the reach is missed");
        }

        [Test]
        public void Slap_FoeInFrontWithABuildingBetween_Misses()
        {
            // Arrange: a medium building between two monsters 10.8 m apart on its line, the slapper facing the foe.
            Begin(2, new BuildingPlacement(-22f, -Line, BuildingSize.Small), new BuildingPlacement(0f, Line, BuildingSize.Medium));
            Me.Position = new Vector2(-5.4f, Line);
            Foe.Position = new Vector2(5.4f, Line);

            // Act
            TickOnce(new MonsterInput { Slap = true, Aim = Foe.Position + new Vector2(10f, 0f) });

            // Assert
            Assert.IsFalse(Slapped(1), "the building takes the slap (story 101)");
            Assert.IsTrue(SwungAtTheAir);
        }

        [Test]
        public void Slap_OneFoeInFrontAndOneBesideNearerTheAim_SlapsTheOneInFront()
        {
            // Arrange: three monsters. The aim is 2 m ahead; one foe beside, 4 m off and nearer the aim point, the
            // other 10.5 m off, 55 degrees to the front.
            Begin(3);
            MonsterState beside = Sim.Monsters[1];
            MonsterState inFront = Sim.Monsters[2];
            Me.Position = Vector2.zero;
            beside.Position = At(4f, 90f);
            inFront.Position = At(10.5f, 55f);

            // Act
            Sim.Tick(Step, new[] { new MonsterInput { Slap = true, Aim = new Vector2(2f, 0f) }, default(MonsterInput), default(MonsterInput) });

            // Assert
            Assert.IsTrue(Slapped(2), "the foe in front is slapped");
            Assert.IsFalse(Slapped(1), "not the one beside, nearer the aim though it is");
        }

        [Test]
        public void Ai_FoeInFrontBeyondTheSideReach_SlapsIt()
        {
            // Arrange: the player 10 m from the AI, which aims at it, so it is in front.
            Begin();
            var brain = new AiBrain(Config.Ai, 1, 7);
            MonsterState ai = Sim.Monsters[1];
            MonsterState player = Sim.Monsters[0];
            ai.Position = Vector2.zero;
            bool slapKey = false;

            // Act
            for (int i = 0; i < Mathf.CeilToInt(3f / Step) && !slapKey; i++)
            {
                player.Position = ai.Position + new Vector2(10f, 0f);
                MonsterInput decided = brain.Decide(Sim, Step);
                slapKey |= decided.Slap;
                Sim.Tick(Step, default, in decided);
            }

            // Assert
            Assert.IsTrue(slapKey, "the AI slaps a foe in front within the front reach");
            Assert.Less(player.Health, Config.MaxHealth, "and the slap lands");
        }

        [Test]
        public void Ai_FoeBehindInReach_TurnsToItBeforeItSlaps()
        {
            // Arrange: the AI faces east, the player 8 m behind it.
            Begin();
            var brain = new AiBrain(Config.Ai, 1, 7);
            MonsterState ai = Sim.Monsters[1];
            MonsterState player = Sim.Monsters[0];
            ai.Position = Vector2.zero;
            ai.Facing = Vector2.right;
            float slapKeyAt = -1f;
            float offItsFacing = float.MaxValue;

            // Act
            for (int i = 0; i < Mathf.CeilToInt(3f / Step) && slapKeyAt < 0f; i++)
            {
                player.Position = ai.Position + new Vector2(-8f, 0f);
                MonsterInput decided = brain.Decide(Sim, Step);
                if (decided.Slap)
                {
                    slapKeyAt = i * Step;
                    offItsFacing = Vector2.Angle(ai.Facing, player.Position - ai.Position);
                }

                Sim.Tick(Step, default, in decided);
            }

            // Assert
            Assert.GreaterOrEqual(slapKeyAt, Config.AiSlapTurnSeconds - 0.001f, "it has faced its foe for the turning time before it slaps");
            Assert.LessOrEqual(offItsFacing, 1f, "it faces its foe as it presses the slap key");
            Assert.Less(player.Health, Config.MaxHealth, "and the slap lands");
        }

        [Test]
        public void Ai_HasFacedItsFoeAllAlong_SlapsAsSoonAsItComesInReach()
        {
            // Arrange: the AI has faced the player, out of reach to the east, for half a second.
            Begin();
            var brain = new AiBrain(Config.Ai, 1, 7);
            MonsterState ai = Sim.Monsters[1];
            MonsterState player = Sim.Monsters[0];
            ai.Position = Vector2.zero;
            ai.Facing = Vector2.right;
            player.Position = new Vector2(_shipped.SlapFrontRange + 9f, 0f);
            for (int i = 0; i < Mathf.CeilToInt(0.5f / Step); i++)
            {
                brain.Decide(Sim, Step);
            }

            // Act: the player steps into reach.
            player.Position = new Vector2(8f, 0f);
            MonsterInput decided = brain.Decide(Sim, Step);

            // Assert
            Assert.IsTrue(decided.Slap, "no turning time is owed by one that faced its foe already");
        }
    }
}
