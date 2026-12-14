using System;
using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// Counts what the player has done towards the achievements and says when one is reached. It keeps
    /// one number for each <see cref="AchievementKind"/>; an achievement is unlocked when its kind's
    /// number reaches its target, so nothing else needs saving. Story 028.
    /// </summary>
    public sealed class AchievementTracker
    {
        /// <summary>How many kinds there are, and so how many numbers are saved.</summary>
        public static readonly int KindCount = Enum.GetValues(typeof(AchievementKind)).Length;

        /// <summary>No count goes above this, so a save file cannot make one overflow.</summary>
        public const int MaxCount = 9999;

        const float FullHealthTolerance = 0.01f;

        readonly AchievementDefinition[] _definitions;
        readonly int[] _counts;

        /// <summary>Raised once for each achievement at the moment its target is reached.</summary>
        public event Action<AchievementDefinition> Unlocked;

        /// <param name="definitions">Every achievement in the game.</param>
        /// <param name="saved">The counts from the save file, by <see cref="AchievementKind"/>; may be short or null.</param>
        public AchievementTracker(IReadOnlyList<AchievementDefinition> definitions, IReadOnlyList<int> saved)
        {
            var usable = new List<AchievementDefinition>();
            if (definitions != null)
            {
                foreach (AchievementDefinition definition in definitions)
                {
                    if (definition != null && definition.Target > 0 && IsKind((int)definition.Kind))
                    {
                        usable.Add(definition);
                    }
                }
            }

            _definitions = usable.ToArray();
            _counts = new int[KindCount];
            for (int i = 0; saved != null && i < saved.Count && i < KindCount; i++)
            {
                _counts[i] = Mathf.Clamp(saved[i], 0, MaxCount);
            }
        }

        public IReadOnlyList<AchievementDefinition> Definitions => _definitions;

        /// <summary>True when a count has changed since the last <see cref="Export"/>.</summary>
        public bool Dirty { get; private set; }

        public int Count(AchievementKind kind)
        {
            return IsKind((int)kind) ? _counts[(int)kind] : 0;
        }

        public bool IsUnlocked(AchievementDefinition definition)
        {
            return definition != null && Count(definition.Kind) >= definition.Target;
        }

        /// <summary>How far along an achievement is, never more than its target.</summary>
        public int Progress(AchievementDefinition definition)
        {
            return definition == null ? 0 : Mathf.Min(Count(definition.Kind), definition.Target);
        }

        public int UnlockedCount
        {
            get
            {
                int unlocked = 0;
                foreach (AchievementDefinition definition in _definitions)
                {
                    unlocked += IsUnlocked(definition) ? 1 : 0;
                }

                return unlocked;
            }
        }

        int[] _held;

        /// <summary>
        /// From now until <see cref="EndHold"/>, what is added is set aside instead of counted
        /// (SEC-007). An online round is judged when it ends: only then is it known whether the
        /// opponent played at all.
        /// </summary>
        public void BeginHold()
        {
            _held ??= new int[KindCount];
        }

        /// <summary>
        /// Ends a hold. The counts set aside are added, each no higher than the cap, or dropped.
        /// Does nothing when nothing was being held.
        /// </summary>
        /// <param name="keep">True when the round counts.</param>
        /// <param name="capPerKind">The most one round may add to any one count.</param>
        public void EndHold(bool keep, int capPerKind)
        {
            if (_held == null)
            {
                return;
            }

            int[] held = _held;
            _held = null;
            for (int kind = 0; keep && kind < held.Length; kind++)
            {
                Add((AchievementKind)kind, Mathf.Min(held[kind], capPerKind));
            }
        }

        /// <summary>Adds to a count and announces every achievement this takes over its target.</summary>
        public void Add(AchievementKind kind, int amount = 1)
        {
            if (!IsKind((int)kind) || amount <= 0)
            {
                return;
            }

            if (_held != null)
            {
                _held[(int)kind] = amount >= MaxCount - _held[(int)kind] ? MaxCount : _held[(int)kind] + amount;
                return;
            }

            int before = _counts[(int)kind];
            // Compared before adding, so a huge amount cannot wrap round to a negative count.
            int after = amount >= MaxCount - before ? MaxCount : before + amount;
            if (after == before)
            {
                return;
            }

            _counts[(int)kind] = after;
            Dirty = true;
            foreach (AchievementDefinition definition in _definitions)
            {
                if (definition.Kind == kind && before < definition.Target && after >= definition.Target)
                {
                    Unlocked?.Invoke(definition);
                }
            }
        }

        /// <summary>Counts what the player's own monster did in a match.</summary>
        public void Handle(in SimEvent simEvent, int localSlot)
        {
            if (simEvent.Monster != localSlot)
            {
                return;
            }

            switch (simEvent.Kind)
            {
                case SimEventKind.ThrowLanded:
                    // Other is the monster the building hurt, or -1 when it hurt nobody.
                    if (simEvent.Other >= 0 && simEvent.Other != localSlot)
                    {
                        Add(AchievementKind.ThrowHits);
                        if (simEvent.Size == (byte)BuildingSize.Large)
                        {
                            Add(AchievementKind.LargeThrowHits);
                        }
                    }

                    break;

                case SimEventKind.Slapped:
                    Add(AchievementKind.Slaps);
                    break;
            }
        }

        /// <summary>Counts the end of a round. A draw or a loss counts for nothing.</summary>
        public void RoundEnded(int winner, int localSlot, float localHealth, float fullHealth, bool againstHardAi)
        {
            if (winner != localSlot)
            {
                return;
            }

            Add(AchievementKind.RoundsWon);
            if (localHealth >= fullHealth - FullHealthTolerance)
            {
                Add(AchievementKind.PerfectRounds);
            }

            if (againstHardAi)
            {
                Add(AchievementKind.HardWins);
            }
        }

        /// <summary>The counts to put in the save file. Clears <see cref="Dirty"/>.</summary>
        public int[] Export()
        {
            Dirty = false;
            return (int[])_counts.Clone();
        }

        static bool IsKind(int kind)
        {
            return kind >= 0 && kind < KindCount;
        }
    }
}
