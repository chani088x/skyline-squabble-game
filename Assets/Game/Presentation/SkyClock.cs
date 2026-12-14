using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The hour the sky is drawn at (story 115; the user, 2026-12-06: "항상 낮으로"). Outside a match, on the lobby
    /// and the title's city, the hours run on as before, a day in seven minutes, so the lobby keeps its evening and
    /// its night. In a match the sky is held at <see cref="MatchHour"/>, a clear morning: on the way in the hours run
    /// on fast to it rather than jumping (2026-11-29, the user: "시간 한번에 뚝하고 바뀌는거 고쳐라"), and from then
    /// on nothing changes until the match is left.
    /// </summary>
    public sealed class SkyClock
    {
        /// <summary>The hour every match is drawn at: the sun sixty degrees up, so shadows fall to the side.</summary>
        public const float MatchHour = 10f;

        /// <summary>How fast the hours go outside a match: a day in seven minutes.</summary>
        public const float HoursPerSecond = 24f / 420f;

        /// <summary>How long the hours take to run on to a new hour.</summary>
        public const float LapseSeconds = 3f;

        float _lapseFrom;
        float _lapseHours;
        float _lapseTarget;
        float _lapseTime = -1f;
        bool _inMatch;

        /// <summary>A clock outside a match at <paramref name="hour"/>.</summary>
        public SkyClock(float hour)
        {
            Hour = Mathf.Repeat(hour, 24f);
        }

        /// <summary>The hour, 0 to 24.</summary>
        public float Hour { get; private set; }

        /// <summary>True while the hours run on fast to a new hour.</summary>
        public bool Lapsing => _lapseTime >= 0f;

        /// <summary>True while a test holds the hours still outside a match.</summary>
        public bool Frozen { get; private set; }

        /// <summary>
        /// Moves the clock on by <paramref name="deltaTime"/> seconds, in a match or out of one.
        /// </summary>
        /// <returns>True when the hour changed, so the sky must be drawn again.</returns>
        public bool Advance(float deltaTime, bool inMatch)
        {
            if (inMatch && !_inMatch)
            {
                LapseTo(MatchHour);
            }

            _inMatch = inMatch;
            if (Lapsing)
            {
                _lapseTime += Mathf.Max(0f, deltaTime);
                float done = Mathf.Clamp01(_lapseTime / LapseSeconds);
                Hour = done >= 1f ? _lapseTarget : Mathf.Repeat(_lapseFrom + (_lapseHours * Mathf.SmoothStep(0f, 1f, done)), 24f);
                if (done >= 1f)
                {
                    _lapseTime = -1f;
                }

                return true;
            }

            if (inMatch)
            {
                // Held: an hour set for a test in a match goes back at once.
                if (Hour == MatchHour)
                {
                    return false;
                }

                Hour = MatchHour;
                return true;
            }

            if (Frozen || deltaTime <= 0f)
            {
                return false;
            }

            Hour = Mathf.Repeat(Hour + (HoursPerSecond * deltaTime), 24f);
            return true;
        }

        /// <summary>Sets the hour at once, held still or not. Outside a match only: in one the match's hour comes back.</summary>
        public void Set(float hour, bool frozen)
        {
            Hour = Mathf.Repeat(hour, 24f);
            Frozen = frozen;
            _lapseTime = -1f;
        }

        /// <summary>Ends a run to a new hour at once, at that hour.</summary>
        public void Settle()
        {
            if (Lapsing)
            {
                Hour = _lapseTarget;
                _lapseTime = -1f;
            }
        }

        /// <summary>
        /// Starts the hours running on to <paramref name="hour"/>: forwards, as time goes, unless that is most of a day
        /// round, when they run back the short way instead.
        /// </summary>
        void LapseTo(float hour)
        {
            float ahead = Mathf.Repeat(hour - Hour, 24f);
            if (ahead < 0.01f)
            {
                Hour = hour;
                return;
            }

            _lapseFrom = Hour;
            _lapseHours = ahead > 18f ? ahead - 24f : ahead;
            _lapseTarget = hour;
            _lapseTime = 0f;
        }
    }
}
