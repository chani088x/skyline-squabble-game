namespace SkylineSquabble.Input
{
    /// <summary>
    /// What the aim of a held building or tank rests on along the crosshair's line (story 131): an opponent's body
    /// that is seen, or else the ground. The standing buildings are passed, so that the ground behind one can be
    /// aimed at; what is thrown or fired still stops at the first building in its way, as the rules have it
    /// (story 101).
    /// </summary>
    public static class ThrowAim
    {
        /// <summary>The distance of something the crosshair's line does not meet.</summary>
        public const float None = -1f;

        /// <summary>
        /// How far along the crosshair's line the aim rests on an opponent's body (<paramref name="body"/> metres
        /// along): only when no standing building (<paramref name="wall"/>) and no ground (<paramref name="ground"/>)
        /// comes before it, so an opponent hidden behind a building is passed with the building.
        /// <see cref="None"/> when the aim goes on to the ground. A distance is <see cref="None"/> when the line does
        /// not meet that thing.
        /// </summary>
        public static float RestDistance(float body, float wall, float ground)
        {
            bool seen = body >= 0f && (wall < 0f || body <= wall) && (ground < 0f || body <= ground);
            return seen ? body : None;
        }
    }
}
