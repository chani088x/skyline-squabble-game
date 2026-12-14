using System;
using UnityEngine;

namespace SkylineSquabble.AI
{
    /// <summary>How aware a defence unit is of the monsters.</summary>
    public enum AlertState : byte
    {
        /// <summary>Following its route; has noticed nothing.</summary>
        Patrol = 0,

        /// <summary>Heard or glimpsed something, or was told by radio; going to look.</summary>
        Suspicious = 1,

        /// <summary>Has a monster in sight and is fighting it.</summary>
        Alert = 2,

        /// <summary>Lost the monster; searching where it was last seen.</summary>
        Search = 3,

        /// <summary>Knocked out until it respawns.</summary>
        Disabled = 4
    }

    /// <summary>The transition table of <see cref="AlertState"/>. Anything not listed is refused.</summary>
    public static class AlertRules
    {
        public const int StateCount = 5;

        // Rows are the current state, columns the requested one.
        static readonly bool[,] Allowed =
        {
            // Patrol  Suspicious  Alert  Search  Disabled
            { false,   true,       false, false,  true },   // Patrol: must become suspicious before alert
            { true,    false,      true,  false,  true },   // Suspicious
            { false,   false,      false, true,   true },   // Alert: only losing sight ends it
            { true,    false,      true,  false,  true },   // Search
            { true,    false,      false, false,  false }   // Disabled: respawns on patrol
        };

        /// <summary>True when a unit in <paramref name="from"/> may enter <paramref name="to"/>.</summary>
        public static bool CanTransition(AlertState from, AlertState to)
        {
            return Allowed[(int)from, (int)to];
        }
    }

    /// <summary>A job in a group attack: where to stand around the target and whether to shoot.</summary>
    [Serializable]
    public struct SquadRole
    {
        public string Name;

        /// <summary>Degrees around the target, measured from the side the first spotter is on.</summary>
        public float AngleDegrees;

        /// <summary>Distance to keep from the target.</summary>
        public float Radius;

        public bool Fires;
    }

    /// <summary>Sight and hearing tests, kept free of scene access so they can be unit tested.</summary>
    public static class PerceptionMath
    {
        /// <summary>True when the target is within range and inside the cone around <paramref name="forward"/>.</summary>
        public static bool InViewCone(Vector2 eye, Vector2 forward, Vector2 target, float fieldOfViewDegrees, float range)
        {
            Vector2 to = target - eye;
            float distance = to.magnitude;
            if (distance > range)
            {
                return false;
            }

            if (distance < 0.001f || forward.sqrMagnitude < 0.000001f)
            {
                return true;
            }

            return Vector2.Angle(forward, to) <= fieldOfViewDegrees * 0.5f;
        }

        /// <summary>Awareness gained per second while a target is in view: fast up close, slow at the edge of sight.</summary>
        public static float SightGain(float distance, float range, float nearGain, float farGain)
        {
            return Mathf.Lerp(nearGain, farGain, Mathf.Clamp01(distance / Mathf.Max(range, 0.001f)));
        }

        /// <summary>True when a noise that carries <paramref name="noiseRadius"/> metres reaches the listener.</summary>
        public static bool CanHear(Vector2 ear, Vector2 noise, float noiseRadius)
        {
            return (noise - ear).sqrMagnitude <= noiseRadius * noiseRadius;
        }

        /// <summary>Moves an awareness value (0 to 1) up while the target is seen and down otherwise.</summary>
        public static float StepAwareness(float awareness, bool seen, float gainPerSecond, float decayPerSecond, float deltaTime)
        {
            float change = seen ? gainPerSecond : -decayPerSecond;
            return Mathf.Clamp01(awareness + (change * deltaTime));
        }
    }

    /// <summary>Group attack planning: who stands where around a target.</summary>
    public static class SquadTactics
    {
        /// <summary>Where a role stands, given the target and the direction from it to the first spotter.</summary>
        public static Vector2 SlotPosition(Vector2 target, Vector2 front, in SquadRole role)
        {
            Vector2 direction = front.sqrMagnitude > 0.000001f ? front.normalized : Vector2.up;
            float radians = role.AngleDegrees * Mathf.Deg2Rad;
            float sin = Mathf.Sin(radians);
            float cos = Mathf.Cos(radians);
            var rotated = new Vector2((direction.x * cos) - (direction.y * sin), (direction.x * sin) + (direction.y * cos));
            return target + (rotated * role.Radius);
        }

        /// <summary>
        /// Gives each member one slot. Slots are handed out in order (the first is the most important),
        /// each to the nearest member still free, so units do not cross paths more than needed.
        /// </summary>
        /// <param name="members">Positions of the engaged units.</param>
        /// <param name="slots">Slot positions, most important first.</param>
        /// <param name="assignment">Receives the slot index for each member; -1 when there are more members than slots.</param>
        public static void Assign(Vector2[] members, int memberCount, Vector2[] slots, int slotCount, int[] assignment)
        {
            for (int i = 0; i < memberCount; i++)
            {
                assignment[i] = -1;
            }

            for (int slot = 0; slot < slotCount; slot++)
            {
                int best = -1;
                float bestDistance = float.MaxValue;
                for (int member = 0; member < memberCount; member++)
                {
                    if (assignment[member] >= 0)
                    {
                        continue;
                    }

                    float distance = (members[member] - slots[slot]).sqrMagnitude;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = member;
                    }
                }

                if (best < 0)
                {
                    return;
                }

                assignment[best] = slot;
            }
        }
    }
}
