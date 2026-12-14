using UnityEngine;

namespace SkylineSquabble.Networking
{
    /// <summary>
    /// Decides which moment of the host's world a client draws. States are stamped with the host's
    /// clock when taken; this class learns how that clock lines up with the local one and how
    /// unevenly states arrive, and draws far enough behind the newest state that the next one is
    /// nearly always in by the time it is needed.
    ///
    /// It replaces drawing by arrival time with a fixed 0.1 s delay. A phone's Wi-Fi holds packets
    /// back and lets them go in bunches: states that arrived together were drawn as if taken together,
    /// and a gap longer than the delay left the other monster frozen until the next bunch, which then
    /// threw it forward. That stop-and-jump was the "buffering" players saw.
    /// </summary>
    public sealed class SnapshotClock
    {
        /// <summary>How fast the estimate of the clocks' offset may slide later, in seconds per second.</summary>
        public const double OffsetDecayPerSecond = 0.02;

        /// <summary>How quickly the measure of uneven arrival follows what is seen: the share each new state gets.</summary>
        public const double JitterBlend = 0.1;

        /// <summary>The least and most a client draws behind the host's clock, in seconds.</summary>
        public const double MinimumDelay = 0.06;
        public const double MaximumDelay = 0.35;

        /// <summary>The delay is this many times the measured unevenness, on top of one send interval.</summary>
        public const double JitterMultiple = 2.5;

        /// <summary>
        /// How much faster or slower than real time the drawn moment may run to reach where it should be. The
        /// estimates above move in steps when a state arrives; drawn as they came, each step threw every other
        /// monster forward or held it back for a frame (2026-12-06).
        /// </summary>
        public const double SlewShare = 0.1;

        /// <summary>A drawn moment further than this from where it should be goes there at once, in seconds.</summary>
        public const double SnapSeconds = 0.25;

        /// <summary>How quickly the measure of the time between states follows what is seen, and the longest it takes one to be.</summary>
        public const double IntervalBlend = 0.1;
        public const double MaximumInterval = 0.2;

        readonly double _sendInterval;
        double _offset;
        double _jitter;
        double _lastLocal;
        double _lastHost;
        double _interval;
        double _drawn;
        double _drawnLocal;
        bool _drawing;
        bool _started;

        /// <param name="sendInterval">Seconds between two states the host sends.</param>
        public SnapshotClock(double sendInterval)
        {
            _sendInterval = sendInterval;
            _interval = sendInterval;
        }

        /// <summary>
        /// Seconds between two states as they are really taken: the host's send interval, or longer when the host
        /// draws fewer frames a second than it would send states.
        /// </summary>
        public double Interval => _interval;

        /// <summary>True once a state has been seen.</summary>
        public bool Started => _started;

        /// <summary>
        /// Host clock minus local clock, as given by the quickest states: the one that waited least on
        /// the way shows how the clocks line up, and later ones are measured against it.
        /// </summary>
        public double Offset => _offset;

        /// <summary>How late states typically arrive compared with the quickest, in seconds.</summary>
        public double Jitter => _jitter;

        /// <summary>How far behind the newest state the picture is drawn, in seconds.</summary>
        public double Delay => Clamp(_interval + (JitterMultiple * _jitter), MinimumDelay, MaximumDelay);

        /// <summary>Learns from a state that has just arrived.</summary>
        /// <param name="hostTime">The host's clock when the state was taken.</param>
        /// <param name="localTime">This machine's clock when it arrived.</param>
        public void Observe(double hostTime, double localTime)
        {
            double sample = hostTime - localTime;
            if (!_started)
            {
                _started = true;
                _offset = sample;
                _jitter = 0d;
                _lastLocal = localTime;
                _lastHost = hostTime;
                _interval = _sendInterval;
                return;
            }

            // A host that draws slower than it would send takes its states further apart: the delay must cover that.
            double apart = hostTime - _lastHost;
            _lastHost = hostTime;
            if (apart > 0d)
            {
                _interval += (Clamp(apart, _sendInterval, MaximumInterval) - _interval) * IntervalBlend;
            }

            // The estimate slides slowly later, so it follows a route that has become slower for good;
            // a state quicker than the estimate moves it at once.
            double elapsed = System.Math.Max(0d, localTime - _lastLocal);
            _lastLocal = localTime;
            _offset = System.Math.Max(sample, _offset - (OffsetDecayPerSecond * elapsed));
            double lateness = _offset - sample;
            _jitter += (lateness - _jitter) * JitterBlend;
        }

        /// <summary>The moment on the host's clock to draw now.</summary>
        public double RenderTime(double localTime)
        {
            return localTime + _offset - Delay;
        }

        /// <summary>
        /// The moment on the host's clock to draw this frame: it runs with the local clock and closes on
        /// <see cref="RenderTime"/> at no more than <see cref="SlewShare"/> of real time, so it never stands still
        /// or goes back. Call once a frame.
        /// </summary>
        public double Advance(double localTime)
        {
            double wanted = RenderTime(localTime);
            double elapsed = System.Math.Max(0d, localTime - _drawnLocal);
            if (!_drawing || System.Math.Abs(wanted - (_drawn + elapsed)) > SnapSeconds)
            {
                _drawing = true;
                _drawn = wanted;
                _drawnLocal = localTime;
                return _drawn;
            }

            _drawnLocal = localTime;
            _drawn += elapsed;
            double most = elapsed * SlewShare;
            _drawn += Clamp(wanted - _drawn, -most, most);
            return _drawn;
        }

        /// <summary>Starts again, for a new session.</summary>
        public void Reset()
        {
            _started = false;
            _offset = 0d;
            _jitter = 0d;
            _lastLocal = 0d;
            _lastHost = 0d;
            _interval = _sendInterval;
            _drawn = 0d;
            _drawnLocal = 0d;
            _drawing = false;
        }

        static double Clamp(double value, double minimum, double maximum)
        {
            return value < minimum ? minimum : value > maximum ? maximum : value;
        }

        /// <summary>
        /// The share of the way from an older state to a newer one for a moment between them, and past
        /// the newer one by at most <paramref name="maximumPast"/> seconds (extrapolation). Negative
        /// before the older one is not returned: it is held at 0.
        /// </summary>
        public static float Blend(double older, double newer, double moment, double maximumPast)
        {
            double span = System.Math.Max(newer - older, 0.0001);
            double limited = System.Math.Min(moment, newer + maximumPast);
            return Mathf.Max(0f, (float)((limited - older) / span));
        }
    }
}
