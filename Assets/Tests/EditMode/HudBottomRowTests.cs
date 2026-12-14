using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Input;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 127: the row along the bottom of a match's HUD at its fullest, with a toy in hand (its count and its
    /// time), a ticket and a snack. No two of its pieces overlap, and on a touch screen none lies under the
    /// on-screen controller or in the stick's zone.
    /// </summary>
    public sealed class HudBottomRowTests
    {
        const float ReferenceHeight = 1080f;

        /// <summary>
        /// The canvas on the shapes of screen the game meets: 16:9, a 4:3 tablet (the canvas grows taller, never
        /// narrower), and two long phones.
        /// </summary>
        static readonly Vector2[] Canvases =
        {
            new Vector2(HudBottomRow.NarrowestCanvas, ReferenceHeight),
            new Vector2(HudBottomRow.NarrowestCanvas, 1440f),
            new Vector2(2400f, ReferenceHeight),
            new Vector2(2640f, ReferenceHeight)
        };

        /// <summary>Every piece the row can show at once. The dash's plate is there with a mouse only.</summary>
        static List<(string Name, Rect Area)> Pieces(bool touch, Vector2 canvas)
        {
            var pieces = new List<(string Name, Rect Area)>
            {
                ("the count", HudBottomRow.ShotsRect),
                ("the time's ring", HudBottomRow.HandRingRect),
                ("the ticket", HudBottomRow.TicketRect(touch)),
                ("the snack's slot", SnackSlot.RectOn(touch, canvas))
            };
            if (!touch)
            {
                pieces.Add(("the dash's plate", HudBottomRow.DashRect));
            }

            return pieces;
        }

        [Test]
        public void Row_AtItsFullest_NoTwoOfItsPiecesOverlap([Values(false, true)] bool touch, [ValueSource(nameof(Canvases))] Vector2 canvas)
        {
            // Arrange
            List<(string Name, Rect Area)> pieces = Pieces(touch, canvas);

            // Act
            var overlapping = new List<string>();
            for (int i = 0; i < pieces.Count; i++)
            {
                for (int j = i + 1; j < pieces.Count; j++)
                {
                    if (pieces[i].Area.Overlaps(pieces[j].Area))
                    {
                        overlapping.Add(pieces[i].Name + " and " + pieces[j].Name);
                    }
                }
            }

            // Assert
            Assert.IsEmpty(overlapping, string.Join(", ", overlapping));
        }

        [Test]
        public void Row_OnATouchScreen_NoPieceLiesUnderTheController([ValueSource(nameof(Canvases))] Vector2 canvas)
        {
            // Arrange
            var layout = new TouchLayout();

            // Act
            var under = new List<string>();
            foreach ((string name, Rect area) in Pieces(true, canvas))
            {
                if (!HudBottomRow.ClearOfController(area, layout, canvas))
                {
                    under.Add(name);
                }
            }

            // Assert
            Assert.IsEmpty(under, string.Join(", ", under));
        }

        [Test]
        public void Row_OnATouchScreen_NoPieceLiesInTheSticksZone([ValueSource(nameof(Canvases))] Vector2 canvas)
        {
            foreach ((string name, Rect area) in Pieces(true, canvas))
            {
                Assert.GreaterOrEqual(area.xMin, HudBottomRow.StickZone, name);
            }
        }

        [Test]
        public void Ticket_WithAMouse_StandsWhereItDid()
        {
            // The ticket moved on a touch screen only (story 127); with a mouse it is right of the row as before.
            Assert.AreEqual(new Vector2(1270f, 66f), HudBottomRow.TicketPlaceOf(false));
        }

        [Test]
        public void ClearOfController_APieceUnderTheJumpButton_IsNotClear()
        {
            // Arrange: the buttons are measured from the bottom right corner.
            Vector2 canvas = Canvases[0];
            Vector2 jump = TouchLayout.DefaultOf(TouchPart.Jump);
            var piece = new Rect(canvas.x + jump.x - 10f, jump.y - 10f, 20f, 20f);

            // Act & Assert
            Assert.IsFalse(HudBottomRow.ClearOfController(piece, new TouchLayout(), canvas));
        }
    }
}
