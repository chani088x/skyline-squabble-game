using System;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>
    /// How a monster runs, dashes and is kept out of buildings. The rules move every monster with these, and a
    /// client foresees its own monster with the same ones, so the two cannot drift apart.
    /// </summary>
    public static class MovementRules
    {
        /// <summary>
        /// A monster's jump: how high it is, how fast it rises, the jumps it has used in the air, whether the jump
        /// was cut short and how long a press is still remembered. The rules keep one per monster inside its
        /// state; a client keeps one for its own monster, to foresee the jump (2026-12-06).
        /// </summary>
        public struct JumpState
        {
            public float Height;
            public float VerticalSpeed;
            public int AirJumpsUsed;
            public bool JumpCut;
            public float BufferTimer;

            /// <summary>True from take-off to landing.</summary>
            public bool IsAirborne => Height > 0f || VerticalSpeed > 0f;
        }

        /// <summary>How much a building or a tank in hand slows running, dashing and jumping: 1 with the hand free.</summary>
        public static float CarryMultiplier(GameConfig config, BuildingPlacement[] layout, int heldBuilding, int heldTank)
        {
            return heldBuilding != MonsterState.NoBuilding ? config.SpecOf(layout[heldBuilding].Size).CarrySpeedMultiplier
                : heldTank != MonsterState.NoTank ? config.TankCarrySpeedMultiplier
                : 1f;
        }

        /// <summary>The run velocity after one step: toward the stick's speed while free, toward a stop otherwise.</summary>
        public static Vector2 Accelerate(GameConfig config, Vector2 velocity, Vector2 move, bool free, bool airborne, bool raging, float carry, float deltaTime)
        {
            Vector2 desired = free
                ? Vector2.ClampMagnitude(move, 1f) * (config.MoveSpeed * carry * (raging ? config.RageMoveFactor : 1f))
                : Vector2.zero;
            float acceleration = airborne ? config.AirAcceleration : config.Acceleration;
            return Vector2.MoveTowards(velocity, desired, acceleration * deltaTime);
        }

        /// <summary>The way a dash goes: along the stick, or the fallback with the stick at rest.</summary>
        public static Vector2 DashDirection(Vector2 move, Vector2 fallback)
        {
            return move.sqrMagnitude > 0.01f ? move.normalized : fallback;
        }

        /// <summary>
        /// How far a dash carries the monster in one step; a dash replaces the run while it lasts. Raging, it dashes
        /// <see cref="GameConfig.RageMoveFactor"/> times as fast, as it runs (story 110).
        /// </summary>
        public static Vector2 DashStep(GameConfig config, Vector2 direction, float carry, bool raging, float deltaTime)
        {
            return direction * (config.DashSpeed * carry * (raging ? config.RageMoveFactor : 1f) * deltaTime);
        }

        /// <summary>
        /// Takes off: from the ground, or once more in the air (as many times as the config allows). Something
        /// carried makes the jump lower by its carry multiplier.
        /// </summary>
        /// <returns>False when the monster is in the air with no jump left; nothing changes then.</returns>
        public static bool TryJump(GameConfig config, ref JumpState jump, float carry, out bool fromGround)
        {
            fromGround = !jump.IsAirborne;
            if (!fromGround && jump.AirJumpsUsed >= config.MaxAirJumps)
            {
                return false;
            }

            jump.VerticalSpeed = (fromGround ? config.JumpSpeed : config.AirJumpSpeed) * carry;
            jump.JumpCut = false;
            jump.BufferTimer = 0f;
            if (!fromGround)
            {
                jump.AirJumpsUsed++;
            }

            return true;
        }

        /// <summary>Gravity for one step. Letting go of the button while still rising cuts the jump short, once.</summary>
        /// <returns>True on the step the monster lands; <paramref name="impactSpeed"/> is then how fast it came down.</returns>
        public static bool StepHeight(GameConfig config, ref JumpState jump, bool jumpHeld, float deltaTime, out float impactSpeed)
        {
            impactSpeed = 0f;
            if (!jump.IsAirborne)
            {
                return false;
            }

            if (!jumpHeld && !jump.JumpCut && jump.VerticalSpeed > 0f)
            {
                jump.VerticalSpeed *= config.JumpCutFactor;
                jump.JumpCut = true;
            }

            jump.VerticalSpeed -= config.JumpGravity * deltaTime;
            jump.Height += jump.VerticalSpeed * deltaTime;
            if (jump.Height > 0f)
            {
                return false;
            }

            impactSpeed = -jump.VerticalSpeed;
            jump.Height = 0f;
            jump.VerticalSpeed = 0f;
            jump.AirJumpsUsed = 0;
            jump.JumpCut = false;
            return true;
        }

        /// <summary>
        /// Pushes a body out of the standing buildings and the solid blockers. The Ferris wheel's stand blocks only
        /// while the wheel is on it (story 078).
        /// </summary>
        public static Vector2 PushOutOfSolids(GameConfig config, Vector2 position, BuildingPlacement[] layout, Func<int, bool> isStanding, StaticBlocker[] blockers, bool wheelOnStand)
        {
            float radius = config.MonsterRadius;
            for (int i = 0; i < layout.Length; i++)
            {
                if (isStanding(i))
                {
                    position = CollisionMath.PushOutOfSquare(position, radius, layout[i].Position, config.SpecOf(layout[i].Size).FootprintHalfSize);
                }
            }

            foreach (StaticBlocker blocker in blockers)
            {
                if (blocker.Kind == BlockerKind.FerrisWheel && !wheelOnStand)
                {
                    continue;
                }

                position = CollisionMath.PushOutOfBox(position, radius, blocker.Center, blocker.HalfSize);
            }

            return position;
        }

        /// <summary>Keeps a body inside the arena.</summary>
        public static Vector2 ClampToArena(GameConfig config, Vector2 position)
        {
            float limit = config.ArenaHalfSize - config.MonsterRadius;
            position.x = Mathf.Clamp(position.x, -limit, limit);
            position.y = Mathf.Clamp(position.y, -limit, limit);
            return position;
        }
    }
}
