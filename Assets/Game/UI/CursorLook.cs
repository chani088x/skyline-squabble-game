using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The rules of the game's cursor (story 129): a sticker arrow drawn over everything in place of the system's
    /// cursor. It swells a little on something to press, is pushed in while the button is held and springs back
    /// when the button is let go. Here: where it shows, how large it is drawn and where it lies. The picture
    /// itself is <see cref="GameCursor"/>'s.
    /// </summary>
    public static class CursorLook
    {
        /// <summary>The picture's side on a screen 1080 high, in the UI's units: it grows with the screen as the UI does.</summary>
        public const float Size = 48f;

        /// <summary>How large it is drawn on something to press.</summary>
        public const float OverControlScale = 1.12f;

        /// <summary>How large it is drawn while the button is held down.</summary>
        public const float PressedScale = 0.9f;

        /// <summary>How long it springs for once the button is let go, in seconds.</summary>
        public const float BounceSeconds = 0.24f;

        /// <summary>How much larger than its size the spring makes it at its highest.</summary>
        public const float BounceRise = 0.14f;

        /// <summary>How fast it eases to a new size, as the buttons do (<see cref="SignMotion"/>).</summary>
        public const float EaseRate = 26f;

        /// <summary>
        /// The point of the picture that is the pointer: the outer end of the arrow's tip, as parts of the picture
        /// from its top left (tools/draw_cursor.py draws the tip there).
        /// </summary>
        public static readonly Vector2 Tip = new Vector2(0.085f, 0.04f);

        /// <summary>The same point as a pivot, which is counted from the bottom left: the picture turns and grows about its tip.</summary>
        public static Vector2 Pivot => new Vector2(Tip.x, 1f - Tip.y);

        /// <summary>
        /// Whether the picture stands in for the system's cursor: wherever there is a free pointer to draw. Not in
        /// play (the cursor is locked and hidden), not with the on-screen controller (a phone has no cursor), not
        /// without a mouse, and not while another window has the focus: the system's cursor is left to it then.
        /// </summary>
        public static bool ReplacesSystemCursor(bool locked, bool touch, bool hasMouse, bool focused, bool followFocus)
        {
            return !locked && !touch && hasMouse && (focused || !followFocus);
        }

        /// <summary>Whether the picture is drawn: it stands in for the system's cursor and the pointer is inside the window.</summary>
        public static bool Shown(bool replaces, Vector2 pointer, float width, float height)
        {
            return replaces && pointer.x >= 0f && pointer.y >= 0f && pointer.x <= width && pointer.y <= height;
        }

        /// <summary>
        /// The size it comes to rest at: larger on something to press, smaller while held down (held down on
        /// something to press it is still the smaller). With Reduce Motion its size never changes.
        /// </summary>
        public static float RestScale(bool overControl, bool pressed, bool reducedMotion)
        {
            if (reducedMotion)
            {
                return 1f;
            }

            return pressed ? PressedScale : overControl ? OverControlScale : 1f;
        }

        /// <summary>
        /// How much the spring adds to its size this long after the button was let go: up to
        /// <see cref="BounceRise"/> half way through <see cref="BounceSeconds"/> and back to nothing. None with
        /// Reduce Motion.
        /// </summary>
        public static float Bounce(float secondsSinceRelease, bool reducedMotion)
        {
            if (reducedMotion || secondsSinceRelease <= 0f || secondsSinceRelease >= BounceSeconds)
            {
                return 0f;
            }

            return BounceRise * Mathf.Sin(Mathf.PI * secondsSinceRelease / BounceSeconds);
        }

        /// <summary>The size a frame later on its way to a new one; with Reduce Motion it is there at once.</summary>
        public static float Ease(float from, float to, float deltaSeconds, bool reducedMotion)
        {
            return reducedMotion ? to : Mathf.Lerp(from, to, 1f - Mathf.Exp(-EaseRate * Mathf.Max(0f, deltaSeconds)));
        }

        /// <summary>Where a point of the screen lies on a canvas drawn at this scale, from its bottom left.</summary>
        public static Vector2 CanvasPoint(Vector2 screenPoint, float canvasScale)
        {
            return canvasScale > 0f ? screenPoint / canvasScale : Vector2.zero;
        }
    }
}
