using System;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>Every achievement in the game, in the order the list screen shows them.</summary>
    [CreateAssetMenu(fileName = "Achievements", menuName = "Skyline Squabble/Achievement List")]
    public sealed class AchievementList : ScriptableObject
    {
        public AchievementDefinition[] Items = Array.Empty<AchievementDefinition>();
    }
}
