using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>Whose hit a damage number tells of, seen from this screen's player (story 111).</summary>
    public enum HitNumberTone : byte
    {
        /// <summary>Two other monsters, in a game of three or four.</summary>
        Others,

        /// <summary>This screen's player was hurt, by anyone or by nobody (a patrol tank's shell).</summary>
        Taken,

        /// <summary>This screen's player hurt another.</summary>
        Dealt
    }

    /// <summary>
    /// The colour of the "-N" over a hurt monster (story 111, "피해 받은거하고 입힌거 색깔 다르게"): red for what this
    /// screen's player takes, yellow for what it deals, white for the others' fights. With the colour assist on, what
    /// it takes is a violet magenta, apart from the yellow on the blue-yellow axis that red-green colour blindness
    /// keeps, and darker than both.
    /// </summary>
    public static class HitNumbers
    {
        /// <summary>Red, the danger role (story 052) as bright as the marks drawn over the city.</summary>
        public static readonly Color TakenColour = new Color32(0xFF, 0x4D, 0x4D, 0xFF);

        /// <summary>The colour assist's: a violet magenta.</summary>
        public static readonly Color TakenAssistedColour = new Color32(0xD8, 0x4C, 0xF0, 0xFF);

        /// <summary>Yellow.</summary>
        public static readonly Color DealtColour = new Color32(0xFF, 0xD8, 0x3A, 0xFF);

        /// <summary>White, as every number was before.</summary>
        public static readonly Color OthersColour = Color.white;

        /// <summary>Whose hit this is to the player at <paramref name="localSlot"/>: what it takes comes before what it deals.</summary>
        public static HitNumberTone ToneOf(in SimEvent hit, int localSlot)
        {
            if (hit.Monster == localSlot)
            {
                return HitNumberTone.Taken;
            }

            return hit.Other == localSlot ? HitNumberTone.Dealt : HitNumberTone.Others;
        }

        /// <summary>The colour of a number of this tone, with the colour assist on or off.</summary>
        public static Color ColourOf(HitNumberTone tone, bool colourAssist)
        {
            switch (tone)
            {
                case HitNumberTone.Taken:
                    return colourAssist ? TakenAssistedColour : TakenColour;
                case HitNumberTone.Dealt:
                    return DealtColour;
                default:
                    return OthersColour;
            }
        }
    }
}
