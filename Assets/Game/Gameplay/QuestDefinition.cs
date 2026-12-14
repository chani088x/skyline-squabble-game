using System;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>A step of the training: a title, a hint, and the objectives that complete it.</summary>
    [CreateAssetMenu(fileName = "Quest", menuName = "Skyline Squabble/Quest")]
    public sealed class QuestDefinition : ScriptableObject
    {
        public string Title;
        public string TitleEnglish;
        public string Hint;
        public string HintEnglish;
        public QuestObjective[] Objectives = Array.Empty<QuestObjective>();
    }
}
