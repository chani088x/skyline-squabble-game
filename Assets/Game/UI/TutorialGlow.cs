using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// How a key picture on the tutorial's card is drawn when it lights up (story 125): the moment it turns green it
    /// is a little bigger, and comes back to its own size in a blink. With motion reduced only the colour changes.
    /// The card's check mark comes up the same way.
    /// </summary>
    public static class TutorialGlow
    {
        /// <summary>How much bigger the picture is the moment it lights.</summary>
        public const float PopScale = 1.12f;

        /// <summary>Seconds it takes to come back to its own size.</summary>
        public const float PopSeconds = 0.12f;

        /// <summary>The picture's size, as a share of its own, this long after it lit.</summary>
        public static float Scale(float sinceLit, bool reduceMotion)
        {
            if (reduceMotion || sinceLit < 0f || sinceLit >= PopSeconds)
            {
                return 1f;
            }

            return Mathf.Lerp(PopScale, 1f, sinceLit / PopSeconds);
        }
    }
}
