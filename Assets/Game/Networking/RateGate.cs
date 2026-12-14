namespace SkylineSquabble.Networking
{
    /// <summary>
    /// Lets a request through no more often than once in an interval, and counts the ones it turns
    /// away (production/security/security-audit-2026-11-24-full.md, SEC-008). A request that is
    /// turned away does not move the next allowed time, so a flood cannot lock its sender out. It
    /// is told the time, so it can be tested without a clock.
    /// </summary>
    public sealed class RateGate
    {
        readonly float _intervalSeconds;
        float _allowedAt;
        bool _used;

        /// <param name="intervalSeconds">The least time between two requests that are let through.</param>
        public RateGate(float intervalSeconds)
        {
            _intervalSeconds = intervalSeconds;
        }

        /// <summary>How many requests have been turned away.</summary>
        public int Refused { get; private set; }

        /// <summary>True when a request arriving now may go through. The first always may.</summary>
        public bool Allow(float now)
        {
            if (_used && now < _allowedAt)
            {
                Refused++;
                return false;
            }

            _used = true;
            _allowedAt = now + _intervalSeconds;
            return true;
        }

        /// <summary>
        /// Starts afresh for another sender: its first request goes through, whatever the one before sent and when.
        /// The count of those turned away is kept.
        /// </summary>
        public void Reset()
        {
            _used = false;
            _allowedAt = 0f;
        }
    }
}
