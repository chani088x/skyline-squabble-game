using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>What an achievement counts. The numbers are saved in this order, so new kinds go at the end.</summary>
    public enum AchievementKind
    {
        RoundsWon = 0,
        SetsWon = 1,
        ThrowHits = 2,
        Slaps = 3,

        /// <summary>Rounds won without losing any health.</summary>
        PerfectRounds = 4,
        LargeThrowHits = 5,
        TrainingFinished = 6,

        /// <summary>Rounds won against the hard AI.</summary>
        HardWins = 7
    }

    /// <summary>
    /// One achievement: what it is called, what it counts and how many are needed. Story 028.
    /// <see cref="Id"/> never changes once shipped; it is the name a store's achievement would carry.
    /// </summary>
    [CreateAssetMenu(fileName = "Achievement", menuName = "Skyline Squabble/Achievement")]
    public sealed class AchievementDefinition : ScriptableObject
    {
        public string Id;
        public string Title;
        public string TitleEnglish;
        public string Description;
        public string DescriptionEnglish;
        public AchievementKind Kind;
        public int Target = 1;
    }
}
