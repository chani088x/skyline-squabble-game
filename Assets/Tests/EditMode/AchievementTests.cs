using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SkylineSquabble.App;
using SkylineSquabble.EditorTools;
using SkylineSquabble.Gameplay;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>Counting towards the achievements, saving the counts, and the shipped list (story 028).</summary>
    public sealed class AchievementTests
    {
        const int Me = 0;
        const int Foe = 1;
        const float FullHealth = 100f;
        const int ManyThrows = 3;

        static readonly Regex Hangul = new Regex("[\\uAC00-\\uD7A3\\u3131-\\u318E]");

        readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void DestroyCreated()
        {
            foreach (Object created in _created)
            {
                Object.DestroyImmediate(created);
            }

            _created.Clear();
        }

        AchievementDefinition Define(string id, AchievementKind kind, int target)
        {
            var definition = ScriptableObject.CreateInstance<AchievementDefinition>();
            definition.Id = id;
            definition.Kind = kind;
            definition.Target = target;
            _created.Add(definition);
            return definition;
        }

        static SimEvent ThrowLanded(int thrower, int victim, BuildingSize size)
        {
            return new SimEvent { Kind = SimEventKind.ThrowLanded, Monster = (sbyte)thrower, Other = (sbyte)victim, Size = (byte)size };
        }

        [Test]
        public void Count_ReachingTheTarget_UnlocksOnce()
        {
            // Arrange
            AchievementDefinition threeThrows = Define("three", AchievementKind.ThrowHits, ManyThrows);
            var tracker = new AchievementTracker(new[] { threeThrows }, null);
            var unlocked = new List<string>();
            tracker.Unlocked += definition => unlocked.Add(definition.Id);

            // Act
            for (int i = 0; i < ManyThrows + 2; i++)
            {
                tracker.Handle(ThrowLanded(Me, Foe, BuildingSize.Small), Me);
            }

            // Assert
            CollectionAssert.AreEqual(new[] { "three" }, unlocked, "the unlock is announced once, when the target is reached");
            Assert.IsTrue(tracker.IsUnlocked(threeThrows));
            Assert.AreEqual(ManyThrows, tracker.Progress(threeThrows), "progress never shows more than the target");
            Assert.AreEqual(ManyThrows + 2, tracker.Count(AchievementKind.ThrowHits));
            Assert.AreEqual(1, tracker.UnlockedCount);
        }

        [Test]
        public void Throw_ThatHurtsNobody_OrIsTheOpponents_IsNotCounted()
        {
            // Arrange
            var tracker = new AchievementTracker(new[] { Define("throws", AchievementKind.ThrowHits, 1) }, null);

            // Act
            tracker.Handle(ThrowLanded(Me, -1, BuildingSize.Small), Me);
            tracker.Handle(ThrowLanded(Foe, Me, BuildingSize.Large), Me);
            tracker.Handle(new SimEvent { Kind = SimEventKind.Slapped, Monster = Foe, Other = Me }, Me);

            // Assert
            Assert.AreEqual(0, tracker.Count(AchievementKind.ThrowHits));
            Assert.AreEqual(0, tracker.Count(AchievementKind.LargeThrowHits));
            Assert.AreEqual(0, tracker.Count(AchievementKind.Slaps));
            Assert.IsFalse(tracker.Dirty);
        }

        [Test]
        public void LargeBuilding_ThatHits_CountsTwice_AsAThrowAndAsALargeOne()
        {
            // Arrange
            var tracker = new AchievementTracker(new[] { Define("big", AchievementKind.LargeThrowHits, 1) }, null);

            // Act
            tracker.Handle(ThrowLanded(Me, Foe, BuildingSize.Medium), Me);
            bool afterMedium = tracker.IsUnlocked(tracker.Definitions[0]);
            tracker.Handle(ThrowLanded(Me, Foe, BuildingSize.Large), Me);

            // Assert
            Assert.IsFalse(afterMedium, "a medium building is not a large one");
            Assert.IsTrue(tracker.IsUnlocked(tracker.Definitions[0]));
            Assert.AreEqual(2, tracker.Count(AchievementKind.ThrowHits));
        }

        [Test]
        public void RoundWon_AtFullHealth_AgainstTheHardAi_CountsAllThree()
        {
            // Arrange
            var tracker = new AchievementTracker(null, null);

            // Act
            tracker.RoundEnded(Me, Me, FullHealth, FullHealth, true);

            // Assert
            Assert.AreEqual(1, tracker.Count(AchievementKind.RoundsWon));
            Assert.AreEqual(1, tracker.Count(AchievementKind.PerfectRounds));
            Assert.AreEqual(1, tracker.Count(AchievementKind.HardWins));
        }

        [Test]
        public void RoundWon_AfterBeingHurt_IsNotPerfect()
        {
            // Arrange
            var tracker = new AchievementTracker(null, null);

            // Act
            tracker.RoundEnded(Me, Me, FullHealth - 1f, FullHealth, false);

            // Assert
            Assert.AreEqual(1, tracker.Count(AchievementKind.RoundsWon));
            Assert.AreEqual(0, tracker.Count(AchievementKind.PerfectRounds));
            Assert.AreEqual(0, tracker.Count(AchievementKind.HardWins));
        }

        [Test]
        public void RoundLost_OrDrawn_CountsForNothing()
        {
            // Arrange
            var tracker = new AchievementTracker(null, null);

            // Act
            tracker.RoundEnded(Foe, Me, FullHealth, FullHealth, true);
            tracker.RoundEnded(MatchRules.Draw, Me, FullHealth, FullHealth, true);

            // Assert
            Assert.AreEqual(0, tracker.Count(AchievementKind.RoundsWon) + tracker.Count(AchievementKind.PerfectRounds) + tracker.Count(AchievementKind.HardWins));
            Assert.IsFalse(tracker.Dirty);
        }

        [Test]
        public void SavedCounts_ComeBack_AndDoNotAnnounceAgain()
        {
            // Arrange
            AchievementDefinition firstWin = Define("first", AchievementKind.RoundsWon, 1);
            var first = new AchievementTracker(new[] { firstWin }, null);
            first.RoundEnded(Me, Me, FullHealth, FullHealth, false);
            var data = new SaveData { Achievements = first.Export() };

            // Act: through the save text and back, as a restart of the game would.
            SaveLoadResult result = SaveCodec.Parse(SaveCodec.ToText(data), out SaveData read);
            var second = new AchievementTracker(new[] { firstWin }, read.Achievements);
            int announced = 0;
            second.Unlocked += _ => announced++;
            second.RoundEnded(Me, Me, FullHealth, FullHealth, false);

            // Assert
            Assert.AreEqual(SaveLoadResult.Loaded, result);
            Assert.IsFalse(first.Dirty, "exporting clears the changed mark");
            Assert.IsTrue(second.IsUnlocked(firstWin));
            Assert.AreEqual(2, second.Count(AchievementKind.RoundsWon));
            Assert.AreEqual(0, announced, "an achievement that was already reached is not announced again");
        }

        [Test]
        public void SaveWithoutAchievements_StillLoads_WithNothingCounted()
        {
            // Arrange: the save text as it was written before achievements existed.
            const string older = "{\"Version\":1,\"TrainingCompleted\":true,\"BestSeconds\":93.5}";

            // Act
            SaveLoadResult result = SaveCodec.Parse(older, out SaveData read);
            var tracker = new AchievementTracker(new[] { Define("first", AchievementKind.RoundsWon, 1) }, read.Achievements);

            // Assert
            Assert.AreEqual(SaveLoadResult.Loaded, result);
            Assert.IsTrue(read.TrainingCompleted);
            Assert.AreEqual(0, tracker.UnlockedCount);
        }

        [Test]
        public void SavedCounts_ThatMakeNoSense_AreRepaired()
        {
            // Arrange
            const string tampered = "{\"Version\":1,\"Achievements\":[-5,2000000000,3]}";

            // Act
            SaveCodec.Parse(tampered, out SaveData read);
            var tracker = new AchievementTracker(null, read.Achievements);
            tracker.Add(AchievementKind.SetsWon, int.MaxValue);

            // Assert
            Assert.AreEqual(0, tracker.Count(AchievementKind.RoundsWon), "a negative count becomes zero");
            Assert.AreEqual(AchievementTracker.MaxCount, tracker.Count(AchievementKind.SetsWon), "a count never passes the cap");
            Assert.AreEqual(3, tracker.Count(AchievementKind.ThrowHits));
        }

        [Test]
        public void Definitions_ThatCannotBeReached_AreLeftOut()
        {
            // Arrange
            AchievementDefinition noTarget = Define("none", AchievementKind.Slaps, 0);
            AchievementDefinition real = Define("real", AchievementKind.Slaps, 1);

            // Act
            var tracker = new AchievementTracker(new[] { noTarget, null, real }, null);

            // Assert
            Assert.AreEqual(1, tracker.Definitions.Count);
            Assert.AreSame(real, tracker.Definitions[0]);
        }

        [Test]
        public void ShippedList_HasEveryKindOnce_WithBothLanguages()
        {
            // Arrange
            AchievementList list = AssetDatabase.LoadAssetAtPath<AchievementList>(ProjectBuilder.AchievementListPath);
            Assert.IsNotNull(list, "the achievement list asset is built with the project");

            // Assert
            Assert.AreEqual(AchievementTracker.KindCount, list.Items.Length);
            Assert.AreEqual(list.Items.Length, list.Items.Select(item => item.Id).Distinct().Count(), "ids are unique");
            Assert.AreEqual(list.Items.Length, list.Items.Select(item => item.Kind).Distinct().Count(), "every kind is used once");
            foreach (AchievementDefinition item in list.Items)
            {
                Assert.Greater(item.Target, 0, item.Id);
                Assert.IsTrue(Regex.IsMatch(item.Id, "^[a-z0-9_]+$"), item.Id + " is not a plain id");
                foreach (string text in new[] { item.Title, item.Description })
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(text), item.Id + " lacks Korean text");
                }

                foreach (string text in new[] { item.TitleEnglish, item.DescriptionEnglish })
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(text), item.Id + " lacks English text");
                    Assert.IsFalse(Hangul.IsMatch(text), item.Id + " has Korean in its English text: " + text);
                }
            }
        }
    }
}
