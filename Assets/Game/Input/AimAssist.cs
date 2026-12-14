using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Input
{
    /// <summary>What is turning the view: the mouse, a finger on the on-screen controller, or a gamepad's stick.</summary>
    public enum LookDevice
    {
        Mouse = 0,
        Touch = 1,
        Pad = 2
    }

    /// <summary>An opponent the aim assist may help with, as the view sees it this frame.</summary>
    public struct AimTarget
    {
        /// <summary>Which monster it is, so a target is followed only while it stays the same one.</summary>
        public int Slot;

        /// <summary>The middle of its body.</summary>
        public Vector3 Center;

        /// <summary>How wide its body is from the middle, in metres.</summary>
        public float Radius;

        /// <summary>False when a standing building or a structure stands between the camera and it.</summary>
        public bool Seen;
    }

    /// <summary>
    /// The aim assist's rules (story 072), apart from the devices so they can be tested. Inside the zone,
    /// a few degrees round an opponent's body, the view turns slower and follows part of the opponent's
    /// movement across it. Where a thrown building lands is never moved: that is the crosshair's.
    /// </summary>
    public static class AimAssist
    {
        /// <summary>Degrees between the crosshair's ray and the nearest edge of a body; 0 when the ray is on it.</summary>
        public static float AngleOff(Vector3 eye, Vector3 direction, Vector3 center, float radius)
        {
            Vector3 toCenter = center - eye;
            float distance = toCenter.magnitude;
            if (distance <= radius || distance < 0.001f)
            {
                return 0f;
            }

            float bodyHalf = Mathf.Asin(Mathf.Clamp01(radius / distance)) * Mathf.Rad2Deg;
            return Mathf.Max(0f, Vector3.Angle(direction, toCenter) - bodyHalf);
        }

        /// <summary>
        /// The opponent the crosshair is nearest of those in the zone, seen and within range of the player;
        /// -1 when there is none.
        /// </summary>
        public static int Pick(IReadOnlyList<AimTarget> targets, Vector3 eye, Vector3 direction, Vector2 self, AimAssistSettings settings)
        {
            int best = -1;
            float bestOff = float.MaxValue;
            for (int i = 0; i < targets.Count; i++)
            {
                AimTarget target = targets[i];
                if (!target.Seen || (new Vector2(target.Center.x, target.Center.z) - self).magnitude > settings.Range)
                {
                    continue;
                }

                float off = AngleOff(eye, direction, target.Center, target.Radius);
                if (off <= settings.ZoneDegrees && off < bestOff)
                {
                    best = i;
                    bestOff = off;
                }
            }

            return best;
        }

        /// <summary>How much of the player's own turning goes through: less inside the zone on touch and the pad.</summary>
        public static float TurnScale(LookDevice device, bool inZone, AimAssistSettings settings)
        {
            if (!inZone)
            {
                return 1f;
            }

            switch (device)
            {
                case LookDevice.Touch: return settings.TouchSlowdown;
                case LookDevice.Pad: return settings.PadSlowdown;
                default: return 1f;
            }
        }

        /// <summary>The share of an opponent's movement across the view that the view follows, inside the zone.</summary>
        public static float FollowShare(LookDevice device, AimAssistSettings settings)
        {
            switch (device)
            {
                case LookDevice.Touch: return settings.TouchFollow;
                case LookDevice.Pad: return settings.PadFollow;
                default: return 0f;
            }
        }

        /// <summary>The heading from a point on the ground to a target, in degrees; 0 faces world +Z, as the view's yaw does.</summary>
        public static float Bearing(Vector2 from, Vector3 to)
        {
            return Mathf.Atan2(to.x - from.x, to.z - from.y) * Mathf.Rad2Deg;
        }

        /// <summary>How far the view turns to follow a target whose heading moved, the short way round.</summary>
        public static float FollowTurn(float previousBearing, float bearing, float share)
        {
            return Mathf.DeltaAngle(previousBearing, bearing) * share;
        }
    }
}
