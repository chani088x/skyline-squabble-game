namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// Decides whether a round counts towards the player's record and achievements
    /// (production/security/security-audit-2026-11-24-full.md, SEC-007). A round against the AI
    /// always does. An online round does only when it lasted a while and both players played: two
    /// copies of the game on one machine, one of them left alone, could otherwise fill the record of
    /// the one and the losses of the other. It is told the time and what happened, so its rules can
    /// be tested without a match.
    /// </summary>
    public sealed class RoundCredit
    {
        readonly float _minimumSeconds;
        float _startedAt;
        bool _judged;

        /// <param name="minimumSeconds">How long an online round must last to count.</param>
        public RoundCredit(float minimumSeconds)
        {
            _minimumSeconds = minimumSeconds;
        }

        /// <summary>True once the opponent has done something of its own in this round.</summary>
        public bool OpponentActive { get; private set; }

        /// <summary>True once this player's monster has done something of its own in this round.</summary>
        public bool LocalActive { get; private set; }

        /// <summary>A round has begun. Whatever was known of the last one is forgotten.</summary>
        public void Begin(float now)
        {
            _startedAt = now;
            OpponentActive = false;
            LocalActive = false;
            _judged = false;
        }

        /// <summary>
        /// Notes what happened in the round. Only what a monster does itself is activity: being hit,
        /// landing, being shelled and having a pull broken all happen to a monster nobody is playing.
        /// </summary>
        public void Observe(in SimEvent simEvent, int localSlot)
        {
            switch (simEvent.Kind)
            {
                case SimEventKind.Dashed:
                case SimEventKind.GrabStarted:
                case SimEventKind.ThrowStarted:
                case SimEventKind.TankGrabbed:
                case SimEventKind.ShotFired:
                case SimEventKind.Slapped:
                case SimEventKind.WeaponSwung:
                case SimEventKind.WaterFired:
                case SimEventKind.Jumped:
                    if (simEvent.Monster == localSlot)
                    {
                        LocalActive = true;
                    }
                    else
                    {
                        OpponentActive = true;
                    }

                    break;
            }
        }

        /// <summary>Whether the round that has just ended counts.</summary>
        /// <param name="online">True for a round against another player; false against the AI.</param>
        public bool Counts(bool online, float now)
        {
            return !online || (OpponentActive && LocalActive && now - _startedAt >= _minimumSeconds);
        }

        /// <summary>
        /// Judges the round that has just ended, and an online round only once: asked again before the next
        /// round has begun, the answer is no (security review 2026-12-05, finding 4). A host could otherwise
        /// show a client the end of the same round over and over, and each showing would go on the record.
        /// The next round's clock starts at <see cref="Begin"/>, so two rounds that count are never closer
        /// together than the minimum.
        /// </summary>
        /// <param name="online">True for a round against another player; false against the AI.</param>
        public bool Judge(bool online, float now)
        {
            if (!online)
            {
                return true;
            }

            if (_judged)
            {
                return false;
            }

            _judged = true;
            return Counts(true, now);
        }
    }
}
