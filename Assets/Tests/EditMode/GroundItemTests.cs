using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 075: snacks rise from the ground during a match, one is carried in a pouch, and eating it takes
    /// a moment that a hit interrupts. The rules decide where and when; clients follow from events.
    /// </summary>
    public sealed class GroundItemTests : SimulationTestBase
    {
        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        static readonly Vector2 Open = Vector2.zero;
        static readonly MonsterInput Eat = new MonsterInput { UseItem = (byte)ItemKind.Snack + 1 };

        void Give(GroundItemKind kind)
        {
            Me.Position = Open;
            Sim.SpawnGroundItem(kind, Open);
            TickOnce();
            Assert.AreEqual((int)kind, Me.Pouch, "picked up");
            Sim.ClearEvents();
        }

        [Test]
        public void Spawn_BeforeTheFirstWait_NothingThenOneThenAnotherAfterTheInterval()
        {
            // Arrange: monsters out of the way, so nothing is picked up.
            Me.Position = new Vector2(-24f, -24f);
            Foe.Position = new Vector2(24f, 24f);

            // Act & Assert
            RunSeconds(Config.GroundItemFirstSeconds - 0.5f);
            Assert.AreEqual(0, Sim.GroundItems.Count);
            RunSeconds(1f);
            Assert.AreEqual(1, Sim.GroundItems.Count);
            RunSeconds(Config.GroundItemIntervalSeconds);
            Assert.AreEqual(2, Sim.GroundItems.Count);
            Assert.AreEqual(2, Sim.Events.Count(e => e.Kind == SimEventKind.ItemSpawned));
        }

        [Test]
        public void Spawn_ManyIntervals_NeverMoreThanTheMostAndClearOfBuildingsAndEachOther()
        {
            // Arrange
            Config.GroundItemIntervalSeconds = 0.2f;
            Me.Position = new Vector2(-24f, -24f);
            Foe.Position = new Vector2(24f, 24f);
            int most = 0;

            // Act
            for (int second = 0; second < 30; second++)
            {
                RunSeconds(1f);
                most = Mathf.Max(most, Sim.GroundItems.Count);
            }

            // Assert
            Assert.AreEqual(Config.GroundItemMax, most);
            foreach (GroundItem item in Sim.GroundItems)
            {
                foreach (BuildingState building in Sim.Buildings)
                {
                    float half = Config.SpecOf(building.Size).FootprintHalfSize;
                    Assert.Greater(CollisionMath.DistanceToSquare(item.Position, building.Position, half), Config.GroundItemRadius, "an item off the buildings");
                }

                foreach (GroundItem other in Sim.GroundItems.Where(o => o != item))
                {
                    Assert.GreaterOrEqual((other.Position - item.Position).magnitude, Config.GroundItemSpacing, "items apart");
                }
            }
        }

        [Test]
        public void Pickup_GroundItemsOff_WhatIsPutDownCanStillBeTaken()
        {
            // Arrange: off, as on the training ground and in the tutorial (story 079), which puts its own things down.
            Config.GroundItems = false;
            Me.Position = Open;
            Sim.SpawnGroundItem(GroundItemKind.SnackSmall, Open);

            // Act
            TickOnce();

            // Assert
            Assert.AreEqual((int)GroundItemKind.SnackSmall, Me.Pouch);
            Assert.AreEqual(0, Sim.GroundItems.Count);
        }

        [Test]
        public void Spawn_GroundItemsOff_NothingRises()
        {
            // Arrange: the training ground's settings.
            Config.GroundItems = false;

            // Act
            RunSeconds(Config.GroundItemFirstSeconds + (Config.GroundItemIntervalSeconds * 3f));

            // Assert
            Assert.AreEqual(0, Sim.GroundItems.Count);
        }

        [Test]
        public void Pickup_WalkingOverASnackWithAnEmptyPouch_TakesIt()
        {
            // Arrange
            Me.Position = Open + new Vector2(5f, 0f);
            GroundItem snack = Sim.SpawnGroundItem(GroundItemKind.SnackMedium, Open);

            // Act
            Me.Position = Open;
            TickOnce();

            // Assert
            Assert.AreEqual((int)GroundItemKind.SnackMedium, Me.Pouch);
            Assert.AreEqual(0, Sim.GroundItems.Count);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.ItemPicked && e.Monster == 0 && e.ThrowId == snack.Id));
        }

        [Test]
        public void Pickup_PouchAlreadyFull_LeavesTheSnackOnTheGround()
        {
            // Arrange
            Give(GroundItemKind.SnackSmall);

            // Act
            Sim.SpawnGroundItem(GroundItemKind.SnackLarge, Me.Position);
            TickOnce();

            // Assert
            Assert.AreEqual((int)GroundItemKind.SnackSmall, Me.Pouch);
            Assert.AreEqual(1, Sim.GroundItems.Count);
        }

        [Test]
        public void Eat_ASnackInThePouch_TakesItsTimeThenHealsByItsSize()
        {
            // Arrange
            Give(GroundItemKind.SnackMedium);
            Me.Health = 50f;

            // Act
            TickOnce(Eat);
            bool eating = Me.Action == MonsterAction.Eating;
            RunSeconds(Config.SnackEatSeconds * 0.5f, new MonsterInput { Move = Vector2.right });
            float halfway = Me.Health;
            bool stoodStill = Me.Velocity.sqrMagnitude < 0.0001f;
            RunSeconds(Config.SnackEatSeconds);

            // Assert
            Assert.IsTrue(eating, "eating takes a moment");
            Assert.IsTrue(stoodStill, "the monster stands still to eat");
            Assert.AreEqual(50f, halfway, "nothing is healed before it is eaten");
            Assert.AreEqual(50f + Config.SnackHeals[(int)GroundItemKind.SnackMedium], Me.Health, 0.001f);
            Assert.AreEqual(MonsterState.NoItem, Me.Pouch);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.SnackEaten && e.Monster == 0));
        }

        [Test]
        public void Eat_NearlyFull_HealsNoHigherThanTheMost()
        {
            // Arrange
            Give(GroundItemKind.SnackLarge);
            Me.Health = Config.MaxHealth - 5f;

            // Act
            TickOnce(Eat);
            RunSeconds(Config.SnackEatSeconds + Step);

            // Assert
            Assert.AreEqual(Config.MaxHealth, Me.Health, 0.001f);
        }

        [Test]
        public void Eat_FullHealth_KeepsTheSnack()
        {
            // Arrange
            Give(GroundItemKind.SnackSmall);

            // Act
            TickOnce(Eat);

            // Assert
            Assert.AreEqual(MonsterAction.Free, Me.Action);
            Assert.AreEqual((int)GroundItemKind.SnackSmall, Me.Pouch);
        }

        [Test]
        public void Eat_HitWhileEating_StopsAndTheSnackStaysInThePouch()
        {
            // Arrange
            Give(GroundItemKind.SnackMedium);
            Me.Health = 50f;
            TickOnce(Eat);

            // Act: the opponent slaps the eating monster.
            Foe.Position = Me.Position + new Vector2(2f, 0f);
            TickOnce(default, new MonsterInput { Slap = true, Aim = Me.Position });
            RunSeconds(Config.SnackEatSeconds + Step);

            // Assert
            Assert.Less(Me.Health, 50f, "it was hurt, not healed");
            Assert.AreEqual((int)GroundItemKind.SnackMedium, Me.Pouch);
            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.SnackEaten));
        }

        [Test]
        public void NewMatch_EmptiesTheGroundAndThePouch()
        {
            // Arrange
            Give(GroundItemKind.SnackSmall);
            Sim.SpawnGroundItem(GroundItemKind.SnackLarge, new Vector2(10f, -10f));
            Foe.Health = 0f;
            RunSeconds(Step * 2f);

            // Act
            bool began = Sim.BeginMatch();

            // Assert
            Assert.IsTrue(began);
            Assert.AreEqual(0, Sim.GroundItems.Count);
            Assert.AreEqual(MonsterState.NoItem, Me.Pouch);
        }

        [Test]
        public void MonsterSnapshot_CarriesThePouchAndEating()
        {
            // Arrange
            Give(GroundItemKind.SnackLarge);
            Me.Health = 40f;
            TickOnce(Eat);
            TickOnce();

            // Act
            MonsterSnapshot snapshot = MonsterSnapshot.From(Me);

            // Assert
            Assert.AreEqual((int)GroundItemKind.SnackLarge, snapshot.Pouch);
            Assert.AreEqual((byte)MonsterAction.Eating, snapshot.Action);
            Assert.Greater(snapshot.GrabProgress, 0f, "the eating shows as progress, as a pull does");
        }

        [Test]
        public void Sanitize_PouchOrActionThatCannotBe_IsRefused()
        {
            // Arrange
            var snapshot = new Snapshot { Count = 2, Phase = (byte)MatchPhase.Fighting, Winner = MatchRules.Undecided };
            MonsterSnapshot monster = snapshot.Monster0;
            monster.Held = MonsterState.NoBuilding;
            monster.Grabbing = MonsterState.NoBuilding;
            monster.Pouch = GroundItem.KindCount;
            snapshot.Monster0 = monster;
            MonsterSnapshot other = snapshot.Monster1;
            other.Held = MonsterState.NoBuilding;
            other.Grabbing = MonsterState.NoBuilding;
            snapshot.Monster1 = other;

            // Act & Assert
            Assert.IsFalse(NetProtocol.TrySanitize(ref snapshot, 10, 196f), "a pouch kind that does not exist");
            monster.Pouch = (int)GroundItemKind.SnackSmall;
            monster.Action = (byte)MonsterAction.Eating + 1;
            snapshot.Monster0 = monster;
            Assert.IsFalse(NetProtocol.TrySanitize(ref snapshot, 10, 196f), "an action that does not exist");
            monster.Action = (byte)MonsterAction.Eating;
            snapshot.Monster0 = monster;
            Assert.IsTrue(NetProtocol.TrySanitize(ref snapshot, 10, 196f));
        }

        [TestCase(SimEventKind.ItemSpawned)]
        [TestCase(SimEventKind.ItemPicked)]
        [TestCase(SimEventKind.SnackEaten)]
        public void Sanitize_ItemEvent_NeedsAKindThatExists(SimEventKind kind)
        {
            var good = new SimEvent { Kind = kind, Other = -1, Size = (byte)GroundItemKind.SnackLarge };
            var bad = new SimEvent { Kind = kind, Other = -1, Size = GroundItem.KindCount };
            Assert.IsTrue(NetProtocol.TrySanitize(ref good, 10, 0, 3));
            Assert.IsFalse(NetProtocol.TrySanitize(ref bad, 10, 0, 3));
        }

        [Test]
        public void SavedBindings_NewFormat_ComesBackWithTheEatKey()
        {
            // Arrange
            var paths = new string[LocalPlayerInput.SlotCount];
            for (int i = 0; i < paths.Length; i++)
            {
                paths[i] = string.Empty;
            }

            paths[(int)RebindSlot.Eat] = "<Keyboard>/f";

            // Act
            string[] back = LocalPlayerInput.SavedPaths(LocalPlayerInput.FormatSaved(paths));

            // Assert
            Assert.AreEqual("<Keyboard>/f", back[(int)RebindSlot.Eat]);
        }

        [Test]
        public void SavedBindings_OldNinePathText_DoesNotGiveItsLockOnKeyToEating()
        {
            // Arrange: before story 072 the ninth path was lock-on's.
            const string old = "||||||||<Keyboard>/t";

            // Act
            string[] back = LocalPlayerInput.SavedPaths(old);

            // Assert
            Assert.AreEqual(string.Empty, back[(int)RebindSlot.Eat]);
        }
    }
}
