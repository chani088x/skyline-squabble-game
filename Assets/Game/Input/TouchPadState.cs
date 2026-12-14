using UnityEngine;

namespace SkylineSquabble.Input
{
    /// <summary>The buttons of the on-screen controller.</summary>
    public enum TouchButton
    {
        Action = 0,
        Jump = 1,
        Dash = 2,
        CancelGrab = 3,
        UseItem = 4,
        Respawn = 5,

        /// <summary>The slap button (story 097).</summary>
        Slap = 6,

        /// <summary>Down in a game of three or four, the arrows that step the view through the monsters standing (story 114).</summary>
        WatchPrevious = 7,
        WatchNext = 8
    }

    /// <summary>
    /// What the on-screen controller is asking for right now. The widgets on screen write to it and
    /// <see cref="LocalPlayerInput"/> reads it once a frame, beside the keyboard and the pad. It knows
    /// nothing of the screen, so its rules can be tested without one.
    /// </summary>
    public sealed class TouchPadState
    {
        public const int ButtonCount = 9;

        readonly bool[] _held = new bool[ButtonCount];
        readonly bool[] _pressed = new bool[ButtonCount];
        Vector2 _look;

        /// <summary>The stick, each axis from -1 to 1; never longer than 1.</summary>
        public Vector2 Move { get; private set; }

        /// <summary>Sets the stick. A push past the rim counts as a full push.</summary>
        public void SetMove(Vector2 value)
        {
            Move = Vector2.ClampMagnitude(value, 1f);
        }

        /// <summary>Adds a drag across the view, as a fraction of the screen's height: right and up are positive.</summary>
        public void AddLook(Vector2 screenHeights)
        {
            _look += screenHeights;
        }

        /// <summary>The drag gathered since the last call. Reading it empties it.</summary>
        public Vector2 ConsumeLook()
        {
            Vector2 look = _look;
            _look = Vector2.zero;
            return look;
        }

        /// <summary>Says a button is down or up. Going down is remembered as one press until it is read.</summary>
        public void SetButton(TouchButton button, bool held)
        {
            int index = (int)button;
            if (held && !_held[index])
            {
                _pressed[index] = true;
            }

            _held[index] = held;
        }

        /// <summary>True while a finger is on the button.</summary>
        public bool IsHeld(TouchButton button)
        {
            return _held[(int)button];
        }

        /// <summary>True once for each time the button went down, however many frames it was held.</summary>
        public bool ConsumePress(TouchButton button)
        {
            int index = (int)button;
            bool pressed = _pressed[index];
            _pressed[index] = false;
            return pressed;
        }

        /// <summary>Lets go of everything, so nothing pressed before a pause fires after it.</summary>
        public void Clear()
        {
            Move = Vector2.zero;
            _look = Vector2.zero;
            for (int i = 0; i < ButtonCount; i++)
            {
                _held[i] = false;
                _pressed[i] = false;
            }
        }

        /// <summary>
        /// Turns how far the thumb is from the middle of the stick into a push. Inside the dead zone
        /// it is no push at all; from its edge the push grows evenly to full at the rim.
        /// </summary>
        /// <param name="offset">Thumb position relative to the stick's middle.</param>
        /// <param name="radius">Distance from the middle to the rim, in the same units.</param>
        /// <param name="deadZone">Fraction of the radius, from 0 up to but not including 1, that counts as no push.</param>
        public static Vector2 StickValue(Vector2 offset, float radius, float deadZone)
        {
            if (radius <= 0f)
            {
                return Vector2.zero;
            }

            float reach = offset.magnitude / radius;
            if (reach <= deadZone || reach <= 0f)
            {
                return Vector2.zero;
            }

            float push = Mathf.Clamp01((reach - deadZone) / (1f - deadZone));
            return offset.normalized * push;
        }
    }
}
