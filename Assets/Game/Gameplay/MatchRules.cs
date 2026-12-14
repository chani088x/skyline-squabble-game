using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// The match state machine's transition table and win rules (design/game-brief.md,
    /// Player goal and fail state).
    /// </summary>
    public static class MatchRules
    {
        /// <summary>Winner value for a match that ended level.</summary>
        public const int Draw = -1;

        /// <summary>Winner value while no result exists.</summary>
        public const int Undecided = -2;

        static readonly (MatchPhase From, MatchPhase To)[] Transitions =
        {
            (MatchPhase.Waiting, MatchPhase.Countdown),
            (MatchPhase.Countdown, MatchPhase.Fighting),
            (MatchPhase.Fighting, MatchPhase.Finished),
            (MatchPhase.Finished, MatchPhase.Countdown)
        };

        /// <summary>True when the table allows moving between the two phases.</summary>
        public static bool CanTransition(MatchPhase from, MatchPhase to)
        {
            foreach ((MatchPhase From, MatchPhase To) transition in Transitions)
            {
                if (transition.From == from && transition.To == to)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Who has won the set: the first to win <paramref name="roundsToWin"/> rounds. Drawn rounds
        /// count for nobody. Story 027.
        /// </summary>
        /// <returns>A slot, or <see cref="Undecided"/> while the set is still open.</returns>
        public static int SetWinner(int wins0, int wins1, int roundsToWin)
        {
            return SetWinner(new[] { wins0, wins1 }, 2, roundsToWin);
        }

        /// <summary>
        /// Who has won the set among <paramref name="count"/> players: the one who has won
        /// <paramref name="roundsToWin"/> rounds and more than anyone else.
        /// </summary>
        public static int SetWinner(int[] wins, int count, int roundsToWin)
        {
            if (roundsToWin <= 0)
            {
                return Undecided;
            }

            int best = Undecided;
            int most = -1;
            bool shared = false;
            for (int slot = 0; slot < count; slot++)
            {
                if (wins[slot] > most)
                {
                    most = wins[slot];
                    best = slot;
                    shared = false;
                }
                else if (wins[slot] == most)
                {
                    shared = true;
                }
            }

            return !shared && most >= roundsToWin ? best : Undecided;
        }

        /// <summary>True when the round just counted leaves the set of <paramref name="count"/> players open.</summary>
        public static bool SetContinues(int[] wins, int count, int roundsToWin)
        {
            return roundsToWin > 0 && SetWinner(wins, count, roundsToWin) == Undecided;
        }

        /// <summary>
        /// True when the round just counted leaves the set open, so the next round follows by itself
        /// instead of waiting for a rematch (story 039). Never with sets turned off.
        /// </summary>
        public static bool SetContinues(int wins0, int wins1, int roundsToWin)
        {
            return roundsToWin > 0 && SetWinner(wins0, wins1, roundsToWin) == Undecided;
        }

        /// <summary>Decides whether the match is over and who won.</summary>
        /// <returns>True when the match has ended; <paramref name="winner"/> is then a slot or <see cref="Draw"/>.</returns>
        public static bool TryResolve(float health0, float health1, bool timeExpired, out int winner)
        {
            return TryResolve(new[] { health0, health1 }, 2, timeExpired, out winner);
        }

        /// <summary>
        /// Decides whether a round of <paramref name="count"/> monsters is over and who won. It is over
        /// when one monster or none is left standing; that one wins, and with none it is a draw. When
        /// time runs out the standing monster with the most health wins, and a tie for the most is a draw.
        /// </summary>
        public static bool TryResolve(float[] health, int count, bool timeExpired, out int winner)
        {
            winner = Undecided;
            int standing = 0;
            int last = Undecided;
            for (int slot = 0; slot < count; slot++)
            {
                if (health[slot] > 0f)
                {
                    standing++;
                    last = slot;
                }
            }

            if (standing <= 1)
            {
                winner = standing == 1 ? last : Draw;
                return true;
            }

            if (!timeExpired)
            {
                return false;
            }

            float most = float.MinValue;
            for (int slot = 0; slot < count; slot++)
            {
                if (health[slot] > 0f && health[slot] > most + 0.0001f)
                {
                    most = health[slot];
                    winner = slot;
                }
            }

            for (int slot = 0; slot < count; slot++)
            {
                if (slot != winner && health[slot] > 0f && Mathf.Approximately(health[slot], most))
                {
                    winner = Draw;
                    break;
                }
            }

            return true;
        }
    }
}
