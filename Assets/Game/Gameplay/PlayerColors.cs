using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// The colour each player plays in (2026-11-28 improvements, phase 3: "플레이어 색깔에 따라 캐릭터
    /// 색깔 다르게"). Colours tell the players of one game apart; they are not dressing-up (the user:
    /// "색깔은 커스터마이징은 안넣을거다. 색깔은 멀티대전에서 상대 구분할때 쓸거다"). Every monster
    /// wears its own colour, and when two players play the same monster the later one takes the
    /// first colour nobody has. The monster's body, name plate, health bar and map dot all wear it.
    /// Four, one for each seat of a full room, as the user chose: pink and green, the colours the
    /// two monsters were made in, and yellow and blue added beside them.
    /// </summary>
    public static class PlayerColors
    {
        public const int Count = 4;

        /// <summary>No colour chosen: the first free one is taken.</summary>
        public const int None = -1;

        /// <summary>The colours as the screens draw them, and as a monster's skin is painted.</summary>
        static readonly Color[] Plain =
        {
            new Color32(0xFF, 0x9E, 0xC4, 0xFF),
            new Color32(0x7F, 0xE0, 0xC3, 0xFF),
            new Color32(0xFF, 0xD9, 0x6B, 0xFF),
            new Color32(0x8E, 0xB8, 0xFF, 0xFF)
        };

        /// <summary>
        /// The same four for colour-blind players, from Okabe and Ito's set, which stays apart for the
        /// common kinds of colour blindness: reddish purple, bluish green, yellow, blue.
        /// </summary>
        static readonly Color[] Assisted =
        {
            new Color32(0xCC, 0x79, 0xA7, 0xFF),
            new Color32(0x00, 0x9E, 0x73, 0xFF),
            new Color32(0xF0, 0xE4, 0x42, 0xFF),
            new Color32(0x00, 0x72, 0xB2, 0xFF)
        };

        /// <summary>
        /// The colour a monster was made in: Mungchi pink, Todol green, Joreumi yellow, Suyeomi blue
        /// (story 047: the two added monsters were modelled in the two added colours). Past the last
        /// colour a monster has none of its own.
        /// </summary>
        public static int OwnColourOf(int character)
        {
            return character >= 0 && character < Count ? character : None;
        }

        /// <summary>A colour as drawn; out-of-range indices are brought into range.</summary>
        public static Color Of(int colour, bool assisted)
        {
            Color[] set = assisted ? Assisted : Plain;
            return set[Mathf.Clamp(colour, 0, Count - 1)];
        }

        /// <summary>
        /// The order a player whose own colour is taken looks for another, among the colours nobody in
        /// the room asked for: yellow and blue (Joreumi's and Suyeomi's) first, then pink and green,
        /// as it was when only Mungchi and Todol could be played.
        /// </summary>
        static readonly int[] SpareOrder = { 2, 3, 0, 1 };

        /// <summary>
        /// Gives every player a different colour, in two passes. First each player gets the colour asked
        /// for unless a player in an earlier slot asked for it too; then the players left over take the
        /// first free colours in <see cref="SpareOrder"/>, in slot order. With four monsters every colour
        /// is some monster's own (story 047), so a second Todol must not take yellow before a Joreumi
        /// seated after it has had its own.
        /// </summary>
        /// <param name="preferred">Each slot's choice, or <see cref="None"/>.</param>
        /// <param name="result">Filled with each slot's colour; at least as long as <paramref name="preferred"/>.</param>
        public static void Assign(IReadOnlyList<int> preferred, int[] result)
        {
            bool[] taken = new bool[Count];
            for (int slot = 0; slot < preferred.Count; slot++)
            {
                int wanted = preferred[slot];
                bool free = wanted >= 0 && wanted < Count && !taken[wanted];
                result[slot] = free ? wanted : None;
                if (free)
                {
                    taken[wanted] = true;
                }
            }

            for (int slot = 0; slot < preferred.Count; slot++)
            {
                if (result[slot] == None)
                {
                    result[slot] = FirstFree(taken);
                    taken[result[slot]] = true;
                }
            }
        }

        /// <summary>The first colour in <see cref="SpareOrder"/> nobody has.</summary>
        static int FirstFree(bool[] taken)
        {
            foreach (int colour in SpareOrder)
            {
                if (!taken[colour])
                {
                    return colour;
                }
            }

            return 0;
        }

        /// <summary>
        /// How a monster's skin is painted in a colour: the hue to give its skin-coloured parts, and how
        /// far to scale their saturation and brightness, so that its skin comes out as the colour
        /// itself and its paler belly and darker spikes keep their place relative to the skin.
        /// </summary>
        /// <param name="skin">The colour the monster was modelled in.</param>
        /// <returns>Hue (0 to 1), saturation scale, brightness scale, and 1 to switch the painting on.</returns>
        public static Vector4 BodyHue(int colour, bool assisted, Color skin)
        {
            return BodyHueFor(Of(colour, assisted), skin);
        }

        /// <summary>
        /// The same painting for any colour: what turns something modelled in <paramref name="skin"/> to
        /// <paramref name="colour"/>. The home screen's podium uses it for the chosen monster's colour (story 049).
        /// </summary>
        public static Vector4 BodyHueFor(Color colour, Color skin)
        {
            Color.RGBToHSV(colour, out float hue, out float saturation, out float value);
            Color.RGBToHSV(skin, out float _, out float skinSaturation, out float skinValue);
            return new Vector4(hue, saturation / Mathf.Max(skinSaturation, 0.01f), value / Mathf.Max(skinValue, 0.01f), 1f);
        }
    }
}
