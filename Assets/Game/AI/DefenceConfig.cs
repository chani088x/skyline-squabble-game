using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.AI
{
    /// <summary>
    /// Every number the city's defence force uses: how the tanks move, what they can see and hear, how
    /// they work together and how hard they hit. Lives in an asset so it can be tuned without code.
    /// </summary>
    [CreateAssetMenu(fileName = "DefenceConfig", menuName = "Skyline Squabble/Defence Config")]
    public sealed class DefenceConfig : ScriptableObject
    {
        [Header("Force")]
        public bool Enabled = true;
        public int TankCount = 6;
        public float RespawnSeconds = 25f;

        [Tooltip("Story 099: how long a broken tank stays as a burning wreck before it goes in a puff of smoke. It still comes back after RespawnSeconds.")]
        public float WreckSeconds = 10f;

        [Header("Movement")]
        public float PatrolSpeed = 7f;
        public float ChaseSpeed = 12f;
        public float TurnDegreesPerSecond = 240f;
        public float Acceleration = 30f;
        public float AgentRadius = 1.6f;
        public float AgentHeight = 2.4f;
        public float WaypointReach = 4f;
        public float PatrolPauseSeconds = 1.2f;
        public int PatrolBlocksMin = 1;
        public int PatrolBlocksMax = 3;

        [Header("Sight")]
        public float ViewRange = 75f;
        public float ViewAngleDegrees = 110f;
        public float EyeHeight = 2.2f;
        public float TargetHeight = 5f;
        public float NearSightGain = 2.6f;
        public float FarSightGain = 0.7f;
        public float AwarenessDecay = 0.35f;
        public float SuspiciousAt = 0.2f;
        public float SenseInterval = 0.15f;

        [Header("Hearing: how far each noise carries, in metres")]
        public float SmallImpactNoise = 70f;
        public float MediumImpactNoise = 95f;
        public float LargeImpactNoise = 120f;
        public float LandingNoise = 45f;
        public float DashNoise = 30f;
        public float SlapNoise = 35f;
        public float CrumbleNoise = 60f;

        [Header("Alertness")]
        public float LoseSightSeconds = 2.5f;
        public float SearchSeconds = 7f;
        public float InvestigateSeconds = 5f;
        public float SearchTurnDegreesPerSecond = 70f;
        public float RadioRange = 160f;
        public float ReportMaxAgeSeconds = 6f;

        [Header("Attack")]
        public float FireRange = 55f;
        public float FireIntervalSeconds = 3.5f;
        public float ShellSeconds = 1.4f;
        public float ShellArcHeight = 9f;
        public float ShellRadius = 3.2f;
        public float ShellDamage = 3f;

        [Header("Getting flattened")]
        public float SquashExtraRadius = 0.8f;
        public float SquashMaxMonsterHeight = 2f;
        public float KnockSpeed = 16f;

        [Header("Rubble left by a landed building, which blocks the road for a while")]
        public float RubbleSeconds = 14f;
        public float RubbleRadiusFactor = 0.42f;
        public int MaxRubble = 10;

        [Header("Group attack: jobs in order of importance")]
        public SquadRole[] Roles =
        {
            new SquadRole { Name = "Gunner", AngleDegrees = 0f, Radius = 30f, Fires = true },
            new SquadRole { Name = "FlankLeft", AngleDegrees = 105f, Radius = 26f, Fires = true },
            new SquadRole { Name = "FlankRight", AngleDegrees = -105f, Radius = 26f, Fires = true },
            new SquadRole { Name = "Spotter", AngleDegrees = 180f, Radius = 46f, Fires = false }
        };

        /// <summary>How far the noise of a landed building carries.</summary>
        public float ImpactNoise(BuildingSize size)
        {
            switch (size)
            {
                case BuildingSize.Small: return SmallImpactNoise;
                case BuildingSize.Medium: return MediumImpactNoise;
                default: return LargeImpactNoise;
            }
        }
    }
}
