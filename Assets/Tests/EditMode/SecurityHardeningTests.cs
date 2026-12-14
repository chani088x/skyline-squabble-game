using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// The rules added after the security audit of 2026-11-24
    /// (production/security/security-audit-2026-11-24-full.md): a save that has been edited is
    /// noticed (SEC-001), a noisy network cannot crowd real rooms off the list (SEC-003), a round
    /// against nobody does not count (SEC-007), a renaming flood is turned away (SEC-008), and
    /// preferences are brought into range when read (SEC-014).
    /// </summary>
    public sealed class SecurityHardeningTests
    {
        static readonly byte[] Key = Encoding.UTF8.GetBytes("a key for this installation only");
        static readonly byte[] OtherKey = Encoding.UTF8.GetBytes("the key of some other installation");

        const string Body = "{\n    \"Version\": 1,\n    \"TrainingCompleted\": false,\n    \"Achievements\": [3, 0, 1]\n}";

        // ---- SEC-001: the save file is sealed

        [Test]
        public void Seal_ThenUnseal_GivesBackTheSameText()
        {
            // Arrange
            string text = SaveCodec.Seal(Body, Key);

            // Act
            bool intact = SaveCodec.TryUnseal(text, Key, out string body, out bool wasSealed);

            // Assert
            Assert.IsTrue(intact);
            Assert.IsTrue(wasSealed);
            Assert.AreEqual(Body, body);
            Assert.AreNotEqual(Body, text, "the seal is written into the file");
        }

        [Test]
        public void Unseal_AfterAValueWasEdited_IsRefused()
        {
            // Arrange: what a player with a text editor does.
            string text = SaveCodec.Seal(Body, Key).Replace("\"TrainingCompleted\": false", "\"TrainingCompleted\": true");

            // Act
            bool intact = SaveCodec.TryUnseal(text, Key, out _, out bool wasSealed);

            // Assert
            Assert.IsFalse(intact);
            Assert.IsTrue(wasSealed);
        }

        [Test]
        public void Unseal_AfterOneCountWasRaised_IsRefused()
        {
            string text = SaveCodec.Seal(Body, Key).Replace("[3, 0, 1]", "[9999, 0, 1]");
            Assert.IsFalse(SaveCodec.TryUnseal(text, Key, out _, out _));
        }

        [Test]
        public void Unseal_WithTheSealOfAnotherInstallation_IsRefused()
        {
            // A save copied from someone else's machine, seal and all.
            string text = SaveCodec.Seal(Body, OtherKey);
            Assert.IsFalse(SaveCodec.TryUnseal(text, Key, out _, out bool wasSealed));
            Assert.IsTrue(wasSealed);
        }

        [Test]
        public void Unseal_AfterTheSealItselfWasChanged_IsRefused()
        {
            string text = SaveCodec.Seal(Body, Key);
            char last = text[text.Length - 1];
            string changed = text.Substring(0, text.Length - 1) + (last == '0' ? '1' : '0');
            Assert.IsFalse(SaveCodec.TryUnseal(changed, Key, out _, out _));
        }

        [Test]
        public void Unseal_TextThatWasNeverSealed_SaysSoAndReturnsItWhole()
        {
            // A save written before seals existed. Whether to accept it is the caller's decision.
            bool intact = SaveCodec.TryUnseal(Body, Key, out string body, out bool wasSealed);

            Assert.IsTrue(intact);
            Assert.IsFalse(wasSealed);
            Assert.AreEqual(Body, body);
        }

        [Test]
        public void Seal_SameTextSameKey_IsTheSameEveryTime()
        {
            Assert.AreEqual(SaveCodec.Seal(Body, Key), SaveCodec.Seal(Body, Key));
        }

        [Test]
        public void Seal_SealedTextStillParsesAfterUnsealing()
        {
            // Arrange
            var data = new SaveData { TrainingStarted = true, Stage = 2, Achievements = new[] { 4, 5 } };
            string text = SaveCodec.Seal(SaveCodec.ToText(data), Key);

            // Act
            bool intact = SaveCodec.TryUnseal(text, Key, out string body, out _);
            SaveLoadResult result = SaveCodec.Parse(body, out SaveData read);

            // Assert
            Assert.IsTrue(intact);
            Assert.AreEqual(SaveLoadResult.Loaded, result);
            Assert.AreEqual(2, read.Stage);
            CollectionAssert.AreEqual(new[] { 4, 5 }, read.Achievements);
        }

        [Test]
        public void RecordSeal_ChangesWithEveryNumberAndWithTheKey()
        {
            string seal = SaveCodec.RecordSeal(Key, 7, 6, 0);

            Assert.IsNotEmpty(seal);
            Assert.AreEqual(seal, SaveCodec.RecordSeal(Key, 7, 6, 0));
            Assert.AreNotEqual(seal, SaveCodec.RecordSeal(Key, 70, 6, 0), "wins");
            Assert.AreNotEqual(seal, SaveCodec.RecordSeal(Key, 7, 0, 6), "losses and draws swapped");
            Assert.AreNotEqual(seal, SaveCodec.RecordSeal(Key, 76, 0, 0), "digits run together");
            Assert.AreNotEqual(seal, SaveCodec.RecordSeal(OtherKey, 7, 6, 0), "another installation");
        }

        // ---- SEC-007: which rounds count

        const float MinimumSeconds = 15f;
        const int Me = 0;
        const int Foe = 1;

        static SimEvent By(int slot, SimEventKind kind)
        {
            return new SimEvent { Kind = kind, Monster = (sbyte)slot };
        }

        [Test]
        public void Credit_RoundAgainstTheAi_AlwaysCounts()
        {
            var credit = new RoundCredit(MinimumSeconds);
            credit.Begin(100f);

            Assert.IsTrue(credit.Counts(false, 101f));
        }

        [Test]
        public void Credit_OnlineRoundAgainstAnOpponentWhoNeverActed_DoesNotCount()
        {
            // Arrange: two copies on one machine, one left idle.
            var credit = new RoundCredit(MinimumSeconds);
            credit.Begin(100f);
            credit.Observe(By(Me, SimEventKind.Slapped), Me);
            credit.Observe(By(Me, SimEventKind.ThrowStarted), Me);

            // Act
            bool counts = credit.Counts(true, 160f);

            // Assert
            Assert.IsFalse(counts);
            Assert.IsFalse(credit.OpponentActive);
        }

        [Test]
        public void Credit_OnlineRoundOverTooSoon_DoesNotCount()
        {
            var credit = new RoundCredit(MinimumSeconds);
            credit.Begin(100f);
            credit.Observe(By(Foe, SimEventKind.Dashed), Me);
            credit.Observe(By(Me, SimEventKind.Jumped), Me);

            Assert.IsFalse(credit.Counts(true, 100f + MinimumSeconds - 0.5f));
        }

        [Test]
        public void Credit_OnlineRoundLongEnoughWithBothPlaying_Counts()
        {
            var credit = new RoundCredit(MinimumSeconds);
            credit.Begin(100f);
            credit.Observe(By(Foe, SimEventKind.GrabStarted), Me);
            credit.Observe(By(Me, SimEventKind.Dashed), Me);

            Assert.IsTrue(credit.Counts(true, 100f + MinimumSeconds));
        }

        [Test]
        public void Credit_OnlineRoundInWhichThisPlayerNeverActed_DoesNotCount()
        {
            // The copy that was left idle does not write the loss down either.
            var credit = new RoundCredit(MinimumSeconds);
            credit.Begin(100f);
            credit.Observe(By(Foe, SimEventKind.Slapped), Me);
            credit.Observe(By(Me, SimEventKind.MonsterHit), Me);

            Assert.IsTrue(credit.OpponentActive);
            Assert.IsFalse(credit.LocalActive);
            Assert.IsFalse(credit.Counts(true, 160f));
        }

        [TestCase(SimEventKind.MonsterHit)]
        [TestCase(SimEventKind.Landed)]
        [TestCase(SimEventKind.HazardHit)]
        [TestCase(SimEventKind.GrabCancelled)]
        public void Credit_ThingsThatOnlyHappenToTheOpponent_AreNotActivity(SimEventKind kind)
        {
            // Being hit, falling, being shelled: an idle monster does all of these.
            var credit = new RoundCredit(MinimumSeconds);
            credit.Begin(0f);
            credit.Observe(By(Foe, kind), Me);

            Assert.IsFalse(credit.OpponentActive);
        }

        [Test]
        public void Credit_NewRound_ForgetsTheLastOne()
        {
            var credit = new RoundCredit(MinimumSeconds);
            credit.Begin(0f);
            credit.Observe(By(Foe, SimEventKind.Jumped), Me);

            credit.Begin(100f);

            Assert.IsFalse(credit.OpponentActive);
            Assert.IsFalse(credit.Counts(true, 200f));
        }

        // ---- Security review 2026-12-05, finding 4: the end of one round goes on the record once

        static RoundCredit PlayedRound(float startedAt)
        {
            var credit = new RoundCredit(MinimumSeconds);
            credit.Begin(startedAt);
            credit.Observe(By(Foe, SimEventKind.GrabStarted), Me);
            credit.Observe(By(Me, SimEventKind.Dashed), Me);
            return credit;
        }

        [Test]
        public void Judge_OnlineRoundShownAsFinishedAgain_CountsOnlyTheFirstTime()
        {
            // Arrange: a round that counts; then the host shows its end a second and a third time.
            RoundCredit credit = PlayedRound(100f);

            // Act
            bool first = credit.Judge(true, 100f + MinimumSeconds);
            bool second = credit.Judge(true, 101f + MinimumSeconds);
            bool third = credit.Judge(true, 500f);

            // Assert
            Assert.IsTrue(first);
            Assert.IsFalse(second);
            Assert.IsFalse(third);
        }

        [Test]
        public void Judge_OnlineRoundThatDidNotCount_StillDoesNotCountWhenAskedLater()
        {
            // Judged too soon, the round is not judged again once enough time has passed.
            RoundCredit credit = PlayedRound(100f);

            Assert.IsFalse(credit.Judge(true, 101f));
            Assert.IsFalse(credit.Judge(true, 100f + MinimumSeconds + 1f));
        }

        [Test]
        public void Judge_AfterTheNextRoundBegins_IsJudgedByThatRoundAlone()
        {
            // Arrange: one round counted; the next begins and both play it.
            RoundCredit credit = PlayedRound(100f);
            Assert.IsTrue(credit.Judge(true, 100f + MinimumSeconds));
            credit.Begin(200f);

            // Act and assert: nobody has played the new round yet, and it has only just begun.
            credit.Observe(By(Foe, SimEventKind.Jumped), Me);
            credit.Observe(By(Me, SimEventKind.Slapped), Me);
            Assert.IsTrue(credit.Judge(true, 200f + MinimumSeconds));
        }

        [Test]
        public void Judge_NextRoundBegunAndEndedAtOnce_DoesNotCount()
        {
            // A host that sends "a round began" just to have the same result judged again gains nothing:
            // the new round is too short and nobody played it.
            RoundCredit credit = PlayedRound(100f);
            Assert.IsTrue(credit.Judge(true, 100f + MinimumSeconds));

            credit.Begin(130f);

            Assert.IsFalse(credit.Judge(true, 130.5f));
        }

        [Test]
        public void Judge_RoundAgainstTheAi_CountsEveryTime()
        {
            var credit = new RoundCredit(MinimumSeconds);
            credit.Begin(100f);

            Assert.IsTrue(credit.Judge(false, 101f));
            Assert.IsTrue(credit.Judge(false, 102f));
        }

        // ---- Security review 2026-12-05, finding 1: only the host sends states and events

        [TestCase("SnapshotRpc")]
        [TestCase("EventRpc")]
        public void HostOnlyRpc_MayBeInvokedByTheServerAlone(string method)
        {
            // Arrange: Netcode's default lets any client invoke an Rpc and has the host pass it on.
            System.Reflection.MethodInfo info = typeof(NetSession).GetMethod(method,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Assert.IsNotNull(info, method + " is gone or renamed: the check must follow it");

            // Act
            var rpc = (Unity.Netcode.RpcAttribute)System.Attribute.GetCustomAttribute(info, typeof(Unity.Netcode.RpcAttribute));

            // Assert
            Assert.IsNotNull(rpc, method + " is no longer an Rpc");
            Assert.AreEqual(Unity.Netcode.RpcInvokePermission.Server, rpc.InvokePermission);
        }

        static AchievementTracker NewTracker()
        {
            return new AchievementTracker(new List<AchievementDefinition>(), null);
        }

        [Test]
        public void Tracker_CountsHeldForARoundThatDoesNotCount_AreDropped()
        {
            // Arrange
            AchievementTracker tracker = NewTracker();
            tracker.Add(AchievementKind.Slaps, 2);

            // Act
            tracker.BeginHold();
            tracker.Add(AchievementKind.Slaps, 5);
            tracker.Add(AchievementKind.ThrowHits, 3);
            tracker.EndHold(false, 100);

            // Assert
            Assert.AreEqual(2, tracker.Count(AchievementKind.Slaps));
            Assert.AreEqual(0, tracker.Count(AchievementKind.ThrowHits));
        }

        [Test]
        public void Tracker_CountsHeldForARoundThatCounts_AreKept()
        {
            AchievementTracker tracker = NewTracker();
            tracker.Add(AchievementKind.Slaps, 2);

            tracker.BeginHold();
            tracker.Add(AchievementKind.Slaps, 5);
            Assert.AreEqual(2, tracker.Count(AchievementKind.Slaps), "nothing shows until the round is judged");
            tracker.EndHold(true, 100);

            Assert.AreEqual(7, tracker.Count(AchievementKind.Slaps));
            Assert.IsTrue(tracker.Dirty);
        }

        [Test]
        public void Tracker_MoreInOneRoundThanARoundCanHold_IsCapped()
        {
            // A forged stream of hits, however long, adds no more than a round's worth.
            AchievementTracker tracker = NewTracker();

            tracker.BeginHold();
            tracker.Add(AchievementKind.ThrowHits, 5000);
            tracker.EndHold(true, 30);

            Assert.AreEqual(30, tracker.Count(AchievementKind.ThrowHits));
        }

        [Test]
        public void Tracker_WithNothingHeld_CountsAtOnceAsBefore()
        {
            AchievementTracker tracker = NewTracker();

            tracker.Add(AchievementKind.RoundsWon);
            tracker.EndHold(false, 100);

            Assert.AreEqual(1, tracker.Count(AchievementKind.RoundsWon));
        }

        // ---- SEC-008: how often a client may rename itself

        [Test]
        public void Gate_FirstRequest_IsLetThrough()
        {
            var gate = new RateGate(1f);
            Assert.IsTrue(gate.Allow(50f));
        }

        [Test]
        public void Gate_RequestsFasterThanTheInterval_AreTurnedAwayAndCounted()
        {
            // Arrange
            var gate = new RateGate(1f);
            gate.Allow(50f);

            // Act
            bool second = gate.Allow(50.2f);
            bool third = gate.Allow(50.9f);
            bool later = gate.Allow(51f);

            // Assert
            Assert.IsFalse(second);
            Assert.IsFalse(third);
            Assert.IsTrue(later);
            Assert.AreEqual(2, gate.Refused);
        }

        [Test]
        public void Gate_ResetForAnotherSender_LetsItsFirstRequestThroughAndKeepsTheCount()
        {
            // Arrange: the seat's player before sent a name, and one more that was turned away.
            var gate = new RateGate(1f);
            gate.Allow(50f);
            gate.Allow(50.1f);

            // Act: the seat is another player's now, and its name comes a moment later.
            gate.Reset();
            bool first = gate.Allow(50.2f);
            bool second = gate.Allow(50.3f);

            // Assert
            Assert.IsTrue(first, "the new player's name is not held back by the one before");
            Assert.IsFalse(second, "its own next one still is");
            Assert.AreEqual(2, gate.Refused);
        }

        [Test]
        public void Gate_AFloodDoesNotPushTheNextAllowedTimeBack()
        {
            // Being refused must not reset the clock, or a flood would lock the sender out for good.
            var gate = new RateGate(1f);
            gate.Allow(0f);
            for (int i = 1; i < 100; i++)
            {
                gate.Allow(i * 0.009f);
            }

            Assert.IsTrue(gate.Allow(1f));
        }

        // ---- SEC-014: preferences read from disk

        [Test]
        public void Settings_ValuesOutOfRange_AreBroughtIntoRange()
        {
            // Arrange: what a hand-edited registry could hold.
            var settings = new GameSettings
            {
                MouseSensitivity = 900f,
                MasterVolume = -3f,
                MusicVolume = 50f,
                Difficulty = 99,
                Quality = -4,
                CameraZoom = float.NaN,
                Wins = -5,
                Losses = int.MaxValue,
                Draws = -1,
                ScreenMode = (ScreenMode)12,
                PlayerName = "<size=900>X",
                Bindings = new string('x', 100000),
                TouchLayout = new string('9', 100000)
            };

            // Act
            settings.Sanitize();

            // Assert
            Assert.AreEqual(GameSettings.MaxSensitivity, settings.MouseSensitivity);
            Assert.AreEqual(0f, settings.MasterVolume);
            Assert.AreEqual(1f, settings.MusicVolume);
            Assert.That(settings.Difficulty, Is.InRange(0, GameConfig.DifficultyCount - 1));
            Assert.That(settings.Quality, Is.InRange(0, 2));
            Assert.AreEqual(1f, settings.CameraZoom);
            Assert.AreEqual(0, settings.Wins);
            Assert.AreEqual(GameSettings.MaxRecord, settings.Losses);
            Assert.AreEqual(0, settings.Draws);
            Assert.That((int)settings.ScreenMode, Is.InRange(0, GameSettings.ScreenModeCount - 1));
            Assert.AreEqual("size=900X", settings.PlayerName);
            Assert.AreEqual(string.Empty, settings.Bindings, "a bindings text too long to be one is dropped");
            Assert.AreEqual(string.Empty, settings.TouchLayout);
        }

        [Test]
        public void Settings_ValuesAlreadyInRange_AreLeftAlone()
        {
            var settings = new GameSettings
            {
                MouseSensitivity = 0.2f,
                MasterVolume = 0.5f,
                MusicVolume = 0.25f,
                Difficulty = 2,
                Quality = 1,
                CameraZoom = 1.2f,
                Wins = 7,
                Losses = 6,
                Draws = 1,
                ScreenMode = ScreenMode.Fullscreen,
                PlayerName = "뭉치",
                Bindings = "||||<Keyboard>/f",
                TouchLayout = "256,256;-210,230"
            };

            settings.Sanitize();

            Assert.AreEqual(0.2f, settings.MouseSensitivity);
            Assert.AreEqual(0.5f, settings.MasterVolume);
            Assert.AreEqual(0.25f, settings.MusicVolume);
            Assert.AreEqual(2, settings.Difficulty);
            Assert.AreEqual(1, settings.Quality);
            Assert.AreEqual(1.2f, settings.CameraZoom);
            Assert.AreEqual(7, settings.Wins);
            Assert.AreEqual(ScreenMode.Fullscreen, settings.ScreenMode);
            Assert.AreEqual("뭉치", settings.PlayerName);
            Assert.AreEqual("||||<Keyboard>/f", settings.Bindings);
            Assert.AreEqual("256,256;-210,230", settings.TouchLayout);
        }
    }
}
