using System;
using UnityEngine;

namespace SkylineSquabble.Networking
{
    /// <summary>
    /// A client's own dash on its own clock (story 117). The cooldown starts on the frame of the press and runs down
    /// every frame; read from the host's states it started a round trip late and stepped thirty times a second. It is
    /// kept as the moment the next dash is free, on the prediction clock: the moment a press made here reaches a host
    /// whose cooldown is over. The host's own cooldown corrects it once the host has heard the press.
    /// </summary>
    public sealed class DashForecast
    {
        /// <summary>How long the host's answer to a dash begun here is waited for, in seconds; after that its word is taken as it is.</summary>
        public const float UnansweredSeconds = 1f;

        /// <summary>A difference from the host's cooldown smaller than this is left alone, in seconds: it is the two clocks' jitter.</summary>
        public const float TrustSeconds = 0.08f;

        /// <summary>
        /// The dash is free here this long after the host's cooldown is worked out to be over, at most, in seconds: a
        /// press on the very edge reaches the host a little sooner or later than the last one did, and one the host
        /// refuses is a dash shown here and then taken back.
        /// </summary>
        public const float MarginSeconds = 0.05f;

        /// <summary>The margin is this share of the round trip when that is shorter: a quick link is a steady one.</summary>
        public const float MarginShare = 0.5f;

        double _readyAt;
        double _pressedAt;
        double _echoUntil;
        float _margin;
        ushort _sequence;
        bool _sequenceKnown;
        bool _echo;

        /// <summary>True from a dash begun here until the host has answered the press.</summary>
        public bool Unanswered { get; private set; }

        /// <summary>How many times the host's cooldown has moved this one. For tests and measuring.</summary>
        public int Corrections { get; private set; }

        /// <summary>How many dashes begun here the host refused. For tests and measuring.</summary>
        public int Refusals { get; private set; }

        /// <summary>True while the first input sent after the press is still to be noted.</summary>
        public bool WantsSequence => Unanswered && !_sequenceKnown;

        /// <summary>Nothing is awaited from the host any more, and the dash is free at <paramref name="readyAt"/>.</summary>
        public void Clear(double readyAt)
        {
            Unanswered = false;
            _sequenceKnown = false;
            _echo = false;
            _readyAt = readyAt;
        }

        /// <summary>Seconds until a dash is free again, 0 when it is.</summary>
        public float Left(double now)
        {
            return (float)Math.Max(0d, _readyAt - now);
        }

        /// <summary>True when a press now is a dash.</summary>
        public bool Ready(double now)
        {
            return _readyAt <= now;
        }

        /// <summary>A dash begins here at <paramref name="now"/>: its cooldown runs from this moment.</summary>
        public void Begin(double now, float dashSeconds, float cooldownSeconds)
        {
            Unanswered = true;
            _sequenceKnown = false;
            _pressedAt = now;
            _readyAt = now + cooldownSeconds + _margin;
            _echo = true;
            _echoUntil = now + dashSeconds + UnansweredSeconds;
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

        /// <summary>
        /// A state from the host. Until it has heard the press its cooldown is of before the dash and is not looked
        /// at; from then on a cooldown further off than <see cref="TrustSeconds"/> is taken, carried on to this
        /// machine's own moment.
        /// </summary>
        /// <param name="hostLeft">The host's cooldown in that state, in seconds.</param>
        /// <param name="hostDashing">True when that state shows the monster dashing.</param>
        /// <param name="ack">The newest input the host had when it made the state.</param>
        /// <param name="timed">True when <paramref name="moment"/> is known.</param>
        /// <param name="moment">The moment on the prediction clock that state stands for.</param>
        /// <returns>True when the host refused a dash begun here: it is to stop.</returns>
        public bool Reconcile(float hostLeft, bool hostDashing, ushort ack, bool timed, double moment, double now)
        {
            bool refused = false;
            if (Unanswered)
            {
                bool heard = _sequenceKnown && PullForecast.Covers(ack, _sequence);
                if (!heard && now - _pressedAt <= UnansweredSeconds)
                {
                    return false;
                }

                Unanswered = false;
                refused = heard && !hostDashing && hostLeft <= 0f;
                Refusals += refused ? 1 : 0;
            }

            if (!hostDashing)
            {
                // The host's states have stopped showing the dash shown here: one they show from now on is another.
                _echo = false;
            }

            if (timed)
            {
                _margin = Mathf.Min(MarginSeconds, (float)Math.Max(0d, now - moment) * MarginShare);
            }

            double hostReadyAt = (timed ? moment : now) + hostLeft + (hostLeft > 0f ? _margin : 0f);
            if (Math.Abs(Math.Max(hostReadyAt, now) - Math.Max(_readyAt, now)) > TrustSeconds)
            {
                _readyAt = hostReadyAt;
                Corrections++;
            }

            return refused;
        }

        /// <summary>
        /// True when the monster is to be drawn dashing: while it dashes here, or while the host shows a dash that
        /// was not begun here. The host's flag for a dash already shown here comes a round trip late and would
        /// draw the dash that much longer.
        /// </summary>
        public bool Shows(bool dashingHere, bool hostDashing, double now)
        {
            return dashingHere || (hostDashing && !(_echo && now <= _echoUntil));
        }

        /// <summary>Puts the dash into the local monster as it is drawn and as the HUD reads it.</summary>
        public void Apply(ref MonsterSnapshot mine, bool dashingHere, double now)
        {
            mine.Dashing = Shows(dashingHere, mine.Dashing, now);
            mine.DashCooldown = Left(now);
        }
    }
}
