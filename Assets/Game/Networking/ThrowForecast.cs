using SkylineSquabble.Gameplay;

namespace SkylineSquabble.Networking
{
    /// <summary>What became of a throw foreseen here.</summary>
    public enum ThrowChange
    {
        None,

        /// <summary>The host did not throw: the building is where its state has it, and the flight shown here is taken back.</summary>
        RolledBack,

        /// <summary>The throw and its recovery are over on both machines.</summary>
        Ended
    }

    /// <summary>
    /// A client's own throw, foreseen (story 117). From the frame of the press the building is out of the hand and the
    /// monster stands for the throw's recovery, as the rules will have it. The host's states show the building in the
    /// hand until the host has heard the press, and then show the recovery a round trip later than it runs here; both
    /// are put right in the monster this machine draws and moves.
    /// </summary>
    public sealed class ThrowForecast
    {
        /// <summary>How long the host's answer to the press is waited for, in seconds; after that the throw is taken back.</summary>
        public const float UnansweredSeconds = 1f;

        double _pressedAt;
        double _freeAt;
        ushort _sequence;
        bool _sequenceKnown;

        /// <summary>True from the press until the throw and its recovery are over on both machines, or it is taken back.</summary>
        public bool Active { get; private set; }

        /// <summary>True once a state from the host that has heard the press shows the building out of the hand.</summary>
        public bool Confirmed { get; private set; }

        /// <summary>The building thrown, or <see cref="MonsterState.NoBuilding"/>.</summary>
        public int Building { get; private set; } = MonsterState.NoBuilding;

        /// <summary>How many throws foreseen here were taken back. For tests and measuring.</summary>
        public int RollBacks { get; private set; }

        /// <summary>True while the first input sent after the press is still to be noted.</summary>
        public bool WantsSequence => Active && !_sequenceKnown;

        /// <summary>Nothing is foreseen any more.</summary>
        public void Clear()
        {
            Active = false;
            Confirmed = false;
            Building = MonsterState.NoBuilding;
            _sequenceKnown = false;
        }

        /// <summary>
        /// The press, with <paramref name="building"/> in hand: thrown at <paramref name="now"/>, and the monster is
        /// free again <paramref name="recoverySeconds"/> later.
        /// </summary>
        public void Begin(double now, int building, float recoverySeconds)
        {
            Active = true;
            Confirmed = false;
            Building = building;
            _sequenceKnown = false;
            _pressedAt = now;
            _freeAt = now + recoverySeconds;
        }

        /// <summary>The input just sent: the first after the press is the one the host's answer is known by.</summary>
        public void MarkSent(ushort sequence)
        {
            if (WantsSequence)
            {
                _sequence = sequence;
                _sequenceKnown = true;
            }
        }

        /// <summary>A frame goes by: a press the host never answers is taken back.</summary>
        public ThrowChange Advance(double now)
        {
            if (!Active)
            {
                return ThrowChange.None;
            }

            if (!Confirmed)
            {
                return now - _pressedAt > UnansweredSeconds ? RollBack() : ThrowChange.None;
            }

            return now - _freeAt > UnansweredSeconds ? End() : ThrowChange.None;
        }

        /// <summary>A state from the host, with the newest input it had when it made it.</summary>
        public ThrowChange Reconcile(in MonsterSnapshot host, ushort ack, double now)
        {
            if (!Active)
            {
                return ThrowChange.None;
            }

            bool hostFree = host.Action == (byte)MonsterAction.Free;
            bool hostRecovering = host.Action == (byte)MonsterAction.Recovering;
            if (Confirmed)
            {
                // Over once it is over here and the host's states show the recovery no more; a hit ends it at once.
                return (!hostRecovering && now >= _freeAt) || (!hostRecovering && !hostFree) ? End() : ThrowChange.None;
            }

            if (!_sequenceKnown || !PullForecast.Covers(ack, _sequence))
            {
                // The host has not heard of the press. Stunned, it will refuse it: the building is knocked from the hand.
                return hostFree ? ThrowChange.None : RollBack();
            }

            if (host.Held == Building || !(hostRecovering || hostFree))
            {
                // It heard the press and did not throw.
                return RollBack();
            }

            Confirmed = true;
            return ThrowChange.None;
        }

        /// <summary>Puts the throw into the local monster as this machine moves it, draws it and reads it for the HUD.</summary>
        public void Apply(ref MonsterSnapshot mine, double now)
        {
            if (!Active)
            {
                return;
            }

            if (!Confirmed && mine.Held == Building)
            {
                // The host's state is of before the press: the building is still in its hand there.
                mine.Held = MonsterState.NoBuilding;
            }

            if (mine.Action == (byte)MonsterAction.Free || mine.Action == (byte)MonsterAction.Recovering)
            {
                // The recovery runs on this machine's clock: the host's is that of this throw, a round trip late.
                mine.Action = (byte)(now < _freeAt ? MonsterAction.Recovering : MonsterAction.Free);
            }
        }

        ThrowChange RollBack()
        {
            Clear();
            RollBacks++;
            return ThrowChange.RolledBack;
        }

        ThrowChange End()
        {
            Clear();
            return ThrowChange.Ended;
        }
    }
}
