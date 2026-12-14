using SkylineSquabble.Input;
using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Where the pieces of the row along the bottom of a match's HUD stand (stories 074, 087, 099, 127): the
    /// count of what is in hand, the ring of its time, the Ferris wheel's ticket. Measured from the canvas's
    /// bottom left corner, as the row is; a canvas is never narrower than <see cref="NarrowestCanvas"/>.
    ///
    /// On a touch screen the on-screen controller takes the right of the row, and the stick's zone its left where
    /// the dash's plate is with a mouse. The ticket stands in the gap between the stick's zone and the count
    /// there, and the snack's slot (<see cref="SnackSlot"/>) right of the ring, so no piece lies under a button
    /// or under another piece. Plain arithmetic, so its rules can be tested without a screen.
    /// </summary>
    public static class HudBottomRow
    {
        /// <summary>The canvas's width on a 16:9 screen; taller and wider screens only add to it.</summary>
        public const float NarrowestCanvas = 1920f;

        /// <summary>The square in the bottom left corner where a touch starts the stick, in canvas units.</summary>
        public const float StickZone = 560f;

        /// <summary>The dash's plate, shown with a mouse or a pad only.</summary>
        public static readonly Vector2 DashPlace = new Vector2(556f, 66f);
        public static readonly Vector2 DashSize = new Vector2(330f, 64f);

        /// <summary>The count of the shots or swings left in what is in hand.</summary>
        public static readonly Vector2 ShotsPlace = new Vector2(850f, 66f);
        public static readonly Vector2 ShotsSize = new Vector2(200f, 64f);

        /// <summary>The ring of the time left on what is in hand, just right of its count, and the disc under it.</summary>
        public static readonly Vector2 HandRingPlace = new Vector2(996f, 66f);
        public const float HandDiscSize = 72f;

        /// <summary>The Ferris wheel's ticket; on the wheel, the bar of what it can still take stands there.</summary>
        public static readonly Vector2 TicketSize = new Vector2(170f, 64f);
        static readonly Vector2 TicketPlace = new Vector2(1270f, 66f);
        static readonly Vector2 TicketPlaceOnTouch = new Vector2(655f, 66f);

        /// <summary>The ticket's middle: right of the row with a mouse, between the stick and the count on a touch screen.</summary>
        public static Vector2 TicketPlaceOf(bool touch)
        {
            return touch ? TicketPlaceOnTouch : TicketPlace;
        }

        public static Rect DashRect => Around(DashPlace, DashSize);

        public static Rect ShotsRect => Around(ShotsPlace, ShotsSize);

        public static Rect HandRingRect => Around(HandRingPlace, new Vector2(HandDiscSize, HandDiscSize));

        public static Rect TicketRect(bool touch)
        {
            return Around(TicketPlaceOf(touch), TicketSize);
        }

        /// <summary>
        /// True when no part of the on-screen controller, where that layout puts it on a canvas of that size,
        /// reaches into the piece. The dash button's charge rim is part of it.
        /// </summary>
        public static bool ClearOfController(Rect piece, TouchLayout layout, Vector2 canvas)
        {
            for (int i = 0; i < TouchLayout.PartCount; i++)
            {
                var part = (TouchPart)i;
                Vector2 place = layout.PlaceOf(part);
                Vector2 middle = TouchLayout.FromRight(part) ? new Vector2(canvas.x + place.x, place.y) : place;
                float reach = TouchLayout.DiameterOf(part) * (part == TouchPart.Dash ? TouchLayout.ChargeRimScale : 1f) * 0.5f;

                // From the part's middle to the nearest point of the piece.
                float aside = Mathf.Max(piece.xMin - middle.x, 0f, middle.x - piece.xMax);
                float above = Mathf.Max(piece.yMin - middle.y, 0f, middle.y - piece.yMax);
                if ((aside * aside) + (above * above) < reach * reach)
                {
                    return false;
                }
            }

            return true;
        }

        static Rect Around(Vector2 middle, Vector2 size)
        {
            return new Rect(middle - (size * 0.5f), size);
        }
    }
}
