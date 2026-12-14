using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>The rules' movement: how a monster runs, jumps and dashes, and how monsters are kept apart, out of buildings and inside the arena (shared with client prediction through MovementRules).</summary>
    public sealed partial class GameSimulation
    {
        void StepMonster(MonsterState monster, in MonsterInput input, float deltaTime)
        {
            monster.DashCooldown = Mathf.Max(0f, monster.DashCooldown - deltaTime);
            monster.SlapCooldown = Mathf.Max(0f, monster.SlapCooldown - deltaTime);
            monster.ShotCooldown = Mathf.Max(0f, monster.ShotCooldown - deltaTime);
            StepHandTime(monster, deltaTime);
            if (monster.RidingWheel)
            {
                SteerWheel(monster, in input, deltaTime);
                return;
            }

            // A press is remembered briefly, so jumping a moment before landing still jumps.
            monster.JumpBufferTimer = input.Jump ? _config.JumpBufferSeconds : Mathf.Max(0f, monster.JumpBufferTimer - deltaTime);

            Vector2 toAim = input.Aim - monster.Position;
            if (toAim.sqrMagnitude > 0.01f && monster.Action != MonsterAction.Stunned)
            {
                monster.Facing = toAim.normalized;
            }

            switch (monster.Action)
            {
                case MonsterAction.Grabbing:
                    // A building or a tank comes up only while the button is held (story 084 for towers, story 096
                    // for everything); letting go stops the pull.
                    if (input.CancelGrab || !input.ActionHeld)
                    {
                        CancelGrab(monster);
                        break;
                    }

                    monster.ActionTimer -= deltaTime;
                    if (monster.ActionTimer <= 0f)
                    {
                        CompleteGrab(monster);
                    }

                    break;

                case MonsterAction.Eating:
                    monster.ActionTimer -= deltaTime;
                    if (monster.ActionTimer <= 0f)
                    {
                        FinishEating(monster);
                    }

                    break;

                case MonsterAction.Stunned:
                case MonsterAction.Recovering:
                    monster.ActionTimer -= deltaTime;
                    if (monster.ActionTimer <= 0f)
                    {
                        monster.Action = MonsterAction.Free;
                    }

                    break;

                case MonsterAction.Free:
                    if (input.CancelGrab && monster.IsHolding)
                    {
                        // Letting go of a building in hand: it falls apart at the monster's feet and
                        // grows back in its slot, as when a hit knocks it loose (story 036).
                        DropHeld(monster);
                    }
                    else if (input.CancelGrab && monster.IsHoldingTank)
                    {
                        // A tank let go of falls apart where the monster stands (story 074).
                        BreakHeldTank(monster);
                    }
                    else if (input.CancelGrab && monster.IsHoldingWeapon)
                    {
                        // A weapon let go of is thrown away (story 076).
                        BreakWeapon(monster);
                    }
                    else if (input.Action)
                    {
                        HandleAction(monster, input.Aim, input.AimHeight, AimSlack(in input));
                    }

                    // The slap has its own key (story 097).
                    if (monster.Action == MonsterAction.Free && input.Slap)
                    {
                        TrySlap(monster, input.Aim);
                    }

                    if (monster.Action == MonsterAction.Free && input.Dash)
                    {
                        TryDash(monster, input.Move);
                    }

                    if (monster.Action == MonsterAction.Free && monster.JumpBufferTimer > 0f)
                    {
                        TryJump(monster);
                    }

                    break;
            }

            if (input.UseItem > 0)
            {
                TryUseItem(monster, input.UseItem - 1);
            }

            Move(monster, input.Move, deltaTime);
            StepHeight(monster, input.JumpHeld, deltaTime);
            if (input.Board)
            {
                TryBoardWheel(monster);
            }
        }

        float CarryMultiplier(MonsterState monster)
        {
            return MovementRules.CarryMultiplier(_config, _layout, monster.HeldBuilding, monster.HeldTank);
        }

        /// <summary>
        /// Jumps from the ground, or once more in the air. A carried building makes the jump lower by its
        /// carry multiplier.
        /// </summary>
        void TryJump(MonsterState monster)
        {
            MovementRules.JumpState jump = JumpOf(monster);
            if (!MovementRules.TryJump(_config, ref jump, CarryMultiplier(monster), out bool grounded))
            {
                return;
            }

            SetJump(monster, in jump);
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.Jumped,
                Monster = (sbyte)monster.Slot,
                A = monster.Position,
                Value = grounded ? 0f : 1f,
                Value2 = monster.Height
            });
        }

        /// <summary>Gravity. Letting go of the button while still rising cuts the jump short, once.</summary>
        void StepHeight(MonsterState monster, bool jumpHeld, float deltaTime)
        {
            if (!monster.IsAirborne)
            {
                return;
            }

            MovementRules.JumpState jump = JumpOf(monster);
            bool landed = MovementRules.StepHeight(_config, ref jump, jumpHeld, deltaTime, out float impactSpeed);
            SetJump(monster, in jump);
            if (!landed)
            {
                return;
            }

            _events.Add(new SimEvent
            {
                Kind = SimEventKind.Landed,
                Monster = (sbyte)monster.Slot,
                A = monster.Position,
                Value = impactSpeed
            });
        }

        /// <summary>The monster's jump as the shared jump rules take it (MovementRules).</summary>
        static MovementRules.JumpState JumpOf(MonsterState monster)
        {
            return new MovementRules.JumpState
            {
                Height = monster.Height,
                VerticalSpeed = monster.VerticalSpeed,
                AirJumpsUsed = monster.AirJumpsUsed,
                JumpCut = monster.JumpCut,
                BufferTimer = monster.JumpBufferTimer
            };
        }

        static void SetJump(MonsterState monster, in MovementRules.JumpState jump)
        {
            monster.Height = jump.Height;
            monster.VerticalSpeed = jump.VerticalSpeed;
            monster.AirJumpsUsed = jump.AirJumpsUsed;
            monster.JumpCut = jump.JumpCut;
            monster.JumpBufferTimer = jump.BufferTimer;
        }

        void Move(MonsterState monster, Vector2 move, float deltaTime)
        {
            float carry = CarryMultiplier(monster);
            monster.Velocity = MovementRules.Accelerate(_config, monster.Velocity, move, monster.Action == MonsterAction.Free, monster.IsAirborne, monster.IsRaging, carry, deltaTime);

            Vector2 displacement = monster.Velocity * deltaTime;
            if (monster.IsDashing)
            {
                monster.DashTimer -= deltaTime;
                displacement = MovementRules.DashStep(_config, monster.DashDirection, carry, monster.IsRaging, deltaTime);
            }

            displacement += monster.Knockback * deltaTime;
            monster.Knockback = Vector2.MoveTowards(monster.Knockback, Vector2.zero, _config.KnockbackDecay * deltaTime);
            monster.Position += displacement;
        }

        void TryDash(MonsterState monster, Vector2 move)
        {
            if (monster.DashCooldown > 0f)
            {
                return;
            }

            monster.DashDirection = MovementRules.DashDirection(move, monster.Facing);
            monster.DashTimer = _config.DashSeconds;
            monster.DashCooldown = _config.DashCooldownSeconds;
            _events.Add(new SimEvent
            {
                Kind = SimEventKind.Dashed,
                Monster = (sbyte)monster.Slot,
                A = monster.Position,
                B = monster.DashDirection
            });
        }

        void ResolveCollisions()
        {
            for (int iteration = 0; iteration < 2; iteration++)
            {
                foreach (MonsterState monster in Monsters)
                {
                    if (!monster.RidingWheel)
                    {
                        PushOutOfBuildings(monster);
                    }
                }

                // Every pair of standing monsters pushes apart; one that is down lies out of the way.
                for (int a = 0; a < Monsters.Length; a++)
                {
                    for (int b = a + 1; b < Monsters.Length; b++)
                    {
                        MonsterState first = Monsters[a];
                        MonsterState second = Monsters[b];
                        if ((Monsters.Length > MonsterCount && (IsDown(first) || IsDown(second))) || first.RidingWheel || second.RidingWheel)
                        {
                            continue;
                        }

                        Vector2 delta = second.Position - first.Position;
                        float minimum = _config.MonsterRadius * 2f;
                        float distance = delta.magnitude;
                        if (distance < minimum)
                        {
                            Vector2 normal = distance > 0.0001f ? delta / distance : Vector2.right;
                            Vector2 correction = normal * ((minimum - distance) * 0.5f);
                            first.Position -= correction;
                            second.Position += correction;
                        }
                    }
                }

                foreach (MonsterState monster in Monsters)
                {
                    ClampToArena(monster);
                }
            }
        }

        void PushOutOfBuildings(MonsterState monster)
        {
            monster.Position = MovementRules.PushOutOfSolids(_config, monster.Position, _layout, _isStanding, _blockers, Wheel.Phase == WheelPhase.OnStand);

            // The training course's doors and moats are the rules' alone: a client never foresees a monster there.
            foreach (DeviceState device in Devices)
            {
                if (device.Spec.Kind == DeviceKind.Door && device.Open < _config.DoorPassableAt)
                {
                    monster.Position = CollisionMath.PushOutOfBox(monster.Position, _config.MonsterRadius, device.Spec.Position, device.Spec.HalfSize);
                }
                else if (device.Spec.Kind == DeviceKind.Moat && !monster.IsAirborne && !IsOnPlatform(monster.Position))
                {
                    // Water is closed to the monster's centre only, so it can stand right at the bank.
                    monster.Position = CollisionMath.PushOutOfBox(monster.Position, MoatEdge, device.Spec.Position, device.Spec.HalfSize);
                }
            }
        }

        void ClampToArena(MonsterState monster)
        {
            monster.Position = MovementRules.ClampToArena(_config, monster.Position);
        }
    }
}
