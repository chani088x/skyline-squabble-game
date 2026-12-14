using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// How a defence tank moves when it fires (story 095 step 2, "탱크도 포쏘는 애니메이션 있었으면 좋겠어"): the
    /// turret kicks back along its barrel and slides home, and the hull rocks up on the barrel's side and settles
    /// with a small bounce. Both as shares of their full amount, over seconds from the shot.
    /// </summary>
    public static class TankFireMotion
    {
        /// <summary>The share of the recoil's time spent kicking back; the rest is the slide home.</summary>
        public const float KickShare = 0.15f;

        // The rock's curve, sin(1.5 pi x)(1 - x), is highest (0.698) a quarter of the way in.
        const float RockTurns = 1.5f;
        const float RockHighest = 0.698f;

        /// <summary>How far back the turret is, 0 at rest to 1 fully back: a fast kick, then an eased slide home.</summary>
        public static float Recoil(float seconds, float duration)
        {
            if (duration <= 0f || seconds <= 0f || seconds >= duration)
            {
                return 0f;
            }

            float kick = duration * KickShare;
            if (seconds < kick)
            {
                return seconds / kick;
            }

            return 1f - Mathf.SmoothStep(0f, 1f, (seconds - kick) / (duration - kick));
        }

        /// <summary>
        /// How far the hull is rocked, 1 at its highest a quarter of the way in, then a little past rest the other
        /// way (below 0) before it settles at 0.
        /// </summary>
        public static float Rock(float seconds, float duration)
        {
            if (duration <= 0f || seconds <= 0f || seconds >= duration)
            {
                return 0f;
            }

            float x = seconds / duration;
            return Mathf.Sin(RockTurns * Mathf.PI * x) * (1f - x) / RockHighest;
        }
    }
}
