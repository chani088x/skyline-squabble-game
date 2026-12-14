using System.Globalization;
using UnityEngine;

namespace SkylineSquabble.Input
{
    /// <summary>The parts of the on-screen controller a player can move.</summary>
    public enum TouchPart
    {
        Stick = 0,
        Action = 1,
        Jump = 2,
        Dash = 3,
        Drop = 4,
        Snack = 5,

        /// <summary>The slap button (story 097).</summary>
        Slap = 6
    }

    /// <summary>
    /// Where each part of the on-screen controller stands (story-036-touch-fixes-and-outline.md). A
    /// place is the middle of the part, measured in canvas units from the part's own bottom corner of
    /// the screen: the stick from the left corner, the buttons from the right, so a layout made on one
    /// shape of screen keeps each thumb's reach on another. It knows nothing of the screen itself, so
    /// its rules can be tested without one.
    /// </summary>
    public sealed class TouchLayout
    {
        public const int PartCount = 7;

        /// <summary>How many places a layout saved before story 072 holds: the sixth was the lock-on button's.</summary>
        const int OldPartCount = 7;
        const int OldLockOnPart = 5;

        /// <summary>
        /// Marks a layout saved with the slap button (story 097). Unmarked text is older: seven places then were the
        /// lock-on layout's, six the one before the slap button.
        /// </summary>
        const string SlapFormatMark = "s";

        const char PartSeparator = ';';
        const char AxisSeparator = ',';

        // The actions stand on an arc round the largest one, a thumb's reach from its middle.
        static readonly Vector2[] Defaults =
        {
            new Vector2(256f, 256f),
            new Vector2(-210f, 230f),
            new Vector2(-402f, 95f),
            new Vector2(-441f, 271f),
            new Vector2(-345f, 422f),
            new Vector2(-590f, 100f),

            // The slap, on the same arc past the drop button: over the action button's top.
            new Vector2(-169f, 461f)
        };

        static readonly float[] Diameters = { 300f, 210f, 150f, 150f, 130f, 130f, 150f };

        readonly Vector2[] _places = new Vector2[PartCount];

        /// <summary>A layout with every part where the game puts it.</summary>
        public TouchLayout()
        {
            Reset();
        }

        /// <summary>Where the game puts a part until the player moves it.</summary>
        public static Vector2 DefaultOf(TouchPart part)
        {
            return Defaults[(int)part];
        }

        /// <summary>How much wider than its button the dash button's charge rim is drawn.</summary>
        public const float ChargeRimScale = 1.12f;

        /// <summary>How wide a part is drawn, in canvas units.</summary>
        public static float DiameterOf(TouchPart part)
        {
            return Diameters[(int)part];
        }

        /// <summary>True for the parts measured from the bottom right corner; the stick is measured from the bottom left.</summary>
        public static bool FromRight(TouchPart part)
        {
            return part != TouchPart.Stick;
        }

        /// <summary>The middle of a part, from its corner.</summary>
        public Vector2 PlaceOf(TouchPart part)
        {
            return _places[(int)part];
        }

        /// <summary>Moves a part.</summary>
        public void SetPlace(TouchPart part, Vector2 place)
        {
            _places[(int)part] = place;
        }

        /// <summary>True while nothing has been moved.</summary>
        public bool IsDefault
        {
            get
            {
                for (int i = 0; i < PartCount; i++)
                {
                    if (_places[i] != Defaults[i])
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        /// <summary>Puts every part back where the game puts it.</summary>
        public void Reset()
        {
            Defaults.CopyTo(_places, 0);
        }

        /// <summary>
        /// The nearest place to the one asked for at which the whole part is on a screen of the given
        /// size. On a screen too small to hold the part it is put against its own corner.
        /// </summary>
        /// <param name="place">The middle of the part, from its corner.</param>
        /// <param name="area">Width and height of the part of the screen the controller may use.</param>
        public static Vector2 Clamp(TouchPart part, Vector2 place, Vector2 area)
        {
            // The dash button's rim is part of it too: a button against the edge kept its rim half off.
            float half = DiameterOf(part) * (part == TouchPart.Dash ? ChargeRimScale : 1f) * 0.5f;

            // How far in from the part's own edge. Past that edge is less than no distance at all, not
            // the same distance on the other side.
            float inward = FromRight(part) ? -place.x : place.x;
            float across = Mathf.Clamp(inward, half, Mathf.Max(half, area.x - half));
            float up = Mathf.Clamp(place.y, half, Mathf.Max(half, area.y - half));
            return new Vector2(FromRight(part) ? -across : across, up);
        }

        /// <summary>The layout as text for saving. A layout nobody has changed saves as nothing.</summary>
        public string Save()
        {
            if (IsDefault)
            {
                return string.Empty;
            }

            var parts = new string[PartCount];
            for (int i = 0; i < PartCount; i++)
            {
                parts[i] = Mathf.RoundToInt(_places[i].x).ToString(CultureInfo.InvariantCulture)
                    + AxisSeparator + Mathf.RoundToInt(_places[i].y).ToString(CultureInfo.InvariantCulture);
            }

            return SlapFormatMark + PartSeparator + string.Join(PartSeparator.ToString(), parts);
        }

        /// <summary>
        /// Reads a saved layout. A part whose saved place is missing or cannot be read stands where the
        /// game puts it, so a damaged save moves nothing off the screen. A layout saved with the lock-on
        /// button, before story 072, is read without it; one saved before the slap button (story 097) leaves
        /// that where the game puts it.
        /// </summary>
        public static TouchLayout Load(string saved)
        {
            var layout = new TouchLayout();
            if (string.IsNullOrEmpty(saved))
            {
                return layout;
            }

            var parts = new System.Collections.Generic.List<string>(saved.Split(PartSeparator));
            if (parts.Count > 0 && parts[0] == SlapFormatMark)
            {
                parts.RemoveAt(0);
            }
            else if (parts.Count == OldPartCount)
            {
                parts.RemoveAt(OldLockOnPart);
            }

            for (int i = 0; i < Mathf.Min(parts.Count, PartCount); i++)
            {
                string[] axes = parts[i].Split(AxisSeparator);
                if (axes.Length == 2
                    && int.TryParse(axes[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
                    && int.TryParse(axes[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y))
                {
                    layout._places[i] = new Vector2(x, y);
                }
            }

            return layout;
        }
    }
}
