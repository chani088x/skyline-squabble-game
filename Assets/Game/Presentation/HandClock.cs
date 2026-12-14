using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// How long the weapon or tank in hand has been held, for the time ring (stories 099, 117). The host sends it in
    /// tenths of a second, so a ring drawn from the states moved ten times a second; this clock runs on every frame
    /// and takes the host's value only when the two are further apart than the tenth it is rounded to.
    /// </summary>
    public sealed class HandClock
    {
        /// <summary>A difference from the host's time smaller than this is its rounding and the wait between states, in seconds.</summary>
        public const float TrustSeconds = 0.12f;

        bool _holding;

        /// <summary>Seconds the thing in hand has been held; 0 with nothing in hand.</summary>
        public float Seconds { get; private set; }

        /// <summary>How many times the host's time replaced this one while something was held. For tests and measuring.</summary>
        public int Corrections { get; private set; }

        /// <summary>A state from the host: whether something is in hand, and for how long by its count.</summary>
        public void Take(bool holding, float hostSeconds)
        {
            if (!holding)
            {
                _holding = false;
                Seconds = 0f;
                return;
            }

            if (!_holding)
            {
                _holding = true;
                Seconds = hostSeconds;
                return;
            }

            if (Mathf.Abs(hostSeconds - Seconds) > TrustSeconds)
            {
                Seconds = hostSeconds;
                Corrections++;
            }
        }

        /// <summary>A frame goes by.</summary>
        public void Advance(float deltaTime)
        {
            if (_holding)
            {
                Seconds += deltaTime;
            }
        }
    }
}
