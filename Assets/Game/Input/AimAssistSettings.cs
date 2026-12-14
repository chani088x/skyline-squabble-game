using UnityEngine;

namespace SkylineSquabble.Input
{
    /// <summary>
    /// How strongly the view helps the aim on touch and the gamepad (story 072; the mouse gets none). The
    /// values are the plan's proposal (design/feature-plan-2026-12.md S3), kept in an asset to tune.
    /// </summary>
    [CreateAssetMenu(fileName = "AimAssist", menuName = "Skyline Squabble/Aim Assist")]
    public sealed class AimAssistSettings : ScriptableObject
    {
        [Header("Where it helps")]
        [Tooltip("How far the crosshair may be from the edge of an opponent's body, in degrees.")]
        public float ZoneDegrees = 6f;

        [Tooltip("Opponents farther than this, in metres, get no help.")]
        public float Range = 120f;

        [Header("Turning slows down inside the zone (1 = not at all)")]
        public float TouchSlowdown = 0.5f;
        public float PadSlowdown = 0.7f;

        [Header("Share of an opponent's sideways movement the view follows inside the zone")]
        public float TouchFollow = 0.35f;
        public float PadFollow = 0.2f;
    }
}
