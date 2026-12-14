using NUnit.Framework;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 051: experience by the user's rules (playing 20, winning 100, a hit 10, a slap 5, a level
    /// every 1000), kept within range and sealed like the record.
    /// </summary>
    public sealed class PlayerExperienceTests
    {
        static readonly byte[] Key = { 1, 2, 3, 4, 5, 6, 7, 8 };
        static readonly byte[] OtherKey = { 8, 7, 6, 5, 4, 3, 2, 1 };

        [Test]
        public void Earned_LostRoundWithNothingLanded_IsJustForPlaying()
        {
            Assert.AreEqual(20, PlayerExperience.Earned(false, 0, 0));
        }

        [Test]
        public void Earned_WinWithHitsAndSlaps_AddsEachRule()
        {
            // 20 for playing, 100 for winning, 3 hits of 10, 2 slaps of 5.
            Assert.AreEqual(20 + 100 + 30 + 10, PlayerExperience.Earned(true, 3, 2));
        }

        [Test]
        public void Earned_NegativeCounts_CountAsNone()
        {
            Assert.AreEqual(PlayerExperience.Earned(false, 0, 0), PlayerExperience.Earned(false, -4, -9));
        }

        // ---- Security review 2026-12-05, finding 3: an online round's counts are the host's word

        const int RoundCap = 30;

        [Test]
        public void Earned_CountsAboveTheRoundCap_AreCountedUpToTheCap()
        {
            // Arrange: a host sends thousands of hits and slaps in the player's name.
            int capped = PlayerExperience.Earned(true, RoundCap, RoundCap);

            // Act
            int earned = PlayerExperience.Earned(true, 5000, 9000, RoundCap);

            // Assert
            Assert.AreEqual(capped, earned);
        }

        [Test]
        public void Earned_CountsWithinTheRoundCap_AreLeftAsTheyAre()
        {
            Assert.AreEqual(PlayerExperience.Earned(true, 3, 2), PlayerExperience.Earned(true, 3, 2, RoundCap));
            Assert.AreEqual(PlayerExperience.Earned(false, RoundCap, RoundCap), PlayerExperience.Earned(false, RoundCap, RoundCap, RoundCap));
        }

        [Test]
        public void Earned_CapOfNothingOrLess_LeavesPlayingAndWinning()
        {
            Assert.AreEqual(PlayerExperience.Earned(true, 0, 0), PlayerExperience.Earned(true, 7, 7, 0));
            Assert.AreEqual(PlayerExperience.Earned(false, 0, 0), PlayerExperience.Earned(false, 7, 7, -3));
        }

        [Test]
        public void LevelOf_StartsAtOneAndRisesEveryThousand()
        {
            Assert.AreEqual(1, PlayerExperience.LevelOf(0));
            Assert.AreEqual(1, PlayerExperience.LevelOf(999));
            Assert.AreEqual(2, PlayerExperience.LevelOf(1000));
            Assert.AreEqual(4, PlayerExperience.LevelOf(3450));
        }

        [Test]
        public void IntoLevel_IsWhatIsLeftOverTheLastLevel()
        {
            Assert.AreEqual(0, PlayerExperience.IntoLevel(0));
            Assert.AreEqual(450, PlayerExperience.IntoLevel(3450));
            Assert.AreEqual(0, PlayerExperience.IntoLevel(2000));
        }

        [Test]
        public void Add_NearTheTop_StopsAtTheMost()
        {
            Assert.AreEqual(PlayerExperience.Most, PlayerExperience.Add(PlayerExperience.Most - 5, 500));
            Assert.AreEqual(PlayerExperience.Most, PlayerExperience.Add(int.MaxValue, 500), "a total read from disk past the top");
        }

        [Test]
        public void Add_NegativeEarned_TakesNothingAway()
        {
            Assert.AreEqual(300, PlayerExperience.Add(300, -50));
        }

        [Test]
        public void Clamp_OutOfRange_ComesBackIn()
        {
            Assert.AreEqual(0, PlayerExperience.Clamp(-1));
            Assert.AreEqual(PlayerExperience.Most, PlayerExperience.Clamp(int.MaxValue));
        }

        [Test]
        public void ExperienceSeal_ChangesWithTheTotalAndTheKey_AndDiffersFromTheRecords()
        {
            string seal = SaveCodec.ExperienceSeal(Key, 120);

            Assert.AreEqual(seal, SaveCodec.ExperienceSeal(Key, 120));
            Assert.AreNotEqual(seal, SaveCodec.ExperienceSeal(Key, 1200), "another total");
            Assert.AreNotEqual(seal, SaveCodec.ExperienceSeal(OtherKey, 120), "another installation");
            Assert.AreNotEqual(seal, SaveCodec.RecordSeal(Key, 120, 0, 0), "a record's seal does not pass for experience");
        }
    }
}
