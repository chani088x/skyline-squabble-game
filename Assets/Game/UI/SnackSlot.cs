using SkylineSquabble.Input;
using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The snack slot of a match's HUD (story 127): which picture it shows and where it stands. It is one of the
    /// training ground's slots, in the bottom right corner as they are. On a touch screen that corner is the
    /// controller's, so there the slot stands in the row along the bottom (<see cref="HudBottomRow"/>), right of
    /// the ring of the hand's time and left of the controller's snack button: measured from the left, as the row
    /// is, and a screen is never narrower than the row. Plain arithmetic, so its rules can be tested without a
    /// screen.
    /// </summary>
    public static class SnackSlot
    {
        /// <summary>The slot's side, in canvas units: a slot of the training ground.</summary>
        public const float Side = 112f;

        /// <summary>The pictures of the small, the middle and the large snack, under Resources/UI.</summary>
        static readonly string[] Pictures = { "snack-donut", "snack-burger", "snack-cake" };

        /// <summary>The slot's middle from the bottom right corner, with a mouse or a pad.</summary>
        static readonly Vector2 CornerPlace = new Vector2(-100f, 104f);

        /// <summary>The slot's middle from the bottom left corner, on a touch screen.</summary>
        static readonly Vector2 RowPlace = new Vector2(1104f, 84f);

        /// <summary>
        /// The picture of the snack in the pouch, by its size. With no snack it is the small snack's, which the slot
        /// shows pale.
        /// </summary>
        public static string PictureOf(int pouch)
        {
            return Pictures[pouch >= 0 && pouch < Pictures.Length ? pouch : 0];
        }

        /// <summary>The corner of the screen the slot is measured from.</summary>
        public static Vector2 AnchorOf(bool touch)
        {
            return touch ? Vector2.zero : new Vector2(1f, 0f);
        }

        /// <summary>The slot's middle, from that corner.</summary>
        public static Vector2 PlaceOf(bool touch)
        {
            return touch ? RowPlace : CornerPlace;
        }

        /// <summary>The slot on a canvas of that size, measured from the canvas's bottom left corner.</summary>
        public static Rect RectOn(bool touch, Vector2 canvas)
        {
            Vector2 anchor = AnchorOf(touch);
            Vector2 middle = new Vector2(anchor.x * canvas.x, anchor.y * canvas.y) + PlaceOf(touch);
            return new Rect(middle.x - (Side * 0.5f), middle.y - (Side * 0.5f), Side, Side);
        }

        /// <summary>
        /// True when no part of the on-screen controller, where that layout puts it on a canvas of that size, reaches
        /// into the slot. The dash button's charge rim is part of it.
        /// </summary>
        public static bool ClearOf(TouchLayout layout, Vector2 canvas)
        {
            return HudBottomRow.ClearOfController(RectOn(true, canvas), layout, canvas);
        }
    }
}
