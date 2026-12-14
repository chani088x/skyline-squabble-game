using System;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>Quests in the order they are given.</summary>
    [CreateAssetMenu(fileName = "QuestLine", menuName = "Skyline Squabble/Quest Line")]
    public sealed class QuestLine : ScriptableObject
    {
        public QuestDefinition[] Quests = Array.Empty<QuestDefinition>();
    }
}
