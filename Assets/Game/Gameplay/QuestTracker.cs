using System;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>One thing the player must do, counted from the game's own events.</summary>
    [Serializable]
    public struct QuestObjective
    {
        /// <summary>What the player reads, in Korean and in English.</summary>
        public string Text;
        public string TextEnglish;

        /// <summary>The kind of event that counts.</summary>
        public SimEventKind Event;

        /// <summary>The device the event must be about, by its name in the course; empty for any.</summary>
        public string Device;

        /// <summary>For device changes: the reported value that counts (1 on or open, 2 unlocked); negative for any.</summary>
        public float DeviceValue;

        /// <summary>For pickups and item use: the item that counts, as an <see cref="ItemKind"/>; negative for any.</summary>
        public int Item;

        /// <summary>For landings: only count buildings that hit the opponent.</summary>
        public bool MustHitOpponent;

        /// <summary>How many times it must happen.</summary>
        public int Count;
    }

    /// <summary>
    /// Follows a quest line. Every objective of every quest counts the events that match it from the
    /// start, so something done early is not lost; a quest is finished when its objectives are met and
    /// every quest before it is finished. It has no scene or file access: the caller feeds it events
    /// and saves its state.
    /// </summary>
    public sealed class QuestTracker
    {
        readonly QuestLine _line;
        readonly CourseLayout _course;
        readonly int _playerSlot;
        readonly int[][] _counts;

        public QuestTracker(QuestLine line, CourseLayout course, int playerSlot)
        {
            _line = line;
            _course = course;
            _playerSlot = playerSlot;
            _counts = new int[line.Quests.Length][];
            for (int stage = 0; stage < _counts.Length; stage++)
            {
                _counts[stage] = new int[line.Quests[stage].Objectives.Length];
            }
        }

        /// <summary>The index of the quest in progress; equal to <see cref="StageCount"/> when all are done.</summary>
        public int Stage { get; private set; }

        public int StageCount => _line.Quests.Length;

        public bool IsComplete => Stage >= StageCount;

        /// <summary>The quest in progress, or null when all are done.</summary>
        public QuestDefinition Current => IsComplete ? null : _line.Quests[Stage];

        /// <summary>Raised when an objective of the quest in progress moves on: its index and its new count.</summary>
        public event Action<int, int> ObjectiveProgressed;

        /// <summary>Raised when a quest is finished, with the index of the quest that was finished.</summary>
        public event Action<int> StageCompleted;

        /// <summary>Raised once, when the last quest is finished.</summary>
        public event Action AllCompleted;

        /// <summary>How many times an objective of the quest in progress has happened, never more than it needs.</summary>
        public int CountOf(int objective)
        {
            return IsComplete || objective < 0 || objective >= _counts[Stage].Length ? 0 : _counts[Stage][objective];
        }

        /// <summary>Every objective's count, quest after quest, for saving.</summary>
        public int[] ExportCounts()
        {
            int total = 0;
            foreach (int[] stage in _counts)
            {
                total += stage.Length;
            }

            var flat = new int[total];
            int next = 0;
            foreach (int[] stage in _counts)
            {
                stage.CopyTo(flat, next);
                next += stage.Length;
            }

            return flat;
        }

        /// <summary>
        /// Puts the tracker at a saved point. Counts are limited to what each objective needs, and the
        /// stage is worked out again from the counts rather than trusted, so a damaged or edited save
        /// cannot skip a quest whose objectives are not met.
        /// </summary>
        public void Restore(int stage, int[] counts)
        {
            int next = 0;
            for (int s = 0; s < _counts.Length; s++)
            {
                for (int i = 0; i < _counts[s].Length; i++, next++)
                {
                    int saved = counts != null && next < counts.Length ? counts[next] : 0;
                    _counts[s][i] = Mathf.Clamp(saved, 0, Needed(s, i));
                }
            }

            Stage = 0;
            while (Stage < StageCount && Stage < stage && AllMet(Stage))
            {
                Stage++;
            }
        }

        /// <summary>Counts one event towards every unfinished quest it matches, then moves on as far as the counts allow.</summary>
        public void Handle(in SimEvent simEvent)
        {
            if (IsComplete)
            {
                return;
            }

            for (int stage = Stage; stage < _counts.Length; stage++)
            {
                QuestObjective[] objectives = _line.Quests[stage].Objectives;
                for (int i = 0; i < objectives.Length; i++)
                {
                    if (_counts[stage][i] < Needed(stage, i) && Matches(in objectives[i], in simEvent))
                    {
                        _counts[stage][i]++;
                        if (stage == Stage)
                        {
                            ObjectiveProgressed?.Invoke(i, _counts[stage][i]);
                        }
                    }
                }
            }

            while (!IsComplete && AllMet(Stage))
            {
                int finished = Stage;
                Stage++;
                StageCompleted?.Invoke(finished);
                if (IsComplete)
                {
                    AllCompleted?.Invoke();
                }
            }
        }

        int Needed(int stage, int objective)
        {
            return Mathf.Max(1, _line.Quests[stage].Objectives[objective].Count);
        }

        bool AllMet(int stage)
        {
            for (int i = 0; i < _counts[stage].Length; i++)
            {
                if (_counts[stage][i] < Needed(stage, i))
                {
                    return false;
                }
            }

            return _counts[stage].Length > 0;
        }

        bool Matches(in QuestObjective objective, in SimEvent simEvent)
        {
            if (simEvent.Kind != objective.Event)
            {
                return false;
            }

            switch (simEvent.Kind)
            {
                case SimEventKind.ThrowLanded:
                    // Monster is the thrower, Other the monster that was hit or -1.
                    return simEvent.Monster == _playerSlot && (!objective.MustHitOpponent || simEvent.Other == 1 - _playerSlot);

                case SimEventKind.DeviceChanged:
                    // A door reports opening with no monster, so only the device and the value are checked.
                    return IsDevice(objective.Device, simEvent.Building)
                        && (objective.DeviceValue < 0f || Mathf.Approximately(objective.DeviceValue, simEvent.Value));

                case SimEventKind.CheckpointReached:
                    return simEvent.Monster == _playerSlot && IsDevice(objective.Device, simEvent.Building);

                case SimEventKind.PickupTaken:
                case SimEventKind.ItemUsed:
                    return simEvent.Monster == _playerSlot && (objective.Item < 0 || objective.Item == simEvent.Size);

                default:
                    return simEvent.Monster == _playerSlot;
            }
        }

        bool IsDevice(string wanted, int index)
        {
            return string.IsNullOrEmpty(wanted) || (_course != null && _course.IndexOf(wanted) == index);
        }
    }
}
