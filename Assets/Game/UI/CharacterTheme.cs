using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The colours the home screen takes from the monster the player chose (story 049): its own
    /// colour (the same as <see cref="SkylineSquabble.Gameplay.PlayerColors"/>), a deeper tone of it
    /// for the podium, and the ring that marks a pressed or chosen thing. Since story 052 the buttons
    /// keep their own colours; the podium and the profile wear the monster's. No Unity state beyond
    /// colours: unit-tested.
    /// </summary>
    public static class CharacterTheme
    {
        public const int Count = 4;

        static readonly Color32[] Lights =
        {
            new Color32(0xFF, 0x9E, 0xC4, 0xFF),
            new Color32(0x7F, 0xE0, 0xC3, 0xFF),
            new Color32(0xFF, 0xD9, 0x6B, 0xFF),
            new Color32(0x8E, 0xB8, 0xFF, 0xFF)
        };

        static readonly Color32[] Deeps =
        {
            new Color32(0xE8, 0x70, 0x9F, 0xFF),
            new Color32(0x3D, 0xB5, 0x92, 0xFF),
            new Color32(0xEB, 0xB5, 0x34, 0xFF),
            new Color32(0x5C, 0x8E, 0xE8, 0xFF)
        };

        /// <summary>The yellow every other ring is drawn in.</summary>
        public static readonly Color RingYellow = new Color32(0xF9, 0xD8, 0x4A, 0xFF);

        /// <summary>The near-black of the stickers' outlines.</summary>
        public static readonly Color Ink = new Color32(0x15, 0x13, 0x1F, 0xFF);

        public static int Clamp(int character)
        {
            return Mathf.Clamp(character, 0, Count - 1);
        }

        /// <summary>The monster's own colour: the big buttons.</summary>
        public static Color LightOf(int character)
        {
            return Lights[Clamp(character)];
        }

        /// <summary>A deeper tone of it, so the monster stands out on the podium it shares a colour with.</summary>
        public static Color DeepOf(int character)
        {
            return Deeps[Clamp(character)];
        }

        /// <summary>
        /// The ring round a chosen thing. Yellow, except for the yellow monster: on its yellow buttons a
        /// yellow ring would vanish, so it is drawn in ink.
        /// </summary>
        public static Color RingOf(int character)
        {
            return Clamp(character) == 2 ? Ink : RingYellow;
        }
    }
}
