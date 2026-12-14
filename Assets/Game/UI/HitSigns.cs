using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Story 123 ("내가 머에 맞았고 이런게 좀 덜 명확한 느낌"): which way a blow on this screen's player came from, where
    /// the mark that says so sits on the screen, and how heavy the red border is. Only the arithmetic, so it can be
    /// tested without a screen; <see cref="GameUI"/> draws it.
    /// </summary>
    public static class HitSigns
    {
        /// <summary>How long a mark stays up; it fades over its last third.</summary>
        public const float Seconds = 0.9f;

        /// <summary>A blow from closer than this to where the victim stands has no direction to show.</summary>
        public const float NearMetres = 1f;

        /// <summary>How long the red border takes to fade.</summary>
        public const float BorderSeconds = 0.45f;

        /// <summary>The border's opacity for the lightest blow, and for what the sea takes.</summary>
        public const float BorderLightest = 0.25f;

        /// <summary>The border's opacity for a blow of full weight or one that knocks out.</summary>
        public const float BorderHeaviest = 0.7f;

        /// <summary>With reduced motion the border comes up at this share of its opacity, so it does not flash.</summary>
        public const float BorderStillShare = 0.5f;

        /// <summary>The share of a full health bar at which a blow is as heavy as any (35 of 100), as the comic word's.</summary>
        public const float FullWeight = 0.35f;

        /// <summary>How large the mark is drawn for the lightest blow.</summary>
        public const float Smallest = 0.85f;

        /// <summary>How large the mark is drawn for a blow of full weight.</summary>
        public const float Largest = 1.4f;

        /// <summary>
        /// The bearing of where a blow came from, in degrees clockwise from the way the view looks: 0 ahead, 90 to
        /// the right, 180 (or -180) behind, -90 to the left.
        /// </summary>
        /// <returns>False when the blow came from where the victim stands, and so from no direction.</returns>
        public static bool TryBearing(Vector2 victim, Vector2 from, Vector2 viewForward, out float degrees)
        {
            Vector2 toward = from - victim;
            degrees = 0f;
            if (toward.sqrMagnitude < NearMetres * NearMetres || viewForward.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            Vector2 ahead = viewForward.normalized;
            var right = new Vector2(ahead.y, -ahead.x);
            degrees = Mathf.Atan2(Vector2.Dot(toward, right), Vector2.Dot(toward, ahead)) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>Where a mark of this bearing sits from the middle of the screen: on an ellipse, ahead at its top.</summary>
        public static Vector2 PlaceOf(float degrees, Vector2 reach)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(radians) * reach.x, Mathf.Cos(radians) * reach.y);
        }

        /// <summary>How heavy a blow is, from 0 to 1: full at <see cref="FullWeight"/> of the health bar, or when it knocks out.</summary>
        public static float WeightOf(float damage, float healthAfter, float maxHealth)
        {
            if (healthAfter <= 0f || maxHealth <= 0f)
            {
                return 1f;
            }

            return Mathf.Clamp01(damage / (maxHealth * FullWeight));
        }

        /// <summary>The border's opacity the moment a blow of this weight lands.</summary>
        public static float BorderPeak(float weight, bool reducedMotion)
        {
            float peak = Mathf.Lerp(BorderLightest, BorderHeaviest, Mathf.Clamp01(weight));
            return reducedMotion ? peak * BorderStillShare : peak;
        }

        /// <summary>The border's opacity this long after it came up.</summary>
        public static float BorderAlpha(float peak, float age)
        {
            return peak * Mathf.Clamp01(1f - (age / BorderSeconds));
        }

        /// <summary>How large the mark of a blow of this weight is drawn.</summary>
        public static float SizeOf(float weight)
        {
            return Mathf.Lerp(Smallest, Largest, Mathf.Clamp01(weight));
        }

        /// <summary>The mark's opacity this long after it came up: whole, then fading over its last third.</summary>
        public static float FadeOf(float age)
        {
            return Mathf.Clamp01((1f - (age / Seconds)) * 3f);
        }
    }
}
