using SkylineSquabble.App;

namespace SkylineSquabble.UI
{
    /// <summary>The modes on the mode cards (story 049), in the order the cards stand.</summary>
    public enum MenuMode
    {
        Versus2 = 0,
        Versus3 = 1,
        Versus4 = 2,
        Solo = 3,
        Training = 4,

        /// <summary>A random match of four over the internet through Unity Relay (story 088), no room owner.</summary>
        Online = 5
    }

    /// <summary>What each mode is, and where its card stands on the carousel. No Unity state: unit-tested.</summary>
    public static class MenuModes
    {
        public const int Count = GameSettings.MenuModeCount;

        /// <summary>A battle against other players on the local network.</summary>
        public static bool IsVersus(MenuMode mode)
        {
            return mode == MenuMode.Versus2 || mode == MenuMode.Versus3 || mode == MenuMode.Versus4;
        }

        /// <summary>How many seats a battle's room has; 0 for the modes that are not a battle.</summary>
        public static int PlayersOf(MenuMode mode)
        {
            return IsVersus(mode) ? 2 + (int)mode : 0;
        }

        /// <summary>A card's place counted round the ring, for any whole number.</summary>
        public static int Wrap(int index)
        {
            return ((index % Count) + Count) % Count;
        }

        /// <summary>The mode a saved number stands for; an unknown number is the default.</summary>
        public static MenuMode FromSetting(int value)
        {
            return value >= 0 && value < Count ? (MenuMode)value : (MenuMode)GameSettings.DefaultMenuMode;
        }

        /// <summary>
        /// Where a card stands when another is in the middle: 0 in the middle, -1 and 1 beside it,
        /// -2 and 2 out of sight. The ring has no ends, so the last card stands to the left of the first.
        /// </summary>
        public static int SlotOf(int card, int centre)
        {
            return Wrap(card - centre + 2) - 2;
        }

        /// <summary>The mode's name as the player reads it.</summary>
        public static string NameOf(MenuMode mode)
        {
            if (IsVersus(mode))
            {
                return string.Format(Strings.ModeVersusFormat, PlayersOf(mode));
            }

            return mode == MenuMode.Solo ? Strings.PlaySingle : mode == MenuMode.Online ? Strings.ModeOnline : Strings.Training;
        }

        /// <summary>The picture on the mode's card, under Resources/UI/modes.</summary>
        public static string PictureOf(MenuMode mode)
        {
            switch (mode)
            {
                case MenuMode.Versus2: return "versus2";
                case MenuMode.Versus3: return "versus3";
                case MenuMode.Versus4: return "versus4";
                case MenuMode.Solo: return "solo";
                case MenuMode.Online: return "online";
                default: return "training";
            }
        }
    }
}
