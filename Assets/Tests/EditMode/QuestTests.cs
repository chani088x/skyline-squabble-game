using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>The quest tracker and the save file's text form (story-024-training-ground.md).</summary>
    public sealed class QuestTests
    {
        const int Player = 0;
        const int Opponent = 1;
        const int PlateDevice = 0;
        const int GateDevice = 1;

        CourseLayout _course;
        QuestLine _line;
        QuestTracker _tracker;
        readonly List<Object> _created = new List<Object>();

        [SetUp]
        public void CreateQuests()
        {
            _course = Make<CourseLayout>();
            _course.Devices = new[]
            {
                new DeviceSpec { Kind = DeviceKind.Switch, Name = "plate" },
                new DeviceSpec { Kind = DeviceKind.Door, Name = "gate" }
            };

            _line = Make<QuestLine>();
            _line.Quests = new[]
            {
                Quest("warm-up", new QuestObjective { Text = "jump", Event = SimEventKind.Jumped, Count = 3, Item = -1, DeviceValue = -1f }),
                Quest(
                    "fight",
                    new QuestObjective { Text = "hit", Event = SimEventKind.ThrowLanded, MustHitOpponent = true, Count = 1, Item = -1, DeviceValue = -1f },
                    new QuestObjective { Text = "slap", Event = SimEventKind.Slapped, Count = 1, Item = -1, DeviceValue = -1f }),
                Quest(
                    "gate",
                    new QuestObjective { Text = "plate", Event = SimEventKind.DeviceChanged, Device = "plate", DeviceValue = 1f, Count = 1, Item = -1 },
                    new QuestObjective { Text = "key", Event = SimEventKind.PickupTaken, Item = (int)ItemKind.Key, Count = 1, DeviceValue = -1f })
            };
            _tracker = new QuestTracker(_line, _course, Player);
        }

        [TearDown]
        public void DestroyQuests()
        {
            foreach (Object created in _created)
            {
                Object.DestroyImmediate(created);
            }

            _created.Clear();
        }

        T Make<T>() where T : ScriptableObject
        {
            T made = ScriptableObject.CreateInstance<T>();
            _created.Add(made);
            return made;
        }

        QuestDefinition Quest(string title, params QuestObjective[] objectives)
        {
            QuestDefinition quest = Make<QuestDefinition>();
            quest.Title = title;
            quest.Objectives = objectives;
            return quest;
        }

        void Send(SimEventKind kind, int monster = Player, int other = -1, int device = 0, float value = 0f, int item = 0)
        {
            var simEvent = new SimEvent { Kind = kind, Monster = (sbyte)monster, Other = (sbyte)other, Building = (short)device, Value = value, Size = (byte)item };
            _tracker.Handle(in simEvent);
        }

        [Test]
        public void Objective_CountsMatchingEvents_UpToWhatItNeeds()
        {
            var progress = new List<int>();
            _tracker.ObjectiveProgressed += (objective, count) => progress.Add(count);

            Send(SimEventKind.Jumped);
            Send(SimEventKind.Jumped, Opponent);
            Send(SimEventKind.Dashed);
            Send(SimEventKind.Jumped);

            Assert.AreEqual(2, _tracker.CountOf(0), "only the player's jumps count");
            CollectionAssert.AreEqual(new[] { 1, 2 }, progress);
            Assert.AreEqual(0, _tracker.Stage);
        }

        [Test]
        public void Quest_FinishesWhenEveryObjectiveIsMet_AndTheNextBegins()
        {
            var finished = new List<int>();
            _tracker.StageCompleted += finished.Add;

            Send(SimEventKind.Jumped);
            Send(SimEventKind.Jumped);
            Send(SimEventKind.Jumped);

            CollectionAssert.AreEqual(new[] { 0 }, finished);
            Assert.AreEqual(1, _tracker.Stage);
            Assert.AreEqual("fight", _tracker.Current.Title);
        }

        [Test]
        public void ThrowObjective_NeedsAHitOnTheOpponent()
        {
            Send(SimEventKind.Jumped);
            Send(SimEventKind.Jumped);
            Send(SimEventKind.Jumped);

            Send(SimEventKind.ThrowLanded, Player, -1);
            Assert.AreEqual(0, _tracker.CountOf(0), "a miss does not count");
            Send(SimEventKind.ThrowLanded, Opponent, Player);
            Assert.AreEqual(0, _tracker.CountOf(0), "being hit does not count");
            Send(SimEventKind.ThrowLanded, Player, Opponent);
            Assert.AreEqual(1, _tracker.CountOf(0));
        }

        [Test]
        public void DeviceObjective_NeedsTheNamedDeviceAndTheRightChange()
        {
            Send(SimEventKind.DeviceChanged, -1, -1, GateDevice, 1f);
            Send(SimEventKind.DeviceChanged, Player, -1, PlateDevice, 0f);
            Send(SimEventKind.PickupTaken, Player, -1, 5, 1f, (int)ItemKind.Snack);
            int[] before = _tracker.ExportCounts();
            Assert.AreEqual(0, before[3] + before[4], "another device, the plate switching off, and another item do not count");

            Send(SimEventKind.DeviceChanged, Player, -1, PlateDevice, 1f);
            Send(SimEventKind.PickupTaken, Player, -1, 5, 1f, (int)ItemKind.Key);
            int[] after = _tracker.ExportCounts();
            Assert.AreEqual(1, after[3]);
            Assert.AreEqual(1, after[4]);
        }

        [Test]
        public void SomethingDoneEarly_IsCreditedWhenItsQuestComes()
        {
            // Arrange: the plate is pressed and the key taken while the first quest is still open.
            var finished = new List<int>();
            bool all = false;
            _tracker.StageCompleted += finished.Add;
            _tracker.AllCompleted += () => all = true;
            Send(SimEventKind.DeviceChanged, Player, -1, PlateDevice, 1f);
            Send(SimEventKind.PickupTaken, Player, -1, 5, 1f, (int)ItemKind.Key);
            Assert.AreEqual(0, _tracker.Stage, "later quests do not finish before earlier ones");

            // Act
            Send(SimEventKind.Jumped);
            Send(SimEventKind.Jumped);
            Send(SimEventKind.Jumped);
            Send(SimEventKind.Slapped);
            Send(SimEventKind.ThrowLanded, Player, Opponent);

            // Assert: the last quest was already met, so it finishes with the second.
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, finished);
            Assert.IsTrue(_tracker.IsComplete);
            Assert.IsTrue(all);
            Assert.IsNull(_tracker.Current);
        }

        [Test]
        public void AllCompleted_IsRaisedOnce_AndLaterEventsAreIgnored()
        {
            int times = 0;
            _tracker.AllCompleted += () => times++;
            for (int i = 0; i < 3; i++)
            {
                Send(SimEventKind.Jumped);
            }

            Send(SimEventKind.Slapped);
            Send(SimEventKind.ThrowLanded, Player, Opponent);
            Send(SimEventKind.DeviceChanged, Player, -1, PlateDevice, 1f);
            Send(SimEventKind.PickupTaken, Player, -1, 5, 1f, (int)ItemKind.Key);
            Send(SimEventKind.Jumped);
            Assert.AreEqual(1, times);
        }

        [Test]
        public void SavedCounts_RestoreTheSamePoint()
        {
            Send(SimEventKind.Jumped);
            Send(SimEventKind.Jumped);
            Send(SimEventKind.Jumped);
            Send(SimEventKind.Slapped);
            int[] saved = _tracker.ExportCounts();
            int stage = _tracker.Stage;

            var restored = new QuestTracker(_line, _course, Player);
            restored.Restore(stage, saved);

            Assert.AreEqual(1, restored.Stage);
            Assert.AreEqual(0, restored.CountOf(0));
            Assert.AreEqual(1, restored.CountOf(1));
            CollectionAssert.AreEqual(saved, restored.ExportCounts());
        }

        [Test]
        public void Restore_DoesNotTrustAStageItsCountsDoNotSupport()
        {
            _tracker.Restore(2, new[] { 3, 0, 0, 0, 0 });
            Assert.AreEqual(1, _tracker.Stage, "the second quest is not met, so the tracker stops there");

            _tracker.Restore(99, new[] { 999, 999, 999, 999, 999, 999, 999 });
            Assert.AreEqual(3, _tracker.Stage);
            CollectionAssert.AreEqual(new[] { 3, 1, 1, 1, 1 }, _tracker.ExportCounts(), "counts are cut down to what each objective needs");

            _tracker.Restore(-5, null);
            Assert.AreEqual(0, _tracker.Stage);
            CollectionAssert.AreEqual(new[] { 0, 0, 0, 0, 0 }, _tracker.ExportCounts());
        }

        [Test]
        public void Restore_NeverGoesPastTheSavedStage()
        {
            // Counts that would allow stage 2, but the save says the player was on stage 1.
            _tracker.Restore(1, new[] { 3, 1, 1, 0, 0 });
            Assert.AreEqual(1, _tracker.Stage);
        }

        [Test]
        public void SaveText_RoundTrips()
        {
            var data = new SaveData
            {
                TrainingStarted = true,
                Stage = 2,
                ObjectiveCounts = new[] { 3, 1, 0 },
                ElapsedSeconds = 73.5f,
                BestSeconds = 61f
            };
            data.Course.Checkpoint = 4;
            data.Course.Items = new[] { 1, 0, 0 };
            data.Course.DeviceActive = new[] { true, false, true };
            data.Course.Health = 80f;

            SaveLoadResult result = SaveCodec.Parse(SaveCodec.ToText(data), out SaveData read);

            Assert.AreEqual(SaveLoadResult.Loaded, result);
            Assert.IsTrue(read.TrainingStarted);
            Assert.AreEqual(2, read.Stage);
            CollectionAssert.AreEqual(new[] { 3, 1, 0 }, read.ObjectiveCounts);
            Assert.AreEqual(4, read.Course.Checkpoint);
            CollectionAssert.AreEqual(new[] { 1, 0, 0 }, read.Course.Items);
            CollectionAssert.AreEqual(new[] { true, false, true }, read.Course.DeviceActive);
            Assert.AreEqual(80f, read.Course.Health);
            Assert.AreEqual(73.5f, read.ElapsedSeconds);
            Assert.AreEqual(61f, read.BestSeconds);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("not json at all")]
        [TestCase("{\"Version\":1,\"Stage\":")]
        [TestCase("{\"Version\":0}")]
        [TestCase("{\"Version\":-3,\"Stage\":2}")]
        public void SaveText_ThatIsBroken_IsReportedAndGivesAFreshSave(string text)
        {
            SaveLoadResult result = SaveCodec.Parse(text, out SaveData read);
            Assert.AreEqual(SaveLoadResult.Corrupt, result);
            Assert.IsFalse(read.TrainingStarted);
            Assert.AreEqual(0, read.Stage);
        }

        [Test]
        public void SaveText_FromANewerGame_IsNotUsed()
        {
            string text = "{\"Version\":" + (SaveData.CurrentVersion + 1) + ",\"TrainingStarted\":true,\"Stage\":4}";
            Assert.AreEqual(SaveLoadResult.NewerVersion, SaveCodec.Parse(text, out SaveData read));
            Assert.IsFalse(read.TrainingStarted);
        }

        [Test]
        public void SaveText_ThatIsHuge_IsRefused()
        {
            string text = "{\"Version\":1,\"SavedAtUtc\":\"" + new string('x', SaveCodec.MaxCharacters) + "\"}";
            Assert.AreEqual(SaveLoadResult.TooLarge, SaveCodec.Parse(text, out _));
        }

        [Test]
        public void SaveText_WithImpossibleValues_IsRepaired()
        {
            string text = "{\"Version\":1,\"TrainingStarted\":true,\"Stage\":-7,\"ObjectiveCounts\":[-1,5,100000],"
                + "\"ElapsedSeconds\":-20,\"BestSeconds\":1e30,\"SaveCount\":-4,"
                + "\"Course\":{\"Checkpoint\":3,\"Items\":[-2,70000],\"Health\":-5}}";

            Assert.AreEqual(SaveLoadResult.Loaded, SaveCodec.Parse(text, out SaveData read));

            Assert.AreEqual(0, read.Stage);
            CollectionAssert.AreEqual(new[] { 0, 5, 9999 }, read.ObjectiveCounts);
            Assert.AreEqual(0f, read.ElapsedSeconds);
            Assert.AreEqual(SaveCodec.MaxSeconds, read.BestSeconds);
            Assert.AreEqual(0, read.SaveCount);
            CollectionAssert.AreEqual(new[] { 0, 9999 }, read.Course.Items);
            Assert.AreEqual(0f, read.Course.Health);
            Assert.IsNotNull(read.Course.DeviceActive);
        }

        [Test]
        public void SaveText_WithoutATrainingRun_CarriesNoLeftoverProgress()
        {
            string text = "{\"Version\":1,\"TrainingStarted\":false,\"TrainingCompleted\":true,\"Stage\":3,\"ObjectiveCounts\":[1,1],\"BestSeconds\":55,"
                + "\"Course\":{\"Checkpoint\":2,\"Items\":[1,1,1]}}";
            SaveCodec.Parse(text, out SaveData read);
            Assert.AreEqual(0, read.Stage);
            Assert.AreEqual(0, read.ObjectiveCounts.Length);
            Assert.AreEqual(-1, read.Course.Checkpoint);
            Assert.IsTrue(read.TrainingCompleted, "the record of a finished run is kept");
            Assert.AreEqual(55f, read.BestSeconds);
        }
    }
}
