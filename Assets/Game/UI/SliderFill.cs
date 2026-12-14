using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The picture of a slider's fill (story 124, the feedback session's 2026-12-07 item 13): a pill in the sticker
    /// look of the track and the knob it sits between, with the ink line round it, the main pink for its face and a
    /// lighter pink over its upper part. No gloss dots (story 052). It is as high as the track and its line as wide
    /// as the track's, so the two lines lie on each other and one line bounds the pink (a fill drawn smaller, inside
    /// the track's line, showed two lines along the top and a sliver of the track under it). Worked out here point
    /// by point, so it can be tested without a screen; <see cref="GameUI"/> bakes it into a sprite cut in nine.
    /// </summary>
    public static class SliderFill
    {
        /// <summary>What a point of the picture is.</summary>
        public enum Part
        {
            /// <summary>Outside the pill.</summary>
            Clear,

            /// <summary>The line round it.</summary>
            Line,

            /// <summary>The lighter upper part of its face.</summary>
            Top,

            /// <summary>The rest of its face.</summary>
            Face
        }

        /// <summary>How high the fill is drawn, in canvas units: the track's own height.</summary>
        public const float Height = 34f;

        /// <summary>How wide the line round it is drawn, in canvas units: the width of the track's line in the sticker kit (7.5 of its picture's 51 pixels, on a track 34 high).</summary>
        public const float LineWidth = 5f;

        /// <summary>The picture's size in pixels: a square holding the pill's two round ends, cut in nine between them.</summary>
        public const int Texture = 64;

        /// <summary>The line's width in half-heights, the unit the picture is worked out in.</summary>
        public const float LineShare = LineWidth / (Height * 0.5f);

        /// <summary>The lighter part begins this far above the middle, in half-heights.</summary>
        public const float TopFrom = 0.1f;

        /// <summary>The face: the UI's main pink.</summary>
        public static readonly Color FaceColour = new Color32(0xF2, 0x7D, 0xAB, 0xFF);

        /// <summary>The upper part: the same pink, a step lighter.</summary>
        public static readonly Color TopColour = new Color32(0xF8, 0xAD, 0xCB, 0xFF);

        /// <summary>The line: the sticker ink.</summary>
        public static readonly Color LineColour = new Color32(0x2B, 0x2A, 0x4C, 0xFF);

        /// <summary>
        /// What the picture is at a point of one of its round ends, in half-heights from the end's middle (the end is
        /// the circle of radius 1): the line all the way round, and inside it the face, lighter above
        /// <see cref="TopFrom"/>.
        /// </summary>
        public static Part PartAt(Vector2 unit)
        {
            float away = unit.magnitude;
            if (away > 1f)
            {
                return Part.Clear;
            }

            if (away > 1f - LineShare)
            {
                return Part.Line;
            }

            return unit.y > TopFrom ? Part.Top : Part.Face;
        }

        /// <summary>The colour of a part. Outside the pill it is the line's colour with no alpha, so the edge fades in that colour.</summary>
        public static Color ColourOf(Part part)
        {
            switch (part)
            {
                case Part.Line:
                    return LineColour;
                case Part.Top:
                    return TopColour;
                case Part.Face:
                    return FaceColour;
                default:
                    return new Color(LineColour.r, LineColour.g, LineColour.b, 0f);
            }
        }
    }
}
