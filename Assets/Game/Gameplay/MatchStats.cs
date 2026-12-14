using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>What one monster did in the round so far.</summary>
    public struct MatchStatLine
    {
        /// <summary>Buildings thrown.</summary>
        public int Throws;

        /// <summary>Thrown buildings that hurt the opponent.</summary>
        public int ThrowHits;

        /// <summary>Slaps that landed.</summary>
        public int Slaps;

        /// <summary>Health taken off the opponent.</summary>
        public float Damage;

        /// <summary>The most health taken off by one hit.</summary>
        public float BiggestHit;
    }

    /// <summary>
    /// Counts what each monster did in a round from the simulation's events. The host and a joined
    /// player see the same events, so both arrive at the same numbers without sending anything extra.
    /// </summary>
    public sealed class MatchStats
    {
        const int Slots = GameSimulation.MaxPlayers;

        readonly MatchStatLine[] _lines = new MatchStatLine[Slots];

        /// <summary>The numbers for one monster; an empty line for a slot that does not exist.</summary>
        public MatchStatLine Of(int slot)
        {
            return IsSlot(slot) ? _lines[slot] : default;
        }

        /// <summary>Starts counting again from nothing.</summary>
        public void Reset()
        {
            for (int i = 0; i < Slots; i++)
            {
                _lines[i] = default;
            }
        }

        /// <summary>Counts one event. A new round's countdown clears the numbers.</summary>
        public void Handle(in SimEvent simEvent)
        {
            switch (simEvent.Kind)
            {
                case SimEventKind.PhaseChanged:
                    if ((MatchPhase)Mathf.RoundToInt(simEvent.Value) == MatchPhase.Countdown)
                    {
                        Reset();
                    }

                    break;

                case SimEventKind.ThrowStarted:
                    if (IsSlot(simEvent.Monster))
                    {
                        _lines[simEvent.Monster].Throws++;
                    }

                    break;

                case SimEventKind.ThrowLanded:
                    if (IsSlot(simEvent.Monster) && IsSlot(simEvent.Other) && simEvent.Other != simEvent.Monster)
                    {
                        _lines[simEvent.Monster].ThrowHits++;
                    }

                    break;

                case SimEventKind.Slapped:
                    if (IsSlot(simEvent.Monster))
                    {
                        _lines[simEvent.Monster].Slaps++;
                    }

                    break;

                case SimEventKind.MonsterHit:
                    // Monster is the one hurt; Other is the one who did it.
                    if (IsSlot(simEvent.Other) && simEvent.Other != simEvent.Monster && simEvent.Value > 0f)
                    {
                        _lines[simEvent.Other].Damage += simEvent.Value;
                        _lines[simEvent.Other].BiggestHit = Mathf.Max(_lines[simEvent.Other].BiggestHit, simEvent.Value);
                    }

                    break;
            }
        }

        static bool IsSlot(int slot)
        {
            return slot >= 0 && slot < Slots;
        }
    }
}
