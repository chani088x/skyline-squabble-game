namespace SkylineSquabble.App
{
    /// <summary>
    /// What the credits screen lists and where each row sits on its card (stories 030 and 132).
    /// Kept apart from the screen so the list can be checked without drawing it.
    /// </summary>
    public static class CreditsList
    {
        /// <summary>The first row's middle, up from the card's middle.</summary>
        public const float FirstRowY = 82f;

        /// <summary>From one row's middle down to the next.</summary>
        public const float RowSpacing = 52f;

        /// <summary>How high a row's text box is.</summary>
        public const float RowHigh = 48f;

        /// <summary>The middle of the line under the rows, the one that points at the notices file.</summary>
        public const float NoticeY = -232f;

        /// <summary>How high that line's text box is.</summary>
        public const float NoticeHigh = 40f;

        /// <summary>
        /// The rows from the top: what the thing is, then who made it and under which licence.
        /// </summary>
        /// <param name="madeBy">The studio's name, which the build settings hold.</param>
        public static (string Label, string Value)[] Rows(string madeBy)
        {
            return new[]
            {
                (Strings.CreditsMadeBy, madeBy),
                (Strings.CreditsSound, Strings.CreditsSoundValue),
                (Strings.CreditsMusic, Strings.CreditsMusicValue),
                (Strings.CreditsEngine, Strings.CreditsEngineValue),
                (Strings.CreditsFont, Strings.CreditsFontValue),
                (Strings.CreditsModel, Strings.CreditsModelValue)
            };
        }

        /// <summary>The middle of a row, up from the card's middle.</summary>
        public static float RowY(int row)
        {
            return FirstRowY - (row * RowSpacing);
        }
    }
}
