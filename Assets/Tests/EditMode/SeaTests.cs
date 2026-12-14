using System.Linq;
using NUnit.Framework;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.UI;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 084 (design/feature-plan-2026-12.md S11e): the rising sea. Late in a timed match the sea rises in
    /// stages to smaller dry circles, each shown shortly before; every circle holds the next, and the last holds a
    /// tower or the Ferris wheel. In the water a monster loses health, with no stun and no push; nothing rises from
    /// the ground there. A tower comes up only while the button is held. Story 089 took the finale and its gift
    /// away: the clock no longer opens the towers, only rage does.
    /// </summary>
    public sealed class SeaTests : SimulationTestBase
    {
        static readonly Vector2 TowerAt = new Vector2(0f, 14f);

        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        [SetUp]
        public void UseSea()
        {
            // The compact arena's half: a tower at the top middle and three plain buildings, point-mirrored.
            Config.HalfLayout = new[]
            {
                new BuildingPlacement(TowerAt.x, TowerAt.y, BuildingSize.Huge),
                new BuildingPlacement(-14f, 14f, BuildingSize.Medium),
                new BuildingPlacement(14f, 14f, BuildingSize.Large),
                new BuildingPlacement(-14f, 3f, BuildingSize.Small)
            };
            Config.HugeSpec = new BuildingSpec
            {
                GrabSeconds = 2.5f, CarrySpeedMultiplier = 0.45f, Damage = 45f, BlastRadius = 8f,
                MaxRange = 20f, FootprintHalfSize = 4f, Height = 40f,
                FlightBaseSeconds = 0.6f, FlightSecondsPerMeter = 0.03f
            };

            // The stages scaled to the compact arena (half 27 m).
            Config.MatchSeconds = 150f;
            Config.SeaZone = true;
            Config.SeaStages = new[]
            {
                new SeaStage { StartsAt = 90f, Seconds = 20f, Radius = 30f },
                new SeaStage { StartsAt = 60f, Seconds = 15f, Radius = 18f },
                new SeaStage { StartsAt = 45f, Seconds = 15f, Radius = 8f }
            };
            Config.SeaWarnSeconds = 10f;
            Config.SeaDamagePerSecond = 4f;
            Config.SeaFinalOffset = 2f;
            Restart();
        }

        void Restart(int seed = 12345)
        {
            Sim = new GameSimulation(Config, seed);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Sim.ClearEvents();
        }

        /// <summary>Moves the clock to this many seconds left and lets one step pass.</summary>
        void At(float secondsLeft)
        {
            Sim.SetSecondsLeft(secondsLeft + Step);
            TickOnce();
        }

        BuildingState TowerNearest(Vector2 point)
        {
            return Sim.Buildings.Where(b => b.Size == BuildingSize.Huge).OrderBy(b => (b.Position - point).sqrMagnitude).First();
        }

        static MonsterInput PressAt(Vector2 aim) => new MonsterInput { Action = true, ActionHeld = true, Aim = aim };

        static MonsterInput HoldAt(Vector2 aim) => new MonsterInput { ActionHeld = true, Aim = aim };

        /// <summary>Brings Me down to the rage line and lets one step pass, so Me rages and may pull a tower (story 089).</summary>
        void Enrage()
        {
            Config.Rage = true;
            Me.Health = Config.RageHealth;
            TickOnce();
            Assert.IsTrue(Me.IsRaging, "Me rages");
            Sim.ClearEvents();
        }

        /// <summary>The seconds a raging monster takes to pull a tower up.</summary>
        float RagingTowerSeconds => Config.HugeSpec.GrabSeconds / Config.RageGrabSpeedFactor;

        [Test]
        public void Sea_BeforeTheFirstStage_TheWholeArenaIsDry()
        {
            // Arrange
            float half = Config.ArenaHalfSize;

            // Act
            At(120f);

            // Assert
            Assert.IsTrue(Sim.Sea.Active);
            Assert.AreEqual(0, Sim.Sea.Stage);
            Assert.IsFalse(Sim.Sea.NextShown);
            foreach (var corner in new[] { new Vector2(half, half), new Vector2(-half, half), new Vector2(half, -half), new Vector2(-half, -half) })
            {
                Assert.IsTrue(Sim.Sea.IsDry(corner), "dry at " + corner);
            }
        }

        [Test]
        public void Sea_NextCircle_IsShownItsWarningSecondsBeforeItsStage()
        {
            // Act
            At(100.5f);
            bool shownEarly = Sim.Sea.NextShown;
            At(99.5f);

            // Assert
            Assert.IsFalse(shownEarly, "not yet");
            Assert.IsTrue(Sim.Sea.NextShown);
            Assert.AreEqual(30f, Sim.Sea.NextRadius, 0.001f);
            Assert.AreEqual(Sim.SeaCircleCenter(1), Sim.Sea.NextCenter);
            Assert.AreEqual(0, Sim.Sea.Stage, "the water has not begun to rise");
        }

        [Test]
        public void Sea_Stage_BeginsAtItsSecondsLeftAndRisesToItsCircleInItsTime()
        {
            // Act
            At(89.9f);
            SimEvent rising = Sim.Events.Single(e => e.Kind == SimEventKind.SeaRising);
            float startRadius = Sim.Sea.Radius;
            RunSeconds(10f);
            float halfway = Sim.Sea.Radius;
            RunSeconds(10f + (Step * 2f));

            // Assert
            Assert.AreEqual(1, rising.Size);
            Assert.AreEqual(30f, rising.Value, 0.001f);
            Assert.AreEqual(20f, rising.Value2, 0.001f);
            Assert.Greater(startRadius, 30f, "it begins from the dry arena");
            Assert.That(halfway, Is.InRange(30.5f, startRadius - 0.5f), "half way up after half its time");
            Assert.AreEqual(30f, Sim.Sea.Radius, 0.01f);
            Assert.Less((Sim.Sea.Center - Sim.SeaCircleCenter(1)).magnitude, 0.01f);
        }

        [Test]
        public void Sea_EveryCircle_HoldsTheNextAndTheLastHoldsATower()
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                // Arrange & Act
                Sim = new GameSimulation(Config, seed);

                // Assert
                for (int stage = 1; stage < Config.SeaStages.Length; stage++)
                {
                    float apart = (Sim.SeaCircleCenter(stage) - Sim.SeaCircleCenter(stage + 1)).magnitude;
                    Assert.LessOrEqual(apart + Sim.SeaCircleRadius(stage + 1), Sim.SeaCircleRadius(stage) + 0.01f, "seed " + seed + " stage " + stage);
                }

                int last = Config.SeaStages.Length;
                Vector2 middle = Sim.SeaCircleCenter(last);
                float nearestTower = Sim.Buildings.Where(b => b.Size == BuildingSize.Huge).Min(b => (b.Position - middle).magnitude);
                Assert.LessOrEqual(nearestTower, Sim.SeaCircleRadius(last), "seed " + seed + ": the last circle holds a tower");
            }
        }

        [Test]
        public void Sea_LastCircle_CanHoldTheFerrisWheel()
        {
            // Arrange: no towers, so the wheel is the only thing the last circle can be around.
            Config.HalfLayout = new[] { new BuildingPlacement(-14f, 14f, BuildingSize.Medium) };
            Config.FerrisWheel = true;
            Config.CompactWheelHome = new Vector2(-20f, 0f);

            // Act
            Sim = new GameSimulation(Config, 7);

            // Assert
            int last = Config.SeaStages.Length;
            Assert.LessOrEqual((Sim.SeaCircleCenter(last) - Config.CompactWheelHome).magnitude, Sim.SeaCircleRadius(last));
        }

        [Test]
        public void Sea_InTheWater_LosesItsDamagePerSecondWithoutStunOrPush()
        {
            // Arrange: the last circle right on its tower; after it, Me in the water and the foe beside the tower.
            Config.SeaFinalOffset = 0f;
            Restart();
            At(29f);
            Vector2 middle = Sim.Sea.Center;
            Vector2 away = middle.sqrMagnitude > 1f ? -middle.normalized : Vector2.down;
            Me.Position = middle + (away * (Sim.Sea.Radius + 5f));
            Foe.Position = TowerNearest(middle).Position + new Vector2(6.5f, 0f);
            float before = Me.Health;
            float foeBefore = Foe.Health;
            Assert.IsFalse(Sim.Sea.IsDry(Me.Position), "Me stands in the water");

            // Act
            RunSeconds(1f);

            // Assert
            Assert.AreEqual(before - Config.SeaDamagePerSecond, Me.Health, 0.1f);
            Assert.AreEqual(MonsterAction.Free, Me.Action, "no stun");
            Assert.AreEqual(Vector2.zero, Me.Knockback, "no push");
            Assert.AreEqual(foeBefore, Foe.Health, 0.001f, "dry ground costs nothing");
        }

        [Test]
        public void Sea_Off_NoWaterRises()
        {
            // Arrange
            Config.SeaZone = false;
            Restart();

            // Act
            At(20f);
            Me.Position = new Vector2(-24f, -24f);
            RunSeconds(1f);

            // Assert
            Assert.IsFalse(Sim.Sea.Active);
            Assert.AreEqual(Config.MaxHealth, Me.Health, 0.001f);
        }

        [Test]
        public void Sea_EndlessGame_HasNoSea()
        {
            // Arrange
            Config.Endless = true;

            // Act
            Restart();

            // Assert
            Assert.IsFalse(Sim.Sea.Active);
        }

        // ---- story 110: the sea rises a fifth slower ("자기장 속도 약간 줄이게")

        const string ShippedConfigPath = "Assets/Game/Data/GameConfig.asset";

        /// <summary>Story 084's rises took 20, 15 and 15 seconds; the second was done at 45 seconds left.</summary>
        static readonly float[] Story084RiseSeconds = { 20f, 15f, 15f };
        const float Story084SecondRiseDone = 45f;

        static SeaStage[] ShippedStages => UnityEditor.AssetDatabase.LoadAssetAtPath<GameConfig>(ShippedConfigPath).SeaStages;

        [Test]
        public void ShippedSea_EachRise_TakesAFifthLongerThanStory084s()
        {
            // Arrange
            SeaStage[] shipped = ShippedStages;

            // Act
            float[] ratios = shipped.Select((stage, i) => stage.Seconds / Story084RiseSeconds[i]).ToArray();

            // Assert
            Assert.AreEqual(Story084RiseSeconds.Length, shipped.Length);
            foreach (float ratio in ratios)
            {
                Assert.AreEqual(1.2f, ratio, 0.001f);
            }
        }

        [Test]
        public void ShippedSea_Rises_OneAtATimeAndTheLastIsDoneBeforeTheEnd()
        {
            // Arrange
            SeaStage[] shipped = ShippedStages;

            // Act and assert
            for (int i = 0; i + 1 < shipped.Length; i++)
            {
                Assert.GreaterOrEqual(shipped[i].StartsAt - shipped[i].Seconds, shipped[i + 1].StartsAt - 0.001f, "rise " + (i + 1) + " is done before the next begins");
            }

            SeaStage last = shipped[shipped.Length - 1];
            Assert.Greater(last.StartsAt - last.Seconds, 0f, "the last rise is done before the clock runs out");
        }

        [Test]
        public void ShippedSea_SecondRise_StillRisesWhereStory084sWasDoneAndIsDoneAsTheThirdBegins()
        {
            // Arrange: the shipped times, on the compact arena's circles.
            float[] radii = { 30f, 18f, 8f };
            Config.SeaStages = ShippedStages.Select((stage, i) => new SeaStage { StartsAt = stage.StartsAt, Seconds = stage.Seconds, Radius = radii[i] }).ToArray();
            Restart();
            SeaStage third = Config.SeaStages[2];

            // Act
            At(Story084SecondRiseDone - 1f);
            int stageThen = Sim.Sea.Stage;
            float radiusThen = Sim.Sea.Radius;
            At(third.StartsAt);
            float radiusAsTheThirdBegins = Sim.Sea.Radius;

            // Assert
            Assert.AreEqual(2, stageThen, "the second rise is still on, the third not begun");
            Assert.Greater(radiusThen, radii[1] + 0.1f, "the water has not reached the second circle yet");
            Assert.AreEqual(radii[1], radiusAsTheThirdBegins, 0.01f, "it has reached it by the time the third rise begins");
        }

        [Test]
        public void Sea_NextRound_StartsDryAgain()
        {
            // Arrange: the last circle, then the round ends.
            At(29f);
            Foe.Health = 0f;
            TickOnce();
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);

            // Act
            Assert.IsTrue(Sim.BeginMatch());

            // Assert
            Assert.AreEqual(0, Sim.Sea.Stage);
            Assert.IsTrue(Sim.Sea.IsDry(new Vector2(Config.ArenaHalfSize, Config.ArenaHalfSize)));
        }

        [Test]
        public void Items_NeverRiseInTheWater()
        {
            // Arrange: things rise quickly once the last circle is reached; the monsters stay out of the way.
            Config.GroundItems = true;
            Config.GroundItemMax = 30;
            Config.GroundItemIntervalSeconds = 0.05f;
            Config.GroundItemFirstSeconds = 0.05f;
            Restart();
            At(29f);
            Me.Position = new Vector2(-25f, -25f);
            Foe.Position = new Vector2(25f, 25f);

            // Act
            RunSeconds(6f);

            // Assert
            Assert.Greater(Sim.GroundItems.Count, 0, "some things rose");
            Assert.IsTrue(Sim.GroundItems.All(item => Sim.Sea.IsDry(item.Position)), "every one on dry ground");
        }

        [Test]
        public void Tower_LateInTheMatchWhileCalm_OnlyShudders()
        {
            // Arrange: where the finale used to open the towers; story 089 leaves them to rage alone.
            Config.Rage = true;
            At(44.5f);
            BuildingState tower = TowerNearest(Me.Position);
            PlaceBeside(Me, tower);
            Sim.ClearEvents();

            // Act
            TickOnce(PressAt(tower.Position));

            // Assert
            Assert.IsFalse(Me.IsRaging);
            Assert.AreEqual(MonsterState.NoBuilding, Me.GrabTarget);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.GrabRefused));
        }

        [Test]
        public void Tower_HeldButtonWhileRaging_PullsItUpInItsSeconds()
        {
            // Arrange
            Enrage();
            BuildingState tower = TowerNearest(Me.Position);
            PlaceBeside(Me, tower);

            // Act
            TickOnce(PressAt(tower.Position));
            RunSeconds(RagingTowerSeconds - (Step * 5f), HoldAt(tower.Position));
            bool early = Me.HeldBuilding == tower.Index;
            RunSeconds(Step * 6f, HoldAt(tower.Position));

            // Assert
            Assert.IsFalse(early, "not before its seconds");
            Assert.AreEqual(tower.Index, Me.HeldBuilding);
        }

        [Test]
        public void Tower_LettingGoOfTheButton_StopsThePull()
        {
            // Arrange: Me, raging, pulling a tower with the button held.
            Enrage();
            BuildingState tower = TowerNearest(Me.Position);
            PlaceBeside(Me, tower);
            TickOnce(PressAt(tower.Position));
            RunSeconds(1f, HoldAt(tower.Position));
            Assert.AreEqual(tower.Index, Me.GrabTarget, "pulling while held");
            Sim.ClearEvents();

            // Act
            TickOnce(new MonsterInput { Aim = tower.Position });
            RunSeconds(Config.HugeSpec.GrabSeconds);

            // Assert
            Assert.AreEqual(MonsterState.NoBuilding, Me.GrabTarget);
            Assert.AreEqual(MonsterState.NoBuilding, Me.HeldBuilding);
            Assert.AreEqual(BuildingPhase.Standing, tower.Phase);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.GrabCancelled));
        }

        [Test]
        public void PlainBuilding_ATap_NoLongerPullsItUp()
        {
            // Arrange
            BuildingState plain = Sim.Buildings.First(b => b.Size == BuildingSize.Medium);
            PlaceBeside(Me, plain);

            // Act: pressed once, then let go at once. Since story 096 every building, not only a tower, needs the
            // button held through the pull.
            TickOnce(new MonsterInput { Action = true, ActionHeld = true, Aim = plain.Position });
            RunSeconds(Config.SpecOf(BuildingSize.Medium).GrabSeconds + Step, new MonsterInput { Aim = plain.Position });

            // Assert
            Assert.AreEqual(MonsterState.NoBuilding, Me.HeldBuilding);
            Assert.AreEqual(BuildingPhase.Standing, plain.Phase);
        }

        /// <summary>
        /// The sea already risen to a circle of 18 m round a tower (every stage the same circle, all over by 110 s
        /// left), and beside it a small building 16 m from the middle, inside but near the edge.
        /// </summary>
        BuildingState UseFixedCircle()
        {
            Config.HalfLayout = new[]
            {
                new BuildingPlacement(TowerAt.x, TowerAt.y, BuildingSize.Huge),
                new BuildingPlacement(TowerAt.x + 16f, TowerAt.y, BuildingSize.Small)
            };
            Config.SeaFinalOffset = 0f;
            Config.SeaStages = new[]
            {
                new SeaStage { StartsAt = 140f, Seconds = 1f, Radius = 18f },
                new SeaStage { StartsAt = 130f, Seconds = 1f, Radius = 18f },
                new SeaStage { StartsAt = 120f, Seconds = 1f, Radius = 18f }
            };
            Restart();
            At(110f);
            Vector2 middle = Sim.Sea.Center;
            return Sim.Buildings.Where(b => b.Size == BuildingSize.Small).OrderBy(b => (b.Position - middle).sqrMagnitude).First();
        }

        /// <summary>Runs the computer opponent in slot 1 for a while, Me standing still; the events it caused, by kind.</summary>
        System.Collections.Generic.List<SimEvent> RunAi(SkylineSquabble.AI.AiBrain brain, float seconds)
        {
            var seen = new System.Collections.Generic.List<SimEvent>();
            for (float t = 0f; t < seconds; t += Step)
            {
                MonsterInput ai = brain.Decide(Sim, Step);
                Sim.Tick(Step, default, in ai);
                seen.AddRange(Sim.Events.Where(e => e.Monster == 1));
                Sim.ClearEvents();
            }

            return seen;
        }

        [Test]
        public void Ai_InTheDryCircle_PullsABuildingNearItsEdge()
        {
            // Arrange: the opponent (slot 1) near the middle, the only building it can pull near the edge; Me out in the sea.
            BuildingState small = UseFixedCircle();
            Vector2 middle = Sim.Sea.Center;
            Vector2 toward = (small.Position - middle).normalized;
            Foe.Position = middle + (toward * 5f);
            Me.Position = middle - (toward * 24f);
            var brain = new SkylineSquabble.AI.AiBrain(Config.Ai, 1, 4242);

            // Act
            var seen = RunAi(brain, 6f);

            // Assert
            Assert.IsTrue(seen.Any(e => e.Kind == SimEventKind.GrabStarted && e.Building == small.Index), "it pulls the building up instead of running back from the edge");
            Assert.LessOrEqual((Foe.Position - middle).magnitude, Sim.Sea.Radius, "and stays on dry ground");
        }

        [Test]
        public void Ai_NearTheEdgeWithItsFoeInTheSea_ThrowsFromTheDryGround()
        {
            // Arrange: the opponent holding a building 14 m from the middle (dry, near the edge); Me in the sea
            // 7 m farther out, within its throw but out of it from deeper inside.
            BuildingState small = UseFixedCircle();
            Config.Specs[(int)BuildingSize.Small].MaxRange = 10f;
            Vector2 middle = Sim.Sea.Center;
            Vector2 toward = (small.Position - middle).normalized;
            Foe.Position = middle + (toward * 11.8f);
            TickOnce(default, new MonsterInput { Action = true, Aim = small.Position, ActionHeld = true });
            RunSeconds(Config.SpecOf(BuildingSize.Small).GrabSeconds + Step, default, new MonsterInput { Aim = small.Position, ActionHeld = true });
            Assert.AreEqual(small.Index, Foe.HeldBuilding, "the opponent holds a building");
            Foe.Position = middle + (toward * 14f);
            Me.Position = middle + (toward * 21f);
            Sim.ClearEvents();
            var brain = new SkylineSquabble.AI.AiBrain(Config.Ai, 1, 4242);

            // Act
            var seen = RunAi(brain, 4f);

            // Assert
            Assert.IsTrue(seen.Any(e => e.Kind == SimEventKind.ThrowStarted), "it throws from the edge instead of running back into the middle");
            Assert.LessOrEqual((Foe.Position - middle).magnitude, Sim.Sea.Radius, "without stepping into the sea");
        }

        [Test]
        public void Ai_InTheSea_GoesBackToDryGround()
        {
            // Arrange
            BuildingState small = UseFixedCircle();
            Vector2 middle = Sim.Sea.Center;
            Vector2 toward = (small.Position - middle).normalized;
            Foe.Position = middle - (toward * 24f);
            Me.Position = middle + (toward * 24f);
            var brain = new SkylineSquabble.AI.AiBrain(Config.Ai, 1, 4242);

            // Act
            RunAi(brain, 5f);

            // Assert
            Assert.LessOrEqual((Foe.Position - middle).magnitude, Sim.Sea.Radius, "back on dry ground");
        }

        [TestCase(GameLanguage.Korean, "바다가 온다! 5")]
        [TestCase(GameLanguage.English, "SEA RISING! 5")]
        public void SeaWarning_BeforeAStage_SaysTheSeaIsComingWithTheSeconds(GameLanguage language, string expected)
        {
            // Arrange: the first circle is shown at 100 s left and the water rises at 90 s.
            GameLanguage before = Strings.Language;
            Strings.Language = language;
            At(94.5f);

            // Act
            string shown = GameUI.SeaRiseLabel(Snapshot.From(Sim, 1, 0, 0), Config);
            Strings.Language = before;

            // Assert
            Assert.AreEqual(expected, shown);
        }

        [TestCase(120f)]
        [TestCase(85f)]
        public void SeaWarning_BeforeTheCircleIsShownOrWhileTheWaterRises_SaysNothing(float secondsLeft)
        {
            // Act: 120 s left is before any circle is shown; 85 s left the first stage is rising (90 to 70 s).
            At(secondsLeft);
            string shown = GameUI.SeaRiseLabel(Snapshot.From(Sim, 1, 0, 0), Config);

            // Assert
            Assert.AreEqual(string.Empty, shown);
        }

        [Test]
        public void State_CarriesTheSea_AcrossTheWire()
        {
            // Arrange: late in the match, the sea risen and rising.
            At(44.5f);
            Snapshot sent = Snapshot.From(Sim, 1, 0, 0);

            // Act
            using var writer = new FastBufferWriter(4096, Allocator.Temp);
            writer.WriteNetworkSerializable(in sent);
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            reader.ReadNetworkSerializable(out Snapshot received);

            // Assert
            Assert.IsTrue(received.SeaActive);
            Assert.AreEqual(Sim.Sea.Stage, received.SeaStage);
            Assert.AreEqual(Sim.Sea.Center, received.SeaCenter);
            Assert.AreEqual(Sim.Sea.Radius, received.SeaRadius, 0.0001f);
            Assert.AreEqual(Sim.Sea.NextRadius, received.SeaNextRadius, 0.0001f);
            Assert.AreEqual(Sim.Sea.IsDry(new Vector2(20f, 20f)), received.IsDry(new Vector2(20f, 20f)));
        }

        [Test]
        public void Sanitize_SeaEvents_KeepsTheTrueAndDropsTheFalse()
        {
            // Arrange
            int buildings = Sim.Buildings.Length;
            var rising = new SimEvent { Kind = SimEventKind.SeaRising, Other = -1, Size = 1, Value = 30f, Value2 = 20f };
            var noStage = new SimEvent { Kind = SimEventKind.SeaRising, Other = -1, Size = 0, Value = 30f, Value2 = 20f };

            // Act / Assert
            Assert.IsTrue(NetProtocol.TrySanitize(ref rising, buildings, 0, GameConfig.BuildingSizeCount));
            Assert.IsFalse(NetProtocol.TrySanitize(ref noStage, buildings, 0, GameConfig.BuildingSizeCount));
        }

        /// <summary>Story 123: Me in the water after the last rise, the foe dry beside the tower, and no event yet.</summary>
        void StandInTheSea()
        {
            Config.SeaFinalOffset = 0f;
            Restart();
            At(29f);
            Vector2 middle = Sim.Sea.Center;
            Vector2 away = middle.sqrMagnitude > 1f ? -middle.normalized : Vector2.down;

            // Where they began the round may be under water by now: a step on dry ground first, so that the count
            // of what the sea took starts as Me walks in.
            Foe.Position = DryBeside(middle);
            Me.Position = DryBeside(middle) + new Vector2(0f, 3f);
            TickOnce();
            Me.Health = Config.MaxHealth;
            Me.Position = middle + (away * (Sim.Sea.Radius + 5f));
            Assert.IsFalse(Sim.Sea.IsDry(Me.Position), "Me stands in the water");
            Assert.IsTrue(Sim.Sea.IsDry(Foe.Position), "the foe stands dry");
            Sim.ClearEvents();
        }

        Vector2 DryBeside(Vector2 middle) => TowerNearest(middle).Position + new Vector2(6.5f, 0f);

        /// <summary>The steps of the rules in the seconds between two notes of what the sea took.</summary>
        int NoteSteps => Mathf.RoundToInt(Config.SeaHurtNoteSeconds / Step);

        void Ticks(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                TickOnce();
            }
        }

        SimEvent[] SeaHurts(int slot) => Sim.Events.Where(e => e.Kind == SimEventKind.SeaHurt && e.Monster == slot).ToArray();

        [Test]
        public void SeaHurt_StandingInTheWater_IsToldOnceWithWhatTheSeaTook()
        {
            // Arrange
            StandInTheSea();
            float before = Me.Health;

            // Act
            Ticks(NoteSteps);

            // Assert
            SimEvent[] notes = SeaHurts(0);
            Assert.AreEqual(1, notes.Length);
            Assert.AreEqual(Config.SeaDamagePerSecond * Config.SeaHurtNoteSeconds, notes[0].Value, 0.01f);
            Assert.AreEqual(before - notes[0].Value, notes[0].Value2, 0.01f, "the health it has now");
            Assert.AreEqual(Me.Position, notes[0].A);
            Assert.AreEqual(-1, notes[0].Other, "nobody did it");
        }

        [Test]
        public void SeaHurt_ThreeNotesLongInTheWater_IsToldThreeTimes()
        {
            // Arrange
            StandInTheSea();

            // Act
            Ticks(NoteSteps * 3);

            // Assert
            Assert.AreEqual(3, SeaHurts(0).Length);
        }

        [Test]
        public void SeaHurt_OnDryGround_IsNotTold()
        {
            // Arrange
            StandInTheSea();

            // Act
            Ticks(NoteSteps * 2);

            // Assert
            Assert.AreEqual(0, SeaHurts(1).Length);
        }

        [Test]
        public void SeaHurt_OutOfTheWaterBeforeTheNote_StartsTheCountAgain()
        {
            // Arrange: most of a note's time in the water, a step on dry ground, then back in.
            StandInTheSea();
            Vector2 wet = Me.Position;
            int most = NoteSteps * 6 / 10;
            Ticks(most);
            Me.Position = DryBeside(Sim.Sea.Center) + new Vector2(0f, 3f);
            Assert.IsTrue(Sim.Sea.IsDry(Me.Position), "Me steps out");
            TickOnce();
            Me.Position = wet;

            // Act
            Ticks(most);
            int early = SeaHurts(0).Length;
            Ticks(NoteSteps - most);

            // Assert
            Assert.AreEqual(0, early, "more than a note's time in the water in all, but not at a stretch");
            SimEvent[] notes = SeaHurts(0);
            Assert.AreEqual(1, notes.Length);
            Assert.AreEqual(Config.SeaDamagePerSecond * Config.SeaHurtNoteSeconds, notes[0].Value, 0.01f, "only what it took since coming back in");
        }

        [Test]
        public void SeaHurt_KnockedOutByTheSea_IsToldAtOnceWithWhatWasLeft()
        {
            // Arrange: less health than the sea takes before its next note.
            StandInTheSea();
            float left = Config.SeaDamagePerSecond * Config.SeaHurtNoteSeconds * 0.25f;
            Me.Health = left;

            // Act
            Ticks(NoteSteps / 2);

            // Assert
            SimEvent[] notes = SeaHurts(0);
            Assert.AreEqual(1, notes.Length);
            Assert.AreEqual(left, notes[0].Value, 0.01f);
            Assert.AreEqual(0f, notes[0].Value2, 0.0001f);
        }

        [Test]
        public void ShippedSea_TellsOfWhatItTookOnceASecond()
        {
            // Arrange
            foreach (string path in new[] { ShippedConfigPath, "Assets/Game/Data/TrainingConfig.asset" })
            {
                // Act
                GameConfig shipped = UnityEditor.AssetDatabase.LoadAssetAtPath<GameConfig>(path);

                // Assert: a number a second; none at all would be a note every step of the rules.
                Assert.AreEqual(1f, shipped.SeaHurtNoteSeconds, 0.0001f, path);
            }
        }

        [Test]
        public void Sanitize_ASeaHurtNote_KeepsTheTrueAndDropsTheFalse()
        {
            // Arrange
            int buildings = Sim.Buildings.Length;
            var note = new SimEvent { Kind = SimEventKind.SeaHurt, Monster = 1, Other = -1, Value = 4f, Value2 = 60f };
            var nothing = new SimEvent { Kind = SimEventKind.SeaHurt, Monster = 1, Other = -1, Value = 0f, Value2 = 60f };
            var absurd = new SimEvent { Kind = SimEventKind.SeaHurt, Monster = 1, Other = -1, Value = 1000000f, Value2 = 60f };

            // Act / Assert
            Assert.IsTrue(NetProtocol.TrySanitize(ref note, buildings, 0, GameConfig.BuildingSizeCount));
            Assert.IsFalse(NetProtocol.TrySanitize(ref nothing, buildings, 0, GameConfig.BuildingSizeCount));
            Assert.IsFalse(NetProtocol.TrySanitize(ref absurd, buildings, 0, GameConfig.BuildingSizeCount));
        }

        [Test]
        public void Sanitize_TheFinalesOldEventKind_IsDropped()
        {
            // Arrange: 42 was the finale's opening until story 089; no event of that kind is known any more.
            const byte FinaleOpenedBefore089 = 42;
            var opened = new SimEvent { Kind = (SimEventKind)FinaleOpenedBefore089, Other = 1, Building = 0 };

            // Act
            bool kept = NetProtocol.TrySanitize(ref opened, Sim.Buildings.Length, 0, GameConfig.BuildingSizeCount);

            // Assert
            Assert.IsFalse(kept);
        }

        [Test]
        public void Input_HeldActionButton_CrossesTheWire()
        {
            // Arrange
            var sent = new InputPacket { Sequence = 3, ActionHeld = true };

            // Act
            using var writer = new FastBufferWriter(256, Allocator.Temp);
            writer.WriteNetworkSerializable(in sent);
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            reader.ReadNetworkSerializable(out InputPacket received);

            // Assert
            Assert.IsTrue(received.ActionHeld);
        }
    }
}
