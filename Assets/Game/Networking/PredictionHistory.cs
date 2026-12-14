using UnityEngine;

namespace SkylineSquabble.Networking
{
    /// <summary>
    /// Where a client foresaw its own monster, frame by frame, and when each input it sent began to act. A state
    /// from the host says which input it has seen and for how long it has acted on it; this class answers where
    /// the client had the monster at that same moment, so the two are compared like for like.
    ///
    /// It replaces comparing against where the monster stood when the input was sent (2026-12-06). The host had
    /// by then moved the monster on for anything up to a frame and a send interval more, at 14 m/s as much as
    /// half a metre, a different amount with every state: an error that was not one, corrected thirty times a
    /// second, was the stutter a joined player saw on their own monster and, the camera being fixed to it, on
    /// the whole screen.
    /// </summary>
    public sealed class PredictionHistory
    {
        /// <summary>How many frames are remembered: over two seconds at 240 frames a second.</summary>
        public const int FrameCapacity = 512;

        /// <summary>How many sent inputs are remembered: over a second at <see cref="NetProtocol.InputRateHz"/>.</summary>
        public const int InputCapacity = 128;

        struct Frame
        {
            public double Time;
            public Vector2 Position;
            public float Height;
            public Vector2 Shift;
            public float Lift;
        }

        readonly Frame[] _frames = new Frame[FrameCapacity];
        readonly double[] _inputTime = new double[InputCapacity];
        readonly ushort[] _inputSequence = new ushort[InputCapacity];
        readonly bool[] _inputKnown = new bool[InputCapacity];
        int _count;
        int _next;
        Vector2 _shift;
        float _lift;

        /// <summary>How many frames are remembered now.</summary>
        public int Count => _count;

        /// <summary>Forgets everything, for a new round or after a snap.</summary>
        public void Clear()
        {
            _count = 0;
            _next = 0;
            _shift = Vector2.zero;
            _lift = 0f;
            for (int i = 0; i < InputCapacity; i++)
            {
                _inputKnown[i] = false;
            }
        }

        /// <summary>Remembers where the monster was foreseen at a moment of the prediction's own clock. Moments must not go back.</summary>
        public void Record(double time, Vector2 position, float height)
        {
            _frames[_next] = new Frame { Time = time, Position = position, Height = height, Shift = _shift, Lift = _lift };
            _next = (_next + 1) % FrameCapacity;
            _count = Mathf.Min(_count + 1, FrameCapacity);
        }

        /// <summary>Remembers the moment from which a sent input acted on the prediction.</summary>
        public void MarkInput(ushort sequence, double time)
        {
            int index = sequence % InputCapacity;
            _inputSequence[index] = sequence;
            _inputTime[index] = time;
            _inputKnown[index] = true;
        }

        /// <summary>
        /// A correction has moved the monster: every remembered moment moves with it, so what is left of the error
        /// is measured against the corrected path and nothing is corrected twice.
        /// </summary>
        public void Shift(Vector2 offset, float lift)
        {
            _shift += offset;
            _lift += lift;
        }

        /// <summary>
        /// Where the monster was foreseen <paramref name="age"/> seconds after input <paramref name="sequence"/>
        /// began to act. A moment later than the newest remembered is the newest; false when the input or the
        /// moment is no longer remembered.
        /// </summary>
        public bool TryReference(ushort sequence, float age, out Vector2 position, out float height)
        {
            position = Vector2.zero;
            height = 0f;
            int index = sequence % InputCapacity;
            if (_count == 0 || !_inputKnown[index] || _inputSequence[index] != sequence)
            {
                return false;
            }

            double moment = _inputTime[index] + age;
            Frame newer = At(0);
            if (moment >= newer.Time)
            {
                Read(in newer, out position, out height);
                return true;
            }

            for (int back = 1; back < _count; back++)
            {
                Frame older = At(back);
                if (moment >= older.Time)
                {
                    double span = newer.Time - older.Time;
                    float share = span > 0.0000001 ? (float)((moment - older.Time) / span) : 1f;
                    Read(in older, out Vector2 olderPosition, out float olderHeight);
                    Read(in newer, out Vector2 newerPosition, out float newerHeight);
                    position = Vector2.LerpUnclamped(olderPosition, newerPosition, share);
                    height = Mathf.LerpUnclamped(olderHeight, newerHeight, share);
                    return true;
                }

                newer = older;
            }

            return false;
        }

        /// <summary>
        /// The moment of the prediction's clock a state from the host stands for: <paramref name="age"/> seconds
        /// after input <paramref name="sequence"/> began to act here. False when the input is no longer remembered.
        /// </summary>
        public bool TryMoment(ushort sequence, float age, out double moment)
        {
            int index = sequence % InputCapacity;
            bool known = _inputKnown[index] && _inputSequence[index] == sequence;
            moment = known ? _inputTime[index] + age : 0d;
            return known;
        }

        /// <summary>The frame <paramref name="back"/> frames before the newest.</summary>
        Frame At(int back)
        {
            return _frames[(_next - 1 - back + (FrameCapacity * 2)) % FrameCapacity];
        }

        void Read(in Frame frame, out Vector2 position, out float height)
        {
            position = frame.Position + (_shift - frame.Shift);
            height = frame.Height + (_lift - frame.Lift);
        }
    }
}
