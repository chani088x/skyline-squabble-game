using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Networking
{
    /// <summary>Where a client's forecast of its own pull stands.</summary>
    public enum PullStage : byte
    {
        /// <summary>Nothing is foreseen: the host's state is shown as it comes.</summary>
        None,

        /// <summary>A pull is under way on this machine, ahead of the host's word of it.</summary>
        Pulling,

        /// <summary>The key was let go here: the host's pull, in states from before it heard, is not shown.</summary>
        LetGo
    }

    /// <summary>What a step of the forecast changed, for the sounds that go with it.</summary>
    public enum PullChange : byte
    {
        None,

        /// <summary>The player let go before the gauge was full: the pull is over here at once.</summary>
        LetGo,

        /// <summary>The host did not start the pull, or broke it off: the gauge and the building go back.</summary>
        RolledBack,

        /// <summary>The host has what was pulled in the monster's hand (or the snack eaten): its state is shown from here.</summary>
        HandedOver
    }

    /// <summary>
    /// A client's own pull, foreseen (story 117). The host decides every pull, and its word of one came back a round
    /// trip after the press, thirty times a second: the ring round the crosshair appeared late and stood still on
    /// three frames in four. Here the pull starts on the frame of the press, by the rules' own choice of target and
    /// length (<see cref="PullRules"/>), and the gauge fills every frame on this machine's clock.
    ///
    /// The gauge is where the host's will be when what the player does now reaches it: full here means letting go
    /// now keeps the building. The host's states say which input they have seen (their acknowledgement), so one that
    /// has seen the press and shows no pull is a refusal and the forecast is rolled back; one that shows the pull is
    /// measured against where the forecast stood at that same moment, and the difference closes a little a frame.
    /// </summary>
    public sealed class PullForecast
    {
        /// <summary>The longest a pull is shown with no word from the host that has seen its press, in seconds; then it is rolled back.</summary>
        public const float UnansweredSeconds = 1f;

        /// <summary>
        /// How far the host's gauge may be from the forecast's, in seconds of pulling, before the forecast moves
        /// to it. Inputs reach the host a few milliseconds early or late and its frames are not this machine's: a
        /// difference this small is that, measured anew with every state, and chasing it would make the gauge shake.
        /// </summary>
        public const float TrustSeconds = 0.04f;

        /// <summary>A difference this large, in seconds of pulling, is not smoothed: the gauge is put where the host has it.</summary>
        public const float SnapSeconds = 0.25f;

        /// <summary>While a difference closes the gauge fills no slower than this share of its speed, so it never stops or goes back.</summary>
        public const float SlowestShare = 0.5f;

        /// <summary>While a difference closes the gauge fills no faster than this many times its speed.</summary>
        public const float FastestShare = 2f;

        const float ShortestSeconds = 0.01f;

        double _startedAt;
        double _heardAt;
        float _pending;
        ushort _sequence;
        bool _sequenceKnown;

        /// <summary>Where the forecast stands.</summary>
        public PullStage Stage { get; private set; }

        /// <summary>What the monster is foreseen doing: <see cref="MonsterAction.Grabbing"/>, or <see cref="MonsterAction.Eating"/> taken over from the host.</summary>
        public MonsterAction Action { get; private set; } = MonsterAction.Grabbing;

        /// <summary>The building coming up, or <see cref="MonsterState.NoBuilding"/>.</summary>
        public int Building { get; private set; } = MonsterState.NoBuilding;

        /// <summary>The defence tank coming up, or <see cref="MonsterState.NoTank"/>.</summary>
        public int Tank { get; private set; } = MonsterState.NoTank;

        /// <summary>How long the pull takes, in seconds.</summary>
        public float Duration { get; private set; }

        /// <summary>True once a state from the host that had seen the press showed the same pull.</summary>
        public bool Confirmed { get; private set; }

        /// <summary>How many pulls the host has refused or broken off. For tests.</summary>
        public int RollBacks { get; private set; }

        /// <summary>True while the monster is foreseen pulling (or eating): it stands still, as in the rules.</summary>
        public bool IsPulling => Stage == PullStage.Pulling;

        /// <summary>True while the press or the letting go has not yet gone out in an input: the next one sent carries it.</summary>
        public bool WantsSequence => Stage != PullStage.None && !_sequenceKnown;

        /// <summary>Forgets everything: a new round, a knock-out, a ride on the wheel.</summary>
        public void Clear()
        {
            Stage = PullStage.None;
            Action = MonsterAction.Grabbing;
            Building = MonsterState.NoBuilding;
            Tank = MonsterState.NoTank;
            Duration = 0f;
            Confirmed = false;
            _pending = 0f;
            _sequenceKnown = false;
        }

        /// <summary>The press: a pull of a building or a tank starts now, with the gauge empty, as in the rules' own step.</summary>
        /// <param name="now">The prediction's clock at the end of the frame of the press.</param>
        public void Begin(double now, int building, int tank, float duration)
        {
            Stage = PullStage.Pulling;
            Action = MonsterAction.Grabbing;
            Building = building;
            Tank = tank;
            Duration = Mathf.Max(ShortestSeconds, duration);
            Confirmed = false;
            _startedAt = now;
            _heardAt = now;
            _pending = 0f;
            _sequenceKnown = false;
        }

        /// <summary>An input has gone out: if the press or the letting go was waiting for one, this is the one that carries it.</summary>
        public void MarkSent(ushort sequence)
        {
            if (WantsSequence)
            {
                _sequence = sequence;
                _sequenceKnown = true;
            }
        }

        /// <summary>How full the gauge is at a moment of the prediction's clock, 0 to 1; 0 with no pull foreseen.</summary>
        public float Progress(double now)
        {
            return Stage == PullStage.Pulling ? Mathf.Clamp01((float)((now - _startedAt) / Duration)) : 0f;
        }

        /// <summary>
        /// One frame: what is left of a difference with the host closes a little, and the rules' own ways out of a
        /// pull are taken at once: the key let go or the cancel key before the gauge is full.
        /// </summary>
        /// <param name="now">The prediction's clock at the end of this frame.</param>
        public PullChange Advance(double now, float deltaTime, bool held, bool cancel)
        {
            if (Stage == PullStage.LetGo)
            {
                if (now - _heardAt > UnansweredSeconds)
                {
                    Stage = PullStage.None;
                }

                return PullChange.None;
            }

            if (Stage != PullStage.Pulling)
            {
                return PullChange.None;
            }

            // What is left of a difference with the host closes a little a frame, and never faster than the gauge
            // can take without showing it: it keeps filling, at half its speed at the least and twice at the most.
            float push = Mathf.Clamp(_pending * NetProtocol.CorrectionShare(deltaTime), -SlowestShare * deltaTime, (FastestShare - 1f) * deltaTime);
            _pending -= push;
            _startedAt -= push;

            // A full gauge is the host's to hand over: letting go then keeps what was pulled (as it does on the host).
            if (Action == MonsterAction.Grabbing && (cancel || !held) && Progress(now) < 1f)
            {
                Stage = PullStage.LetGo;
                _sequenceKnown = false;
                _heardAt = now;
                return PullChange.LetGo;
            }

            if (now - _heardAt > UnansweredSeconds)
            {
                return RollBack();
            }

            return PullChange.None;
        }

        /// <summary>
        /// A state from the host, newer than any before it.
        /// </summary>
        /// <param name="host">This machine's monster as the host has it.</param>
        /// <param name="hostDuration">How long the pull the host shows takes, in seconds (by <see cref="PullRules"/>); unused when it shows none.</param>
        /// <param name="ack">The newest input the state has seen.</param>
        /// <param name="timed">False when the moment the state stands for is no longer remembered.</param>
        /// <param name="moment">The moment of the prediction's clock the state stands for (PredictionHistory.TryMoment).</param>
        /// <param name="now">The prediction's clock now.</param>
        public PullChange Reconcile(in MonsterSnapshot host, float hostDuration, ushort ack, bool timed, double moment, double now)
        {
            bool hostPulls = Pulls(in host);
            switch (Stage)
            {
                case PullStage.LetGo:
                    if (!_sequenceKnown || !Covers(ack, _sequence))
                    {
                        return PullChange.None;
                    }

                    // The host has heard that the key is up. A pull it still shows is one it means.
                    Stage = PullStage.None;
                    goto case PullStage.None;

                case PullStage.None:
                    // A pull this machine did not foresee (the host saw something in reach that it did not), or a snack.
                    if (hostPulls && timed)
                    {
                        Adopt(in host, hostDuration, ack, moment, now);
                    }

                    return PullChange.None;

                default:
                    if (!_sequenceKnown || !Covers(ack, _sequence))
                    {
                        // The host has not heard of the press. Stunned or still getting up, it will refuse it.
                        return !hostPulls && host.Action != (byte)MonsterAction.Free ? RollBack() : PullChange.None;
                    }

                    if (hostPulls)
                    {
                        _heardAt = now;
                        Confirmed = true;
                        if (!timed)
                        {
                            return PullChange.None;
                        }

                        if (host.Action != (byte)Action || host.Grabbing != Building || host.GrabTank != Tank)
                        {
                            // The host took something else: that is what comes up.
                            Adopt(in host, hostDuration, ack, moment, now);
                            return PullChange.None;
                        }

                        float error = (host.GrabProgress * Duration) - (float)(moment - _startedAt);
                        if (Mathf.Abs(error) > SnapSeconds)
                        {
                            _startedAt -= error;
                            _pending = 0f;
                        }
                        else
                        {
                            _pending = Mathf.Abs(error) > TrustSeconds ? error : 0f;
                        }

                        return PullChange.None;
                    }

                    bool inHand = (Building >= 0 && host.Held == Building) || (Tank >= 0 && host.HeldTank == Tank);
                    if (inHand || Action == MonsterAction.Eating)
                    {
                        Stage = PullStage.None;
                        return PullChange.HandedOver;
                    }

                    return RollBack();
            }
        }

        /// <summary>The host broke the pull off and has said so in an event: the forecast ends without a second sound.</summary>
        public void EndedByHost()
        {
            if (Stage == PullStage.Pulling)
            {
                Stage = PullStage.None;
                RollBacks++;
            }
        }

        /// <summary>
        /// What the host's newest state says the monster is doing, as this machine foresees it: pulling from the
        /// press on, and free again from the moment the key is let go.
        /// </summary>
        public byte ActionOf(in MonsterSnapshot host)
        {
            if (Stage == PullStage.Pulling)
            {
                return (byte)Action;
            }

            return Stage == PullStage.LetGo && host.Action == (byte)MonsterAction.Grabbing ? (byte)MonsterAction.Free : host.Action;
        }

        /// <summary>Puts the forecast into the monster to be drawn: the pull and its gauge, or no pull once the key is let go.</summary>
        public void Apply(ref MonsterSnapshot mine, double now)
        {
            if (Stage == PullStage.Pulling)
            {
                mine.Action = (byte)Action;
                mine.Grabbing = (short)Building;
                mine.GrabTank = Tank;
                mine.GrabProgress = Progress(now);
            }
            else if (Stage == PullStage.LetGo && mine.Action == (byte)MonsterAction.Grabbing)
            {
                mine.Action = (byte)MonsterAction.Free;
                mine.Grabbing = MonsterState.NoBuilding;
                mine.GrabTank = MonsterState.NoTank;
                mine.GrabProgress = 0f;
            }
        }

        /// <summary>True when a state shows the monster pulling something up or eating: what the gauge is for.</summary>
        public static bool Pulls(in MonsterSnapshot monster)
        {
            return monster.Pulling;
        }

        /// <summary>True when the host's acknowledgement is of this input or a later one (sequences wrap).</summary>
        public static bool Covers(ushort ack, ushort sequence)
        {
            return (short)(ack - sequence) >= 0;
        }

        /// <summary>The host's pull is taken over: its target, and its gauge carried on to this machine's own moment.</summary>
        void Adopt(in MonsterSnapshot host, float hostDuration, ushort ack, double moment, double now)
        {
            Stage = PullStage.Pulling;
            Action = (MonsterAction)host.Action;
            Building = host.Action == (byte)MonsterAction.Grabbing ? host.Grabbing : MonsterState.NoBuilding;
            Tank = host.Action == (byte)MonsterAction.Grabbing ? host.GrabTank : MonsterState.NoTank;
            Duration = Mathf.Max(ShortestSeconds, hostDuration);
            Confirmed = true;
            _startedAt = moment - (host.GrabProgress * Duration);
            _heardAt = now;
            _pending = 0f;
            _sequence = ack;
            _sequenceKnown = true;
        }

        PullChange RollBack()
        {
            Stage = PullStage.None;
            RollBacks++;
            return PullChange.RolledBack;
        }
    }
}
