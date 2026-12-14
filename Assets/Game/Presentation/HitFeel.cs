using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>What a hit monster's eyes turn into for a moment (story 095).</summary>
    public enum HitFace
    {
        None = 0,

        /// <summary>An X on each eye, after a light blow.</summary>
        Cross = 1,

        /// <summary>A spinning swirl on each eye, after a heavy blow or a knockout.</summary>
        Swirl = 2
    }

    /// <summary>
    /// How a blow looks on the screen (story 095, the hit-feel feedback "타격감이 없음"): which face the monster
    /// makes and how hard the camera shakes. Every screen works it out from the same hit event, so a guest sees
    /// what the host sees.
    /// </summary>
    public static class HitFeel
    {
        /// <summary>
        /// The face for a blow: the swirl for the heavy ones (a hammer, a building, the Ferris wheel) and for the
        /// blow that ends the round, the X for the rest.
        /// </summary>
        public static HitFace FaceFor(HitKind kind, bool knockout)
        {
            if (knockout)
            {
                return HitFace.Swirl;
            }

            switch (kind)
            {
                case HitKind.Hammer:
                case HitKind.Building:
                case HitKind.Wheel:
                    return HitFace.Swirl;
                default:
                    return HitFace.Cross;
            }
        }

        /// <summary>
        /// The camera's shake (its trauma, 0 to 1) for a blow up close: from <paramref name="lightest"/> for a
        /// graze up to <paramref name="heaviest"/> at <paramref name="fullDamage"/> or more, and
        /// <paramref name="knockoutShake"/> for the blow that ends the round.
        /// </summary>
        public static float Shake(float damage, bool knockout, float lightest, float heaviest, float fullDamage, float knockoutShake)
        {
            if (knockout)
            {
                return Mathf.Clamp01(knockoutShake);
            }

            float weight = fullDamage > 0f ? Mathf.Clamp01(damage / fullDamage) : 1f;
            return Mathf.Clamp01(Mathf.Lerp(lightest, heaviest, weight));
        }
    }
}
