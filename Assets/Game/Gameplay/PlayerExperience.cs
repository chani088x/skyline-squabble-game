using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// Experience (story 051, the user's rules, 2026-11-29): every round that counts for the record
    /// adds some, it is saved with the record, and every thousand is a level. The battle pass shows
    /// the level; its rewards are not in the game yet.
    /// </summary>
    public static class PlayerExperience
    {
        /// <summary>For playing a round to its end.</summary>
        public const int ForPlaying = 20;

        /// <summary>For winning it.</summary>
        public const int ForWinning = 100;

        /// <summary>For each thrown building that hit another monster.</summary>
        public const int PerHit = 10;

        /// <summary>For each slap that landed.</summary>
        public const int PerSlap = 5;

        /// <summary>How much makes one level.</summary>
        public const int PerLevel = 1000;

        /// <summary>No total goes above this, so a number read from disk cannot overflow when it is added to.</summary>
        public const int Most = 99999999;

        /// <summary>What one round brings: playing it, winning it, and each hit and slap that landed.</summary>
        public static int Earned(bool won, int hits, int slaps)
        {
            return ForPlaying + (won ? ForWinning : 0) + (PerHit * Mathf.Max(0, hits)) + (PerSlap * Mathf.Max(0, slaps));
        }

        /// <summary>
        /// What one round brings when its hits and slaps are someone else's word: each is counted up to
        /// <paramref name="mostOfAKind"/> and no further (security review 2026-12-05, finding 3). In an online
        /// round the counts come from the host's events, and the achievements already had this cap (SEC-007).
        /// </summary>
        public static int Earned(bool won, int hits, int slaps, int mostOfAKind)
        {
            int most = Mathf.Max(0, mostOfAKind);
            return Earned(won, Mathf.Min(hits, most), Mathf.Min(slaps, most));
        }

        /// <summary>A total with a round's experience added, kept within <see cref="Most"/>.</summary>
        public static int Add(int total, int earned)
        {
            long sum = (long)Clamp(total) + Mathf.Max(0, earned);
            return (int)System.Math.Min(sum, Most);
        }

        /// <summary>The level a total reaches: 1 to begin with, one more for every <see cref="PerLevel"/>.</summary>
        public static int LevelOf(int total)
        {
            return 1 + (Clamp(total) / PerLevel);
        }

        /// <summary>How far into its level a total is, from 0 to just under <see cref="PerLevel"/>.</summary>
        public static int IntoLevel(int total)
        {
            return Clamp(total) % PerLevel;
        }

        /// <summary>A total brought into range: never below nothing, never above <see cref="Most"/>.</summary>
        public static int Clamp(int total)
        {
            return Mathf.Clamp(total, 0, Most);
        }
    }
}
