using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>Course device rules (story-024-training-ground.md), on an open arena with one course.</summary>
    public sealed class DeviceTests : SimulationTestBase
    {
        const int HoldSwitch = 0;
        const int SwitchDoor = 1;
        const int LatchSwitch = 2;
        const int LatchDoor = 3;
        const int FirstCheckpoint = 4;
        const int SecondCheckpoint = 5;
        const int KeyPickup = 6;
        const int SnackPickup = 7;
        const int LockedDoor = 8;
        const int Moat = 9;
        const int Raft = 10;

        static readonly Vector2 Start0 = new Vector2(-20f, -20f);
        static readonly Vector2 Start1 = new Vector2(20f, 20f);

        CourseLayout _course;

        [SetUp]
        public void CreateCourse()
        {
            _course = ScriptableObject.CreateInstance<CourseLayout>();
            _course.Spawns = new[] { Start0, Start1 };
            _course.Devices = new[]
            {
                new DeviceSpec { Kind = DeviceKind.Switch, Name = "hold", Position = new Vector2(0f, 0f), HalfSize = new Vector2(2f, 2f), Link = -1 },
                new DeviceSpec { Kind = DeviceKind.Door, Name = "switch-door", Position = new Vector2(8f, 0f), HalfSize = new Vector2(0.5f, 4f), Link = HoldSwitch, Speed = 2f },
                new DeviceSpec { Kind = DeviceKind.Switch, Name = "latch", Position = new Vector2(0f, 10f), HalfSize = new Vector2(2f, 2f), Link = -1, Latch = true },
                new DeviceSpec { Kind = DeviceKind.Door, Name = "latch-door", Position = new Vector2(8f, 10f), HalfSize = new Vector2(0.5f, 4f), Link = LatchSwitch, Speed = 2f },
                new DeviceSpec { Kind = DeviceKind.Checkpoint, Name = "first", Position = new Vector2(-10f, 0f), HalfSize = new Vector2(2f, 2f), Link = -1 },
                new DeviceSpec { Kind = DeviceKind.Checkpoint, Name = "second", Position = new Vector2(-10f, 10f), HalfSize = new Vector2(2f, 2f), Link = -1 },
                new DeviceSpec { Kind = DeviceKind.Pickup, Name = "key", Position = new Vector2(-10f, -10f), HalfSize = new Vector2(2f, 2f), Link = -1, Item = ItemKind.Key },
                new DeviceSpec { Kind = DeviceKind.Pickup, Name = "snack", Position = new Vector2(0f, -10f), HalfSize = new Vector2(2f, 2f), Link = -1, Item = ItemKind.Snack },
                new DeviceSpec { Kind = DeviceKind.Door, Name = "locked", Position = new Vector2(8f, -10f), HalfSize = new Vector2(0.5f, 4f), Link = -1, Locked = true, Speed = 2f },
                new DeviceSpec { Kind = DeviceKind.Moat, Name = "moat", Position = new Vector2(16f, -8f), HalfSize = new Vector2(4f, 10f), Link = -1 },
                new DeviceSpec { Kind = DeviceKind.Platform, Name = "raft", Position = new Vector2(16f, -15f), HalfSize = new Vector2(2.5f, 2.5f), Link = -1, PathEnd = new Vector2(16f, -1f), Speed = 4f, PauseSeconds = 0.5f }
            };
            _course.ExtraBuildings = new[] { new BuildingPlacement(-20f, 10f, BuildingSize.Small) };
            _course.Fences = new[] { new StaticBlocker { Center = new Vector2(-20f, 0f), HalfSize = new Vector2(4f, 0.5f), Height = 3f, Kind = BlockerKind.Fence } };

            // An open arena: one building in a far corner and its mirror image.
            Config.HalfLayout = new[] { new BuildingPlacement(-24f, 24f, BuildingSize.Small) };
            Config.Course = _course;
            StartMatch();
        }

        [TearDown]
        public void DestroyCourse()
        {
            Object.DestroyImmediate(_course);
        }

        void StartMatch()
        {
            Sim = new GameSimulation(Config);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Assert.AreEqual(MatchPhase.Fighting, Sim.Phase);
            Sim.ClearEvents();
        }

        MonsterState Me => Sim.Monsters[0];

        int Events(SimEventKind kind, int device)
        {
            return Sim.Events.Count(e => e.Kind == kind && e.Building == device);
        }

        [Test]
        public void NormalMatch_HasNoDevices()
        {
            Config.Course = null;
            var plain = new GameSimulation(Config);
            Assert.AreEqual(0, plain.Devices.Length);
            Assert.AreEqual(2, Config.BuildLayout().Length);
            Assert.AreEqual(0, Config.BuildBlockers().Length);
        }

        [Test]
        public void Course_AddsItsBuildingsFencesAndStarts()
        {
            Assert.AreEqual(3, Sim.Buildings.Length, "the course building comes after the arena's two");
            Assert.AreEqual(new Vector2(-20f, 10f), Sim.Buildings[2].Position);
            Assert.AreEqual(1, Config.BuildBlockers().Length);
            Assert.AreEqual(Start0, Me.Position);
            Assert.AreEqual(Start1, Sim.Monsters[1].Position);
        }

        [Test]
        public void Fence_StopsAMonster()
        {
            Me.Position = new Vector2(-20f, -8f);
            RunSeconds(2f, new MonsterInput { Move = Vector2.up, Aim = new Vector2(-20f, 20f) });
            Assert.LessOrEqual(Me.Position.y, -0.5f - Config.MonsterRadius + 0.01f);
        }

        [Test]
        public void HoldSwitch_IsOnOnlyWhileAMonsterStandsOnIt()
        {
            Me.Position = _course.Devices[HoldSwitch].Position;
            TickOnce();
            Assert.IsTrue(Sim.Devices[HoldSwitch].Active);
            Me.Position = new Vector2(0f, -6f);
            TickOnce();
            Assert.IsFalse(Sim.Devices[HoldSwitch].Active);
            Assert.AreEqual(2, Events(SimEventKind.DeviceChanged, HoldSwitch), "one event on, one off");
        }

        [Test]
        public void LatchSwitch_StaysOnAfterTheMonsterLeaves()
        {
            Me.Position = _course.Devices[LatchSwitch].Position;
            TickOnce();
            Me.Position = new Vector2(0f, 20f);
            RunSeconds(1f);
            Assert.IsTrue(Sim.Devices[LatchSwitch].Active);
            Assert.AreEqual(1, Events(SimEventKind.DeviceChanged, LatchSwitch));
        }

        [Test]
        public void Switch_IsNotPressedFromTheAir()
        {
            Me.Position = _course.Devices[HoldSwitch].Position;
            Me.Height = Config.DeviceTriggerMaxHeight + 2f;
            TickOnce();
            Assert.IsFalse(Sim.Devices[HoldSwitch].Active);
        }

        [Test]
        public void Door_BlocksUntilItsSwitchIsOn_ThenLetsTheMonsterThrough()
        {
            // Arrange: walk east into the shut door.
            var east = new MonsterInput { Move = Vector2.right, Aim = new Vector2(30f, 10f) };
            Me.Position = new Vector2(3f, 10f);
            RunSeconds(1.5f, east);
            Assert.Less(Me.Position.x, 8f - 0.5f - Config.MonsterRadius + 0.01f, "a shut door stops the monster");

            // Act: press the switch that latches it open, then walk again.
            Me.Position = _course.Devices[LatchSwitch].Position;
            RunSeconds(1f);
            Assert.AreEqual(1f, Sim.Devices[LatchDoor].Open, 0.0001f);
            Me.Position = new Vector2(3f, 10f);
            RunSeconds(1.5f, east);

            // Assert
            Assert.Greater(Me.Position.x, 10f, "an open door lets the monster through");
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.DeviceChanged && e.Building == LatchDoor && e.Value == 1f));
        }

        [Test]
        public void Door_ShutsAgainWhenAHoldSwitchIsReleased()
        {
            Me.Position = _course.Devices[HoldSwitch].Position;
            RunSeconds(1f);
            Assert.AreEqual(1f, Sim.Devices[SwitchDoor].Open, 0.0001f);
            Me.Position = new Vector2(0f, -6f);
            RunSeconds(1f);
            Assert.AreEqual(0f, Sim.Devices[SwitchDoor].Open, 0.0001f);
        }

        [Test]
        public void LockedDoor_OpensOnlyForAMonsterWithAKey_AndUsesTheKey()
        {
            // Arrange: touching it without a key does nothing.
            Vector2 atDoor = new Vector2(8f - 0.5f - Config.MonsterRadius - 0.5f, -10f);
            Me.Position = atDoor;
            RunSeconds(1f);
            Assert.IsFalse(Sim.Devices[LockedDoor].Active);
            Assert.AreEqual(0f, Sim.Devices[LockedDoor].Open);

            // Act
            Me.Position = _course.Devices[KeyPickup].Position;
            TickOnce();
            Assert.AreEqual(1, Me.Items[(int)ItemKind.Key]);
            Me.Position = atDoor;
            RunSeconds(1f);

            // Assert
            Assert.IsTrue(Sim.Devices[LockedDoor].Active);
            Assert.AreEqual(1f, Sim.Devices[LockedDoor].Open, 0.0001f);
            Assert.AreEqual(0, Me.Items[(int)ItemKind.Key], "the key is used up");
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.DeviceChanged && e.Building == LockedDoor && e.Value == 2f), "unlocking is reported once");
        }

        [Test]
        public void Pickup_IsTakenOnce()
        {
            Me.Position = _course.Devices[SnackPickup].Position;
            RunSeconds(0.2f);
            Assert.AreEqual(1, Me.Items[(int)ItemKind.Snack]);
            Assert.IsTrue(Sim.Devices[SnackPickup].Active);
            Assert.AreEqual(1, Events(SimEventKind.PickupTaken, SnackPickup));
        }

        [Test]
        public void Snack_HealsAHurtMonster_AndIsKeptByAHealthyOne()
        {
            // Arrange
            Me.Position = _course.Devices[SnackPickup].Position;
            TickOnce();
            var eat = new MonsterInput { UseItem = (byte)((int)ItemKind.Snack + 1), Aim = Me.Position + Vector2.up };

            // Act and assert: at full health nothing happens.
            TickOnce(eat);
            Assert.AreEqual(1, Me.Items[(int)ItemKind.Snack]);

            // Act and assert: when hurt it heals, by the configured amount, up to the maximum.
            Me.Health = Config.MaxHealth - 60f;
            TickOnce(eat);
            Assert.AreEqual(0, Me.Items[(int)ItemKind.Snack]);
            Assert.AreEqual(Config.MaxHealth - 60f + Config.SnackHeal, Me.Health, 0.0001f);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.ItemUsed));

            // With none left, nothing happens.
            TickOnce(eat);
            Assert.AreEqual(Config.MaxHealth - 60f + Config.SnackHeal, Me.Health, 0.0001f);
        }

        [Test]
        public void Checkpoint_IsRemembered_AndOnlyMovesForward()
        {
            Me.Position = _course.Devices[SecondCheckpoint].Position;
            TickOnce();
            Assert.AreEqual(SecondCheckpoint, Me.Checkpoint);
            Me.Position = _course.Devices[FirstCheckpoint].Position;
            TickOnce();
            Assert.AreEqual(SecondCheckpoint, Me.Checkpoint, "an earlier checkpoint does not replace a later one");
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.CheckpointReached));
        }

        [Test]
        public void ReturnToCheckpoint_PutsTheMonsterThere_OrAtItsStart()
        {
            Me.Position = new Vector2(5f, 20f);
            Sim.ReturnToCheckpoint(0);
            Assert.AreEqual(Start0, Me.Position, "with no checkpoint the monster returns to its start");

            Me.Position = _course.Devices[FirstCheckpoint].Position;
            TickOnce();
            Me.Position = new Vector2(5f, 20f);
            Me.Height = 4f;
            Me.Velocity = Vector2.one;
            Sim.ReturnToCheckpoint(0);
            Assert.AreEqual(_course.Devices[FirstCheckpoint].Position, Me.Position);
            Assert.AreEqual(0f, Me.Height);
            Assert.AreEqual(Vector2.zero, Me.Velocity);
        }

        [Test]
        public void Platform_CarriesAStandingMonster_ToTheOtherEnd()
        {
            DeviceState raft = Sim.Devices[Raft];
            Me.Position = raft.Position;
            RunSeconds(_course.Devices[Raft].PauseSeconds + (14f / _course.Devices[Raft].Speed) + 0.2f);
            Assert.AreEqual(_course.Devices[Raft].PathEnd.y, raft.Position.y, 0.2f);
            Assert.AreEqual(raft.Position.y, Me.Position.y, 0.01f, "the monster rode along");
            Assert.AreEqual(raft.Position.x, Me.Position.x, 0.01f);
        }

        [Test]
        public void Platform_DoesNotCarryAMonsterInTheAirAboveIt()
        {
            DeviceState raft = Sim.Devices[Raft];
            Vector2 start = raft.Position;
            Me.Position = start;
            for (int i = 0; i < 60; i++)
            {
                Me.Height = 5f;
                Me.VerticalSpeed = 0f;
                TickOnce();
            }

            Assert.Greater(raft.Position.y, start.y + 1f, "the raft has left");
            Assert.AreEqual(start.y, Me.Position.y, 0.01f, "the monster above it stayed where it was");
        }

        [Test]
        public void Platform_WaitsAtEachEnd_AndComesBack()
        {
            DeviceState raft = Sim.Devices[Raft];
            DeviceSpec spec = _course.Devices[Raft];
            float oneWay = 14f / spec.Speed;
            RunSeconds(spec.PauseSeconds * 0.5f);
            Assert.AreEqual(spec.Position, raft.Position, "it waits before leaving");
            RunSeconds((spec.PauseSeconds * 0.5f) + oneWay + (spec.PauseSeconds * 0.5f));
            Assert.AreEqual(spec.PathEnd.y, raft.Position.y, 0.2f, "it is waiting at the far end");
            RunSeconds((spec.PauseSeconds * 0.5f) + oneWay + 0.1f);
            Assert.AreEqual(spec.Position.y, raft.Position.y, 0.2f, "it came back");
        }

        [Test]
        public void Moat_KeepsAWalkingMonsterOut()
        {
            Me.Position = new Vector2(10.5f, -5f);
            RunSeconds(1.5f, new MonsterInput { Move = Vector2.right, Aim = new Vector2(40f, -5f) });
            Assert.LessOrEqual(Me.Position.x, 12f + 0.06f, "the monster stops at the bank");
        }

        [Test]
        public void Moat_IsCrossedOnThePlatform_OrInTheAir()
        {
            // On the raft, in the middle of the water.
            DeviceState raft = Sim.Devices[Raft];
            Me.Position = raft.Position;
            RunSeconds(_course.Devices[Raft].PauseSeconds + 1.5f);
            Assert.Greater(Me.Position.y, -15f + 4f);
            Assert.AreEqual(16f, Me.Position.x, 0.01f, "the monster is over the water, on the raft");

            // In the air over the water, away from the raft.
            Me.Position = new Vector2(16f, 0f);
            Me.Height = 5f;
            Me.VerticalSpeed = 0f;
            TickOnce();
            Assert.AreEqual(new Vector2(16f, 0f), Me.Position, "a monster in the air is not pushed out");

            // Coming down into the water puts it on the bank.
            Me.Height = 0f;
            TickOnce();
            Assert.IsFalse(Mathf.Abs(Me.Position.x - 16f) < 4f && Mathf.Abs(Me.Position.y + 8f) < 10f, "a monster that lands in the water is moved to the bank: " + Me.Position);
        }

        [Test]
        public void Progress_SavedAndRestored_PutsTheCourseBackAsItWas()
        {
            // Arrange: take the key, the snack, open the latch door and the locked door, reach a checkpoint.
            Me.Position = _course.Devices[KeyPickup].Position;
            TickOnce();
            Me.Position = _course.Devices[SnackPickup].Position;
            TickOnce();
            Me.Position = _course.Devices[LatchSwitch].Position;
            TickOnce();
            Me.Position = new Vector2(8f - 0.5f - Config.MonsterRadius - 0.5f, -10f);
            RunSeconds(1f);
            Me.Position = _course.Devices[SecondCheckpoint].Position;
            TickOnce();
            Me.Health = 42f;
            CourseProgress saved = JsonUtility.FromJson<CourseProgress>(JsonUtility.ToJson(Sim.ExportProgress(0)));

            // Act: a fresh match, then restore.
            StartMatch();
            Sim.ImportProgress(0, saved);
            RunSeconds(0.1f);

            // Assert
            Assert.AreEqual(_course.Devices[SecondCheckpoint].Position, Me.Position);
            Assert.AreEqual(SecondCheckpoint, Me.Checkpoint);
            Assert.AreEqual(0, Me.Items[(int)ItemKind.Key], "the key was already used");
            Assert.AreEqual(1, Me.Items[(int)ItemKind.Snack]);
            Assert.AreEqual(42f, Me.Health, 0.0001f);
            Assert.IsTrue(Sim.Devices[KeyPickup].Active && Sim.Devices[SnackPickup].Active, "taken items stay taken");
            Assert.AreEqual(1f, Sim.Devices[LatchDoor].Open, 0.0001f, "the latched door is open");
            Assert.AreEqual(1f, Sim.Devices[LockedDoor].Open, 0.0001f, "the unlocked door is open");
            Assert.AreEqual(0f, Sim.Devices[SwitchDoor].Open, 0.0001f, "the hold door is shut");
            Assert.AreEqual(0, Sim.Events.Count(e => e.Kind == SimEventKind.PickupTaken), "nothing is picked up twice");
        }

        [Test]
        public void Progress_ThatDoesNotFitTheCourse_IsCutDownToWhatIsPossible()
        {
            var forged = new CourseProgress
            {
                Checkpoint = 500,
                Items = new[] { 99, 99, 99 },
                DeviceActive = new[] { true, true },
                Health = 99999f
            };

            Sim.ImportProgress(0, forged);

            Assert.AreEqual(-1, Me.Checkpoint);
            Assert.AreEqual(Start0, Me.Position);
            Assert.AreEqual(0, Me.Items.Sum(), "items cannot exceed the pickups already taken");
            Assert.AreEqual(Config.MaxHealth, Me.Health);
            Assert.IsFalse(Sim.Devices[HoldSwitch].Active, "a hold switch is never restored as pressed");
        }

        [Test]
        public void Progress_NullOrShort_IsHarmless()
        {
            Sim.ImportProgress(0, null);
            Sim.ImportProgress(0, new CourseProgress { Items = null, DeviceActive = null, Checkpoint = FirstCheckpoint });
            Assert.AreEqual(-1, Me.Checkpoint, "a checkpoint that was not reached is not accepted");
        }

        [Test]
        public void EndlessMatch_DoesNotRunOutOfTime()
        {
            Config.Endless = true;
            StartMatch();
            float before = Sim.PhaseTimer;
            RunSeconds(5f);
            Assert.AreEqual(before, Sim.PhaseTimer);
            Assert.AreEqual(MatchPhase.Fighting, Sim.Phase);
        }

        [Test]
        public void TrainingDummy_CannotBeBeaten_AndRecovers()
        {
            Config.TrainingDummy = true;
            StartMatch();
            MonsterState dummy = Sim.Monsters[1];
            dummy.Health = 0.5f;
            Sim.ApplyHazardHit(1, 50f, Vector2.zero);
            TickOnce();
            Assert.AreEqual(MatchPhase.Fighting, Sim.Phase);
            Assert.GreaterOrEqual(dummy.Health, 1f);
            RunSeconds(2f);
            Assert.Greater(dummy.Health, 10f);
        }

        [Test]
        public void StartHealth_AppliesWhenSet()
        {
            Config.StartHealth = 70f;
            StartMatch();
            Assert.AreEqual(70f, Me.Health);
        }
    }
}
